using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  ONE GUTTER PAN ALONG ONE KERB (ROADSALL, 12-23; n1403, n7842, n8748 from the driver's seat). The pan was laid by two builders in loose
    //  plates: along a street span by span (Cs2Gutter), round a corner between two ring points (Cs2CornerPan). Each plate took its height from two
    //  points: where the drawn road rose between them it covered the plate, so the pan came and went, ran as a saw or stood as a strip half a
    //  metre off the kerb; at an inlet near a corner the two ended apart, each with its own cut end.
    //  Both only name their piece of kerb foot now. When the road is whole the pieces are chained, and one plate runs along the chain: one width
    //  (CurbGutterM), seated over the drawn road across its whole width at every station, on past the inlets (their grates come up onto it), and
    //  running out over PanOutM where the kerb's pan ends in earnest. Its texture is to scale on both axes.
    //  With a survey patch plan only (PSX_CITY_SURVEYPATCH=1); PSX_CITY_PANCHAIN=0: the plates as before.
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool PanChainOn = System.Environment.GetEnvironmentVariable("PSX_CITY_PANCHAIN") != "0";
        static bool PanChainNow => PanChainOn && SurveyPatchOn && CornerPanOn && PanSeatOn;
        const float PanOutM = 3f, PanJoinM = 1.7f;
        struct PanSeg { public Vector3 a, b; public bool corner, own, ca, cb, ta, tb; }
        static readonly List<PanSeg> panSegs = new List<PanSeg>(256); static readonly List<Vector2> panEnds = new List<Vector2>(32), panNo = new List<Vector2>(64); static readonly List<(int v0, int v1, Vector3 at)> panGrates = new List<(int, int, Vector3)>(16);
        static Vector2 panMin, panMax; static bool panCa, panCb;
        public static int PanChains, PanTapers, PanJoins, PanBreaks, PanEnds2; public static float PanChainM, PanLiftMax;

        static CityMap panMap;
        static void PanTile(Vector2 min, Vector2 max) { panSegs.Clear(); panEnds.Clear(); panNo.Clear(); panGrates.Clear(); panMin = min; panMax = max; }
        /// <summary>One piece of kerb foot with a pan before it (tile-local, on the drawn edge). ca / cb: the pan goes on past that end (another tile's, a junction's).</summary>
        static void PanAdd(Vector3 a, Vector3 b, Vector2 oa, Vector2 ob, bool corner, bool ca, bool cb)
        {
            var o = oa + ob; var ab = new Vector2(b.x - a.x, b.z - a.z); if (ab.sqrMagnitude < 1e-6f) return; if (Cross2(ab, -o) < 0f) { var t = a; a = b; b = t; bool c = ca; ca = cb; cb = c; c = panTa; panTa = panTb; panTb = c; }   // (the road on the left hand)
            panSegs.Add(new PanSeg { a = a, b = b, corner = corner, own = rsOwn, ca = ca, cb = cb, ta = !corner && panTa, tb = !corner && panTb });
        }
        /// <summary>Does the street's pan go on past this end of its span in another tile?</summary>
        static bool PanOn(CityMap.Edge e, int i, bool back) => back ? i >= 2 && !OpMine(e, sections[i - 2].s, sections[i - 1].s, panMin, panMax) : i + 1 < sections.Count && !OpMine(e, sections[i].s, sections[i + 1].s, panMin, panMax);
        /// <summary>(MEDIANS-1222) A divided street's half and the undivided street it becomes: their outer walks are one, and so is the pan (SpWalkRunsOn asks for two
        /// halves or two whole streets; North Tryon at Church Street: 4 m of kerb without a gutter).</summary>
        static bool PanWalkOn(CityMap map, CityMap.Edge e, int node, int side)
        {
            if (e.link) return false; var d = OutDir(e, node); foreach (int ai in map.nodeEdges[node]) { var o = map.edges[ai]; if (o.index == e.index || o.a == o.b || o.link || o.oneway == e.oneway || Vector2.Dot(OutDir(o, node), d) > -0.94f) continue; if (WalkSide(map, o, (e.b == node) == (o.a == node) ? side : -side)) return true; } return false;
        }
        /// <summary>(CROSSING144) A street cut in two where a tile ends: the last span of one half lies in this tile, the first of the other in the next. PanOn only looks along
        /// its own half, so both pans ran out over their last three metres and left a notch six metres long in a straight gutter (West 6th Street before North Poplar Street).
        /// The kerb goes straight on past such a joint, and so does its pan. PSX_CITY_PANJOINT=0: as before.</summary>
        public static bool PanJointOn = System.Environment.GetEnvironmentVariable("PSX_CITY_PANJOINT") != "0"; public static int PanJointsOn;
        static bool PanOverJoint(CityMap map, CityMap.Edge e, int node, int side)
        {
            if (!PanJointOn || side == 0) return false; var l = map.nodeEdges[node]; if (l.Count != 2) return false; var o = map.edges[l[0] == e.index ? l[1] : l[0]]; if (o.index == e.index || o.a == o.b || !SpWalkRunsOn(map, e, node, side)) return false;
            foreach (float m in PanJointAt) { float s = Mathf.Min(m, 0.5f * o.length); var p = o.PointAt(o.a == node ? s : o.length - s); if (p.x < panMin.x || p.x >= panMax.x || p.y < panMin.y || p.y >= panMax.y) { PanJointsOn++; return true; } }
            return false;
        }
        static readonly float[] PanJointAt = { 1f, 3f, 6f };
        /// <summary>(tools) Every joint of the city the rule above speaks for: street, joint, side.</summary>
        public static List<(int e, int node, int side)> PanJointList(CityMap map)
        {
            var r = new List<(int, int, int)>(); bool on = PanJointOn; PanJointOn = true; int n0 = PanJointsOn;
            for (int n = 0; n < map.nodes.Length; n++) { var l = map.nodeEdges[n]; if (l.Count != 2) continue; foreach (int ei in l) { var e = map.edges[ei]; if (e.a == e.b || e.length < 1f) continue; var p = e.PointAt(e.a == n ? 0.5f : e.length - 0.5f); panMin = new Vector2(Mathf.Floor(p.x / TileSize) * TileSize, Mathf.Floor(p.y / TileSize) * TileSize); panMax = panMin + new Vector2(TileSize, TileSize); if (StreetDressOn && Cs2GraniteDress(StreetDressOf(map, e))) continue; foreach (int side in new[] { -1, 1 }) if (WalkSide(map, e, side) && PanOverJoint(map, e, n, side)) r.Add((ei, n, side)); } }
            PanJointOn = on; PanJointsOn = n0; return r;
        }
        static bool PanPatchAt(int node) { var j = JunctionSurfaces.AtNode(node); return j != null && j.survey; }

        static readonly List<(Vector3 a, Vector3 ia, Vector3 ib, Vector3 b)> panQuads = new List<(Vector3, Vector3, Vector3, Vector3)>(512);
        static void PanEmit()
        {
            if (panSegs.Count == 0) { panGrates.Clear(); return; } bool No(Vector3 p) { foreach (var q in panNo) if ((q - new Vector2(p.x, p.z)).sqrMagnitude < 1.5f) return true; return false; } panQuads.Clear();
            // 1. the street's pieces a metre at a time, less what lies in a junction's own pavement or beside a corner's piece
            var segs = new List<PanSeg>(panSegs.Count); var corner = new List<PanSeg>(); foreach (var g in panSegs) if (g.corner) { rsOwn = g.own; var m = 0.5f * (g.a + g.b); if (!(RsMaskOn && RsMasked(m))) { corner.Add(g); segs.Add(g); } rsOwn = false; }
            foreach (var g in panSegs)
            {
                if (g.corner) continue; var ab = g.b - g.a; float L = new Vector2(ab.x, ab.z).magnitude; var n = new Vector3(-ab.z, 0f, ab.x) / Mathf.Max(L, 1e-4f); int k = Mathf.Max(1, Mathf.CeilToInt(L)); int from = -1;
                bool Out(int q) => OutT((q + 0.5f) / k); bool OutT(float t9) { var p = Vector3.Lerp(g.a, g.b, t9); if (RsMaskOn && RsMasked(p + n * 0.3f)) return true; foreach (var c in corner) { if (Mathf.Abs(c.a.x - p.x) > 40f || Mathf.Abs(c.a.z - p.z) > 40f) continue; var d = new Vector2(c.b.x - c.a.x, c.b.z - c.a.z); float l2 = d.sqrMagnitude, t = ((p.x - c.a.x) * d.x + (p.z - c.a.z) * d.y) / Mathf.Max(l2, 1e-6f); if (t < -0.02f || t > 1.02f) continue; if ((new Vector2(p.x - c.a.x, p.z - c.a.z) - d * t).sqrMagnitude < 0.35f * 0.35f) return true; } return false; }
                for (int q = 0; q <= k; q++)
                {
                    bool o = q == k || Out(q); if (!o && from < 0) from = q; if (!o || from < 0) continue;
                    // (12-23: to the centimetre. By whole metres the street's pan stopped up to a metre short of a junction's; in one tile that was bridged, across a tile's border it was a dark notch in the gutter, n11559)
                    float Edge(float tin, float tout) { for (int z = 0; z < 7; z++) { float tm = 0.5f * (tin + tout); if (OutT(tm)) tout = tm; else tin = tm; } return tin; }
                    float ta = from > 0 ? Edge((from + 0.5f) / k, (from - 0.5f) / k) : 0f, tb = q < k ? Edge((q - 0.5f) / k, (q + 0.5f) / k) : 1f;
                    segs.Add(new PanSeg { a = Vector3.Lerp(g.a, g.b, ta), b = Vector3.Lerp(g.a, g.b, tb), ca = (from > 0 || g.ca) && !(from > 0 && No(Vector3.Lerp(g.a, g.b, ta))), cb = (q < k || g.cb) && !(q < k && No(Vector3.Lerp(g.a, g.b, tb))), ta = from == 0 && g.ta, tb = q == k && g.tb }); from = -1;
                }
            }
            if (PanTell != null) foreach (var g in segs) PanTell($"seg {(g.corner ? "corner" : "street")}{(g.own ? " own" : "")} {g.a.x + tileOrigin.x:0.0},{g.a.z + tileOrigin.z:0.0} -> {g.b.x + tileOrigin.x:0.0},{g.b.z + tileOrigin.z:0.0} goes on {(g.ca ? 1 : 0)}{(g.cb ? 1 : 0)}");
            // 2. chained: end on start, then across the short gaps beside an inlet, a corner's first metre or a turned section
            int N = segs.Count; var next = new int[N]; var prev = new int[N]; for (int i = 0; i < N; i++) next[i] = prev[i] = -1; var at = new Dictionary<long, List<int>>(); long Key(float x, float z) => LKey(Mathf.FloorToInt(x / 2f), Mathf.FloorToInt(z / 2f));
            for (int i = 0; i < N; i++) { long k = Key(segs[i].a.x, segs[i].a.z); if (!at.TryGetValue(k, out var l)) at[k] = l = new List<int>(4); l.Add(i); }
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < N; i++)
                {
                    if (next[i] >= 0) continue; var g = segs[i]; var d = new Vector2(g.b.x - g.a.x, g.b.z - g.a.z).normalized; float reach = pass == 0 ? 0.06f : PanJoinM, best = reach; int bi = -1; int cx = Mathf.FloorToInt(g.b.x / 2f), cz = Mathf.FloorToInt(g.b.z / 2f);
                    for (int x = cx - 1; x <= cx + 1; x++) for (int z = cz - 1; z <= cz + 1; z++) if (at.TryGetValue(LKey(x, z), out var l)) foreach (int j in l)
                                {
                                    if (j == i || prev[j] >= 0) continue; var h = segs[j]; var v = new Vector2(h.a.x - g.b.x, h.a.z - g.b.z); float m = v.magnitude; if (m >= best || Mathf.Abs(h.a.y - g.b.y) > 0.4f) continue; var e = new Vector2(h.b.x - h.a.x, h.b.z - h.a.z).normalized; if (Vector2.Dot(d, e) < (pass == 0 ? -0.3f : 0.5f)) continue;
                                    if (pass == 1 && m > 0.3f && Mathf.Abs(Cross2(d, v)) > 0.6f * m) continue; best = m; bi = j;
                                }
                    if (bi < 0) continue; next[i] = bi; prev[bi] = i; if (pass == 1) PanJoins++;
                }
            // 3. each chain laid
            var seen = new bool[N];
            for (int pass = 0; pass < 2; pass++) for (int i = 0; i < N; i++)
                {
                    if (seen[i] || (pass == 0 && prev[i] >= 0)) continue; var pts = new List<Vector3>(); bool loop = false; int j = i, last = i; var inChain = CurbStartOn ? new HashSet<int>() : null;
                    while (true)
                    {
                        seen[j] = true; inChain?.Add(j); var g = segs[j]; if (pts.Count == 0) pts.Add(g.a); else { var q = pts[pts.Count - 1]; var back = new Vector2(g.a.x - q.x, g.a.z - q.z); var d = pts.Count > 1 ? new Vector2(q.x - pts[pts.Count - 2].x, q.z - pts[pts.Count - 2].z) : back; if (back.magnitude > 0.02f) { if (Vector2.Dot(back, d) < 0f && pts.Count > 1) pts[pts.Count - 1] = g.a; else pts.Add(g.a); } }
                        pts.Add(g.b); last = j; j = next[j]; if (j < 0) break; if (seen[j]) { loop = j == i; break; }
                    }
                    bool End(Vector3 p) { foreach (var q in panEnds) if ((q - new Vector2(p.x, p.z)).sqrMagnitude < 0.01f) return true; return false; }
                    bool c0 = loop || segs[i].ca || (segs[i].corner && End(pts[0])), c1 = loop || segs[last].cb || (segs[last].corner && End(pts[pts.Count - 1]));
                    if (CurbStartOn && !loop && pts.Count > 1) { if (c0 && !segs[i].ta) c0 = CsGoesOn(pts[0], pts[1], segs, inChain); if (c1 && !segs[last].tb) c1 = CsGoesOn(pts[pts.Count - 1], pts[pts.Count - 2], segs, inChain); }
                    if (TracedOn && !loop && pts.Count > 1 && !(c0 && c1)) { Vector2 W(Vector3 v) => new Vector2(v.x + tileOrigin.x, v.z + tileOrigin.z); if (!c0) c0 = OlSeamAt(panMap, W(pts[0])); if (!c1) c1 = OlSeamAt(panMap, W(pts[pts.Count - 1])); }
                    PanLay(pts, c0, c1, loop, segs[i].corner && !segs[i].own && c0 && !loop, segs[last].corner && !segs[last].own && c1 && !loop);
                }
            // (tools) what a driver would see of a pan that is not whole: a chain that stops with another beginning within three metres ahead (Pc), a piece under three metres (Ps), a break in its seat (Pb)
            if (PanFault != null) foreach (var (p, d, id) in panOpen) { bool cut = false; foreach (var (q, d2, id2) in panOpen) if (id2 != id && !cut) { var v = q - p; float m = v.magnitude; cut = m < 3f && Vector2.Dot(d, d2) < -0.5f && (m < 0.3f || Vector2.Dot(v / m, d) > 0.5f); } if (cut) PanFault("Pc", p + new Vector2(tileOrigin.x, tileOrigin.z), 1f); }
            panOpen.Clear();
            // 4. the inlets' grates on the pan
            foreach (var (v0, v1, p) in panGrates)
                foreach (var (a, ia, ib, b) in panQuads)
                {
                    var ab = new Vector2(b.x - a.x, b.z - a.z); float L2 = ab.sqrMagnitude; if (L2 < 1e-4f) continue; float t = ((p.x - a.x) * ab.x + (p.z - a.z) * ab.y) / L2; if (t < 0f || t > 1f) continue; var f = Vector3.Lerp(a, b, t); var g = Vector3.Lerp(ia, ib, t); var w = new Vector2(g.x - f.x, g.z - f.z); float u = ((p.x - f.x) * w.x + (p.z - f.z) * w.y) / Mathf.Max(1e-4f, w.sqrMagnitude); if (u < -0.1f || u > 1.1f) continue;
                    float up = Mathf.Lerp(f.y, g.y, u) + (GrateLiftM2 - GutterLiftM) - p.y; if (up > 0f && up < 0.08f) for (int v = v0; v < v1 && v < structBucket.v.Count; v++) { var q = structBucket.v[v]; q.y += up; structBucket.v[v] = q; } break;
                }
            panSegs.Clear(); panEnds.Clear(); panGrates.Clear();
        }
        /// <summary>One plate along a line of kerb feet, the road on its left hand.</summary>
        static void PanLay(List<Vector3> P, bool c0, bool c1, bool loop, bool ext0, bool ext1)
        {
            Vector2 F(Vector3 v) => new Vector2(v.x, v.z);
            // (an old fan's corner: on over the arm's first half metre, which the arm leaves free)
            if (ext0 && P.Count > 1) { var d = (P[0] - P[1]).normalized; P.Insert(0, P[0] + d * (PanJunctionClearM + 0.05f)); } if (ext1 && P.Count > 1) { var d = (P[P.Count - 1] - P[P.Count - 2]).normalized; P.Add(P[P.Count - 1] + d * (PanJunctionClearM + 0.05f)); }
            // the points a chord does not stand in for
            var K = new List<Vector3> { P[0] }; for (int c = 0; c < P.Count - 1;) { int e = c + 1; while (e + 1 < P.Count) { var ab = F(P[e + 1]) - F(P[c]); float L = ab.magnitude; if (L > 14f || L < 1e-4f) break; bool ok = true; for (int i = c + 1; i <= e && ok; i++) ok = Mathf.Abs(Cross2(ab, F(P[i]) - F(P[c]))) / L < 0.006f; if (!ok) break; e++; } if ((F(P[e]) - F(K[K.Count - 1])).magnitude > 0.02f) K.Add(P[e]); c = e; }
            int m = K.Count; if (m < 2) return; var S = new float[m]; for (int i = 1; i < m; i++) S[i] = S[i - 1] + (F(K[i]) - F(K[i - 1])).magnitude; float len = S[m - 1]; if (len < 0.4f || (!c0 && !c1 && len < 1.5f)) return;
            var nm = new Vector2[m]; for (int i = 0; i < m; i++) { Vector2 u = i > 0 ? (F(K[i]) - F(K[i - 1])).normalized : loop ? (F(K[0]) - F(K[m - 2])).normalized : (F(K[1]) - F(K[0])).normalized, v = i + 1 < m ? (F(K[i + 1]) - F(K[i])).normalized : loop ? (F(K[1]) - F(K[0])).normalized : u; var a = new Vector2(-u.y, u.x); var b = new Vector2(-v.y, v.x); var w = a + b; float l = w.magnitude; w = l < 0.2f ? b : w / l; nm[i] = w / Mathf.Max(0.6f, Vector2.Dot(w, b)); }
            float Wide(float s) { float w = 1f; if (!c0) w = Mathf.Min(w, s / PanOutM); if (!c1) w = Mathf.Min(w, (len - s) / PanOutM); return CurbGutterM * Mathf.Clamp(w, 0.03f, 1f); }
            if (!c0) PanTapers++; if (!c1) PanTapers++; if (PanTell != null) { if (!c0) PanTell($"pan runs out at {K[0].x + tileOrigin.x:0.0},{K[0].z + tileOrigin.z:0.0} (start, {len:0.0} m long)"); if (!c1) PanTell($"pan runs out at {K[m - 1].x + tileOrigin.x:0.0},{K[m - 1].z + tileOrigin.z:0.0} (end, {len:0.0} m long)"); }
            if (PanFault != null) { panId++; if (!c0) panOpen.Add((F(K[0]), (F(K[0]) - F(K[1])).normalized, panId)); if (!c1) panOpen.Add((F(K[m - 1]), (F(K[m - 1]) - F(K[m - 2])).normalized, panId)); if (!c0 && !c1 && len < 3f) PanFault("Ps", F(K[0]) + new Vector2(tileOrigin.x, tileOrigin.z), len); }
            // the stations
            var st = new List<(float s, Vector3 p, Vector2 n, bool hard)>();
            for (int i = 0; i + 1 < m; i++) { float L = S[i + 1] - S[i]; int k = Mathf.Max(1, Mathf.CeilToInt(L / 0.8f)); for (int q = 0; q < k; q++) { float t = q / (float)k; st.Add((S[i] + L * t, Vector3.Lerp(K[i], K[i + 1], t), Vector2.Lerp(nm[i], nm[i + 1], t), q == 0)); } } st.Add((len, K[m - 1], nm[m - 1], true));
            int n = st.Count; var ya = new float[n]; var yi = new float[n]; var ok2 = new bool[n];
            for (int i = 0; i < n; i++) ok2[i] = PanSeat(st[i].p, st[i].n * Wide(st[i].s), out ya[i], out yi[i]);
            // (MEDIANS-1222) at a tile's border the road's last row lies askew of the kerb: the end station finds this tile's road only a little way back (a notch of up to 0.8 m in
            // the gutter: North Brevard Street, South Tryon Street). It takes its height from there; the next tile's plate begins at the same point.
            for (int end = 0; end < 2; end++) { int i = end == 0 ? 0 : n - 1, j = end == 0 ? 1 : n - 2; if (loop || n < 2 || ok2[i] || !ok2[j] || !(end == 0 ? c0 : c1)) continue; for (float f = 0.1f; f < 0.95f; f += 0.1f) { var q = Vector3.Lerp(st[i].p, st[j].p, f); if (!PanSeat(q, st[i].n * CurbGutterM, out ya[i], out yi[i])) continue; float dy = st[i].p.y - q.y; ya[i] += dy; yi[i] += dy; ok2[i] = true; PanEnds2++; break; } }
            if (PanTell != null) for (int i = 0; i < n; i++) if (!ok2[i]) { float hi = roadGrid.Between(st[i].p.x, st[i].p.z, -1e4f, 1e4f), hin = roadGrid.Between(st[i].p.x + st[i].n.x * 0.4f, st[i].p.z + st[i].n.y * 0.4f, -1e4f, 1e4f); PanTell($"pan off at {st[i].p.x + tileOrigin.x:0.0},{st[i].p.z + tileOrigin.z:0.0}: kerb foot {st[i].p.y:0.000}, road there {hi:0.000}, 0.4 m in {hin:0.000}; {st[i].s:0.0} m of {len:0.0}"); }
            // (a flat plate between two seated stations may still be cut by a crease of the road between them)
            for (int i = 0; i + 1 < n; i++) if (ok2[i] && ok2[i + 1]) { var p = Vector3.Lerp(st[i].p, st[i + 1].p, 0.5f); if (!PanSeat(p, 0.5f * (st[i].n * Wide(st[i].s) + st[i + 1].n * Wide(st[i + 1].s)), out float a, out float b)) continue; float da = a - 0.5f * (ya[i] + ya[i + 1]), db = b - 0.5f * (yi[i] + yi[i + 1]); if (da > 0.001f) { da = Mathf.Min(da, 0.02f); ya[i] += da; ya[i + 1] += da; } if (db > 0.001f) { db = Mathf.Min(db, 0.02f); yi[i] += db; yi[i + 1] += db; } }
            var pb = PanBand; float um = CurbGutterM / pb.height; Vector3 I(int i) { var w = st[i].n * Wide(st[i].s); return new Vector3(st[i].p.x + w.x, yi[i], st[i].p.z + w.y); } Vector3 A(int i) => new Vector3(st[i].p.x, ya[i], st[i].p.z); Vector3 B(int i) => SeamLapOn ? new Vector3(st[i].p.x - st[i].n.x * PanUnderM, ya[i], st[i].p.z - st[i].n.y * PanUnderM) : A(i); bool own = rsOwn; rsOwn = true; PanChains++;
            for (int i = 0; i + 1 < n;)
            {
                if (!ok2[i] || !ok2[i + 1]) { PanBreaks++; if (PanFault != null) PanFault("Pb", F(st[i].p) + new Vector2(tileOrigin.x, tileOrigin.z), st[i + 1].s - st[i].s); i++; continue; } int j = i + 1;
                while (j + 1 < n && !st[j].hard && ok2[j + 1]) { bool flat = true; for (int q = i + 1; q <= j && flat; q++) { float t = (st[q].s - st[i].s) / (st[j + 1].s - st[i].s); flat = Mathf.Abs(Mathf.Lerp(ya[i], ya[j + 1], t) - ya[q]) < 0.0025f && Mathf.Abs(Mathf.Lerp(yi[i], yi[j + 1], t) - yi[q]) < 0.0025f && Mathf.Abs(Mathf.Lerp(Wide(st[i].s), Wide(st[j + 1].s), t) - Wide(st[q].s)) < 0.004f; } if (!flat) break; j++; }
                float wi = pb.height * Wide(st[i].s) / CurbGutterM, wj = pb.height * Wide(st[j].s) / CurbGutterM, ui = st[i].s / um, uj = st[j].s / um; structBucket.Up(B(i), I(i), I(j), B(j), new Vector2(ui, pb.y), new Vector2(ui, pb.y + wi), new Vector2(uj, pb.y + wj), new Vector2(uj, pb.y)); panQuads.Add((A(i), I(i), I(j), A(j))); PanChainM += st[j].s - st[i].s; i = j;
            }
            rsOwn = own;
        }
        /// <summary>(GROUND 145) So far the plate runs on under the curb and a driveway's lip: it ended an inch short of them, and the asphalt showed as a black line along every driveway.</summary>
        const float PanUnderM = 0.08f;
        /// <summary>The plate's two edges over the drawn road at a kerb foot: over it everywhere across. False: no road there.</summary>
        static bool PanSeat(Vector3 p, Vector2 w, out float ya, out float yi)
        {
            float y0 = float.NaN, y1 = float.NaN; int have = 0; for (int k = 0; k < PanT.Length; k++) { float t = PanT[k]; float y = roadGrid.Between(p.x + w.x * t, p.z + w.y * t, p.y - 0.25f, p.y + 0.25f); panY[k] = y > float.NegativeInfinity ? y : float.NaN; if (float.IsNaN(panY[k])) continue; have++; if (float.IsNaN(y0)) y0 = panY[k]; y1 = panY[k]; }
            ya = yi = p.y + GutterLiftM; if (have < 2) return false; ya = y0 + GutterLiftM; yi = y1 + GutterLiftM; float a0 = ya, i0 = yi;
            for (int pass = 0; pass < 2; pass++) for (int k = 0; k < PanT.Length; k++) { if (float.IsNaN(panY[k])) continue; float t = PanT[k], d = panY[k] + 0.8f * GutterLiftM - Mathf.Lerp(ya, yi, t); if (d <= 0f) continue; if (t < 0.5f) ya += d / (1f - t); else yi += d / t; }
            ya = Mathf.Min(ya, a0 + 0.04f); yi = Mathf.Min(yi, i0 + 0.04f); PanLiftMax = Mathf.Max(PanLiftMax, Mathf.Max(ya - a0, yi - i0)); return true;
        }
        static readonly float[] PanT = { 0.02f, 0.1f, 0.2f, 0.3f, 0.4f, 0.5f, 0.6f, 0.7f, 0.8f, 0.9f, 0.98f }, panY = new float[11];
        /// <summary>(tools) where a plate is not laid, and why.</summary>
        public static System.Action<string> PanTell; public static System.Action<string, Vector2, float> PanFault; static readonly List<(Vector2 p, Vector2 d, int id)> panOpen = new List<(Vector2, Vector2, int)>(); static int panId;
    }
}
