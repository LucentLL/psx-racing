using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  THE CROSSWALK AND THE STOP LINE STAND AT THE CORNER, WHERE THE PHOTO HAS THEM (LANES-144, 12-25; PSX_CITY_CWATPHOTO, PSX_CITY_SLIPCROSS; 0: as PC143)
    //  Old Statesville Road at Statesville Road, n12190 (MEDIANS' find): crosswalk and stop line stood 95 ft too far up the street, the median stopped
    //  behind them, the middle of the junction was a bare field and its asphalt ended in steps. The photo's record was right (12.3 m from the node).
    //  CAUSE: CpNearest let a crosswalk come no nearer than the arm's mouth unless the arm is in the photo's mouth plan, and that plan knows 116 arms in
    //  the city. At a junction with a sharp corner or a slip lane the rule's mouth lies far out (28 m here), and the one straight line over both halves
    //  went out with it. The stop bar then stood 43 m up a piece of 54 m, too far for the seam of the asphalt (SpSeamAt), which fell to the two mouths.
    //  PSX_CITY_CWATPHOTO=1: the nearest place is where our own roads leave each side of the arm clear (ScMeet); the bars on the junction's paving are
    //  CpFanPaint's, as for a planned arm. The seam and the median's nose follow the stop bar by themselves.
    //  PSX_CITY_SLIPCROSS=1: an arm that begins at a slip lane's joint, with the photo's record on the piece between it and the crossing, stands on that
    //  piece (never without a record: that would be a guess); and a slip lane beside a crosswalk the photo has gets its own short one to the island.
    // ======================================================================
    public static partial class CitySignals
    {
        static readonly bool cwAtPhotoSet = System.Environment.GetEnvironmentVariable("PSX_CITY_CWATPHOTO") != "0"; public static bool CwAtPhotoOn => cwAtPhotoSet && !scOld;
        static readonly bool slipCrossSet = System.Environment.GetEnvironmentVariable("PSX_CITY_SLIPCROSS") != "0"; public static bool SlipCrossOn => slipCrossSet && !scOld;
        const float ScMaxM = 110f, ScRuleRoomM = 14f;
        /// <summary>PSX_CITY_ONEMOUTH=1 (OFF since 12-25, 21:40: it carried the crosswalk of University City Boulevard at n5447 into the open junction, where the photo has none, and took Sharon Road's at n12142; to be looked at place by place): an arm the photo has no record of stands its crosswalk and its stop line by the same place too: where our own roads leave each side of it clear, not at the far end of the corner's curve.
        /// PSX_CITY_CWBLIND=1 (tools only): the photo's records are not used, only compared: how good the rule is where nobody read a photo.</summary>
        static readonly bool oneMouthSet = System.Environment.GetEnvironmentVariable("PSX_CITY_ONEMOUTH") == "1"; public static bool OneMouthOn => oneMouthSet && !scOld;
        /// <summary>Junctions that keep the crosswalks and stop lines they had before these three rules, by their place (while such a junction is decided the rules are off): Statesville Road at n14105, a building site in the photo, where
        /// the arm between two nodes is 16 m long, the new stop line had no room on it and the whole junction lost its signal.</summary>
        static readonly Vector2[] scOldAt = { new Vector2(-3437.2f, 25210.8f) };
        static bool scOld;
        static bool ScNamed(CityMap map, List<int> ns, Vector2[] at) { foreach (int n in ns) foreach (var p in at) if (Vector2.Distance(map.nodes[n], p) < 3f) return true; return false; }
        /// <summary>Lanes with a map line of their own that run straight on over the crossing, no slip lanes: North Davidson Street at East 11th (n11521).</summary>
        static readonly Vector2[] scStraightAt = { new Vector2(-1156.7f, 4856.9f) };
        static readonly bool ScBlind = System.Environment.GetEnvironmentVariable("PSX_CITY_CWBLIND") == "1"; static Dictionary<int, CpPlan> cpReal;
        /// <summary>How far behind the crossing road's edge a crosswalk stands where nobody read a photo: the middle of the 1,230 the photo shows at junctions without a surveyed outline
        /// (10 ft behind the edge where the corner's curve is long; 20 ft where the drawn mouth lies less than 10 ft behind the edge).</summary>
        static float ScOutM(float mouth, float meet) => mouth - meet < 3f ? 6f : 3f;
        static float ScBarOutM(float mouth, float meet) => Mathf.Min(mouth - meet + StopBackM, 9f);   // (the middle of the photo's 208 stop lines without a crosswalk: 32 ft behind the edge)
        static void ScCorners(CityMap map, List<CpArm> L)
        {
            for (int i = 0; i < L.Count; i++)
            {
                var a = L[i]; if (CityMeshes.CpPatched(map, a.node) || CityMeshes.MouthPlanOn && CityMeshes.MpArmMeet(a.e, a.node, out _)) continue; if (cpPlan != null && cpPlan.TryGetValue((int)a.key, out var q) && q.state == 2) continue;
                if (!ScMeet(map, a, out float l, out float r)) continue; float md = scMid, add = ScOutM(a.mouth, Mathf.Max(md, Mathf.Max(l, r))) - CrossInsetM; a.cl = l + add; a.cr = r + add; a.cm = md + add; L[i] = a; Sc.corners++;
            }
        }
        /// <summary>How far out from the node a road is clear of every other road of its signal, over its whole width.</summary>
        static bool ScClearAt(CityMap map, CityMeshes.Trims trims, CityMap.Edge e, int n, out float clear)
        {
            clear = trims.TrimAt(e, n); if (scNs == null || clear < 1.5f || !scNs.Contains(n)) return false; bool atA = e.a == n; var a = new CpArm { e = e, node = n, atA = atA, arrives = true, mouth = clear, key = ((long)e.index << 1) | (atA ? 0L : 1L) };
            float s3 = Mathf.Clamp(atA ? clear + 3f : e.length - clear - 3f, 0f, e.length); LineModel.Extents(e, s3, out float em, out float ep); a.el = atA ? ep : em; a.er = atA ? em : ep; if (!ScMeet(map, a, out float l, out float r)) return false; clear = Mathf.Max(scMid, Mathf.Max(l, r)); return true;
        }
        /// <summary>(tools) every stop line the photo has without a crosswalk: edge, node, road, the photo's place, ours, the mouth.</summary>
        public static readonly List<string> ScBars = new List<string>();
        static void ScBarAt(CityMap map, CityMap.Edge e, int n, float m, float back)
        {
            var P = ScBlind ? cpReal : cpPlan; if (P == null || !P.TryGetValue(e.index << 1 | (e.b == n ? 1 : 0), out var q) || q.state != 1 || q.d0 <= 0f) return;
            ScBars.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}\t{1}\t{2}\t{3:0.0}\t{4:0.0}\t{5:0.0}\t{6}", e.index, n, e.name, q.d0, m + back, m, CityMeshes.CpPatched(map, n) ? "patch" : CityMeshes.MpArmMeet(e, n, out _) ? "mouth plan" : "rule"));
        }
        /// <summary>PSX_CITY_PHOTOWALKS (0: as PC143): where the map names no signal and the warrants set one, the photo's crosswalks were not asked (228 crosswalks of the photo were not laid, Randolph Road, Central Avenue, North Tryon Street among
        /// them). A crosswalk on any arm in the photo and the junction is treated like every other signal.</summary>
        public static readonly bool PhotoWalksOn = System.Environment.GetEnvironmentVariable("PSX_CITY_PHOTOWALKS") != "0";
        static bool CpPhotoWalks(CityMap map, List<int> ns, int[] inCluster, int root)
        {
            if (!PhotoWalksOn || !CityMeshes.CrossPlanOn || !CityMeshes.DotMarksOn) return false; CpLoad(map); if (cpPlan == null) return false;
            foreach (int n in ns) foreach (int ei in map.nodeEdges[n]) { var e = map.edges[ei]; if (e.a == e.b || e.link || inCluster[e.a == n ? e.b : e.a] == root) continue; if (cpPlan.TryGetValue(ei << 1 | (e.a == n ? 0 : 1), out var q) && q.state == 2) return true; }
            return false;
        }
        /// <summary>A left-turn lane with a map line of its own (through the median of a divided road) ends at a node inside the crossing, and its stop line stood there, alone between the crosswalks (Ballantyne Commons Parkway
        /// at Johnston Road, n5852). It stands behind the line of the crosswalk on the road beside it, carried across. False: the lane is too short for it (the road's own stop line stands there).</summary>
        static bool ScLinkBar(CityMap map, CityMeshes.Trims trims, CityMap.Edge e, int n, ref float stopBack)
        {
            if (!OneMouthOn || !e.link || !e.oneway || e.b != n || scNs == null || !scNs.Contains(n)) return true; float trim = trims.TrimAt(e, n), d0 = trim + stopBack; bool moved = false;
            for (float d = d0; ; d += 0.25f)
            {
                if (d > e.length - 1.5f) { if (!moved) return true; Sc.linkBarsGone++; ScSay($"n{n} link e{e.index}: its stop line would stand between the crosswalks, no room behind: not painted"); return false; }
                float s = e.length - d; var p = e.PointAt(s); var u = -e.TangentAt(s); float best = 14f; bool inside = false;
                foreach (int m in scNs) foreach (int ei in map.nodeEdges[m])
                {
                    var o = map.edges[ei]; if (ei == e.index || o.a == o.b || o.link) continue; bool atA = o.a == m; if (!cpOv.TryGetValue(((long)ei << 1) | (atA ? 0L : 1L), out var w) || !w.has) continue;
                    CityElevation.ProjectOn(o, p, out float so); var uo = o.TangentAt(so) * (atA ? 1f : -1f); if (Vector2.Dot(uo, u) < 0.8f) continue; float dn = atA ? so : o.length - so; var r = new Vector2(uo.y, -uo.x); var v = p - o.PointAt(so); float x = Vector2.Dot(v, r), y = Vector2.Dot(v, uo);
                    LineModel.Extents(o, so, out float em, out float ep); float beside = Mathf.Max(0f, x > 0f ? x - (atA ? em : ep) : -x - (atA ? ep : em)); if (beside >= best) continue; best = beside; inside = dn + y < w.d0 + w.depth + w.k * x + StopBackM + 0.5f * BarM - 0.1f;
                }
                if (best >= 14f || !inside) { if (moved) { stopBack = d - trim; Sc.linkBars++; ScSay($"n{n} link e{e.index}: stop line {d - d0:0.0} m out, behind the crosswalk beside it"); } return true; }
                moved = true;
            }
        }
        public struct ScTally { public int joints, moved, byPhoto, byRule, ownPhoto, noRoom, inside, slips, slipsNoRoom, slipsPhoto, apart, corners, falseSlant, guessed, linkBars, linkBarsGone, slipSignals; }
        public static ScTally Sc; public static readonly List<string> ScLog = new List<string>();
        /// <summary>The pieces between a slip lane's joint and the crossing that carry the stop line or the crosswalk: they are roads, not the inside of the junction.</summary>
        static readonly HashSet<int> scCarry = new HashSet<int>();
        static readonly List<(int link, float s)> scSlip = new List<(int, float)>();
        static void ScClear() { Sc = default; ScLog.Clear(); ScPlace.Clear(); ScPairs.Clear(); ScBars.Clear(); scHeld.Clear(); scCarry.Clear(); }
        static void ScSay(string s) { if (ScLog.Count < 3000) ScLog.Add(s); }

        /// <summary>The road on from an arm's joint towards the crossing, inside the same junction (null: none).</summary>
        static CityMap.Edge ScOnward(CityMap map, int[] inCluster, int root, CpArm x)
        {
            CityMap.Edge best = null; float bd = -0.85f;
            foreach (int fi in map.nodeEdges[x.node])
            {
                var f = map.edges[fi]; if (fi == x.e.index || f.a == f.b || f.link || f.tunnel || f.length > ScMaxM || inCluster[f.a] != root || inCluster[f.b] != root || f.oneway != x.e.oneway) continue;
                if (f.oneway && (f.a == x.node) != x.arrives) continue; bool fa = f.a == x.node; var t = f.TangentAt(fa ? Mathf.Min(1f, f.length) : Mathf.Max(0f, f.length - 1f)) * (fa ? 1f : -1f);
                float d = Vector2.Dot(t, x.u); if (d < bd) { bd = d; best = f; }
            }
            return best;
        }
        /// <summary>The slip lanes at an arm's joint: they leave the traffic that arrives, or run into the half that leaves.</summary>
        static void ScSlipsAt(CityMap map, CpArm x, List<int> into)
        {
            into.Clear(); foreach (int oi in map.nodeEdges[x.node]) { var o = map.edges[oi]; if (o.link && o.oneway && o.a != o.b && !o.tunnel && o.cls < 5 && ((x.arrives && o.a == x.node) || ((!x.e.oneway || !x.arrives) && o.b == x.node))) into.Add(oi); }
        }
        static readonly List<int> scAt = new List<int>(4);

        /// <summary>Every arm that begins at a slip lane's joint moves in to the piece before the crossing, where the photo has its crosswalk or stop line there, or, without a record on
        /// either piece, where that piece has room for both.</summary>
        static void ScMoveIn(CityMap map, CityMeshes.Trims trims, List<int> ns, int[] inCluster, int root, List<CpArm> L)
        {
            scSlip.Clear(); if (cpPlan == null) return;
            for (int i = 0; i < L.Count; i++)
            {
                for (int hop = 0; hop < 3; hop++)
                {
                    var x = L[i]; ScSlipsAt(map, x, scAt); if (scAt.Count == 0) break; var f = ScOnward(map, inCluster, root, x); if (f == null) break; if (hop == 0) Sc.joints++;
                    string at = $"n{x.node} ({map.nodes[x.node].x:0},{map.nodes[x.node].y:0}) {x.e.name} e{x.e.index} -> e{f.index} {f.length:0} m";
                    if (cpPlan.TryGetValue((int)x.key, out var own) && own.state == 2) { Sc.ownPhoto++; ScSay(at + ": the photo has its crosswalk behind the slip lane"); break; }
                    int n2 = f.a == x.node ? f.b : f.a; bool atA = f.a == n2; long key = ((long)f.index << 1) | (atA ? 0L : 1L); bool rec = cpPlan.TryGetValue((int)key, out var q), photo = rec && (q.state == 2 || q.state == 1 && q.d0 > 0f);
                    if (trims.Internal(f.index)) { Sc.inside++; ScSay(at + ": the piece is drawn as the junction's own surface" + (photo ? " (the photo has a record there)" : "")); break; }
                    if (!photo) { Sc.byRule++; ScSay(at + ": no record on either piece, left as it is"); break; }
                    var z = new CpArm { e = f, node = n2, atA = atA, arrives = x.arrives, key = key }; float m = trims.TrimAt(f, n2); if (m < 0.5f || !trims.patch[n2]) m = CpClear(map, ns, z, 0.5f); if (m < 0f) m = trims.TrimAt(f, n2); m = Mathf.Max(0.5f, m);
                    float need = photo ? (q.state == 2 ? q.d0 + q.depth + (x.arrives ? StopBackM + BarM + 1f : 1f) : q.d0 + 1f) : m + ScRuleRoomM;
                    if (need > f.length - 1.5f) { Sc.noRoom++; ScSay(at + $": no room on it ({need:0.0} of {f.length:0.0} m)" + (photo ? " for the photo's line" : "")); break; }
                    float cN = atA ? m + CrossInsetM : f.length - m - CrossInsetM, cF = atA ? cN + CrossWideM : cN - CrossWideM; bool walk = DotArmWalks(map, f, n2, cN, cF); z.today = x.today || walk && CrosswalkFits(map, trims, f, n2); z.narrow = x.narrow;
                    z.mouth = m; float s3 = Mathf.Clamp(atA ? m + 3f : f.length - m - 3f, 0f, f.length); LineModel.Extents(f, s3, out float em, out float ep); z.el = atA ? ep : em; z.er = atA ? em : ep;
                    z.P = CpAt(z, m); z.u = f.TangentAt(s3) * (atA ? 1f : -1f); z.r = new Vector2(z.u.y, -z.u.x); z.room = f.length - 1.5f;
                    cpIn.Remove(x.key); cpIn.Add(z.key); cpOut.Add(x.key); cpOv[x.key] = new CpWalk { has = false, twin = -1 }; scCarry.Add(f.index); L[i] = z;
                    Sc.moved++; Sc.byPhoto++; ScSay(at + $": moved in, the photo's line {q.d0:0.0} m out");
                }
            }
        }

        /// <summary>(ONEMOUTH) The crosswalk the photo shows on a slip lane lies back from its end, on the way to the island: it says nothing of a stop line where the lane runs into the street (South Boulevard at Woodlawn: a short line alone in the middle of the lanes that leave).</summary>
        static bool ScOwnWalk(CityMap.Edge e, CpPlan q) => OneMouthOn && e.link && e.oneway && e.length < 120f && q.d0 >= 6f && q.d0 + q.depth < e.length - 2f;
        /// <summary>Not every lane with a map line of its own and a crosswalk before its end is a slip lane that yields: two lanes turning right side by side wait at a stop line for their signal (Fairview Road n5267, South Boulevard
        /// n6584: the cars stand there in the photo), and a turn lane right beside its road waits with it (North Davidson Street at East 11th, n11521). Their line stands behind their own crosswalk.</summary>
        static bool ScSignalSlip(CityMap map, CityMeshes.Trims trims, CityMap.Edge e, int n, out float back)
        {
            back = 0f; if (!OneMouthOn || e.b != n || scNs == null || !scNs.Contains(n) || cpPlan == null || !cpPlan.TryGetValue(e.index << 1 | 1, out var q) || q.state != 2 || !ScOwnWalk(e, q)) return false;
            float d = q.d0 + 0.5f * q.depth + 0.5f * CrossWideM + StopBackM + 0.5f * BarM + Mathf.Abs(Mathf.Clamp(q.k, -0.8f, 0.8f)) * 0.5f * e.width; if (d > e.length - 1.5f) return false; bool keep = e.lanes >= 2 || ScNamed(map, new List<int> { n }, scStraightAt);
            if (!keep)
            {
                float s = e.length - d; var p = e.PointAt(s); var u = -e.TangentAt(s);
                foreach (int m in scNs) foreach (int ei in map.nodeEdges[m])
                {
                    var o = map.edges[ei]; if (keep || ei == e.index || o.a == o.b || o.link || o.tunnel) continue; bool atA = o.a == m; if (o.oneway && atA) continue;
                    CityElevation.ProjectOn(o, p, out float so); if (so < 0.5f || so > o.length - 0.5f) continue; var uo = o.TangentAt(so) * (atA ? 1f : -1f); if (Vector2.Dot(uo, u) < 0.96f) continue;
                    if (CityMeshes.CpDistTo(o, p) < o.HalfMax + 0.5f * e.width + 1.5f) keep = true;
                }
            }
            if (!keep) return false; back = d - trims.TrimAt(e, n); return true;
        }
        /// <summary>The slip lane's own crosswalk to the island, square across it, in the middle of the part that lies clear of the roads beside it.</summary>
        static void ScSlipWalks(CityMap map, List<CpArm> L)
        {
            scSlip.Clear(); if (cpPlan == null) return;   // (a player or a tool without the crosswalk plan, or with another road file's)
            for (int i = 0; i < L.Count; i++)
            {
                var z = L[i]; if (!z.arrives || !cpOv.TryGetValue(z.key, out var w0) || !w0.has || !cpPlan.TryGetValue((int)z.key, out var q) || q.state != 2) continue;
                foreach (int nd in new[] { z.node, z.atA ? z.e.b : z.e.a })
                {
                    if (nd != z.node && z.e.length > ScMaxM) continue;
                    foreach (int oi in map.nodeEdges[nd])
                    {
                        var o = map.edges[oi]; if (!o.link || !o.oneway || o.a != nd || o.a == o.b || o.tunnel || o.cls >= 5 || o.length > 120f || oi == z.e.index) continue; var end = map.nodes[o.b] - map.nodes[nd];
                        if (Vector2.Dot(end, z.r) > -3f) continue;                                    // (z.r: to the right of the way OUT; the arriving traffic's right is the other side)
                        if (Vector2.Distance(map.nodes[o.b], map.nodes[z.node]) > 70f) continue; scSlip.Add((oi, i));
                    }
                }
            }
            if (OneMouthOn && scNs != null && cpPlan != null) foreach (int n in scNs) foreach (int oi in map.nodeEdges[n])   // ...the photo's own place first
            {
                var o = map.edges[oi]; if (o.b != n || o.a == o.b || o.tunnel || crosswalkSlip.Contains(oi) || !cpPlan.TryGetValue(oi << 1 | 1, out var q) || q.state != 2 || !ScOwnWalk(o, q) || !CpMerges(map, o, n)) continue;
                float mid = o.length - q.d0 - 0.5f * q.depth, h = 0.5f * CrossWideM; if (o.ElevatedAt(mid) || mid - h - StopBackM < 0.5f) continue; crosswalkSlip.Add(oi); Sc.slips++; Sc.slipsPhoto++;
                cwPending.Add(new Crosswalk { edge = oi, node = o.b, sNear = mid + h, sFar = mid - h, sStop = mid - h - StopBackM, k = -Mathf.Clamp(q.k, -0.8f, 0.8f), twin = -1 });
            }
            foreach (var (li, ai) in scSlip)
            {
                var arm = L[(int)ai]; if (!cpOv.TryGetValue(arm.key, out var w) || !w.has) continue; var o = map.edges[li]; if (crosswalkSlip.Contains(li)) continue; float a = -1f, b = -1f, ba = 0f, bb = -1f;
                for (float s = 2f; s <= o.length - 2f; s += 0.5f)
                {
                    var p = o.PointAt(s); bool ok = !o.ElevatedAt(s); if (ok) foreach (int nd in new[] { o.a, o.b, arm.node }) { foreach (int k in map.nodeEdges[nd]) { var e = map.edges[k]; if (k == li || e.a == e.b) continue; if (CityMeshes.CpDistTo(e, p) < e.HalfMax + 0.5f * o.width + 0.3f) { ok = false; break; } } if (!ok) break; }
                    if (ok) { if (a < 0f) a = s; b = s; if (b - a > bb - ba) { ba = a; bb = b; } } else a = -1f;
                }
                if (bb - ba < CrossWideM + 0.5f) { Sc.slipsNoRoom++; ScSay($"slip e{li}: {Mathf.Max(0f, bb - ba):0.0} m clear, no crosswalk"); continue; }
                float mid = 0.5f * (ba + bb), h = 0.5f * CrossWideM; crosswalkSlip.Add(li); Sc.slips++;
                cwPending.Add(new Crosswalk { edge = li, node = o.b, sNear = mid + h, sFar = mid - h, sStop = mid - h - StopBackM, k = 0f, twin = -1 });
            }
        }
        // ---- the nearest place of an arm's crosswalk on our own roads ----
        const float ScApartM = 6f, ScOverM = 1f;   // (ScOverM: the end of a crosswalk the photo has may reach this far over the crossing road's edge as we draw it)
        static List<int> scNs;
        /// <summary>The distance between two short lines on the ground (0: they cross).</summary>
        static float SegGap(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            float X(Vector2 u, Vector2 v) => u.x * v.y - u.y * v.x; Vector2 r = b - a, q = d - c; float den = X(r, q);
            if (Mathf.Abs(den) > 1e-6f) { float t = X(c - a, q) / den, u = X(c - a, r) / den; if (t >= 0f && t <= 1f && u >= 0f && u <= 1f) return 0f; }
            float P(Vector2 p, Vector2 m, Vector2 n) { var w = n - m; float l = w.sqrMagnitude, k = l > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - m, w) / l) : 0f; return Vector2.Distance(p, m + w * k); }
            return Mathf.Min(Mathf.Min(P(a, c, d), P(b, c, d)), Mathf.Min(P(c, a, b), P(d, a, b)));
        }
        /// <summary>(tools) how far in each side of an arm is clear, and which road ends it there (-1: none, it is clear down to the node).</summary>
        static readonly Dictionary<long, (float l, float r, int bl, int br, float m)> scHeld = new Dictionary<long, (float, float, int, int, float)>();
        /// <summary>The same for the arm's middle, by the last ScMeet: a road that crosses at an angle ends one side far out and the other near the node; a crosswalk along that road needs its own slant, not the farther side's place for both.</summary>
        static float scMid;
        /// <summary>Does this point lie on the road as drawn there (its own edges at that place, 0.2 m to spare)?</summary>
        internal static bool ScOn(CityMap.Edge o, Vector2 p, float over = 0f)
        {
            if (CityMeshes.CpDistTo(o, p) > o.HalfMax + 0.2f) return false; CityElevation.ProjectOn(o, p, out float s); var c = o.PointAt(s); var t = o.TangentAt(s); LineModel.Extents(o, s, out float em, out float ep);
            return Vector2.Distance(p, c) < (Vector2.Dot(p - c, new Vector2(-t.y, t.x)) >= 0f ? ep : em) + 0.2f - over;
        }
        /// <summary>How far in towards the node each side of the arm is still clear of every other road of the junction, metres out from the node; never farther out than its mouth.</summary>
        static bool ScMeet(CityMap map, CpArm h, out float left, out float right, float over = 0f)
        {
            left = right = scMid = h.mouth; if (scNs == null) return false; int bL = -1, bR = -1;
            for (int side = 0; side < 3; side++)
            {
                float half = side == 0 ? -h.el : side == 1 ? h.er : 0f, best = h.mouth;
                for (float d = h.mouth - 0.5f; d >= 1f; d -= 0.5f)
                {
                    float s = Mathf.Clamp(h.atA ? d : h.e.length - d, 0f, h.e.length); var p = h.e.PointAt(s); var t = h.e.TangentAt(s); if (!h.atA) t = -t; var q = p + new Vector2(t.y, -t.x) * half; int by = -1;
                    foreach (int n in scNs)
                    {
                        foreach (int oi in map.nodeEdges[n])
                        {
                            var o = map.edges[oi]; if (oi == h.e.index || o.a == o.b || CpBranch(h.e, o, h.node)) continue;
                            if (o.link && o.oneway && o.length < 120f) continue;                                                                // (a slip lane runs behind its island)
                            float dot = Vector2.Dot(o.a == n ? o.TangentAt(0f) : -o.TangentAt(o.length), t); if (dot < -0.85f) continue;           // (the road straight on from here)
                            if (dot > 0.8f && o.name == h.e.name && !string.IsNullOrEmpty(o.name)) continue;                                  // (its own other half)
                            if (ScOn(o, q, over)) { by = oi; break; }
                        }
                        if (by >= 0) break;
                    }
                    if (by >= 0) { if (side == 0) bL = by; else if (side == 1) bR = by; break; } best = d;
                }
                if (side == 0) left = best; else if (side == 1) right = best; else scMid = best;
            }
            scHeld[h.key] = (left, right, bL, bR, scMid);
            return Mathf.Max(scMid, Mathf.Min(left, right)) < h.mouth - 0.25f || Mathf.Max(left, right) < h.mouth - 0.25f;
        }
        /// <summary>(tools) every arm with a crosswalk in the photo: edge, node, the photo's place, ours, both metres out from the node; its mouth; what kind of junction. No place: -1.</summary>
        public static readonly List<string> ScPlace = new List<string>();
        static void ScPlaced(CityMap map, CityMeshes.Trims trims, List<CpArm> L)
        {
            var P = ScBlind ? cpReal : cpPlan; if (P == null) return; foreach (var a in L)
            {
                if (!P.TryGetValue((int)a.key, out var q) || q.state != 2) continue; bool has = cpOv.TryGetValue(a.key, out var w) && w.has;
                ScPlace.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}\t{1}\t{2}\t{3:0.0}\t{4:0.0}\t{5:0.0}\t{6}\t{7}\t{8:0}\t{9:0}\t{10:0}\t{11}", a.e.index, a.node, a.e.name, q.d0, has ? w.d0 : -1f, a.mouth, CityMeshes.CpPatched(map, a.node) ? "patch" : CityMeshes.MpArmMeet(a.e, a.node, out _) ? "mouth plan" : "rule", a.arrives ? "in" : "out", a.e.length, a.P.x, a.P.y, scHeld.TryGetValue(a.key, out var hb) ? $"left {hb.l:0.0} by {hb.bl}, right {hb.r:0.0} by {hb.br}, half {a.el:0.0} {a.er:0.0}, k {q.k:0.00}, mid {hb.m:0.0}" : ""));
            }
        }
        /// <summary>(tools) every divided road's two halves at a signal: edge, node, the photo's record (-9 none, -1 no crosswalk there), ours, mouth; the same for the other half; how far the two lines stand apart along the road, midway between the halves.</summary>
        public static readonly List<string> ScPairs = new List<string>();
        static void ScPaired(CpArm a, CpArm b)
        {
            string One(CpArm h, out CpWalk w) { bool has = cpOv.TryGetValue(h.key, out w) && w.has; if (!has) w = default; var P = ScBlind ? cpReal : cpPlan; float ph = P != null && P.TryGetValue((int)h.key, out var q) && q.state != 0 ? q.state == 2 ? q.d0 : q.state == 3 ? -3f : -1f : -9f; return string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}\t{1}\t{2:0.0}\t{3:0.0}\t{4:0.0}", h.e.index, h.node, ph, has ? w.d0 : -1f, h.mouth); }
            string A = One(a, out var wa), B = One(b, out var wb); float gap = -1f, wide = Mathf.Abs(Vector2.Dot(b.P - a.P, a.r)) - 0.5f * (a.el + a.er + b.el + b.er);
            if (wa.has && wb.has) { bool right = Vector2.Dot(b.P - a.P, a.r) > 0f; float xa = right ? a.er : -a.el, xb = right ? -b.el : b.er; var pa = CpAt(a, wa.d0 + wa.k * xa) + a.r * xa; var pb = CpAt(b, wb.d0 + wb.k * xb) + b.r * xb; gap = Mathf.Abs(Vector2.Dot(pb - pa, a.u)); }
            ScPairs.Add(a.e.name + "\t" + A + "\t" + B + string.Format(System.Globalization.CultureInfo.InvariantCulture, "\t{0:0.0}\t{1:0.0}\t{2:0}\t{3:0}", gap, wide, a.P.x, a.P.y));
        }
        /// <summary>(tools) every arrow and word before a stop line: edge, node, road, what, from and to, how far its near end stands behind the stop bar (negative: on or past the bar), the least room to the lane lines on its left and right (negative: a line runs through it).</summary>
        public static List<string> ArrowPlaces(CityMap map)
        {
            var L = new List<string>(); var inv = System.Globalization.CultureInfo.InvariantCulture; var at = new List<LineModel.LineAt>(16);
            foreach (var j in junctions) foreach (var a in j.approaches)
            {
                var e = map.edges[a.edge]; var ms = CityMeshes.MarksOf(a.edge); if (CityMeshes.FanArrows.TryGetValue(a.node, out var fa)) { ms = ms == null ? new List<CityMeshes.PaintMark>() : new List<CityMeshes.PaintMark>(ms); foreach (var q in fa) if (q.edge == a.edge) ms.Add(q); } if (ms == null) continue; bool toB = e.b == a.node;
                foreach (var m in ms)
                {
                    if (m.style != CityMeshes.MkGlyph || m.pieces == null || m.pieces.Count == 0 || m.yellow || m.what == null || !(m.what.Contains("turn") || m.what.Contains("bay") || m.what.Contains("pocket") || m.what.Contains("lane-use"))) continue;
                    float mid = 0.5f * (m.s0 + m.s1); if (Mathf.Abs(mid - a.sStop) > 90f) continue; var tg = e.TangentAt(mid); if (!toB) tg = -tg; float h = Mathf.Repeat(Mathf.Atan2(tg.x, tg.y) * Mathf.Rad2Deg, 360f); if (m.hdg >= 0f && Mathf.Abs(Mathf.DeltaAngle(h, m.hdg)) > 60f) continue;
                    float gap = toB ? a.sStop - 0.5f * BarM - m.s1 : m.s0 - a.sStop - 0.5f * BarM, ml = 99f, mr = 99f; bool cut = false;
                    foreach (var pc in m.pieces)
                    {
                        float lo = float.MaxValue, hi = float.MinValue, s0 = float.MaxValue, s1 = float.MinValue; foreach (var v in pc) { lo = Mathf.Min(lo, v.x); hi = Mathf.Max(hi, v.x); s0 = Mathf.Min(s0, v.y); s1 = Mathf.Max(s1, v.y); }
                        LineModel.LinesAt(e, Mathf.Clamp(0.5f * (s0 + s1), 0f, e.length), at); float c = 0.5f * (lo + hi);
                        foreach (var l in at) { if (l.lat > lo + 0.02f && l.lat < hi - 0.02f) { cut = true; float o = -Mathf.Min(l.lat - lo, hi - l.lat); if (l.lat > c) ml = Mathf.Min(ml, o); else mr = Mathf.Min(mr, o); } else if (l.lat >= hi - 0.02f) ml = Mathf.Min(ml, l.lat - hi); else mr = Mathf.Min(mr, lo - l.lat); }
                    }
                    L.Add(string.Format(inv, "{0}\t{1}\t{2}\t{3}\t{4:0.0}\t{5:0.0}\t{6:0.00}\t{7:0.00}\t{8:0.00}\t{9}\t{10}\t{11:0}\t{12:0}", e.index, a.node, e.name, m.what, m.s0, m.s1, gap, ml, mr, cut ? "cut" : "clear", j.signal ? "signal" : "stop", a.at.x, a.at.y));
                }
            }
            return L;
        }
        /// <summary>(tools) both ends of every crosswalk, for whoever places walk signals or push buttons there: edge, node, signal (its number), road, end (left or right of a->b), the point on the pavement's edge in the middle of
        /// the crosswalk's width (x, height, z), the compass heading from that end across the road, the crosswalk's width and length, and slip (1: a slip lane's own).</summary>
        public static List<string> CrosswalkEnds(CityMap map, CityMeshes.Trims trims)
        {
            var L = new List<string>(); var inv = System.Globalization.CultureInfo.InvariantCulture; Ensure(map, trims);
            foreach (var cw in crosswalks)
            {
                var e = map.edges[cw.edge]; float sm = Mathf.Clamp(0.5f * (cw.sNear + cw.sFar), 0f, e.length); var c = e.PointAt(sm); var t = e.TangentAt(sm); var left = new Vector2(-t.y, t.x); LineModel.Extents(e, sm, out float em, out float ep); float wide = Mathf.Abs(cw.sFar - cw.sNear) / Mathf.Sqrt(1f + cw.k * cw.k);
                Vector2 pl = c + left * ep + t * (cw.k * ep), pr = c - left * em - t * (cw.k * em); float len = Vector2.Distance(pl, pr);
                for (int i = 0; i < 2; i++) { var p = i == 0 ? pl : pr; var o = i == 0 ? pr : pl; float s = Mathf.Clamp(sm + cw.k * (i == 0 ? ep : -em), 0f, e.length); L.Add(string.Format(inv, "{0}\t{1}\t{2}\t{3}\t{4}\t{5:0.00}\t{6:0.00}\t{7:0.00}\t{8:0.0}\t{9:0.0}\t{10:0.0}\t{11}", cw.edge, cw.node, cw.junction, e.name, i == 0 ? "left" : "right", p.x, e.YAt(s), p.y, Mathf.Repeat(Mathf.Atan2(o.x - p.x, o.y - p.y) * Mathf.Rad2Deg, 360f), wide, len, crosswalkSlip.Contains(cw.edge) ? 1 : 0)); }
            }
            return L;
        }
        /// <summary>(tools) every signal of the city as it is built, without the houses: per approach its heads in the driver's view, what carries them (How* bits) and how far past the stop line the nearest and the farthest
        /// one hangs (MUTCD: 40 to 180 ft); per pole how far its foot stands from the nearest crosswalk's strip (0: on it) and from that crosswalk's nearer end.</summary>
        public static List<string> SignalPlaces(CityMap map, CityMeshes.Trims trims)
        {
            var L = new List<string>(); var inv = System.Globalization.CultureInfo.InvariantCulture; Ensure(map, trims); var none = new Dictionary<long, List<CityBuildings.B>>(); 
            foreach (var tile in Tiles(map, trims))
            {
                int tx = tile.x, tz = tile.y; if (!byTile.TryGetValue(Key(tx, tz), out var owned)) continue;
                var st = Build(map, trims, none, null, null, tx, tz);
                foreach (var h in st.approachHeads)
                {
                    Junction j = null; foreach (var q in owned) if (q.id == h.junction) j = q; if (j == null || h.approach >= j.approaches.Count) continue; var a = j.approaches[h.approach]; float lo = 999f, hi = -999f;
                    foreach (var q in st.heads) { if (Vector2.Dot(q.face, a.u) > -0.9f) continue; var p = new Vector2(q.pos.x, q.pos.z); if (Mathf.Abs(Vector2.Dot(p - a.at, a.Right)) > 25f) continue; float d = AlongOf(a, p); if (d < -6f || d > 90f) continue; lo = Mathf.Min(lo, d); hi = Mathf.Max(hi, d); }
                    L.Add(string.Format(inv, "approach\t{0}\t{1}\t{2}\t{3}\t{4}\t{5}\t{6:0.0}\t{7:0.0}\t{8:0}\t{9:0}", a.edge, a.node, map.edges[a.edge].name, h.heads, h.view, h.how, lo, hi, a.at.x, a.at.y));
                }
                foreach (var (foot, top) in st.poles)
                {
                    var f = new Vector2(foot.x, foot.z); float strip = 99f, end = 99f; int edge = -1;
                    foreach (var cw in crosswalks)
                    {
                        var e = map.edges[cw.edge]; float sm = 0.5f * (cw.sNear + cw.sFar); var c = e.PointAt(sm); if ((c - f).sqrMagnitude > 3600f) continue; var t = e.TangentAt(sm); var left = new Vector2(-t.y, t.x); LineModel.Extents(e, sm, out float em, out float ep); float lat = Vector2.Dot(f - c, left), al = Vector2.Dot(f - c, t) - cw.k * Mathf.Clamp(lat, -em, ep), half = 0.5f * Mathf.Abs(cw.sFar - cw.sNear);
                        float dx = Mathf.Max(0f, Mathf.Max(lat - ep, -em - lat)), dy = Mathf.Max(0f, Mathf.Abs(al) - half), d = Mathf.Sqrt(dx * dx + dy * dy); if (d < strip) { strip = d; edge = cw.edge; }
                        end = Mathf.Min(end, Mathf.Min(Vector2.Distance(f, c + left * ep + t * (cw.k * ep)), Vector2.Distance(f, c - left * em - t * (cw.k * em))));
                    }
                    L.Add(string.Format(inv, "pole\t{0:0.0}\t{1:0.0}\t{2}\t{3:0.0}\t{4:0.0}\t{5:0.0}", foot.x, foot.z, edge, strip, end, top - foot.y));
                }
                if (st.signalJunctions > 0) L.Add($"tile\t{tx}\t{tz}\t{st.signalJunctions}\t{st.mastArms}\t{st.spanWires}\t{st.leftArms}\t{st.poleHeads}\t{st.postHeads}\t{st.refused}");
            }
            return L;
        }
        static readonly HashSet<int> crosswalkSlip = new HashSet<int>();
        /// <summary>One line for the tools' log.</summary>
        public static string ScLine() => $"[SlipCross] {(SlipCrossOn ? "on" : "off")}: {Sc.joints} arms begin at a slip lane's joint; {Sc.moved} moved in to the crossing by the photo, {Sc.byRule} without a record left as they are, {Sc.ownPhoto} stay (the photo has them there), {Sc.noRoom} no room, {Sc.inside} on the junction's own surface; {Sc.slips} slip lanes with a crosswalk ({Sc.slipsPhoto} at the photo's place), {Sc.slipsNoRoom} without room; {Sc.apart} divided roads whose halves lie far apart, a line each; {Sc.falseSlant} records not believed (in the crossing road and slanted); {Sc.guessed} signals the rule had guessed have crosswalks in the photo; {Sc.linkBars} turn lanes' stop lines moved out behind the crosswalk beside them, {Sc.linkBarsGone} without room not painted; {Sc.slipSignals} turn lanes with a crosswalk of their own keep their signal; [OneAsphalt] {(CityMeshes.OneAsphaltOn ? "on" : "off")}: {CityMeshes.OaMixed} of {CityMeshes.OaSignals} signals with more than one node wore two kinds of asphalt";
    }
}
