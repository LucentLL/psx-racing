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
        public static bool CrossPlanOn = System.Environment.GetEnvironmentVariable("PSX_CITY_CROSSPLAN") != "0";
        internal static float CpDistTo(CityMap.Edge H, Vector2 p) => DistTo(H, p);
        static HashSet<int> cpPatched; static object cpPatchedOf;
        /// <summary>(GROUND 12-30; Ken Hoffman Drive at North Tryon, a crossing that is in the outline file and not in the older patch plan: its crosswalks were gone and its stop bar stood 80 ft back) A crossing on its surveyed outline
        /// is one surveyed surface like a patched one. PSX_CITY_OLPATCHED=1 (with PSX_CITY_OUTLINE145=1).</summary>
        public static readonly bool OlPatchedOn = System.Environment.GetEnvironmentVariable("PSX_CITY_OLPATCHED") != "0"; static bool cpPatchedOl;
        /// <summary>Is this node's junction drawn as one surveyed patch? There the paint of an arm lies wherever its marks are, also nearer than its mouth.</summary>
        internal static bool CpPatched(CityMap map, int n)
        {
            if (!SurveyPatchOn) return false; SpPlanEnsure(map); if (spPlan == null) return SpNodeListed(map, n);
            if (cpPatched == null || cpPatchedOf != (object)spPlan) { cpPatchedOf = spPlan; cpPatchedOl = false; cpPatched = new HashSet<int>(); foreach (var b in spPlan.Values) if (!SpPlanExclude.Contains(b.ownerNode)) foreach (int m in b.nodes) cpPatched.Add(m); }
            if (cpPatchedOl != OlPatchedOn) { cpPatchedOl = OlPatchedOn; if (OlPatchedOn && OlLoad(map) is List<OlRec> ol) foreach (var x in ol) foreach (int m in x.b.nodes) if (CityParts.Here(map.nodes[m])) cpPatched.Add(m); }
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
        struct CpArm { public CityMap.Edge e; public int node; public bool atA, arrives, today, narrow; public float mouth, room, el, er, cl, cr, cm; public Vector2 P, u, r; public long key; }
        public struct CpTally { public int arms, pairs, pairsWalk, pairsNoRoom, pairsNew, planNone, planMarked, planFar, noWalk, gaps, gapTrack, over, stubs, fanWalks, fanBars, photoBars, merges, inner, between, kept, photoMoved, pairsAlone; }
        public static CpTally Cp; public static readonly List<string> CpLog = new List<string>();

        static void CpLoad(CityMap map)
        {
            if (cpTried) return; cpTried = true; cpPlan = null; cpReal = null; var ta = Resources.Load<TextAsset>("charlotte_crosswalks"); if (ta == null) { Debug.LogWarning("[Crosswalks] Resources/charlotte_crosswalks.bytes missing (tools/county-pavement.ps1 -CrosswalkPlan): the rule's own answer everywhere"); return; }
            try
            {
                using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(ta.bytes)))
                {
                    if (new string(r.ReadChars(4)) != "CWPL" || r.ReadInt32() != 1) throw new System.Exception("not CWPL v1"); int ne = r.ReadInt32(), n = r.ReadInt32(); if (ne != map.edges.Length) throw new System.Exception($"{ne} edges, the map has {map.edges.Length}");
                    var d = new Dictionary<int, CpPlan>(n); for (int i = 0; i < n; i++) { int key = r.ReadInt32(); d[key] = new CpPlan { state = r.ReadByte(), d0 = r.ReadInt16() * 0.01f, depth = r.ReadByte() * 0.1f, k = r.ReadSByte() * 0.01f }; }
                    cpPlan = d; if (ScBlind) { cpReal = new Dictionary<int, CpPlan>(d); var gone = new List<int>(); foreach (var kv in d) if (kv.Value.state == 1 || kv.Value.state == 2) gone.Add(kv.Key); foreach (int g in gone) d.Remove(g); } Debug.Log($"[Crosswalks] plan loaded: {n} arms");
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
        public static bool CpInside(CityMap.Edge e) => CityMeshes.CrossPlanOn && e.length < 40f && !scCarry.Contains(e.index) && cpSig.TryGetValue(e.a, out int ja) && cpSig.TryGetValue(e.b, out int jb) && ja == jb;
        static float CpBarBack(CityMeshes.Trims trims, CityMap.Edge e, int node) => cpBar.TryGetValue(((long)e.index << 1) | (e.b == node ? 1L : 0L), out float b) && b > StopBackM + 0.5f ? b : 0f;
        /// <summary>Has the photo a crosswalk on the road behind joint o, at that joint (the plan's record of the other road there)?</summary>
        static bool CpBehind(CityMap map, CityMap.Edge e, int o)
        {
            CpLoad(map); if (cpPlan == null || e.tunnel || e.link || e.cls >= 5) return false;
            foreach (int oi in map.nodeEdges[o]) { var f = map.edges[oi]; if (oi != e.index && f.a != f.b && cpPlan.TryGetValue(oi << 1 | (f.a == o ? 0 : 1), out var q) && q.state == 2) return true; }
            return false;
        }
        /// <summary>(MEDIANS, 12-29) A signal whose side street the map does not have counts as one in the middle of a block and took its crosswalk where the walks allow, not where the photo has it (Eastway Drive, n11506: none at all).
        /// On a road with its lanes from the photo (rows of kind 31) the photo's crosswalk counts there too.</summary>
        static bool CpMidSeen(CityMap map, List<int> ns)
        {
            CpLoad(map); if (cpPlan == null) return false;
            foreach (int n in ns) foreach (int ei in map.nodeEdges[n]) { var e = map.edges[ei]; if (e.a != e.b && LineModel.LrHas(e) && cpPlan.TryGetValue(ei << 1 | (e.a == n ? 0 : 1), out var q) && q.state == 2) return true; }
            return false;
        }
        static Vector2 CpAt(CpArm a, float d) => a.e.PointAt(Mathf.Clamp(a.atA ? d : a.e.length - d, 0f, a.e.length));

        /// <summary>A street that leaves a signal and comes back to it a block later (a shopping centre's drive, Shopping Center Drive at University City Boulevard): both its ends are arms.</summary>
        static bool CpLoop(CityMap.Edge e) => CityMeshes.CrossPlanOn && CityMeshes.MouthPlanOn && e.length >= 60f && e.oneway;
        /// <summary>One junction's crosswalks, arm by arm, a divided road's halves together (into cpOv; read by BuildCluster).</summary>
        static void CpDecide(CityMap map, CityMeshes.Trims trims, List<int> ns, int[] inCluster, int root, bool warrant, int tier, bool walks)
        {
            CpLoad(map); cpOv.Clear(); cpIn.Clear(); cpOut.Clear(); var L = new List<CpArm>();
            foreach (int n in ns)
                foreach (int ei in map.nodeEdges[n])
                {
                    var e = map.edges[ei]; if (e.a == e.b) continue; bool atA = e.a == n; if (inCluster[atA ? e.b : e.a] == root && !CpLoop(e)) continue;
                    float m = trims.TrimAt(e, n), m0 = atA ? m : e.length - m, dir = atA ? 1f : -1f, cwN = m0 + dir * CrossInsetM, cwF = m0 + dir * (CrossInsetM + CrossWideM);
                    bool armOk = DotArmWalks(map, e, n, cwN, cwF) || (!warrant && tier == CityTier.T1 && !DotArmLostWalk(map, e, cwN, cwF));
                    var a = new CpArm { e = e, node = n, atA = atA, arrives = !e.oneway || !atA, mouth = m, key = ((long)ei << 1) | (atA ? 0L : 1L) };
                    a.today = walks && armOk && !CpLoop(e) && CrosswalkFits(map, trims, e, n); a.narrow = walks && armOk && !a.today && !CpLoop(e) && DotNarrowFits(map, trims, e, n);
                    if (e.tunnel || e.link || e.cls >= 5 || e.length < 6f || trims.Internal(ei)) continue;                    // (a ramp, a freeway: the rule's answer stands, none)
                    // where the arm has no mouth of its own (clipped onto a host, or its half ends on the crossing road): the first place clear of every other road here
                    if ((trims.BranchAt(e, n) >= 0 && !CityMeshes.MpHalfArm(map, trims, e, n)) || !trims.patch[n] || m < 0.5f) { float was = m; a.mouth = m = CpClear(map, ns, a, m); if (m < 0f && OneMouthOn) a.mouth = m = CpClear(map, ns, a, was, true);
                        // (LANES-144) nowhere clear by our own roads, but the photo has a crosswalk on this arm: its place is known (Queens Road at Hawthorne Lane n10797: wider lanes took it)
                        if (m < 0f && CwAtPhotoOn && cpPlan != null && cpPlan.TryGetValue((int)a.key, out var known) && known.state == 2 && known.d0 > 1f && known.d0 + known.depth + 4f < e.length) a.mouth = m = known.d0 - 0.5f; }   // (LANES-144) a slip lane that runs beside the arm all the way does not take its crosswalk (East Woodlawn Road at South Boulevard)
                    if (gapSay && m < 0f) Debug.Log($"[Arm] n{n} e{ei} {e.name}: no place clear of the other roads, {e.length:0} m long, record {(cpPlan != null && cpPlan.TryGetValue((int)a.key, out var ar) ? ar.state : 0)}");
                    if (m < 0f) continue;
                    float s3 = Mathf.Clamp(atA ? m + 3f : e.length - m - 3f, 0f, e.length); LineModel.Extents(e, s3, out float em, out float ep); a.el = atA ? ep : em; a.er = atA ? em : ep;
                    a.P = CpAt(a, m); a.u = e.TangentAt(s3) * dir; a.r = new Vector2(a.u.y, -a.u.x); a.room = e.length - (atA ? trims.atB[ei] : trims.atA[ei]); L.Add(a);
                }
            scNs = ns; if (SlipCrossOn && !warrant) ScMoveIn(map, trims, ns, inCluster, root, L);   // (LANES-144) an arm that begins at a slip lane's joint stands at the crossing
            if (OneMouthOn && !warrant) ScCorners(map, L);
            var used = new bool[L.Count];
            for (int i = 0; i < L.Count; i++)
            {
                if (used[i]) continue; var a = L[i]; used[i] = true; Cp.arms++; int tw = -1; float side = 45f;
                // (the other half may have no street name on the map, South Caldwell Street at Stonewall: taken where no half of the same name is there, 25 m at most)
                for (int unnamed = 0; unnamed < (CityMeshes.MouthPlanOn ? 2 : 1) && tw < 0 && a.e.oneway; unnamed++)
                    for (int k = 0; k < L.Count; k++)
                    {
                        if (unnamed == 1) side = Mathf.Min(side, 25f); bool na = string.IsNullOrEmpty(a.e.name), nb = string.IsNullOrEmpty(L[k].e.name);
                        var b = L[k]; if (used[k] || !b.e.oneway || b.arrives == a.arrives || (unnamed == 0 ? na || b.e.name != a.e.name : na == nb) || Vector2.Dot(a.u, b.u) < (unnamed == 0 ? 0.85f : 0.95f)) continue;
                        var d = b.P - a.P; float x = Mathf.Abs(Vector2.Dot(d, a.r)); if (Mathf.Abs(Vector2.Dot(d, a.u)) > 45f || x > side) continue; side = x; tw = k;
                    }
                if (tw >= 0)
                {
                    // one half's mouth stands far behind the other's where a slip or a side road opens on it: on a patch the line runs over that mouth, where the half's own middle and inner side are clear
                    used[tw] = true; var b = L[tw]; CpIn1(map, ns, ref a, b.P); CpIn1(map, ns, ref b, a.P);
                    if (CityMeshes.MouthPlanOn && !warrant) { var a0 = a; if (!CpInner(map, trims, ns, inCluster, root, ref a, b)) CpInner(map, trims, ns, inCluster, root, ref b, a0); }
                    if (gapSay) { string W(CpArm z) => $"e{z.e.index} n{z.node} {(z.arrives ? "in" : "out")} mouth {z.mouth:0.0} plan {(cpPlan != null && cpPlan.TryGetValue((int)z.key, out var r) ? r.state + " " + r.d0.ToString("0.0") : "-")}"; Debug.Log($"[Pair] n{root} {a.e.name}: {W(a)} | {W(b)}"); }
                    CpLine(map, new[] { a, b }, warrant); if (!warrant) ScPaired(a, b); if (CpBetweenOn && CityMeshes.MouthPlanOn && !warrant) CpBetween(map, trims, ns, inCluster, root, a, b);
                }
                else CpLine(map, new[] { a }, warrant);
            }
            if (!warrant) ScPlaced(map, trims, L); if (SlipCrossOn && !warrant) ScSlipWalks(map, L);
        }
        /// <summary>A turn lane with a map line of its own between the two halves of a divided road (North Davidson Street at East 11th): the crosswalk runs over it too and its bar stands behind.
        /// The bars themselves are the gap's paint, in step with the halves' own (twin -2: no paint of its own).</summary>
        static readonly bool CpBetweenOn = System.Environment.GetEnvironmentVariable("PSX_CITY_CWBETWEEN") == "1";   // (OFF until looked at from the seat)
        static void CpBetween(CityMap map, CityMeshes.Trims trims, List<int> ns, int[] inCluster, int root, CpArm a, CpArm b)
        {
            bool say = System.Environment.GetEnvironmentVariable("PSX_CITY_MOUTHWATCH") != null; if (say) Debug.Log($"[Between] n{root} e{a.e.index} e{b.e.index} {a.e.name}: {(cpOv.TryGetValue(a.key, out var w1) ? w1.has + " " + w1.d0 : "-")} {(cpOv.TryGetValue(b.key, out var w2) ? w2.has + " " + w2.d0 : "-")}"); if (!cpOv.TryGetValue(a.key, out var wa) || !cpOv.TryGetValue(b.key, out var wb) || !wa.has || !wb.has) return; Vector2 A = CpAt(a, wa.d0), B = CpAt(b, wb.d0), w = B - A; float W = w.magnitude; if (W < 4f) return; w /= W;
            foreach (int n in ns)
                foreach (int ei in map.nodeEdges[n])
                {
                    var e = map.edges[ei]; if (!e.link || !e.oneway || e.a == e.b || e.tunnel || e.cls >= 5 || e.length < 12f || trims.Internal(ei) || inCluster[e.a == n ? e.b : e.a] == root || CpMerges(map, e, n)) continue; bool atA = e.a == n; float d0 = -1f, last = 0f; Vector2 at = default;
                    for (float d = 0f; d <= 40f && d < e.length - 6f; d += 0.25f) { var p = e.PointAt(atA ? d : e.length - d); float off = w.x * (p.y - A.y) - w.y * (p.x - A.x); if (d > 0f && off * last <= 0f && off != last) { d0 = d - 0.25f * Mathf.Abs(off) / Mathf.Max(1e-4f, Mathf.Abs(off - last)); at = p; break; } last = off; }
                    if (say) Debug.Log($"[Between]   link e{ei} at n{n}: {d0:0.0} out, {Vector2.Dot(at - A, w):0.0} of {W:0.0}"); if (d0 < 0.3f) continue; float t = Vector2.Dot(at - A, w); if (t < 1f || t > W - 1f) continue; float s = atA ? d0 : e.length - d0; var u = e.TangentAt(s) * (atA ? 1f : -1f); if (Vector2.Dot(u, a.u) < 0.85f) continue; var r = new Vector2(u.y, -u.x); var wr = Vector2.Dot(w, r) < 0f ? -w : w;
                    float depth = 0.5f * (wa.depth + wb.depth), k = Vector2.Dot(wr, u) / Mathf.Max(0.3f, Vector2.Dot(wr, r)); if (d0 + depth + StopBackM + BarM + 3f > e.length) continue; cpOv[((long)ei << 1) | (atA ? 0L : 1L)] = new CpWalk { has = true, d0 = d0, depth = depth, k = k, twin = -2 }; Cp.between++;
                }
        }
        /// <summary>The road's own height at a place on a turn lane between the halves of this crosswalk (false: none there).</summary>
        static bool CpOnBetween(CityMap map, Junction j, Vector2 q, out float y)
        {
            y = 0f; foreach (var cw in crosswalks) { if (cw.junction != j.id || cw.twin != -2) continue; var e = map.edges[cw.edge]; if (CityMeshes.CpDistTo(e, q) > e.HalfMax + 0.05f) continue; CityElevation.ProjectOn(e, q, out float s); if (s < 0.05f || s > e.length - 0.05f) continue; y = e.YAt(s); return true; } return false;
        }
        /// <summary>The crosswalks of the junction being built that stand on a piece of road between two of its nodes, and the arms behind them that have none.</summary>
        static readonly HashSet<long> cpIn = new HashSet<long>(), cpOut = new HashSet<long>();
        /// <summary>A slip lane joins one half of a divided road behind its crosswalk (West: University City Boulevard at North Tryon): the half's own arm begins at that joint, 20 m out, and the
        /// photo's line, read on the other half, crosses the piece of road on the way there. The crosswalk then stands on that piece.</summary>
        static bool CpInner(CityMap map, CityMeshes.Trims trims, List<int> ns, int[] inCluster, int root, ref CpArm x, CpArm y)
        {
            if (cpPlan == null || CityMeshes.CpPatched(map, x.node) && !CwAtPhotoOn || !cpPlan.TryGetValue((int)y.key, out var q) || q.state != 2) return false; if (cpPlan.TryGetValue((int)x.key, out var own) && own.state == 2 && !(OneMouthOn && own.d0 < 0f)) return false;   // (LANES-144: a record of its own that lies past the joint, on the piece before the crossing: East Woodlawn Road at South Boulevard)
            Vector2 P0 = CpAt(y, q.d0 + 0.5f * q.depth), w = (y.r + y.u * q.k).normalized; float Off(Vector2 p) { var d = p - P0; return w.x * d.y - w.y * d.x; }
            foreach (int fi in map.nodeEdges[x.node])
            {
                var f = map.edges[fi]; if (fi == x.e.index || f.a == f.b || f.link || f.length > 45f || f.name != x.e.name || inCluster[f.a] != root || inCluster[f.b] != root) continue; bool fa = f.a == x.node; var ti = f.TangentAt(fa ? Mathf.Min(1f, f.length) : Mathf.Max(0f, f.length - 1f)) * (fa ? 1f : -1f); if (Vector2.Dot(ti, x.u) > -0.85f) continue;
                float v0 = Off(map.nodes[x.node]), at = -1f; for (float d = 1.5f; d <= f.length; d += 0.5f) if (Off(f.PointAt(fa ? d : f.length - d)) * v0 <= 0f) { at = d; break; } bool only = CwAtPhotoOn && x.arrives && (trims.Internal(fi) || OneMouthOn && f.length - at + q.depth + StopBackM + BarM + 1f > f.length - 1.5f); if (at < 0f || (x.arrives && trims.Internal(fi) && !only)) continue;   // (LANES-144) only: the crosswalk alone goes onto the piece before the joint, the half's stop line stays at the joint
                int n2 = fa ? f.b : f.a; bool atA = f.a == n2; var z = new CpArm { e = f, node = n2, atA = atA, arrives = x.arrives && !only, today = x.today, narrow = x.narrow, key = ((long)fi << 1) | (atA ? 0L : 1L) }; float m = trims.Internal(fi) ? 0f : trims.TrimAt(f, n2); if (m < 0.5f || m > f.length - 1f) m = CpClear(map, ns, z, 0.5f); if (m < 0f) m = Mathf.Max(0.5f, f.length - at - 3f); z.mouth = m;
                float s3 = Mathf.Clamp(atA ? m : f.length - m, 0f, f.length); LineModel.Extents(f, s3, out float em, out float ep); z.el = atA ? ep : em; z.er = atA ? em : ep; z.P = CpAt(z, m); z.u = f.TangentAt(s3) * (atA ? 1f : -1f); z.r = new Vector2(z.u.y, -z.u.x); z.room = f.length + 30f;
                cpIn.Add(z.key); if (!only) cpOut.Add(x.key); cpOv[x.key] = new CpWalk { has = false, twin = -1 }; x = z; Cp.inner++; return true;
            }
            return false;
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
        static float CpClear(CityMap map, List<int> ns, CpArm a, float from, bool noSlips = false)
        {
            float half = a.e.HalfMax;
            for (float d = Mathf.Max(from, 0.5f); d <= 25f && d < a.e.length - 4f; d += 0.5f)
            {
                float s = a.atA ? d : a.e.length - d; var p = a.e.PointAt(s); var t = a.e.TangentAt(s); var r = new Vector2(t.y, -t.x); bool ok = true;
                foreach (int n in ns)
                {
                    foreach (int oi in map.nodeEdges[n])
                    {
                        var o = map.edges[oi]; if (o.index == a.e.index || o.a == o.b || noSlips && o.link || (o.name == a.e.name && !string.IsNullOrEmpty(o.name) && Mathf.Abs(Vector2.Dot(o.TangentAt(o.a == n ? 0f : o.length), t)) > 0.8f)) continue;
                        if (CityMeshes.CpDistTo(o, p) < o.HalfMax + 0.3f || CityMeshes.CpDistTo(o, p + r * half) < o.HalfMax + 0.3f || CityMeshes.CpDistTo(o, p - r * half) < o.HalfMax + 0.3f) { ok = false; break; }
                    }
                    if (!ok) break;
                }
                if (ok) return d;
            }
            return -1f;
        }
        /// <summary>One arm's crosswalk: a straight line over every half of it, out of every mouth, or none.</summary>
        static void CpLine(CityMap map, CpArm[] H, bool warrant, bool plain = false)
        {
            bool pair = H.Length == 2, today = false, any = false; foreach (var h in H) { today |= h.today; any |= h.today || h.narrow; } if (pair) Cp.pairs++;
            // (ROADSALL-64) state 3: today's city has a crosswalk here and the photo does not say there is none (a tower's shadow, a tree, another county): it stays, at the rule's own place
            bool keep = false; if (cpPlan != null && !warrant) foreach (var h in H) if (cpPlan.TryGetValue((int)h.key, out var q3) && q3.state == 3) { if (!any) Cp.kept++; any = keep = true; }
            CpPlan pl = default; int from = -1; if (cpPlan != null && !warrant) for (int i = 0; i < H.Length; i++) if (cpPlan.TryGetValue((int)H[i].key, out var q) && q.state != 0 && q.state != 3 && (from < 0 || q.state > pl.state)) { pl = q; from = i; }
            if (keep && from >= 0 && pl.state == 1) from = -1;   // (the other half's "none" does not outweigh it)
            if (from >= 0 && pl.state == 1) { Cp.planNone++; CpPut(H, false, 0f, default, default, 0f, 0f); return; }
            if (!any && from >= 0) Cp.noWalk++;   // (painted there in the photo: it is laid, walk or no walk)
            if (!any && from < 0) { CpPut(H, false, 0f, default, default, 0f, 0f); return; }
            // the frame: along the road out of the junction, across to the right; the mouths' four corners in it
            var u = H[0].u; if (pair) u = (H[0].u + H[1].u).normalized; var r = new Vector2(u.y, -u.x); var O = H[0].P; var ct = new List<Vector2>(4); foreach (var h in H) { ct.Add(CpIn((h.cl > 0f ? CpAt(h, h.cl) : h.P) - h.r * h.el - O, u, r)); ct.Add(CpIn((h.cr > 0f ? CpAt(h, h.cr) : h.P) + h.r * h.er - O, u, r)); if (h.cm > 0f) ct.Add(CpIn(CpAt(h, h.cm) - O, u, r)); }
            float bestK = 0f, bestC = 0f, best = float.MaxValue; bool two = false, photo = from >= 0 && pl.state == 2, photoHas = photo; if (plain) photo = false;
            if (photo)
            {
                // both halves read off the photo: the line through their two places
                if (pair && cpPlan.TryGetValue((int)H[1 - from].key, out var p2) && p2.state == 2)
                {
                    Vector2 M(CpArm h, CpPlan q) { float d = q.d0 + 0.5f * q.depth, x = 0.5f * (h.er - h.el); return CpIn(CpAt(h, d) + h.r * x + h.u * (q.k * x) - O, u, r); }
                    var a = M(H[from], pl); var b = M(H[1 - from], p2); float dx = b.x - a.x; if (Mathf.Abs(dx) > 4f && Mathf.Abs((b.y - a.y) / dx) < (CwAtPhotoOn ? 1.3f : 0.8f)) { float k2 = (b.y - a.y) / dx, c2 = a.y - k2 * a.x - 0.5f * pl.depth; two = true; bestK = k2; bestC = c2; }
                }
                var hf = H[from]; var w = (hf.r + hf.u * Mathf.Clamp(pl.k, -0.8f, 0.8f)).normalized; float k = Vector2.Dot(w, u) / Mathf.Max(0.3f, Vector2.Dot(w, r)); var p = CpIn(CpAt(hf, pl.d0) - O, u, r); float c = p.y - k * p.x, need = float.MinValue; if (two) { k = bestK; c = bestC; } foreach (var q in ct) need = Mathf.Max(need, q.y - k * q.x + CrossInsetM);
                if (c > need + CpMaxOutM) { Cp.planFar++; photo = false; } else { bestK = k; bestC = Mathf.Max(c, CpNearest(map, H, O, u, r, k)); Cp.planMarked++; }
                // (LANES-144) a record that lies in the crossing road's own lanes AND slants another way than the arm's two corners was read off the neighbor's stripes or off light on the pavement (North Tryon at East 6th, in a
                // tower's shade): not believed, the rule lays the crosswalk from corner to corner
                if (CwAtPhotoOn && photo && !two && !pair && bestC > c + 2.5f && Mathf.Abs(ct[1].x - ct[0].x) > 3f && Mathf.Abs(Mathf.Atan(k) - Mathf.Atan((ct[1].y - ct[0].y) / (ct[1].x - ct[0].x))) > 20f * Mathf.Deg2Rad) { photo = false; best = float.MaxValue; bestK = bestC = 0f; Sc.falseSlant++; ScSay($"n{H[0].node} {H[0].e.name} e{H[0].e.index}: the record lies {bestC - c:0.0} m inside the crossing road and slants, laid by the rule"); }
                // (LANES-144) the two halves' mouths lie far apart (one meets the crossing road a joint farther out): one line for both would stand far up the street from the photo's. Each half keeps its own, where the other has a crosswalk of its own too
                if (CwAtPhotoOn && photo && pair && bestC > c + ScApartM && (H[1 - from].today || H[1 - from].narrow || H[from].arrives || cpPlan.TryGetValue((int)H[1 - from].key, out var p3) && p3.state == 2)) { Sc.apart++; ScSay($"n{H[0].node} {H[0].e.name} e{H[0].e.index} | e{H[1].e.index}: one line would stand {bestC - c:0.0} m out from the photo's, each half its own"); goto alone; }
            }
            again:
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
            if (photo) { photo = false; best = float.MaxValue; Cp.photoMoved++; goto again; }   // (ROADSALL-64) the photo's line has no room on our roads (a half's node lies behind it, a short piece): the crosswalk is there all the same, at the rule's own place (31 of today's were lost so)
            alone:
            if (pair && (today || photoHas || keep)) { Cp.pairsAlone++; foreach (var h in H) CpLine(map, new[] { h }, warrant); if (CpOver(H)) foreach (var h in H) CpLine(map, new[] { h }, warrant, true); if (CpOver(H)) CpPut(new[] { (H[0].today == H[1].today ? H[0].el + H[0].er >= H[1].el + H[1].er : H[0].today) ? H[1] : H[0] }, false, 0f, default, default, 0f, 0f); return; }   // (ROADSALL-65) no straight line over both halves has room (one half ends at a joint a few metres out): each half keeps its own, as in today's city
            if (!pair && CpLog.Count < 400) CpLog.Add($"no room: {H[0].e.name} e{H[0].e.index} n{H[0].node} ({H[0].P.x:0},{H[0].P.y:0}) ribbon {H[0].room - H[0].mouth:0.0} m");
            if (pair) { Cp.pairsNoRoom++; if (CpLog.Count < 400) CpLog.Add($"no room: {H[0].e.name} e{H[0].e.index}/e{H[1].e.index} n{H[0].node} ({H[0].P.x:0},{H[0].P.y:0}) ribbons {H[0].room - H[0].mouth:0.0} and {H[1].room - H[1].mouth:0.0} m"); }
            CpPut(H, false, 0f, default, default, 0f, 0f);
        }
        /// <summary>The photo has no crosswalk on this arm and shows its stop bar: how far back from the arm's mouth the bar's middle stands (negative: on the junction's own paving, never nearer than the crossing road's edge).</summary>
        static bool CpPhotoBar(CityMap map, CityMeshes.Trims trims, CityMap.Edge e, int n, out float back)
        {
            back = 0f; if (!CityMeshes.CrossPlanOn || !CityMeshes.MouthPlanOn || cpPlan == null || !cpPlan.TryGetValue(e.index << 1 | (e.b == n ? 1 : 0), out var q) || q.state != 1 || q.d0 <= 0f) return false;
            float m = trims.TrimAt(e, n), lo = 0.6f; if (CityMeshes.CpPatched(map, n)) lo = -4f; else if (CityMeshes.MpArmMeet(e, n, out var meet)) lo = Mathf.Min(0.6f, Mathf.Max(meet.x, meet.y) + 0.8f - m); else if (CwAtPhotoOn && ScClearAt(map, trims, e, n, out float clr)) lo = Mathf.Min(0.6f, clr + 0.8f - m);
            back = Mathf.Max(lo, q.d0 - m); if (back > CpMaxOutM) return false; Cp.photoBars++; ScBarAt(map, e, n, m, back); return true;
        }
        /// <summary>Does this ramp or slip lane run into a street that comes through the node beside it, with no bar and no crosswalk of its own in the photo? Such a merge is no approach of the signal.</summary>
        static bool CpMerges(CityMap map, CityMap.Edge e, int n)
        {
            if (!CityMeshes.CrossPlanOn || !CityMeshes.MouthPlanOn || !e.link || !e.oneway || e.b != n || e.a == n) return false; if (cpPlan != null && cpPlan.TryGetValue(e.index << 1 | 1, out var q) && (q.state == 2 && !ScOwnWalk(e, q) || q.state == 1 && q.d0 > 0f)) return false;
            var u = e.TangentAt(Mathf.Max(0f, e.length - 1f)).normalized; Vector2 Out(CityMap.Edge o) => o.a == n ? o.TangentAt(Mathf.Min(1f, o.length)).normalized : -o.TangentAt(Mathf.Max(0f, o.length - 1f)).normalized;
            foreach (int oi in map.nodeEdges[n])
            {
                var o = map.edges[oi]; if (oi == e.index || o.link || o.a == o.b || (o.oneway && o.a != n)) continue; var d = Out(o); if (Vector2.Dot(u, d) < 0.64f) continue;
                foreach (int mi in map.nodeEdges[n]) { var m = map.edges[mi]; if (mi == oi || mi == e.index || m.link || m.a == m.b || (m.oneway && m.b != n)) continue; if (Vector2.Dot(-Out(m), d) > 0.8f) { Cp.merges++; return true; } }
            }
            return false;
        }
        /// <summary>The nearest place for the photo's line: a surveyed junction has the photo's own corners (4 m inside the rule's mouth); a fan whose mouths came in from the plan is paved
        /// up to where the crossing road's edge lines meet the arm's; elsewhere the mouth.</summary>
        static float CpNearest(CityMap map, CpArm[] H, Vector2 O, Vector2 u, Vector2 r, float k)
        {
            float need = float.MinValue, mL0 = 0f, mR0 = 0f; void At(Vector2 p, float add) { var q = CpIn(p - O, u, r); need = Mathf.Max(need, q.y - k * q.x + add); }
            foreach (var h in H)
            {
                if (CityMeshes.CpPatched(map, h.node))
                {
                    // (LANES-144) the surveyed outline's mouth of one half can lie a joint farther out than the other's (Providence Road at Pineville-Matthews, 25 m): there too the line may come in as far as our own roads leave that side clear
                    bool in2 = CwAtPhotoOn && ScMeet(map, h, out mL0, out mR0, ScOverM); float mM0 = scMid, was = need; need = float.MinValue; At(h.P - h.r * h.el, CrossInsetM - 4f); float l1 = need; need = float.MinValue; At(h.P + h.r * h.er, CrossInsetM - 4f); float r1 = need;
                    if (in2) { need = float.MinValue; At(CpAt(h, mL0) - h.r * h.el, 0.3f); l1 = Mathf.Min(l1, need); need = float.MinValue; At(CpAt(h, mR0) + h.r * h.er, 0.3f); r1 = Mathf.Min(r1, need); need = float.MinValue; At(h.P, CrossInsetM - 4f); float c1 = need; need = float.MinValue; At(CpAt(h, mM0), 0.3f); r1 = Mathf.Max(r1, Mathf.Min(c1, need)); }
                    need = Mathf.Max(was, Mathf.Max(l1, r1));
                }
                else if (CityMeshes.MouthPlanOn && CityMeshes.MpArmMeet(h.e, h.node, out var meet)) { At(CpAt(h, Mathf.Max(0.5f, meet.x)) - h.r * h.el, 0.3f); At(CpAt(h, Mathf.Max(0.5f, meet.y)) + h.r * h.er, 0.3f); }
                else if (CwAtPhotoOn && ScMeet(map, h, out float mL, out float mR, ScOverM)) { float mM = scMid; At(CpAt(h, mL) - h.r * h.el, 0.3f); At(CpAt(h, mR) + h.r * h.er, 0.3f); At(CpAt(h, mM), 0.3f); }   // (LANES-144) an arm the mouth plan does not know: where our own roads leave each side of it clear
                else { At(h.P - h.r * h.el, CrossInsetM); At(h.P + h.r * h.er, CrossInsetM); }
            }
            return need;
        }
        /// <summary>(ROADSALL-65) Two halves' own crosswalks painted into each other, where the halves lie over each other at the mouth: the one today's city has is enough.</summary>
        static bool CpOver(CpArm[] H)
        {
            if (!cpOv.TryGetValue(H[0].key, out var a) || !cpOv.TryGetValue(H[1].key, out var b) || !a.has || !b.has) return false;
            var h = H[0]; for (float d = 0.3f; d < b.depth; d += 0.6f) for (float x = -H[1].el; x <= H[1].er; x += 0.5f) { var q = CpAt(H[1], b.d0 + d + b.k * x) + H[1].r * x - CpAt(h, a.d0); float y = Vector2.Dot(q, h.u), l = Vector2.Dot(q, h.r); if (l > -h.el && l < h.er && y - a.k * l > -0.2f && y - a.k * l < a.depth + 0.2f) return true; }
            return false;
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
        /// <summary>A divided road's halves that lie over each other at the mouth: a bar of the shared part belongs to the half it lies deeper in, and the other half leaves it out (lat: left of a->b).</summary>
        public static bool CpTwins(CityMap map, Crosswalk cw, float lat)
        {
            if (!CityMeshes.CrossPlanOn || !CityMeshes.MouthPlanOn || cw.twin < 0) return false; var e = map.edges[cw.edge]; var f = map.edges[cw.twin >> 1]; float s = 0.5f * (cw.sNear + cw.sFar); var p = e.PointAt(s); var t = e.TangentAt(s); var q = p + new Vector2(-t.y, t.x) * lat + t * (cw.k * lat);
            float best = float.MaxValue, at = 0f, side = 0f; for (int i = 0; i + 1 < f.pts.Length; i++) { Vector2 a = f.pts[i], ab = f.pts[i + 1] - a; float l2 = ab.sqrMagnitude; if (l2 < 1e-6f) continue; float u = Mathf.Clamp01(Vector2.Dot(q - a, ab) / l2); var d = q - (a + ab * u); if (d.sqrMagnitude < best) { best = d.sqrMagnitude; at = f.s[i] + u * Mathf.Sqrt(l2); side = ab.x * d.y - ab.y * d.x; } }
            LineModel.Extents(e, s, out float em, out float ep); LineModel.Extents(f, at, out float fm, out float fp); float pO = lat > 0f ? ep - lat : em + lat, pT = (side > 0f ? fp : fm) - Mathf.Sqrt(best); if (pT < 0.1f) return false; return e.index < f.index ? pT > pO : pT > pO - 0.9f;
        }
        /// <summary>(tools) every gap between two halves of a crosswalk as it is painted: edges, node, street, metres, bars that have room, bars laid, kind, place.</summary>
        public static List<string> GapTell;
        static readonly bool gapSay = System.Environment.GetEnvironmentVariable("PSX_CITY_MOUTHWATCH") != null;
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
                var lo = new Vector2(Mathf.Min(a0.x, b0.x), Mathf.Min(a0.z, b0.z)) - Vector2.one * 2f; var hi = new Vector2(Mathf.Max(a0.x, b0.x), Mathf.Max(a0.z, b0.z)) + Vector2.one * 2f; cpTracks.Clear(); CityRail.TracksNear(lo, hi, cpTracks); if (cpTracks.Count > 0) { Cp.gapTrack++; GapTell?.Add($"{cw.edge}\t{tw.edge}\t{cw.node}\t{e.name}\t{G.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}\t0\t0\ttrack\t{a0.x:0}\t{a0.z:0}"); continue; } bool wideGap = CityMeshes.MedianSolidOn && G >= CityMeshes.MsWideM; if (wideGap && !CityMeshes.MouthPlanOn) continue;   // (its island stands there, or its nose lies farther back and the slab is open: then every bar that stands on the slab whole)
                int nB = Mathf.Max(1, Mathf.FloorToInt((G - 0.3f) / (bar + gap))); float start = 0.5f * (G - (nB * bar + (nB - 1) * gap)), depth = (new Vector2(a1.x - a0.x, a1.z - a0.z)).magnitude; Cp.gaps++; int laid = 0;
                for (int i = 0; i < nB; i++)
                {
                    float x0 = (start + i * (bar + gap)) / G, x1 = (start + i * (bar + gap) + bar) / G; int i0 = vs.Count; Vector3 g0 = Vector3.Lerp(a0, b0, x0), g1 = Vector3.Lerp(a0, b0, x1), g2 = Vector3.Lerp(a1, b1, x1), g3 = Vector3.Lerp(a1, b1, x0);
                    if (!CityMeshes.SpPavedAt(map, cw.node, cw.edge, tw.edge, Vector3.Lerp(Vector3.Lerp(a0, b0, x0), Vector3.Lerp(a1, b1, x1), 0.5f))) continue;
                    if (wideGap) { bool On(ref Vector3 v) { var q = new Vector2(v.x, v.z); if (!CityMeshes.MpFanY(map, trimsNow, cw.node, q, out float y) && !CityMeshes.MpFanY(map, trimsNow, tw.node, q, out y) && !CpOnBetween(map, j, q, out y) && !(OneMouthOn && CityMeshes.CpPavedAt(map, trimsNow, j.nodes, -1, q, out y))) { if (gapSay) { float o1 = CityMeshes.OutlineHeight(map, trimsNow, cw.edge, q.x, q.y), o2 = CityMeshes.OutlineHeight(map, trimsNow, tw.edge, q.x, q.y); string bt = ""; foreach (var c in crosswalks) if (c.junction == j.id && c.twin == -2) { CityElevation.ProjectOn(map.edges[c.edge], q, out float bs); bt += $" e{c.edge} s {bs:0.0}/{map.edges[c.edge].length:0.0} off {CityMeshes.CpDistTo(map.edges[c.edge], q):0.0} half {map.edges[c.edge].HalfMax:0.0}"; } Debug.Log($"[Gap] n{cw.node} e{cw.edge}/e{tw.edge} bar {i} of {nB}: {q.x:0.0}:{q.y:0.0} off; outline {o1:0.00} {o2:0.00}{bt}"); } return false; } v.y = y + 0.03f; return true; } if (!On(ref g0) || !On(ref g1) || !On(ref g2) || !On(ref g3)) continue; }
                    laid++; vs.Add(g0); vs.Add(g1); vs.Add(g2); vs.Add(g3);
                    for (int k = 0; k < 4; k++) { ns.Add(Vector3.up); cols.Add(CellPaint); wire.Add(Vector2.zero); } uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(bar, 0f)); uvs.Add(new Vector2(bar, depth)); uvs.Add(new Vector2(0f, depth));
                    if (Vector3.Dot(Vector3.Cross(vs[i0 + 1] - vs[i0], vs[i0 + 2] - vs[i0]), Vector3.up) > 0f) { tris.Add(i0); tris.Add(i0 + 1); tris.Add(i0 + 2); tris.Add(i0); tris.Add(i0 + 2); tris.Add(i0 + 3); }
                    else { tris.Add(i0); tris.Add(i0 + 2); tris.Add(i0 + 1); tris.Add(i0); tris.Add(i0 + 3); tris.Add(i0 + 2); }
                }
                GapTell?.Add($"{cw.edge}\t{tw.edge}\t{cw.node}\t{e.name}\t{G.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}\t{nB}\t{laid}\t{(wideGap ? "wide" : "narrow")}\t{a0.x:0}\t{a0.z:0}");
            }
        }
        /// <summary>The bars of a crosswalk that stands on the junction's own fan, in front of the arm's mouth (the ribbon draws the rest), and the bars from the arm's edge on to the corner's kerb.</summary>
        static Dictionary<long, int> walkTell;
        /// <summary>(tools) the bars of every crosswalk that is laid on top of a junction, as the painters lay them (edge &lt;&lt; 1 | end -> bars).</summary>
        public static Dictionary<long, int> WalkBarsOnTop(CityMap map, CityMeshes.Trims trims)
        {
            Ensure(map, trims); mapNow = map; trimsNow = trims; walkTell = new Dictionary<long, int>(); var r = walkTell;
            try { foreach (var j in junctions) { if (!j.signal) continue; bool measured = false; if (CityMeshes.RoadSurfaceOn && j.nodes != null) foreach (int jn in j.nodes) measured |= JunctionSurfaces.MeasuredNode(jn); if (measured) continue; Begin(); DotCrosswalkPaint(map, j); CpFanPaint(map, trims, j); } }
            finally { Begin(); walkTell = null; }
            return r;
        }
        static void CpFanPaint(CityMap map, CityMeshes.Trims trims, Junction j)
        {
            if (!CityMeshes.CrossPlanOn || !CityMeshes.MouthPlanOn || crosswalks == null) return; const float bar = 0.6f, gap = 0.6f; List<(int e, Vector2 a, Vector2 b)> laid = CwAtPhotoOn ? new List<(int, Vector2, Vector2)>() : null;
            foreach (var cw in crosswalks)
            {
                if (cw.junction != j.id || cw.twin == -2) continue; var e = map.edges[cw.edge]; bool innerE = trims.Internal(e.index); if (CityMeshes.CpPatched(map, cw.node)) continue; bool planned = innerE || CityMeshes.MpArmMeet(e, cw.node, out _);   // (an arm the photo's mouth plan does not know: its slanted line reaches onto the junction's paving at one end)
                var lay = LineModel.LayoutOf(e); var tex = lay != null ? (lay.tex ?? lay) : null; bool ribbon = lay != null && lay.m.Length > 0 && tex.m.Length > 0; bool atA = e.a == cw.node; float m = innerE ? e.length + 1f : trims.TrimAt(e, cw.node);
                float sLo = Mathf.Min(cw.sNear, cw.sFar), sHi = Mathf.Max(cw.sNear, cw.sFar); LineModel.Extents(e, 0.5f * (sLo + sHi), out float eM, out float eP); float lo = -eM + 0.3f, hi = eP - 0.3f; int nB = Mathf.FloorToInt((hi - lo + gap) / (bar + gap)); if (nB < 2) continue;
                float start = 0.5f * (lo + hi) - 0.5f * (nB * bar + (nB - 1) * gap);
                // (where the map's line bends at the node itself, East 11th Street at Davidson, the bars lie straight along the road that leaves)
                float sOut = atA ? sHi : sLo; var bendT = e.TangentAt(sOut); bool bent = Vector2.Dot(e.TangentAt(atA ? sLo : sHi), bendT) < 0.995f; var bendC = e.PointAt(sOut);
                bool P(float lat, float s, out Vector3 v)
                {
                    var c = e.PointAt(Mathf.Clamp(s, 0f, e.length)); var t = e.TangentAt(Mathf.Clamp(s, 0f, e.length)); if (bent) { t = bendT; c = bendC + bendT * (s - sOut); } var q = c + new Vector2(-t.y, t.x) * lat; bool on = CityMeshes.MpFanY(map, trims, cw.node, q, out float y); if (!on && !ribbon) { y = CityMeshes.OutlineHeight(map, trims, e.index, q.x, q.y); on = !float.IsNaN(y); }
                    if (!on && CwAtPhotoOn && lat > -eM - 0.05f && lat < eP + 0.05f && (atA ? s : e.length - s) < m - 0.05f) on = CityMeshes.CpPavedAt(map, trims, j.nodes, e.index, q, out y); bool own = !on && CwAtPhotoOn && lat > -eM - 0.05f && lat < eP + 0.05f && (atA ? s : e.length - s) >= m - 0.05f;   // (LANES-144) past the mouth the arm's own road is the pavement, before it whatever the junction is paved with
                    v = new Vector3(q.x, (on ? y : e.YAt(Mathf.Clamp(s, 0f, e.length)) + CityMeshes.MtDyAt(map, trims, e, Mathf.Clamp(s, 0f, e.length), lat)) + 0.03f, q.y); return on || own;
                }
                bool Bar(float x0, bool must)
                {
                    float a0 = sLo + cw.k * x0, a1 = sLo + cw.k * (x0 + bar), len = sHi - sLo; int pcs = 3; var q0 = new List<(Vector3 l, Vector3 r)>(4); bool ok = true;
                    float mS = atA ? m : e.length - m;     // the fan's part: nearer to the node than the mouth
                    float A(float a, float f) { float s = a + len * f; if (!ribbon) return s; return atA ? Mathf.Min(s, mS) : Mathf.Max(s, mS); }
                    for (int i = 0; i <= pcs; i++) { float f = (float)i / pcs; ok &= P(x0, A(a0, f), out var l); ok &= P(x0 + bar, A(a1, f), out var r); q0.Add((l, r)); }
                    if ((must || !planned) && !ok) return false; if (!must && CpTwins(map, cw, x0 + 0.5f * bar)) return true;
                    if (must) { var mp = 0.25f * (q0[0].l + q0[0].r + q0[pcs].l + q0[pcs].r); var mq = new Vector2(mp.x, mp.z); foreach (int jn in j.nodes) foreach (int oi in map.nodeEdges[jn]) { var o = map.edges[oi]; if (oi != e.index && o.a != o.b && !trims.Internal(oi) && !CpBranch(e, o, cw.node) && CityMeshes.CpDistTo(o, mq) < o.HalfMax + 0.3f) return false; } }   // (another arm begins there)
                    if (laid != null)   // (LANES-144) two crosswalks that meet at a corner do not run through each other: the later one's bars end there
                    {
                        Vector2 V2(Vector3 q) => new Vector2(q.x, q.z); Vector2 c0 = V2(0.5f * (q0[0].l + q0[0].r)), c1 = V2(0.5f * (q0[pcs].l + q0[pcs].r)); bool over = false;
                        foreach (var o in laid) { if (o.e == e.index || cw.twin >= 0 && o.e == cw.twin >> 1) continue; if (SegGap(c0, c1, o.a, o.b) < bar + 0.05f) { over = true; break; } }
                        if (over) return !must; laid.Add((e.index, c0, c1));
                    }
                    Cp.fanBars++;
                    for (int i = 0; i < pcs; i++)
                    {
                        if ((q0[i].l - q0[i + 1].l).sqrMagnitude < 1e-4f && (q0[i].r - q0[i + 1].r).sqrMagnitude < 1e-4f) continue; int i0 = vs.Count; vs.Add(q0[i].l); vs.Add(q0[i].r); vs.Add(q0[i + 1].r); vs.Add(q0[i + 1].l);
                        for (int k = 0; k < 4; k++) { ns.Add(Vector3.up); cols.Add(CellPaint); wire.Add(Vector2.zero); } float v0 = len * i / pcs, v1 = len * (i + 1) / pcs; uvs.Add(new Vector2(0f, v0)); uvs.Add(new Vector2(bar, v0)); uvs.Add(new Vector2(bar, v1)); uvs.Add(new Vector2(0f, v1));
                        if (Vector3.Dot(Vector3.Cross(vs[i0 + 1] - vs[i0], vs[i0 + 2] - vs[i0]), Vector3.up) > 0f) { tris.Add(i0); tris.Add(i0 + 1); tris.Add(i0 + 2); tris.Add(i0); tris.Add(i0 + 2); tris.Add(i0 + 3); }
                        else { tris.Add(i0); tris.Add(i0 + 2); tris.Add(i0 + 1); tris.Add(i0); tris.Add(i0 + 3); tris.Add(i0 + 2); }
                    }
                    return true;
                }
                if (ribbon && !CpOnFan(map, trims, cw)) continue; ribbon = false; Cp.fanWalks++; int fb0 = Cp.fanBars;   // (one white for the whole crosswalk: the ribbon's own paint, a shade greyer, stands down: CityMeshes.CrosswalkMarks)
                for (int i = 0; i < nB; i++) Bar(start + i * (bar + gap), false);   // (an unmarked street's ribbon has no paint of its own: whole bars, each corner on the drawn pavement)
                // out to the kerb: a divided road's inner side is the gap's own paint
                int inner = 0; if (cw.twin >= 0) { var f = map.edges[cw.twin >> 1]; var mid = f.PointAt((cw.twin & 1) == 0 ? Mathf.Min(8f, f.length) : Mathf.Max(0f, f.length - 8f)); var c = e.PointAt(sLo); var t = e.TangentAt(sLo); inner = Vector2.Dot(mid - c, new Vector2(-t.y, t.x)) > 0f ? 1 : -1; }
                if (inner >= 0) for (int i = 1; i <= 10; i++) if (!Bar(start - i * (bar + gap), true)) break;
                if (inner <= 0) for (int i = 0; i < 10; i++) if (!Bar(start + (nB + i) * (bar + gap), true)) break;
                if (walkTell != null) walkTell[((long)cw.edge << 1) | (atA ? 0L : 1L)] = Cp.fanBars - fb0;
            }
        }
        /// <summary>A ramp that leaves the same node beside the road and parts from it only farther out: one road where the crosswalk is.</summary>
        static bool CpBranch(CityMap.Edge e, CityMap.Edge o, int node)
        {
            if (!o.link || e.link || (o.a != node && o.b != node)) return false; float d = Mathf.Min(12f, Mathf.Min(e.length, o.length)); var c = e.PointAt(e.a == node ? 0f : e.length); Vector2 a = e.PointAt(e.a == node ? d : e.length - d) - c, b = o.PointAt(o.a == node ? d : o.length - d) - c; return Vector2.Dot(a.normalized, b.normalized) > 0.94f;
        }
        /// <summary>Does this crosswalk reach onto the junction's own slab (which has no marking of its own)? Then all of it is laid on the drawn surface: CpFanPaint.</summary>
        public static bool CpOnFan(CityMap map, CityMeshes.Trims trims, Crosswalk cw)
        {
            if (!CityMeshes.CrossPlanOn || !CityMeshes.MouthPlanOn || CityMeshes.CpPatched(map, cw.node)) return false; var e = map.edges[cw.edge]; bool atA = e.a == cw.node; float m = trims.Internal(e.index) ? e.length + 1f : trims.TrimAt(e, cw.node);
            float sLo = Mathf.Min(cw.sNear, cw.sFar), sHi = Mathf.Max(cw.sNear, cw.sFar); LineModel.Extents(e, 0.5f * (sLo + sHi), out float eM, out float eP); return (atA ? sLo : e.length - sHi) - Mathf.Abs(cw.k) * Mathf.Max(eM, eP) <= m - 0.05f;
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
        public static string CpReport() => $"[Crosswalks] kerb to kerb: {Cp.arms} arms, {Cp.pairs} divided; one line over both halves on {Cp.pairsWalk} ({Cp.pairsNew} of them had it over one half or could not), no room on {Cp.pairsNoRoom}; photo says none {Cp.planNone}, marked {Cp.planMarked} (too far out {Cp.planFar}, without a walk of ours {Cp.noWalk}); gaps painted {Cp.gaps}, with a track in the gap {Cp.gapTrack}; laid over a side road's mouth {Cp.over}; short pieces of road taken into the junction, the crosswalk stands behind them {Cp.stubs}; on the junction's own paving {Cp.fanWalks} ({Cp.fanBars} bars); stop bars without a crosswalk at the photo's place {Cp.photoBars}; slip lanes and ramps that merge, no longer an approach of a signal {Cp.merges}; crosswalks on the inner piece before a slip lane's joint {Cp.inner}, over a turn lane between two halves {Cp.between}; kept from today's city where the photo cannot tell {Cp.kept}, the photo's own line without room here, laid at the rule's place or not at all {Cp.photoMoved}, divided roads without room for one line over both halves, each half on its own {Cp.pairsAlone}";
    }
}
