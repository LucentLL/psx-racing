using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// A JUNCTION'S CORNER BESIDE ANOTHER ROAD (CROSSING 144, 2026-12-25; PHYSICS' drive on the University City Circuit). A turn lane leaves a boulevard, runs along it and crosses the median to the other
    /// carriageway. The junction it ends in took the TURN LANE's own height for its corners, also for those that lie on the boulevard's edge or under its pavement: at (6085.5, 12010.5) 12 to 23 cm below
    /// the boulevard, a wedge with a sharp edge across its left lane. A corner on the edge of a road that is no arm of the junction has that road's height now, and the corners further into the opening take
    /// what is left of the difference, less with every foot, none at ClReachM.
    /// PSX_CITY_CORNERLEVEL=0: as before.
    ///
    /// A RAMP'S STRIP IN A PAVED MEDIAN (University City Boulevard at W T Harris, (6446, 13027)): the median's opening is paved as one sheet, on the height of the two pavements beside it
    /// (CityMeshes.MedianSolid.cs), and the strip between a turn lane and its road, laid before, stayed on top of it with its tip 10 cm in the air. The sheet clears everything else that lies in it; now
    /// the strip too. PSX_CITY_GOREMEDIAN=0: as before.
    /// </summary>
    public static partial class CityMeshes
    {
        public static bool CornerLevelOn = System.Environment.GetEnvironmentVariable("PSX_CITY_CORNERLEVEL") != "0";
        public static bool GoreMedianOn = System.Environment.GetEnvironmentVariable("PSX_CITY_GOREMEDIAN") != "0";
        const float ClEdgeM = 0.3f, ClReachM = 5f, ClMostM = 0.45f, ClLeastM = 0.02f;
        /// <summary>Node -> the largest lift of one of its corners (m), for the log.</summary>
        public static readonly System.Collections.Concurrent.ConcurrentDictionary<int, float> ClLifted = new System.Collections.Concurrent.ConcurrentDictionary<int, float>();
        static readonly HashSet<int> clShow = ClShowList();
        static HashSet<int> ClShowList()
        {
            var h = new HashSet<int>(); foreach (var t in (System.Environment.GetEnvironmentVariable("PSX_GM_RING") ?? "").Split(',')) if (int.TryParse(t, out int n)) h.Add(n); return h;
        }
        [System.ThreadStatic] static List<CityMap.Edge> clHosts;

        static void ClLevel(CityMap map, Trims trims, int n, List<FanArm> arms, Vector3 origin, List<FanCorner> ring)
        {
            if (map.nodeY == null || arms.Count < 2 || ring.Count < 3) return;
            var hosts = clHosts ??= new List<CityMap.Edge>(8); hosts.Clear();
            bool AtRing(int node) { foreach (var a in arms) if (a.node == node) return true; return false; }
            bool Arm(int e) { foreach (var a in arms) if (a.edge == e) return true; return false; }
            foreach (var A in arms)
            {
                var E = map.edges[A.edge]; int far = E.a == A.node ? E.b : E.a; var ne = map.nodeEdges[far]; if (ne == null) continue;
                foreach (int hi in ne)
                {
                    var H = map.edges[hi]; if (H.stY == null || H.stY.Length == 0 || Arm(hi) || AtRing(H.a) || AtRing(H.b) || hosts.Contains(H)) continue; hosts.Add(H);
                }
            }
            bool show = clShow.Count > 0 && clShow.Contains(n); System.Text.StringBuilder sb = null;
            if (show) { sb = new System.Text.StringBuilder("RING n" + n + " arms"); foreach (var a in arms) sb.Append($" e{a.edge} trim {a.trim:0.0} y {a.yArm:0.000} node {a.yNode:0.000};"); sb.Append(" hosts"); foreach (var h in hosts) sb.Append(" e" + h.index); }
            float most = 0f;
            for (int i = 0; i < ring.Count; i++)
            {
                var c = ring[i]; var q = new Vector2(c.pos.x + origin.x, c.pos.z + origin.z); float y = c.pos.y + origin.y - FanProudM, bestW = 0f, lift = 0f; int by = -1; float nearest = 99f;
                foreach (var H in hosts)
                {
                    CityElevation.ProjectOn(H, q, out float s); if (s <= trims.TrimAt(H, H.a) + 0.05f || s >= H.length - trims.TrimAt(H, H.b) - 0.05f) continue;
                    var nrm = RightAt(map, trims, H, s, out float widen); LineModel.Extents(H, s, out float eM, out float eP); float d = Vector2.Dot(q - H.PointAt(s), nrm), outM = Mathf.Max(d - eP * widen, -d - eM * widen);
                    if (outM > ClReachM) continue; float dy = H.YAt(s) - y; if (Mathf.Abs(dy) > ClMostM) continue; nearest = Mathf.Min(nearest, outM);
                    if (!c.extra && outM > ClEdgeM) continue;   // (a road's own mouth: its ribbon ends there at its own height)
                    float w = outM <= ClEdgeM ? 1f : 1f - (outM - ClEdgeM) / (ClReachM - ClEdgeM); if (w <= bestW) continue; bestW = w; by = H.index;
                    lift = w * dy - (outM < 0f ? 2f * FanProudM : FanProudM);   // (under that road's pavement: hidden by it, not in it)
                }
                if (show) sb.Append($"\n  {q.x:0.00},{q.y:0.00} y {y:0.000} e{c.edge} {(c.extra ? "extra" : "mouth")}{(c.arc ? " arc" : "")}{(c.mouthNext ? " |" : "")} host e{by} {nearest:0.00} m beyond its edge, lift {lift:0.000}");
                if (by < 0 || Mathf.Abs(lift) < ClLeastM) continue; if (!CornerLevelOn) continue;
                c.pos.y += lift; c.yArm += lift; ring[i] = c; most = Mathf.Abs(lift) > Mathf.Abs(most) ? lift : most;
            }
            if (most != 0f) ClLifted[n] = most; if (show) Debug.Log("[City] " + sb);
        }

        // ---- the same for a surface out of the stored plan
        /// <summary>Surfaces with a side road on their outline, and for the log the largest difference of each: Parkwood Avenue at (77, 5515), n6756: the other carriageway 16 cm above the junction's edge.</summary>
        public static readonly System.Collections.Concurrent.ConcurrentDictionary<int, float> ClSided = new System.Collections.Concurrent.ConcurrentDictionary<int, float>(); public static double ClSideMs; public static int ClSideRefused;
        const float ClPastM = 2f; const float ClTouchM = 1.2f;   // (the other road is often drawn up to a yard under the surface and cut along its edge)
        static void ClSides(CityMap map, JunctionSurfaces.Built b)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew(); var r = b.res; r.sides = null; float most = 0f; var seen = new HashSet<int>(); foreach (int ei in b.inside) seen.Add(ei);   // (inside: its own roads, not nodes)
            var near = new List<int>(); var nodes = new HashSet<int>(b.nodes); var at = new List<int>(nodes);
            for (int step = 0; step < 3; step++)
            {
                var next = new List<int>();
                foreach (int n in at) { var ne = map.nodeEdges[n]; if (ne == null) continue; foreach (int ei in ne) { var E = map.edges[ei]; if (seen.Add(ei)) near.Add(ei); int far = E.a == n ? E.b : E.a; if (nodes.Add(far)) next.Add(far); } }
                at = next;
            }
            Vector2 lo = b.min - Vector2.one * 12f, hi = b.max + Vector2.one * 12f; var o = r.outline; var inner = b.nodes;
            float Off(Vector2 q) { float d = float.MaxValue; for (int i = 0; i < o.Count; i++) { var u = o[i]; var w = o[(i + 1) % o.Count] - u; float l2 = w.sqrMagnitude, t = l2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(q - u, w) / l2) : 0f; d = Mathf.Min(d, (u + w * t - q).sqrMagnitude); } return d; }
            foreach (int ei in near)
            {
                var H = map.edges[ei]; if (H.stY == null || H.stY.Length == 0 || H.length < 1f || (inner.Contains(H.a) && inner.Contains(H.b))) continue;
                float cOff = 1e9f, cDy = 0f; Vector2 cQ = default;
                float from = 0f, to = H.length;   // (an arm of it: only where it runs on beside the surface, past its own mouth; Parkwood's two halves leave one surface 40 yards apart)
                for (int i = 0; i < r.arms.Count && r.rowL != null && i < r.rowL.Length; i++)
                    if (r.arms[i].id == ei) { CityElevation.ProjectOn(H, 0.5f * (r.rowL[i] + r.rowR[i]) + b.origin, out float cut); if (inner.Contains(H.a)) from = Mathf.Max(from, cut + ClPastM); else to = Mathf.Min(to, cut - ClPastM); }
                if (to - from < 1f) continue;
                int m = Mathf.Max(1, Mathf.CeilToInt(H.length)); var runs = new List<Vector2>[2]; var dys = new List<float>[2]; float[] big = new float[2];
                for (int k = 0; k <= m + 1; k++)
                {
                    float s = H.length * Mathf.Min(k, m) / m; var c = k <= m ? H.PointAt(s) - b.origin : Vector2.zero; bool box = k <= m && s >= from && s <= to && c.x > lo.x && c.x < hi.x && c.y > lo.y && c.y < hi.y;
                    float eM = 0f, eP = 0f; var left = Vector2.zero; if (box) { var t = H.TangentAt(s).normalized; left = new Vector2(-t.y, t.x); LineModel.Extents(H, s, out eM, out eP); }
                    for (int sd = 0; sd < 2; sd++)
                    {
                        bool on = false; Vector2 q = c; float dy = 0f;
                        if (box) { q = sd == 0 ? c + left * eP : c - left * eM; float oq = Off(q); if (oq < cOff) { cOff = oq; cDy = H.YAt(s) - r.HeightRows(q); cQ = q + b.origin; } if (oq <= ClTouchM * ClTouchM) { dy = H.YAt(s) - r.HeightRows(q); on = Mathf.Abs(dy) <= ClMostM; } }
                        if (on) { (runs[sd] ??= new List<Vector2>()).Add(q); (dys[sd] ??= new List<float>()).Add(dy); big[sd] = Mathf.Max(big[sd], Mathf.Abs(dy)); continue; }
                        if (runs[sd] != null && runs[sd].Count > 1 && big[sd] > ClLeastM) { (r.sides ??= new List<(Vector2[], float[])>()).Add((runs[sd].ToArray(), dys[sd].ToArray())); most = Mathf.Max(most, big[sd]); }
                        runs[sd] = null; dys[sd] = null; big[sd] = 0f;
                    }
                }
                if (gmSides != null && gmSides.Contains(b.ownerNode)) Debug.Log($"[City] sides of n{b.ownerNode}: e{ei} {H.name} ({H.a}-{H.b}): nearest {(cOff < 1e8f ? Mathf.Sqrt(cOff) : -1f):0.00} m off at {cQ.x:0.0},{cQ.y:0.0}, {cDy:0.000} higher");
            }
            if (gmSides != null && gmSides.Contains(b.ownerNode)) Debug.Log($"[City] sides of n{b.ownerNode}: nodes {string.Join(",", b.nodes)}, arms {string.Join(",", r.arms.ConvertAll(a => a.id))}, {near.Count} roads near, sides {(r.sides == null ? 0 : r.sides.Count)}, most {most:0.000}");
            if (r.sides != null)
            {
                var holes = new List<List<Vector2>>(r.holes); int nh = holes.Count; var hk = r.holeKind; var kerb = r.holeKerb; bool lean = JunctionOutline.Lean, ok; float floor = JunctionOutline.LeanFloorM; JunctionOutline.Lean = true; JunctionOutline.LeanFloorM = 2.5f;
                try { ok = JunctionOutline.Refill(r, new List<Vector2>(r.outline), holes); } finally { JunctionOutline.Lean = lean; JunctionOutline.LeanFloorM = floor; }
                if (!ok) { r.sides = null; ClSideRefused++; } else { if (r.holes.Count == nh) { r.holeKind = hk; r.holeKerb = kerb; } ClSided[b.ownerNode] = most; b.floor = null; }
            }
            ClSideMs += sw.Elapsed.TotalMilliseconds;
        }

        // ---- (tools) the cross-sections of a strip near a point, PSX_GM_STRIP="x,z;x,z"
        static readonly Vector2[] gmStrip = GmStripRead();
        static Vector2[] GmStripRead()
        {
            var s = System.Environment.GetEnvironmentVariable("PSX_GM_STRIP"); if (string.IsNullOrEmpty(s)) return null; var l = new List<Vector2>(); var ci = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var q in s.Split(';')) { var p = q.Split(','); if (p.Length == 2) l.Add(new Vector2(float.Parse(p[0], ci), float.Parse(p[1], ci))); } return l.ToArray();
        }
        static void GmStripTell(Vector3 cen, Vector3[] a, Vector3[] b, bool paved, bool throat)
        {
            foreach (var p in gmStrip)
            {
                if ((new Vector2(cen.x, cen.z) - p).sqrMagnitude > 9f) continue; string S(Vector3[] q) { var t = ""; foreach (var v in q) t += $" ({v.x:0.00},{v.z:0.00} {v.y:0.000})"; return t; }
                string near = ""; if (map8Ent != null && lotEntRampA != null) for (int i = 0; i < lotEntRampA.Length; i++) { var m = lotEntRampA[i]; var n = lotEntRampB[i]; float dx = cen.x - m.x, dz = cen.z - m.y; if (dx * dx + dz * dz < 400f) near += $" entrance {i} dep {dx * n.x + dz * n.y:0.0} across {dx * m.z + dz * m.w:0.0} half {n.z:0.0};"; }
                Debug.Log($"[City] strip at {p.x:0.0},{p.y:0.0}: {(paved ? "paved" : "lawn")}{(throat ? " throat" : "")} edge e{walkEdgeNow}:{S(a)} |{S(b)} |{near} {(new System.Diagnostics.StackTrace(2, false).GetFrame(3)?.GetMethod()?.Name)}");
            }
        }
        static object map8Ent => lotEntRampB;
        /// <summary>(tools) PSX_GM_SIDES="node,node": what ClSides finds beside a stored surface.</summary>
        static readonly HashSet<int> gmSides = GmSidesRead();
        static HashSet<int> GmSidesRead() { var s = System.Environment.GetEnvironmentVariable("PSX_GM_SIDES"); if (string.IsNullOrEmpty(s)) return null; var h = new HashSet<int>(); foreach (var q in s.Split(',')) if (int.TryParse(q, out int v)) h.Add(v); return h; }

        // ---- the ramp's strip in a paved median
        static readonly List<(Bucket b, int v0, int v1)> gmLaid = new List<(Bucket, int, int)>(256);
        /// <summary>For the count over the city (PSX_GM_GOREMED=1): world x, z and square metres of every piece of a strip taken out of a median's sheet.</summary>
        public static readonly System.Collections.Concurrent.ConcurrentQueue<Vector3> GmTaken = new System.Collections.Concurrent.ConcurrentQueue<Vector3>();
        static readonly bool gmTell = System.Environment.GetEnvironmentVariable("PSX_GM_GOREMED") == "1";
        /// <summary>Every gore strip of this tile less what lies in the medians' own sheets (the mask MedianSolids has just made).</summary>
        static void GmClear()
        {
            if (!GoreMedianOn || gmLaid.Count == 0) return; var done = new HashSet<Bucket>(); var of = new Dictionary<int, int>();
            foreach (var g in gmLaid)
            {
                var bk = g.b; if (!done.Add(bk)) continue; of.Clear();
                for (int q = 0; q < gmLaid.Count; q++) if (gmLaid[q].b == bk) for (int v = gmLaid[q].v0; v < gmLaid[q].v1; v++) of[v] = q;
                var piece = new SortedDictionary<int, List<int>>(); int w = 0;
                for (int i = 0; i + 2 < bk.t.Count; i += 3)
                {
                    int a = bk.t[i], b = bk.t[i + 1], c = bk.t[i + 2];
                    if (of.TryGetValue(a, out int p)) { if (!piece.TryGetValue(p, out var l)) piece[p] = l = new List<int>(6); l.Add(a); l.Add(b); l.Add(c); continue; }
                    bk.t[w++] = a; bk.t[w++] = b; bk.t[w++] = c;
                }
                bk.t.RemoveRange(w, bk.t.Count - w);
                foreach (var kv in piece)
                {
                    float had = GmArea(bk, kv.Value); var at = bk.v[kv.Value[0]] + tileOrigin; SpClearList(bk, kv.Value); float left = GmArea(bk, kv.Value); bk.t.AddRange(kv.Value);
                    if (gmTell && had - left > 0.02f) GmTaken.Enqueue(new Vector3(at.x, had - left, at.z));
                }
            }
        }
        static float GmArea(Bucket bk, List<int> t)
        {
            float s = 0f; for (int i = 0; i + 2 < t.Count; i += 3) { var u = bk.v[t[i + 1]] - bk.v[t[i]]; var w = bk.v[t[i + 2]] - bk.v[t[i]]; s += 0.5f * Mathf.Abs(u.x * w.z - u.z * w.x); } return s;
        }
    }
}
