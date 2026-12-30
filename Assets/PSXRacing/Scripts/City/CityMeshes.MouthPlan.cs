using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  THE MOUTHS OF A SIGNALISED JUNCTION WHERE THE PHOTOGRAPHS HAVE THEM (MEDIANS-1222, PSX_CITY_MOUTHPLAN=1, baked). A junction without
    //  a surveyed patch is a fan of the rules: its corners' radius went by the roads' classes (12 m between two arterials) and every arm was
    //  cut back to the end of the widest corner, 9 m behind the real crosswalk in the middle case and up to 18 m (Trade at Tryon: 20 m of
    //  bare asphalt on every arm instead of 11). Here an arm the plan knows is cut back only as far as its own corners need, and a corner's
    //  radius is the one that ends at the photo's crosswalk - never under 4.5 m inside I-277 and 7.5 m elsewhere (or the class's own, where
    //  that is smaller), never over the class's.
    //  Resources/charlotte_mouths.bytes ("MTPL" v1, made offline from overhead photos and the county's pavement; gitignored, staged like the
    //  lane plan): per arm how far out from its node the corner on its left and on its right may end. An arm it does not know, a junction
    //  with a surveyed patch, a ramp and an edge inside a junction keep the rule.
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool MouthPlanOn = System.Environment.GetEnvironmentVariable("PSX_CITY_MOUTHPLAN") != "0";
        const float MpMinRUptown = 4.5f, MpMinR = 7.5f;
        struct MpArm { public float left, right; public byte src; }
        /// <summary>A street that comes apart into its two halves at the junction has real corners there (MpHalf). OFF until looked at from the seat.</summary>
        public static bool HalfArmsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_HALFARMS") == "1";
        static Dictionary<int, MpArm> mpPlan; static bool mpMouthsTried;
        /// <summary>The corners' planned radii, by the two arms' ends (MpKey, the lower first).</summary>
        static readonly Dictionary<(long, long), float> mpR = new Dictionary<(long, long), float>();
        /// <summary>Where the two edge lines of a planned arm's corners meet, metres out from the node: left and right of the way out (the crossing road's own edge).</summary>
        static readonly Dictionary<long, Vector2> mpMeet = new Dictionary<long, Vector2>();
        /// <summary>Tools: the nodes whose arms are listed in the log (PSX_CITY_MOUTHWATCH=1220,5011).</summary>
        static readonly string MpWatch = System.Environment.GetEnvironmentVariable("PSX_CITY_MOUTHWATCH");
        public struct MpTally { public int planArms, arms, moved, corners, atMin, forLanes, patched, nodes; public double metres; }
        public static MpTally Mp; public static readonly List<string> MpLog = new List<string>();
        static long MpKey(int edge, bool atB) => ((long)edge << 1) | (atB ? 1L : 0L);
        /// <summary>The middle of town: I-277 and the piece of I-77 that closes the ring, on their inner side.</summary>
        static readonly Vector2[] mpUptown = { new Vector2(-3447, 4447), new Vector2(-3093, 4290), new Vector2(-2920, 4135), new Vector2(-2749, 3977), new Vector2(-2558, 3802), new Vector2(-2304, 3567), new Vector2(-1644, 3580), new Vector2(-1388, 3890), new Vector2(-1057, 4330), new Vector2(-995, 4737), new Vector2(-1235, 5023), new Vector2(-1438, 5238), new Vector2(-1618, 5423), new Vector2(-1825, 5581), new Vector2(-2032, 5784), new Vector2(-2312, 6212), new Vector2(-3110, 6128), new Vector2(-3384, 5815), new Vector2(-3660, 5516), new Vector2(-3821, 5144) };
        public static bool InsideI277(Vector2 p)
        {
            bool ins = false; for (int i = 0, j = mpUptown.Length - 1; i < mpUptown.Length; j = i++) { var a = mpUptown[i]; var b = mpUptown[j]; if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) ins = !ins; }
            return ins;
        }
        static void MpLoad(CityMap map)
        {
            if (mpMouthsTried) return; mpMouthsTried = true; var ta = Resources.Load<TextAsset>("charlotte_mouths");
            if (ta == null) { Debug.LogWarning("[Mouths] Resources/charlotte_mouths.bytes missing (tools/county-pavement.ps1 -MouthPlan): the rule's mouths everywhere"); return; }
            try
            {
                using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(ta.bytes)))
                {
                    if (new string(r.ReadChars(4)) != "MTPL" || r.ReadInt32() != 1) throw new System.Exception("not MTPL v1"); int ne = r.ReadInt32(), n = r.ReadInt32(); if (ne != map.edges.Length) throw new System.Exception($"{ne} edges, the map has {map.edges.Length}");
                    var d = new Dictionary<int, MpArm>(n); for (int i = 0; i < n; i++) { int key = r.ReadInt32(); d[key] = new MpArm { left = r.ReadInt16() * 0.01f, right = r.ReadInt16() * 0.01f, src = r.ReadByte() }; }
                    mpPlan = d; Debug.Log($"[Mouths] plan loaded: {n} arms");
                }
            }
            catch (System.Exception ex) { Debug.LogWarning("[Mouths] charlotte_mouths.bytes not used: " + ex.Message); mpPlan = null; }
        }
        static (long, long) MpPair(long a, long b) => a < b ? (a, b) : (b, a);
        static bool MpRadius(int edgeA, bool atBA, int edgeB, bool atBB, out float R) { R = 0f; return mpR.Count > 0 && mpR.TryGetValue(MpPair(MpKey(edgeA, atBA), MpKey(edgeB, atBB)), out R); }
        /// <summary>Does a planned arm end here, and where do its corners' edge lines meet (left, right of the way out)?</summary>
        internal static bool MpArmMeet(CityMap.Edge e, int node, out Vector2 meet) => mpMeet.TryGetValue(MpKey(e.index, e.b == node), out meet);

        /// <summary>A two-way street that comes apart into its two halves at the junction itself (South McDowell Street at Trade): the second half is cut against the first ("branch") but is an arm like any other,
        /// with a corner, a mouth and a crosswalk of its own. Its corner was a straight chord across the walk.</summary>
        static bool MpHalf(CityMap map, Trims t, CityMap.Edge e, int n)
        {
            if (!HalfArmsOn || !MouthPlanOn || e.link || !e.oneway || t.patch == null || !t.patch[n]) return false; int h = t.BranchAt(e, n); if (h < 0) return false; var o = map.edges[h];
            return o.oneway && !o.link && o.name == e.name && !string.IsNullOrEmpty(e.name) && (o.a == n || o.b == n) && (o.a == n) != (e.a == n) && t.BranchAt(o, n) < 0 && Vector2.Dot(ArmChordDir(map, e, n), ArmChordDir(map, o, n)) > 0.5f;   // (the map opens the two like a Y at the node: 43 degrees at McDowell, Pine and Davidson)
        }
        /// <summary>The same, where the photo's mouth plan has moved it.</summary>
        public static bool MpHalfArm(CityMap map, Trims t, CityMap.Edge e, int n) => HalfArmsOn && MouthPlanOn && mpNodes.Contains(n) && MpHalf(map, t, e, n);
        static readonly HashSet<int> mpNodes = new HashSet<int>();   // (the junctions the plan has moved an arm of)

        /// <summary>The fan's surface under a point (the junction this node draws into); false outside it.</summary>
        internal static bool MpFanY(CityMap map, Trims trims, int node, Vector2 q, out float y) { if (!InsideFanY(map, trims, FanKey(trims, node), q, out y)) return false; y += FanProudM; return true; }

        /// <summary>(LANES-144) The pavement under a point inside a signal: any of its nodes' fans (a hand's breadth past the rim counts: two fans meet in a hairline), or a road drawn between them.</summary>
        internal static bool CpPavedAt(CityMap map, Trims trims, int[] nodes, int own, Vector2 q, out float y)
        {
            y = 0f; if (nodes == null) return false; int last = -1;
            foreach (int n in nodes)
            {
                int k = FanKey(trims, n); if (k == last) continue; last = k; var (ring, tris) = FanRing(map, trims, k); if (ring.Count < 3 || tris.Count < 3) continue; bool inside = false; float dMin = float.MaxValue;
                for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
                {
                    Vector2 a = new Vector2(ring[j].pos.x, ring[j].pos.z), b = new Vector2(ring[i].pos.x, ring[i].pos.z); if ((b.y > q.y) != (a.y > q.y) && q.x < (a.x - b.x) * (q.y - b.y) / (a.y - b.y) + b.x) inside = !inside;
                    var ab = a - b; float l2 = ab.sqrMagnitude, t = l2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(q - b, ab) / l2) : 0f; dMin = Mathf.Min(dMin, Vector2.Distance(q, b + ab * t));
                }
                if ((inside || dMin < 0.15f) && FanY(map, trims, k, ring, tris, q, out y)) return true;
            }
            foreach (int n in nodes) foreach (int oi in map.nodeEdges[n])
            {
                var o = map.edges[oi]; if (oi == own || o.a == o.b || !CitySignals.ScOn(o, q)) continue; CityElevation.ProjectOn(o, q, out float s); if (!trims.Internal(oi) && (s < trims.atA[oi] || s > o.length - trims.atB[oi])) continue; y = o.YAt(s) + MtDyAt(map, trims, o, s, Vector2.Dot(q - o.PointAt(s), LineModel.SectionLeft(o, s))); return true;
            }
            if (own < 0 && PfOpenY(map, trims, q, out y)) return true;   // (MEDIANS-144) the asphalt in front of the median's nose: CityMeshes.PoleFoot.cs
            return false;
        }

        /// <summary>The curb returns' trims by the rule's own radii (none of an earlier pass), then the planned mouths.</summary>
        static bool[] MpTrims(CityMap map, Trims t) { mpR.Clear(); mpMeet.Clear(); mpNodes.Clear(); var medianX = JunctionTrims(map, t); MpPull(map, t, medianX); return medianX; }
        struct MpEnd { public CityMap.Edge e; public int node; public bool row; public MpArm m; public float old, s, need, meetL, meetR; public Vector2 p, u, l, r; public float ang; }
        /// <summary>After the curb returns' trims (JunctionTrims), before the short-edge rescale and the clusters: the planned arms' mouths come in. A junction's nodes are taken together (the
        /// same joins BuildJunctionClusters makes); each corner is where two neighbouring arms' edge lines meet, as FanCorners will draw it.</summary>
        static void MpPull(CityMap map, Trims t, bool[] medianX)
        {
            Mp = default; MpLog.Clear(); MpLoad(map); if (mpPlan == null) return; Mp.planArms = mpPlan.Count; int nn = map.nodes.Length;
            bool Row(CityMap.Edge e, int n, out MpArm m) { m = default; if (e.link || (t.BranchAt(e, n) >= 0 && !MpHalf(map, t, e, n))) return false; if (mpPlan.TryGetValue(e.index << 1 | (e.b == n ? 1 : 0), out m)) return true;
                // (one of a street's two halves is read: the other's mouth lies beside it)
                foreach (int oi in map.nodeEdges[n]) { var o = map.edges[oi]; if (!HalfArmsOn || oi == e.index || o.a == o.b || !(t.BranchAt(e, n) == oi || (t.BranchAt(o, n) == e.index && MpHalf(map, t, o, n))) || !mpPlan.TryGetValue(oi << 1 | (o.b == n ? 1 : 0), out m)) continue; m.left = m.right = Mathf.Max(m.left, m.right); return true; }
                return false; }
            bool Inner(CityMap.Edge e) => e.a != e.b && t.patch[e.a] && t.patch[e.b] && (e.length - t.atA[e.index] - t.atB[e.index] < 0.6f || medianX[e.index] || (mitreFanEdge != null && mitreFanEdge[e.index]));
            var parent = new int[nn]; for (int i = 0; i < nn; i++) parent[i] = i; int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            if (ClustersOn) foreach (var e in map.edges) if (Inner(e)) { int ra = Find(e.a), rb = Find(e.b); if (ra != rb) parent[Mathf.Max(ra, rb)] = Mathf.Min(ra, rb); }
            var groups = new SortedDictionary<int, List<int>>();
            for (int n = 0; n < nn; n++)
            {
                if (!t.patch[n]) continue; int r = Find(n); if (!groups.TryGetValue(r, out var g)) groups[r] = g = new List<int>(2); g.Add(n);
            }
            foreach (var g in groups.Values)
            {
                bool any = false, patched = false; foreach (int n in g) { patched |= CpPatched(map, n); foreach (int ei in map.nodeEdges[n]) any |= map.edges[ei].a != map.edges[ei].b && Row(map.edges[ei], n, out _); }
                if (!any) continue; if (patched) { Mp.patched++; continue; }   // (a surveyed patch has its own corners)
                float ext = 0f; foreach (int a in g) foreach (int b in g) ext = Mathf.Max(ext, Vector2.Distance(map.nodes[a], map.nodes[b]));
                if (g.Count > ClusterMaxNodes || ext > ClusterMaxExtentM) foreach (int n in g) MpGroup(map, t, medianX, new List<int> { n }, false, Row, Inner); else MpGroup(map, t, medianX, g, g.Count > 1, Row, Inner);
            }
            if (MpWatch != null) foreach (var l in MpLog) foreach (var w in MpWatch.Split(',')) if (l.StartsWith("n" + w + " ")) Debug.Log("[Mouths] " + l);
            Debug.Log($"[Mouths] {Mp.nodes} junctions without a surveyed patch: {Mp.moved} of {Mp.arms} planned arms moved in, {(Mp.moved > 0 ? Mp.metres / Mp.moved : 0):0.0} m on average; {Mp.corners} corners, {Mp.atMin} at the smallest radius, {Mp.forLanes} wider for the lanes that turn through; {Mp.patched} left to their patch");
        }
        /// <summary>Does the corner's arc (radius R, tangent to the two edge lines that meet at X) cut into a road that runs on inside the junction?</summary>
        static bool MpInLanes(CityMap map, List<CityMap.Edge> ins, Vector2 X, Vector2 uA, Vector2 uB, float phi, float R)
        {
            var C = X + (uA + uB).normalized * (R / Mathf.Sin(phi * 0.5f)); float T = R / Mathf.Tan(phi * 0.5f); Vector2 a = X + uA * T - C, b = X + uB * T - C;
            for (int i = 0; i <= 8; i++)
            {
                var d = Vector2.Lerp(a, b, i / 8f); if (d.sqrMagnitude < 1e-6f) continue; var q = C + d.normalized * R;
                foreach (var e in ins)
                {
                    CityElevation.ProjectOn(e, q, out float s); if (s < 0.3f || s > e.length - 0.3f) continue; var t = e.TangentAt(s); float lat = Vector2.Dot(q - e.PointAt(s), new Vector2(-t.y, t.x)); LineModel.Extents(e, s, out float em, out float ep);
                    if (lat < ep - 0.05f && lat > -em + 0.05f) return true;
                }
            }
            return false;
        }
        delegate bool MpRowOf(CityMap.Edge e, int n, out MpArm m);
        static void MpGroup(CityMap map, Trims t, bool[] medianX, List<int> g, bool joined, MpRowOf row, System.Func<CityMap.Edge, bool> inner)
        {
            var L = new List<MpEnd>(8); var c = Vector2.zero; foreach (int n in g) { c += map.nodes[n] / g.Count; if (CrossingNodeFlags != null && CrossingNodeFlags[n]) return; }
            foreach (int n in g)
                foreach (int ei in map.nodeEdges[n])
                {
                    var e = map.edges[ei]; if (MpWatch != null) MpLog.Add($"n{n} has e{ei} '{e.name}' {(e.a == n ? "out" : "in")} link {e.link} oneway {e.oneway} branch {t.BranchAt(e, n)} half {MpHalf(map, t, e, n)} inner {inner(e)} medianX {medianX[ei]} trim {t.TrimAt(e, n):0.0} len {e.length:0.0} row {row(e, n, out _)} joined {joined}"); if (e.a == e.b || (joined ? inner(e) : medianX[ei]) || (t.BranchAt(e, n) >= 0 && !MpHalf(map, t, e, n))) continue; var x = new MpEnd { e = e, node = n, old = t.TrimAt(e, n) }; x.row = row(e, n, out x.m);
                    // (the arm where its mouth is about to be: its direction and its edges there)
                    x.s = x.row ? Mathf.Clamp(Mathf.Max(x.m.left, x.m.right), Mathf.Min(2f, x.old), x.old) : x.old; float s = Mathf.Clamp(e.a == n ? x.s : e.length - x.s, 0f, e.length); x.p = e.PointAt(s); x.u = e.a == n ? e.TangentAt(s) : -e.TangentAt(s); var left = new Vector2(-x.u.y, x.u.x);
                    LineModel.Extents(e, s, out float em, out float ep); float eL = e.a == n ? ep : em, eR = e.a == n ? em : ep; x.l = x.p + left * eL; x.r = x.p - left * eR; x.need = MpClear(map, t, e, n, medianX); var d = x.p - c; x.ang = d.sqrMagnitude > 0.25f ? Mathf.Atan2(d.y, d.x) : Mathf.Atan2(x.u.y, x.u.x); L.Add(x);
                }
            var ins = new List<CityMap.Edge>(4); if (joined) foreach (int n in g) foreach (int ei in map.nodeEdges[n]) { var e = map.edges[ei]; if (e.a == n && e.a != e.b && inner(e)) ins.Add(e); }
            if (L.Count < 2) return; Mp.nodes++; foreach (int n in g) mpNodes.Add(n); L.Sort((x, y) => x.ang != y.ang ? x.ang.CompareTo(y.ang) : x.e.index.CompareTo(y.e.index)); float rMin = InsideI277(c) ? MpMinRUptown : MpMinR, minPhi = CurbMinPhiDeg * Mathf.Deg2Rad, maxPhi = CurbMaxPhiDeg * Mathf.Deg2Rad;
            for (int i = 0; i < L.Count; i++)
            {
                int j = (i + 1) % L.Count; var A = L[i]; var B = L[j]; if (!A.row && !B.row) continue; float den = A.u.x * B.u.y - A.u.y * B.u.x; if (Mathf.Abs(den) < 0.05f) continue;
                // A's left edge line and B's right one: how far back from either mouth they meet
                var ab = B.r - A.l; float dA = -(ab.x * B.u.y - ab.y * B.u.x) / den, dB = -(ab.x * A.u.y - ab.y * A.u.x) / den, sA = A.s - dA, sB = B.s - dB; if (MpWatch != null) MpLog.Add($"n{A.node} pair e{A.e.index} | e{B.e.index} (n{B.node}): den {den:0.00} dA {dA:0.0} dB {dB:0.0} sA {sA:0.0} sB {sB:0.0} turn {Mathf.Rad2Deg * Mathf.Repeat(Mathf.Atan2(B.u.y, B.u.x) - Mathf.Atan2(A.u.y, A.u.x), 2f * Mathf.PI):0} R0 {CurbRadiusAt(A.e, A.node, B.e, B.node, Mathf.Repeat(Mathf.Atan2(B.u.y, B.u.x) - Mathf.Atan2(A.u.y, A.u.x), 2f * Mathf.PI)):0.0}"); if (Mathf.Abs(dA) > 60f || Mathf.Abs(dB) > 60f) continue;
                float turn = Mathf.Repeat(Mathf.Atan2(B.u.y, B.u.x) - Mathf.Atan2(A.u.y, A.u.x), 2f * Mathf.PI); if (turn < minPhi || turn > maxPhi) continue;   // (the outside of a bend or a road going on: no corner)
                A.meetL = sA; B.meetR = sB; float R0 = CurbRadiusAt(A.e, A.node, B.e, B.node, turn), tanH = Mathf.Tan(turn * 0.5f), R = R0;
                if (R0 > 0f)
                {
                    if (R0 > MedianNoseR + 0.01f)
                    {
                        if (A.row) R = Mathf.Min(R, (A.m.left - 0.15f - sA) * tanH); if (B.row) R = Mathf.Min(R, (B.m.right - 0.15f - sB) * tanH); float lo = Mathf.Min(rMin, R0); if (R < lo) { R = lo; Mp.atMin++; }
                        // (a road that turns through the junction keeps its lanes: the corner's arc stays outside them)
                        if (joined) { var X = A.l - A.u * dA; float r = R; while (r < R0 && MpInLanes(map, ins, X, A.u, B.u, turn, r)) r += 0.5f; if (r > R) { R = Mathf.Min(r, R0); Mp.forLanes++; } }
                        Mp.corners++; mpR[MpPair(MpKey(A.e.index, A.e.b == A.node), MpKey(B.e.index, B.e.b == B.node))] = R;
                    }
                    float T = Mathf.Min(R / tanH, CurbMaxTangentM); A.need = Mathf.Max(A.need, sA + T + 0.15f); B.need = Mathf.Max(B.need, sB + T + 0.15f);
                }
                L[i] = A; L[j] = B;
            }
            // (the two halves of one street keep one mouth: the second is cut against the first)
            for (int i = 0; i < L.Count; i++) { var x = L[i]; if (!MpHalf(map, t, x.e, x.node)) continue; int h = t.BranchAt(x.e, x.node); for (int j = 0; j < L.Count; j++) { var y = L[j]; if (y.e.index != h || y.node != x.node) continue; x.need = y.need = Mathf.Max(x.row ? Mathf.Max(x.need, Mathf.Min(x.s, x.old)) : x.old, y.row ? Mathf.Max(y.need, Mathf.Min(y.s, y.old)) : y.old); L[i] = x; L[j] = y; } }
            foreach (var z in L)
            {
                var x = z; if (!x.row) continue; x.need = Mathf.Max(x.need, Mathf.Min(x.s, x.old)); Mp.arms++; mpMeet[MpKey(x.e.index, x.e.b == x.node)] = new Vector2(x.meetL, x.meetR); if (x.need >= x.old - 0.05f) { if (MpWatch != null) MpLog.Add($"n{x.node} e{x.e.index} '{x.e.name}' {x.old:0.0} stays, needs {x.need:0.0} (plan {x.m.left:0.0} | {x.m.right:0.0} src {x.m.src}, edge lines meet at {x.meetL:0.0} | {x.meetR:0.0})"); continue; }
                if (MpLog.Count < 4000) MpLog.Add($"n{x.node} e{x.e.index} '{x.e.name}' {x.old:0.0} -> {x.need:0.0} (plan {x.m.left:0.0} | {x.m.right:0.0} src {x.m.src}, edge lines meet at {x.meetL:0.0} | {x.meetR:0.0})");
                Mp.moved++; Mp.metres += x.old - x.need; if (x.e.a == x.node) t.atA[x.e.index] = x.need; else t.atB[x.e.index] = x.need;
            }
        }
        /// <summary>How far out an arm's own ribbon is clear of every other arm's (the fan's own rule, this arm and the sides that face each other).</summary>
        static float MpClear(CityMap map, Trims t, CityMap.Edge e, int n, bool[] medianX)
        {
            float need = 0.6f; var di = ArmChordDir(map, e, n);
            foreach (int oi in map.nodeEdges[n])
            {
                var o = map.edges[oi]; if (o == e || o.a == o.b || t.BranchAt(o, n) == e.index || t.BranchAt(e, n) == oi) continue; var dj = ArmChordDir(map, o, n); float d = Vector2.Dot(di, dj); if (d < ThroughCos) continue;
                float sin = Mathf.Max(0.5f, Mathf.Sqrt(Mathf.Max(0f, 1f - d * d))), cr = di.x * dj.y - di.y * dj.x, exI = ArmExt(e, n, cr > 0f), exJ = ArmExt(o, n, cr < 0f); need = Mathf.Max(need, d >= 0f ? (exJ + exI * d + 0.6f) / sin : Mathf.Max(0.6f, (exJ + exI * d) / sin + 0.3f));
            }
            return need;
        }
    }
}
