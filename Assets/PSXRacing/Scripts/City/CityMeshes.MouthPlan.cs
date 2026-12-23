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
        public static bool MouthPlanOn = System.Environment.GetEnvironmentVariable("PSX_CITY_MOUTHPLAN") == "1";
        const float MpMinRUptown = 4.5f, MpMinR = 7.5f;
        struct MpArm { public float left, right; public byte src; }
        static Dictionary<int, MpArm> mpPlan; static bool mpMouthsTried;
        /// <summary>The corners' planned radii: (node, lower edge, higher edge); and per arm the smallest of its corners (a cluster's corner between arms of two nodes).</summary>
        static readonly Dictionary<(int, int, int), float> mpR = new Dictionary<(int, int, int), float>();
        static readonly Dictionary<long, float> mpArmR = new Dictionary<long, float>();
        /// <summary>Where the two edge lines of a planned arm's corners meet, metres out from the node: left and right of the way out (the crossing road's own edge).</summary>
        static readonly Dictionary<long, Vector2> mpMeet = new Dictionary<long, Vector2>();
        public struct MpTally { public int planArms, arms, moved, corners, atMin, patched, nodes; public double metres; }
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
        static bool MpRadius(int edgeA, int na, int edgeB, int nb, out float R)
        {
            R = 0f; if (mpArmR.Count == 0) return false; if (na == nb && mpR.TryGetValue((na, Mathf.Min(edgeA, edgeB), Mathf.Max(edgeA, edgeB)), out R)) return true;
            return false;
        }
        /// <summary>A cluster's corner between arms of two of its nodes: no wider than the planned corners of either.</summary>
        static float MpCapR(CityMap.Edge a, int na, CityMap.Edge b, int nb, float R)
        {
            if (na == nb || R <= MedianNoseR + 0.01f) return R; if (mpArmR.TryGetValue(MpKey(a.index, a.b == na), out float ra)) R = Mathf.Min(R, ra); if (mpArmR.TryGetValue(MpKey(b.index, b.b == nb), out float rb)) R = Mathf.Min(R, rb); return R;
        }
        /// <summary>Does a planned arm end here, and where do its corners' edge lines meet (left, right of the way out)?</summary>
        internal static bool MpArmMeet(CityMap.Edge e, int node, out Vector2 meet) => mpMeet.TryGetValue(MpKey(e.index, e.b == node), out meet);

        /// <summary>The fan's surface under a point (the junction this node draws into); false outside it.</summary>
        internal static bool MpFanY(CityMap map, Trims trims, int node, Vector2 q, out float y) { if (!InsideFanY(map, trims, FanKey(trims, node), q, out y)) return false; y += FanProudM; return true; }

        /// <summary>After the curb returns' trims (JunctionTrims), before the short-edge rescale and the clusters: the planned arms' mouths come in. Edges inside a junction have no plan row, so no cluster changes.</summary>
        static void MpPull(CityMap map, Trims t, bool[] medianX)
        {
            mpR.Clear(); mpArmR.Clear(); mpMeet.Clear(); Mp = default; MpLog.Clear(); MpLoad(map); if (mpPlan == null) return; Mp.planArms = mpPlan.Count;
            float minPhi = CurbMinPhiDeg * Mathf.Deg2Rad, maxPhi = CurbMaxPhiDeg * Mathf.Deg2Rad; var arms = new List<(CityMap.Edge e, float ang)>(8);
            bool Row(CityMap.Edge e, int n, out MpArm m) { m = default; return !e.link && t.BranchAt(e, n) < 0 && mpPlan.TryGetValue(e.index << 1 | (e.b == n ? 1 : 0), out m); }
            for (int n = 0; n < map.nodes.Length; n++)
            {
                if (!t.patch[n] || (CrossingNodeFlags != null && CrossingNodeFlags[n])) continue; bool any = false; foreach (int ei in map.nodeEdges[n]) any |= map.edges[ei].a != map.edges[ei].b && Row(map.edges[ei], n, out _); if (!any) continue;
                if (CpPatched(map, n)) { Mp.patched++; continue; }   // (a surveyed patch has its own corners)
                arms.Clear(); foreach (int ei in map.nodeEdges[n]) { var e = map.edges[ei]; if (e.a == e.b || medianX[ei]) continue; var d = ArmChordDir(map, e, n); arms.Add((e, Mathf.Atan2(d.y, d.x))); }
                if (arms.Count < 2) continue; Mp.nodes++;
                arms.Sort((x, y) => x.ang != y.ang ? x.ang.CompareTo(y.ang) : x.e.index.CompareTo(y.e.index)); float rMin = InsideI277(map.nodes[n]) ? MpMinRUptown : MpMinR; int k = arms.Count;
                var need = new float[k]; var meet = new Vector2[k]; bool[] free = new bool[k];
                for (int i = 0; i < k; i++) need[i] = MpClear(map, t, arms[i].e, n, medianX);
                for (int i = 0; i < k; i++)
                {
                    int j = (i + 1) % k; var A = arms[i]; var B = arms[j]; if (A.e == B.e) continue; float phi = Mathf.Repeat(B.ang - A.ang, 2f * Mathf.PI);
                    if (t.BranchAt(A.e, n) >= 0 || t.BranchAt(B.e, n) >= 0 || phi < minPhi || phi > maxPhi) continue;
                    float eA = ArmExt(A.e, n, true), eB = ArmExt(B.e, n, false), sin = Mathf.Sin(phi), cos = Mathf.Cos(phi), sA = (eB + eA * cos) / sin, sB = (eA + eB * cos) / sin, tanH = Mathf.Tan(phi * 0.5f);
                    meet[i].x = sA; meet[j].y = sB; float R0 = CurbRadiusAt(A.e, n, B.e, n, phi); if (R0 <= 0f) continue; float R = R0;
                    if (R0 > MedianNoseR + 0.01f)
                    {
                        bool ka = Row(A.e, n, out var ma), kb = Row(B.e, n, out var mb); if (ka) R = Mathf.Min(R, (ma.left - 0.15f - sA) * tanH); if (kb) R = Mathf.Min(R, (mb.right - 0.15f - sB) * tanH);
                        if (ka || kb) { float lo = Mathf.Min(rMin, R0); if (R < lo) { R = lo; Mp.atMin++; } Mp.corners++; mpR[(n, Mathf.Min(A.e.index, B.e.index), Mathf.Max(A.e.index, B.e.index))] = R; foreach (var q in new[] { A.e, B.e }) { long key = MpKey(q.index, q.b == n); mpArmR[key] = mpArmR.TryGetValue(key, out float o) ? Mathf.Min(o, R) : R; } }
                    }
                    float L = Mathf.Min(R / tanH, CurbMaxTangentM); need[i] = Mathf.Max(need[i], sA + L + 0.15f); need[j] = Mathf.Max(need[j], sB + L + 0.15f);
                }
                for (int i = 0; i < k; i++)
                {
                    var e = arms[i].e; if (!Row(e, n, out var m)) continue; Mp.arms++; mpMeet[MpKey(e.index, e.b == n)] = meet[i]; ref float at = ref (e.a == n ? t.atA : t.atB)[e.index]; if (need[i] >= at - 0.05f) continue;
                    if (MpLog.Count < 4000) MpLog.Add($"n{n} e{e.index} '{e.name}' {at:0.0} -> {need[i]:0.0} (plan {m.left:0.0} | {m.right:0.0}, edge lines meet at {meet[i].x:0.0} | {meet[i].y:0.0})"); Mp.moved++; Mp.metres += at - need[i]; at = need[i];
                }
            }
            Debug.Log($"[Mouths] {Mp.nodes} junction nodes without a surveyed patch: {Mp.moved} of {Mp.arms} planned arms moved in, {(Mp.moved > 0 ? Mp.metres / Mp.moved : 0):0.0} m on average; {Mp.corners} corners, {Mp.atMin} at the smallest radius; {Mp.patched} nodes left to their patch");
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
