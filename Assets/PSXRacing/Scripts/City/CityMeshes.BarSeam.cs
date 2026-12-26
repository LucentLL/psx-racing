using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  THE ASPHALT CHANGES AT THE STOP LINE ALSO WHERE THE STOP LINE STANDS ON THE JUNCTION'S OWN PAVING (LANES-144, 12-25; PSX_CITY_BARSEAM=0: as PC143)
    //  South Boulevard at Woodlawn, n11821: with the crosswalk at the corner the stop line stands on the paving that belongs to the junction, and the
    //  junction's asphalt went on 35 ft behind it, to the far end of the corner's curve, across the turn arrows. SpSeamAt can only carry the junction's
    //  asphalt OUT over an arm's road. PSX_CITY_BARSEAM=1: the paving behind the stop line wears the arm's own asphalt: one straight cut across the approach.
    // ======================================================================
    public static partial class CityMeshes
    {
        public static readonly bool BarSeamOn = System.Environment.GetEnvironmentVariable("PSX_CITY_BARSEAM") != "0";
        public static int BsArms, BsPieces;
        const float BsLeastM = 0.6f, BsSideM = 6f;
        struct BsCut { public Vector2 p, u, r; public float l, rr, far; public int slot; public Surface own; }
        static readonly List<BsCut> bsCuts = new List<BsCut>(4); static readonly List<Vector3> bsA = new List<Vector3>(12), bsB = new List<Vector3>(12);

        /// <summary>The arms of this junction whose stop line stands on its own paving: the line, the way out, the room on both sides.</summary>
        static void BsArmsOf(CityMap map, Trims t, int n, Surface fan)
        {
            bsCuts.Clear(); if (fan != Surface.AsphaltNew && fan != Surface.AsphaltOld) return; var c = t.ClusterOfNode(n);
            void At(int m)
            {
                foreach (int ei in map.nodeEdges[m])
                {
                    var e = map.edges[ei]; if (e.a == e.b || e.link || t.Internal(ei)) continue; bool atA = e.a == m; float trim = t.TrimAt(e, m); if (trim < 1.5f) continue;
                    var own = SurfaceOf(e, false); if (own == fan || own != Surface.AsphaltNew && own != Surface.AsphaltOld) continue; SpSeamAt(map, t, e, out _);
                    if (!spSeamFar.TryGetValue(((long)ei << 1) | (atA ? 0L : 1L), out float d) || d > trim - BsLeastM) continue; d = Mathf.Max(d, 0.5f);
                    float s = Mathf.Clamp(atA ? d : e.length - d, 0f, e.length); var u = e.TangentAt(s) * (atA ? 1f : -1f); var p = e.PointAt(s); LineModel.Extents(e, Mathf.Clamp(atA ? trim : e.length - trim, 0f, e.length), out float em, out float ep); float l = atA ? ep : em, r = atA ? em : ep;
                    var q = new BsCut { p = p, u = u, r = new Vector2(u.y, -u.x), l = l + BsSideM, rr = r + BsSideM, far = trim - d + 4f, slot = (int)SlotOf(JunctionProfile, own), own = own };
                    // the other half of a divided road: each to the middle between them
                    if (e.oneway) foreach (int mm in c != null ? (IEnumerable<int>)c.nodes : new[] { m }) foreach (int oi in map.nodeEdges[mm])
                    {
                        var o = map.edges[oi]; if (oi == ei || !o.oneway || o.a == o.b || o.link || o.name != e.name || t.Internal(oi)) continue; bool oa = o.a == mm; if (oa == atA) continue; float to = Mathf.Max(1f, t.TrimAt(o, mm)); float so = Mathf.Clamp(oa ? to : o.length - to, 0f, o.length);
                        var uo = o.TangentAt(so) * (oa ? 1f : -1f); if (Vector2.Dot(uo, u) < 0.85f) continue; LineModel.Extents(o, so, out float om, out float op); float x = Vector2.Dot(o.PointAt(so) - p, q.r), w = x > 0f ? (oa ? op : om) : (oa ? om : op);
                        if (x > 0f && x < 45f) q.rr = Mathf.Min(q.rr, r + Mathf.Max(0f, 0.5f * (x - w - r))); else if (x < 0f && x > -45f) q.l = Mathf.Min(q.l, l + Mathf.Max(0f, 0.5f * (-x - w - l)));
                    }
                    bsCuts.Add(q); BsArms++;
                }
            }
            if (c != null) foreach (int m in c.nodes) At(m); else At(n);
        }

        /// <summary>(LANES-144: the dark specks in the middle of South Boulevard at Woodlawn) What is laid beside or between roads with a road's own asphalt - the wedge between two halves, a median's sheet - wears what
        /// that road wears HERE: inside the junction and out to the stop line the junction's.</summary>
        static Surface OaOf(CityMap map, Trims t, CityMap.Edge e, Vector2 p) => !OneAsphaltOn ? SurfaceOf(e, false) : SgAt(map, t, e, p, out var s) ? s : SpSurfaceAt(map, t, e, CityRail.ArcAt(e, p));

        // ONE JUNCTION, ONE ASPHALT, ALSO BESIDE ITS ROADS: the floor of a signal is what lies between its arms' lines of change. A wedge between two halves or a median's sheet there belongs to a road that may end
        // short of the place or run past it (South Boulevard at Woodlawn: a dark spike and dark crumbs in the middle of the junction), so the place itself is asked: inside the lines the junction's, behind an arm's the arm's.
        sealed class SgFloor { public Surface fan; public List<Vector2> hull; public readonly List<BsCut> arms = new List<BsCut>(6); public Vector2 lo, hi; }
        static Trims sgFor; static readonly Dictionary<int, SgFloor> sgOf = new Dictionary<int, SgFloor>();
        static bool SgAt(CityMap map, Trims t, CityMap.Edge e, Vector2 p, out Surface s)
        {
            s = Surface.AsphaltNew; if (!SpSeamOn || !SpGen8On || !SurveyPatchOn || !SurveyLanesOn || t == null) return false; if (!ReferenceEquals(sgFor, t)) SgBuild(map, t);
            for (int end = 0; end < 2; end++)
            {
                if (!sgOf.TryGetValue(end == 0 ? e.a : e.b, out var g) || p.x < g.lo.x || p.y < g.lo.y || p.x > g.hi.x || p.y > g.hi.y) continue;
                foreach (var q in g.arms) { var d = p - q.p; float y = Vector2.Dot(d, q.u), x = Vector2.Dot(d, q.r); if (y > 0f && x < q.rr && x > -q.l) { s = q.own; return y < 25f; } }
                if (JunctionOutline.InPoly(g.hull, p)) { s = g.fan; return true; }
            }
            return false;
        }
        static void SgBuild(CityMap map, Trims t)
        {
            sgFor = t; sgOf.Clear();
            foreach (var j in CitySignals.All(map, t))
            {
                if (!j.signal || j.nodes == null || j.nodes.Length == 0) continue; var g = new SgFloor { fan = FanSurface(map, t, j.nodes[0]) }; if (!BsAsphalt((int)g.fan)) continue; bool one = true; foreach (int n in j.nodes) one &= FanSurface(map, t, n) == g.fan; if (!one) continue; var pts = new List<Vector2>(16);
                foreach (int n in j.nodes) foreach (int ei in map.nodeEdges[n])
                {
                    var e = map.edges[ei]; if (e.a == e.b || e.link || t.Internal(ei)) continue; bool atA = e.a == n; if (System.Array.IndexOf(j.nodes, atA ? e.b : e.a) >= 0) continue; SpSeamAt(map, t, e, out _);
                    float trim = t.TrimAt(e, n), d = spSeamFar.TryGetValue(((long)ei << 1) | (atA ? 0L : 1L), out float f) && f <= SpSeamFar2M ? f : trim; if (!BarSeamOn) d = Mathf.Max(d, trim); d = Mathf.Clamp(d, 0.5f, e.length); float s = atA ? d : e.length - d;
                    var u = e.TangentAt(s) * (atA ? 1f : -1f); var r = new Vector2(u.y, -u.x); var p = e.PointAt(s); LineModel.Extents(e, s, out float em, out float ep); float l = atA ? ep : em, rr = atA ? em : ep; pts.Add(p + r * rr); pts.Add(p - r * l); var own = SurfaceOf(e, false);
                    g.arms.Add(new BsCut { p = p, u = u, r = r, l = l + 1f, rr = rr + 1f, own = BsAsphalt((int)own) ? own : g.fan });
                }
                if (pts.Count < 4) continue; pts.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y)); var h = new List<Vector2>(pts.Count + 1);
                for (int pass = 0; pass < 2; pass++) { int k0 = h.Count; for (int i = 0; i < pts.Count; i++) { var q = pts[pass == 0 ? i : pts.Count - 1 - i]; while (h.Count >= k0 + 2) { var a = h[h.Count - 2]; var b = h[h.Count - 1]; if ((b.x - a.x) * (q.y - a.y) - (b.y - a.y) * (q.x - a.x) > 0f) break; h.RemoveAt(h.Count - 1); } h.Add(q); } h.RemoveAt(h.Count - 1); }
                if (h.Count < 3) continue; g.hull = h; g.lo = new Vector2(float.MaxValue, float.MaxValue); g.hi = -g.lo; foreach (var q in h) { g.lo = Vector2.Min(g.lo, q); g.hi = Vector2.Max(g.hi, q); } g.lo -= Vector2.one * 26f; g.hi += Vector2.one * 26f; foreach (int n in j.nodes) sgOf[n] = g;
            }
        }
        static Surface SgOr(CityMap map, Trims t, CityMap.Edge e, Vector3 p, Surface other) => OneAsphaltOn && BsAsphalt((int)other) && SgAt(map, t, e, new Vector2(p.x, p.z), out var s) ? s : other;

        /// <summary>(tools) Every arm of every signal: where its own asphalt begins, metres out from the node, against the junction's stop line there, and for a divided road how far the two halves' seams stand apart along the road (0: one straight cut).
        /// Columns: edge, node, junction, street, way, same (no change of asphalt) or seam, seam_m, stop_m (-1 none), mouth_m, step_m (-1 no other half), the other half, x, z.</summary>
        public static List<string> SeamPlaces(CityMap map, Trims trims)
        {
            var L = new List<string>(); var inv = System.Globalization.CultureInfo.InvariantCulture; var t = SurfaceTrims(map, trims); var stop = new Dictionary<long, float>();
            foreach (var j in CitySignals.All(map, trims)) if (j.signal) foreach (var ap in j.approaches) { var ae = map.edges[ap.edge]; stop[((long)ap.edge << 1) | (ae.b == ap.node ? 1L : 0L)] = ae.a == ap.node ? ap.sStop : ae.length - ap.sStop; }
            foreach (var j in CitySignals.All(map, trims))
            {
                if (!j.signal || j.nodes == null) continue; var arms = new List<(CityMap.Edge e, int n, bool atA, bool same, float d, Vector2 p, Vector2 u)>();
                foreach (int n in j.nodes) foreach (int ei in map.nodeEdges[n])
                {
                    var e = map.edges[ei]; if (e.a == e.b || e.link || t.Internal(ei)) continue; bool atA = e.a == n; if (System.Array.IndexOf(j.nodes, atA ? e.b : e.a) >= 0) continue; var fs = FanSurface(map, t, n); var own = SurfaceOf(e, false); if (!BsAsphalt((int)fs) || !BsAsphalt((int)own)) continue;
                    float trim = t.TrimAt(e, n), d = trim; if (fs != own) { if (SpSeamAt(map, t, e, out var q)) { if (atA && q.a >= 0f) d = Mathf.Max(d, Mathf.Min(q.a, e.length)); else if (!atA && q.b < 1e9f) d = Mathf.Max(d, Mathf.Min(e.length - q.b, e.length)); } if (d <= trim && BarSeamOn && trim >= 1.5f && spSeamFar.TryGetValue(((long)ei << 1) | (atA ? 0L : 1L), out float f0) && f0 <= trim - BsLeastM) d = Mathf.Max(f0, 0.5f); d = Mathf.Min(d, Mathf.Max(trim, e.length - t.TrimAt(e, atA ? e.b : e.a))); }
                    float s = Mathf.Clamp(atA ? d : e.length - d, 0f, e.length); arms.Add((e, n, atA, fs == own, d, e.PointAt(s), e.TangentAt(s) * (atA ? 1f : -1f)));
                }
                foreach (var x in arms)
                {
                    float step = -1f; int other = -1; if (x.e.oneway) foreach (var y in arms) if (y.e != x.e && y.e.oneway && y.e.name == x.e.name && y.atA != x.atA && Vector2.Dot(x.u, y.u) > 0.85f && Vector2.Distance(x.p, y.p) < 60f) { other = y.e.index; step = x.same && y.same ? 0f : x.same != y.same ? 99f : Mathf.Abs(Vector2.Dot(x.p - y.p, (x.u + y.u).normalized)); }
                    L.Add(string.Format(inv, "{0}\t{1}\t{2}\t{3}\t{4}\t{5}\t{6:0.0}\t{7:0.0}\t{8:0.0}\t{9:0.0}\t{10}\t{11:0}\t{12:0}", x.e.index, x.n, j.id, x.e.name, x.e.oneway ? (x.atA ? "out" : "in") : "both", x.same ? "same" : "seam", x.d, stop.TryGetValue(((long)x.e.index << 1) | (x.atA ? 0L : 1L), out float st) ? st : -1f, t.TrimAt(x.e, x.n), step, other, x.p.x, x.p.y));
                }
            }
            return L;
        }

        static bool BsAsphalt(int s) => s == (int)Surface.AsphaltNew || s == (int)Surface.AsphaltOld;
        /// <summary>The lines across a junction's paving: each on that paving's asphalt.</summary>
        static void BsStripSlots(Bucket fanBk)
        {
            int f = System.Array.IndexOf(buckets, fanBk); if (f < 0 || !RoadSlot(f, out _, out int fs) || !BsAsphalt(fs)) return;
            foreach (var st in throughStrips) if (RoadSlot(st.slot, out int pr, out int ss) && ss != fs && BsAsphalt(ss)) st.slot = (int)SlotOf(pr, (Surface)fs);
        }
        /// <summary>...and behind a stop line that stands on it, on the arm's own.</summary>
        static int BsSlotAt(int slot, Vector2 p)
        {
            foreach (var q in bsCuts) { var d = p - q.p; float y = Vector2.Dot(d, q.u), x = Vector2.Dot(d, q.r); if (y > 0f && y < q.far && x < q.rr && x > -q.l && RoadSlot(slot, out int pr, out _)) return (int)SlotOf(pr, q.own); }
            return slot;
        }

        /// <summary>The paving just written (its triangles from t0 on) is cut on those lines, and what lies behind them goes to the arm's asphalt.</summary>
        static void BsCutFan(TileMeshes tm, int n, Bucket bk, int t0, int fanTapAt)
        {
            if (bsCuts.Count == 0 || cutWeld) return; var O = new Vector2(tm.origin.x, tm.origin.z); weldPieces.Clear(); var marks = new List<(Bucket bk, int slot, int v0, int t0)>(2);
            foreach (var q in bsCuts) { var b = buckets[q.slot]; if (!marks.Exists(x => x.slot == q.slot)) marks.Add((b, q.slot, b.v.Count, b.t.Count)); }
            for (int i = t0; i + 2 < bk.t.Count; i += 3)
            {
                var poly = new List<Vector3>(6) { bk.v[bk.t[i]], bk.v[bk.t[i + 2]], bk.v[bk.t[i + 1]] }; if (PolyArea(poly) < 0f) poly.Reverse(); var rest = new List<List<Vector3>> { poly };
                foreach (var q in bsCuts)
                {
                    // the strip behind the line, anticlockwise seen from above: right near, right far, left far, left near
                    Vector2 R0 = q.p + q.r * q.rr - O, R1 = R0 + q.u * q.far, L0 = q.p - q.r * q.l - O, L1 = L0 + q.u * q.far; var next = new List<List<Vector3>>(rest.Count + 2);
                    foreach (var piece in rest)
                    {
                        ClipHalfPlane(piece, R0, R1, true, bsA); ClipHalfPlane(bsA, R1, L1, true, bsB); ClipHalfPlane(bsB, L1, L0, true, bsA); ClipHalfPlane(bsA, L0, R0, true, bsB);
                        if (bsB.Count < 3 || PolyArea(bsB) <= 1e-5f) { next.Add(piece); continue; }
                        weldPieces.Add(new WeldPiece { p = new List<Vector3>(bsB), bk = buckets[q.slot] }); BsPieces++; var rem = piece;
                        for (int k = 0; k < 4 && rem.Count >= 3; k++)
                        {
                            Vector2 e0 = k == 0 ? L0 : k == 1 ? R0 : k == 2 ? R1 : L1, e1 = k == 0 ? R0 : k == 1 ? R1 : k == 2 ? L1 : L0; var outP = new List<Vector3>(6); ClipHalfPlane(rem, e0, e1, false, outP); if (outP.Count >= 3 && PolyArea(outP) > 1e-6f) next.Add(outP);
                            var inP = new List<Vector3>(6); ClipHalfPlane(rem, e0, e1, true, inP); rem = inP;
                        }
                    }
                    rest = next;
                }
                foreach (var piece in rest) weldPieces.Add(new WeldPiece { p = piece, bk = bk });
            }
            bk.t.RemoveRange(t0, bk.t.Count - t0); WeldEmit(tm); weldPieces.Clear();
            if (tm.tap != null && fanTapAt >= 0)
            {
                var f = tm.tap.fans[fanTapAt]; f.count = bk.v.Count - f.bucketV; f.triStart = t0; f.triCount = (bk.t.Count - t0) / 3; tm.tap.fans[fanTapAt] = f;
                foreach (var m in marks) if (m.bk.t.Count > m.t0) tm.tap.fans.Add(new RoadTap.Fan { slot = m.slot, bucketV = m.v0, count = m.bk.v.Count - m.v0, node = n, mouths = 0, triStart = m.t0, triCount = (m.bk.t.Count - m.t0) / 3 });
            }
        }
    }
}
