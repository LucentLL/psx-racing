using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  ROUNDABOUTS (the owner, 12-26: "roundabouts need serious help", and "One of the current race "tracks" in Charlotte has roundabouts and they are equally incorrect").
    //
    //  THE CAUSE   the map knows a ring only as one-way streets that meet; the builder laid each as a street with its own curbs, and what they left between them became the middle.
    //  THE RULE    the pavement of a ring is ONE junction on its surveyed outline (PSX_CITY_OUTLINE145: all its nodes in one group). What stands in it comes from the plan here:
    //              - the middle: a truck apron of light concrete behind a low sloped curb a wheel can climb (3 in high over 12 in), in the shape the photo shows (a circle, or a teardrop where
    //                no lane runs past on one side), and the grass circle behind a curb of its own on it;
    //                a small circle in town may be paved from curb to curb instead (Ken Hoffman Drive at East McCullough Drive): bands of concrete and brick paving, no grass;
    //              - the splitter islands in the arms, in the island plan's own format and by its own builder (CityMeshes.IslandPlan.cs); an old island of that plan inside a ring's outline goes, counted and named.
    //  THE PLAN    <project>/CityPlan/charlotte_roundabouts.bytes ("RBTS" v4, tools/city/ring_plan.py). Baking only, never committed, never in a player.
    //              - the curb and gutter on the outer edge, only on the stretches the photo shows one (named by two points; the curb follows the junction's own outline between them);
    //              - no driveway of a house ends on a ring (Moores Chapel Road had two: the houses stand behind the woods and their drives go elsewhere).
    //              A patch is a mesh in the plan's own triangles, each corner with its height over the pavement; it belongs to one tile, so a ring on a tile border is laid once.
    //  PSX_CITY_ROUNDABOUT=1 (anything else: OFF, nothing here runs, the tiles as before), with PSX_CITY_OUTLINE145=1, PSX_CITY_ISLANDPLAN=1 and PSX_CITY_MEDIANSOLID=1.
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool RoundaboutOn = System.Environment.GetEnvironmentVariable("PSX_CITY_ROUNDABOUT") == "1";
        const string RbFile = "charlotte_roundabouts.bytes"; const byte RbSlope = 0, RbApron = 1, RbGrass = 2, RbPaver = 3;
        public static int RbLaid, RbTris, RbNoRoad, RbCurbM, RbNoDrives;
        struct RbRun { public bool closed; public Vector2[] p, w; public float[] s, h; }
        sealed class RbPatch { public int ring, tx, tz; public Vector2[] p; public float[] h; public int[] tri; public byte[] mat; public List<RbRun> runs = new List<RbRun>(); public Vector2 lo, hi; }
        sealed class RbRing { public int id; public Vector2 c; public List<(Vector2 at, Vector2 up)> yields = new List<(Vector2, Vector2)>(); public List<Vector2> outline = new List<Vector2>(); public Vector2 lo, hi; public List<(Vector2 a, Vector2 b)> curbs = new List<(Vector2, Vector2)>(); public List<Vector2[]> on = new List<Vector2[]>(); public List<RbLine> lines = new List<RbLine>(); public List<RbPath> paths = new List<RbPath>(); }
        sealed class RbLine { public float lawn, walk; public bool end0, end1; public Vector2[] p; public float[] k, gap; public bool[] snap; }   // an outer curb, point by point: the lawn beyond it, the walk's width, from the road's edge to the walk (curb and a strip of grass); k 1 = full height, 0 = dropped to the street at a crossing; snap = goes to the edge of the road as built; end0/end1 = the walk stops here: the grass goes down to the ground behind it
        sealed class RbPath { public float side; public bool walk0, walk1; public Vector2[] l, r; }   // a walk that leaves the curb for a crossing: its two edges, and whether each end meets a walk (or the street)
        static List<RbRing> rbRings; static readonly Dictionary<long, List<RbPatch>> rbAt = new Dictionary<long, List<RbPatch>>(); static bool rbTried; static readonly HashSet<long> rbDriveAt = new HashSet<long>();

        static bool RbReady()
        {
            if (!RoundaboutOn || !Outline145On || !IslandPlanOn || !MedianSolidOn) return false; if (rbTried) return rbRings != null; rbTried = true;
            var by = CityPlanBytes(RbFile); if (by == null) { Debug.LogWarning("[Roundabouts] CityPlan/" + RbFile + " missing: the rings as before"); return false; } if (!IpReady()) return false;
            try
            {
                using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(by)))
                {
                    int ver = new string(r.ReadChars(4)) == "RBTS" ? r.ReadInt32() : 0; if (ver < 2 || ver > 5) throw new System.Exception("not RBTS v2 to v5"); int nr = r.ReadInt32(), np = r.ReadInt32(), ni = r.ReadInt32(), ns = r.ReadInt32(); Vector2 V2() => new Vector2(r.ReadSingle(), r.ReadSingle()); var rings = new List<RbRing>(nr);
                    for (int i = 0; i < nr; i++) { var g = new RbRing { id = r.ReadInt32(), c = V2(), lo = Vector2.one * 1e9f, hi = Vector2.one * -1e9f }; for (int k = r.ReadInt32(); k > 0; k--) { var q = V2(); g.outline.Add(q); g.lo = Vector2.Min(g.lo, q); g.hi = Vector2.Max(g.hi, q); } rings.Add(g); }
                    for (int i = 0; i < np; i++)
                    {
                        var p = new RbPatch { ring = r.ReadInt32(), tx = r.ReadInt32(), tz = r.ReadInt32(), lo = Vector2.one * 1e9f, hi = Vector2.one * -1e9f }; int n = r.ReadInt32(), nt = r.ReadInt32(), nu = r.ReadInt32(); p.p = new Vector2[n]; p.h = new float[n]; p.tri = new int[3 * nt]; p.mat = new byte[nt];
                        for (int k = 0; k < n; k++) { p.p[k] = V2(); p.h[k] = r.ReadSingle(); p.lo = Vector2.Min(p.lo, p.p[k]); p.hi = Vector2.Max(p.hi, p.p[k]); }
                        for (int k = 0; k < nt; k++) { p.tri[3 * k] = r.ReadUInt16(); p.tri[3 * k + 1] = r.ReadUInt16(); p.tri[3 * k + 2] = r.ReadUInt16(); p.mat[k] = r.ReadByte(); }
                        for (int k = 0; k < nu; k++) { var u = new RbRun { closed = r.ReadByte() != 0 }; int m = r.ReadInt32(); u.p = new Vector2[m]; u.w = new Vector2[m]; u.s = new float[m]; u.h = new float[m]; for (int j = 0; j < m; j++) { u.p[j] = V2(); u.w[j] = V2(); u.s[j] = r.ReadSingle(); u.h[j] = r.ReadSingle(); } p.runs.Add(u); }
                        long key = LKey(p.tx, p.tz); if (!rbAt.TryGetValue(key, out var l)) rbAt[key] = l = new List<RbPatch>(1); l.Add(p);
                    }
                    // the splitter islands: the island plan's rows. An island of that plan that stands inside a ring's outline makes room
                    int gone = 0; var names = new List<string>();
                    foreach (var g in rings)
                    {
                        bool In(IpPiece q) { var m = 0.5f * (q.lo + q.hi); return m.x > g.lo.x && m.y > g.lo.y && m.x < g.hi.x && m.y < g.hi.y && JunctionOutline.InPoly(g.outline, m); }
                        foreach (var q in ipAll) if (In(q)) { gone++; names.Add($"island {q.id} at {q.v[0].p} (ring {g.id})"); }
                        ipAll.RemoveAll(In); foreach (var l in ipOf.Values) l.RemoveAll(In); ipSigns.RemoveAll(s => JunctionOutline.InPoly(g.outline, s.Item1));
                    }
                    for (int i = 0; i < ni; i++)
                    {
                        var p = new IpPiece { id = r.ReadInt32(), tx = r.ReadInt16(), tz = r.ReadInt16(), kind = r.ReadByte(), src = r.ReadByte(), flat = r.ReadByte() != 0 }; int n = r.ReadUInt16(); p.v = new IpV[n]; p.lo = Vector2.one * 1e9f; p.hi = -p.lo; var ring = new List<Vector2>(n);
                        for (int k = 0; k < n; k++) { byte f = r.ReadByte(); var v = new IpV { curb = (f & 1) != 0, inner = (f & 2) != 0, p = V2(), k = r.ReadByte() / 255f }; if (v.inner) { v.a = V2(); v.b = V2(); v.t = r.ReadSingle(); } else { v.w = V2(); v.s = r.ReadSingle(); } p.v[k] = v; p.lo = Vector2.Min(p.lo, v.p); p.hi = Vector2.Max(p.hi, v.p); ring.Add(v.p); }
                        var t = new List<int>(); if (!CiEars(ring, t)) { Debug.LogWarning($"[Roundabouts] splitter {p.id} at {p.v[0].p} has no triangles"); continue; } p.tri = t.ToArray(); ipAll.Add(p); long key = LKey(p.tx, p.tz); if (!ipOf.TryGetValue(key, out var m)) ipOf[key] = m = new List<IpPiece>(); m.Add(p);
                    }
                    for (int i = 0; i < ns; i++) { var m = V2(); var q = V2(); var look = V2(); ipSigns.Add((m, q, look, r.ReadInt32())); }
                    foreach (var g in rings) for (int k = r.ReadInt32(); k > 0; k--) { var a = V2(); g.curbs.Add((a, V2())); }
                    if (ver >= 3) foreach (var g in rings) for (int k = r.ReadInt32(); k > 0; k--) { var a = V2(); g.yields.Add((a, V2())); }
                    if (ver >= 4) foreach (var g in rings) for (int k = 0; k < g.curbs.Count; k++) { var q = new Vector2[r.ReadInt32()]; for (int i = 0; i < q.Length; i++) q[i] = V2(); g.on.Add(q); }   // a curb that runs on along an arm, past the ring's own pavement
                    if (ver >= 5) foreach (var g in rings)
                    {
                        for (int k = r.ReadInt32(); k > 0; k--) { var q = new RbLine { lawn = r.ReadSingle(), walk = r.ReadSingle(), end0 = r.ReadByte() != 0, end1 = r.ReadByte() != 0 }; int m = r.ReadInt32(); q.p = new Vector2[m]; q.k = new float[m]; q.gap = new float[m]; q.snap = new bool[m]; for (int i = 0; i < m; i++) { q.p[i] = V2(); q.k[i] = r.ReadSingle(); q.gap[i] = r.ReadSingle(); q.snap[i] = r.ReadByte() != 0; } g.lines.Add(q); }
                        for (int k = r.ReadInt32(); k > 0; k--) { var q = new RbPath { side = r.ReadSingle(), walk0 = r.ReadByte() != 0, walk1 = r.ReadByte() != 0 }; int m = r.ReadInt32(); q.l = new Vector2[m]; q.r = new Vector2[m]; for (int i = 0; i < m; i++) { q.l[i] = V2(); q.r[i] = V2(); } g.paths.Add(q); }
                    }
                    rbRings = rings; Debug.Log($"[Roundabouts] {nr} rings, {np} patches, {ni} splitter pieces, {ns} signs loaded; {gone} pieces of old islands inside a ring gone{(gone > 0 ? ": " + string.Join("; ", names) : "")}");
                }
            }
            catch (System.Exception ex) { rbRings = null; rbAt.Clear(); Debug.LogWarning("[Roundabouts] " + RbFile + " unreadable (" + ex.Message + ")"); }
            return rbRings != null;
        }

        /// <summary>The ramps that end at a ring, on over plain joints (from the street file alone: the rings' own plan is read later).</summary>
        static HashSet<int> RingRamps(CityMap map)
        {
            var got = new HashSet<int>(); var todo = new Queue<int>(); var seen = new HashSet<int>(); foreach (var e in map.edges) if (e.roundabout) { if (seen.Add(e.a)) todo.Enqueue(e.a); if (seen.Add(e.b)) todo.Enqueue(e.b); }
            while (todo.Count > 0) { int n = todo.Dequeue(); var es = map.nodeEdges[n]; if (es == null) continue; bool ring = false; foreach (int i in es) ring |= map.edges[i].roundabout; if (!ring && es.Count != 2) continue; foreach (int i in es) { var e = map.edges[i]; if (!e.link || e.roundabout || !got.Add(i)) continue; int far = e.a == n ? e.b : e.a; if (seen.Add(far)) todo.Enqueue(far); } }
            return got;
        }

        /// <summary>The yield signs of the rings in this tile: the foot, and the way the face looks (away from the ring); null when there is none.</summary>
        internal static List<(Vector2 at, Vector2 up)> RbYields(int tx, int tz)
        {
            if (!RbReady()) return null; List<(Vector2, Vector2)> o = null; var lo = new Vector2(tx, tz) * TileSize; foreach (var g in rbRings) foreach (var y in g.yields) if (y.at.x >= lo.x && y.at.y >= lo.y && y.at.x < lo.x + TileSize && y.at.y < lo.y + TileSize) (o ??= new List<(Vector2, Vector2)>()).Add(y); return o;
        }

        /// <summary>Is a point inside a ring's outline, or within pad of it?</summary>
        internal static bool RbAtRing(Vector2 p, float pad)
        {
            if (!RbReady()) return false;
            foreach (var g in rbRings)
            {
                if (p.x < g.lo.x - pad || p.y < g.lo.y - pad || p.x > g.hi.x + pad || p.y > g.hi.y + pad) continue; if (JunctionOutline.InPoly(g.outline, p)) return true;
                for (int i = 0, n = g.outline.Count; i < n; i++) { Vector2 a = g.outline[i], d = g.outline[(i + 1) % n] - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, d) / Mathf.Max(1e-6f, d.sqrMagnitude)); if ((a + t * d - p).sqrMagnitude < pad * pad) return true; }
            }
            return false;
        }

        /// <summary>After the medians' solids: the middles of the rings in this tile, on the junction's own pavement.</summary>
        static void Roundabouts(CityMap map, Trims trims, TileMeshes tm, Vector2 min) { if (!RbReady()) return; RbMiddles(map, trims, tm, min); RbCurbs(map, trims, tm, min); RbPaths(map, trims, tm, min); }
        static void RbMiddles(CityMap map, Trims trims, TileMeshes tm, Vector2 min)
        {
            int tx = Mathf.FloorToInt(min.x / TileSize + 0.5f), tz = Mathf.FloorToInt(min.y / TileSize + 0.5f); rbAt.TryGetValue(LKey(tx, tz), out var l); l = l ?? new List<RbPatch>(); var o = tm.origin; var feet = new List<Vector3[]>();
            // the middle's parts in the tiles beside it: an old island is laid whole by one tile and reaches over the border (Sunset Road, x -7680); they only clear, their own tile lays them
            var all = new List<RbPatch>(l); for (int a = -1; a <= 1; a++) for (int b = -1; b <= 1; b++) if ((a != 0 || b != 0) && rbAt.TryGetValue(LKey(tx + a, tz + b), out var m)) all.AddRange(m); if (all.Count == 0) return;
            spTris.Clear(); foreach (var g in spGrid.Values) g.Clear();
            foreach (var p in all)
            {
                bool own = l.Contains(p); MsGather(map, trims, p.lo - Vector2.one * 3f, p.hi + Vector2.one * 3f); int n = p.p.Length; var f = new Vector3[n]; int miss = 0; float sum = 0f;
                for (int k = 0; k < n; k++) { float y = CiRoadY(p.p[k], 0.02f); if (float.IsNaN(y)) miss++; else sum += y; f[k] = new Vector3(p.p[k].x, y, p.p[k].y); }
                if (miss == n && !own) continue; if (miss == n) { RbNoRoad++; feet.Add(null); Debug.LogWarning($"[Roundabouts] ring {p.ring}: no pavement under its middle in tile {tx},{tz}"); continue; }
                if (miss > 0) { if (own) RbNoRoad += miss; for (int k = 0; k < n; k++) if (float.IsNaN(f[k].y)) { float bd = 1e9f; for (int j = 0; j < n; j++) if (j != k && !float.IsNaN(f[j].y)) { float d = (p.p[j] - p.p[k]).sqrMagnitude; if (d < bd) { bd = d; f[k].y = f[j].y; } } } if (own) Debug.LogWarning($"[Roundabouts] ring {p.ring}: {miss} of {n} corners have no pavement under them, the first height beside them taken"); }
                if (own) feet.Add(f); Vector3 dn = Vector3.down * RoadsideRules.EdgeDropM; for (int q = 0; q + 2 < p.tri.Length; q += 3) MsMask3(f[p.tri[q]] + dn, f[p.tri[q + 1]] + dn, f[p.tri[q + 2]] + dn);
            }
            if (spTris.Count > 0) { foreach (var s in new[] { Slot.Ground, Slot.Pavement, Slot.Sidewalk, Slot.MedianBed, Slot.WalkPaver }) SpClearBucket(buckets[(int)s], "roundabout " + s); SpClearBucket(kerbBucket, "roundabout kerbs"); SpClearBucket(bankBucket, "roundabout banks"); SpClearBucket(structBucket, "roundabout gutters"); MsClearPlants(o); }
            for (int i = 0; i < l.Count; i++)
            {
                var p = l[i]; var f = feet[i]; if (f == null) continue; RbLaid++; Vector3 V(int k) => f[k] + Vector3.up * p.h[k]; RbArrowPlaces(p, tx, tz, V);
                for (int q = 0; q + 2 < p.tri.Length; q += 3)
                {
                    Vector3 a = V(p.tri[q]), b = V(p.tri[q + 1]), c = V(p.tri[q + 2]); if (MsArea(a, b, c) < 1e-5f) continue; if (p.mat[q / 3] == RbPaver) { Vector2 U(Vector3 v) => new Vector2(v.x / PaverTexM, v.z / PaverTexM); PaverBucket.Tri(a - o, b - o, c - o, U(a), U(b), U(c)); RbTris++; if (groundLog != null) groundLog.Add((groundTag + " roundabout", a, b, c)); continue; } int top = p.mat[q / 3] == RbGrass ? MedianTopGrass : MedianTopConcrete; MedianTopBucket(top).Tri(a - o, b - o, c - o, MedianTopUV(top, a.x, a.z), MedianTopUV(top, b.x, b.z), MedianTopUV(top, c.x, c.z)); RbTris++;
                    if (groundLog != null) groundLog.Add((groundTag + " roundabout", a, b, c));
                }
                foreach (var u in p.runs)
                {
                    int m = u.p.Length; var p0 = new Vector3[m]; var p1 = new Vector3[m]; var p2 = new Vector3[m];
                    for (int k = 0; k < m; k++) { float y = CiRoadY(u.p[k], 0.02f); if (float.IsNaN(y)) y = f[0].y; var b = new Vector3(u.p[k].x, y + u.h[k], u.p[k].y); p0[k] = b + Vector3.down * 0.03f; p1[k] = b + new Vector3(u.w[k].x * CurbFaceOut, CurbFaceH, u.w[k].y * CurbFaceOut); p2[k] = b + new Vector3(u.w[k].x * CurbNoseOut, CurbH, u.w[k].y * CurbNoseOut); }
                    for (int k = 0; k + 1 < m || (u.closed && k < m); k++) { int j = (k + 1) % m; float s1 = u.s[k] + Vector2.Distance(u.p[k], u.p[j]); MsKerb(p0[k], p1[k], p2[k], p0[j], p1[j], p2[j], u.s[k] / WalkTexM, s1 / WalkTexM, o); RbTris += 4; }
                }
            }
        }

        /// <summary>Is this place inside a ring's outline? Its islands are all read there: the strip between two one-way streets builds none of its own (Sunset Road, between the two rings).</summary>
        static bool RbInside(Vector2 p)
        {
            if (!RbReady()) return false;
            foreach (var g in rbRings) if (p.x > g.lo.x && p.y > g.lo.y && p.x < g.hi.x && p.y < g.hi.y && JunctionOutline.InPoly(g.outline, p)) return true;
            return false;
        }

        /// <summary>A house's driveway never ends on a ring (within 13 ft of its pavement).</summary>
        public static bool RbNoDrive(Vector2 foot)
        {
            if (!RoundaboutOn || !RbReady()) return false;
            foreach (var g in rbRings)
            {
                if (foot.x < g.lo.x - 4f || foot.y < g.lo.y - 4f || foot.x > g.hi.x + 4f || foot.y > g.hi.y + 4f) continue; bool on = JunctionOutline.InPoly(g.outline, foot);
                for (int i = 0; i < g.outline.Count && !on; i++) on = PvSeg(foot, g.outline[i], g.outline[(i + 1) % g.outline.Count]) < 4f;
                if (on) { if (rbDriveAt.Add(LKey(Mathf.RoundToInt(foot.x / 4f), Mathf.RoundToInt(foot.y / 4f)))) { RbNoDrives++; Debug.Log($"[Roundabouts] ring {g.id}: no driveway at ({foot.x:0.0}, {foot.y:0.0})"); } return true; }
            }
            return false;
        }

        const float RbTopM = 0.30f, RbLawnM = 1.8f, RbRunOutM = 3f;
        /// <summary>The outer curb of a ring: a 2 ft gutter on the road's edge, a 6 in curb, and the lawn from its top down (or up) to the ground 6 ft out. It runs out to street level over the last 10 ft, and its gutter grows out of the pavement edge over the same length.</summary>
        static void RbCurbs(CityMap map, Trims trims, TileMeshes tm, Vector2 min)
        {
            var o = tm.origin; var max = min + Vector2.one * TileSize; var runs = new List<(Vector2[] p, Vector2[] w, float[] s, float[] k, float[] gap, float[] pan, float lawn, float walk, bool end0, bool end1)>();
            foreach (var g in rbRings)
            {
                if (g.hi.x < min.x - 40f || g.hi.y < min.y - 40f || g.lo.x > max.x + 40f || g.lo.y > max.y + 40f) continue;
                void Cut(List<Vector2> P, Vector2[] W, List<float> S, System.Func<int, float> K, List<float> gap, float lawn, float walk, bool end0, bool end1, System.Func<int, float> G = null)
                {
                    for (int i = 0; i + 1 < P.Count; )
                    {
                        bool In(int q) { var t = 0.5f * (P[q] + P[q + 1]); return t.x >= min.x && t.y >= min.y && t.x < max.x && t.y < max.y; }
                        if (!In(i)) { i++; continue; } int j = i; while (j + 2 < P.Count && In(j + 1)) j++; int z = j + 2 - i; var rp = new Vector2[z]; var rw = new Vector2[z]; var rs = new float[z]; var rk = new float[z]; var rg = new float[z]; var rq = new float[z];
                        for (int q = 0; q < z; q++) { rg[q] = gap == null ? 0f : gap[i + q]; rp[q] = P[i + q]; rw[q] = W[i + q]; rs[q] = S[i + q]; rk[q] = K(i + q); rq[q] = CurbGutterM * (G == null ? 1f : Mathf.Max(0.03f, G(i + q))); } runs.Add((rp, rw, rs, rk, rg, rq, lawn, walk, end0 && i == 0, end1 && j + 2 == P.Count)); i = j + 1;
                    }
                }
                foreach (var c0 in g.lines)
                {
                    int m = c0.p.Length; Vector2 q0 = c0.p[0], q1 = q0; foreach (var q in c0.p) { q0 = Vector2.Min(q0, q); q1 = Vector2.Max(q1, q); } if (q1.x < min.x || q1.y < min.y || q0.x > max.x || q0.y > max.y) continue; MsGather(map, trims, q0 - Vector2.one * 4f, q1 + Vector2.one * 4f);
                    Vector2[] Out(IList<Vector2> v) { var w = new Vector2[v.Count]; for (int i = 0; i < v.Count; i++) { var d = (v[Mathf.Min(i + 1, v.Count - 1)] - v[Mathf.Max(i - 1, 0)]).normalized; w[i] = new Vector2(d.y, -d.x); } return w; }   // (the land is on the right)
                    var W = Out(c0.p); var P = new List<Vector2>(m); var S = new List<float>(m); var K = new List<float>(m); var GP = new List<float>(m);
                    for (int i = 0; i < m; i++)
                    {
                        var q = c0.p[i]; if (c0.snap[i]) { bool hit = false; for (float off = 1.6f; off > -1.6f; off -= 0.02f) if (!float.IsNaN(CiRoadY(q + W[i] * off, 0.005f))) { hit = off < 1.59f; q += W[i] * off; break; } if (!hit) { RbNoRoad++; continue; } }
                        if (P.Count > 0 && (q - P[P.Count - 1]).sqrMagnitude < 0.0025f) continue; S.Add(P.Count == 0 ? 0f : S[S.Count - 1] + (q - P[P.Count - 1]).magnitude); P.Add(q); K.Add(c0.k[i]); GP.Add(c0.gap[i]);
                    }
                    if (P.Count > 1) Cut(P, Out(P), S, i => K[i], GP, c0.lawn, c0.walk, c0.end0, c0.end1);
                }
                if (g.curbs.Count == 0) continue; List<Vector2> L = g.outline;
                if (olAll != null) foreach (var x in olAll) if (x.b.nodes.Contains(g.id) && olOf.TryGetValue(x.b.ownerNode, out var y) && y == x) { L = new List<Vector2>(); foreach (var q in x.b.res.outline) L.Add(q + x.b.origin); break; }   // (the edge as it is built, not as it was read)
                int n = L.Count; var at = new float[n + 1]; for (int i = 0; i < n; i++) at[i + 1] = at[i] + (L[(i + 1) % n] - L[i]).magnitude; float all = at[n];
                float Near(Vector2 q) { float bd = 1e9f, bs = 0f; for (int i = 0; i < n; i++) { var d = L[(i + 1) % n] - L[i]; float l2 = d.sqrMagnitude; if (l2 < 1e-8f) continue; float t = Mathf.Clamp01(Vector2.Dot(q - L[i], d) / l2), e = (L[i] + d * t - q).sqrMagnitude; if (e < bd) { bd = e; bs = at[i] + Mathf.Sqrt(l2) * t; } } return bs; }
                Vector2 At(float s) { s = Mathf.Repeat(s, all); int i = 0; while (i + 1 < n && at[i + 1] < s) i++; float l = at[i + 1] - at[i]; return Vector2.Lerp(L[i], L[(i + 1) % n], l < 1e-6f ? 0f : (s - at[i]) / l); }
                for (int cu = 0; cu < g.curbs.Count; cu++)
                {
                    var (a, b) = g.curbs[cu]; var on = cu < g.on.Count ? g.on[cu] : null;
                    float s0 = Near(a), len = Mathf.Repeat(Near(b) - s0, all); if (len < 2f) continue; int m = Mathf.Max(3, Mathf.CeilToInt(len / 1.1f)); var S = new List<float>(m + 8); for (int i = 0; i <= m; i++) S.Add(len * i / m);
                    for (int i = 0; i < m; i++) { Vector2 u = At(s0 + S[i]), v = At(s0 + len * (i + 1) / m); for (int ax = 0; ax < 2; ax++) { float fu = u[ax] / TileSize, fv = v[ax] / TileSize; if (Mathf.FloorToInt(fu) != Mathf.FloorToInt(fv)) S.Add(len * (i + (Mathf.Max(Mathf.Floor(fu), Mathf.Floor(fv)) - fu) / (fv - fu)) / m); } }
                    S.Sort(); var P = new List<Vector2>(); foreach (float s in S) P.Add(At(s0 + s)); int c = P.Count; var W = new Vector2[c];
                    for (int i = 0; i < c; i++) { var d = (At(s0 + Mathf.Min(S[i] + 0.6f, len)) - At(s0 + Mathf.Max(S[i] - 0.6f, 0f))).normalized; W[i] = new Vector2(d.y, -d.x); }   // (counterclockwise: the land is on the right)
                    if (on != null && on.Length > 1)
                    {
                        // on along the arm: each point goes to the edge of the road as it is built there
                        Vector2 q0 = on[0], q1 = q0; foreach (var q in on) { q0 = Vector2.Min(q0, q); q1 = Vector2.Max(q1, q); } MsGather(map, trims, q0 - Vector2.one * 4f, q1 + Vector2.one * 4f); var P2 = new List<Vector2>();
                        for (int i = 0; i < on.Length; i++)
                        {
                            var d = (on[Mathf.Min(i + 1, on.Length - 1)] - on[Mathf.Max(i - 1, 0)]).normalized; var w = new Vector2(d.y, -d.x);
                            for (float off = 1.2f; off > -1.2f; off -= 0.02f) if (!float.IsNaN(CiRoadY(on[i] + w * off, 0.005f))) { if (off < 1.19f) P2.Add(on[i] + w * off); break; }
                        }
                        for (int i = 1; i + 1 < P2.Count; i++) P2[i] = Vector2.Lerp(P2[i], 0.5f * (P2[i - 1] + P2[i + 1]), 0.5f);
                        var W2 = new List<Vector2>(W); foreach (var q in P2) { float l = (q - P[P.Count - 1]).magnitude; if (l < 0.05f || Vector2.Dot(q - P[P.Count - 1], P[P.Count - 1] - P[P.Count - 2]) <= 0f) continue; S.Add(S[S.Count - 1] + l); P.Add(q); }
                        for (int i = c - 1; i < P.Count; i++) { var d = (P[Mathf.Min(i + 1, P.Count - 1)] - P[Mathf.Max(i - 1, 0)]).normalized; var w = new Vector2(d.y, -d.x); if (i < W2.Count) W2[i] = w; else W2.Add(w); }
                        c = P.Count; W = W2.ToArray(); len = S[c - 1];
                    }
                    Cut(P, W, S, q => Mathf.Clamp01(Mathf.Min(S[q], len - S[q]) / RbRunOutM), null, RbLawnM, 0f, false, false, q => Mathf.Clamp01(Mathf.Min(S[q], len - S[q]) / RbRunOutM));   // (12-30: the curb begins flush and its gutter grows out of the pavement's edge, both over 10 ft)
                }
            }
            if (runs.Count == 0) return; spTris.Clear(); foreach (var q in spGrid.Values) q.Clear(); var Y = new List<(float[] r, float[] n, float[] g)>(); var caps = new List<(Vector3[] a, Vector3[] b)>();
            foreach (var u in runs)
            {
                int n = u.p.Length; Vector2 lo = Vector2.one * 1e9f, hi = -lo; foreach (var q in u.p) { lo = Vector2.Min(lo, q); hi = Vector2.Max(hi, q); } MsGather(map, trims, lo - Vector2.one * 3f, hi + Vector2.one * 3f); var r = new float[n]; var i6 = new float[n]; var gy = new float[n];
                for (int k = 0; k < n; k++) { r[k] = CiRoadY(u.p[k] - u.w[k] * 0.04f, 0.05f); i6[k] = CiRoadY(u.p[k] - u.w[k] * u.pan[k], 0.05f); if (float.IsNaN(i6[k])) i6[k] = r[k]; if (float.IsNaN(r[k])) { RbNoRoad++; continue; } float y = RbGroundY(u.p[k] + u.w[k] * Far(u.lawn, u.gap[k], u.walk), r[k], o); gy[k] = float.IsNaN(y) ? r[k] - 0.02f : y; }
                for (int e = 0; e < 2; e++) if (e == 0 ? u.end0 : u.end1)
                {
                    // where the walk stops: a slope of grass from its end down to the ground, 3 ft long
                    int k = e == 0 ? 0 : n - 1, j = e == 0 ? 1 : n - 2; var d = (u.p[k] - u.p[j]).normalized; float a = Mathf.Max(u.gap[k], RbTopM), top = r[k] + Mathf.Lerp(0.004f, CurbH, u.k[k]); if (float.IsNaN(r[k]) || !(u.p[k].x >= min.x && u.p[k].y >= min.y && u.p[k].x < max.x && u.p[k].y < max.y)) continue;
                    var A = new Vector3[4]; var B = new Vector3[4]; for (int i = 0; i < 4; i++) { float off = i == 0 ? 0.62f : i == 1 ? a : i == 2 ? a + u.walk : a + u.walk + u.lawn; if (i == 1 && off < 0.64f) off = 0.64f; var p = u.p[k] + u.w[k] * off; float y = i == 3 ? gy[k] : i == 2 ? top + 0.02f * u.walk : top; A[i] = new Vector3(p.x, y, p.y); p += d * 0.9f; float g = RbGroundY(p, y, o); B[i] = new Vector3(p.x, float.IsNaN(g) ? y - 0.02f : g, p.y); }
                    caps.Add((A, B));
                }
                Y.Add((r, i6, gy)); for (int k = 0; k + 1 < n; k++) { if (float.IsNaN(r[k]) || float.IsNaN(r[k + 1])) continue; float d = 0.5f; Vector3 A = V3(u.p[k], r[k] - d), B = V3(u.p[k + 1], r[k + 1] - d), C = V3(u.p[k + 1] + u.w[k + 1] * Far(u.lawn, u.gap[k + 1], u.walk), gy[k + 1] - d), D = V3(u.p[k] + u.w[k] * Far(u.lawn, u.gap[k], u.walk), gy[k] - d); MsMask3(A, B, C); MsMask3(A, C, D); }
            }
            foreach (var (A, B) in caps) for (int i = 0; i < 3; i++) MsMask(A[i] + Vector3.down * 0.5f, A[i + 1] + Vector3.down * 0.5f, B[i + 1] + Vector3.down * 0.5f, B[i] + Vector3.down * 0.5f);
            Vector3 V3(Vector2 q, float y) => new Vector3(q.x, y, q.y); float Far(float lawn, float gap, float walk) => walk > 0f ? Mathf.Max(gap, RbTopM) + walk + lawn : lawn;
            foreach (var s in new[] { Slot.Ground, Slot.Pavement, Slot.Sidewalk, Slot.MedianBed, Slot.WalkPaver }) SpClearBucket(buckets[(int)s], "roundabout edge " + s); SpClearBucket(kerbBucket, "roundabout edge kerbs"); SpClearBucket(bankBucket, "roundabout edge banks"); MsClearPlants(o); foreach (var (A, B) in caps) for (int i = 0; i < 3; i++) RbLawn(A[i], A[i + 1], B[i + 1], B[i], o); foreach (var (A, B) in caps) { RbSkirt(A[0], B[0], o); RbSkirt(A[3], B[3], o); for (int i = 0; i < 3; i++) RbSkirt(B[i], B[i + 1], o); }
            for (int x = 0; x < runs.Count; x++)
            {
                var u = runs[x]; var (r, i6, gy) = Y[x]; int n = u.p.Length; var pb = PanBand; float dn = RoadsideRules.EdgeDropM;
                for (int k = 0; k + 1 < n; k++)
                {
                    if (float.IsNaN(r[k]) || float.IsNaN(r[k + 1])) continue; float s0 = u.s[k], s1 = u.s[k + 1]; RbCurbM += Mathf.RoundToInt(100f * (s1 - s0));
                    Vector3 F(int q, float off, float up) => V3(u.p[q] + u.w[q] * off, r[q] + up); float T(int q, float full) => Mathf.Lerp(0.004f, full, u.k[q]);
                    structBucket.Up(F(k, 0f, GutterLiftM) - o, V3(u.p[k] - u.w[k] * u.pan[k], i6[k] + GutterLiftM) - o, V3(u.p[k + 1] - u.w[k + 1] * u.pan[k + 1], i6[k + 1] + GutterLiftM) - o, F(k + 1, 0f, GutterLiftM) - o, new Vector2(s0 / 8f, pb.y), new Vector2(s0 / 8f, pb.y + pb.height * u.pan[k] / CurbGutterM), new Vector2(s1 / 8f, pb.y + pb.height * u.pan[k + 1] / CurbGutterM), new Vector2(s1 / 8f, pb.y));
                    MsKerb(F(k, 0f, -dn), F(k, CurbFaceOut, T(k, CurbFaceH)), F(k, CurbNoseOut, T(k, CurbH)), F(k + 1, 0f, -dn), F(k + 1, CurbFaceOut, T(k + 1, CurbFaceH)), F(k + 1, CurbNoseOut, T(k + 1, CurbH)), s0 / WalkTexM, s1 / WalkTexM, o);
                    Vector3 a0 = F(k, CurbNoseOut, T(k, CurbH)), a1 = F(k + 1, CurbNoseOut, T(k + 1, CurbH)), b0 = F(k, RbTopM, T(k, CurbH)), b1 = F(k + 1, RbTopM, T(k + 1, CurbH)), c0 = V3(u.p[k] + u.w[k] * Far(u.lawn, u.gap[k], u.walk), gy[k]), c1 = V3(u.p[k + 1] + u.w[k + 1] * Far(u.lawn, u.gap[k + 1], u.walk), gy[k + 1]);
                    if (u.walk > 0f || u.lawn > 1f) RbSkirt(c0, c1, o);
                    RbTop(MedianTopConcrete, a0, b0, b1, a1, o); if (u.walk <= 0f) { if (k == 0) RbSkirt(b0, c0, o); if (k + 2 == n) RbSkirt(b1, c1, o); RbTop(MedianTopGrass, b0, c0, c1, b1, o); continue; }
                    // the walk behind the curb, a strip of grass between them; at a crossing the strip is paved and the walk comes down with the curb
                    float up0 = T(k, CurbH), up1 = T(k + 1, CurbH), wr = 0.02f * u.walk; float q0 = Mathf.Max(u.gap[k], RbTopM), q1 = Mathf.Max(u.gap[k + 1], RbTopM); Vector3 g0 = F(k, q0, up0), g1 = F(k + 1, q1, up1), h0 = F(k, q0 + u.walk, up0 + wr), h1 = F(k + 1, q1 + u.walk, up1 + wr);
                    if (q0 > RbTopM + 0.01f || q1 > RbTopM + 0.01f) { if (u.k[k] < 0.99f || u.k[k + 1] < 0.99f) RbWalkQuad(b0, g0, g1, b1, s0, s1, o); else RbTop(MedianTopGrass, b0, g0, g1, b1, o); }
                    RbWalkQuad(g0, h0, h1, g1, s0, s1, o); RbTop(MedianTopGrass, h0, c0, c1, h1, o); if (k == 0) { RbSkirt(b0, g0, o); RbSkirt(g0, h0, o); RbSkirt(h0, c0, o); } if (k + 2 == n) { RbSkirt(b1, g1, o); RbSkirt(g1, h1, o); RbSkirt(h1, c1, o); }
                }
            }
        }
        /// <summary>A piece of lawn, facing up whichever way round its corners come.</summary>
        static void RbLawn(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 o) { if ((b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x) + (c.x - a.x) * (d.z - a.z) - (c.z - a.z) * (d.x - a.x) > 0f) RbTop(MedianTopGrass, a, b, c, d, o); else RbTop(MedianTopGrass, a, d, c, b, o); }
        /// <summary>A foot of bank under the edge of a lawn, seen from both sides: the ground beside it may lie an inch or a few lower, and no slot stays to look under.</summary>
        static void RbSkirt(Vector3 a, Vector3 b, Vector3 o) { var x = Vector3.down * 0.35f; RbTop(MedianTopGrass, a, a + x, b + x, b, o); RbTop(MedianTopGrass, b, b + x, a + x, a, o); }
        static void RbTop(int kind, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 o) { var bk = MedianTopBucket(kind); Vector2 G(Vector3 v) => MedianTopUV(kind, v.x, v.z); bk.Tri(a - o, b - o, c - o, G(a), G(b), G(c)); bk.Tri(a - o, c - o, d - o, G(a), G(c), G(d)); RbLog(a, b, c, d); }
        /// <summary>One slab of walk: a and d on the side of the street, s along it.</summary>
        static void RbWalkQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float s0, float s1, Vector3 o) { float w0 = new Vector2(b.x - a.x, b.z - a.z).magnitude / WalkTexM, w1 = new Vector2(c.x - d.x, c.z - d.z).magnitude / WalkTexM; WalkBucket.Up(a - o, b - o, c - o, d - o, new Vector2(s0 / WalkTexM, 0f), new Vector2(s0 / WalkTexM, w0), new Vector2(s1 / WalkTexM, w1), new Vector2(s1 / WalkTexM, 0f)); RbLog(a, b, c, d); }
        static void RbLog(Vector3 a, Vector3 b, Vector3 c, Vector3 d) { RbTris += 2; if (groundLog != null) { groundLog.Add((groundTag + " roundabout edge", a, b, c)); groundLog.Add((groundTag + " roundabout edge", a, c, d)); } }
        /// <summary>The walks that leave the curb and cross the grass to a crossing: from the walk's height down to the street's, a foot or two of grass to the ground on either side.</summary>
        static void RbPaths(CityMap map, Trims trims, TileMeshes tm, Vector2 min)
        {
            var o = tm.origin; var max = min + Vector2.one * TileSize; var todo = new List<(Vector3[] l, Vector3[] r, Vector3[] ol, Vector3[] or, float[] s, bool[] here)>();
            foreach (var g in rbRings) foreach (var p in g.paths)
            {
                int n = p.l.Length; var c = Vector2.zero; for (int i = 0; i < n; i++) c += (p.l[i] + p.r[i]) / (2 * n); bool In(int i) { var m = 0.25f * (p.l[i] + p.l[i + 1] + p.r[i] + p.r[i + 1]); return m.x >= min.x && m.y >= min.y && m.x < max.x && m.y < max.y; } bool any = false; for (int i = 0; i + 1 < n; i++) any |= In(i); if (!any) continue;   // (every tile it crosses works it out whole and lays its own part)
                var L = (Vector2[])p.l.Clone(); var R = (Vector2[])p.r.Clone(); Vector2 lo = c, hi = c; for (int i = 0; i < n; i++) { lo = Vector2.Min(lo, Vector2.Min(L[i], R[i])); hi = Vector2.Max(hi, Vector2.Max(L[i], R[i])); } MsGather(map, trims, lo - Vector2.one * 4f, hi + Vector2.one * 4f);
                var hl = new float[n]; var hr = new float[n]; var s = new float[n]; bool ok = true;
                for (int e = 0; e < 2; e++)
                {
                    int i = e == 0 ? 0 : n - 1, j = e == 0 ? 1 : n - 2; var d = (L[i] + R[i] - L[j] - R[j]).normalized;
                    if (e == 0 ? p.walk0 : p.walk1)
                    {
                        // the walk's height here is the curb's top, 2 percent up from it: the road's edge is on its left side, a few feet off
                        var w = (L[i] - R[i]).normalized; float y = float.NaN; for (float a = 0.1f; a < 2.4f; a += 0.02f) { y = CiRoadY(L[i] + w * a, 0.005f); if (!float.IsNaN(y)) break; } hl[i] = y + CurbH; hr[i] = hl[i] + 0.02f * (L[i] - R[i]).magnitude;
                    }
                    else for (int sd = 0; sd < 2; sd++) { var q = sd == 0 ? L[i] : R[i]; float y = float.NaN; for (float a = -1.4f; a < 1.6f; a += 0.02f) { y = CiRoadY(q + d * a, 0.005f); if (float.IsNaN(y)) continue; q += d * (a - CurbNoseOut - 0.01f); break; } if (sd == 0) { L[i] = q; hl[i] = y + 0.006f; } else { R[i] = q; hr[i] = y + 0.006f; } }
                    ok &= !float.IsNaN(hl[i]) && !float.IsNaN(hr[i]);
                }
                if (!ok) { RbNoRoad++; Debug.LogWarning($"[Roundabouts] ring {g.id}: the walk at {c} finds no walk or no street at an end, left out"); continue; }
                for (int i = 1; i < n; i++) s[i] = s[i - 1] + 0.5f * (L[i] + R[i] - L[i - 1] - R[i - 1]).magnitude; for (int i = 1; i + 1 < n; i++) { float t = s[i] / s[n - 1]; hl[i] = Mathf.Lerp(hl[0], hl[n - 1], t); hr[i] = Mathf.Lerp(hr[0], hr[n - 1], t); }
                var l3 = new Vector3[n]; var r3 = new Vector3[n]; var ol = new Vector3[n]; var or = new Vector3[n];
                for (int i = 0; i < n; i++)
                {
                    var x = (L[i] - R[i]).normalized * p.side; l3[i] = new Vector3(L[i].x, hl[i], L[i].y); r3[i] = new Vector3(R[i].x, hr[i], R[i].y); float a = RbGroundY(L[i] + x, hl[i], o), b = RbGroundY(R[i] - x, hr[i], o);
                    ol[i] = new Vector3(L[i].x + x.x, float.IsNaN(a) ? hl[i] - 0.02f : a, L[i].y + x.y); or[i] = new Vector3(R[i].x - x.x, float.IsNaN(b) ? hr[i] - 0.02f : b, R[i].y - x.y);
                }
                var here = new bool[n]; for (int i = 0; i + 1 < n; i++) here[i] = In(i); todo.Add((l3, r3, ol, or, s, here));
            }
            if (todo.Count == 0) return; spTris.Clear(); foreach (var q in spGrid.Values) q.Clear(); var dn = Vector3.down * 0.5f;
            foreach (var u in todo) for (int k = 0; k + 1 < u.l.Length; k++) if (u.here[k]) { MsMask(u.ol[k] + dn, u.ol[k + 1] + dn, u.l[k + 1] + dn, u.l[k] + dn); MsMask(u.l[k] + dn, u.l[k + 1] + dn, u.r[k + 1] + dn, u.r[k] + dn); MsMask(u.r[k] + dn, u.r[k + 1] + dn, u.or[k + 1] + dn, u.or[k] + dn); }
            foreach (var s in new[] { Slot.Ground, Slot.Pavement, Slot.Sidewalk, Slot.MedianBed, Slot.WalkPaver }) SpClearBucket(buckets[(int)s], "roundabout path " + s); SpClearBucket(bankBucket, "roundabout path banks"); MsClearPlants(o);
            void Lawn(Vector3 a, Vector3 b, Vector3 c, Vector3 d) => RbLawn(a, b, c, d, o);
            foreach (var u in todo) for (int k = 0; k + 1 < u.l.Length; k++) if (u.here[k]) { RbWalkQuad(u.l[k], u.r[k], u.r[k + 1], u.l[k + 1], u.s[k], u.s[k + 1], o); Lawn(u.ol[k], u.l[k], u.l[k + 1], u.ol[k + 1]); Lawn(u.r[k], u.or[k], u.or[k + 1], u.r[k + 1]); RbSkirt(u.ol[k], u.ol[k + 1], o); RbSkirt(u.or[k], u.or[k + 1], o); if (k == 0 || k + 2 == u.l.Length) { int e = k == 0 ? 0 : k + 1; RbSkirt(u.ol[e], u.l[e], o); RbSkirt(u.r[e], u.or[e], o); } }
        }
        /// <summary>The land beside a ring as it is laid now: the ground, or a pad on it, nearest a height.</summary>
        static float RbGroundY(Vector2 w, float y0, Vector3 o)
        {
            float best = float.NaN, x = w.x - o.x, z = w.y - o.z;
            foreach (var s in new[] { Slot.Ground, Slot.Pavement })
            {
                var bk = buckets[(int)s]; if (bk == null) continue;
                for (int k = 0; k + 2 < bk.t.Count; k += 3)
                {
                    Vector3 a = bk.v[bk.t[k]], b = bk.v[bk.t[k + 1]], c = bk.v[bk.t[k + 2]]; if ((a.x < x && b.x < x && c.x < x) || (a.x > x && b.x > x && c.x > x) || (a.z < z && b.z < z && c.z < z) || (a.z > z && b.z > z && c.z > z)) continue;
                    float d = (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x); if (Mathf.Abs(d) < 1e-7f) continue; float w1 = ((x - a.x) * (c.z - a.z) - (z - a.z) * (c.x - a.x)) / d, w2 = ((b.x - a.x) * (z - a.z) - (b.z - a.z) * (x - a.x)) / d; if (w1 < -1e-4f || w2 < -1e-4f || w1 + w2 > 1.0001f) continue;
                    float h = a.y + (b.y - a.y) * w1 + (c.y - a.y) * w2; if (Mathf.Abs(h - y0) > 2.5f) continue; if (float.IsNaN(best) || Mathf.Abs(h - y0) < Mathf.Abs(best - y0)) best = h;
                }
            }
            return best;
        }
    }
}
