using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// PATCH-1 (12-21): AT A JUNCTION THE PAVEMENT IS THE SURVEYED PAVEMENT. The owner on 12-20: "Where roads meet, merge,
    /// or branch off, something needs to be fundamentally overhauled"; on the fork n1403: "the branching road doesn't
    /// fully connect to the other road or match the aerial view". Four rounds extended the ribbon-and-fan builder; this
    /// turns it round. For a junction whose county edge-of-pavement polygon is usable (TRUTH-1220's county_pavement.bytes,
    /// read by JoTruthSource; credit Mecklenburg County GIS):
    /// 1. ROWS WHERE THE ROAD IS STEADY: along each arm, the first station where the surveyed left and right edges stay
    ///    within 0.3 m of their value there for 10 m, inside the survey's disc, with no other arm (its line or its ribbon)
    ///    across the row. The arm's ribbon ends square there.
    /// 2. THE PATCH = the surveyed pavement between the rows: its boundary is the survey's own edge; over the last 12 m
    ///    before each row the surveyed edge is moved linearly onto the ribbon's corner (blended, never refused).
    /// 3. ONE SHEET: the hand builder's fill (JunctionOutline.Refill, lean) with the rule junctions' height surface fitted to
    ///    the rows (each arm's own heights and grade at its row: no step at a row).
    /// 4. Nothing else paves there: the node is a JunctionSurfaces junction (the old fan, the clipped branch, its gore and
    ///    pads are skipped; CityMeshes.RoadSurface draws it). Free edges: a kerb where an arm beside it has a kerb or walk,
    ///    else a flush edge with grass (EmitRsRun's shoulder); corner walks from the patch's own ring (JoRing).
    /// 5. Paint: the through road's lines carried across row to row (ThroughPair, cut into the sheet), its edge line not on
    ///    a side a road opens on; stop lines, crosswalks and arrows stay where CitySignals puts them.
    /// 6. NEVER HALF: any failure leaves the whole node on the old builder; the reasons are counted by kind (SpFallback).
    /// PSX_CITY_SURVEYPATCH=1 (baked into tiles: an env switch only; default OFF).
    /// </summary>
    public static partial class CityMeshes
    {
        /// <summary>(PATCH-2) THE SWITCH: PSX_CITY_SURVEYPATCH=1 on, =0 off; unset = AUTO: on exactly when the game's own
        /// PATCH PLAN (&lt;project&gt;/CityPlan/charlotte_patchplan.bytes, "PPLN", written once at bake prep from the county's
        /// survey; gitignored, in the tile fingerprint) is present. (PC139) A player never holds it: the patches are in its baked
        /// tiles, and Resources/charlotte_patchnodes.bytes tells it which junctions they are (the signals' stop lines and the
        /// mouth plan leave those alone, exactly as the bake did). Tools set the property (true / false).</summary>
        static int spMode = System.Environment.GetEnvironmentVariable("PSX_CITY_SURVEYPATCH") == "1" ? 1 : System.Environment.GetEnvironmentVariable("PSX_CITY_SURVEYPATCH") == "0" ? 0 : -1;
        public static bool SurveyPatchOn { get => spMode == 1 || (spMode == -1 && (SpPlanPresent() || SpNodesPresent())); set => spMode = value ? 1 : 0; }
        /// <summary>The plan writer's mode: solve from the county survey (PSX_CITY_TRUTH or Resources/county_pavement), never read the plan.</summary>
        public static bool SpSolveFromSurvey;
        /// <summary>(ROADSALL) PSX_CITY_SP_GEN8=0: a divided road's median inside a pair's rows counts as an unpaved wedge again (tools, at the solve).</summary>
        public static bool SpGen8On = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_GEN8") != "0";
        public static bool SpNearLotsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_NEARLOTS") != "0";
        const float SpSteadyM = 10f, SpSteadyTol = 0.3f, SpCapM = 80f, SpBlendM = 12f, SpMinRowM = 2f, SpRayM = 30f;
        static readonly string[] SpKindName = { "T", "branch", "crossing", "merge", "split", "ramp nose", "other" };
        public static readonly SortedDictionary<string, int> SpFallback = new SortedDictionary<string, int>(System.StringComparer.Ordinal);
        public static readonly int[] SpTaken = new int[7];
        public static double SpMs, SpFillMs; public static int SpAtEdge;
        /// <summary>Per patched node: the arms' rows and blends (PSX_SP_LOG=1 logs them).</summary>
        public static readonly Dictionary<int, string> SpInfo = new Dictionary<int, string>();
        static readonly bool SpLogOn = System.Environment.GetEnvironmentVariable("PSX_SP_LOG") == "1";
        /// <summary>PSX_SP_NODES=1403,7502: per arm, every 2 m, the surveyed edges and the ribbon's (SpDiag).</summary>
        static readonly HashSet<int> SpDiagNodes = SpParseNodes(System.Environment.GetEnvironmentVariable("PSX_SP_NODES"));
        public static readonly Dictionary<int, string> SpDiag = new Dictionary<int, string>();
        /// <summary>Shared pairs (arm edge, next arm edge): the edge between their rows is open pavement (no kerb).</summary>
        public static readonly HashSet<long> SpOpenPairs = new HashSet<long>();
        public static readonly Dictionary<string, string> SpExample = new Dictionary<string, string>();
        public static readonly Dictionary<int, string> SpWhy = new Dictionary<int, string>();
        /// <summary>(ROADSALL) at which arm and side a node failed, and by how much (p7_left.tsv).</summary>
        public static readonly Dictionary<int, string> SpWhere = new Dictionary<int, string>();
        public static readonly SortedDictionary<string, int> SpClusterWhy = new SortedDictionary<string, int>(System.StringComparer.Ordinal);
        static HashSet<int> SpParseNodes(string s)
        {
            var h = new HashSet<int>(); if (string.IsNullOrEmpty(s)) return h;
            foreach (var p in s.Split(',')) if (int.TryParse(p.Trim().TrimStart('n'), out int v)) h.Add(v);
            return h;
        }

        static int SpK(int kind) => kind >= 0 && kind <= 5 ? kind : 6;
        public static string SpKindOf(int kind) => SpKindName[SpK(kind)];
        static void SpBegin() { SpPlanOff = 0; SpFallback.Clear(); SpWhere.Clear(); System.Array.Clear(SpTaken, 0, SpTaken.Length); SpMs = 0; SpFillMs = 0; SpAtEdge = 0; SpCapped = 0; SpCapRelaxed = 0; SpJogs = 0; SpOrderFixed = 0; SpClusters = 0; SpBeyond = 0; SpWedgeOut = 0; SpDividedOk = 0; SpRoomOut = 0; SpRowToTrim = 0; SpNoses = 0; SpShifted = 0; SpMouthsClosed = 0; SpShiftMax = 0f; SpJogMax = 0f; spCapFor = null; SpDiag.Clear(); SpOpenPairs.Clear(); SpExample.Clear(); SpWhy.Clear(); SpClusterWhy.Clear(); SpInfo.Clear(); }
        static void SpFall(int kind, string why) { string k = SpKindName[SpK(kind)] + ": " + why; SpFallback.TryGetValue(k, out int c); SpFallback[k] = c + 1; }
        static void SpDropped(JunctionSurfaces.Built b, string why) { SpWhy[b.ownerNode] = why; SpTaken[SpK(b.surveyKind)]--; SpFall(b.surveyKind, why); SpInfo.Remove(b.ownerNode); if (SpDiagNodes.Contains(b.ownerNode)) SpDiag[b.ownerNode] = (SpDiag.TryGetValue(b.ownerNode, out var d0) ? d0 : "") + "  DROPPED: " + why + "\n"; string ek = SpKindOf(b.surveyKind) + ": " + why; SpExample.TryGetValue(ek, out var ex0); if (ex0 == null || ex0.Length < 40) SpExample[ek] = (ex0 == null ? "" : ex0 + " ") + "n" + b.ownerNode; }
        static void SpReport(System.Text.StringBuilder s)
        {
            if (!SurveyPatchOn) return;
            s.Append($" || [SurveyPatch] PSX_CITY_SURVEYPATCH: patched");
            for (int k = 0; k < 7; k++) s.Append($" {SpKindName[k]} {SpTaken[k]};");
            s.Append($" solved in {SpMs / 1000.0:0.0} s; left on the old builder:");
            foreach (var kv in SpFallback) s.Append($" [{kv.Key}] {kv.Value};");
        }

        /// <summary>THE PAINT STAYS: stop lines, crosswalks and every mark (arrows, lane-use lines, yields) are drawn on their
        /// approach's ribbon, at the rule's (control) trims - a row may not pass the nearest of them: per edge end, the
        /// distance from the node to the nearest mark's near end (none within 60 m: no cap).</summary>
        /// <summary>PSX_CITY_SURVEYPATCH_HOLDPAINT=1: rows held before every mark (a patch only where no paint is: at a branch,
        /// almost none). Default off: the rows go where the survey is steady and the glyph marks inside (crosswalk bars,
        /// arrows, yield lines) are drawn on the patch itself (SpGlyphs); lane-use lines and the CitySignals stop bars are not.</summary>
        public static bool SpHoldPaint = System.Environment.GetEnvironmentVariable("PSX_CITY_SURVEYPATCH_HOLDPAINT") == "1";
        public static int SpGlyphPieces, SpGlyphSkipped, SpRowsOut; static readonly bool SpRowOutOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_ROWOUT") != "0";
        /// <summary>(PATCH-4) a convex polygon in (lat, s) clipped to s >= cut (keepAbove) or s <= cut.</summary>
        static List<Vector2> SpClipS(List<Vector2> p, float cut, bool keepAbove)
        {
            var o = new List<Vector2>(p.Count + 2);
            for (int i = 0; i < p.Count; i++)
            {
                var a = p[i]; var b = p[(i + 1) % p.Count];
                bool ia = keepAbove ? a.y >= cut : a.y <= cut, ib = keepAbove ? b.y >= cut : b.y <= cut;
                if (ia) o.Add(a);
                if (ia != ib && Mathf.Abs(b.y - a.y) > 1e-6f) o.Add(Vector2.Lerp(a, b, (cut - a.y) / (b.y - a.y)));
            }
            return o;
        }
        /// <summary>The glyph marks (MkGlyph: crosswalk bars, arrows, yield lines, ONLY) of each arm between its node and its
        /// row, at their own place and shape (their (lat, s) pieces), into throughStrips: cut into the patch.</summary>
        static void SpGlyphs(CityMap map, Trims trims, JunctionSurfaces.Built js, Vector3 origin)
        {
            if (!MarksOn) return;
            EnsureMarks(map, trims); if (trims.control != null) SpBendsFor(map, trims, js);
            foreach (var kv in js.rowOf)
            {
                var e = map.edges[kv.Key]; bool atA = js.nodes.Contains(e.a); rsOnAxis = spAxis.ContainsKey(e.index);
                float lo = atA ? 0f : e.length - kv.Value, hi = atA ? kv.Value : e.length; bool only = false;   // (LANES 12-25: only the crosswalks. Where the row lies nearer than the old mouth a crosswalk inside it was painted by nobody)
                if (SpOneLinesOn && trims.control != null) { float old7 = trims.control.TrimAt(e, atA ? e.a : e.b); if (old7 >= kv.Value) { if ((!CitySignals.CwAtPhotoOn || !SpWholeWalkOn) && pwPhase.Count == 0) continue; only = true; } else if (atA) lo = old7; else hi = e.length - old7; }   // (PATCH-7) as far as the old ribbon showed them
                var ms = MarksOf(e.index); if (ms == null) continue;
                foreach (var mk in ms)
                {
                    if (mk.style != MkGlyph || mk.pieces == null || ((only || spWalksOnly) && mk.what != "crosswalk" && mk.what != ProfileLine)) continue;
                    bool own145 = mk.what == ProfileLine; rsOnAxis = !own145 && spAxis.ContainsKey(e.index);   // (MEDIANS 145) a line from the profile is smooth as it is: neither bent nor laid along another axis
                    // (ROADSALL, 12-23) a crosswalk lies where the photograph has it, also within the old mouth: it was cut off along the old mouth's line, its bars shorter and shorter towards one kerb (n914)
                    float lo0 = lo, hi0 = hi; if (SpWholeWalkOn && mk.what == "crosswalk" || mk.what == ProfileLine) { if (atA) lo0 = 0f; else hi0 = e.length; }
                    if (Mathf.Max(mk.s0, mk.s1) <= lo0 + 0.01f || Mathf.Min(mk.s0, mk.s1) >= hi0 - 0.01f) continue;
                    foreach (var pc in mk.pieces)
                    {
                        if (pc == null || (pc.Length != 3 && pc.Length != 4)) { SpGlyphSkipped++; continue; }
                        float y0 = float.MaxValue, y1 = float.MinValue; foreach (var q in pc) { y0 = Mathf.Min(y0, q.y); y1 = Mathf.Max(y1, q.y); }
                        if (y1 <= lo0 || y0 >= hi0) continue;   // that piece lies on the ribbon: drawn there
                        int gk0 = throughStrips.Count;
                        if (y0 >= lo0 && y1 <= hi0) { RsPoly(origin, e, pc, mk.yellow); SpGlyphPieces++; for (int g2 = gk0; g2 < throughStrips.Count; g2++) throughStrips[g2].armA = e.index; if (!own145 && spBendHost != null && !spAxis.ContainsKey(e.index)) SpBendGlyphs(map, js, e, origin, gk0); continue; }
                        // (PATCH-4) a piece across the row: the ribbon draws its part beyond the row (its columns), the patch the
                        // part inside - clipped at the row, never both (n2198's doubled ONLY: the census's c3 / e3)
                        var cp = SpClipS(SpClipS(new List<Vector2>(pc), lo0, true), hi0, false);
                        for (int q = 1; q + 1 < cp.Count; q++) { RsPoly(origin, e, new[] { cp[0], cp[q], cp[q + 1] }, mk.yellow); SpGlyphPieces++; }
                        for (int g2 = gk0; g2 < throughStrips.Count; g2++) throughStrips[g2].armA = e.index; if (!own145 && spBendHost != null && !spAxis.ContainsKey(e.index)) SpBendGlyphs(map, js, e, origin, gk0);
                    }
                }
            }
            // (LANES 12-25) a crosswalk on a piece that lies inside the patch altogether: the piece has no row, so nobody painted it (York Road at n3050, NC 51 at n6806: the photograph's crosswalk stands there)
            if (CitySignals.CwAtPhotoOn && SpWholeWalkOn) foreach (int ei in js.inside)
            {
                var ms = js.rowOf.ContainsKey(ei) ? null : MarksOf(ei); if (ms == null) continue; rsOnAxis = spAxis.ContainsKey(ei); bool any = false;
                foreach (var mk in ms)
                {
                    if (mk.style != MkGlyph || mk.pieces == null || mk.what != "crosswalk" && (js.slip || mk.what != ProfileLine)) continue;
                    foreach (var pc in mk.pieces) { if (pc == null || (pc.Length != 3 && pc.Length != 4)) continue; int gk0 = throughStrips.Count; RsPoly(origin, map.edges[ei], pc, mk.yellow); SpGlyphPieces++; for (int g2 = gk0; g2 < throughStrips.Count; g2++) throughStrips[g2].armA = ei; any = true; }
                }
                if (any && spInnerSeen.Add(ei)) SpInnerBars++;
            }
            rsOnAxis = false;
        }
        static bool spWalksOnly;   // (tools: WalkPaintList)
        public static int SpInnerBars; static readonly HashSet<int> spInnerSeen = new HashSet<int>();
        /// <summary>THE STOP BARS ON THE PATCH: CitySignals lays each signal / STOP approach's bar at the road's height 3 cm
        /// up; on the patch (whose height is the junction's own surface) a bar can lie under the pavement. Each bar of a
        /// patched node that stands inside the patch is drawn again on the patch itself, at its own place and size
        /// (a.at, inL..inR across, BarM 0.45 m along, white), cut into the sheet; CitySignals is not edited.</summary>
        public static int SpBars; public static readonly bool SpWholeWalkOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_WHOLEWALK") != "0";
        /// <summary>Is this approach's bar painted into its patch (SpStopBars' own test)? PSX_CITY_SP_ONEBAR=0: both are drawn again.</summary>
        internal static bool SpPaintsBar(CityMap map, int node, int edge, float sStop)
        {
            if (!SpOneBarOn || !SurveyPatchOn || map == null) return false; var js = JunctionSurfaces.AtNode(node);
            if (js == null || !js.survey || !js.nodes.Contains(node)) return false; if (js.inside.Contains(edge)) return true;
            if (!js.rowOf.TryGetValue(edge, out float row)) return false; var e = map.edges[edge]; return (e.a == node ? sStop : e.length - sStop) < row;
        }
        static readonly bool SpOneBarOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_ONEBAR") != "0";
        static void SpStopBars(CityMap map, Trims trims, JunctionSurfaces.Built js, Vector3 origin)
        {
            var rule = trims.control ?? trims; spBarOf.Clear();
            foreach (var j in CitySignals.All(map, rule))
            {
                if (j.approaches == null) continue;
                foreach (var a in j.approaches)
                {
                    if (!js.nodes.Contains(a.node) || (!j.signal && a.ctl != 2)) continue; bool inIt = LineToBarOn && js.inside.Contains(a.edge);   // (LANES-144) a piece that lies inside the patch altogether: CitySignals leaves its bar to the patch (SpPaintsBar), and nobody painted it
                    if (!js.rowOf.TryGetValue(a.edge, out float row)) { if (!inIt) continue; }
                    var e = map.edges[a.edge]; float d = e.a == a.node ? a.sStop : e.length - a.sStop;
                    if (d >= row && !inIt) continue;   // on its ribbon: drawn there
                    float bL = a.inL, bR = a.inR; if (!OpBar(map, a, ref bL, ref bR)) continue;   // (MEDIANS 145) CityMeshes.OnePaint.cs
                    RsPaintU(e, false, out int slot, out float uR, out float uL);
                    var r = a.Right; var at0 = a.at; Vector2 oa = default; bool hk9 = spAxis.TryGetValue(a.edge, out var ax) && d < ax.h; if (hk9) { at0 = SpAxisAt(ax, d, out oa); r = new Vector2(-oa.y, oa.x); }   // (ROADSALL: a hooked half's bar, square to its lines; travel is into the node)
                    var nl = new Vector2(-r.y, r.x).normalized;
                    var st = throughPool.Count > 0 ? throughPool.Pop() : new ThroughStrip(); st.armA = a.edge; st.armB = -1;
                    st.half = 0.225f; st.slot = slot; st.uR = uR; st.uL = uL;
                    var p0 = at0 + r * bL; var p1 = at0 + r * bR;
                    // (a hooked half before a crosswalk: the bar stays parallel to the crosswalk, on its old line, and reaches over the lanes where they lie now, n4080)
                    if (hk9 && j.walks && Mathf.Abs(Vector2.Dot(oa, a.u)) > 0.82f) { float c0 = Vector2.Dot(a.at, a.u), w9 = Vector2.Dot(oa, a.u); p0 += oa * ((c0 - Vector2.Dot(p0, a.u)) / w9); p1 += oa * ((c0 - Vector2.Dot(p1, a.u)) / w9); var r9 = (p1 - p0).normalized; nl = new Vector2(-r9.y, r9.x); }
                    var q0 = new Vector2(p0.x - origin.x, p0.y - origin.z); var q1 = new Vector2(p1.x - origin.x, p1.y - origin.z);
                    st.c.Add(q0); st.c.Add(q1); st.n.Add(nl); st.n.Add(nl); st.v.Add(0f); st.v.Add(0f); st.paint.Add(true);
                    st.x0 = Mathf.Min(q0.x, q1.x) - 0.5f; st.x1 = Mathf.Max(q0.x, q1.x) + 0.5f; st.z0 = Mathf.Min(q0.y, q1.y) - 0.5f; st.z1 = Mathf.Max(q0.y, q1.y) + 0.5f;
                    throughStrips.Add(st); SpBars++; spBarOf[a.edge] = (q0, q1);
                }
            }
        }
        static Trims spCapFor; static readonly Dictionary<long, float> spCap = new Dictionary<long, float>();
        public static int SpCapped, SpCapRelaxed, SpJogs, SpOrderFixed, SpClusters, SpBeyond, SpWedgeOut, SpDividedOk, SpRoomOut; public static float SpJogMax;
        static void SpCapPut(CityMap.Edge e, bool atA, float d) { if (d < 0f || d > 60f) return; long key = ((long)e.index << 1) | (atA ? 0L : 1L); if (!spCap.TryGetValue(key, out float o) || d < o) spCap[key] = d; }
        static void SpCapEnsure(CityMap map, Trims t)
        {
            if (ReferenceEquals(spCapFor, t)) return;
            spCapFor = t; spCap.Clear();
            EnsureMarks(map, t);
            foreach (var kv in Marks)
                foreach (var mk in kv.Value)
                {
                    if (mk.edge < 0 || mk.edge >= map.edges.Length) continue;
                    var e = map.edges[mk.edge]; float lo = Mathf.Min(mk.s0, mk.s1), hi = Mathf.Max(mk.s0, mk.s1);
                    SpCapPut(e, true, lo); SpCapPut(e, false, e.length - hi);
                }
            foreach (var j in CitySignals.All(map, t))
                if (j.approaches != null)
                    foreach (var a in j.approaches) { var e = map.edges[a.edge]; bool atA = e.a == a.node; SpCapPut(e, atA, (atA ? a.sStop : e.length - a.sStop) - 0.6f); }
            foreach (var cw in CitySignals.Crosswalks(map, t))
            {
                var e = map.edges[cw.edge]; bool atA = e.a == cw.node;
                float d0 = atA ? cw.sNear : e.length - cw.sNear, d1 = atA ? cw.sFar : e.length - cw.sFar;
                SpCapPut(e, atA, Mathf.Min(d0, d1) - CitySignals.CpLeanOf(map, cw));
            }
        }
        static float SpCapOf(CityMap.Edge e, int node) => spCap.TryGetValue(((long)e.index << 1) | (e.a == node ? 0L : 1L), out float d) ? d : float.MaxValue;

        // (PATCH-4) rows beyond the disc from county_walks: OFF (n4805 built a hole between a one-way pair); PSX_CITY_SP_BEYOND=1 to try
        public static bool SpThruOld = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_THRUROW") != "1";
        public static bool SpBeyondOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_BEYOND") == "1";
        static JunctionSurfaces.Built SpTry(CityMap map, Trims t, int n)
        {
            SpCapEnsure(map, t);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var tr = JoTruthSource?.Invoke(n);
            int kind = tr != null ? tr.kind : -1;
            JunctionSurfaces.Built b = null; string why;
            { var b8 = SpTrySlip(map, t, n); if (b8 != null) { SpMs += sw.Elapsed.TotalMilliseconds; if (SpLogOn) Debug.Log($"[SurveyPatch] n{n} slip junction patched: {SpInfo[n]}"); return b8; } }
            try
            {
                b = SpSolve(map, t, n, tr, out why);
                // (PATCH-4) no row clear inside the survey's disc: try again with the rows allowed beyond it (county_walks)
                // (ROADSALL) again with a divided road's median side as its own edge
                if (SpGen8On && b == null) { var b2 = SpSolve(map, t, n, tr, out _, false, null, true); if (b2 != null) { b = b2; SpOwnSide++; SpWhere.Remove(n); if (SpInfo.TryGetValue(n, out var i8)) SpInfo[n] = "[OWN MEDIAN SIDE] " + i8; } }
                if (SpBeyondOn && b == null && why != null && why.StartsWith("no row clear")) { var b2 = SpSolve(map, t, n, tr, out string why2, true); if (b2 != null) { b = b2; SpBeyond++; if (SpInfo.TryGetValue(n, out var i0)) SpInfo[n] = "[BEYOND THE DISC] " + i0; } else why = why2 + " (rows beyond the disc tried)"; }
            }
            catch (System.Exception ex) { why = "exception " + ex.GetType().Name; if (SpLogOn) Debug.LogException(ex); }
            SpMs += sw.Elapsed.TotalMilliseconds;
            if (b == null && t.ClusterOfNode(n) != null) { SpClusterWhy.TryGetValue(why ?? "?", out int cw); SpClusterWhy[why ?? "?"] = cw + 1; }
            if (b == null) { SpWhy[n] = why; SpFall(kind, why); string ek = SpKindOf(kind) + ": " + why; SpExample.TryGetValue(ek, out var ex0); if (ex0 == null || ex0.Length < 40) SpExample[ek] = (ex0 == null ? "" : ex0 + " ") + "n" + n; if (SpDiagNodes.Contains(n)) SpDiag[n] = (SpDiag.TryGetValue(n, out var d0) ? d0 : "") + "  FALLS BACK: " + why + "\n"; if (SpLogOn) Debug.Log($"[SurveyPatch] n{n} {SpKindOf(kind)} falls back: {why}"); return null; }
            SpTaken[SpK(kind)]++;
            if (SpLogOn) Debug.Log($"[SurveyPatch] n{n} {SpKindOf(kind)} patched: {SpInfo[n]}");
            return b;
        }

        struct SpHit { public bool ok; public float d; public int ring, seg; public float u; public Vector2 p; }

        /// <summary>The first crossing of the ray p + d*s (0 &lt; s &lt; SpRayM) with any of the rings.</summary>
        static SpHit SpRay(List<List<Vector2>> rings, Vector2 p, Vector2 d)
        {
            var h = new SpHit { d = float.MaxValue };
            for (int r = 0; r < rings.Count; r++)
            {
                var ring = rings[r]; int m = ring.Count;
                for (int i = 0; i < m; i++)
                {
                    var a = ring[i]; var b = ring[(i + 1) % m]; var e = b - a;
                    float den = d.x * e.y - d.y * e.x; if (Mathf.Abs(den) < 1e-9f) continue;
                    var ap = a - p;
                    float s = (ap.x * e.y - ap.y * e.x) / den, u = (ap.x * d.y - ap.y * d.x) / den;
                    if (s <= 1e-4f || s >= SpRayM || u < 0f || u > 1f) continue;
                    if (s < h.d) { h.d = s; h.ring = r; h.seg = i; h.u = u; h.p = p + d * s; h.ok = true; }
                }
            }
            return h;
        }

        static bool SpSegX(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            float d1 = SpCross(b - a, c - a), d2 = SpCross(b - a, d - a), d3 = SpCross(d - c, a - c), d4 = SpCross(d - c, b - c);
            return ((d1 > 0f) != (d2 > 0f)) && ((d3 > 0f) != (d4 > 0f));
        }
        static float SpCross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
        static float SpArea(List<Vector2> p) { float s = 0f; for (int i = 0; i < p.Count; i++) { var a = p[i]; var b = p[(i + 1) % p.Count]; s += a.x * b.y - b.x * a.y; } return 0.5f * s; }

        /// <summary>(ROADSALL, 12-23) A RAILWAY BESIDE THE JUNCTION IS NO REASON TO GO WITHOUT A PATCH. Streetcar rails lie in the street, flush on whatever pavement
        /// the tile draws; a real railway within 30 m that does not touch the patch is out of its way. Only where a real railway crosses the patch, or passes within
        /// 2.5 m of it, the junction keeps the old builder (the track keeps its grade, the pavement comes to it). Solver only; PSX_CITY_SP_RAIL=0: the old 30 m.</summary>
        public static readonly bool SpRailOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_RAIL") != "0";
        public static int SpRailBeside, SpRailIn;
        static bool SpRailAcross(JunctionSurfaces.Built b)
        {
            var ways = CityRail.Ways; var o = b.res.outline; if (ways == null || o.Count < 3) return false; var lo = o[0]; var hi = o[0]; foreach (var p in o) { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); } lo += b.origin; hi += b.origin; const float R = 2.5f; bool near = false;
            foreach (var w in ways)
            {
                if (w == null || w.pts == null || w.kind == CityRail.KTram || w.bridge || w.tunnel || !w.Drawn || w.max.x < lo.x - 30f || w.min.x > hi.x + 30f || w.max.y < lo.y - 30f || w.min.y > hi.y + 30f) continue;
                for (int k = 0; k + 1 < w.pts.Length; k++)
                {
                    var a = w.pts[k]; var c = w.pts[k + 1]; float len = (c - a).magnitude; int m = Mathf.Max(1, Mathf.CeilToInt(len));
                    for (int q = 0; q <= m; q++)
                    {
                        var p = Vector2.Lerp(a, c, q / (float)m); if (p.x < lo.x - 30f || p.x > hi.x + 30f || p.y < lo.y - 30f || p.y > hi.y + 30f) continue; near = true;
                        if (p.x < lo.x - R || p.x > hi.x + R || p.y < lo.y - R || p.y > hi.y + R) continue; p -= b.origin; if (JunctionOutline.InPoly(o, p)) return true;
                        for (int i = 0; i < o.Count; i++) { var u = o[i]; var uv = o[(i + 1) % o.Count] - u; float l2 = uv.sqrMagnitude, t = l2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - u, uv) / l2) : 0f; if ((u + uv * t - p).sqrMagnitude < R * R) return true; }
                    }
                }
            }
            if (near) SpRailBeside++; return false;
        }
        static JunctionSurfaces.Built SpSolve(CityMap map, Trims t, int n, TruthRings tr, out string why, bool beyond = false, SpExt ext = null, bool own8 = false)
        {
            var b = SpSolve0(map, t, n, tr, out why, beyond, ext, own8); if (b != null && SpRailOn && SpRailAcross(b)) { SpRailIn++; why = "a railway across the junction"; return null; } return b;
        }
        static JunctionSurfaces.Built SpSolve0(CityMap map, Trims t, int n, TruthRings tr, out string why, bool beyond, SpExt ext, bool own8)
        {
            why = null;
            if (tr == null) { why = "no survey record"; return null; }
            // (quality 3, "openings do not match the arms", is tried: a shallow branch shares its host's mouth; the rows decide)
            if ((tr.qualityCode != 0 && tr.qualityCode != 3) || tr.pave == null || tr.pave.Count < 3)
            {
                why = tr.qualityCode == 1 ? "survey: no county polygon" : tr.qualityCode == 2 ? "survey: misaligned" : tr.qualityCode == 3 ? "survey: its openings do not match the arms" : "survey: no pavement ring at the node";
                return null;
            }
            // (PATCH-4) A CLUSTER of map nodes is ONE patch, solved at its lowest node on that node's survey (every member inside it)
            var cl = t.ClusterOfNode(n);
            var cset = new HashSet<int>(); if (ext != null) foreach (int m in ext.nodes) cset.Add(m); else if (cl != null) foreach (int m in cl.nodes) cset.Add(m); else cset.Add(n);
            int real = 0;
            foreach (int mm in cset)
            foreach (int ei in map.nodeEdges[mm])
            {
                var e = map.edges[ei];
                if (cset.Contains(e.a) && cset.Contains(e.b) && e.a != e.b) continue;   // a link inside the cluster: the patch paves it
                if (e.a == e.b) { why = "a loop edge"; return null; }
                if (e.roundabout) { why = "a roundabout"; return null; }
                if (e.bridge || e.tunnel) { why = "a bridge or tunnel arm"; return null; }
                real++;
            }
            foreach (int mm in cset)
            {
                if (t.bulb != null && t.bulb[mm]) { why = "a dead-end bulb"; return null; }
                if (LineModel.IsRefugeNode(mm)) { why = "a refuge island"; return null; }
                if (FanOnStructure(map, t, mm)) { why = "on a structure"; return null; }
                if (!SpRailOn && RailNear(map.nodes[mm], JoRailM)) { why = "a railway within 30 m"; return null; }
                if (ext != null) { if (!JunctionOutline.InPoly(tr.pave, map.nodes[mm]) || (map.nodes[mm] - tr.at).magnitude > tr.discR - 8f) { why = "a slip road's end off the survey"; return null; } continue; }
                if (mm != n && (!JunctionOutline.InPoly(tr.pave, map.nodes[mm]) || (map.nodes[mm] - map.nodes[n]).magnitude > (tr.discR > 5f ? tr.discR : 30f) - 8f)) { why = "a cluster wider than its survey"; return null; }
            }
            int NodeOf(CityMap.Edge e) => cset.Contains(e.a) ? e.a : e.b;
            joCluster.Clear(); foreach (int mm in cset) joCluster.Add(mm);
            JunctionSurfaces.BuildCluster(map, joCluster, null, (e, node) => e.a == node ? t.atA[e.index] : t.atB[e.index], out var arms, out _, out var origin, SpCapM);
            if (arms.Count != real) { why = "an arm too short to measure"; return null; }
            int na = arms.Count;
            // anticlockwise by heading (12 m out), as JunctionOutline.Solve sorts arms that start together
            var ang = new Dictionary<JunctionOutline.Arm, float>();
            foreach (var a in arms) { var h = a.C[Mathf.Min(a.C.Count - 1, 24)] - a.C[0]; ang[a] = Mathf.Atan2(h.y, h.x); }
            // (ROADSALL) the survey's disc stands on the main junction of a slip junction, not on its lowest node
            var dc = ext != null ? tr.at - origin : Vector2.zero;
            if (ext != null)
            {
                // the arms start far apart: in the order they cross one circle round them all
                var cen = Vector2.zero; foreach (int mm in cset) cen += map.nodes[mm] - origin; cen /= cset.Count; float R0 = 0f; foreach (int mm in cset) R0 = Mathf.Max(R0, (map.nodes[mm] - origin - cen).magnitude); R0 += 12f;
                foreach (var a in arms) { var h = a.C[a.C.Count - 1] - cen; foreach (var p in a.C) if ((p - cen).magnitude >= R0) { h = p - cen; break; } ang[a] = Mathf.Atan2(h.y, h.x); }
            }
            arms.Sort((p, q) => ang[p].CompareTo(ang[q]));
            // the survey about the node: ring 0 the edge of pavement (anticlockwise), then its holes
            var rings = new List<List<Vector2>>();
            var outer = new List<Vector2>(tr.pave.Count); foreach (var p in tr.pave) outer.Add(p - origin);
            if (SpArea(outer) < 0f) outer.Reverse();
            rings.Add(outer);
            foreach (var hh in tr.holes) { var l = new List<Vector2>(hh.Count); foreach (var p in hh) l.Add(p - origin); if (l.Count >= 3) { if (SpShiftOn && SpArea(l) > 0f) l.Reverse(); rings.Add(l); } }   // (PATCH-7: islands clockwise, the pavement on the left all along)
            float disc = tr.discR > 5f ? tr.discR : 30f;
            float St = JunctionOutline.Step;
            int steadyK = Mathf.RoundToInt(SpSteadyM / St);
            // per arm and station: the surveyed edges left and right of its line
            bool pcwk = beyond && SwdLoad(map);
            var hl = new SpHit[na][]; var hr = new SpHit[na][];
            // (ROADSALL) THE MEDIAN SIDE OF A DIVIDED ROAD'S HALF IS ITS OWN EDGE (own8): the survey paves on across the opening to the far
            // half's kerb, or draws no narrow median at all; what lies between the halves is the median builder's
            var med8 = new int[na]; if (own8) for (int i = 0; i < na; i++) { var e8 = map.edges[arms[i].id]; if (e8.oneway && !e8.link && HasTwin(map, e8)) med8[i] = arms[i].fromA ? 1 : -1; }
            var nl = new Vector2[na][];
            for (int i = 0; i < na; i++)
            {
                var a = arms[i]; int m = a.C.Count;
                hl[i] = new SpHit[m]; hr[i] = new SpHit[m]; nl[i] = new Vector2[m];
                for (int k = 0; k < m; k++)
                {
                    var tg = (a.C[Mathf.Min(k + 1, m - 1)] - a.C[Mathf.Max(k - 1, 0)]).normalized;
                    var left = new Vector2(-tg.y, tg.x); nl[i][k] = left;
                    var c = a.C[k];
                    if ((c - dc).magnitude > disc - 0.5f)
                    {
                        // (PATCH-4) BEYOND THE DISC: the surveyed edge from county_walks (per edge side every 10 m), so a row can
                        // stand where the arms have parted even when that is outside the survey's disc
                        if (pcwk)
                        {
                            var e0 = map.edges[a.id]; float sE = a.fromA ? k * St : e0.length - k * St;
                            float dl = SpPcwk(e0, sE, a.fromA ? 1 : -1), dr = SpPcwk(e0, sE, a.fromA ? -1 : 1);
                            if (!float.IsNaN(dl) && !float.IsNaN(dr) && dl > 0.5f && dr > 0.5f && dl < SpRayM && dr < SpRayM)
                            {
                                hl[i][k] = new SpHit { ok = true, d = dl, ring = -1, p = c + left * dl };
                                hr[i][k] = new SpHit { ok = true, d = dr, ring = -1, p = c - left * dr };
                            }
                        }
                        continue;
                    }
                    bool inside = JunctionOutline.InPoly(outer, c);
                    for (int r = 1; r < rings.Count && inside; r++) if (JunctionOutline.InPoly(rings[r], c)) inside = false;
                    if (!inside) continue;
                    hl[i][k] = SpRay(rings, c, left); hr[i][k] = SpRay(rings, c, -left);
                    // the disc's arc is the data's cut, not a kerb: a ray ending there has found no edge
                    if (hl[i][k].ok && (hl[i][k].p - dc).magnitude > disc - 0.3f) hl[i][k].ok = false;
                    if (hr[i][k].ok && (hr[i][k].p - dc).magnitude > disc - 0.3f) hr[i][k].ok = false;
                    if (med8[i] > 0) hl[i][k] = new SpHit { ok = true, ring = -2, d = (a.L[k] - c).magnitude, p = a.L[k] }; else if (med8[i] < 0) hr[i][k] = new SpHit { ok = true, ring = -2, d = (a.R[k] - c).magnitude, p = a.R[k] };
                }
            }
            // no other arm across a row: its line, its ribbon's borders (every 1 m); 'skip' = a neighbour it shares its pavement with
            var armHalf = new float[na];
            for (int i = 0; i < na; i++) { float h = 0f; var a = arms[i]; for (int k = 0; k < a.C.Count; k += 4) h = Mathf.Max(h, Mathf.Max((a.L[k] - a.C[k]).magnitude, (a.R[k] - a.C[k]).magnitude)); armHalf[i] = h; }
            var qMax = new int[na];
            for (int i = 0; i < na; i++) { int q = 0; while (q + 1 < arms[i].C.Count && (arms[i].C[q] - dc).magnitude < disc + 8f) q++; qMax[i] = q; }
            bool CrossesArm(Vector2 s0, Vector2 s1, int j)
            {
                var b = arms[j];
                float x0 = Mathf.Min(s0.x, s1.x), x1 = Mathf.Max(s0.x, s1.x), y0 = Mathf.Min(s0.y, s1.y), y1 = Mathf.Max(s0.y, s1.y);
                for (int q = 0; q + 2 <= qMax[j]; q += 2)
                {
                    // a quick reject: the three borders' 1 m pieces lie within the arm's half width of its line
                    var cc = b.C[q]; float hw = armHalf[j] + 1.2f;
                    if (cc.x + hw < x0 || cc.x - hw > x1 || cc.y + hw < y0 || cc.y - hw > y1) continue;
                    if (SpSegX(s0, s1, b.C[q], b.C[q + 2]) || SpSegX(s0, s1, b.L[q], b.L[q + 2]) || SpSegX(s0, s1, b.R[q], b.R[q + 2])) return true;
                }
                return false;
            }
            // (ROADSALL) nor a road that lies wholly inside a slip junction (its legs, the slip): a row's edge behind the start of a road is not clear of it
            var in8 = new List<(Vector2 a, Vector2 b)>();
            if (ext != null)
                foreach (int mm in cset) foreach (int ei in map.nodeEdges[mm])
                {
                    var e = map.edges[ei]; if (e.a != mm || e.a == e.b || !cset.Contains(e.b)) continue;
                    int q8 = Mathf.Max(1, Mathf.CeilToInt(e.length / 2f)); var p8 = e.PointAt(0f) - origin; for (int q = 1; q <= q8; q++) { var c8 = e.PointAt(e.length * q / q8) - origin; in8.Add((p8, c8)); p8 = c8; }
                }
            bool CrossesInside(Vector2 s0, Vector2 s1)
            {
                float x0 = Mathf.Min(s0.x, s1.x), x1 = Mathf.Max(s0.x, s1.x), y0 = Mathf.Min(s0.y, s1.y), y1 = Mathf.Max(s0.y, s1.y);
                foreach (var (p, q) in in8) if (Mathf.Max(p.x, q.x) >= x0 && Mathf.Min(p.x, q.x) <= x1 && Mathf.Max(p.y, q.y) >= y0 && Mathf.Min(p.y, q.y) <= y1 && SpSegX(s0, s1, p, q)) return true;
                return false;
            }
            var shared = new bool[na];   // the corner between arm i and arm i+1 is one shared pavement inside the disc
            var clr = new sbyte[na][]; for (int i = 0; i < na; i++) clr[i] = new sbyte[arms[i].C.Count];
            bool Clear(int i, int k) { if (clr[i][k] == 0) clr[i][k] = (sbyte)(ClearRaw(i, k) ? 1 : -1); return clr[i][k] > 0; }
            bool ClearRaw(int i, int k)
            {
                var a = arms[i];
                if (in8.Count > 0 && CrossesInside(hr[i][k].p, hl[i][k].p)) return false;
                for (int j = 0; j < na; j++)
                {
                    if (j == i) continue;
                    if (CrossesArm(a.R[k], a.L[k], j)) return false;
                    bool sk = (j == (i + 1) % na && shared[i]) || (j == (i - 1 + na) % na && shared[(i - 1 + na) % na]);
                    if (!sk && CrossesArm(hr[i][k].p, hl[i][k].p, j)) return false;
                }
                return true;
            }
            // SHARED PAVEMENT: two neighbouring arms whose surveyed pavement never parts inside the disc (a fork's two roads)
            // are one arm for the rows: square rows at one distance on both, the gap between their ribbons open pavement
            if (na >= 3)
                for (int i = 0; i < na; i++)
                {
                    int j = (i + 1) % na; int valid = 0, parted = 0;
                    var a = arms[i];
                    for (int k = 4; k < a.C.Count; k += 2) { if (!hl[i][k].ok || !hr[i][k].ok || (in8.Count > 0 && CrossesInside(hr[i][k].p, hl[i][k].p))) continue; valid++; if (!CrossesArm(hr[i][k].p, hl[i][k].p, j)) parted++; }
                    var b = arms[j]; int valid2 = 0, parted2 = 0;
                    for (int k = 4; k < b.C.Count; k += 2) { if (!hl[j][k].ok || !hr[j][k].ok || (in8.Count > 0 && CrossesInside(hr[j][k].p, hl[j][k].p))) continue; valid2++; if (!CrossesArm(hr[j][k].p, hl[j][k].p, i)) parted2++; }
                    shared[i] = valid >= 4 && valid2 >= 4 && (parted == 0 || parted2 == 0);
                }
            for (int i = 0; i < na; i++) if (shared[i] && shared[(i + 1) % na]) { why = "three arms share one pavement inside the disc"; return null; }
            var dividedPair = new bool[na];
            // (PATCH-2) a divided road's two one-way carriageways are not a fork sharing its pavement: their median and lanes are the
            // map's (n1555, n8338, n11932, n762 grew game pavement the survey lacks): the node stays on the old builder
            for (int i = 0; i < na; i++)
            {
                if (!shared[i]) continue;
                var ea = map.edges[arms[i].id]; var eb = map.edges[arms[(i + 1) % na].id];
                // one carriageway into the node and one out of it, side by side: the two halves of a divided road (a split or a
                // merge of one-ways, both the same way, is a fork and stays)
                bool divided = ea.oneway && eb.oneway && ((ea.b == NodeOf(ea)) != (eb.b == NodeOf(eb)));
                // ...except where a two-way road BECOMES divided (three arms: the two-way one opposite the pair): there the
                // carriageways do share one pavement up to the median's nose (n9953, n12663, n7329, n8760)
                if (divided && na == 3 && (tr.kind == 1 || tr.kind == 4))   // the survey sees a branch or a split there, not a T
                {
                    var ec = map.edges[arms[(i + 2) % na].id];
                    var mid = (OutDir(ea, NodeOf(ea)) + OutDir(eb, NodeOf(eb))).normalized;
                    if (!ec.oneway && Vector2.Dot(OutDir(ec, NodeOf(ec)), mid) < -0.7f) divided = false;
                }
                if (divided) dividedPair[i] = true;
            }
            // (ROADSALL) own8: two halves side by side: a pair, its median between; one half running through: its own edge from row to row
            var pair8 = new bool[na]; var run8 = new bool[na];
            for (int i = 0; i < na; i++)
            {
                int j = (i + 1) % na; if (med8[i] <= 0 || med8[j] >= 0) continue;
                Vector2 di = (arms[i].C[arms[i].C.Count - 1] - arms[i].C[0]).normalized, dj = (arms[j].C[arms[j].C.Count - 1] - arms[j].C[0]).normalized; float cs = Vector2.Dot(di, dj);
                if (cs > 0.5f) pair8[i] = shared[i] = dividedPair[i] = true; else if (cs < -0.3f && NodeOf(map.edges[arms[i].id]) == NodeOf(map.edges[arms[j].id])) run8[i] = true;
            }
            // (ROADSALL) in a slip junction a divided road's two halves start at different nodes: the station of the one opposite the other's
            int OppOf(int i, int j, int k)
            {
                if (arms[i].C.Count == 0) return k;
                if (NodeOf(map.edges[arms[i].id]) == NodeOf(map.edges[arms[j].id]) || ext == null) return k;
                var c = arms[i].C[k]; int bk = 0; float bd = float.MaxValue; for (int q = 0; q < arms[j].C.Count; q++) { float d = (arms[j].C[q] - c).sqrMagnitude; if (d < bd) { bd = d; bk = q; } } return bk;
            }
            for (int i = 0; i < na; i++) System.Array.Clear(clr[i], 0, clr[i].Length);
            var rowK = new int[na]; var nbL = new int[na]; var nbR = new int[na];
            var info = new System.Text.StringBuilder();
            if (SpDiagNodes.Contains(n))
            {
                var dg = new System.Text.StringBuilder($"[SurveyPatch] DIAG n{n} disc {disc:0.0} m, ring {outer.Count} points, {rings.Count - 1} holes, shared corners {string.Join(",", System.Linq.Enumerable.Select(System.Linq.Enumerable.Range(0, na), q => shared[q] ? "Y" : "n"))}\n");
                for (int i = 0; i < na; i++)
                {
                    var a = arms[i]; dg.Append($"  arm {i} e{a.id} '{a.name}' heading {ang[a] * Mathf.Rad2Deg:0} deg, {a.C.Count * St:0} m:");
                    for (int k = 0; k < a.C.Count; k += 4)
                        dg.Append(hl[i][k].ok && hr[i][k].ok ? $" {k * St:0}:{hl[i][k].d:0.0}/{hr[i][k].d:0.0}({(a.L[k] - a.C[k]).magnitude:0.0}/{(a.R[k] - a.C[k]).magnitude:0.0}){(Clear(i, k) ? "" : "x")}r{hl[i][k].ring}{hr[i][k].ring}" : $" {k * St:0}:-");
                    dg.Append('\n');
                }
                Debug.Log(dg.ToString()); SpDiag[n] = dg.ToString();
            }
            var maxOk = new int[na]; var edgeRow = new bool[na]; var capK = new int[na];
            for (int i = 0; i < na; i++) { float cd = SpHoldPaint ? SpCapOf(map.edges[arms[i].id], NodeOf(map.edges[arms[i].id])) - 0.05f : float.MaxValue; capK[i] = cd > 1e5f ? arms[i].C.Count - 3 : Mathf.Min(arms[i].C.Count - 3, Mathf.FloorToInt(cd / St)); }
            var clearMemo = new sbyte[na][];
            for (int i = 0; i < na; i++)
            {
                var a = arms[i]; int m = a.C.Count; int found = -1;
                clearMemo[i] = new sbyte[m]; int ii = i;
                bool Cl(int k) { if (clearMemo[ii][k] == 0) clearMemo[ii][k] = (sbyte)(Clear(ii, k) ? 1 : -1); return clearMemo[ii][k] > 0; }
                bool useL = !shared[i], useR = !shared[(i - 1 + na) % na];
                int Steady(float tol, int kLim)
                {
                    int hit = -1;
                    for (int k = Mathf.CeilToInt(SpMinRowM / St); k + steadyK < m - 2 && k <= Mathf.Min(capK[ii], kLim) && hit < 0; k++)
                    {
                        if (!hl[ii][k].ok || !hr[ii][k].ok) continue;
                        bool steady = true;
                        for (int j = k; j <= k + steadyK && steady; j++)
                            steady = hl[ii][j].ok && hr[ii][j].ok && (!useL || Mathf.Abs(hl[ii][j].d - hl[ii][k].d) < tol) && (!useR || Mathf.Abs(hr[ii][j].d - hr[ii][k].d) < tol);
                        if (!steady) continue;
                        bool clear = true;
                        for (int j = k; j <= k + steadyK && clear; j += 2) clear = Cl(j);
                        if (clear) hit = k;
                    }
                    return hit;
                }
                // (PATCH-7) the nearest steady station within 45 m (a looser reading before a farther row: a patch is a junction,
                // not a street), else the first station clear of the others from there on: the offset rule (SpShiftRun) carries what
                // is left, so a row need not stand at the disc's edge
                if (SpShiftOn)
                {
                    int k45 = Mathf.RoundToInt(45f / St);
                    found = Steady(SpSteadyTol, k45); if (found < 0) found = Steady(0.7f, k45); if (found < 0) found = Steady(SpSteadyTol, 100000);
                    for (int k = Mathf.CeilToInt(SpMinRowM / St); found < 0 && k + 6 < m - 2 && k <= capK[i]; k++)
                    {
                        bool cl3 = true; for (int j = k; j <= k + 6 && cl3; j += 2) cl3 = hl[i][j].ok && hr[i][j].ok && Cl(j);
                        if (cl3) { found = k; edgeRow[i] = true; }
                    }
                }
                else found = Steady(SpSteadyTol, 100000);
                maxOk[i] = -1;
                // (1 m short of the arm's end: the far junction's trim stands there)
                for (int k = Mathf.Min(m - 3, capK[i]); k >= Mathf.CeilToInt(SpMinRowM / St) && maxOk[i] < 0; k--) if (hl[i][k].ok && hr[i][k].ok && Cl(k)) maxOk[i] = k;
                // (a capped arm: its row before its stop line / paint, where only its own ribbon need be clear of the others)
                if (found < 0 && maxOk[i] < 0 && capK[i] < m - 3)
                    for (int k = capK[i]; k >= Mathf.CeilToInt(SpMinRowM / St) && maxOk[i] < 0; k--)
                    {
                        if (!hl[i][k].ok || !hr[i][k].ok) continue;
                        bool rc = true; for (int j = 0; j < na && rc; j++) if (j != i) rc = !CrossesArm(a.R[k], a.L[k], j);
                        if (rc) { maxOk[i] = k; SpCapRelaxed++; }
                    }
                if (found < 0)
                {
                    // NOT STEADY INSIDE THE DISC (a branch's edge tapering all the way, a curve): the row stands at the farthest
                    // clear station the survey reaches (inside its disc) and the mismatch there is blended, never refused
                    found = maxOk[i]; edgeRow[i] = found >= 0;
                }
                if (found < 0)
                {
                    // which arms bar the stations the survey reaches
                    int kf = -1; for (int k = 0; k < m; k++) if (hl[i][k].ok && hr[i][k].ok) kf = k;
                    string by = ""; if (kf >= 0) for (int j = 0; j < na; j++) if (j != i && (CrossesArm(a.R[kf], a.L[kf], j) || CrossesArm(hr[i][kf].p, hl[i][kf].p, j))) by += " e" + arms[j].id;
                    SpWhere[n] = $"e{a.id} last station {kf * St:0.0} m{(kf >= 0 ? $" survey L {hl[i][kf].d:0.0} R {hr[i][kf].d:0.0}" : "")} ribbon L {(a.L[0] - a.C[0]).magnitude:0.0} R {(a.R[0] - a.C[0]).magnitude:0.0} barred by{by}";
                }
                if (found < 0) { why = capK[i] < a.C.Count - 3 ? "no row clear of the other arms before the arm's stop line or paint" : "no row clear of the other arms inside the survey's disc"; return null; }
                if (capK[i] < a.C.Count - 3 && found >= capK[i] - 1) SpCapped++;
                // (PATCH-5) never inside the rule's own trim: a row nearer the node than the old junction's mouth shows ribbon
                // there with its lines switched off (the crosswalk / mouth gaps) - the census's ghost lines (bleed)
                if (SpRowToTrimOn)
                {
                    var eR0 = map.edges[a.id]; float oldT = t.TrimAt(eR0, NodeOf(eR0));
                    int kT = Mathf.CeilToInt(oldT / St);
                    if (found < kT)
                    {
                        int k2 = -1; for (int k = kT; k <= maxOk[i] && k2 < 0; k++) if (hl[i][k].ok && hr[i][k].ok && Cl(k)) k2 = k;
                        if (k2 >= 0) { found = k2; SpRowToTrim++; }
                    }
                }
                // (ROADSALL, 12-23) a row in the flare of a corner, where the survey lies over 5 m off the ribbon, cost the whole junction its patch (52 of the 85 that fell out on
                // the photographs' lane plan): the row goes out to the first clear station where the two agree. PSX_CITY_SP_ROWOUT=0: refused as before
                if (SpRowOutOn && SpShiftOn && found >= 0)
                {
                    float Off9(int k) => Mathf.Max(useL ? Mathf.Abs(hl[ii][k].d - (a.L[k] - a.C[k]).magnitude) : 0f, useR ? Mathf.Abs(hr[ii][k].d - (a.R[k] - a.C[k]).magnitude) : 0f);
                    if (Off9(found) > 4.95f) for (int k = found + 1; k <= maxOk[i]; k++) if (hl[i][k].ok && hr[i][k].ok && Cl(k) && Off9(k) < 4.5f) { found = k; edgeRow[i] = true; SpRowsOut++; break; }
                }
                // (PATCH-7) never across a painted glyph (a crosswalk's bars, an arrow, ONLY - n1238's crosswalk came out in halves): out past it
                if (SpShiftOn && found >= 0)
                {
                    var eG = map.edges[a.id]; bool atG = eG.a == NodeOf(eG); var msG = MarksOf(eG.index);
                    for (int pass = 0; pass < 6 && msG != null; pass++)
                    {
                        float rowM = found * St, to = -1f;
                        foreach (var mk in msG)
                        {
                            if (mk.style != MkGlyph) continue; float d0 = atG ? Mathf.Min(mk.s0, mk.s1) : eG.length - Mathf.Max(mk.s0, mk.s1), d1 = atG ? Mathf.Max(mk.s0, mk.s1) : eG.length - Mathf.Min(mk.s0, mk.s1);
                            if (d0 - 0.25f < rowM && d1 + 0.25f > rowM) to = Mathf.Max(to, d1 + 0.3f);
                        }
                        if (to < 0f) break;
                        int k7 = -1; for (int k = Mathf.CeilToInt(to / St); k <= maxOk[i] && k7 < 0; k++) if (hl[i][k].ok && hr[i][k].ok && Cl(k)) k7 = k;
                        if (k7 < 0) break; found = k7;
                    }
                }
                rowK[i] = found;
            }
            // a shared pair: both rows at the farther of the two, as far as both reach
            for (int i = 0; i < na; i++)
            {
                if (!shared[i] || pair8[i]) continue;
                int j = (i + 1) % na;
                if (ext != null && NodeOf(map.edges[arms[i].id]) != NodeOf(map.edges[arms[j].id]))
                {
                    int ki = rowK[i], kj = OppOf(i, j, ki); if (kj < rowK[j]) { kj = rowK[j]; ki = OppOf(j, i, kj); }
                    int guard = 0; while (guard++ < 160 && ki <= maxOk[i] && kj <= maxOk[j] && !(ki >= 4 && kj >= 4 && clearMemoOk(i, ki) && clearMemoOk(j, kj))) { ki++; kj = Mathf.Max(kj, OppOf(i, j, ki)); }
                    if (ki < 4 || kj < 4 || ki > maxOk[i] || kj > maxOk[j] || !clearMemoOk(i, ki) || !clearMemoOk(j, kj)) { SpWhere[n] = $"e{arms[i].id} {ki * St:0.0} of {maxOk[i] * St:0.0} m, e{arms[j].id} {kj * St:0.0} of {maxOk[j] * St:0.0} m"; why = "a shared pair's rows do not fit side by side"; return null; }
                    rowK[i] = ki; rowK[j] = kj;
                    if (SpSegX(arms[i].R[ki], arms[i].L[ki], arms[j].R[kj], arms[j].L[kj])) { why = "a shared pair's ribbons overlap at their rows"; return null; }
                    if (!dividedPair[i] && (arms[i].L[ki] - arms[j].R[kj]).magnitude > 0.5f) { why = "a shared pair's ribbons part at their rows over surveyed pavement (an unpaved wedge beyond)"; return null; }
                    continue;
                }
                int k = Mathf.Min(Mathf.Max(rowK[i], rowK[j]), Mathf.Min(maxOk[i], maxOk[j]));
                if (k < 4 || !clearMemoOk(i, k) || !clearMemoOk(j, k)) { why = "a shared pair's rows do not fit side by side"; return null; }
                rowK[i] = rowK[j] = k;
                if (SpSegX(arms[i].R[k], arms[i].L[k], arms[j].R[k], arms[j].L[k])) { why = "a shared pair's ribbons overlap at their rows"; return null; }
                // (PATCH-3) their ribbons must meet at the rows: a gap between them leaves an unpaved wedge beyond the rows where
                // the survey has pavement (n13927, n13012: the census's gaps)
                // (ROADSALL) a divided road's two halves keep the map's median between them beyond the rows: no wedge
                if ((arms[i].L[k] - arms[j].R[k]).magnitude > 0.5f && !(SpGen8On && dividedPair[i]))
                {
                    // ...where the survey paves the wedge (a gore paved to its nose; a divided road's grass median is not a gap)
                    var mid = 0.5f * (arms[i].L[k] + arms[j].R[k]);
                    var outw = ((arms[i].C[Mathf.Min(k + 4, arms[i].C.Count - 1)] - arms[i].C[k]) + (arms[j].C[Mathf.Min(k + 4, arms[j].C.Count - 1)] - arms[j].C[k])).normalized;
                    var q = mid + outw * 2f;
                    bool paved = JunctionOutline.InPoly(outer, q); for (int r = 1; r < rings.Count && paved; r++) if (JunctionOutline.InPoly(rings[r], q)) paved = false;
                    if (paved)
                    {
                        // (PATCH-4) THE PATCH REACHES TO WHERE THE TWO ROADS PART: both rows move out to the survey's gore nose (the
                        // wedge beyond them unpaved in the survey) and the patch paves the surveyed wedge between them
                        // the last station out from the row where the survey still paves straight across between the two ribbons
                        // (inside the disc: its polygon; beyond it: county_walks' edges on the pair's inner sides reaching the other ribbon)
                        int lim = Mathf.Min(maxOk[i], maxOk[j]), last = -1; bool toEdge = false;
                        // 1 paved across, 0 not (the nose), -1 unknown (no data there)
                        int Across(int q)
                        {
                            var A = arms[i].L[q]; var B = arms[j].R[q];
                            if (A.magnitude < disc - 0.5f && B.magnitude < disc - 0.5f) return SpChordPaved(outer, rings, A, B) ? 1 : 0;
                            var h1 = hl[i][q]; var h2 = hr[j][q];
                            if (!h1.ok || !h2.ok || h1.ring != -1 || h2.ring != -1) return -1;
                            float gap = (B - A).magnitude;
                            return h1.d - (A - arms[i].C[q]).magnitude >= gap - 0.3f && h2.d - (B - arms[j].C[q]).magnitude >= gap - 0.3f ? 1 : 0;
                        }
                        for (int kk = k + 1; kk <= lim; kk++)
                        {
                            if (Across(kk) != 1) break;
                            if (!clearMemoOk(i, kk) || !clearMemoOk(j, kk)) continue;
                            if (SpSegX(arms[i].R[kk], arms[i].L[kk], arms[j].R[kk], arms[j].L[kk])) continue;
                            last = kk;
                        }
                        // the wedge must close within 3 m beyond that station (the nose), else the rows would leave surveyed pavement unpaved
                        bool closes = last >= 0;
                        if (closes) { int q3 = Mathf.Min(last + Mathf.RoundToInt(3f / St), arms[i].C.Count - 1, arms[j].C.Count - 1); bool anyOpen = false, unknown = false; for (int qq = last + 1; qq <= q3; qq++) { int ax = Across(qq); if (ax == 0) { anyOpen = true; break; } if (ax < 0) { unknown = true; break; } } if (!anyOpen && (unknown || last + 1 > lim)) { toEdge = true; anyOpen = true; } closes = anyOpen; }
                        if (!closes || last < 0) { why = "a shared pair's ribbons part at their rows over surveyed pavement (an unpaved wedge beyond)"; return null; }
                        rowK[i] = rowK[j] = last; SpWedgeOut++; info.Append(toEdge ? "[WEDGE TO NOSE] (to the survey's reach: the wedge stays paved beyond, as the ribbons leave it) " : "[WEDGE TO NOSE] (closed at the nose) ");
                    }
                }
            }
            // (PATCH-4) a divided road's carriageways are a shared pair where the survey paves straight across between their rows
            // (no median nose inside them); a median reaching inside the rows is the map's island (n1555): the old builder keeps it
            for (int i = 0; i < na; i++)
                if (dividedPair[i])
                {
                    int j = (i + 1) % na, k = rowK[i];
                    if (!SpGen8On && !SpChordPaved(outer, rings, arms[i].L[k], arms[j].R[rowK[j]])) { why = "a divided road's median reaches inside the rows"; return null; }
                    SpDividedOk++; info.Append("[DIVIDED PAIR] ");
                }
            bool clearMemoOk(int i, int k) => hl[i][k].ok && hr[i][k].ok && Clear(i, k);
            for (int i = 0; i < na; i++) if (edgeRow[i]) SpAtEdge++;
            // the blends: back from the row while the surveyed edge on that side is the arm's own (clear, on the outer ring)
            int maxNb = Mathf.RoundToInt(SpBlendM / St);
            if (pcwk) for (int i = 0; i < na; i++) for (int k = 1; k < hl[i].Length; k++)
            {   // a station at the disc's edge takes its neighbours' edge (straight between them)
                if (!hl[i][k].ok) { int a0 = k - 1, b0 = k + 1; while (b0 < hl[i].Length && !hl[i][b0].ok && b0 - k < 5) b0++; if (hl[i][a0].ok && b0 < hl[i].Length && hl[i][b0].ok) { float w = (k - a0) / (float)(b0 - a0); hl[i][k] = new SpHit { ok = true, ring = -1, d = Mathf.Lerp(hl[i][a0].d, hl[i][b0].d, w), p = arms[i].C[k] + nl[i][k] * Mathf.Lerp(hl[i][a0].d, hl[i][b0].d, w) }; } }
                if (!hr[i][k].ok) { int a0 = k - 1, b0 = k + 1; while (b0 < hr[i].Length && !hr[i][b0].ok && b0 - k < 5) b0++; if (hr[i][a0].ok && b0 < hr[i].Length && hr[i][b0].ok) { float w = (k - a0) / (float)(b0 - a0); hr[i][k] = new SpHit { ok = true, ring = -1, d = Mathf.Lerp(hr[i][a0].d, hr[i][b0].d, w), p = arms[i].C[k] - nl[i][k] * Mathf.Lerp(hr[i][a0].d, hr[i][b0].d, w) }; } }
            }
            int Blend(int i, bool left)
            {
                int k0 = rowK[i], nb = 0;
                for (int k = k0 - 1; k >= 0 && nb < maxNb; k--)
                {
                    var h = left ? hl[i][k] : hr[i][k];
                    if (!h.ok && pcwk && (arms[i].C[k].magnitude > disc - 2f) && (arms[i].C[k].magnitude < disc + 1f)) { nb++; continue; }   // the disc's edge (no edge read there)
                    if (!h.ok || (h.ring != 0 && h.ring != -1)) break;
                    var hn = left ? hl[i][k + 1] : hr[i][k + 1];
                    if (hn.ok && hn.ring == h.ring && Mathf.Abs(h.d - hn.d) > 0.75f) break;   // the edge jumps: another road's mouth, not this arm's side
                    bool into = false; for (int j = 0; j < na && !into; j++) if (j != i) into = CrossesArm(arms[i].C[k], h.p, j);
                    if (into) break;
                    nb++;
                }
                return nb;
            }
            if (SpShiftOn)
                for (int i = 0; i < na; i++)
                {
                    var a = arms[i]; int found = rowK[i];
                    float offL = hl[i][found].d - (a.L[found] - a.C[found]).magnitude, offR = hr[i][found].d - (a.R[found] - a.C[found]).magnitude;
                    info.Append($"e{a.id} row {found * St:0.0} m{(edgeRow[i] ? " (not steady)" : "")}{(shared[i] ? " SHARED with the next arm" : "")} (survey - ribbon at the row: L {offL:+0.00;-0.00} R {offR:+0.00;-0.00}); ");
                }
            for (int i = 0; i < na && !SpShiftOn; i++)
            {
                var a = arms[i]; int found = rowK[i];
                nbL[i] = shared[i] ? 0 : Blend(i, true);
                nbR[i] = shared[(i - 1 + na) % na] ? 0 : Blend(i, false);
                // (PATCH-4) NO ROOM TO BLEND: the row moves out (while clear) until each free side has 1 m of its own edge to blend
                // over or meets its ribbon within 1 m (a drive's mouth just inside the row, n-many)
                bool Tight(int k, int nbl, int nbr) => (!shared[i] && nbl < 2 && (hl[i][k].p - a.L[k]).magnitude > 1f) || (!shared[(i - 1 + na) % na] && nbr < 2 && (hr[i][k].p - a.R[k]).magnitude > 1f);
                if (Tight(found, nbL[i], nbR[i]) && !shared[i] && !shared[(i - 1 + na) % na])
                {
                    for (int k2 = found + 1; k2 <= maxOk[i]; k2++)
                    {
                        if (!clearMemoOk(i, k2)) continue;
                        rowK[i] = k2; int l2 = Blend(i, true), r2 = Blend(i, false);
                        if (!Tight(k2, l2, r2)) { found = k2; nbL[i] = l2; nbR[i] = r2; SpRoomOut++; break; }
                        rowK[i] = found;
                    }
                    rowK[i] = found;
                }
                // no room to blend (a row at a stop line close to the node): the surveyed edge meets the row's end square, at most 1 m out
                if (!shared[i] && nbL[i] < 2) { nbL[i] = 0; float jg = (hl[i][found].p - a.L[found]).magnitude; if (jg > 1f) { why = "no room to blend before a row, and the survey is over 1 m off the ribbon there"; return null; } SpJogs++; SpJogMax = Mathf.Max(SpJogMax, jg); }
                if (!shared[(i - 1 + na) % na] && nbR[i] < 2) { nbR[i] = 0; float jg = (hr[i][found].p - a.R[found]).magnitude; if (jg > 1f) { why = "no room to blend before a row, and the survey is over 1 m off the ribbon there"; return null; } SpJogs++; SpJogMax = Mathf.Max(SpJogMax, jg); }
                float offL = hl[i][found].d - (a.L[found] - a.C[found]).magnitude, offR = hr[i][found].d - (a.R[found] - a.C[found]).magnitude;
                info.Append($"e{a.id} row {found * St:0.0} m{(edgeRow[i] ? " AT THE DISC EDGE (not steady)" : "")}{(shared[i] ? " SHARED with the next arm" : "")} (blend L {nbL[i] * St:0.0} R {nbR[i] * St:0.0} m; survey - ribbon at the row: L {offL:+0.00;-0.00} R {offR:+0.00;-0.00}); ");
            }
            // (PATCH-2) THE PAINT STAYS: every mark of an arm between its node and its row must be one the patch carries
            // (glyph pieces of 3 or 4 points: crosswalk bars, arrows, yield lines; MkOff: a line's gap, honoured by the
            // carried lines); a lane-use, gore, aux or forced-solid line there cannot be carried: the node falls back
            for (int i = 0; i < na; i++)
            {
                var e = map.edges[arms[i].id]; bool atA = e.a == NodeOf(e); float row = rowK[i] * St;
                var mks = MarksOf(e.index); if (mks == null) continue;
                foreach (var mk in mks)
                {
                    float d0 = atA ? Mathf.Min(mk.s0, mk.s1) : e.length - Mathf.Max(mk.s0, mk.s1);
                    if (d0 >= row - 0.05f) continue;
                    if (mk.style == MkOff || mk.style == MkLS || mk.style == MkDW || mk.style == MkYS) continue;   // drawn on the patch (SpMarkLines)
                    if (SpOwnLat(mk)) continue;   // (ROADSALL) a gore's or an aux lane's line: carried too
                    if (mk.style == MkGlyph)
                    {
                        bool okG = mk.pieces != null; if (okG) foreach (var pc in mk.pieces) okG &= pc != null && (pc.Length == 3 || pc.Length == 4);
                        if (okG) continue;
                        why = "a painted glyph inside the patch it cannot carry (" + (mk.what ?? "glyph") + ")"; return null;
                    }
                    why = "a lane-use / gore / aux line inside the patch (mark style " + mk.style + ")"; return null;
                }
            }            // the surveyed edge round the corners: from arm i's left (where its blend starts) on round the ring to arm i+1's
            // right; the hits in ring order once round
            int M = outer.Count;
            float Pos(SpHit h) => h.seg + h.u;
            float Fwd(float from, float to) { float d = to - from; while (d < 0f) d += M; while (d >= M) d -= M; return d; }
            var seq = new List<float>(); float loop = 0f;
            var eL = new int[na]; var eR = new int[na];
            // the station where a side's run of hits (back from k) first lies on the survey's own ring
            int Entry(SpHit[] h, int k) { int miss = 0; for (int q = k; q >= 0; q--) { if (!h[q].ok) { if (!pcwk || ++miss > 4) return -1; continue; } if (h[q].ring == 0) return q; } return -1; }
            // (PATCH-4) OUT OF ORDER: a blend reaching back toward the node can read the edge of another arm's mouth; the
            // blends are shortened (halved, then a square meet of at most 1 m) until the edges read round the arms in order
            if (SpShiftOn)
            {
                // (PATCH-7) the rows' own edges, in order round the survey's ring (an edge on an island - a divided road's median -
                // is its own ring: the run between two carriageways goes round the median's nose on it)
                for (int i = 0; i < na; i++)
                {
                    eL[i] = eR[i] = rowK[i];
                    if (!shared[(i - 1 + na) % na] && hr[i][rowK[i]].ring == 0) seq.Add(Pos(hr[i][rowK[i]]));
                    if (!shared[i] && hl[i][rowK[i]].ring == 0) seq.Add(Pos(hl[i][rowK[i]]));
                }
                for (int q = 0; q < seq.Count; q++) loop += Fwd(seq[q], seq[(q + 1) % seq.Count]);
            }
            for (int attempt = 0; attempt < 4 && !SpShiftOn; attempt++)
            {
                if (attempt > 0)
                {
                    bool can = true;
                    for (int i = 0; i < na; i++)
                    {
                        if (attempt < 3) { nbL[i] /= 2; nbR[i] /= 2; continue; }
                        int k0 = rowK[i]; var a = arms[i];
                        if (!shared[i]) { nbL[i] = 0; if ((hl[i][k0].p - a.L[k0]).magnitude > 1f) can = false; }
                        if (!shared[(i - 1 + na) % na]) { nbR[i] = 0; if ((hr[i][k0].p - a.R[k0]).magnitude > 1f) can = false; }
                    }
                    if (!can) break;
                }
                seq.Clear(); bool entries = true;
                for (int i = 0; i < na; i++)
                {
                    eL[i] = Entry(hl[i], rowK[i] - nbL[i]); eR[i] = Entry(hr[i], rowK[i] - nbR[i]);
                    if ((!shared[(i - 1 + na) % na] && eR[i] < 0) || (!shared[i] && eL[i] < 0)) entries = false;
                    if (!shared[(i - 1 + na) % na] && eR[i] >= 0) seq.Add(Pos(hr[i][eR[i]]));
                    if (!shared[i] && eL[i] >= 0) seq.Add(Pos(hl[i][eL[i]]));
                }
                if (!entries) { why = "no surveyed edge between a row beyond the disc and the node"; return null; }
                loop = 0f; for (int q = 0; q < seq.Count; q++) loop += Fwd(seq[q], seq[(q + 1) % seq.Count]);
                if (seq.Count >= 2 && Mathf.Abs(loop - M) <= 0.01f) { if (attempt > 0) SpOrderFixed++; break; }
            }
            var usedRing = new HashSet<int>();
            if (seq.Count < 2 || Mathf.Abs(loop - M) > 0.01f)
            {
                if (SpDiagNodes.Contains(n)) { var dg = new System.Text.StringBuilder($"[SurveyPatch] DIAG n{n} order: ring {M}, loop {loop:0.00}; hits"); foreach (var q in seq) dg.Append($" {q:0.00}"); Debug.Log(dg.ToString()); SpDiag[n] = (SpDiag.TryGetValue(n, out var d0) ? d0 : "") + dg + "\n"; }
                { var w8 = new System.Text.StringBuilder(); for (int i = 0; i < na; i++) w8.Append($"e{arms[i].id} row {rowK[i] * St:0.0} R {hr[i][rowK[i]].d:0.0}/{(arms[i].R[rowK[i]] - arms[i].C[rowK[i]]).magnitude:0.0} r{hr[i][rowK[i]].ring} L {hl[i][rowK[i]].d:0.0}/{(arms[i].L[rowK[i]] - arms[i].C[rowK[i]]).magnitude:0.0} r{hl[i][rowK[i]].ring}{(shared[i] ? " shared" : "")}; "); SpWhere[n] = w8.ToString(); }
                why = "the surveyed edges round the arms are out of order"; return null;
            }
            var ring = new List<Vector2>(256); var noseFollowed = new bool[na];
            for (int i = 0; i < na; i++)
            {
                var a = arms[i]; int j = (i + 1) % na; var b = arms[j];
                int k0 = rowK[i], nb = nbL[i];
                ring.Add(a.R[k0]); ring.Add(a.L[k0]);
                // (ROADSALL) a divided road's median runs in between its two halves as far as the junction: the outline follows both inner edges
                if (dividedPair[i] && SpGen8On && SpMedianSlot(map, t, ext, cset, a, k0, b, rowK[j], origin, ring)) { noseFollowed[i] = true; SpSlots++; continue; }
                if (shared[i] && SpNoseOn && !SpChordPaved(outer, rings, a.L[k0], b.R[rowK[j]]))
                {
                    // (PATCH-5) THE NOSE INSIDE THE ROWS: the chord between a shared pair's rows would pave the survey's grass
                    // nose (n2365's square jut): the ring follows the surveyed edge round the nose from row to row instead
                    if (!SpNearOnRing(outer, a.L[k0], out int sa, out float ua, out float da) || !SpNearOnRing(outer, b.R[rowK[j]], out int sb2, out float ub, out float db) || da > 1.5f || db > 1.5f)
                    { why = "a shared pair's nose lies inside its rows, off the ribbons"; return null; }
                    float pa = sa + ua, pb = sb2 + ub, runN = Fwd(pa, pb); if (runN > M * 0.5f) { why = "a shared pair's nose lies inside its rows, off the ribbons"; return null; }
                    for (int q = (sa + 1) % M, st2 = 0; st2 <= M; q = (q + 1) % M, st2++) { if (Fwd(pa, q) >= runN) break; ring.Add(outer[q]); }
                    noseFollowed[i] = true; SpNoses++;
                    continue;
                }
                if (shared[i]) continue;   // straight across to the next arm's row: open pavement
                if (run8[i]) { for (int k = k0 - 1; k >= 4; k--) ring.Add(a.L[k]); for (int k = 4; k < rowK[j]; k++) ring.Add(b.R[k]); continue; }
                if (SpShiftOn)
                {
                    // (PATCH-7) the surveyed edge from this row round to the next arm's, whole, then moved onto the two ribbons
                    var S7 = new List<Vector2>(64);
                    for (int k = k0; k >= eL[i]; k--) if (hl[i][k].ok) S7.Add(hl[i][k].p);
                    var h0 = hl[i][eL[i]]; var h1 = hr[j][eR[j]];
                    if (h0.ring != h1.ring || h0.ring < 0) { why = "a row's edge on an island its neighbour's is not on"; return null; }
                    var rg7 = rings[h0.ring]; int M7 = rg7.Count; if (h0.ring > 0) usedRing.Add(h0.ring);
                    float Fw7(float from, float to) { float d = to - from; while (d < 0f) d += M7; while (d >= M7) d -= M7; return d; }
                    float run7 = Fw7(Pos(h0), Pos(h1));
                    if (run7 > 1e-4f) for (int q = (h0.seg + 1) % M7, st7 = 0; st7 <= M7; q = (q + 1) % M7, st7++) { if (Fw7(Pos(h0), q) >= run7) break; S7.Add(rg7[q]); }
                    for (int k = eR[j]; k <= rowK[j]; k++) if (hr[j][k].ok) S7.Add(hr[j][k].p);
                    for (int q = S7.Count - 1; q > 0; q--) if ((S7[q] - S7[q - 1]).sqrMagnitude < 1e-4f) S7.RemoveAt(q);
                    SpCloseMouths(S7); if (SpBulgeOn) SpCloseBites(S7); S7 = SpRound(S7, false);   // (ROADSALL) a corner is a curve, not three chords
                    float reach7 = Mathf.Max((a.C[k0] - dc).magnitude, (b.C[rowK[j]] - dc).magnitude) + 10f;
                    foreach (var p in S7) if ((p - dc).magnitude > reach7 || (p - dc).magnitude > disc - 0.75f) { why = "a paved opening the map lacks (a drive, a lot) between two arms"; return null; }
                    Vector2 Tan7(JunctionOutline.Arm z, int k) => (z.C[Mathf.Min(k + 2, z.C.Count - 1)] - z.C[Mathf.Max(k - 2, 0)]).normalized;
                    if (!SpShiftRun(S7, a.L[k0], b.R[rowK[j]], Tan7(a, k0), Tan7(b, rowK[j]), ring)) { SpWhere[n] = $"e{a.id} L {hl[i][k0].d - (a.L[k0] - a.C[k0]).magnitude:+0.0;-0.0} at {k0 * St:0.0} m, e{b.id} R {hr[j][rowK[j]].d - (b.R[rowK[j]] - b.C[rowK[j]]).magnitude:+0.0;-0.0} at {rowK[j] * St:0.0} m"; why = "the survey lies over 5 m off a ribbon at its row"; return null; }
                    continue;
                }
                // in along arm i's left: the surveyed edge moved onto the ribbon's border, wholly at the row, not at all nb back
                for (int k = k0 - 1; k >= k0 - nb; k--)
                {
                    float w = (k - (k0 - nb)) / (float)nb;
                    ring.Add(Vector2.Lerp(hl[i][k].p, a.L[k], w));
                }
                for (int k = k0 - nb - 1; k > eL[i]; k--) if (hl[i][k].ok) ring.Add(hl[i][k].p);   // (beyond the disc: county_walks' edge)
                // the survey's own edge round the corner
                var hs = hl[i][eL[i]]; var he = hr[j][eR[j]];
                float run = Fwd(Pos(hs), Pos(he));
                if (run > 1e-4f)
                {
                    int s0 = hs.seg, steps = 0;
                    for (int q = (s0 + 1) % M; ; q = (q + 1) % M)
                    {
                        if (Fwd(Pos(hs), q) >= run) break;
                        var p = outer[q];
                        if (p.magnitude > disc - 0.75f) { why = "a paved opening the map lacks (a drive, a lot) between two arms"; return null; }
                        ring.Add(p);
                        if (++steps > M) { why = "the surveyed corner does not close"; return null; }
                    }
                }
                // out along arm j's right onto its ribbon's border
                int k1 = rowK[j], nb1 = nbR[j];
                for (int k = eR[j] + 1; k < k1 - nb1; k++) if (hr[j][k].ok) ring.Add(hr[j][k].p);
                for (int k = k1 - nb1; k < k1; k++)
                {
                    float w = (k - (k1 - nb1)) / (float)nb1;
                    ring.Add(Vector2.Lerp(hr[j][k].p, b.R[k], w));
                }
            }
            for (int i = 0; i < na; i++) if (shared[i] && !noseFollowed[i]) SpOpenPairs.Add(((long)arms[i].id << 32) | (uint)arms[(i + 1) % na].id);
            // the rows and the surface
            var res = new JunctionOutline.Result { arms = arms, provider = "survey" };
            res.rowR = new Vector2[na]; res.rowL = new Vector2[na]; res.sR = new float[na]; res.sL = new float[na];
            res.yR = new float[na]; res.yL = new float[na]; res.grade = new float[na];
            for (int i = 0; i < na; i++)
            {
                var a = arms[i]; int k = rowK[i]; float s = k * St;
                res.rowR[i] = a.R[k]; res.rowL[i] = a.L[k]; res.sR[i] = res.sL[i] = s;
                res.yR[i] = res.yL[i] = a.YAt(s);
                res.grade[i] = (a.YAt(s + 2f) - a.YAt(s)) / 2f;
            }
            string fit = JunctionOutline.FitRows(res);
            if (fit != null) { why = fit; return null; }
            SpUnloop(ring, res);
            // holes: a grass island wholly inside the patch stays (an island crossing its edge: fallback)
            var holes = new List<List<Vector2>>();
            for (int r = 1; r < rings.Count; r++)
            {
                if (usedRing.Contains(r)) continue;   // (PATCH-7) the median whose nose the outline goes round
                int inside = 0; foreach (var p in rings[r]) if (JunctionOutline.InPoly(ring, p)) inside++;
                if (inside == rings[r].Count) holes.Add(rings[r]);
                else if (inside > 0 && own8) continue;   // (a median: its own builder's)
                else if (inside > 0) { why = "a grass island crosses the patch's edge"; return null; }
            }
            int hole8 = holes.Count;
            if (ext != null && ext.slips > 0) { var arow = new float[na]; for (int i = 0; i < na; i++) arow[i] = rowK[i] * St; foreach (var isl in SpIslandsOf(map, t, ext, cset, arms, arow, origin, ring, holes)) { holes.Add(isl); SpSlipIslands++; } }
            JunctionOutline.Lean = true; JunctionOutline.LeanFloorM = 2.5f;
            bool ok; var swf = System.Diagnostics.Stopwatch.StartNew();
            try { ok = JunctionOutline.Refill(res, ring, holes); } finally { JunctionOutline.Lean = false; JunctionOutline.LeanFloorM = 1f; SpFillMs += swf.Elapsed.TotalMilliseconds; }
            if (!ok) { why = "the patch's outline crosses itself or does not fill"; SpWhere[n] = $"slots {string.Join(",", System.Linq.Enumerable.Select(noseFollowed, q => q ? "y" : "n"))}, {holes.Count} holes, cross: {JunctionOutline.SelfCross(ring) ?? "none"}"; return null; }
            if (SpWeldOn && SpSlit(res.outline)) { why = "the patch's outline nearly touches itself (a slit of ground under 8 cm)"; return null; }   // (PATCH-7: n6380, n12525)
            if (res.holes.Count != holes.Count) { why = "a grass island the fill does not hold"; return null; }
            for (int h = hole8; h < res.holes.Count; h++) res.holeKind[h] = 1;   // raised concrete
            if (ext != null) for (int h = 0; h < res.holes.Count; h++) if (Mathf.Abs(SpArea(res.holes[h])) < 150f) res.holeKind[h] = 1;   // (a surveyed island between a slip and its legs)
            // (PATCH-3) paved land (a lot, its entrance or apron) within 2.5 m outside a free edge: the old builder keeps it (the rule
            // junctions' test; n1268, n17635, n10426: gaps and laps between the patch and a lot's paving)
            // (ROADSALL-25) with the kerb returns on, the corner's own rule deals with a lot, its drive and Uptown's paved blocks at the
            // edge (the kerb drops at a drive, the walk narrows at a lot): 752 junctions were left on the old outline for this alone
            if (!(KerbReturnOn && SpNearLotsOn) && JoPavedBeside(map, res, origin, true)) { why = "paved land (a lot, its entrance) against the patch's edge"; return null; }
            // (PATCH-3) another road's ribbon (not an arm of this node) crossing the patch: its quads are masked by their centres and
            // leave grass triangles at the patch's edge (n5267)
            {
                var lo = origin + res.outline[0]; var hi = lo; foreach (var q in res.outline) { lo = Vector2.Min(lo, q + origin); hi = Vector2.Max(hi, q + origin); }
                var segs = new HashSet<int>(); map.EdgeSegsInRect(lo, hi, segs);
                var armSet = new HashSet<int>(); foreach (var a in arms) armSet.Add(a.id);
                foreach (int mm in cset) foreach (int ei in map.nodeEdges[mm]) { var e0 = map.edges[ei]; if (cset.Contains(e0.a) && cset.Contains(e0.b)) armSet.Add(ei); }   // a cluster's own links
                foreach (int packed in segs)
                {
                    int ei = packed >> 12; if (armSet.Contains(ei)) continue;
                    var e = map.edges[ei]; if (e.tunnel || e.bridge) continue;
                    bool hit = false;
                    for (float s = 0f; s <= e.length && !hit; s += 1f)
                    {
                        var q = e.PointAt(s) - origin;
                        if (q.x < lo.x - origin.x || q.x > hi.x - origin.x || q.y < lo.y - origin.y || q.y > hi.y - origin.y) continue;
                        hit = JunctionOutline.InPoly(res.outline, q);
                    }
                    if (hit) { why = "another road's ribbon crosses the patch"; return null; }
                }
            }
            var bt = new JunctionSurfaces.Built { name = "survey n" + n, rule = true, survey = true, surveyKind = tr.kind, ownerNode = n, origin = origin, res = res, mainNode = ext != null ? ext.main : n, slip = ext != null };
            foreach (int mm in cset) bt.nodes.Add(mm);
            foreach (int mm in cset) foreach (int ei in map.nodeEdges[mm]) { var e = map.edges[ei]; if (e.a != e.b && cset.Contains(e.a) && cset.Contains(e.b)) bt.inside.Add(ei); }
            if (ext != null) info.Insert(0, ext.slips == 0 ? $"[DIVIDED CROSSING of n{ext.main}: {cset.Count} nodes] " : $"[SLIP JUNCTION of n{ext.main}: {cset.Count} nodes, {ext.slips} slips, {res.holes.Count - hole8} raised islands] ");
            else if (cset.Count > 1) { SpClusters++; info.Insert(0, $"[CLUSTER of {cset.Count}] "); }
            float widest = 0f;
            for (int i = 0; i < na; i++)
            {
                bt.rowOf[arms[i].id] = res.sR[i];
                float w = (res.rowL[i] - res.rowR[i]).magnitude;
                if (w > widest) { widest = w; bt.mainEdge = arms[i].id; }
            }
            bt.min = bt.max = res.outline[0]; foreach (var q in res.outline) { bt.min = Vector2.Min(bt.min, q); bt.max = Vector2.Max(bt.max, q); }
            info.Append($"outline {res.outline.Count} points, {res.holes.Count} islands, {res.tris.Count / 3} triangles, warp {res.warp:0.00} m");
            SpInfo[n] = info.ToString();
            return bt;
        }

        /// <summary>(PATCH-1) A survey patch's through road: the most opposite pair of arms (any side road at any angle), its
        /// lines carried row to row (ThroughPair), the edge line not on a side another road opens on; none at a signal, an
        /// all-way stop or where the through road stops.</summary>
        static int spThruA = -1, spThruB = -1;
        static void SpThroughLines(CityMap map, Trims trims, JunctionSurfaces.Built js, Vector3 origin)
        {
            ReleaseStrips(); spThruA = spThruB = -1;
            if (!ThroughPaintOn) return;
            // (PATCH-4) the patch's own arms (a cluster's outside arms, each at its own node)
            var list = new List<int>(); foreach (var a in js.res.arms) list.Add(a.id);
            int NodeOfE(CityMap.Edge e) => js.nodes.Contains(e.a) ? e.a : e.b;
            int n = js.ownerNode;
            int iA = -1, iB = -1; float best = -0.7f;
            for (int i = 0; i < list.Count; i++)
                for (int j = i + 1; j < list.Count; j++)
                {
                    var ei = map.edges[list[i]]; var ej = map.edges[list[j]];
                    if (ei.a == ei.b || ej.a == ej.b || IsJcl(ei) || IsJcl(ej)) continue;
                    if (ei.oneway != ej.oneway) continue;
                    float d = Vector2.Dot(OutDir(ei, NodeOfE(ei)), OutDir(ej, NodeOfE(ej)));
                    bool same = RoadKey(ei.name).Length > 0 && RoadKey(ei.name) == RoadKey(ej.name);
                    float sc = d - (same ? 0.3f : 0f);
                    if (sc < best) { best = sc; iA = i; iB = j; }
                }
            if (js.slip && SpOneLinesOn && trims.control != null)
            {
                // (ROADSALL) what every junction of it painted between its own trims
                var hold = new List<ThroughStrip>(); bool ne8 = tpNoEdges; tpNoEdges = false;
                try { foreach (int m8 in js.nodes) { var c8 = trims.ClusterOfNode(m8); if (map.nodeEdges[m8].Count < 3) continue; if (c8 != null) { int k8 = m8; foreach (int q8 in c8.nodes) k8 = Mathf.Min(k8, q8); if (k8 != m8) continue; } ThroughLines(map, trims.control, m8, origin, false); hold.AddRange(throughStrips); throughStrips.Clear(); } }
                finally { tpNoEdges = ne8; }
                throughStrips.AddRange(hold); RsThroughLines += hold.Count; SpInsidePaint(map, trims, js, origin); SpSlipTidy(map, js, origin); return;
            }
            SpBendsFor(map, trims, js);
            if (spBendHost != null) { spThruA = spBendHost.a; spThruB = spBendHost.b; return; }   // (ROADSALL) the through road bends here: each half carried to the node on the one curve
            if (SpOneLinesOn && trims.control != null)
            {
                // (PATCH-7) exactly what the old junction paints between its own trims (ThroughLines / CrossingLines decide), less
                // the edge line of a curbed side the ribbon does not draw; each arm's ribbon lines are carried to those trims
                bool ne7 = tpNoEdges; tpNoEdges = false;
                try
                {
                    // (12-23) a divided road's end with a hook made straight: its three arms' lines all run to the node themselves (SpCarryLines)
                    int s9 = -1; bool hook9 = spAxis.Count > 0 && SpSplitEnd(map, js, out s9, out _, out _); int o9 = js.ownerNode;
                    if (hook9 && (js.res.arms.Count == 3 || (trims.control.fanMain != null && trims.control.fanMain[o9] != s9 && trims.control.fanPartner[o9] != s9))) return;
                    ThroughLines(map, trims.control, js.ownerNode, origin, false);
                    if (throughStrips.Count == 0 && js.res.arms.Count == 3 && SpHostPair(map, trims, js, out int h7a, out int h7b))
                    {
                        // (a branch: the old builder ran two ribbons through the node; where one of the through road's ribbons began
                        // farther out - n1403's 11 m - its centre and lane lines had a hole) from one's old end to the other's
                        var Ah = map.edges[h7a]; var Bh = map.edges[h7b]; if (PwBoth(Ah, Bh)) return; int na7 = NodeOfE(Ah), nb7 = NodeOfE(Bh); var c7 = trims.control;
                        if (c7.TrimAt(Ah, na7) + c7.TrimAt(Bh, nb7) > 1f)
                        {
                            var tr7 = -OutDir(Ah, na7); bool sl7 = false, sr7 = false;
                            foreach (int oi in list) { if (oi == h7a || oi == h7b) continue; var ds = OutDir(map.edges[oi], NodeOfE(map.edges[oi])); if (tr7.x * ds.y - tr7.y * ds.x > 0f) sl7 = true; else sr7 = true; }
                            ThroughPair(map, c7, Ah, na7, Bh, nb7, sl7, sr7, origin, false, null);
                            foreach (var st in throughStrips) { st.armA = h7a; st.armB = h7b; }
                            SpDropUndrawnEdges(map, js, Ah, Bh, origin, 0); spThruA = h7a; spThruB = h7b; RsThroughLines += throughStrips.Count; return;
                        }
                    }
                }
                finally { tpNoEdges = ne7; }
                if (throughStrips.Count == 0) return;
                if (iA >= 0)
                {
                    var A7 = map.edges[list[iA]]; var B7 = map.edges[list[iB]]; if (PwBoth(A7, B7)) { ReleaseStrips(); return; }
                    SpDropUndrawnEdges(map, js, A7, B7, origin, 0);
                    foreach (var st in throughStrips) { st.armA = A7.index; st.armB = B7.index; }
                    foreach (var st in throughStrips)
                        for (int q = 0; q + 1 < st.c.Count && q < st.paint.Count; q++)
                            if (SpLaneOn && st.paint[q] && SpInLane(map, trims, js, A7.index, B7.index, 0.5f * (st.c[q] + st.c[q + 1]) + new Vector2(origin.x, origin.z))) { st.paint[q] = false; SpThruCut++; }
                    spThruA = A7.index; spThruB = B7.index;
                }
                RsThroughLines += throughStrips.Count;
                return;
            }
            if (iA < 0) return;
            var A = map.edges[list[iA]]; var B = map.edges[list[iB]];
            var travel = -OutDir(A, NodeOfE(A));
            bool sideLeft = false, sideRight = false;
            for (int i = 0; i < list.Count; i++)
            {
                if (i == iA || i == iB) continue;
                var s = map.edges[list[i]]; if (s.a == s.b) continue;
                var ds = OutDir(s, NodeOfE(s));
                if (travel.x * ds.y - travel.y * ds.x > 0f) sideLeft = true; else sideRight = true;
            }
            int ctl = CitySignals.ControlAt(map, trims, NodeOfE(A), A.index, B.index, out bool throughStops);
            if (ctl == 4 || ctl == 3 || throughStops) return;
            // the edge lines are the patch's own (SpEdgeLines, along its surveyed edge): none carried here
            bool ne0 = tpNoEdges; tpNoEdges = true;
            int got; int st0 = throughStrips.Count;
            // (PATCH-4) between the rule's own trims (where the old junction joined them), not row to row: from each row to
            // that trim the lines are carried on their arm's own lane geometry (SpCarryLines) - a straight join over a long
            // patch ignored a turn pocket's shift (n2198: the yellow over the ONLY, the census's c3 / e3)
            var tt = SpThruOld && trims.control != null ? trims.control : trims;
            // (PATCH-5) the old junction's own decision and lines (ThroughLines on the rule's trims): where it carried none
            // (a signal, a crossing of equals: n11254) the patch carries none; its edge lines are the patch's (SpEdgeLines)
            bool oldWay = SpThruOld && trims.control != null;
            try
            {
                if (oldWay) { ThroughLines(map, tt, js.ownerNode, origin, false); got = throughStrips.Count; for (int k = 0; k < throughStrips.Count; k++) { throughStrips[k].armA = A.index; throughStrips[k].armB = B.index; } }
                else got = ThroughPair(map, tt, A, NodeOfE(A), B, NodeOfE(B), sideLeft, sideRight, origin, false, null);
            }
            finally { tpNoEdges = ne0; }
            // (PATCH-5) the through road's lines: tagged, and never painted in a side road's lane past that road's trim
            for (int k = st0; k < throughStrips.Count; k++)
            {
                var st = throughStrips[k]; st.armA = A.index; st.armB = B.index;
                for (int q = 0; q + 1 < st.c.Count && q < st.paint.Count; q++)
                    if (SpLaneOn && st.paint[q] && SpInLane(map, trims, js, A.index, B.index, 0.5f * (st.c[q] + st.c[q + 1]) + new Vector2(origin.x, origin.z))) { st.paint[q] = false; SpThruCut++; }
            }
            // (PATCH-3) a dashed line carried across a long patch meets B's ribbon IN PHASE: its V is eased so it ends on B's own V
            // (mod one repeat) - else the last dash and the ribbon's first one break the 12.19 m cycle (the census's e1)
            float sB = B.a == NodeOfE(B) ? tt.atA[B.index] : B.length - tt.atB[B.index];
            float vB = (B.vOff + B.vDir * sB) / RoadVTile;
            for (int k = st0; k < throughStrips.Count && !oldWay; k++)
            {
                var st = throughStrips[k]; int m = st.v.Count; if (m < 2) continue;
                float delta = Mathf.Repeat(vB - st.v[m - 1] + 0.5f, 1f) - 0.5f;
                float v0 = st.v[0], span = st.v[m - 1] - v0; if (Mathf.Abs(span) < 1e-4f) continue;
                // only as far as the dash cycle stays within 7 % of its own (a short line keeps A's phase: one joint at B)
                if (Mathf.Abs(delta / span) > 0.07f) continue;
                for (int q = 0; q < m; q++) st.v[q] += delta * (st.v[q] - v0) / span;
            }
            RsThroughLines += got;
            if (got > 0) { spThruA = A.index; spThruB = B.index; }
        }

        /// <summary>(PATCH-1) EVERY OTHER ARM'S LINES GO ON as they did before the patch: an arm whose lines are not carried
        /// across (a side road, a branch, an approach at a signal) keeps its centre and lane lines from its row on along its
        /// own lane geometry to where its ribbon ended before (the rule's trim: the stop line, the through road's edge) -
        /// none outside the patch (the strips are cut into the sheet). Edge lines: SpEdgeLines.</summary>
        static readonly List<LineModel.LineAt> spCarry = new List<LineModel.LineAt>(12), raLines = new List<LineModel.LineAt>(12);
        public static int SpCarried;
        static void SpCarryLines(CityMap map, Trims trims, JunctionSurfaces.Built js, Vector3 origin)
        {
            int cc0 = throughStrips.Count;
            SpCarryLinesCore(map, trims, js, origin); if (js.survey && spBendSide.Count > 0) SpForkDots(map, js, origin); if (LineModel.PatchLinesOn && js.survey && !SpStays(map, js)) SpUnderLines(map, js, origin);
            if (!SpLaneOn) return;
            int host7a = -1, host7b = -1; if (SpOneLinesOn) SpHostPair(map, trims, js, out host7a, out host7b);
            bool end9 = SpSplitEnd(map, js, out int e9t, out int e9a, out int e9b); bool Of9(int a) => a == e9t || a == e9a || a == e9b;   // (ROADSALL) a divided road's end: its three arms' lines meet, none ends the other
            // (PATCH-5) A CARRIED LINE ENDS WHERE IT MEETS ANOTHER ROAD'S LINE (from its row toward the node): two roads'
            // lines meet at a point, never cross (n850, n1718: a fork's lines; the through road's lines go on)
            for (int i = cc0; i < throughStrips.Count; i++)
            {
                var A = throughStrips[i]; if (host7a >= 0 && (A.armA == host7a || A.armA == host7b || (A.armB >= 0 && (A.armB == host7a || A.armB == host7b)))) continue;   // (PATCH-7) the through road's lines go on
                for (int qa = 0; qa + 1 < A.c.Count && qa < A.paint.Count; qa++)
                {
                    bool hit = false;
                    for (int j = 0; j < throughStrips.Count && !hit; j++)
                    {
                        if (j == i) continue; var B = throughStrips[j];
                        if (B.armA == A.armA || B.armB == A.armA || B.armA == -3) continue; if (end9 && Of9(A.armA) && Of9(B.armA)) continue; if (SpRunsOn(A, B)) continue;
                        if (A.x1 < B.x0 || B.x1 < A.x0 || A.z1 < B.z0 || B.z1 < A.z0) continue;
                        for (int qb = 0; qb + 1 < B.c.Count && qb < B.paint.Count && !hit; qb++)
                            if (B.paint[qb] && SpSegX(A.c[qa], A.c[qa + 1], B.c[qb], B.c[qb + 1])) hit = true;
                    }
                    if (hit) { for (int q = qa; q < A.paint.Count; q++) A.paint[q] = false; SpCarryCut++; break; }
                }
            }
        }
        public static int SpCarryCut, SpMarkLaneCut;
        static bool SpMarkLaneHit(bool hit) { if (hit) SpMarkLaneCut++; return hit; }
        public static System.Text.StringBuilder SpCarryTell;   // (tools)
        static void SpCarryLinesCore(CityMap map, Trims trims, JunctionSurfaces.Built js, Vector3 origin)
        {
            if (!ThroughPaintOn || trims.control == null) return;
            int hostA = -1, hostB = -1; if (SpOneLinesOn) SpHostPair(map, trims, js, out hostA, out hostB); SpBendsFor(map, trims, js); bool split9 = SpSplitEnd(map, js, out int sT, out int sH1, out int sH2);
            foreach (var a in js.res.arms)
            {
                bool host = hostA >= 0 && (a.id == hostA || a.id == hostB), spl = split9 && (a.id == sT || a.id == sH1 || a.id == sH2); host |= spl;
                if (!SpThruOld && (a.id == spThruA || a.id == spThruB)) continue;
                var e = map.edges[a.id]; int n = js.nodes.Contains(e.a) ? e.a : e.b; bool fromA = e.a == n;
                float row = js.rowOf.TryGetValue(a.id, out float rw) ? rw : 0f, old = trims.control.TrimAt(e, n);
                // a side road's lines end at its stop bar (MUTCD 3B.16), not at the fork
                bool on8 = SpGen8On && SpSlipJoint(map, js, a.id, n); if (on8) old = 0f;   // (ROADSALL) a road runs straight on where a slip leaves it
                float bar = SpStopBarAt(map, trims, e, n); if (bar > old) old = bar; else old = LbEnd(old, bar);
                float oldEdge = on8 ? 0f : SpOneLinesOn ? trims.control.TrimAt(e, n) : old;   // (PATCH-7) an edge line runs on past the bar, as on the ribbon
                bool bend9 = spBendHost != null && (spBendHost.a == a.id || spBendHost.b == a.id); if (bend9 || (spl && spAxis.Count > 0 && (js.res.arms.Count == 3 || a.id == hostA || a.id == hostB))) old = oldEdge = 0f;   // (a hook made straight leaves no bend: the lines run to the node all the same, n9426)
                int fork9 = -1; foreach (var fk in spBendSide) if (fk.a == a.id) fork9 = fk.edgeA; else if (fk.b == a.id) fork9 = fk.edgeB;
                float gap7 = SpOneLinesOn ? 0.02f : 0.3f;   // (PATCH-7: 0.3 m left out was a 0.29 m hole in every line at the row, n7226)
                if (fork9 < 0 && Mathf.Min(old, oldEdge) >= row - gap7) continue;   // its ribbon reaches as far as it did
                float sRow = fromA ? row : e.length - row, sOld = fromA ? old : e.length - old;
                if (SpOneLinesOn) SpRibbonLines(e, sRow, spCarry); else LineModel.LinesAt(e, sRow, spCarry);
                var lay = LineModel.LayoutOf(e);
                int slot = (int)SlotOf(e.profile, SurfaceOf(e, false));
                float dirS = fromA ? -1f : 1f;   // travel: from the row toward the node
                int inner9 = -1; foreach (var fk in spBendSide) { if (fk.b == a.id) inner9 = -2; else if (SpForkInner(map, js, fk, out int y9, out int ky9, out _) && y9 == a.id) inner9 = ky9; }   // (ROADSALL) a fork's inner lines: dotted (SpForkDots)
                // (PATCH-4) a side the arm shares with its neighbour (a fork, a divided road's carriageways to the nose) has no
                // outline for SpEdgeLines to follow: its edge line is carried from the row like the others (n10537's yellow)
                bool shL = false, shR = false;
                var partners = new List<int>(2);
                foreach (var b2 in js.res.arms) { if (SpOpenPairs.Contains(((long)a.id << 32) | (uint)b2.id)) { shL = true; partners.Add(b2.id); } if (SpOpenPairs.Contains(((long)b2.id << 32) | (uint)a.id)) { shR = true; partners.Add(b2.id); } }
                // (PATCH-5) a side road's lines end at the through road's carriageway (never across its lines: n997, n1011)
                if (SpLaneOn && spThruA >= 0 && a.id != spThruA && a.id != spThruB) { partners.Add(spThruA); partners.Add(spThruB); }
                // (PATCH-5) a fork's other road (within 60 deg): its lines and this one's meet, never cross (n850, n1718)
                if (SpLaneOn) foreach (var b2 in js.res.arms)
                {
                    if (b2.id == a.id || partners.Contains(b2.id)) continue;
                    var eb = map.edges[b2.id]; int nb2 = js.nodes.Contains(eb.a) ? eb.a : eb.b;
                    if (Vector2.Dot(OutDir(e, n), OutDir(eb, nb2)) > 0.5f) partners.Add(b2.id);
                }
                float cut9 = 0f;
                foreach (var la in spCarry)
                {
                    byte kd = lay.kind[la.k];
                    bool edgeLn = kd == LineModel.KEdgeP || kd == LineModel.KEdgeM; if (PwOff(e, la.k) || FyWhole(e) && YcIsYellow(e, la.k)) continue;   // (LANES 145) laid from the profile; (MEDIANS 145) the yellow line too
                    bool fork = fork9 == la.k; if (edgeLn && !fork && (inner9 == la.k || inner9 == -2)) continue;
                    if (SpOneLinesOn) { float to = fork ? 0f : edgeLn ? oldEdge : old; cut9 = 0f; if (split9 && a.id == sT && to < 0.5f) to = Mathf.Max(to, cut9 = SpSwingCut(map, js, sT, la.k, sH1, sH2)); if (to >= row - gap7) continue; sOld = fromA ? to : e.length - to; }
                    else if (edgeLn)
                    {
                        bool armLeft = fromA ? la.lat > 0f : la.lat < 0f;
                        if (!(armLeft ? shL : shR) || !RaRibbonPaints(e, la.k)) continue;
                    }
                    bool nine = spHost9a >= 0 && (fork || a.id == spHost9a || a.id == spHost9b) && (cut9 > 0f || (fromA ? sOld : e.length - sOld) < 1f);   // (ROADSALL) the line's place on the one curve, met at the node
                    float meet7 = !nine && SpOneLinesOn && host && edgeLn && oldEdge < 1f ? SpEdgeMeet(map, js, e, la, spl ? SpSplitOther(map, js, a.id, la, sT, sH1, sH2) : a.id == hostA ? hostB : hostA) : 0f;
                    bool far9 = edgeLn && !host && !fork && SpFarLine(map, e, n, la.lat); if (far9) SpAwayThrough++;   // (ROADSALL) the slip's ribbon lies across the whole road at the node: the edge line on the other side runs on
                    var st = throughPool.Count > 0 ? throughPool.Pop() : new ThroughStrip(); st.armA = a.id; st.armB = nine ? SpPartner9(a.id, la.k) : -1;
                    float PH = lay.half; st.half = PH; st.slot = slot;
                    float srcM = lay.srcM[la.k]; st.uR = (srcM + PH) / lay.W; st.uL = (srcM - PH) / lay.W;
                    if (dirS < 0f) { float t0 = st.uR; st.uR = st.uL; st.uL = t0; }
                    st.x0 = st.z0 = float.MaxValue; st.x1 = st.z1 = float.MinValue;
                    float len = Mathf.Abs(sOld - sRow);
                    bool synth = lay.synth[la.k]; var at9 = SpCarrySteps(e, la.k, sRow, sOld); bool none10 = spl && edgeLn && a.id != sT && !nine && SpSplitNone(map, js, e, la.k, sT), swung = false;
                    for (int q = 0; q < at9.Count; q++)
                    {
                        float s = sRow + dirS * len * at9[q];
                        var t = SpTanAt(e, s, len * at9[q]); var lft = new Vector2(-t.y, t.x);
                        // (ROADSALL) at the line's own place there (a taper, the lane plan's shift), not where it stood at the row; (PATCH-7)
                        // the through road's two edge lines eased to meet at the node (meet7 is read there)
                        float lat = la.lat; if (q > 0) { LineModel.LinesAt(e, s, raLines); foreach (var l2 in raLines) if (l2.k == la.k) { lat = l2.lat; break; } }
                        var p = SpP(e, s) + lft * (lat + (meet7 != 0f ? meet7 * SpSm(at9[q]) : 0f)); if (nine) SpLineAt9(map, js, e, s, lat, la.k, out p, out lft);
                        if (spl && edgeLn && a.id != sT && !nine && SpSplitLine(map, js, e, la.k, sT, s, out var p10, out var l10)) { p = p10; lft = l10; swung = SpFarSwingOn; }   // (ROADSALL) a half's yellow line swings into the centre line
                        bool off10 = none10 || (edgeLn && q > 0 && !SpKeepIn(js, ref p, PH));   // (ROADSALL) an edge line stays on the pavement
                        if (spl && !edgeLn && a.id != sT && q > 0 && e.oneway) off10 = SpPinch(map, js, e, sT, s, p, lft, nine);   // (ROADSALL)
                        // never into another arm's carriageway (a line runs on only over its own road)
                        if (q > 0 && !host && !fork && !far9 && !swung && SpInOtherArm(map, js, a.id, p)) break;
                        // (PATCH-4) a shared pair's lines end where they meet the partner's ribbon (the V of a fork), never cross it (n10378)
                        if (q > 0 && !host && !fork && !far9 && !swung && partners.Count > 0 && SpInRibbon(map, partners, p)) break;
                        // (PATCH-5) never into another road's lane where that road is drawn (past its own trim): n2365
                        if (q > 0 && !host && !fork && !far9 && !swung && SpLaneOn && SpInLane(map, trims, js, a.id, -1, p)) break;
                        if (SpCarryTell != null && edgeLn && q > 0) SpCarryTell.Append($"    e{a.id} k{la.k} q{q} s {s:0.0} p {p.x - js.origin.x:0.0},{p.y - js.origin.y:0.0} away {SpLineAway(e, la.k, s - dirS * len * 0.5f * (at9[q] - at9[q - 1]))} off {off10} far {far9} host {host} in {SpInOtherArm(map, js, a.id, p, a.id == hostA ? hostB : hostA, SpAwayOn ? (la.lat > 0f ? 1 : -1) : 0)}\n");
                        var cq = new Vector2(p.x - origin.x, p.y - origin.z);
                        var nl = dirS > 0f ? lft : -lft;
                        float v = (e.vOff + e.vDir * s) / RoadVTile;
                        st.c.Add(cq); st.n.Add(nl); st.v.Add(v);
                        st.x0 = Mathf.Min(st.x0, cq.x - PH); st.x1 = Mathf.Max(st.x1, cq.x + PH); st.z0 = Mathf.Min(st.z0, cq.y - PH); st.z1 = Mathf.Max(st.z1, cq.y + PH);
                        if (q > 0) { float smid = s - dirS * len * 0.5f * (at9[q] - at9[q - 1]); st.paint.Add((!synth || Mathf.Repeat(0.5f * (st.v[q] + st.v[q - 1]), 1f) < 0.25f) && !SpLineAway(e, la.k, smid) && !off10
                            // (PATCH-7) the through road's edge line is broken over the mouth of the road that joins on that side
                            && !(host && !spl && !fork && edgeLn && SpInOtherArm(map, js, a.id, p, a.id == hostA ? hostB : hostA, SpAwayOn ? (la.lat > 0f ? 1 : -1) : 0))); }
                    }
                    if (synth && SpStubOn) SpNoStub(st, (host || nine) && !spl);
                    SpThinStrip(st); throughStrips.Add(st); SpCarried++;
                }
            }
        }
        /// <summary>(LANES-8) An earlier mark of the road says how line k is drawn at s: on the ribbon the first one holds (ProfileMarks), so in the patch
        /// too. Both laid, "to the bar" and "turn-only" were one line twice in one place and neither was left (n8327: the turn lanes' lines
        /// ended 7 m short of the stop line).</summary>
        static bool SpMarkedBefore(List<PaintMark> ms, PaintMark mk, float s)
        {
            foreach (var o in ms)
            {
                if (ReferenceEquals(o, mk)) return false;
                if (o.k == mk.k && o.k >= 0 && (o.style == MkLS || o.style == MkYS || o.style == MkDW) && s >= Mathf.Min(o.s0, o.s1) && s <= Mathf.Max(o.s0, o.s1)) return true;
            }
            return false;
        }
        /// <summary>(PATCH-2) THE LINE MARKS INSIDE A PATCH, at their own place: a turn-only / lane-use line drawn solid (MkLS),
        /// a forced-solid yellow (MkYS), a dotted extension or a dotted mouth (MkDW: 0.9144 m dots every 3.6576 m, 0.2 m wide,
        /// the colour of the line it extends) - on the line's own lateral (LineModel.LinesAt, line k) over the mark's span
        /// between the node and the row, cut into the patch.</summary>
        static readonly List<LineModel.LineAt> spMk = new List<LineModel.LineAt>(12);
        public static int SpMarkStrips;
        /// <summary>(LANES-8, tools) every mark laid inside a patch and what cut it; null = not kept.</summary>
        public static System.Text.StringBuilder SpMarkTrace;
        static float PaintedM(ThroughStrip st) { float m = 0f; for (int q = 0; q + 1 < st.c.Count && q < st.paint.Count; q++) if (st.paint[q]) m += (st.c[q + 1] - st.c[q]).magnitude; return m; }
        static void SpMarkLines(CityMap map, Trims trims, JunctionSurfaces.Built js, Vector3 origin)
        {
            if (!MarksOn) return;
            int hostM = -1, hostN = -1; if (SpOneLinesOn) SpHostPair(map, trims, js, out hostM, out hostN);
            var all8 = new List<(int e, float row)>(); foreach (var kv in js.rowOf) all8.Add((kv.Key, kv.Value)); if (js.slip) foreach (int ei in js.inside) all8.Add((ei, -1f));   // (ROADSALL) a slip junction's inside roads too
            foreach (var kv in all8)
            {
                var e = map.edges[kv.e]; bool in8 = kv.row < 0f, atA = js.nodes.Contains(e.a);
                float lo = in8 || atA ? 0f : e.length - kv.row, hi = in8 ? e.length : atA ? kv.row : e.length;
                var ms = MarksOf(e.index); if (ms == null) continue;
                var lay = LineModel.LayoutOf(e); float bar7 = LineToBarOn && !in8 ? SpStopBarAt(map, trims, e, atA ? e.a : e.b) : -1f;
                foreach (var mk in ms)
                {
                    bool own8 = SpOwnLat(mk);
                    if (mk.style != MkLS && mk.style != MkDW && mk.style != MkYS && !own8) continue; if (!own8 && (PwOff(e, mk.k) || FyWhole(e) && mk.k >= 0 && YcIsYellow(e, mk.k))) continue;
                    // (PATCH-7) the dotted line over "the mouth of" a road that is in truth the one that runs through (the other one stops)
                    if (mk.style == MkDW && hostM >= 0 && e.index != hostM && e.index != hostN && mk.what != null && (mk.what.EndsWith("mouth of e" + hostM) || mk.what.EndsWith("mouth of e" + hostN))) continue;
                    // (PATCH-7) a mark's span often runs to the node; the old ribbon showed it only to its own trim (n1238, n774: lane
                    // lines drawn on through the crosswalk into the middle of the junction)
                    float old7 = SpOneLinesOn && trims.control != null ? trims.control.TrimAt(e, atA ? e.a : e.b) : 0f; if (bar7 > 0f && bar7 < old7 && !own8 && mk.style != MkDW) old7 = bar7;   // (LANES 12-25) and as far as a stop bar that stands nearer (Queens Road at n10797)
                    float lo7 = atA ? Mathf.Max(lo, old7) : lo, hi7 = atA ? hi : Mathf.Min(hi, e.length - old7);
                    if (in8 && trims.control != null) { lo7 = map.nodeEdges[e.a].Count >= 3 ? trims.control.TrimAt(e, e.a) : 0f; hi7 = e.length - (map.nodeEdges[e.b].Count >= 3 ? trims.control.TrimAt(e, e.b) : 0f); }
                    float s0 = Mathf.Max(lo7, Mathf.Min(mk.s0, mk.s1)), s1 = Mathf.Min(hi7, Mathf.Max(mk.s0, mk.s1));
                    if (s1 - s0 < 0.2f || (!own8 && (mk.k < 0 || mk.k >= lay.kind.Length))) continue;
                    byte lk = mk.k >= 0 && mk.k < lay.kind.Length ? lay.kind[mk.k] : LineModel.KEdgeM; bool dot8 = mk.style == MkDW || mk.style == MkAuxDW;
                    bool yellow = mk.style == MkYS || ((lk == LineModel.KYellow || lk == LineModel.KYellowDash) && mk.style == MkDW && mk.what != StripOpens) || (mk.style == MkLS && (lk == LineModel.KYellow || lk == LineModel.KYellowDash) && mk.what != "centre pocket" && mk.what != "middle strip");   // (LANES-8) a centre lane's pocket: white where the yellow pair was
                   
                    RsPaintU(e, yellow, out int slot, out float uR, out float uL);
                    float half = mk.style == MkCH || mk.style == MkGoreCH ? CHHalf : dot8 ? 0.10f : lay.half;
                    var st = throughPool.Count > 0 ? throughPool.Pop() : new ThroughStrip(); st.armA = e.index; st.armB = mk.style == MkDW ? -4 : -1;
                    st.half = half; st.slot = slot; st.uR = uR; st.uL = uL;
                    st.x0 = st.z0 = float.MaxValue; st.x1 = st.z1 = float.MinValue;
                    int steps = Mathf.Max(1, Mathf.CeilToInt((s1 - s0) / 0.25f));
                    for (int q = 0; q <= steps; q++)
                    {
                        float s = Mathf.Lerp(s0, s1, (float)q / steps);
                        float lat = float.NaN; if (own8) lat = SpMarkLat(mk, e, s, ms); else { LineModel.LinesAt(e, s, spMk); foreach (var l in spMk) if (l.k == mk.k) lat = l.lat; }
                        if (float.IsNaN(lat)) { if (st.c.Count >= 2) break; st.c.Clear(); st.n.Clear(); st.v.Clear(); st.paint.Clear(); continue; }
                        var t = in8 ? e.TangentAt(s) : SpT(e, s); var lft = new Vector2(-t.y, t.x);
                        var p = (in8 ? e.PointAt(s) : SpP(e, s)) + lft * lat; if (!in8 && spHost9a >= 0 && (e.index == spHost9a || e.index == spHost9b)) SpLineAt9(map, js, e, s, lat, own8 ? -1 : mk.k, out p, out lft); var cq = new Vector2(p.x - origin.x, p.y - origin.z);
                        // (PATCH-5) never painted in another road's lane past its trim (n2365, n386: a lane-use line carried on its
                        // own lateral across the ramp's lane in the shared pavement)
                        // (PATCH-7) a crosswalk's gap in the line (MkOff) holds for a lane-use line too (n1238, n774: a line through the bars)
                        if (st.c.Count > 0) st.paint.Add(!(SpOneLinesOn && (mk.style != MkDW || mk.what == "turn lane opens") && SpLineOff(e, mk.k, Mathf.Lerp(s0, s1, (q - 0.5f) / steps))) && !(!own8 && SpMarkedBefore(ms, mk, Mathf.Lerp(s0, s1, (q - 0.5f) / steps))) && (!dot8 || Mathf.Repeat(s - 0.125f - mk.s0, 3.6576f) < 0.9144f) && !(SpLaneOn && mk.style != MkDW && SpMarkLaneHit(SpInLane(map, trims, js, e.index, -1, e.PointAt(Mathf.Lerp(s0, s1, (q - 0.5f) / steps)) + lft * lat))));
                        // (a dotted extension, MUTCD 3B.08, guides a turn ACROSS the other lanes: it keeps its dots - cut, its cycle broke: the census's e1 / e2)
                        st.c.Add(cq); st.n.Add(lft); st.v.Add(0f);
                        st.x0 = Mathf.Min(st.x0, cq.x - half); st.x1 = Mathf.Max(st.x1, cq.x + half); st.z0 = Mathf.Min(st.z0, cq.y - half); st.z1 = Mathf.Max(st.z1, cq.y + half);
                    }
                    if (SpMarkTrace != null)
                    {
                        int on = 0, off = 0, lane = 0; foreach (bool b in st.paint) if (b) on++;
                        for (int q = 0; q < steps; q++) { float sq = Mathf.Lerp(s0, s1, (q + 0.5f) / steps); if (SpLineOff(e, mk.k, sq)) off++; if (st.c.Count > 0 && SpInLane(map, trims, js, e.index, -1, new Vector2(st.c[Mathf.Min(q, st.c.Count - 1)].x + origin.x, st.c[Mathf.Min(q, st.c.Count - 1)].y + origin.z))) lane++; }
                        SpMarkTrace.Append($"    patch n{js.ownerNode} e{e.index} '{mk.what}' style {mk.style} k {mk.k} {s0:0.0}-{s1:0.0} row {kv.row:0.0} mouth {old7:0.0}: {on} of {steps} pieces painted, {off} in a gap, {lane} in another road's lane\n");
                        st.traced = $"e{e.index} '{mk.what}' k {mk.k}"; st.tracedOn = PaintedM(st);
                    }
                    if (st.c.Count >= 2) { SpThinStrip(st); throughStrips.Add(st); SpMarkStrips++; } else { st.c.Clear(); st.n.Clear(); st.v.Clear(); st.paint.Clear(); throughPool.Push(st); }
                }
            }
            void Left(string at)
            {
                if (SpMarkTrace == null) return;
                foreach (var st in throughStrips)
                {
                    if (st.traced == null) continue; float on = PaintedM(st);
                    if (Mathf.Abs(on - st.tracedOn) > 0.3f) SpMarkTrace.Append($"    patch n{js.ownerNode} {st.traced} {at}: {st.tracedOn:0.0} -> {on:0.0} m painted\n"); st.tracedOn = on;
                }
            }
            if (js.slip) { SpSlipTidy(map, js, origin); Left("where a slip road leaves"); }
            if (SpGen8On) { SpCrossTidy(map, js, origin); Left("where lines cross"); } if (LineModel.RowTieOn && js.survey) SpRowTie(map, trims, js, origin);   // (LANES 143)
            if (SpMarkTrace != null) foreach (var st in throughStrips) st.traced = null;
        }
        /// <summary>0 inside a survey patch's outline, else the distance to the nearest (looked for within reach; past it reach + 1).</summary>
        public static float SpPatchDistance(Vector2 q, float reach)
        {
            float best = reach + 1f;
            foreach (var b in JunctionSurfaces.All)
            {
                if (!b.survey || !b.Solved) continue;
                var p = q - b.origin;
                if (p.x < b.min.x - reach || p.x > b.max.x + reach || p.y < b.min.y - reach || p.y > b.max.y + reach) continue;
                var o = b.res.outline;
                if (JunctionOutline.InPoly(o, p)) return 0f;
                for (int i = 0; i < o.Count; i++)
                {
                    var a = o[i]; var ab = o[(i + 1) % o.Count] - a; float l2 = ab.sqrMagnitude;
                    float t = l2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2) : 0f;
                    best = Mathf.Min(best, (a + ab * t - p).magnitude);
                }
            }
            return best;
        }
        /// <summary>(PATCH-2) A strip with only the points it needs: an interior point goes when the paint is the same on both
        /// sides of it and it lies within 1 cm of the chord between its kept neighbours (chords to 12 m). Every point a strip
        /// keeps is a vertex the sheet is cut at; a 0.25 m sampled line made hundreds of tiny cuts (the census's seams).</summary>
        static void SpThinStrip(ThroughStrip st)
        {
            int m = st.c.Count; SpNoJump(st); if (m < 3) return;
            var keep = new List<int> { 0 }; int i = 0;
            while (i < m - 1)
            {
                int j = i + 1;
                for (int k = i + 2; k < m; k++)
                {
                    var ab = st.c[k] - st.c[i]; float len = ab.magnitude; if (len > 12f || len < 1e-4f) break;
                    bool ok = true;
                    for (int q = i + 1; q < k && ok; q++)
                    {
                        if (st.paint[q - 1] != st.paint[q]) ok = false;
                        float t = Vector2.Dot(st.c[q] - st.c[i], ab) / (len * len);
                        ok &= (st.c[i] + ab * t - st.c[q]).magnitude <= 0.01f;
                    }
                    if (!ok) break;
                    j = k;
                }
                keep.Add(j); i = j;
            }
            if (keep.Count == m) return;
            var c = new List<Vector2>(keep.Count); var nn = new List<Vector2>(keep.Count); var v = new List<float>(keep.Count); var p = new List<bool>(keep.Count);
            for (int k = 0; k < keep.Count; k++) { c.Add(st.c[keep[k]]); nn.Add(st.n[keep[k]]); v.Add(st.v[keep[k]]); if (k > 0) p.Add(st.paint[keep[k] - 1]); }
            st.c.Clear(); st.c.AddRange(c); st.n.Clear(); st.n.AddRange(nn); st.v.Clear(); st.v.AddRange(v); st.paint.Clear(); st.paint.AddRange(p);
        }
        /// <summary>Does p lie on another arm's carriageway (within its ribbon's half width of its line, near the node)?</summary>
        // ------------------------------------------------------------------ (PATCH-6) THE CLEAN SUBSET
        /// <summary>Every survey patch judged: the paint audit (lane, cross, jut, a ribbon's line ending at the row) and
        /// GROUND (the lattice's ground or paved ground standing above the patch's own surface anywhere in it, sampled every
        /// 0.5 m), JOIN (a row corner's fill height more than 10 mm off the ribbon's there), COVER (the fill's triangles
        /// cover the outline less its islands within 0.5 %). Failing owners go into SpPlanExclude. Returns the report.</summary>
        static bool SpFillY(JunctionOutline.Result r, Vector2 p, out float y)
        {
            y = 0f;
            for (int t = 0; t + 2 < r.tris.Count; t += 3)
            {
                int ia = r.tris[t], ib = r.tris[t + 1], ic = r.tris[t + 2];
                var A = r.fillVerts[ia]; var B = r.fillVerts[ib]; var C = r.fillVerts[ic];
                float det = (B.x - A.x) * (C.y - A.y) - (C.x - A.x) * (B.y - A.y); if (Mathf.Abs(det) < 1e-6f) continue;
                float w1 = ((p.x - A.x) * (C.y - A.y) - (C.x - A.x) * (p.y - A.y)) / det, w2 = ((B.x - A.x) * (p.y - A.y) - (p.x - A.x) * (B.y - A.y)) / det;
                if (w1 < -1e-4f || w2 < -1e-4f || w1 + w2 > 1.0001f) continue;
                y = r.fillY[ia] + w1 * (r.fillY[ib] - r.fillY[ia]) + w2 * (r.fillY[ic] - r.fillY[ia]); return true;
            }
            return false;
        }
        public static string SpAuditText = "";
        public static string SpCleanTest(CityMap map, Trims world)
        {
            SpPlanExclude.Clear();
            string audit = SpPaintAudit(map, world); SpAuditText = audit;
            var sb = new System.Text.StringBuilder();
            var kinds = new SortedDictionary<string, int[]>();   // kind: total, kept, ground, join, cover, paint
            foreach (var js in JunctionSurfaces.All)
            {
                if (!js.survey || !js.Solved) continue;
                string kd = SpKindOf(js.surveyKind); if (!kinds.TryGetValue(kd, out var kc)) kinds[kd] = kc = new int[6];
                kc[0]++;
                var r = js.res; var o = js.origin; var why = new System.Text.StringBuilder();
                if (SpAuditFail.TryGetValue(js.ownerNode, out var pf)) { why.Append("paint(" + pf.Trim() + ") "); kc[5]++; }
                // COVER
                float aOut = Mathf.Abs(SpArea(r.outline)); foreach (var h in r.holes) aOut -= Mathf.Abs(SpArea(h));
                float aTri = 0f;
                for (int t = 0; t + 2 < r.tris.Count; t += 3)
                {
                    var A = r.fillVerts[r.tris[t]]; var B = r.fillVerts[r.tris[t + 1]]; var C = r.fillVerts[r.tris[t + 2]];
                    aTri += 0.5f * Mathf.Abs((B.x - A.x) * (C.y - A.y) - (C.x - A.x) * (B.y - A.y));
                }
                if (aOut <= 0f || Mathf.Abs(aTri - aOut) > 0.005f * aOut + 0.05f) { why.Append($"cover({aTri:0.0}/{aOut:0.0} m2) "); kc[4]++; }
                // JOIN
                float worst = 0f;
                for (int i = 0; i < r.arms.Count; i++)
                    foreach (var rc in new[] { r.rowL[i], r.rowR[i] })
                    {
                        int bi = -1; float bd = 0.05f; for (int v = 0; v < r.fillVerts.Count; v++) { float dd = (r.fillVerts[v] - rc).magnitude; if (dd < bd) { bd = dd; bi = v; } }
                        if (bi < 0) { worst = Mathf.Max(worst, 1f); continue; }
                        worst = Mathf.Max(worst, Mathf.Abs(r.fillY[bi] - r.yL[i]));
                    }
                // ...and a car's step across each row on its lanes: the fill 0.25 m inside against the arm's own height 0.25 m out
                for (int i = 0; i < r.arms.Count; i++)
                {
                    var a = r.arms[i]; float s = Mathf.Min(r.sR[i], r.sL[i]);
                    var mid = 0.5f * (r.rowL[i] + r.rowR[i]); var across = r.rowL[i] - r.rowR[i]; float wd = across.magnitude; if (wd < 0.5f) continue;
                    var outw = new Vector2(across.y, -across.x).normalized; if (Vector2.Dot(outw, mid) < 0f) outw = -outw;
                    float gOut = r.grade[i] * 0.25f, yOut = 0.5f * (r.yL[i] + r.yR[i]) + gOut;   // (the row's own height and grade: a plan's arms carry no heights)
                    foreach (float f in new[] { 0.25f, 0.5f, 0.75f })
                    {
                        var q = r.rowR[i] + across * f - outw * 0.25f;
                        if (!SpFillY(r, q, out float yIn)) continue;
                        // the step beyond the ribbon's own grade over 0.5 m
                        float step = Mathf.Abs((yOut - yIn) - 2f * gOut);   // (PATCH-7: the grade over the whole half metre; half of it read every road over 4 % as a step)
                        worst = Mathf.Max(worst, step);
                    }
                }
                if (worst > 0.01f) { why.Append($"join({worst * 1000f:0} mm) "); kc[3]++; }
                // GROUND
                float lo = float.MaxValue; var mn = new Vector2(float.MaxValue, float.MaxValue); var mx = -mn;
                foreach (var q in r.outline) { mn = Vector2.Min(mn, q); mx = Vector2.Max(mx, q); }
                int above = 0; Vector2 at = default;
                for (int t = 0; t + 2 < r.tris.Count && above == 0; t += 3)
                {
                    int ia = r.tris[t], ib = r.tris[t + 1], ic = r.tris[t + 2];
                    var A = r.fillVerts[ia]; var B = r.fillVerts[ib]; var C = r.fillVerts[ic];
                    var tmn = Vector2.Min(A, Vector2.Min(B, C)); var tmx = Vector2.Max(A, Vector2.Max(B, C));
                    float det = (B.x - A.x) * (C.y - A.y) - (C.x - A.x) * (B.y - A.y); if (Mathf.Abs(det) < 1e-6f) continue;
                    for (float x = Mathf.Ceil(tmn.x * 2f) / 2f; x <= tmx.x && above == 0; x += 0.5f)
                        for (float z = Mathf.Ceil(tmn.y * 2f) / 2f; z <= tmx.y; z += 0.5f)
                        {
                            float w1 = ((x - A.x) * (C.y - A.y) - (C.x - A.x) * (z - A.y)) / det, w2 = ((B.x - A.x) * (z - A.y) - (x - A.x) * (B.y - A.y)) / det;
                            if (w1 < 0f || w2 < 0f || w1 + w2 > 1f) continue;
                            float y = r.fillY[ia] + w1 * (r.fillY[ib] - r.fillY[ia]) + w2 * (r.fillY[ic] - r.fillY[ia]);
                            float gy = LatticeY(map, x + o.x, z + o.y);
                            if (gy > y + 0.002f) { above++; at = new Vector2(x + o.x, z + o.y); break; }
                        }
                }
                if (above > 0) { if (!SpClearOn) why.Append($"ground@{at.x:0.0},{at.y:0.0} "); kc[2]++; }   // (PATCH-7: cut away at the end of the tile, SpClearPatches; still counted)
                if (why.Length > 0) { SpPlanExclude.Add(js.ownerNode); sb.Append($"n{js.ownerNode}\t{kd}\t{why}\n"); }
                else kc[1]++;
            }
            var head = new System.Text.StringBuilder("CLEAN SUBSET (kind: patches -> kept; failing ground / join / cover / paint)\n");
            int tot = 0, kept = 0;
            foreach (var kv in kinds) { head.Append($"  {kv.Key}: {kv.Value[0]} -> {kv.Value[1]}; ground {kv.Value[2]}, join {kv.Value[3]}, cover {kv.Value[4]}, paint {kv.Value[5]}\n"); tot += kv.Value[0]; kept += kv.Value[1]; }
            head.Insert(0, $"CLEAN SUBSET: {kept} of {tot} patches kept\n");
            return head + audit.Split('\n')[0] + "\n" + sb;
        }
        // ------------------------------------------------------------------ (PATCH-5) THE PAINT / OUTLINE AUDIT (every patch)
        /// <summary>For every survey patch: its paint built as a tile would (origin 0: world coordinates) and judged -
        /// LANE: a painted piece of one road's line inside another arm's lane past that arm's trim; CROSS: two lines of
        /// different roads crossing (not at their ends); CORNER: an outline corner turning 45 deg more than the survey's
        /// own edge there (rows' corners excepted). Returns the report; counts in SpAudit*.</summary>
        public static int SpAuditLane, SpAuditCross, SpAuditCorner, SpAuditPatches, SpAuditRowEnd;
        public static readonly Dictionary<int, string> SpAuditFail = new Dictionary<int, string>();
        public static readonly HashSet<int> SpPlanExclude = new HashSet<int>();
        static readonly List<Vector2> spAuditEnds = new List<Vector2>();
        static readonly SortedDictionary<string, int> SpAuditSrc = new SortedDictionary<string, int>(System.StringComparer.Ordinal);
        public static string SpPaintAudit(CityMap map, Trims world)
        {
            var sb = new System.Text.StringBuilder(); SpAuditLane = SpAuditCross = SpAuditCorner = SpAuditPatches = SpAuditRowEnd = 0; SpAuditSrc.Clear(); SpAuditFail.Clear();
            var trims = SurfaceTrims(map, world);
            var byKind = new SortedDictionary<string, int[]>();
            foreach (var js in JunctionSurfaces.All)
            {
                if (!js.survey || !js.Solved) continue;
                SpAuditPatches++;
                int lane = 0, cross = 0, corner = 0, cutHere = 0; var where = new System.Text.StringBuilder();
                try
                {
                    var o3 = Vector3.zero;
                    int cut0 = SpCarryCut + SpThruCut + SpMarkLaneCut;
                    var cuts = new int[6];
                    SpThroughLines(map, trims, js, o3); cuts[0] = throughStrips.Count; SpCarryLines(map, trims, js, o3); cuts[1] = throughStrips.Count; SpEdgeLines(map, js, o3); cuts[2] = throughStrips.Count;
                    SpGlyphs(map, trims, js, o3); cuts[3] = throughStrips.Count; SpStopBars(map, trims, js, o3); cuts[4] = throughStrips.Count; SpMarkLines(map, trims, js, o3); cuts[5] = throughStrips.Count;
                    string Src(int k) { string[] nm = { "thru", "carry", "edge", "glyph", "bar", "mark" }; for (int z = 0; z < 6; z++) if (k < cuts[z]) return nm[z]; return "?"; }
                    var S = throughStrips;
                    cutHere = SpCarryCut + SpThruCut + SpMarkLaneCut - cut0;
                    int hA9 = -1, hB9 = -1; if (SpOneLinesOn) SpHostPair(map, trims, js, out hA9, out hB9);
                    spAuditEnds.Clear(); foreach (var st in S) if (st.c.Count >= 2 && st.armA != -3 || st.c.Count >= 2) { spAuditEnds.Add(st.c[0]); spAuditEnds.Add(st.c[st.c.Count - 1]); }
                    for (int i = 0; i < S.Count; i++)
                    {
                        var A = S[i]; if (A.armA == -3) continue;
                        bool glyph = A.c.Count <= 2 || A.armB == -4;   // (a dotted extension crosses lanes by design)
                        for (int q = 0; q + 1 < A.c.Count && q < A.paint.Count; q++)
                        {
                            if (!A.paint[q]) continue;
                            var m = 0.5f * (A.c[q] + A.c[q + 1]);
                            // (PATCH-7) the through road's own lines run where they ran: the road that joins is in their way, not they in its lane
                            if (!glyph && !(hA9 >= 0 && (A.armA == hA9 || A.armA == hB9)) && SpInLane(map, trims, js, A.armA, A.armB, m)) { lane++; string sr = Src(i); SpAuditSrc.TryGetValue(sr, out int sc); SpAuditSrc[sr] = sc + 1; if (lane <= 2) where.Append($" lane@{m.x:0.0},{m.y:0.0}(e{A.armA} {sr})"); }
                        }
                        for (int j = i + 1; j < S.Count; j++)
                        {
                            var B = S[j]; if (B.armA == -3) continue;
                            if (A.armA == B.armA || (A.armB >= 0 && (A.armB == B.armA || A.armB == B.armB)) || (B.armB >= 0 && B.armB == A.armA)) continue;
                            if (A.c.Count < 2 || B.c.Count < 2 || A.c.Count <= 2 && B.c.Count <= 2) continue;
                            if (A.x1 < B.x0 || B.x1 < A.x0 || A.z1 < B.z0 || B.z1 < A.z0) continue;
                            bool hit = false; Vector2 at = default;
                            for (int qa = 0; qa + 1 < A.c.Count && !hit; qa++)
                            {
                                if (qa >= A.paint.Count || !A.paint[qa]) continue;
                                for (int qb = 0; qb + 1 < B.c.Count && !hit; qb++)
                                {
                                    if (qb >= B.paint.Count || !B.paint[qb]) continue;
                                    if (!SpSegX(A.c[qa], A.c[qa + 1], B.c[qb], B.c[qb + 1])) continue;
                                    var x = 0.5f * (A.c[qa] + B.c[qb]);
                                    bool endA = (x - A.c[0]).magnitude < 0.6f || (x - A.c[A.c.Count - 1]).magnitude < 0.6f;
                                    bool endB = (x - B.c[0]).magnitude < 0.6f || (x - B.c[B.c.Count - 1]).magnitude < 0.6f;
                                    if (endA || endB) continue;
                                    hit = true; at = x;
                                }
                            }
                            if (hit) { cross++; if (cross <= 2) where.Append($" cross@{at.x:0.0},{at.y:0.0}(e{A.armA} {Src(i)}/e{B.armA} {Src(j)})"); }
                        }
                    }
                }
                finally { ReleaseStrips(); }
                // the outline's corners against the survey's
                var tr = JoTruthSource?.Invoke(js.ownerNode);
                if (tr != null && tr.pave != null && tr.pave.Count >= 3)
                {
                    var ol = new List<Vector2>(); foreach (var q in js.res.outline) ol.Add(q + js.origin);
                    var rc = new List<Vector2>(); for (int i = 0; i < js.res.rowL.Length; i++) { rc.Add(js.res.rowL[i] + js.origin); rc.Add(js.res.rowR[i] + js.origin); }
                    // JUT: next to a row's corner (on its free side) the outline steps sideways (a square meet), over 0.3 m
                    for (int i = 0; i < ol.Count; i++)
                    {
                        int ci = -1; for (int r = 0; r < rc.Count; r++) if ((rc[r] - ol[i]).magnitude < 0.3f) ci = r;
                        if (ci < 0) continue;
                        int ai = ci / 2; var rv = js.res.rowL[ai] - js.res.rowR[ai]; if (rv.sqrMagnitude < 1e-4f) continue;
                        var nrm = rv.normalized; var tg = new Vector2(-nrm.y, nrm.x);
                        foreach (int nb in new[] { (i + 1) % ol.Count, (i - 1 + ol.Count) % ol.Count })
                        {
                            bool other = false; foreach (var r in rc) if ((r - ol[nb]).magnitude < 0.3f) other = true;
                            if (other) continue;
                            var dd = ol[nb] - ol[i]; float al = Mathf.Abs(Vector2.Dot(dd, tg)), la = Mathf.Abs(Vector2.Dot(dd, nrm));
                            // (PATCH-7) between two rows side by side (a gore's or a median's nose) the edge runs across: no jut
                            bool nose7 = false; for (int r2 = 0; r2 < rc.Count && !nose7; r2++) nose7 = r2 / 2 != ai && (rc[r2] - ol[i]).magnitude < 5f;
                            if (al < 0.3f && la > 0.3f && la < 3f && !nose7) { corner++; if (corner <= 2) where.Append($" jut@{ol[i].x:0.0},{ol[i].y:0.0}({la:0.00} m)"); }
                        }
                    }
                    for (int i = 0; i < ol.Count && false; i++)
                    {
                        bool atRow = false; foreach (var r in rc) if ((r - ol[i]).magnitude < 0.6f) atRow = true;
                        if (atRow) continue;
                        float tO = SpTurnAt(ol, i, 1.5f); if (Mathf.Abs(tO) < 60f) continue;
                        int bi = 0; float bd = float.MaxValue; for (int k = 0; k < tr.pave.Count; k++) { float d = (tr.pave[k] - ol[i]).sqrMagnitude; if (d < bd) { bd = d; bi = k; } }
                        float tS = SpTurnAt(tr.pave, bi, 1.5f);
                        if (Mathf.Abs(tO) - Mathf.Abs(tS) > 45f) { corner++; if (corner <= 2) where.Append($" corner@{ol[i].x:0.0},{ol[i].y:0.0}({tO:0}/{tS:0} deg)"); }
                    }
                }
                SpAuditLane += lane; SpAuditCross += cross; SpAuditCorner += corner;
                string kd = SpKindOf(js.surveyKind); if (!byKind.TryGetValue(kd, out var ka)) byKind[kd] = ka = new int[4];
                ka[0]++; if (lane > 0) ka[1]++; if (cross > 0) ka[2]++; if (corner > 0) ka[3]++;
                // ROW ENDS: every line the ribbon draws at the row (not switched off there) has a strip ending within 0.8 m of it
                int rowEnd = 0;
                {
                    var ends = new List<Vector2>(); foreach (var st in spAuditEnds) ends.Add(st);
                    var la = new List<LineModel.LineAt>();
                    foreach (var kv in js.rowOf)
                    {
                        var e = map.edges[kv.Key]; bool atA = js.nodes.Contains(e.a); float sRow = atA ? kv.Value : e.length - kv.Value;
                        if (kv.Value < 0.5f || kv.Value > e.length - 0.5f) continue;
                        int nd7 = atA ? e.a : e.b; float old7 = trims.control != null ? trims.control.TrimAt(e, nd7) : 0f, bar7 = SpStopBarAt(map, trims, e, nd7);
                        if (SpOneLinesOn) SpRibbonLines(e, sRow, la); else LineModel.LinesAt(e, sRow, la);
                        var tg = e.TangentAt(sRow); var lf = new Vector2(-tg.y, tg.x);
                        foreach (var l in la)
                        {
                            if (SpLineAway(e, l.k, sRow + (atA ? 0.3f : -0.3f)) || SpLineAway(e, l.k, sRow - (atA ? 0.3f : -0.3f)) && !SpLineOff(e, l.k, sRow - (atA ? 0.3f : -0.3f)) || (!SpOneLinesOn && !RaRibbonPaints(e, l.k))) continue;   // (ROADSALL) a line the ribbon does not paint does not end
                            // (PATCH-7) the old junction's ribbon ended there too (its trim, or a side road's stop bar)
                            if (SpOneLinesOn && (SpIsEdgeLine(e, l.k) ? old7 : Mathf.Max(old7, bar7)) >= kv.Value - 0.3f) continue;
                            var p = e.PointAt(sRow) + lf * l.lat; bool got = false;
                            foreach (var q in ends) if ((q - p).sqrMagnitude < 0.64f) { got = true; break; }
                            if (!got) { rowEnd++; if (rowEnd <= 1) where.Append($" rowend@{p.x:0.0},{p.y:0.0}(e{e.index} k{l.k})"); }
                        }
                    }
                }
                SpAuditRowEnd += rowEnd;
                // (PATCH-6) a line the lane / crossing rules cut short ends in open pavement (the census's d and c3): not clean
                if (SpOneLinesOn) cutHere = 0;   // (PATCH-7) a V where two roads' lines meet is a V in the old junction too: the census of the finished tile judges it
                if (lane + cross + corner + rowEnd + cutHere > 0) SpAuditFail[js.ownerNode] = (lane > 0 ? "lane " : "") + (cross > 0 ? "cross " : "") + (corner > 0 ? "jut " : "") + (rowEnd > 0 ? "rowend " : "") + (cutHere > 0 ? "cut" : "");
                if (lane + cross + corner + rowEnd > 0) sb.Append($"n{js.ownerNode}\t{kd}\tlane {lane}\tcross {cross}\tcorner {corner}\t{where}\n");
            }
            var head = new System.Text.StringBuilder($"PAINT / OUTLINE AUDIT: {SpAuditPatches} patches; lane pieces {SpAuditLane}, crossings {SpAuditCross}, juts at rows {SpAuditCorner}, lines ending at a row {SpAuditRowEnd}\n  lane pieces by source:");
            foreach (var kv in SpAuditSrc) head.Append($" {kv.Key} {kv.Value};"); head.Append("\n");
            foreach (var kv in byKind) head.Append($"  {kv.Key}: {kv.Value[0]} patches; with a line in another lane {kv.Value[1]}, with crossing lines {kv.Value[2]}, with a jut at a row {kv.Value[3]}\n");
            return head + sb.ToString();
        }
        /// <summary>The ring's turn (deg, signed) at vertex i between the points arc d back and d on.</summary>
        static float SpTurnAt(List<Vector2> r, int i, float d)
        {
            int m = r.Count; Vector2 P(int k) => r[((k % m) + m) % m];
            Vector2 back = P(i), fwd = P(i); float acc = 0f;
            for (int k = 1; k < m && acc < d; k++) { acc += (P(i - k) - P(i - k + 1)).magnitude; back = P(i - k); }
            acc = 0f; for (int k = 1; k < m && acc < d; k++) { acc += (P(i + k) - P(i + k - 1)).magnitude; fwd = P(i + k); }
            var u = P(i) - back; var v = fwd - P(i); if (u.sqrMagnitude < 1e-6f || v.sqrMagnitude < 1e-6f) return 0f;
            return Vector2.SignedAngle(u, v);
        }
        public static int SpThruCut;
        public static int SpRowToTrim, SpNoses;
        public static bool SpNoseOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_NOSE") != "0";
        /// <summary>(PATCH-5) the nearest point of a closed ring to p: its segment, fraction and distance.</summary>
        static bool SpNearOnRing(List<Vector2> r, Vector2 p, out int seg, out float u, out float dist)
        {
            seg = -1; u = 0f; dist = float.MaxValue; int m = r.Count;
            for (int i = 0; i < m; i++)
            {
                var a = r[i]; var ab = r[(i + 1) % m] - a; float l2 = ab.sqrMagnitude; if (l2 < 1e-10f) continue;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2); float d = (a + ab * t - p).magnitude;
                if (d < dist) { dist = d; seg = i; u = t; }
            }
            return seg >= 0;
        }
        public static bool SpRowToTrimOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_ROWTRIM") != "0";
        public static bool SpLaneOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_LANE") != "0";
        /// <summary>(PATCH-5) p (world) lies in the lane of one of the patch's arms other than a / b, past that arm's own trim
        /// (the rule's: where its ribbon is drawn in the old junction) - a line of another road there crosses its lane.</summary>
        static bool SpInLane(CityMap map, Trims trims, JunctionSurfaces.Built js, int a, int b, Vector2 p)
        {
            var ctl = trims.control ?? trims;
            foreach (var arm in js.res.arms)
            {
                if (arm.id == a || arm.id == b) continue;
                var e = map.edges[arm.id]; int n = js.nodes.Contains(e.a) ? e.a : e.b;
                CityElevation.ProjectOn(e, p, out float s);
                float sN = e.a == n ? s : e.length - s;
                if (sN <= ctl.TrimAt(e, n) + 0.3f) continue;
                var q = e.PointAt(s); var t = e.TangentAt(s); var lft = new Vector2(-t.y, t.x);
                if (Mathf.Abs(Vector2.Dot(p - q, t)) > 1f) continue;
                float lat = Vector2.Dot(p - q, lft); LineModel.Extents(e, s, out float eM, out float eP);
                if (lat < eP - 0.15f && lat > -eM + 0.15f) return true;
            }
            return false;
        }        /// <summary>(PATCH-4) p lies within one of these edges' ribbons (its lateral extents, anywhere along it).</summary>
        static bool SpInRibbon(CityMap map, List<int> edges, Vector2 p)
        {
            foreach (int ei in edges)
            {
                var e = map.edges[ei];
                CityElevation.ProjectOn(e, p, out float s);
                var q = e.PointAt(s); var t = e.TangentAt(s); var lft = new Vector2(-t.y, t.x);
                float lat = Vector2.Dot(p - q, lft); LineModel.Extents(e, s, out float eM, out float eP);
                if (Mathf.Abs(Vector2.Dot(p - q, t)) < 2f && lat < eP - 0.05f && lat > -eM + 0.05f) return true;
            }
            return false;
        }        static bool SpInOtherArm(CityMap map, JunctionSurfaces.Built js, int self, Vector2 p, int also = -1, int onSide = 0)
        {
            foreach (var a in js.res.arms)
            {
                if (a.id == self || a.id == also) continue;
                var e = map.edges[a.id]; if (onSide != 0 && SpJoinSide(map, js, self, a.id) == -onSide) continue;
                CityElevation.ProjectOn(e, p, out float s);
                var q = e.PointAt(s); var t = e.TangentAt(s); var lft = new Vector2(-t.y, t.x);
                float lat = Vector2.Dot(p - q, lft); LineModel.Extents(e, s, out float eM, out float eP);
                float along = Vector2.Dot(p - q, t);
                // (PATCH-7) an arm's very end at the node is not its carriageway: two halves of one road meet there, their lines too
                if (SpOneLinesOn && (js.nodes.Contains(e.a) ? s : e.length - s) < 0.3f) continue;
                if (Mathf.Abs(along) < 0.5f && lat < eP - 0.1f && lat > -eM + 0.1f) return true;
            }
            return false;
        }
        /// <summary>A line (layout index k) is switched off there by a mark (MkOff: a crosswalk's span, a mouth).</summary>
        static bool SpLineOff(CityMap.Edge e, int k, float s)
        {
            var ms = MarksOf(e.index); if (ms == null) return false;
            foreach (var mk in ms) if (mk.style == MkOff && (mk.k == k || mk.k < 0) && s >= Mathf.Min(mk.s0, mk.s1) && s <= Mathf.Max(mk.s0, mk.s1)) return true;
            return false;
        }
        /// <summary>The distance from node n to the far side of the stop bar on edge e's approach into n (-1: none).</summary>
        static float SpStopBarAt(CityMap map, Trims trims, CityMap.Edge e, int n)
        {
            var rule = trims.control ?? trims;
            foreach (var j in CitySignals.All(map, rule))
            {
                if (j.approaches == null) continue;
                foreach (var a in j.approaches)
                    if (a.edge == e.index && a.node == n && (j.signal || a.ctl == 2)) return (e.a == n ? a.sStop : e.length - a.sStop) + 0.225f;
            }
            return -1f;
        }
        /// <summary>(PATCH-1) THE EDGE LINES ON THE PATCH: along each free run of the patch (between two arms' rows), 0.3 m
        /// inside the surveyed edge, the arms' own edge line carried round, when both arms paint one on that side and the
        /// run turns under 60 degrees in all (a road's side going on, a branch's taper); none round a T's kerb return or
        /// across a shared pair's open gap. Into throughStrips (cut into the sheet with the through lines).</summary>
        static readonly List<LineModel.LineAt> spLines = new List<LineModel.LineAt>(12);
        static bool SpEdgeLineOf(JunctionOutline.Arm a, bool leftSide, out LineModel.Layout lay, out int k)
        {
            var e = CityMap.Get().edges[a.id]; lay = LineModel.LayoutOf(e); k = -1;
            float s = a.fromA ? Mathf.Min(1f, e.length) : Mathf.Max(0f, e.length - 1f);
            LineModel.LinesAt(e, s, spLines);
            foreach (var l in spLines)
            {
                byte kd = lay.kind[l.k]; if (kd != LineModel.KEdgeP && kd != LineModel.KEdgeM) continue;
                float leftLat = a.fromA ? l.lat : -l.lat;
                if ((leftSide && leftLat > 0f) || (!leftSide && leftLat < 0f)) { k = l.k; return RaRibbonPaints(e, k); }   // (ROADSALL) only a line the road itself paints
            }
            return false;
        }
        public static int SpEdgeStrips;
        static void SpEdgeLines(CityMap map, JunctionSurfaces.Built js, Vector3 origin)
        {
            if (!ThroughPaintOn || SpOneLinesOn) return;   // (PATCH-7) no line of the patch's own along its edge
            var r = js.res; var ring = r.ringOuter; int m = ring.Count; if (m < 3) return;
            int RowEndR(Vector2 q) { for (int i = 0; i < r.rowR.Length; i++) if ((r.rowR[i] - q).sqrMagnitude < 1e-6f) return i; return -1; }
            int RowEndL(Vector2 q) { for (int i = 0; i < r.rowL.Length; i++) if ((r.rowL[i] - q).sqrMagnitude < 1e-6f) return i; return -1; }
            for (int s0 = 0; s0 < m; s0++)
            {
                int ia = RowEndL(ring[s0]); if (ia < 0) continue;
                // the run: from arm ia's left row end round to the next right row end
                var run = new List<Vector2> { ring[s0] }; int ib = -1;
                for (int q = 1; q < m; q++) { var p = ring[(s0 + q) % m]; run.Add(p); ib = RowEndR(p); if (ib >= 0) break; }
                if (ib < 0 || run.Count < 2) continue;
                var A = r.arms[ia]; var B = r.arms[ib];
                if (SpOpenPairs.Contains(((long)A.id << 32) | (uint)B.id)) continue;
                // the run's whole turn
                float turn = 0f;
                for (int q = 1; q + 1 < run.Count; q++) { var d0 = run[q] - run[q - 1]; var d1 = run[q + 1] - run[q]; if (d0.sqrMagnitude < 1e-6f || d1.sqrMagnitude < 1e-6f) continue; turn += Mathf.Abs(Vector2.SignedAngle(d0, d1)); }
                if (turn > 60f) continue;
                if (!SpEdgeLineOf(A, true, out var lay, out int k) || !SpEdgeLineOf(B, false, out _, out _)) continue;
                var eA = map.edges[A.id];
                var st = throughPool.Count > 0 ? throughPool.Pop() : new ThroughStrip(); st.armA = -3; st.armB = -1;
                float PH = lay.half; st.half = PH; st.slot = (int)SlotOf(eA.profile, SurfaceOf(eA, false));
                float srcM = lay.srcM[k]; st.uR = (srcM + PH) / lay.W; st.uL = (srcM - PH) / lay.W;
                st.x0 = st.z0 = float.MaxValue; st.x1 = st.z1 = float.MinValue;
                float arc = 0f;
                for (int q = 0; q < run.Count; q++)
                {
                    var d = q == 0 ? run[1] - run[0] : q == run.Count - 1 ? run[q] - run[q - 1] : run[q + 1] - run[q - 1];
                    d = d.sqrMagnitude > 1e-10f ? d.normalized : Vector2.right;
                    var nl = new Vector2(-d.y, d.x);   // the ring runs anticlockwise: the pavement on its left
                    var p = run[q] + nl * (0.3f + PH) + js.origin;
                    if (q > 0) arc += (run[q] - run[q - 1]).magnitude;
                    var cq = new Vector2(p.x - origin.x, p.y - origin.z);
                    st.c.Add(cq); st.n.Add(nl); st.v.Add(arc / RoadVTile);
                    st.x0 = Mathf.Min(st.x0, cq.x - PH); st.x1 = Mathf.Max(st.x1, cq.x + PH); st.z0 = Mathf.Min(st.z0, cq.y - PH); st.z1 = Mathf.Max(st.z1, cq.y + PH);
                    if (q > 0) st.paint.Add(true);
                }
                SpThinStrip(st); throughStrips.Add(st); SpEdgeStrips++;
            }
        }

        /// <summary>(PATCH-3) A survey patch's row on edge e at node n (metres from n; 0 when no patch there).</summary>
        public static float SpRowAt(CityMap.Edge e, int n)
        {
            if (!SurveyPatchOn) return 0f;
            var b = JunctionSurfaces.AtNode(n);
            return b != null && b.survey && b.rowOf.TryGetValue(e.index, out float r) ? r : 0f;
        }

        /// <summary>(PATCH-3) Does the walk plan put a walk (1 m or more) on this edge side at the patch's row?</summary>
        public static int SpWalksRefused;
        static bool SpWalkPlanned(CityMap map, JunctionSurfaces.Built js, int edge, int side)
        {
            if (edge < 0 || edge >= map.edges.Length) return false;
            var e = map.edges[edge]; float row = js.rowOf.TryGetValue(edge, out float r) ? r : 0f;
            float s = js.nodes.Contains(e.a) ? Mathf.Min(row, e.length) : Mathf.Max(0f, e.length - row);
            return PlannedWalkW(map, e, side, s) >= 1f;
        }
        /// <summary>(PATCH-1) A free run of a survey patch (from arm a's left row end to arm b's right row end): true when it
        /// is laid flush (no kerb: grass to the pavement's edge) - neither arm has a kerb or walk on that side.</summary>
        static bool SpFlushRun(CityMap map, JunctionSurfaces.Built js, List<Vector2> cp, HashSet<long> walked, out bool skip)
        {
            skip = false;
            var r = js.res; int ia = -1, ib = -1;
            for (int i = 0; i < r.rowR.Length; i++)
            {
                if ((r.rowL[i] - cp[0]).sqrMagnitude < 1e-6f) ia = i;
                if ((r.rowR[i] - cp[cp.Count - 1]).sqrMagnitude < 1e-6f) ib = i;
            }
            if (ia < 0 || ib < 0) return false;
            var A = r.arms[ia]; var B = r.arms[ib];
            if (SpOpenPairs.Contains(((long)A.id << 32) | (uint)B.id)) { skip = true; return false; }   // a shared pair: open pavement
            if (walked.Contains(((long)A.id << 32) | (uint)B.id) || walked.Contains(((long)B.id << 32) | (uint)A.id)) { skip = true; return false; }
            var ea = map.edges[A.id]; var eb = map.edges[B.id];
            // (ROADSALL) between a divided road's two halves the ground is the medians' pass's (its island, its pavement before the nose): a verge laid here
            // stood through that pavement as a blade of grass (n4013, n962)
            if (SpGen8On && MedianSolidOn && ea.oneway && eb.oneway && !ea.link && !eb.link && A.fromA != B.fromA && (r.rowL[ia] - r.rowR[ib]).magnitude < MsMaxM && Vector2.Dot(OutDir(ea, js.nodes.Contains(ea.a) ? ea.a : ea.b), OutDir(eb, js.nodes.Contains(eb.a) ? eb.a : eb.b)) > 0.5f && HasTwin(map, A.fromA ? ea : eb, A.fromA ? Mathf.Clamp01(js.rowOf.TryGetValue(A.id, out float t1) ? (t1 + 3f) / ea.length : 0.5f) : Mathf.Clamp01(js.rowOf.TryGetValue(B.id, out float t2) ? (t2 + 3f) / eb.length : 0.5f))) { skip = true; return false; }
            // an arm's left (leaving the node) is its edge's left (+1) when it leaves the edge's a end
            float ra = js.rowOf.TryGetValue(A.id, out float x1) ? x1 : 0f, rb = js.rowOf.TryGetValue(B.id, out float x2) ? x2 : 0f;
            // (PATCH-6) the plan's walk at the row or up to 9 m out from it (a walk that stops short of the corner still has its
            // kerb round it: n18307's corners lost their kerbs when only the row's own station was read)
            float wa = 0f, wb = 0f;
            for (float dd = 0f; dd <= 9f; dd += 3f)
            {
                float sa = Mathf.Clamp(ra + dd, 0f, ea.length), sb = Mathf.Clamp(rb + dd, 0f, eb.length);
                wa = Mathf.Max(wa, PlannedWalkW(map, ea, A.fromA ? 1 : -1, A.fromA ? sa : ea.length - sa));
                wb = Mathf.Max(wb, PlannedWalkW(map, eb, B.fromA ? -1 : 1, B.fromA ? sb : eb.length - sb));
            }
            if (SpKerb7On) return wa <= 0f || wb <= 0f;   // (PATCH-7) a kerb (a curb alone is one: CurbOnlyW, 0.61 m) where BOTH ribbons bring one, as the old corner
            return wa < 1f && wb < 1f;   // (PATCH-3) no walk in the plan on either side: grass to the pavement edge, no kerb
        }
        static bool SpPavedAt(List<Vector2> outer, List<List<Vector2>> rings, Vector2 q)
        {
            if (!JunctionOutline.InPoly(outer, q)) return false;
            for (int r = 1; r < rings.Count; r++) if (JunctionOutline.InPoly(rings[r], q)) return false;
            return true;
        }
        /// <summary>(PATCH-4) the survey paves the whole chord a-b (sampled every 0.5 m, its ends 0.3 m in).</summary>
        static bool SpChordPaved(List<Vector2> outer, List<List<Vector2>> rings, Vector2 a, Vector2 b)
        {
            float L = (b - a).magnitude; if (L < 0.6f) return true;
            for (float s = 0.3f; s <= L - 0.3f; s += 0.5f) if (!SpPavedAt(outer, rings, Vector2.Lerp(a, b, s / L))) return false;
            return true;
        }
        /// <summary>(PATCH-4) county_walks' surveyed pavement edge on edge e at arc s, side +1 left of A->B (NaN: unknown).</summary>
        static float SpPcwk(CityMap.Edge e, float s, int side)
        {
            if (swdEdge == null || e.index >= swdEdge.Length || swdEdge[e.index] == null) return float.NaN;
            var raw = swdEdge[e.index][side > 0 ? 0 : 1]; int m = raw.Length; if (m == 0) return float.NaN;
            float f = (s - swdS0[e.index]) / Mathf.Max(0.01f, swdStep[e.index]);
            if (f < -0.5f || f > m - 0.5f) return float.NaN;
            int k0 = Mathf.Clamp(Mathf.FloorToInt(f), 0, m - 1), k1 = Mathf.Clamp(k0 + 1, 0, m - 1);
            float a = raw[k0], b = raw[k1];
            if (float.IsNaN(a)) return b; if (float.IsNaN(b)) return a;
            return Mathf.Lerp(a, b, Mathf.Clamp01(f - k0));
        }
        // ------------------------------------------------------------------ (PATCH-2) THE PATCH PLAN
        static bool spPlanTried; static Dictionary<int, JunctionSurfaces.Built> spPlan; static readonly Dictionary<int, long[]> spPlanOpen = new Dictionary<int, long[]>(); static readonly Dictionary<int, string> spPlanInfo = new Dictionary<int, string>(); public static double SpPlanLoadMs; public static int SpPlanCount;
        public static string SpPlanNote = "";
        static byte[] spPlanBytes; static bool spBytesTried;
        /// <summary>Is the plan staged (the file only: no parse, no map - safe while the map itself loads).</summary>
        static bool SpPlanPresent()
        {
            if (!spBytesTried) { spBytesTried = true; spPlanBytes = CityPlanBytes(SpPlanFile); if (spPlanBytes == null) SpPlanNote = "no plan"; }
            return spPlanBytes != null && (!spPlanTried || spPlan != null);
        }
        public static void SpPlanReset() { spPlanTried = false; spPlan = null; spBytesTried = false; spPlanBytes = null; }
        /// <summary>(PATCH-7) Tools: this plan from memory instead of the staged one (null: the staged one again).</summary>
        public static void SpPlanSet(byte[] plan) { SpPlanReset(); if (plan == null) return; spBytesTried = true; spPlanBytes = plan; SpPlanNote = "a tool's plan"; }
        const string SpPlanFile = "charlotte_patchplan.bytes";
        static void SpPlanEnsure(CityMap map)
        {
            if (spPlanTried) return;
            SpPlanPresent();   // reads the bytes once
            spPlanTried = true;
            if (spPlanBytes == null) return;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try { spPlan = SpPlanRead(spPlanBytes, map); }
            catch (System.Exception ex) { spPlan = null; SpPlanNote = "unreadable: " + ex.Message; Debug.LogWarning("[SurveyPatch] charlotte_patchplan.bytes unreadable (" + ex.Message + "): no patches"); }
            SpPlanLoadMs = sw.Elapsed.TotalMilliseconds;
            if (spPlan != null) { SpPlanCount = spPlan.Count; SpPlanNote = $"{spPlan.Count} patches"; Debug.Log($"[SurveyPatch] patch plan loaded: {spPlan.Count} patched junctions in {SpPlanLoadMs:0} ms (CityPlan/charlotte_patchplan.bytes)"); }
        }
        static JunctionSurfaces.Built SpFromPlan(CityMap map, int n)
        {
            SpPlanEnsure(map);
            if (spPlan == null || !spPlan.TryGetValue(n, out var b)) return null;
            // (ROADSALL) its rows on the road's own edges and heights as they are now, or the node stays on the old builder (in the place of PATCH-7's SpPlanFits, which refuses every moved row)
            if (!RaRefit(map, b, spPlanOpen.TryGetValue(n, out var ro) ? ro : null, out string rwhy)) { SpPlanOff++; SpWhy[n] = rwhy; SpFall(b.surveyKind, rwhy); return null; }
            if (CornerLevelOn) ClSides(map, b);   // (CROSSING 144) level with the roads beside it that are no arms of it (CityMeshes.CornerLevel.cs)
            SpTaken[SpK(b.surveyKind)]++;
            if (spPlanOpen.TryGetValue(n, out var op)) foreach (long k in op) SpOpenPairs.Add(k);
            if (spPlanInfo.TryGetValue(n, out var inf)) SpInfo[n] = inf;
            return b;
        }
        static void W2(System.IO.BinaryWriter w, Vector2 p) { w.Write(p.x); w.Write(p.y); }
        static Vector2 R2(System.IO.BinaryReader r) => new Vector2(r.ReadSingle(), r.ReadSingle());
        static void WL(System.IO.BinaryWriter w, List<Vector2> l) { w.Write(l.Count); foreach (var p in l) W2(w, p); }
        static List<Vector2> RL(System.IO.BinaryReader r) { int n = r.ReadInt32(); var l = new List<Vector2>(n); for (int i = 0; i < n; i++) l.Add(R2(r)); return l; }
        /// <summary>Writes every solved survey patch (JunctionSurfaces.All) as the game's plan: per junction its node, kind,
        /// origin, arms (edge, end, row, row points, heights, grade), the surface (quadratic), outline, fill ring, holes,
        /// the triangles and their heights, and its open shared pairs. No county geometry beyond the patch's own outline.</summary>
        public static byte[] SpPlanWrite(CityMap map)
        {
            var ms = new System.IO.MemoryStream(); var w = new System.IO.BinaryWriter(ms);
            var list = new List<JunctionSurfaces.Built>(); foreach (var b in JunctionSurfaces.All) if (b.survey && b.Solved && !SpPlanExclude.Contains(b.ownerNode)) list.Add(b);
            int pv = 2; foreach (var b in list) if (b.slip || b.res.holeKind.Contains(1)) pv = 3;   // (ROADSALL) v3: slip junctions and raised islands
            w.Write(new[] { 'P', 'P', 'L', 'N' }); w.Write(pv); w.Write(map.edges.Length); w.Write(map.nodes.Length); w.Write(list.Count);
            foreach (var b in list)
            {
                var r = b.res; int na = r.arms.Count;
                w.Write(b.ownerNode); w.Write(b.surveyKind); W2(w, b.origin); w.Write(b.mainEdge); w.Write(na);
                w.Write(b.nodes.Count); foreach (int m in b.nodes) w.Write(m); w.Write(b.inside.Count); foreach (int m in b.inside) w.Write(m);
                if (pv >= 3) { w.Write(b.mainNode); w.Write(b.slip); }
                for (int i = 0; i < na; i++)
                {
                    var a = r.arms[i]; w.Write(a.id); w.Write(a.fromA); w.Write(b.rowOf.TryGetValue(a.id, out float rw) ? rw : 0f);
                    W2(w, r.rowR[i]); W2(w, r.rowL[i]); w.Write(r.sR[i]); w.Write(r.sL[i]); w.Write(r.yR[i]); w.Write(r.yL[i]); w.Write(r.grade[i]);
                    long key = ((long)a.id << 32) | (uint)r.arms[(i + 1) % na].id; w.Write(SpOpenPairs.Contains(key));
                }
                for (int q = 0; q < 6; q++) w.Write(r.quad != null ? r.quad[q] : 0.0);
                W2(w, r.qc); w.Write(r.warp);
                WL(w, r.outline); WL(w, r.ringOuter);
                w.Write(r.holes.Count); for (int h = 0; h < r.holes.Count; h++) { WL(w, r.holes[h]); WL(w, h < r.ringHoles.Count ? r.ringHoles[h] : r.holes[h]); if (pv >= 3) w.Write((byte)Mathf.Max(0, h < r.holeKind.Count ? r.holeKind[h] : 0)); }
                WL(w, r.fillVerts); w.Write(r.fillY.Count); foreach (float y in r.fillY) w.Write(y);
                w.Write(r.tris.Count); foreach (int t in r.tris) w.Write(t); w.Write(r.ringCount);
                w.Write(SpInfo.TryGetValue(b.ownerNode, out var inf) ? inf : "");
            }
            w.Flush(); return ms.ToArray();
        }
        public static int SpBridgesCut; public static double SpBridgeMs;
        static Dictionary<int, JunctionSurfaces.Built> SpPlanRead(byte[] data, CityMap map)
        {
            SpBridgesCut = 0; SpBridgeMs = 0;
            var d = new Dictionary<int, JunctionSurfaces.Built>();
            using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(data)))
            {
                int pv = new string(r.ReadChars(4)) == "PPLN" ? r.ReadInt32() : -1; if (pv != 2 && pv != 3) throw new System.Exception("not PPLN v2 (write the plan again)");
                int ne = r.ReadInt32(), nn = r.ReadInt32(), count = r.ReadInt32();
                if (ne != map.edges.Length || nn != map.nodes.Length) throw new System.Exception($"made for another map ({ne} edges, {nn} nodes; the map {map.edges.Length}, {map.nodes.Length})");
                for (int j = 0; j < count; j++)
                {
                    int node = r.ReadInt32(), kind = r.ReadInt32(); var origin = R2(r); int mainEdge = r.ReadInt32(), na = r.ReadInt32();
                    var mem = new List<int>(); int nm = r.ReadInt32(); for (int q = 0; q < nm; q++) mem.Add(r.ReadInt32());
                    var ins = new List<int>(); int ni = r.ReadInt32(); for (int q = 0; q < ni; q++) ins.Add(r.ReadInt32());
                    int main8 = node; bool slip8 = false; if (pv >= 3) { main8 = r.ReadInt32(); slip8 = r.ReadBoolean(); }
                    var res = new JunctionOutline.Result { arms = new List<JunctionOutline.Arm>(na), provider = "survey plan" };
                    res.rowR = new Vector2[na]; res.rowL = new Vector2[na]; res.sR = new float[na]; res.sL = new float[na]; res.yR = new float[na]; res.yL = new float[na]; res.grade = new float[na]; res.cut = new float[na];
                    var b = new JunctionSurfaces.Built { name = "survey n" + node, rule = true, survey = true, surveyKind = kind, ownerNode = node, origin = origin, res = res, mainNode = main8, slip = slip8, mainEdge = mainEdge };
                    b.nodes.Add(node); foreach (int m in mem) b.nodes.Add(m); foreach (int m in ins) b.inside.Add(m);
                    var ids = new int[na]; var open = new bool[na];
                    for (int i = 0; i < na; i++)
                    {
                        int id = r.ReadInt32(); bool fromA = r.ReadBoolean(); float row = r.ReadSingle();
                        res.arms.Add(new JunctionOutline.Arm { id = id, fromA = fromA, edgeLength = map.edges[id].length, name = map.edges[id].name ?? "" });
                        b.rowOf[id] = row; ids[i] = id;
                        res.rowR[i] = R2(r); res.rowL[i] = R2(r); res.sR[i] = r.ReadSingle(); res.sL[i] = r.ReadSingle(); res.yR[i] = r.ReadSingle(); res.yL[i] = r.ReadSingle(); res.grade[i] = r.ReadSingle();
                        res.cut[i] = Mathf.Min(res.sR[i], res.sL[i]); open[i] = r.ReadBoolean();
                    }
                    var ok2 = new List<long>(); for (int i = 0; i < na; i++) if (open[i]) ok2.Add(((long)ids[i] << 32) | (uint)ids[(i + 1) % na]); spPlanOpen[node] = ok2.ToArray();
                    res.quad = new double[6]; for (int q = 0; q < 6; q++) res.quad[q] = r.ReadDouble();
                    res.qc = R2(r); res.warp = r.ReadSingle();
                    res.outline = RL(r); res.ringOuter = RL(r);
                    int nh = r.ReadInt32();
                    for (int h = 0; h < nh; h++) { res.holes.Add(RL(r)); res.holeKerb.Add(0.15f); res.ringHoles.Add(RL(r)); res.holeKind.Add(pv >= 3 ? r.ReadByte() : 0); }
                    res.fillVerts = RL(r); int ny = r.ReadInt32(); res.fillY = new List<float>(ny); for (int q = 0; q < ny; q++) res.fillY.Add(r.ReadSingle());
                    int nt = r.ReadInt32(); res.tris = new List<int>(nt); for (int q = 0; q < nt; q++) res.tris.Add(r.ReadInt32()); res.ringCount = r.ReadInt32();
                    spPlanInfo[node] = r.ReadString();
                    { var cw = System.Diagnostics.Stopwatch.StartNew(); if (JunctionOutline.CutStoredBridges(res)) SpBridgesCut++; SpBridgeMs += cw.Elapsed.TotalMilliseconds; }   // (CROSSING 144) no ridge along the line from an island to the edge
                    b.min = b.max = res.outline[0]; foreach (var q in res.outline) { b.min = Vector2.Min(b.min, q); b.max = Vector2.Max(b.max, q); }
                    d[node] = b;
                }
            }
            if (SpBridgesCut > 0) Debug.Log($"[City] CROSSING 144, no ridge from an island to the edge, no straight edge over a sag: {SpBridgesCut} junction surfaces filled again ({JunctionOutline.BridgePoints} points on the lines to islands, {JunctionOutline.EdgePoints} on outer edges, {JunctionOutline.BridgeCutRefused} refused), {SpBridgeMs:0} ms");
            return d;
        }
    }
}
