using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  CROSSWALKS FROM KERB TO KERB (MEDIANS-1222, PSX_CITY_CROSSPLAN=1, baked). The rule laid a crosswalk per carriageway, each at its own
    //  mouth: of the 1,062 divided arms at signals that had one, 270 had it over one half of the road only and 739 as two pieces out of line
    //  (6 m in the middle case). Here a divided road's two halves are ONE arm: one straight line of bars over both and over the gap between
    //  them, behind the farther mouth, slanted as far as the two mouths ask (at most 31 degrees); the stop bars and the island's nose follow
    //  it. Never a crosswalk over one half.
    //  Resources/charlotte_crosswalks.bytes ("CWPL" v1, from overhead photos; gitignored and staged like the lane plan) says per arm: no
    //  crosswalk there, or one and where it lies. An arm the plan does not know keeps the rule's answer (does a walk lead to it).
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool CrossPlanOn = System.Environment.GetEnvironmentVariable("PSX_CITY_CROSSPLAN") == "1";
        internal static float CpDistTo(CityMap.Edge H, Vector2 p) => DistTo(H, p);
        static HashSet<int> cpPatched; static object cpPatchedOf;
        /// <summary>Is this node's junction drawn as one surveyed patch? There the paint of an arm lies wherever its marks are, also nearer than its mouth.</summary>
        internal static bool CpPatched(CityMap map, int n)
        {
            if (!SurveyPatchOn) return false; SpPlanEnsure(map); if (spPlan == null) return false;
            if (cpPatched == null || cpPatchedOf != (object)spPlan) { cpPatchedOf = spPlan; cpPatched = new HashSet<int>(); foreach (var b in spPlan.Values) if (!SpPlanExclude.Contains(b.ownerNode)) foreach (int m in b.nodes) cpPatched.Add(m); }
            return cpPatched.Contains(n);
        }
    }

    public static partial class CitySignals
    {
        const float CpMaxK = 0.6f, CpMaxOutM = 16f;
        struct CpPlan { public byte state; public float d0, depth, k; }
        static Dictionary<int, CpPlan> cpPlan; static bool cpTried;
        struct CpWalk { public bool has; public float d0, depth, k; public int twin; }           // d0: metres out from the node at the arm's own line; k: metres out per metre to the right of the way out
        static readonly Dictionary<long, CpWalk> cpOv = new Dictionary<long, CpWalk>();
        struct CpArm { public CityMap.Edge e; public int node; public bool atA, arrives, today, narrow; public float mouth, room, el, er; public Vector2 P, u, r; public long key; }
        public struct CpTally { public int arms, pairs, pairsWalk, pairsNoRoom, pairsNew, planNone, planMarked, planFar, noWalk, gaps, gapTrack, over, stubs; }
        public static CpTally Cp; public static readonly List<string> CpLog = new List<string>();

        static void CpLoad(CityMap map)
        {
            if (cpTried) return; cpTried = true; cpPlan = null; var ta = Resources.Load<TextAsset>("charlotte_crosswalks"); if (ta == null) { Debug.LogWarning("[Crosswalks] Resources/charlotte_crosswalks.bytes missing (tools/county-pavement.ps1 -CrosswalkPlan): the rule's own answer everywhere"); return; }
            try
            {
                using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(ta.bytes)))
                {
                    if (new string(r.ReadChars(4)) != "CWPL" || r.ReadInt32() != 1) throw new System.Exception("not CWPL v1"); int ne = r.ReadInt32(), n = r.ReadInt32(); if (ne != map.edges.Length) throw new System.Exception($"{ne} edges, the map has {map.edges.Length}");
                    var d = new Dictionary<int, CpPlan>(n); for (int i = 0; i < n; i++) { int key = r.ReadInt32(); d[key] = new CpPlan { state = r.ReadByte(), d0 = r.ReadInt16() * 0.01f, depth = r.ReadByte() * 0.1f, k = r.ReadSByte() * 0.01f }; }
                    cpPlan = d; Debug.Log($"[Crosswalks] plan loaded: {n} arms");
                }
            }
            catch (System.Exception ex) { Debug.LogWarning("[Crosswalks] charlotte_crosswalks.bytes not used: " + ex.Message); cpPlan = null; }
        }
        /// <summary>The stop lines that stand farther out than an arm's own line without a crosswalk (at the map's own tag): metres back from the mouth, by (edge << 1 | end b).</summary>
        static readonly Dictionary<long, float> cpBar = new Dictionary<long, float>();
        /// <summary>Short pieces of road between a junction and the joint its arm's crosswalk stands behind: inside the junction, no marks on them.</summary>
        static readonly HashSet<int> cpInside = new HashSet<int>();
        public static bool CpStub(int edge) => CityMeshes.CrossPlanOn && cpInside.Contains(edge);
        /// <summary>The signalised junction every node of an OSM signal belongs to (its first node).</summary>
        static readonly Dictionary<int, int> cpSig = new Dictionary<int, int>();
        /// <summary>A piece of road between two nodes of one signalised junction (up to 40 m): the stop bar stands before it, so no arrow or word belongs on it.</summary>
        public static bool CpInside(CityMap.Edge e) => CityMeshes.CrossPlanOn && e.length < 40f && cpSig.TryGetValue(e.a, out int ja) && cpSig.TryGetValue(e.b, out int jb) && ja == jb;
        static float CpBarBack(CityMeshes.Trims trims, CityMap.Edge e, int node) => cpBar.TryGetValue(((long)e.index << 1) | (e.b == node ? 1L : 0L), out float b) && b > StopBackM + 0.5f ? b : 0f;
        /// <summary>Has the photo a crosswalk on the road behind joint o, at that joint (the plan's record of the other road there)?</summary>
        static bool CpBehind(CityMap map, CityMap.Edge e, int o)
        {
            CpLoad(map); if (cpPlan == null || e.tunnel || e.link || e.cls >= 5) return false;
            foreach (int oi in map.nodeEdges[o]) { var f = map.edges[oi]; if (oi != e.index && f.a != f.b && cpPlan.TryGetValue(oi << 1 | (f.a == o ? 0 : 1), out var q) && q.state == 2) return true; }
            return false;
        }
        static Vector2 CpAt(CpArm a, float d) => a.e.PointAt(Mathf.Clamp(a.atA ? d : a.e.length - d, 0f, a.e.length));

        /// <summary>One junction's crosswalks, arm by arm, a divided road's halves together (into cpOv; read by BuildCluster).</summary>
        static void CpDecide(CityMap map, CityMeshes.Trims trims, List<int> ns, int[] inCluster, int root, bool warrant, int tier, bool walks)
        {
            CpLoad(map); cpOv.Clear(); var L = new List<CpArm>();
            foreach (int n in ns)
                foreach (int ei in map.nodeEdges[n])
                {
                    var e = map.edges[ei]; if (e.a == e.b) continue; bool atA = e.a == n; if (inCluster[atA ? e.b : e.a] == root) continue;
                    float m = trims.TrimAt(e, n), m0 = atA ? m : e.length - m, dir = atA ? 1f : -1f, cwN = m0 + dir * CrossInsetM, cwF = m0 + dir * (CrossInsetM + CrossWideM);
                    bool armOk = DotArmWalks(map, e, n, cwN, cwF) || (!warrant && tier == CityTier.T1 && !DotArmLostWalk(map, e, cwN, cwF));
                    var a = new CpArm { e = e, node = n, atA = atA, arrives = !e.oneway || !atA, mouth = m, key = ((long)ei << 1) | (atA ? 0L : 1L) };
                    a.today = walks && armOk && CrosswalkFits(map, trims, e, n); a.narrow = walks && armOk && !a.today && DotNarrowFits(map, trims, e, n);
                    if (e.tunnel || e.link || e.cls >= 5 || e.length < 6f || trims.Internal(ei)) continue;                    // (a ramp, a freeway: the rule's answer stands, none)
                    // where the arm has no mouth of its own (clipped onto a host, or its half ends on the crossing road): the first place clear of every other road here
                    if (trims.BranchAt(e, n) >= 0 || !trims.patch[n] || m < 0.5f) a.mouth = m = CpClear(map, ns, a, m);
                    if (m < 0f) continue;
                    float s3 = Mathf.Clamp(atA ? m + 3f : e.length - m - 3f, 0f, e.length); LineModel.Extents(e, s3, out float em, out float ep); a.el = atA ? ep : em; a.er = atA ? em : ep;
                    a.P = CpAt(a, m); a.u = e.TangentAt(s3) * dir; a.r = new Vector2(a.u.y, -a.u.x); a.room = e.length - (atA ? trims.atB[ei] : trims.atA[ei]); L.Add(a);
                }
            var used = new bool[L.Count];
            for (int i = 0; i < L.Count; i++)
            {
                if (used[i]) continue; var a = L[i]; used[i] = true; Cp.arms++; int tw = -1; float side = 45f;
                if (a.e.oneway && !string.IsNullOrEmpty(a.e.name))
                    for (int k = 0; k < L.Count; k++)
                    {
                        var b = L[k]; if (used[k] || !b.e.oneway || b.arrives == a.arrives || b.e.name != a.e.name || Vector2.Dot(a.u, b.u) < 0.85f) continue;
                        var d = b.P - a.P; float x = Mathf.Abs(Vector2.Dot(d, a.r)); if (Mathf.Abs(Vector2.Dot(d, a.u)) > 45f || x > side) continue; side = x; tw = k;
                    }
                if (tw >= 0)
                {
                    // one half's mouth stands far behind the other's where a slip or a side road opens on it: on a patch the line runs over that mouth, where the half's own middle and inner side are clear
                    used[tw] = true; var b = L[tw]; CpIn1(map, ns, ref a, b.P); CpIn1(map, ns, ref b, a.P); CpLine(map, new[] { a, b }, warrant);
                }
                else CpLine(map, new[] { a }, warrant);
            }
        }
        static void CpIn1(CityMap map, List<int> ns, ref CpArm a, Vector2 twin)
        {
            if (!CityMeshes.CpPatched(map, a.node)) return; float half = Vector2.Dot(twin - a.P, a.r) > 0f ? a.er : -a.el, m = a.mouth;
            for (float d = m - 0.5f; d >= 3f; d -= 0.5f)
            {
                float s = a.atA ? d : a.e.length - d; var p = a.e.PointAt(s); var t = a.e.TangentAt(s); if (!a.atA) t = -t; var r = new Vector2(t.y, -t.x); bool ok = true;
                foreach (int n in ns)
                {
                    foreach (int oi in map.nodeEdges[n])
                    {
                        var o = map.edges[oi]; if (o.index == a.e.index || o.a == o.b || (o.name == a.e.name && !string.IsNullOrEmpty(o.name) && Mathf.Abs(Vector2.Dot(o.TangentAt(o.a == n ? 0f : o.length), t)) > 0.8f)) continue;
                        if (CityMeshes.CpDistTo(o, p) < o.HalfMax + 0.6f || CityMeshes.CpDistTo(o, p + r * half) < o.HalfMax + 0.6f) { ok = false; break; }
                    }
                    if (!ok) break;
                }
                if (!ok) break; m = d;
            }
            if (a.mouth - m < 4f) return; Cp.over++; a.mouth = m; a.P = CpAt(a, m);
        }
        /// <summary>How far out an arm without a mouth of its own is clear of every other road at the junction (-1: nowhere within 25 m).</summary>
        static float CpClear(CityMap map, List<int> ns, CpArm a, float from)
        {
            float half = a.e.HalfMax;
            for (float d = Mathf.Max(from, 0.5f); d <= 25f && d < a.e.length - 4f; d += 0.5f)
            {
                float s = a.atA ? d : a.e.length - d; var p = a.e.PointAt(s); var t = a.e.TangentAt(s); var r = new Vector2(t.y, -t.x); bool ok = true;
                foreach (int n in ns)
                {
                    foreach (int oi in map.nodeEdges[n])
                    {
                        var o = map.edges[oi]; if (o.index == a.e.index || o.a == o.b || (o.name == a.e.name && !string.IsNullOrEmpty(o.name) && Mathf.Abs(Vector2.Dot(o.TangentAt(o.a == n ? 0f : o.length), t)) > 0.8f)) continue;
                        if (CityMeshes.CpDistTo(o, p) < o.HalfMax + 0.3f || CityMeshes.CpDistTo(o, p + r * half) < o.HalfMax + 0.3f || CityMeshes.CpDistTo(o, p - r * half) < o.HalfMax + 0.3f) { ok = false; break; }
                    }
                    if (!ok) break;
                }
                if (ok) return d;
            }
            return -1f;
        }
        /// <summary>One arm's crosswalk: a straight line over every half of it, out of every mouth, or none.</summary>
        static void CpLine(CityMap map, CpArm[] H, bool warrant)
        {
            bool pair = H.Length == 2, today = false, any = false; foreach (var h in H) { today |= h.today; any |= h.today || h.narrow; } if (pair) Cp.pairs++;
            CpPlan pl = default; int from = -1; if (cpPlan != null && !warrant) for (int i = 0; i < H.Length; i++) if (cpPlan.TryGetValue((int)H[i].key, out var q) && q.state != 0 && (from < 0 || q.state > pl.state)) { pl = q; from = i; }
            if (from >= 0 && pl.state == 1) { Cp.planNone++; CpPut(H, false, 0f, default, default, 0f, 0f); return; }
            if (!any && from >= 0) Cp.noWalk++;   // (painted there in the photo: it is laid, walk or no walk)
            if (!any && from < 0) { CpPut(H, false, 0f, default, default, 0f, 0f); return; }
            // the frame: along the road out of the junction, across to the right; the mouths' four corners in it
            var u = H[0].u; if (pair) u = (H[0].u + H[1].u).normalized; var r = new Vector2(u.y, -u.x); var O = H[0].P; var ct = new List<Vector2>(4); foreach (var h in H) { ct.Add(CpIn(h.P - h.r * h.el - O, u, r)); ct.Add(CpIn(h.P + h.r * h.er - O, u, r)); }
            float bestK = 0f, bestC = 0f, best = float.MaxValue; bool two = false, photo = from >= 0 && pl.state == 2;
            if (photo)
            {
                // both halves read off the photo: the line through their two places
                if (pair && cpPlan.TryGetValue((int)H[1 - from].key, out var p2) && p2.state == 2)
                {
                    Vector2 M(CpArm h, CpPlan q) { float d = q.d0 + 0.5f * q.depth, x = 0.5f * (h.er - h.el); return CpIn(CpAt(h, d) + h.r * x + h.u * (q.k * x) - O, u, r); }
                    var a = M(H[from], pl); var b = M(H[1 - from], p2); float dx = b.x - a.x; if (Mathf.Abs(dx) > 4f && Mathf.Abs((b.y - a.y) / dx) < 0.8f) { float k2 = (b.y - a.y) / dx, c2 = a.y - k2 * a.x - 0.5f * pl.depth; two = true; bestK = k2; bestC = c2; }
                }
                var hf = H[from]; var w = (hf.r + hf.u * Mathf.Clamp(pl.k, -0.8f, 0.8f)).normalized; float k = Vector2.Dot(w, u) / Mathf.Max(0.3f, Vector2.Dot(w, r)); var p = CpIn(CpAt(hf, pl.d0) - O, u, r); float c = p.y - k * p.x, need = float.MinValue; if (two) { k = bestK; c = bestC; } foreach (var q in ct) need = Mathf.Max(need, q.y - k * q.x + CrossInsetM);
                if (c > need + CpMaxOutM) { Cp.planFar++; photo = false; } else { bool ground = true; foreach (var h in H) ground &= CityMeshes.CpPatched(map, h.node); bestK = k; bestC = Mathf.Max(c, ground ? need - 4f : need); Cp.planMarked++; }   // (a surveyed junction has the photo's own corners: the line may lie nearer than the rule's mouth)
            }
            if (!photo)
                for (int s = -12; s <= 12; s++)
                {
                    float k = s * CpMaxK / 12f, c = float.MinValue; if (!pair && s != 0) continue; foreach (var q in ct) c = Mathf.Max(c, q.y - k * q.x + CrossInsetM); float far = 1.5f * Mathf.Abs(k); foreach (var q in ct) far += (c + k * q.x - q.y) / ct.Count;
                    if (far < best) { best = far; bestK = k; bestC = c; }
                }
            // room on every half: the bars, and where traffic arrives the stop bar behind them; the 6 ft crosswalk where the 10 ft one has none
            float want = photo ? Mathf.Clamp(pl.depth, 2.4f, 4f) : CrossWideM;
            foreach (float depth in new[] { want, DotNarrowWideM })
            {
                bool fits = true; foreach (var h in H) { CpOn(h, O, u, r, bestK, bestC, out float d0, out float kh); float x = Mathf.Abs(kh) * Mathf.Max(h.el, h.er), end = d0 + x + depth + (h.arrives ? StopBackM + BarM + 0.2f : 0.5f); if (d0 < 0f || end > h.room) fits = false; }
                if (!fits) continue; if (pair) { Cp.pairsWalk++; if (!(H[0].today || H[0].narrow) || !(H[1].today || H[1].narrow)) Cp.pairsNew++; }
                CpPut(H, true, depth, O, u, bestK, bestC); return;
            }
            if (pair) { Cp.pairsNoRoom++; if (CpLog.Count < 400) CpLog.Add($"no room: {H[0].e.name} e{H[0].e.index}/e{H[1].e.index} n{H[0].node} ({H[0].P.x:0},{H[0].P.y:0}) ribbons {H[0].room - H[0].mouth:0.0} and {H[1].room - H[1].mouth:0.0} m"); }
            CpPut(H, false, 0f, default, default, 0f, 0f);
        }
        static Vector2 CpIn(Vector2 d, Vector2 u, Vector2 r) => new Vector2(Vector2.Dot(d, r), Vector2.Dot(d, u));
        /// <summary>Where the line crosses one half: metres out from its node at its own line, and the slant in its own frame.</summary>
        static void CpOn(CpArm h, Vector2 O, Vector2 u, Vector2 r, float k, float c, out float d0, out float kh)
        {
            d0 = h.mouth; for (int it = 0; it < 6; it++) { var p = CpIn(CpAt(h, d0) - O, u, r); d0 += (c + k * p.x - p.y) / Mathf.Max(0.4f, Vector2.Dot(h.u, u) - k * Vector2.Dot(h.u, r)); }
            var w = (r + u * k).normalized; kh = Vector2.Dot(w, h.u) / Mathf.Max(0.3f, Vector2.Dot(w, h.r)); if (float.IsNaN(d0)) d0 = -1f;
        }
        static void CpPut(CpArm[] H, bool has, float depth, Vector2 O, Vector2 u, float k, float c)
        {
            var r = new Vector2(u.y, -u.x); for (int i = 0; i < H.Length; i++) { var w = new CpWalk { has = has, depth = depth, twin = has && H.Length == 2 ? (int)H[1 - i].key : -1 }; if (has) CpOn(H[i], O, u, r, k, c, out w.d0, out w.k); cpOv[H[i].key] = w; }
        }

        /// <summary>The bars over the gap between a divided road's halves, in line with theirs (none where a track runs in the gap: its crossing is the rail's).</summary>
        static void CpGapPaint(CityMap map, Junction j)
        {
            if (!CityMeshes.CrossPlanOn || crosswalks == null) return; const float bar = 0.6f, gap = 0.6f;
            foreach (var cw in crosswalks)
            {
                if (cw.junction != j.id || cw.twin < 0 || (cw.twin >> 1) < cw.edge || !crosswalkAt.TryGetValue(cw.twin, out int ti)) continue; var tw = crosswalks[ti]; var e = map.edges[cw.edge]; var f = map.edges[tw.edge];
                Vector3 E(CityMap.Edge g, Crosswalk c, float s0, Vector2 to)
                {
                    var p = g.PointAt(s0); var t = g.TangentAt(s0); var left = new Vector2(-t.y, t.x); LineModel.Extents(g, s0, out float em, out float ep); float lat = Vector2.Dot(to - p, left) > 0f ? ep : -em; var q = p + left * lat + t * (c.k * lat); return new Vector3(q.x, g.YAt(Mathf.Clamp(s0 + c.k * lat, 0f, g.length)) + 0.03f, q.y);
                }
                Vector3 a0 = E(e, cw, cw.sNear, f.PointAt(tw.sNear)), b0 = E(f, tw, tw.sNear, e.PointAt(cw.sNear)), a1 = E(e, cw, cw.sFar, f.PointAt(tw.sFar)), b1 = E(f, tw, tw.sFar, e.PointAt(cw.sFar)); float G = new Vector2(b0.x - a0.x, b0.z - a0.z).magnitude;
                if (G < 0.9f || Vector2.Dot(new Vector2(b0.x - a0.x, b0.z - a0.z), f.PointAt(tw.sNear) - e.PointAt(cw.sNear)) < 0f) continue;
                var lo = new Vector2(Mathf.Min(a0.x, b0.x), Mathf.Min(a0.z, b0.z)) - Vector2.one * 2f; var hi = new Vector2(Mathf.Max(a0.x, b0.x), Mathf.Max(a0.z, b0.z)) + Vector2.one * 2f; cpTracks.Clear(); CityRail.TracksNear(lo, hi, cpTracks); if (cpTracks.Count > 0) { Cp.gapTrack++; continue; }
                int nB = Mathf.Max(1, Mathf.FloorToInt((G - 0.3f) / (bar + gap))); float start = 0.5f * (G - (nB * bar + (nB - 1) * gap)), depth = (new Vector2(a1.x - a0.x, a1.z - a0.z)).magnitude; Cp.gaps++;
                for (int i = 0; i < nB; i++)
                {
                    float x0 = (start + i * (bar + gap)) / G, x1 = (start + i * (bar + gap) + bar) / G; int i0 = vs.Count; vs.Add(Vector3.Lerp(a0, b0, x0)); vs.Add(Vector3.Lerp(a0, b0, x1)); vs.Add(Vector3.Lerp(a1, b1, x1)); vs.Add(Vector3.Lerp(a1, b1, x0));
                    for (int k = 0; k < 4; k++) { ns.Add(Vector3.up); cols.Add(CellPaint); wire.Add(Vector2.zero); } uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(bar, 0f)); uvs.Add(new Vector2(bar, depth)); uvs.Add(new Vector2(0f, depth));
                    if (Vector3.Dot(Vector3.Cross(vs[i0 + 1] - vs[i0], vs[i0 + 2] - vs[i0]), Vector3.up) > 0f) { tris.Add(i0); tris.Add(i0 + 1); tris.Add(i0 + 2); tris.Add(i0); tris.Add(i0 + 2); tris.Add(i0 + 3); }
                    else { tris.Add(i0); tris.Add(i0 + 2); tris.Add(i0 + 1); tris.Add(i0); tris.Add(i0 + 3); tris.Add(i0 + 2); }
                }
            }
        }
        static readonly List<(Vector2 a, Vector2 b)> cpTracks = new List<(Vector2 a, Vector2 b)>();
        /// <summary>How far to either side of the arm's line a slanted crosswalk's far edge reaches out beyond its middle.</summary>
        static float CpLean(CityMap map, Crosswalk c) { if (c.k == 0f) return 0f; LineModel.Extents(map.edges[c.edge], c.sNear, out float em, out float ep); return Mathf.Abs(c.k) * Mathf.Max(em, ep); }
        /// <summary>The far side of the arm's crosswalk and 0.6 m, metres out from the node (0: none there).</summary>
        public static float CpFar(CityMap.Edge e, int node)
        {
            if (crosswalkAt == null || mapFor == null || !crosswalkAt.TryGetValue(((long)e.index << 1) | (e.b == node ? 1L : 0L), out int ci) || ci >= crosswalks.Count) return 0f;
            var c = crosswalks[ci]; return (e.a == node ? c.sFar : e.length - c.sFar) + CpLean(mapFor, c) + 0.6f;
        }
        /// <summary>From the stop bar's middle back to the first arrow or word (the photographs: 3 to 8 m; before: 1.75).</summary>
        public static float CpMarkBack => CityMeshes.CrossPlanOn ? 3.5f : 1.75f;
        /// <summary>Does an arm of a signalised junction begin at this plain joint (the junction's arrows stand on it, not on the short piece inside)?</summary>
        public static bool CpArmAtJoint(CityMap map, CityMap.Edge e, int node) => CityMeshes.CrossPlanOn && cpSig.TryGetValue(node, out int j) && !(cpSig.TryGetValue(e.a == node ? e.b : e.a, out int o) && o == j) && map.nodeEdges[node].Count < 3;
        public static bool CpHasWalk(CityMap.Edge e, int node) => crosswalkAt != null && crosswalkAt.ContainsKey(((long)e.index << 1) | (e.b == node ? 1L : 0L));
        /// <summary>The tools: is this vertex of the junction furniture paint on the road?</summary>
        public static bool IsPaint(Color32 c) => c.r == CellPaint.r && c.g == CellPaint.g && c.b == CellPaint.b;
        public static float CpLeanOf(CityMap map, Crosswalk c) => CpLean(map, c);
        public static string CpReport() => $"[Crosswalks] kerb to kerb: {Cp.arms} arms, {Cp.pairs} divided; one line over both halves on {Cp.pairsWalk} ({Cp.pairsNew} of them had it over one half or could not), no room on {Cp.pairsNoRoom}; photo says none {Cp.planNone}, marked {Cp.planMarked} (too far out {Cp.planFar}, without a walk of ours {Cp.noWalk}); gaps painted {Cp.gaps}, with a track in the gap {Cp.gapTrack}; laid over a side road's mouth {Cp.over}; short pieces of road taken into the junction, the crosswalk stands behind them {Cp.stubs}";
    }
}
