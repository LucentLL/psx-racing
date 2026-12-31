using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// ROADS-2 (12-20, stage 2 of the junction overhaul): THE OUTLINE BY RULE for the plain junctions - every T and every
    /// plain crossing of the city (one node, three or four two-way arms, a fan in the rule's trims). The hand-measured
    /// junction builder (JunctionSurfaces + JunctionOutline + CityMeshes.RoadSurface) with a RULES provider in place of
    /// hand measures: the arms are the line model's borders, each corner a kerb return of the two roads' class radius
    /// (15 link / 12 arterial / 9 collector / 6 local, the smaller of the two; shrunk by 0.7 until it fits the borders),
    /// one road going straight on keeps its edge straight across a side road's mouth, and every approach is cut SQUARE
    /// at the end of its corner radius (its row). From that ONE outline and nothing else: the junction's pavement (one
    /// fill whose ring vertices are the ribbons' end corners), the kerb returns, the corner walks (the old corner-walk
    /// builder fed the outline's own ring, so the arms' walks end on it too), the through road's lines across the mouth;
    /// stop lines and crosswalks stand on the approaches at the rule's control trims, which the rows never pass.
    /// A node the rule cannot close stays WHOLLY on the old builder (never half-built); the reasons are counted
    /// (JoFallback). PSX_CITY_JOUTLINE=1 (baked; default OFF until the census and the pictures say so).
    /// </summary>
    public static partial class CityMeshes
    {
        public static bool JOutlineOn = System.Environment.GetEnvironmentVariable("PSX_CITY_JOUTLINE") == "1";
        /// <summary>A row may stand at most this far past the rule's control trim (the crosswalk starts 0.3 m out and the
        /// stop line 1.2 m out: both stay on the approach's ribbon).</summary>
        const float JoRowPastTrimM = 0.25f, JoRailM = 30f, JoRingMinM = 0.3f;
        public static readonly SortedDictionary<string, int> JoFallback = new SortedDictionary<string, int>(System.StringComparer.Ordinal);
        public static int JoTakenT, JoTakenX, JoShrunk, JoCornerWalks; public static double JoMs;
        public static readonly int[] JoCornerNone = new int[16];
        public static int JoStops, JoStopsInside, JoWalks, JoWalksInside;
        /// <summary>(ROADS-2B) The lean fill (PSX_CITY_JOUTLINE_LEAN=0: the hand builder's 1.25 m cuts and interior points).</summary>
        static readonly bool JoLeanOn = System.Environment.GetEnvironmentVariable("PSX_CITY_JOUTLINE_LEAN") != "0";
        static readonly bool JoLogOn = System.Environment.GetEnvironmentVariable("PSX_JO_LOG") == "1";
        public static readonly List<string> JoLog = new List<string>();

        static void JoFall(string why) { JoFallback.TryGetValue(why, out int c); JoFallback[why] = c + 1; }

        /// <summary>The census's kind of a node (CityRefSpots.FaultCensus: the same rule): "T", "crossing", or null for any
        /// other kind (branch, merge, split, ramp nose, joint; not this stage's).</summary>
        public static string JoKind(CityMap map, int n)
        {
            var es = map.nodeEdges[n]; if (es == null) return null;
            var dirs = new List<Vector2>(4); bool allOne = true, anyLink = false; int ins = 0, outs = 0;
            foreach (int ei in es)
            {
                var e = map.edges[ei]; if (e.a == e.b || e.length < 1f) continue;
                dirs.Add(OutDir(e, n)); allOne &= e.oneway; anyLink |= e.link; if (e.a == n) outs++; else ins++;
            }
            int na = dirs.Count;
            if (na < 3 || na > 4) return null;
            if (anyLink && allOne) return null;
            if (allOne && na == 3 && ((ins == 1 && outs == 2) || (ins == 2 && outs == 1))) return null;
            if (na == 4) return "crossing";
            int ta = -1, tb = -1; float best = -0.866f;
            for (int i = 0; i < na; i++) for (int j = i + 1; j < na; j++) { float d = Vector2.Dot(dirs[i], dirs[j]); if (d < best) { best = d; ta = i; tb = j; } }
            if (ta >= 0)
            {
                int side = 3 - ta - tb;
                if (Mathf.Max(Vector2.Dot(dirs[side], dirs[ta]), Vector2.Dot(dirs[side], dirs[tb])) > 0.766f) return null;   // a branch
            }
            return "T";
        }

        /// <summary>Every T and plain crossing solved by rule against the rule's (control) trims. Called once per trims by
        /// SurfaceTrims; the junctions that close go into JunctionSurfaces (as rule junctions), the rest are counted.</summary>
        public static List<JunctionSurfaces.Built> JoSolveAll(CityMap map, Trims t)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            JoFallback.Clear(); JoLog.Clear(); JoTruthUsed = 0; JoTruthRefused.Clear(); JoTakenT = JoTakenX = JoShrunk = 0;
            var got = new List<JunctionSurfaces.Built>(); var at = new Dictionary<int, JunctionSurfaces.Built>();
            SpBegin(); RaReset(); if (Outline145On && SurveyPatchOn && !SpSolveFromSurvey) OlSolve(map, got, at);   // (GROUND 145) CityMeshes.Outline145.cs
            for (int n = 0; n < map.nodes.Length; n++)
            {
                // (PATCH-1) PSX_CITY_SURVEYPATCH: a junction whose surveyed pavement is usable is that pavement (any kind)
                if (SurveyPatchOn && JunctionSurfaces.AtNode(n) == null && map.nodeEdges[n] != null && map.nodeEdges[n].Count >= 3)
                {
                    // (PATCH-4) a cluster is solved once, at its lowest node (its members are in that patch)
                    if (at.TryGetValue(n, out var ab8) && ab8.survey) continue;   // (ROADSALL) a node of a slip junction solved already
                    var spCl = t.ClusterOfNode(n); bool spOwner = true; if (spCl != null) foreach (int m in spCl.nodes) if (m < n) spOwner = false;
                    if (!spOwner) { if (at.ContainsKey(n)) continue; goto spDone; }
                    var sp = !SpSolveFromSurvey && SpPlanPresent() ? SpFromPlan(map, n) : SpTry(map, t, n);
                    if (sp != null) { got.Add(sp); foreach (int m in sp.nodes) at[m] = sp; continue; }
                }
                spDone:
                if (!JOutlineOn) continue;
                string kind = JoKind(map, n);
                if (kind == null) continue;
                if (JunctionSurfaces.AtNode(n) != null) { JoFall("measured by hand"); continue; }
                JunctionSurfaces.Built b = null; string why;
                try { b = JoSolve(map, t, n, out why); }
                catch (System.Exception ex) { why = "exception " + ex.GetType().Name; }
                if (b == null) { JoFall(kind + ": " + why); continue; }
                got.Add(b); at[n] = b;
                if (JoLogOn) Debug.Log($"[JOutline] taken n{n} {kind}: rows {string.Join(", ", b.rowOf)}");
                if (kind == "T") JoTakenT++; else JoTakenX++;
            }
            // two rule junctions (or one and a fan) along one edge: their rows may not meet or cross on it
            var drop = new HashSet<JunctionSurfaces.Built>();
            foreach (var b in got)
                foreach (var kv in b.rowOf)
                {
                    var e = map.edges[kv.Key]; int far = b.nodes.Contains(e.a) ? e.b : e.a;
                    float other = at.TryGetValue(far, out var ob) && ob.rowOf.TryGetValue(e.index, out float ro) ? ro : t.TrimAt(e, far);
                    // the later node falls back (deterministic)
                    if (kv.Value + other > e.length - 0.5f) drop.Add(ob != null && ob.ownerNode > b.ownerNode ? ob : b);
                }
            if (drop.Count > 0)
            {
                got.RemoveAll(drop.Contains);
                foreach (var b in drop) { if (b.survey) { SpDropped(b, "its row meets the next junction's on a short edge"); continue; } string k = JoKind(map, b.ownerNode); JoFall(k + ": its row meets the next junction's on a short edge"); if (k == "T") JoTakenT--; else JoTakenX--; }
            }
            // THE CORNER WALKS ARE KEPT: every corner whose walk the old fan's ring carries (CornerWalkOf on the rule's
            // trims) must carry one on the outline's ring too (on the rows), else the whole node stays on the old builder
            if (WalksOn && got.Count > 0)
            {
                var st = t.CloneForSurface();
                foreach (var b in got) foreach (var kv in b.rowOf) { var e = map.edges[kv.Key]; if (e.a == b.ownerNode) st.atA[e.index] = kv.Value; else st.atB[e.index] = kv.Value; }
                var oldR = new List<FanCorner>(24); var newR = new List<FanCorner>(96);
                var oldWalk = new Dictionary<JunctionSurfaces.Built, HashSet<long>>();
                var lost = new List<JunctionSurfaces.Built>();
                void Fresh() { fanPolys.Clear(); outlines.Clear(); ClearSectionCaches(); pavementVersion = -1; cornerKindCache.Clear(); }
                Fresh();
                foreach (var b in got)
                {
                    if (b.survey) continue;   // (PATCH-1) a survey patch's walks are the survey's
                    int n = b.ownerNode; var set = new HashSet<long>();
                    FanCorners(map, t, n, Vector3.zero, oldR);
                    for (int i = 0; i < oldR.Count; i++)
                    {
                        if (oldR[i].arc || oldR[i].mouthNext) continue;
                        if (CornerWalkOf(map, t, n, oldR, i, Vector3.zero, out var cw) != 0) set.Add(((long)oldR[cw.g0].edge << 32) | (uint)oldR[cw.g1].edge);
                    }
                    if (set.Count > 0) oldWalk[b] = set;
                }
                Fresh();
                foreach (var b in got)
                {
                    if (!oldWalk.TryGetValue(b, out var set)) continue;
                    int n = b.ownerNode;
                    if (!JoRingOf(map, b, n, Vector3.zero, newR)) { lost.Add(b); continue; }
                    for (int i = 0; i < newR.Count; i++)
                    {
                        if (newR[i].arc || newR[i].mouthNext) continue;
                        if (CornerWalkOf(map, st, n, newR, i, Vector3.zero, out var cw) != 0) set.Remove(((long)newR[cw.g0].edge << 32) | (uint)newR[cw.g1].edge);
                    }
                    if (set.Count > 0) lost.Add(b);
                }
                Fresh();
                foreach (var b in lost) { got.Remove(b); string k = JoKind(map, b.ownerNode); JoFall(k + ": a corner walk the outline's ring does not carry"); if (k == "T") JoTakenT--; else JoTakenX--; }
            }
            if (JoLogOn) foreach (var b in got) Debug.Log($"[JOutline] built n{b.ownerNode} {JoKind(map, b.ownerNode)}");
            // STOP LINES AND CROSSWALKS: they stay the rule's (CitySignals, on the control trims); each must stand on its
            // approach's ribbon, beyond the outline's row (counted; any on the fill is a fault)
            JoStops = JoStopsInside = JoWalks = JoWalksInside = 0;
            var taken = new Dictionary<int, JunctionSurfaces.Built>(); foreach (var b in got) taken[b.ownerNode] = b;
            float Out(CityMap.Edge e, int node, float s) => e.a == node ? s : e.length - s;
            foreach (var j in CitySignals.All(map, t))
                if (j.approaches != null)
                    foreach (var a in j.approaches)
                        if (taken.TryGetValue(a.node, out var b) && b.rowOf.TryGetValue(a.edge, out float row))
                        { JoStops++; if (Out(map.edges[a.edge], a.node, a.sStop) < row + 0.15f) JoStopsInside++; }
            foreach (var cw in CitySignals.Crosswalks(map, t))
                if (taken.TryGetValue(cw.node, out var b) && b.rowOf.TryGetValue(cw.edge, out float row))
                { JoWalks++; if (Mathf.Min(Out(map.edges[cw.edge], cw.node, cw.sNear), Out(map.edges[cw.edge], cw.node, cw.sFar)) < row - 0.01f) JoWalksInside++; }
            JoMs = sw.Elapsed.TotalMilliseconds;
            var s = new System.Text.StringBuilder();
            s.Append($"[JOutline] PSX_CITY_JOUTLINE: {JoTakenT} T and {JoTakenX} crossings built from one outline by rule ({JoShrunk} with a kerb return shrunk to stand before the stop line); at them {JoStops} stop lines ({JoStopsInside} not on their approach beyond the row) and {JoWalks} crosswalks ({JoWalksInside} reaching into the fill); solved in {JoMs / 1000.0:0.0} s; left on the old builder:");
            foreach (var kv in JoFallback) s.Append($" [{kv.Key}] {kv.Value};");
            s.Append($" surveyed outlines used: {JoTruthUsed}"); SpReport(s); foreach (var kv in JoTruthRefused) s.Append($"; surveyed refused [{kv.Key}] {kv.Value}");
            Debug.Log(s.ToString()); if (RaRows > 0) Debug.Log(RaRefitReport()); if (RowCurbOn) Debug.Log(RcReport());
            return got;
        }

        static readonly HashSet<int> joCluster = new HashSet<int>();

        static JunctionSurfaces.Built JoSolve(CityMap map, Trims t, int n, out string why)
        {
            why = null;
            var es = map.nodeEdges[n];
            var arms = new List<CityMap.Edge>(4);
            foreach (int ei in es) { var e = map.edges[ei]; if (e.a == e.b) { why = "a loop edge"; return null; } arms.Add(e); }
            if (!t.patch[n]) { why = "no fan in the rule (a branch clipped to its host)"; return null; }
            if (t.bulb != null && t.bulb[n]) { why = "a dead-end bulb"; return null; }
            if (t.ClusterOfNode(n) != null) { why = "a cluster of nodes"; return null; }
            if (LineModel.IsRefugeNode(n)) { why = "a refuge island"; return null; }
            foreach (var e in arms)
            {
                if (e.link) { why = "a ramp or link arm"; return null; }
                if (e.roundabout) { why = "a roundabout"; return null; }
                if (e.oneway) { why = "a one-way arm (a divided road's carriageway)"; return null; }
                if (e.bridge || e.tunnel) { why = "on a structure"; return null; }
                if (t.BranchAt(e, n) >= 0) { why = "a clipped branch"; return null; }
                if (t.TrimAt(e, n) <= 0.05f) { why = "an arm with no trim"; return null; }
            }
            if (FanOnStructure(map, t, n)) { why = "on a structure"; return null; }
            if (RailNear(map.nodes[n], JoRailM)) { why = "a railway within 30 m"; return null; }
            joCluster.Clear(); joCluster.Add(n);
            JunctionSurfaces.BuildCluster(map, joCluster, null, (e, node) => e.a == node ? t.atA[e.index] : t.atB[e.index], out var oa, out var links, out var origin);
            if (oa.Count != arms.Count) { why = "an arm too short to solve"; return null; }
            JunctionOutline.Result r = null; bool shrunk = false;
            for (int pass = 0; pass < 6; pass++)
            {
                JunctionOutline.Lean = JoLeanOn;
                try { r = JunctionOutline.Solve(oa, null, null, null); } finally { JunctionOutline.Lean = false; }
                if (r.refused != null) { why = "the solver refused (" + Short(r.refused) + ")"; return null; }
                bool over = false;
                for (int i = 0; i < r.arms.Count; i++)
                {
                    var e = map.edges[r.arms[i].id];
                    float row = Mathf.Max(r.sR[i], r.sL[i]);
                    if (row > t.TrimAt(e, n) + JoRowPastTrimM) { over = true; r.arms[i].radius *= 0.75f; }
                }
                if (!over) break;
                shrunk = true;
                if (pass == 5) { why = "no room for the kerb return before the stop line"; return null; }
            }
            foreach (var c in r.corners)
                if (c.shape != "arc" && c.shape != "through" && c.shape != "through-taper") { why = "a corner the rule does not close (" + c.shape + ")"; return null; }
            if (r.tris.Count < 3 || r.ringOuter.Count < 3) { why = "no fill"; return null; }
            for (int i = 0; i < r.arms.Count; i++) if (Mathf.Abs(r.sR[i] - r.sL[i]) > 0.05f) { why = "a skew row"; return null; }
            if (r.holes.Count > 0) { why = "an island"; return null; }
            // (ROADS-2C) THE OUTLINE'S SOURCE: a surveyed edge of pavement for this node wins where it is usable (clipped at
            // the rule's rows, its row ends within 1 m of the ribbons' corners); the rule's ring is the fallback
            bool surveyed = JoTruthApply(n, origin, r);
            if (JoSurveyedOnly && !surveyed) { why = "no usable surveyed ring (PSX_CITY_JOUTLINE_SURVEYED: rule-made corners stay off)"; return null; }
            // (ROADS-2B) PAVED LAND BESIDE ITS KERB: a parking lot, a lot's entrance or its apron within 2.5 m outside a
            // free edge of the outline - a kerb and walk there would close the entrance or lie on the lot's pavement (the
            // census's raised-in-road and the walks laid across driveways): the old builder keeps the node
            if (JoPavedBeside(map, r, origin)) { why = "paved land (a lot, its entrance, a paved frontage) against its kerb"; return null; }
            var b = new JunctionSurfaces.Built { name = "rule n" + n, rule = true, ownerNode = n, origin = origin, res = r, mainNode = n };
            b.nodes.Add(n);
            float widest = 0f;
            for (int i = 0; i < r.arms.Count; i++)
            {
                b.rowOf[r.arms[i].id] = 0.5f * (r.sR[i] + r.sL[i]);
                float w = (r.rowL[i] - r.rowR[i]).magnitude;
                if (w > widest) { widest = w; b.mainEdge = r.arms[i].id; }
            }
            b.min = b.max = r.outline[0]; foreach (var q in r.outline) { b.min = Vector2.Min(b.min, q); b.max = Vector2.Max(b.max, q); }
            if (shrunk) JoShrunk++;
            return b;
        }

        /// <summary>(ROADS-2B) THE FILL'S SURFACE IS THE THROUGH ROAD'S OWN: the arms most nearly opposite (one name first,
        /// then the higher class) are the through road; the fill wears exactly what that road's ribbon wears (SurfaceOf, as
        /// the span's plain slab does), so the through road runs across with no joint at all. A side arm of another surface
        /// meets the fill on its own row, square across its mouth (a real paving joint, both surfaces from the map). No
        /// through pair: the surface most arms wear (the widest arm's on a tie).</summary>
        static Surface JoFillSurface(CityMap map, JunctionSurfaces.Built b)
        {
            int n = b.ownerNode; var arms = b.res.arms;
            if (ThruToneOn) { float tr = 0f; Surface ts = default; foreach (int m in b.nodes) { float r = ThruTone(map, m, out var q); if (r > tr) { tr = r; ts = q; } } if (tr > 0f) return ts; }
            int ia = -1, ib = -1; float best = float.MaxValue;
            for (int i = 0; i < arms.Count; i++)
                for (int j = i + 1; j < arms.Count; j++)
                {
                    var ei = map.edges[arms[i].id]; var ej = map.edges[arms[j].id];
                    float d = Vector2.Dot(OutDir(ei, n), OutDir(ej, n)); if (d >= -0.866f) continue;
                    bool same = RoadKey(ei.name).Length > 0 && RoadKey(ei.name) == RoadKey(ej.name);
                    float sc = d - (same ? 1f : 0f) - 0.0001f * Mathf.Min(ArmRank(ei), ArmRank(ej));
                    if (sc < best) { best = sc; ia = i; ib = j; }
                }
            if (ia >= 0)
            {
                var A = map.edges[arms[ia].id]; var B = map.edges[arms[ib].id];
                // (ROADSALL-16) a survey patch where the through road itself changes its asphalt here: what most of the pavement
                // round the junction wears (by width), so one arm meets a seam and not three. The two arms of one road have one
                // rank, and the choice fell to the order of the patch's own arm list (n18441: new asphalt laid between three old
                // arms, where the fan had matched them). An even split: the higher rank, then the map's first, as the fan has it
                if (b.survey && SurfaceOf(A, false) != SurfaceOf(B, false))
                {
                    float wNew = 0f, wOld = 0f;
                    foreach (var a in arms) { var e = map.edges[a.id]; if (SurfaceOf(e, false) == Surface.AsphaltNew) wNew += e.width; else wOld += e.width; }
                    if (Mathf.Abs(wNew - wOld) > 1f) return wNew > wOld ? Surface.AsphaltNew : Surface.AsphaltOld;
                    if (ArmRank(A) == ArmRank(B)) return SurfaceOf(A.index < B.index ? A : B, false);
                }
                return SurfaceOf(ArmRank(B) > ArmRank(A) ? B : A, false);
            }
            int fresh = 0; float wide = -1f; Surface ws = Surface.AsphaltOld;
            foreach (var a in arms) { var e = map.edges[a.id]; var s = SurfaceOf(e, false); if (s == Surface.AsphaltNew) fresh++; if (e.width > wide) { wide = e.width; ws = s; } }
            return fresh * 2 > arms.Count ? Surface.AsphaltNew : fresh * 2 < arms.Count ? Surface.AsphaltOld : ws;
        }

        /// <summary>(ROADS-2C) THE OLD BUILDER'S FAN WEARS THE THROUGH ROAD'S OWN SURFACE (PSX_CITY_FANTHRU=1, baked;
        /// independent of PSX_CITY_JOUTLINE): the fan's arms (a cluster's outside arms), the most opposite pair (one name
        /// first, then the higher class), and exactly the surface that road's ribbon wears at its trim (SurfaceOf, as the
        /// span's plain slab takes it): the through road runs across with no change; a side arm that differs in the map
        /// meets the fan at its own mouth. No pair: the surface most arms wear (the widest arm's on a tie).
        /// (PSX_CITY_FANSURF was taken: it is the older main-arm rule this replaces when on.)</summary>
        public static bool FanThruOn = System.Environment.GetEnvironmentVariable("PSX_CITY_FANTHRU") != "0";   // (INTEG-1221) ON for the bake; PSX_CITY_FANTHRU=0: off
        static readonly List<(CityMap.Edge e, int node)> ftArms = new List<(CityMap.Edge, int)>(12);
        static Surface FanThroughSurface(CityMap map, Trims t, int n)
        {
            ftArms.Clear();
            var cl = t.ClusterOfNode(n);
            if (cl == null) { foreach (int ei in map.nodeEdges[n]) { var e = map.edges[ei]; if (e.a != e.b) ftArms.Add((e, n)); } }
            else foreach (int m in cl.nodes) foreach (int ei in map.nodeEdges[m]) { var e = map.edges[ei]; if (e.a != e.b && !t.Internal(ei)) ftArms.Add((e, m)); }
            if (ftArms.Count == 0) return IsFresh(map.nodes[n]) ? Surface.AsphaltNew : Surface.AsphaltOld;
            int ia = -1, ib = -1; float best = float.MaxValue;
            for (int i = 0; i < ftArms.Count; i++)
                for (int j = i + 1; j < ftArms.Count; j++)
                {
                    var ei = ftArms[i].e; var ej = ftArms[j].e; if (ei.index == ej.index) continue;
                    float d = Vector2.Dot(OutDir(ei, ftArms[i].node), OutDir(ej, ftArms[j].node)); if (d >= -0.866f) continue;
                    bool same = RoadKey(ei.name).Length > 0 && RoadKey(ei.name) == RoadKey(ej.name);
                    float sc = d - (same ? 1f : 0f) - 0.0001f * Mathf.Min(ArmRank(ei), ArmRank(ej));
                    if (sc < best) { best = sc; ia = i; ib = j; }
                }
            if (ia >= 0)
            {
                var A = ftArms[ia]; var B = ftArms[ib];
                var M = ArmRank(B.e) > ArmRank(A.e) ? B : A;
                return SurfaceOf(M.e, ArmElevatedAtTrim(map, t, M.e, M.node));
            }
            int fresh = 0, cnt = 0; float wide = -1f; Surface ws = Surface.AsphaltOld;
            foreach (var (e, node) in ftArms)
            {
                var s = SurfaceOf(e, ArmElevatedAtTrim(map, t, e, node)); cnt++;
                if (s == Surface.AsphaltNew) fresh++;
                if (e.width > wide) { wide = e.width; ws = s; }
            }
            if (ws != Surface.AsphaltNew && ws != Surface.AsphaltOld) return ws;
            return fresh * 2 > cnt ? Surface.AsphaltNew : fresh * 2 < cnt ? Surface.AsphaltOld : ws;
        }

        // ------------------------------------------------------------------ the outline's source (ROADS-2C)
        /// <summary>A junction's surveyed rings (world metres): the edge of pavement, its holes (grass medians, islands),
        /// the sidewalks, and the source's quality (0..1; usable at 0.5 and over).</summary>
        public sealed class TruthRings { public List<Vector2> pave; public List<List<Vector2>> holes = new List<List<Vector2>>(), walks = new List<List<Vector2>>(); public float quality; public int kind = -1, qualityCode; public float discR; public Vector2 at; }
        /// <summary>The pluggable source: node -> its surveyed rings, or null. Default: JoTruthFile. A missing resource
        /// leaves every junction on the rule's ring (the build as it is without it).</summary>
        public static System.Func<int, TruthRings> JoTruthSource = JoTruthFile;
        public static int JoTruthUsed; public static readonly SortedDictionary<string, int> JoTruthRefused = new SortedDictionary<string, int>(System.StringComparer.Ordinal);
        static Dictionary<int, TruthRings> joTruth; static bool joTruthLoaded;
        /// <summary>The surveyed rings: TRUTH-1220's county_pavement.bytes ("PCPV" version 1, little-endian; FORMAT.md in
        /// its round's scratch): Resources "county_pavement" (staged by tools\county-pavement.ps1, gitignored, never
        /// committed), else the file PSX_CITY_TRUTH names. Per junction: the pavement polygon that holds the node (ring 0 its
        /// edge of pavement, the rest grass holes), the sidewalks, quality 0 = usable. Missing: every junction keeps the
        /// rule's ring. Credit Mecklenburg County GIS.</summary>
        static TruthRings JoTruthFile(int n)
        {
            if (!joTruthLoaded)
            {
                joTruthLoaded = true;
                byte[] data = null; string from = null;
                var ta = Resources.Load<TextAsset>("county_pavement");
                if (ta != null) { data = ta.bytes; from = "Resources/county_pavement"; }
                else
                {
                    string path = System.Environment.GetEnvironmentVariable("PSX_CITY_TRUTH");
                    if (!string.IsNullOrEmpty(path) && System.IO.File.Exists(path)) { data = System.IO.File.ReadAllBytes(path); from = path; }
                }
                if (data != null)
                    try
                    {
                        joTruth = new Dictionary<int, TruthRings>();
                        using (var br = new System.IO.BinaryReader(new System.IO.MemoryStream(data)))
                        {
                            var magic = new string(br.ReadChars(4)); int ver = br.ReadInt32(); int count = br.ReadInt32();
                            if (magic != "PCPV" || ver != 1) throw new System.Exception("not PCPV v1: " + magic + " " + ver);
                            for (int j = 0; j < count; j++)
                            {
                                int node = br.ReadInt32(); var at = new Vector2(br.ReadSingle(), br.ReadSingle());
                                byte kd = br.ReadByte(); byte q = br.ReadByte(); float dr = br.ReadSingle();
                                int nr = br.ReadByte(); for (int k = 0; k < nr; k++) { br.ReadSingle(); br.ReadSingle(); br.ReadSingle(); br.ReadSingle(); }
                                var t = new TruthRings { quality = q == 0 ? 1f : 0f, kind = kd, qualityCode = q, discR = dr, at = at };
                                for (int block = 0; block < 2; block++)
                                {
                                    int np = br.ReadUInt16();
                                    for (int p = 0; p < np; p++)
                                    {
                                        int nrings = br.ReadUInt16(); var rings = new List<List<Vector2>>(nrings);
                                        for (int r = 0; r < nrings; r++)
                                        {
                                            int npts = br.ReadUInt16(); var pts = new List<Vector2>(npts);
                                            for (int k = 0; k < npts; k++) pts.Add(new Vector2(br.ReadSingle(), br.ReadSingle()));
                                            rings.Add(pts);
                                        }
                                        if (rings.Count == 0) continue;
                                        if (block == 1) { t.walks.Add(rings[0]); continue; }
                                        if (t.pave == null && rings[0].Count >= 3 && JunctionOutline.InPoly(rings[0], at))
                                        { t.pave = rings[0]; for (int r = 1; r < rings.Count; r++) t.holes.Add(rings[r]); }
                                    }
                                }
                                joTruth[node] = t;
                            }
                        }
                        Debug.Log($"[JOutline] surveyed rings: {joTruth.Count} junctions from {from}");
                    }
                    catch (System.Exception ex) { joTruth = null; Debug.LogWarning("[JOutline] surveyed rings unreadable (" + ex.Message + "): every junction keeps the rule's ring"); }
            }
            return joTruth != null && joTruth.TryGetValue(n, out var tr) ? tr : null;
        }
        static void JoTruthNo(string why) { JoTruthRefused.TryGetValue(why, out int c); JoTruthRefused[why] = c + 1; }
        /// <summary>PSX_CITY_JOUTLINE_SURVEYED=1: only junctions whose outline comes from the survey are built (no rule-made corners).</summary>
        static readonly bool JoSurveyedOnly = System.Environment.GetEnvironmentVariable("PSX_CITY_JOUTLINE_SURVEYED") == "1";
        static bool JoTruthApply(int n, Vector2 origin, JunctionOutline.Result r)
        {
            var t = JoTruthSelfTest ? JoSelfTestRings(n, origin, r) : JoTruthSource?.Invoke(n);
            if (t == null || t.pave == null || t.pave.Count < 3) return false;
            if (t.quality < 0.5f) { JoTruthNo("quality under 0.5"); return false; }
            var ring = new List<Vector2>(t.pave.Count); foreach (var p in t.pave) ring.Add(p - origin);
            var node = map0(n) - origin;
            // cut at every row, keeping the node's side
            for (int i = 0; i < r.rowR.Length && ring.Count >= 3; i++)
            {
                var a = r.rowR[i]; var d = r.rowL[i] - a; var nrm = new Vector2(-d.y, d.x);
                float sn = Vector2.Dot(node - a, nrm) >= 0f ? 1f : -1f;
                var o = new List<Vector2>(ring.Count + 4);
                for (int k = 0; k < ring.Count; k++)
                {
                    var p = ring[k]; var q = ring[(k + 1) % ring.Count];
                    float fp = sn * Vector2.Dot(p - a, nrm), fq = sn * Vector2.Dot(q - a, nrm);
                    if (fp >= 0f) o.Add(p);
                    if ((fp >= 0f) != (fq >= 0f)) o.Add(p + (q - p) * (fp / (fp - fq)));
                }
                ring = o;
            }
            if (ring.Count < 3) { JoTruthNo("nothing left inside the rows"); return false; }
            // the row ends: exactly two points on each row's line, within 1 m of the ribbon's corners, set onto them
            for (int i = 0; i < r.rowR.Length; i++)
            {
                var a = r.rowR[i]; var d = r.rowL[i] - a; float len = d.magnitude; var nrm = new Vector2(-d.y, d.x) / Mathf.Max(len, 1e-4f);
                var on = new List<int>();
                for (int k = 0; k < ring.Count; k++) if (Mathf.Abs(Vector2.Dot(ring[k] - a, nrm)) < 1e-3f) on.Add(k);
                if (on.Count < 2) { JoTruthNo("a row the surveyed edge does not cross twice"); return false; }
                // the row's two ends: the extreme points on its line (others between them stay, collinear)
                int kR = on[0], kL = on[0];
                foreach (int k in on) { float s = Vector2.Dot(ring[k] - a, d); if (s < Vector2.Dot(ring[kR] - a, d)) kR = k; if (s > Vector2.Dot(ring[kL] - a, d)) kL = k; }
                if ((ring[kR] - r.rowR[i]).magnitude > 1f || (ring[kL] - r.rowL[i]).magnitude > 1f) { JoTruthNo("the surveyed edge is over 1 m off the ribbon at a row"); return false; }
                ring[kR] = r.rowR[i]; ring[kL] = r.rowL[i];
            }
            var holes = new List<List<Vector2>>();
            foreach (var h in t.holes) { var hh = new List<Vector2>(h.Count); foreach (var p in h) hh.Add(p - origin); holes.Add(hh); }
            if (!JunctionOutline.Refill(r, ring, holes)) { JoTruthNo("the clipped edge does not fill"); return false; }
            JoTruthUsed++;
            return true;
        }
        /// <summary>PSX_JO_TRUTH_SELFTEST=1: a stand-in "survey" for every node - the rule's own outline with its free
        /// vertices pushed 1 m away from the node (a wider pavement), to prove the source path end to end.</summary>
        static readonly bool JoTruthSelfTest = System.Environment.GetEnvironmentVariable("PSX_JO_TRUTH_SELFTEST") == "1";
        static TruthRings JoSelfTestRings(int n, Vector2 origin, JunctionOutline.Result r)
        {
            var node = map0(n) - origin; var t = new TruthRings { pave = new List<Vector2>(), quality = 1f };
            foreach (var p in r.outline)
            {
                bool onRow = false;
                for (int i = 0; i < r.rowR.Length && !onRow; i++) onRow = (p - r.rowR[i]).sqrMagnitude < 1e-6f || (p - r.rowL[i]).sqrMagnitude < 1e-6f;
                var q = onRow ? p : p + (p - node).normalized;
                t.pave.Add(q + origin);
            }
            return t;
        }
        static Vector2 map0(int n) => CityMap.Get().nodes[n];

        static bool JoPavedBeside(CityMap map, JunctionOutline.Result r, Vector2 origin, bool near = false)
        {
            var o = r.ringOuter; int m = o.Count;
            bool OnRow(Vector2 a, Vector2 b)
            {
                for (int i = 0; i < r.rowR.Length; i++)
                {
                    var p = r.rowR[i]; var d = r.rowL[i] - p; float l2 = d.sqrMagnitude; if (l2 < 1e-6f) continue;
                    var mid = 0.5f * (a + b); float t = Vector2.Dot(mid - p, d) / l2;
                    if (t > -0.01f && t < 1.01f && (p + d * t - mid).sqrMagnitude < 1e-4f) return true;
                }
                return false;
            }
            for (int i = 0; i < m; i++)
            {
                var a = o[i]; var b = o[(i + 1) % m]; var ab = b - a; float len = ab.magnitude;
                if (len < 1e-3f || OnRow(a, b)) continue;
                var outw = new Vector2(ab.y, -ab.x) / len;   // anticlockwise ring: the land on the right
                int k = Mathf.Max(1, Mathf.CeilToInt(len));
                for (int q = 0; q <= k; q++)
                    foreach (float off in near ? JoProbeNear : JoProbeOut)
                    {
                        var w = a + ab * ((float)q / k) + outw * off + origin;
                        if (LotEntWideAt(map, w.x, w.y) || ApronAt(map, w.x, w.y) || InLot(map, w) || PavedAt(map, w.x, w.y)) return true;
                    }
            }
            return false;
        }
        static readonly float[] JoProbeOut = { 1.0f, 2.5f };
        static readonly float[] JoProbeNear = { 0.3f, 0.6f, 1.0f, 2.5f };   // (PATCH-4) a survey patch: also a lot's paving right at the edge (n17635's gap)
        static bool InLot(CityMap map, Vector2 w)
        {
            var l = LotsInTile(map, Mathf.FloorToInt(w.x / TileSize), Mathf.FloorToInt(w.y / TileSize));
            if (l == null) return false;
            foreach (int li in l)
            {
                var lot = map.lots[li];
                if (w.x < lot.box.x || w.x > lot.box.z || w.y < lot.box.y || w.y > lot.box.w) continue;
                if (JunctionOutline.InPoly(new List<Vector2>(lot.ring), w)) return true;
            }
            return false;
        }

        /// <summary>(ROADS-2B) The furniture's mask: a rule junction's pavement and its kerb returns (0.5 m out) are road -
        /// no signal, sign, pole, lamp or tree stands there (RoadsideOccupancy.Build).</summary>
        public static void JoMarkOccupancy(RoadsideOccupancy o, int tx, int tz)
        {
            if (!JOutlineOn && !SurveyPatchOn) return;
            var min = new Vector2(tx * TileSize, tz * TileSize) - Vector2.one * 20f; var max = min + Vector2.one * (TileSize + 40f);
            SpNodesMark(o, min, max);   // (PC139) a player: the patches' paving, in cells
            foreach (var b in JunctionSurfaces.All)
            {
                if (!b.rule || !b.Solved) continue;
                var lo = b.min + b.origin; var hi = b.max + b.origin;
                if (hi.x < min.x || lo.x > max.x || hi.y < min.y || lo.y > max.y) continue;
                var poly = new Vector2[b.res.outline.Count];
                for (int i = 0; i < poly.Length; i++) poly[i] = b.res.outline[i] + b.origin;
                o.MarkPolygon(poly, 0.5f, RoadsideOccupancy.Pavement);
                JoMarked++;
            }
        }
        public static int JoMarked, JoStandTiles; public static readonly int[] JoStand = new int[3];
        /// <summary>(ROADS-2B) What stands in a rule junction's pavement or on its kerb (0.3 m out): the tile's lamps, props
        /// and street trees, counted (logged every 200 tiles, cumulative).</summary>
        static void JoCountStanding(TileMeshes tm, Vector2 min, Vector2 max)
        {
            if (!JOutlineOn && !SurveyPatchOn) return;
            var near = new List<JunctionSurfaces.Built>();
            foreach (var b in JunctionSurfaces.All)
            {
                if (!b.rule || !b.Solved) continue;
                var lo = b.min + b.origin; var hi = b.max + b.origin;
                if (hi.x < min.x - 5f || lo.x > max.x + 5f || hi.y < min.y - 5f || lo.y > max.y + 5f) continue;
                near.Add(b);
            }
            bool In(Vector3 local)
            {
                var w = new Vector2(local.x + tm.origin.x, local.z + tm.origin.z);
                foreach (var b in near)
                {
                    var p = w - b.origin;
                    if (p.x < b.min.x - 0.3f || p.x > b.max.x + 0.3f || p.y < b.min.y - 0.3f || p.y > b.max.y + 0.3f) continue;
                    if (JunctionOutline.InPoly(b.res.outline, p)) return true;
                    var o = b.res.outline;
                    for (int i = 0; i < o.Count; i++)
                    {
                        var a = o[i]; var ab = o[(i + 1) % o.Count] - a; float l2 = ab.sqrMagnitude;
                        float t = l2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2) : 0f;
                        if ((a + ab * t - p).sqrMagnitude < 0.09f) return true;
                    }
                }
                return false;
            }
            if (near.Count > 0)
            {
                foreach (var l in tm.lamps) if (In(l.foot)) JoStand[0]++;
                foreach (var pr in tm.props) if (In(pr.pos)) JoStand[1]++;
                foreach (var st in tm.streetTrees) if (In(st.foot)) JoStand[2]++;
            }
            if (++JoStandTiles % 200 == 0) Debug.Log($"[JOutline] standing in a rule junction's pavement or on its kerb after {JoStandTiles} tiles: lamps {JoStand[0]}, props {JoStand[1]}, street trees {JoStand[2]}");
        }

        /// <summary>(PSX_JO_LOG=1) Which ribbon a corner walk's probe landed on (CornerWalkOf's reason 7).</summary>
        static void JoWhy7(CityMap map, Trims trims, int node, Vector2 q, float y, int skipA, int skipB, int chord)
        {
            GatherNear(map, q, q, 1f);
            GatherPavement(map, trims);
            foreach (int ei in nearEdges)
            {
                if (ei == skipA || ei == skipB) continue;
                var ol = OutlineOf(map, trims, ei);
                float h = OutlineHeightAt(ol, q);
                if (!float.IsNaN(h) && Mathf.Abs(h - y) < RoadsideRules.CarBandM)
                {
                    var e = map.edges[ei];
                    Debug.Log($"[JOutline] n{node} walk probe (chord {chord}) at ({q.x:0.0},{q.y:0.0}) y {y:0.00} lies on e{ei} '{e.name}' ({e.a}->{e.b}, trims {trims.atA[ei]:0.0}/{trims.atB[ei]:0.0}{(trims.control != null ? "" : " control")}, h {h:0.00}); corner e{skipA}/e{skipB}");
                    return;
                }
            }
        }

        static string Short(string s)
        {
            if (s.StartsWith("corner ") && s.IndexOf(": ") > 0) s = "a corner: " + s.Substring(s.IndexOf(": ") + 2);
            int k = s.IndexOfAny(new[] { ':', '(' }, s.StartsWith("a corner: ") ? 10 : 0);
            return (k > 0 ? s.Substring(0, k) : s).Trim();
        }

        static bool RailNear(Vector2 p, float r)
        {
            var ways = CityRail.Ways; if (ways == null) return false;
            foreach (var w in ways)
            {
                if (w == null || w.pts == null || w.bridge || w.tunnel || !w.Drawn) continue;
                if (p.x < w.min.x - r || p.x > w.max.x + r || p.y < w.min.y - r || p.y > w.max.y + r) continue;
                for (int k = 0; k + 1 < w.pts.Length; k++)
                {
                    var a = w.pts[k]; var ab = w.pts[k + 1] - a; float l2 = ab.sqrMagnitude;
                    float tt = l2 > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2) : 0f;
                    if ((a + ab * tt - p).sqrMagnitude < r * r) return true;
                }
            }
            return false;
        }

        /// <summary>THE OUTLINE'S OWN RING as the old builder's fan ring (FanCorners' contract): anticlockwise round the
        /// node, per arm its two row corners adjacent (the early one flagged mouthNext: the row is the arm's mouth), the
        /// kerb return's points between (arc: a curb return's point). On the fill's own boundary vertices (the row's
        /// interior points left out), at the fill's own heights. Everything the old builder lays round a fan from its
        /// ring - the corner walks, and the arms' walks asking how their corner is closed (CornerKindAt) - reads this.
        /// False: not a rule junction (the old ring).</summary>
        static bool JoRing(CityMap map, Trims trims, int n, Vector3 origin, List<FanCorner> corners)
        {
            if ((!JOutlineOn && !SurveyPatchOn) || trims == null || trims.control == null) return false;
            var b = JunctionSurfaces.AtNode(n);
            if (b == null || !b.rule) return false;
            return JoRingOf(map, b, n, origin, corners);
        }

        static bool JoRingOf(CityMap map, JunctionSurfaces.Built b, int n, Vector3 origin, List<FanCorner> corners)
        {
            var r = b.res; var ring = r.ringOuter; int m = ring.Count; int na = r.arms.Count;
            int RowEnd(Vector2 q, out bool left)
            {
                left = false;
                for (int i = 0; i < na; i++)
                {
                    if ((r.rowR[i] - q).sqrMagnitude < 1e-6f) return i;
                    if ((r.rowL[i] - q).sqrMagnitude < 1e-6f) { left = true; return i; }
                }
                return -1;
            }
            bool OnRow(Vector2 q)
            {
                for (int i = 0; i < na; i++)
                {
                    var a = r.rowR[i]; var ab = r.rowL[i] - a; float l2 = ab.sqrMagnitude; if (l2 < 1e-6f) continue;
                    float tt = Vector2.Dot(q - a, ab) / l2;
                    if (tt > 1e-4f && tt < 1f - 1e-4f && (a + ab * tt - q).sqrMagnitude < 1e-6f) return true;
                }
                return false;
            }
            int start = -1;
            for (int k = 0; k < m && start < 0; k++) { int ai = RowEnd(ring[k], out bool lf); if (ai >= 0 && !lf) start = k; }
            if (start < 0) return false;
            corners.Clear();
            var np = map.nodes[n];
            int curArm = -1;
            // the free stretch's points (between an arm's left row end and the next arm's right row end)
            var free = new List<Vector2>(16);
            void Put(Vector2 local, int armI, bool left, bool mouthNext, bool arc)
            {
                var w = local + b.origin; var e = map.edges[r.arms[armI].id];
                bool fwd = e.a == n; int an = n;
                if (KerbReturnOn && b.nodes.Count > 1) { fwd = r.arms[armI].fromA; an = fwd ? e.a : e.b; }   // (MEDIANS-1222) a junction of several nodes: the arm's own
                int lateSide = fwd ? 1 : -1;
                float y = r.HeightAt(local);
                corners.Add(new FanCorner
                {
                    ang = Mathf.Atan2(w.y - np.y, w.x - np.x), pos = new Vector3(w.x - origin.x, y, w.y - origin.z),
                    edge = e.index, side = left ? lateSide : -lateSide, yArm = y, mouthNext = mouthNext, extra = arc, node = an, arc = arc,
                });
            }
            // a stretch's points closer than JoRingMinM to the last one kept (or to the row end after them) are left out:
            // a chord of a centimetre (a fillet's tangent point beside a border sample) has no direction of its own, and the
            // walk strip offset along it turned back on itself (RingStripFits refused the corner)
            void Flush(int nextArm, Vector2 nextEarly)
            {
                var last = new Vector2(corners[corners.Count - 1].pos.x + origin.x, corners[corners.Count - 1].pos.z + origin.z) - b.origin;
                var keep = new List<Vector2>(free.Count);
                foreach (var q in free)
                    if ((q - last).sqrMagnitude >= JoRingMinM * JoRingMinM && (q - nextEarly).sqrMagnitude >= JoRingMinM * JoRingMinM) { keep.Add(q); last = q; }
                for (int q = 0; q < keep.Count; q++)
                {
                    bool first = q < keep.Count * 0.5f;
                    Put(keep[q], first ? curArm : nextArm, first, false, true);
                }
                free.Clear();
            }
            for (int s = 0; s < m; s++)
            {
                var q = ring[(start + s) % m];
                int ai = RowEnd(q, out bool left);
                if (ai >= 0)
                {
                    if (!left) { if (curArm >= 0) Flush(ai, q); Put(q, ai, false, true, false); }
                    else { Put(q, ai, true, false, false); }
                    curArm = ai;
                    continue;
                }
                if (OnRow(q)) continue;
                free.Add(q);
            }
            // the last stretch closes onto the first arm's right row end (the ring's first corner)
            if (free.Count > 0) Flush(RowEnd(ring[start], out _), ring[start]);
            return corners.Count >= 3;
        }
    }
}
