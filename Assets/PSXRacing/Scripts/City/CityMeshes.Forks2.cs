using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// RAMP FORKS, ROUND 2 (12-06, PSX_CITY_FORKS2; see LineModel.Forks2.cs): the rule for arrows at a split of links
    /// and freeways, and THE NOSE FILLET - the outer pavement edge of a ramp / aux zone curves from the aux lane's edge
    /// into the ramp's outer edge (a circular arc of the ramp's design radius, tangent to both) instead of turning by
    /// the ramp's angle at the nose N.
    /// </summary>
    public static partial class CityMeshes
    {
        /// <summary>(forks2) Node nd joins only links and freeways and nothing stops or signals there: a split or a
        /// merge of ramps / freeways, where no lane turns.</summary>
        public static bool FreewayOnlyNode(CityMap map, Trims t, int nd)
        {
            foreach (int ei in map.nodeEdges[nd])
            {
                var x = map.edges[ei];
                if (x.a == x.b) continue;
                if (!FreewayLike(x)) return false;
            }
            return CitySignals.ControlAt(map, t, nd, -1, -1, out _) == 0;
        }

        /// <summary>The last NoseFillets: zones looked at (not turn bays), fillets laid, why the rest were left.</summary>
        public static int FilZones, FilMade, FilBays;
        public static float FilMaxD, FilMaxT, FilMs;
        public static readonly SortedDictionary<string, int> FilLeft = new SortedDictionary<string, int>();
        public static readonly Dictionary<string, string> FilLeftAt = new Dictionary<string, string>();

        static void FilSkip(MergeZone z, string why)
        {
            z.filSkip = why;
            FilLeft.TryGetValue(why, out int n); FilLeft[why] = n + 1;
            if (n < 4) { FilLeftAt.TryGetValue(why, out var at); FilLeftAt[why] = (at == null ? "" : at + " ") + $"n{z.node}"; }
        }

        struct FilPiece { public CityMap.Edge e; public float w0; public bool up; }
        /// <summary>The most pavement a nose fillet may add at N (m).</summary>
        public const float FilMaxOffM = 3.5f;

        /// <summary>The nose fillets of every ramp / aux zone (after the zones are applied).</summary>
        static void NoseFillets(CityMap map, Trims t)
        {
            FilZones = FilMade = FilBays = 0; FilMaxD = FilMaxT = 0f; FilLeft.Clear(); FilLeftAt.Clear();
            foreach (var z in Zones) { z.filR = z.filT = z.filD = z.filTheta = 0f; z.filSkip = null; }
            if (!LineModel.NoseFilletOn || Zones.Count == 0) return;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            // the roads near the zones' noses (40 m cells), for the clearance check
            const float C = 40f;
            long Key(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;
            var want = new HashSet<long>();
            foreach (var z in Zones)
            {
                if (z.bay) continue;
                int cx = Mathf.FloorToInt(z.endOuter.x / C), cz = Mathf.FloorToInt(z.endOuter.y / C);
                for (int i = -2; i <= 2; i++) for (int j = -2; j <= 2; j++) want.Add(Key(cx + i, cz + j));
            }
            var grid = new Dictionary<long, List<int>>();
            foreach (var e in map.edges)
            {
                if (e.a == e.b || e.pts == null) continue;
                for (int i = 0; i + 1 < e.pts.Length; i++)
                {
                    Vector2 p = e.pts[i], q = e.pts[i + 1];
                    int x0 = Mathf.FloorToInt(Mathf.Min(p.x, q.x) / C), x1 = Mathf.FloorToInt(Mathf.Max(p.x, q.x) / C);
                    int z0 = Mathf.FloorToInt(Mathf.Min(p.y, q.y) / C), z1 = Mathf.FloorToInt(Mathf.Max(p.y, q.y) / C);
                    if ((x1 - x0 + 1) * (z1 - z0 + 1) > 64) continue;
                    for (int cx = x0; cx <= x1; cx++)
                        for (int cz = z0; cz <= z1; cz++)
                        {
                            long k = Key(cx, cz);
                            if (!want.Contains(k)) continue;
                            if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<int>(8);
                            if (l.Count == 0 || l[l.Count - 1] != e.index) l.Add(e.index);
                        }
                }
            }
            var mine = new HashSet<int>(); var near = new HashSet<int>(); var pieces = new List<FilPiece>(4);
            // a MEASURED edge (road-surface stage 1) lays its lanes into its pavement as measured: none of the curve on one
            var measured = new HashSet<int>();
            var ms = RoadSurfaceOn ? JunctionMeasures.Current : null;
            if (ms != null) foreach (var em in ms.edges.Values) measured.Add(em.edge);
            // (each edge's answer once: a curb class the trims cannot settle yet is not cached, and costs a search a call)
            var walkMemo = new Dictionary<int, bool>();
            bool WalkOrMeasured(CityMap.Edge P) { if (!walkMemo.TryGetValue(P.index, out bool w)) walkMemo[P.index] = w = RoadView(() => WalkEdge(map, P)) || measured.Contains(P.index); return w; }   // (truth-1220) a fork's shape never follows PSX_CITY_SURVEYWALKS
            foreach (var z in Zones)
            {
                if (z.bay) { FilBays++; continue; }
                FilZones++;
                var H = map.edges[z.host]; var B = map.edges[z.branch];
                if (z.cutEdge < 0) { FilSkip(z, "no end section"); continue; }
                var EO = map.edges[z.cutEdge]; float sO = z.sCut;
                int nodeDir = 0;
                foreach (var c in z.cuts) if (c.edge == EO.index && c.end) nodeDir = c.nodeDir;
                if (nodeDir == 0) { FilSkip(z, "no end section"); continue; }
                if (z.hostChain == null || !z.hostChain.Walk(z.D, out _, out _, out _, out var dH)) { FilSkip(z, "host chain"); continue; }
                dH.Normalize();
                var nOut = new Vector2(-dH.y, dH.x) * z.side;
                var tE = EO.TangentAt(sO);
                var dR = nodeDir > 0 ? -tE : tE;                     // the ramp, away from the node
                float theta = Mathf.Atan2(Vector2.Dot(dR, nOut), Vector2.Dot(dR, dH)) * Mathf.Rad2Deg;
                z.filTheta = theta;
                if (theta < 1f) { FilSkip(z, theta < -1f ? "the ramp turns toward its host at N (no outer corner)" : "the edge turns under 1 deg at N"); continue; }
                if (theta > 40f) { FilSkip(z, "the ramp leaves at over 40 deg"); continue; }
                // a ramp / freeway zone only: a surface street's slip lane or fork meets its street at a junction (kerb
                // returns, crosswalks) and stays as before
                if (!FreewayLike(H) || !FreewayLike(B)) { FilSkip(z, "a surface street's zone (slip lane, fork at a junction): as before"); continue; }
                // the ramp away from the node, from sO, on through 2-arm and mitred through joints (up to 90 m)
                pieces.Clear();
                float avail = nodeDir > 0 ? sO : EO.length - sO;
                pieces.Add(new FilPiece { e = EO, w0 = nodeDir > 0 ? sO : -sO, up = nodeDir < 0 });
                int far = nodeDir > 0 ? EO.a : EO.b; var cur = EO;
                while (avail < 90f && pieces.Count < 6)
                {
                    int oi = -1;
                    if (map.nodeEdges[far].Count == 2) oi = map.nodeEdges[far][0] == cur.index ? map.nodeEdges[far][1] : map.nodeEdges[far][0];
                    else if (t.mitre[far]) oi = t.throughA[far] == cur.index ? t.throughB[far] : t.throughB[far] == cur.index ? t.throughA[far] : -1;
                    if (oi < 0) break;
                    var P = map.edges[oi];
                    if (P == cur || P.a == P.b) break;
                    bool up = P.a == far;
                    pieces.Add(new FilPiece { e = P, w0 = up ? avail : avail + P.length, up = up });
                    avail += P.length; far = up ? P.b : P.a; cur = P;
                }
                // THE BRANCH'S OWN DESIGN RADIUS: its tightest curve the same way over its first 80 m (20 m windows),
                // held between the 25 mph minimum and the minimum radius of its design speed
                Vector2 DirAt(float w)
                {
                    foreach (var pc in pieces)
                    {
                        float s = pc.up ? w - pc.w0 : pc.w0 - w;
                        if (s < -1e-3f || s > pc.e.length + 1e-3f) continue;
                        var tg = pc.e.TangentAt(Mathf.Clamp(s, 0f, pc.e.length));
                        return pc.up ? tg : -tg;
                    }
                    return Vector2.zero;
                }
                float turnSign = Mathf.Sign(dH.x * nOut.y - dH.y * nOut.x), kMax = 0f;
                for (float w = 0f; w + 20f <= Mathf.Min(80f, avail); w += 5f)
                {
                    var a1 = DirAt(w); var a2 = DirAt(w + 20f);
                    if (a1 == Vector2.zero || a2 == Vector2.zero) break;
                    float ang = Vector2.SignedAngle(a1, a2) * Mathf.Deg2Rad;
                    if (ang * turnSign > 0f) kMax = Mathf.Max(kMax, Mathf.Abs(ang) / 20f);
                }
                float Rhi = LineModel.DesignRadiusM(z.vRamp), Rlo = LineModel.DesignRadiusM(25f);
                float R = kMax > 1e-5f ? Mathf.Clamp(1f / kMax, Rlo, Rhi) : Rhi;
                float T = R * Mathf.Tan(0.5f * theta * Mathf.Deg2Rad);
                float fD = LineModel.FilletOff(R, T);
                // a curve that adds more than FilMaxOffM of pavement at N is a junction-like meeting, not a ramp nose
                if (fD > FilMaxOffM) { FilSkip(z, $"the curve would add over {FilMaxOffM:0.0} m at the nose (a junction-like meeting): as before"); continue; }
                // the host side: [D - T, D] inside the aux lane (its taper included); style G past the node: on the
                // other arm, whose own outer lane the aux lane is (a pavement widen there, like the ramp's)
                bool spill = z.style == 'G' && z.D - T < 0.5f;
                float xLo = z.style == 'G' ? 0f : z.xf - z.lt;
                if (!spill && z.D - T < xLo + 0.5f) { FilSkip(z, "the aux lane is shorter than the curve"); continue; }
                bool deck = false, walk = false;
                for (float x = Mathf.Max(0f, z.D - T); x <= z.D + 0.01f; x += 2f)
                    if (z.HostAt(map, x, out var Hx, out _, out _)) { if (Hx.tunnel) deck = true; if (WalkOrMeasured(Hx)) walk = true; }
                Chain oc = null; var nearO = new List<int>(8);
                if (spill || z.D - T < 0f)
                {
                    oc = MitredChain(map, t, map.edges[z.other], z.node, (T - z.D) + 2f, nearO);
                    if (oc.Length < T - z.D + 1f) { FilSkip(z, "the other arm ends inside the curve"); continue; }
                    foreach (var P in oc.edges) { if (P.tunnel) deck = true; if (WalkOrMeasured(P)) walk = true; }
                }
                // the ramp side: T away from the node (only the pieces the curve reaches)
                if (avail < T + 1f) { FilSkip(z, "the ramp's pieces end inside the curve"); continue; }
                {
                    float acc = 0f; int keepN = 0;
                    foreach (var pc in pieces) { keepN++; float lo = pc.up ? pc.w0 : pc.w0 - pc.e.length; acc = lo + pc.e.length; if (acc >= T + 0.5f) break; }
                    if (keepN < pieces.Count) pieces.RemoveRange(keepN, pieces.Count - keepN);
                }
                foreach (var pc in pieces) { if (pc.e.tunnel) deck = true; if (WalkOrMeasured(pc.e)) walk = true; }
                if (deck) { FilSkip(z, "in a tunnel"); continue; }
                // a junction's paved area (its crosswalks, stop lines, kerb returns) within 12 m of the curve: as before
                bool NearPatch(CityMap.Edge P, float s) => (t.patch[P.a] && s < 12f) || (t.patch[P.b] && P.length - s < 12f);
                bool patch = false;
                for (float x = z.D - T - 10f; x <= z.D + 10f && !patch; x += 2f)
                    if (x >= 0f && z.HostAt(map, x, out var Hp, out float sp, out _) && NearPatch(Hp, sp)) patch = true;
                foreach (var pc in pieces)
                    for (float w = 0f; w <= T + 10f && !patch; w += 2f)
                    {
                        float s = pc.up ? w - pc.w0 : pc.w0 - w;
                        if (s >= 0f && s <= pc.e.length && NearPatch(pc.e, s)) patch = true;
                    }
                // (and the other arm's first 30 m: a merge or exit right at a junction, its crosswalk past the node)
                var nearO2 = new List<int>(8);
                float reachO = Mathf.Max(30f, T - z.D + 10f);
                var oc2 = MitredChain(map, t, map.edges[z.other], z.node, reachO + 2f, nearO2);
                for (int i = 0; i < oc2.edges.Count && !patch; i++)
                {
                    var Pq = oc2.edges[i];
                    if (!oc2.PieceRange(Pq, out float c0p, out float c1p)) continue;
                    int farQ = Pq.a == nearO2[i] ? Pq.b : Pq.a;
                    if ((t.patch[nearO2[i]] && c0p < reachO) || (t.patch[farQ] && c1p < reachO)) patch = true;
                }
                if (t.patch[z.node]) patch = true;
                if (patch) { FilSkip(z, "a junction's paved area within 12 m of the curve: as before"); continue; }
                if (walk) { FilSkip(z, "a street with kerbs and walks, or a measured edge, there: as before"); continue; }
                // clearance: no other road's pavement within 1 m outside the curve
                var N0 = z.endOuter;
                var Cc = N0 - dH * T + nOut * R;
                float yN = map.edges[z.endHost].YAt(z.endHostS);
                mine.Clear();
                foreach (var h in z.hostChain.edges) mine.Add(h.index);
                if (z.otherChain != null) foreach (var h in z.otherChain.edges) mine.Add(h.index);
                if (oc != null) foreach (var h in oc.edges) mine.Add(h.index);
                foreach (int ei in map.nodeEdges[z.node]) mine.Add(ei);
                foreach (var c in z.cuts) mine.Add(c.edge);
                foreach (var pc in pieces) mine.Add(pc.e.index);
                string hit = null;
                float th = theta * Mathf.Deg2Rad;
                for (int q = 1; q <= 5 && hit == null; q++)
                {
                    float ph = th * q / 6f;
                    var P = Cc + R * (-nOut * Mathf.Cos(ph) + dH * Mathf.Sin(ph));
                    var toC = (Cc - P).normalized;
                    var Pm = P + toC * 1.0f;
                    near.Clear();
                    for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++)
                        if (grid.TryGetValue(Key(Mathf.FloorToInt(Pm.x / C) + i, Mathf.FloorToInt(Pm.y / C) + j), out var l)) foreach (int ei in l) near.Add(ei);
                    foreach (int ei in near)
                    {
                        if (mine.Contains(ei)) continue;
                        var X = map.edges[ei];
                        float best = float.MaxValue, bs = 0f;
                        for (int i = 0; i + 1 < X.pts.Length; i++)
                        {
                            Vector2 a = X.pts[i], b = X.pts[i + 1], ab = b - a;
                            float L2 = ab.sqrMagnitude;
                            float u = L2 > 1e-6f ? Mathf.Clamp01(Vector2.Dot(Pm - a, ab) / L2) : 0f;
                            float d = (a + ab * u - Pm).magnitude;
                            if (d < best) { best = d; bs = Mathf.Lerp(X.s[i], X.s[i + 1], u); }
                        }
                        if (best > 30f) continue;
                        LineModel.Extents(X, bs, out float xm, out float xp);
                        if (best > Mathf.Max(xm, xp)) continue;
                        if (Mathf.Abs(X.YAt(bs) - yN) > 3f) continue;
                        hit = $"e{ei}"; break;
                    }
                }
                if (hit != null) { FilSkip(z, "another road's pavement within 1 m of the curve"); continue; }
                // LAY IT: the host's aux eases of this zone ...
                z.filR = R; z.filT = T; z.filD = fD; z.filN = nOut;
                // the ramp's first drawn section stands past where the curve crosses N's cross-line (fD sin(turn) down the
                // ramp): nearer, its outer vertex lay behind N and the ribbon folded over the host's curve (SURFACE)
                z.margin = Mathf.Max(z.margin, fD * Mathf.Sin(theta * Mathf.Deg2Rad) + 0.3f);
                z.proto.auxFilR = R; z.proto.auxFilT = T;
                foreach (int ei in z.auxEdges)
                {
                    var ez = map.edges[ei].lmEase;
                    if (ez == null) continue;
                    for (int i = 0; i < ez.Length; i++) if (ez[i].aux && ez[i].auxZone == z.id) { ez[i].auxFilR = R; ez[i].auxFilT = T; }
                }
                // ... style G past the node: the other arm's pieces over [D - T, 0] (chain distance d = -x from the node)
                if (spill)
                    for (int i = 0; i < oc.edges.Count; i++)
                    {
                        var P = oc.edges[i];
                        if (!oc.PieceRange(P, out float c0, out _) || c0 >= T - z.D) continue;
                        bool fromA = P.a == nearO[i];
                        const float ds = 1f;
                        int n = Mathf.FloorToInt(P.length / ds) + 1;
                        var prof = new float[n + 1];
                        for (int j = 0; j <= n; j++)
                        {
                            float s = Mathf.Min(j * ds, P.length);
                            float d = c0 + (fromA ? s : P.length - s);
                            prof[j] = d <= T - z.D ? LineModel.FilletOff(R, (T - z.D) - d) : 0f;
                        }
                        int side = fromA ? z.sideOther : -z.sideOther;
                        var all = new List<LineModel.Ease>(P.lmEase ?? System.Array.Empty<LineModel.Ease>());
                        all.Add(new LineModel.Ease { widen = true, side = (sbyte)side, fromA = true, dw = 1f, len = P.length + 1f, d0 = 0f, prof = prof, profD0 = 0f, profDs = ds, tag = LineModel.NoseFilletTag });
                        P.lmEase = all.ToArray();
                    }
                // ... and the ramp's pieces: a pavement widen on the side away from the host, the edge line riding it
                var leftR = new Vector2(-dR.y, dR.x);
                int sideAway = Vector2.Dot(leftR, nOut) >= 0f ? 1 : -1;   // in the frame of travel away from the node
                foreach (var pc in pieces)
                {
                    var P = pc.e;
                    const float ds = 1f;
                    int n = Mathf.FloorToInt(P.length / ds) + 1;
                    var prof = new float[n + 1];
                    float wMax = 0f;
                    for (int i = 0; i <= n; i++)
                    {
                        float s = Mathf.Min(i * ds, P.length);
                        float w = pc.up ? pc.w0 + s : pc.w0 - s;       // distance from N along the ramp
                        // (held over the first 1.5 m of the cut, which is not drawn: the samples either side of N interpolate
                        // to the value at N, not toward 0 - a notch in the edge and its line at the nose)
                        prof[i] = w >= -1.5f && w <= T ? LineModel.FilletOff(R, T - Mathf.Max(0f, w)) : 0f;
                        wMax = Mathf.Max(wMax, prof[i]);
                    }
                    if (wMax <= 1e-4f) continue;
                    int side = pc.up ? sideAway : -sideAway;
                    var all = new List<LineModel.Ease>(P.lmEase ?? System.Array.Empty<LineModel.Ease>());
                    all.Add(new LineModel.Ease { widen = true, side = (sbyte)side, fromA = true, dw = 1f, len = P.length + 1f, d0 = 0f, prof = prof, profD0 = 0f, profDs = ds, tag = LineModel.NoseFilletTag });
                    P.lmEase = all.ToArray();
                }
                FilMade++; FilMaxD = Mathf.Max(FilMaxD, fD); FilMaxT = Mathf.Max(FilMaxT, T);
            }
            FilMs = (float)sw.Elapsed.TotalMilliseconds;
            Debug.Log($"[city] nose fillets (forks2): {FilMade} of {FilZones} ramp / aux zones (turn bays {FilBays} not looked at), worst offset at N {FilMaxD:0.00} m, longest {FilMaxT:0.0} m; {FilMs:0} ms; left: {string.Join(", ", FilLeft)}");
        }
    }
}
