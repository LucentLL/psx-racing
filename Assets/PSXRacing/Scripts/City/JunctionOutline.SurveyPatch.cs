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
        public static bool SurveyPatchOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SURVEYPATCH") == "1";
        const float SpSteadyM = 10f, SpSteadyTol = 0.3f, SpCapM = 80f, SpBlendM = 12f, SpMinRowM = 2f, SpRayM = 30f;
        static readonly string[] SpKindName = { "T", "branch", "crossing", "merge", "split", "ramp nose", "other" };
        public static readonly SortedDictionary<string, int> SpFallback = new SortedDictionary<string, int>(System.StringComparer.Ordinal);
        public static readonly int[] SpTaken = new int[7];
        public static double SpMs;
        /// <summary>Per patched node: the arms' rows and blends (PSX_SP_LOG=1 logs them).</summary>
        public static readonly Dictionary<int, string> SpInfo = new Dictionary<int, string>();
        static readonly bool SpLogOn = System.Environment.GetEnvironmentVariable("PSX_SP_LOG") == "1";

        static int SpK(int kind) => kind >= 0 && kind <= 5 ? kind : 6;
        public static string SpKindOf(int kind) => SpKindName[SpK(kind)];
        static void SpBegin() { SpFallback.Clear(); System.Array.Clear(SpTaken, 0, SpTaken.Length); SpMs = 0; SpInfo.Clear(); }
        static void SpFall(int kind, string why) { string k = SpKindName[SpK(kind)] + ": " + why; SpFallback.TryGetValue(k, out int c); SpFallback[k] = c + 1; }
        static void SpDropped(JunctionSurfaces.Built b, string why) { SpTaken[SpK(b.surveyKind)]--; SpFall(b.surveyKind, why); SpInfo.Remove(b.ownerNode); }
        static void SpReport(System.Text.StringBuilder s)
        {
            if (!SurveyPatchOn) return;
            s.Append($" || [SurveyPatch] PSX_CITY_SURVEYPATCH: patched");
            for (int k = 0; k < 7; k++) s.Append($" {SpKindName[k]} {SpTaken[k]};");
            s.Append($" solved in {SpMs / 1000.0:0.0} s; left on the old builder:");
            foreach (var kv in SpFallback) s.Append($" [{kv.Key}] {kv.Value};");
        }

        static JunctionSurfaces.Built SpTry(CityMap map, Trims t, int n)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var tr = JoTruthSource?.Invoke(n);
            int kind = tr != null ? tr.kind : -1;
            JunctionSurfaces.Built b = null; string why;
            try { b = SpSolve(map, t, n, tr, out why); }
            catch (System.Exception ex) { why = "exception " + ex.GetType().Name; if (SpLogOn) Debug.LogException(ex); }
            SpMs += sw.Elapsed.TotalMilliseconds;
            if (b == null) { SpFall(kind, why); if (SpLogOn) Debug.Log($"[SurveyPatch] n{n} {SpKindOf(kind)} falls back: {why}"); return null; }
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

        static JunctionSurfaces.Built SpSolve(CityMap map, Trims t, int n, TruthRings tr, out string why)
        {
            why = null;
            if (tr == null) { why = "no survey record"; return null; }
            if (tr.qualityCode != 0 || tr.pave == null || tr.pave.Count < 3)
            {
                why = tr.qualityCode == 1 ? "survey: no county polygon" : tr.qualityCode == 2 ? "survey: misaligned" : tr.qualityCode == 3 ? "survey: its openings do not match the arms" : "survey: no pavement ring at the node";
                return null;
            }
            var es = map.nodeEdges[n];
            int real = 0;
            foreach (int ei in es)
            {
                var e = map.edges[ei];
                if (e.a == e.b) { why = "a loop edge"; return null; }
                if (e.roundabout) { why = "a roundabout"; return null; }
                if (e.bridge || e.tunnel) { why = "a bridge or tunnel arm"; return null; }
                real++;
            }
            if (t.bulb != null && t.bulb[n]) { why = "a dead-end bulb"; return null; }
            if (t.ClusterOfNode(n) != null) { why = "a cluster of nodes (one junction of several map nodes)"; return null; }
            if (LineModel.IsRefugeNode(n)) { why = "a refuge island"; return null; }
            if (FanOnStructure(map, t, n)) { why = "on a structure"; return null; }
            if (RailNear(map.nodes[n], JoRailM)) { why = "a railway within 30 m"; return null; }
            joCluster.Clear(); joCluster.Add(n);
            JunctionSurfaces.BuildCluster(map, joCluster, null, (e, node) => e.a == node ? t.atA[e.index] : t.atB[e.index], out var arms, out _, out var origin, SpCapM);
            if (arms.Count != real) { why = "an arm too short to measure"; return null; }
            int na = arms.Count;
            // anticlockwise by heading (12 m out), as JunctionOutline.Solve sorts arms that start together
            var ang = new Dictionary<JunctionOutline.Arm, float>();
            foreach (var a in arms) { var h = a.C[Mathf.Min(a.C.Count - 1, 24)] - a.C[0]; ang[a] = Mathf.Atan2(h.y, h.x); }
            arms.Sort((p, q) => ang[p].CompareTo(ang[q]));
            // the survey about the node: ring 0 the edge of pavement (anticlockwise), then its holes
            var rings = new List<List<Vector2>>();
            var outer = new List<Vector2>(tr.pave.Count); foreach (var p in tr.pave) outer.Add(p - origin);
            if (SpArea(outer) < 0f) outer.Reverse();
            rings.Add(outer);
            foreach (var hh in tr.holes) { var l = new List<Vector2>(hh.Count); foreach (var p in hh) l.Add(p - origin); if (l.Count >= 3) rings.Add(l); }
            float disc = tr.discR > 5f ? tr.discR : 30f;
            float St = JunctionOutline.Step;
            int steadyK = Mathf.RoundToInt(SpSteadyM / St);
            // per arm and station: the surveyed edges left and right of its line
            var hl = new SpHit[na][]; var hr = new SpHit[na][];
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
                    if (c.magnitude > disc - 0.5f) continue;
                    bool inside = JunctionOutline.InPoly(outer, c);
                    for (int r = 1; r < rings.Count && inside; r++) if (JunctionOutline.InPoly(rings[r], c)) inside = false;
                    if (!inside) continue;
                    hl[i][k] = SpRay(rings, c, left); hr[i][k] = SpRay(rings, c, -left);
                }
            }
            // no other arm across a row: its line, its ribbon's borders (every 1 m)
            bool Clear(int i, int k)
            {
                var a = arms[i];
                var s0 = hr[i][k].p; var s1 = hl[i][k].p; var r0 = a.R[k]; var r1 = a.L[k];
                for (int j = 0; j < na; j++)
                {
                    if (j == i) continue;
                    var b = arms[j];
                    for (int q = 0; q + 2 < b.C.Count; q += 2)
                        foreach (var pl in new[] { b.C, b.L, b.R })
                        {
                            var u = pl[q]; var v = pl[q + 2];
                            if (SpSegX(s0, s1, u, v) || SpSegX(r0, r1, u, v)) return false;
                        }
                }
                return true;
            }
            var rowK = new int[na]; var nbK = new int[na];
            var info = new System.Text.StringBuilder();
            for (int i = 0; i < na; i++)
            {
                var a = arms[i]; int m = a.C.Count; int found = -1; bool anySteady = false;
                var clearMemo = new sbyte[m];
                bool Cl(int k) { if (clearMemo[k] == 0) clearMemo[k] = (sbyte)(Clear(i, k) ? 1 : -1); return clearMemo[k] > 0; }
                for (int k = Mathf.CeilToInt(SpMinRowM / St); k + steadyK < m && found < 0; k++)
                {
                    if (!hl[i][k].ok || !hr[i][k].ok) continue;
                    bool steady = true;
                    for (int j = k; j <= k + steadyK && steady; j++)
                        steady = hl[i][j].ok && hr[i][j].ok && Mathf.Abs(hl[i][j].d - hl[i][k].d) < SpSteadyTol && Mathf.Abs(hr[i][j].d - hr[i][k].d) < SpSteadyTol;
                    if (!steady) continue;
                    anySteady = true;
                    bool clear = true;
                    for (int j = k; j <= k + steadyK && clear; j += 2) clear = Cl(j);
                    if (clear) found = k;
                }
                if (found < 0)
                {
                    why = anySteady ? "two arms share their pavement to the survey's edge (no row clear of the other arm)" : "no steady row inside the survey's disc";
                    return null;
                }
                rowK[i] = found;
                nbK[i] = Mathf.Min(Mathf.RoundToInt(SpBlendM / St), found - 1);
                if (nbK[i] < 2) { why = "no room to blend before a row"; return null; }
                for (int k = found - nbK[i]; k <= found; k++)
                    if (!hl[i][k].ok || !hr[i][k].ok || hl[i][k].ring != 0 || hr[i][k].ring != 0) { why = "the surveyed edge is broken in a blend (an island or a hole beside the arm)"; return null; }
                float offL = hl[i][found].d - (a.L[found] - a.C[found]).magnitude, offR = hr[i][found].d - (a.R[found] - a.C[found]).magnitude;
                info.Append($"e{a.id} row {found * St:0.0} m (blend {nbK[i] * St:0.0} m, survey - ribbon at the row: L {offL:+0.00;-0.00} R {offR:+0.00;-0.00}); ");
            }
            // the surveyed edge round the corners: from arm i's left (where its blend starts) on round the ring to arm i+1's
            // right; the hits in ring order L0 R1 L1 R2 ... once round
            int M = outer.Count;
            float Pos(SpHit h) => h.seg + h.u;
            float Fwd(float from, float to) { float d = to - from; while (d < 0f) d += M; while (d >= M) d -= M; return d; }
            float loop = 0f;
            for (int i = 0; i < na; i++)
            {
                int j = (i + 1) % na;
                var L = hl[i][rowK[i] - nbK[i]]; var R = hr[j][rowK[j] - nbK[j]]; var Lj = hl[j][rowK[j] - nbK[j]];
                loop += Fwd(Pos(L), Pos(R)) + Fwd(Pos(R), Pos(Lj));
            }
            if (Mathf.Abs(loop - M) > 0.01f) { why = "the surveyed edges round the arms are out of order"; return null; }
            var ring = new List<Vector2>(256);
            for (int i = 0; i < na; i++)
            {
                var a = arms[i]; int j = (i + 1) % na; var b = arms[j];
                int k0 = rowK[i], nb = nbK[i];
                ring.Add(a.R[k0]); ring.Add(a.L[k0]);
                // in along arm i's left: the surveyed edge moved onto the ribbon's border, wholly at the row, not at all nb back
                for (int k = k0 - 1; k >= k0 - nb; k--)
                {
                    float w = (k - (k0 - nb)) / (float)nb;
                    ring.Add(Vector2.Lerp(hl[i][k].p, a.L[k], w));
                }
                // the survey's own edge round the corner
                var hs = hl[i][k0 - nb]; var he = hr[j][rowK[j] - nbK[j]];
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
                int k1 = rowK[j], nb1 = nbK[j];
                for (int k = k1 - nb1; k < k1; k++)
                {
                    float w = (k - (k1 - nb1)) / (float)nb1;
                    ring.Add(Vector2.Lerp(hr[j][k].p, b.R[k], w));
                }
            }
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
            // holes: a grass island wholly inside the patch stays (an island crossing its edge: fallback)
            var holes = new List<List<Vector2>>();
            for (int r = 1; r < rings.Count; r++)
            {
                int inside = 0; foreach (var p in rings[r]) if (JunctionOutline.InPoly(ring, p)) inside++;
                if (inside == rings[r].Count) holes.Add(rings[r]);
                else if (inside > 0) { why = "a grass island crosses the patch's edge"; return null; }
            }
            JunctionOutline.Lean = true;
            bool ok;
            try { ok = JunctionOutline.Refill(res, ring, holes); } finally { JunctionOutline.Lean = false; }
            if (!ok) { why = "the patch's outline crosses itself or does not fill"; return null; }
            if (res.holes.Count != holes.Count) { why = "a grass island the fill does not hold"; return null; }
            var bt = new JunctionSurfaces.Built { name = "survey n" + n, rule = true, survey = true, surveyKind = tr.kind, ownerNode = n, origin = origin, res = res, mainNode = n };
            bt.nodes.Add(n);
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
        static void SpThroughLines(CityMap map, Trims trims, int n, Vector3 origin)
        {
            ReleaseStrips();
            if (!ThroughPaintOn) return;
            var list = map.nodeEdges[n];
            int iA = -1, iB = -1; float best = -0.7f;
            for (int i = 0; i < list.Count; i++)
                for (int j = i + 1; j < list.Count; j++)
                {
                    var ei = map.edges[list[i]]; var ej = map.edges[list[j]];
                    if (ei.a == ei.b || ej.a == ej.b || IsJcl(ei) || IsJcl(ej)) continue;
                    if (ei.oneway != ej.oneway) continue;
                    float d = Vector2.Dot(OutDir(ei, n), OutDir(ej, n));
                    bool same = RoadKey(ei.name).Length > 0 && RoadKey(ei.name) == RoadKey(ej.name);
                    float sc = d - (same ? 0.3f : 0f);
                    if (sc < best) { best = sc; iA = i; iB = j; }
                }
            if (iA < 0) return;
            var A = map.edges[list[iA]]; var B = map.edges[list[iB]];
            var travel = -OutDir(A, n);
            bool sideLeft = false, sideRight = false;
            for (int i = 0; i < list.Count; i++)
            {
                if (i == iA || i == iB) continue;
                var s = map.edges[list[i]]; if (s.a == s.b) continue;
                var ds = OutDir(s, n);
                if (travel.x * ds.y - travel.y * ds.x > 0f) sideLeft = true; else sideRight = true;
            }
            int ctl = CitySignals.ControlAt(map, trims, n, A.index, B.index, out bool throughStops);
            if (ctl == 4 || ctl == 3 || throughStops) return;
            RsThroughLines += ThroughPair(map, trims, A, n, B, n, sideLeft, sideRight, origin, false, null);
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
            if (walked.Contains(((long)A.id << 32) | (uint)B.id) || walked.Contains(((long)B.id << 32) | (uint)A.id)) { skip = true; return false; }
            var ea = map.edges[A.id]; var eb = map.edges[B.id];
            // an arm's left (leaving the node) is its edge's left (+1) when it leaves the edge's a end
            float wa = PlannedWalkW(map, ea, A.fromA ? 1 : -1), wb = PlannedWalkW(map, eb, B.fromA ? -1 : 1);
            return wa <= 0f && wb <= 0f;
        }
    }
}
