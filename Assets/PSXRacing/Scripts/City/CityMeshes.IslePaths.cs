using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  A CROSSWALK'S WAY THROUGH AN ISLAND (GROUND, 12-26). A crosswalk that meets a median or a corner island ended at a full curb and began again
    //  on the other side. Where the survey draws a walk through that island (tools/city/isle_walks.py: a sidewalk that touches no other), the island
    //  is cut there down to the street: 5 ft of concrete from curb to curb, the island sloping down to it over half a foot on both sides. Where the
    //  survey shows none, nothing.
    //
    //  The island is not built anew. Once the median pass has laid it, the triangles over the way are split along its edges and their corners let
    //  down to the line between the pavement's heights at its two ends. So the solid stays closed, and what is driven on is what is seen.
    //  Way: straight from one crosswalk's end to the one across from it (a median), or from each end to the middle of them all (a corner island).
    //  The places traced from photos have theirs in the island plan (MEDIANS); they are left alone.
    //  PSX_CITY_ISLEPATH=1 (off: the islands whole).
    // ======================================================================
    public static partial class CityMeshes
    {
        public static readonly bool IslePathOn = System.Environment.GetEnvironmentVariable("PSX_CITY_ISLEPATH") == "1";
        public const string IwFile = "charlotte_islewalks.bytes";
        const float IwHalfM = 0.75f, IwFlankM = 0.15f, IwUpM = 0.012f, IwBackM = 8f, IwGapM = 16f, IwNearM = 2.5f, IwOnM = 1.5f, IwCell = 4f;
        static bool iwTried; static Dictionary<long, List<Vector2>> iwAt;
        struct IwLeg { public Vector2 a, d; public float len, y0, y1, s0, s1; public Vector2 lo, hi; }
        static readonly List<IwLeg> iwLegs = new List<IwLeg>(); static Vector2 iwTile; static readonly List<(Bucket bk, int t, int tn)> iwMarks = new List<(Bucket, int, int)>();

        static bool IwReady()
        {
            if (iwTried) return iwAt != null; iwTried = true; var by = CityPlanBytes(IwFile); if (by == null) { Debug.LogWarning("[IslePath] CityPlan/" + IwFile + " missing (tools/city/isle_walks.py): no island is cut"); return false; }
            using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(by)))
            {
                if (new string(r.ReadChars(4)) != "IWLK" || r.ReadInt32() != 1) { Debug.LogWarning("[IslePath] " + IwFile + " is not IWLK v1"); return false; }
                iwAt = new Dictionary<long, List<Vector2>>(); for (int n = r.ReadInt32(); n > 0; n--) { var p = new Vector2(r.ReadSingle(), r.ReadSingle()); long k = LotTileKey(Mathf.FloorToInt(p.x / IwCell), Mathf.FloorToInt(p.y / IwCell)); if (!iwAt.TryGetValue(k, out var l)) iwAt[k] = l = new List<Vector2>(16); l.Add(p); }
            }
            return true;
        }
        /// <summary>Does the survey have a walk of an island within r of this point?</summary>
        static bool IwNear(Vector2 p, float r)
        {
            for (int x = Mathf.FloorToInt((p.x - r) / IwCell); x <= Mathf.FloorToInt((p.x + r) / IwCell); x++) for (int z = Mathf.FloorToInt((p.y - r) / IwCell); z <= Mathf.FloorToInt((p.y + r) / IwCell); z++)
                if (iwAt.TryGetValue(LotTileKey(x, z), out var l)) foreach (var q in l) if ((q - p).sqrMagnitude < r * r) return true;
            return false;
        }

        /// <summary>Before the median pass lays its islands: what is in the buckets by then is not theirs.</summary>
        static void IwMark()
        {
            iwMarks.Clear(); if (!IslePathOn) return; void One(Bucket b) { if (b == null) return; foreach (var m in iwMarks) if (m.bk == b) return; iwMarks.Add((b, b.t.Count, b.tn == null ? 0 : b.tn.Count)); }
            if (IslePathOn && buckets[(int)Slot.Ground] != null) iwMarks.Add((buckets[(int)Slot.Ground], 0, 0));   // (some islands are the open ground itself inside a ring of curb: all of it)
            foreach (var s in new[] { Slot.Ground, Slot.Pavement, Slot.Sidewalk, Slot.MedianBed, Slot.WalkPaver }) One(buckets[(int)s]); One(WalkBucket); One(kerbBucket); One(structBucket);
        }

        struct IwEnd { public Vector2 e, d; public Vector3 p, q; public int isle; public bool used; }
        /// <summary>The ways through the islands of this tile and its surroundings (the same from every tile: read from the map, the drawn pavement and the survey).</summary>
        static void IwFind(CityMap map, Trims trims, Vector2 min, Vector2 max)
        {
            iwLegs.Clear(); var all = CitySignals.Crosswalks(map, trims); if (all == null) return; var ends = new List<IwEnd>(); const float Pad = 45f; Vector2 lo = min - Vector2.one * Pad, hi = max + Vector2.one * Pad;
            foreach (var cw in all)
            {
                var e = map.edges[cw.edge]; float m = 0.5f * (cw.sNear + cw.sFar); var at = WsBar(e, m, cw.k, 0f); if (at.x < lo.x || at.x > hi.x || at.y < lo.y || at.y > hi.y || PpZoneAt(at)) continue; LineModel.Extents(e, Mathf.Clamp(m, 0f, e.length), out float eM, out float eP);
                for (int side = -1; side <= 1; side += 2) { float x = side > 0 ? eP : eM; Vector2 a = WsBar(e, m, cw.k, side * x), d = (WsBar(e, m, cw.k, side * (x + 1f)) - a).normalized; ends.Add(new IwEnd { e = a, d = d, isle = -2 }); }
            }
            if (ends.Count == 0) return; bool got = false; foreach (var q in ends) for (float t = 0f; t < 12f && !got; t += 3f) got = IwNear(q.e + q.d * t, 5f); if (!got) return;
            MsGather(map, trims, lo - Vector2.one * 20f, hi + Vector2.one * 20f); var of = new Dictionary<int, List<int>>();
            for (int i = 0; i < ends.Count; i++)
            {
                var q = ends[i]; float last = float.NaN, ly = 0f; bool inGap = false;
                for (float t = -IwBackM; t < IwGapM + 6f; t += 0.1f)
                {
                    var p = q.e + q.d * t; float y = CiRoadY(p); bool on = !float.IsNaN(y);
                    if (!inGap) { if (on) { last = t; ly = y; } else if (!float.IsNaN(last) && t - last > 0.45f) { if (last > 6f || !Isle(q.e + q.d * (last + 0.45f), ly, out q.isle) && !Isle(q.e + q.d * (last + 1f), ly, out q.isle)) { q.isle = -2; break; } inGap = true; q.p = new Vector3((q.e + q.d * last).x, ly, (q.e + q.d * last).y); q.q = new Vector3(float.NaN, 0f, 0f); } }
                    else if (on) { q.q = new Vector3(p.x, y, p.y); break; } else if (t - last > IwGapM) break;
                }
                ends[i] = q; if (q.isle >= 0) { if (!of.TryGetValue(q.isle, out var l)) of[q.isle] = l = new List<int>(); l.Add(i); }
            }
            bool Isle(Vector2 p, float y, out int id) { for (id = 0; id < ciNow.Count; id++) { var I = ciNow[id]; if (I.p == null || p.x < I.lo.x || p.x > I.hi.x || p.y < I.lo.y || p.y > I.hi.y) continue; if (IwIn(I.p, p)) return true; } id = -1; return MsStripAt(p, y); }
            bool Walked(Vector3 a, Vector3 b) { Vector2 A = new Vector2(a.x, a.z), B = new Vector2(b.x, b.z); int n = Mathf.Max(1, Mathf.CeilToInt((B - A).magnitude)); int hit = 0; for (int k = 0; k <= n; k++) if (IwNear(Vector2.Lerp(A, B, (float)k / n), IwNearM)) hit++; return hit * 3 >= n + 1; }
            // the corner islands: each end to the middle of them all, two ends straight to each other
            foreach (var kv in of)
            {
                var l = kv.Value; if (l.Count < 2) continue; var mid = Vector3.zero; foreach (int i in l) mid += ends[i].p; mid /= l.Count; bool any = false; if (l.Count == 2) any = Walked(ends[l[0]].p, ends[l[1]].p); else foreach (int i in l) any |= Walked(ends[i].p, mid);
                if (!any) { foreach (int i in l) { var q = ends[i]; q.used = true; ends[i] = q; } continue; }
                if (l.Count == 2) Leg(ends[l[0]].p, ends[l[1]].p, true); else if (IwIn(ciNow[kv.Key].p, new Vector2(mid.x, mid.z))) foreach (int i in l) Leg(ends[i].p, mid, false); else continue;
                foreach (int i in l) { var q = ends[i]; q.used = true; ends[i] = q; }
            }
            // the medians, and an island only one crosswalk meets: straight on, to the end across from it where there is one
            for (int i = 0; i < ends.Count; i++)
            {
                var q = ends[i]; if (q.isle < -1 || q.used || float.IsNaN(q.q.x)) continue; var to = q.q; q.used = true; ends[i] = q; float best = 3.5f; int mate = -1;
                for (int j = 0; j < ends.Count; j++) { var c = ends[j]; if (j == i || c.used || c.isle < -1 || Vector2.Dot(c.d, q.d) > -0.8f) continue; float d = new Vector2(c.p.x - to.x, c.p.z - to.z).magnitude; if (d < best) { best = d; mate = j; } }
                if (mate >= 0) { to = ends[mate].p; var c = ends[mate]; c.used = true; ends[mate] = c; }
                if (Walked(q.p, to)) Leg(q.p, to, true);
            }
            // (a median's solid may stand a yard or two over the drawn pavement: the way goes on to where the solid ends)
            float Over(Vector2 p, Vector2 d, float y) { float t = 0f; while (t < 5f && (MsStripAt(p + d * (t + 0.3f), y) || Isle(p + d * (t + 0.3f), y, out _))) t += 0.1f; return t; }
            void Leg(Vector3 a, Vector3 b, bool through)
            {
                if (through) { Vector2 d2 = new Vector2(b.x - a.x, b.z - a.z); if (d2.magnitude < 0.05f) return; d2.Normalize(); float ta = Over(new Vector2(a.x, a.z), -d2, a.y), tb = Over(new Vector2(b.x, b.z), d2, b.y); if (ta >= 5f || tb >= 5f) return; a -= new Vector3(d2.x, 0f, d2.y) * ta; b += new Vector3(d2.x, 0f, d2.y) * tb; float ya = CiRoadY(new Vector2(a.x, a.z)), yb = CiRoadY(new Vector2(b.x, b.z)); if (!float.IsNaN(ya)) a.y = ya; if (!float.IsNaN(yb)) b.y = yb; }
                var g = new IwLeg { a = new Vector2(a.x, a.z), y0 = a.y + IwUpM, y1 = b.y + IwUpM, s0 = -IwOnM }; var d = new Vector2(b.x, b.z) - g.a; g.len = d.magnitude; if (g.len < 0.4f || g.len > IwGapM + 6f) return; g.d = d / g.len; g.s1 = g.len + (through ? IwOnM : IwHalfM);
                Vector2 A = g.a + g.d * (g.s0 - IwFlankM), B = g.a + g.d * (g.s1 + IwFlankM); float w = IwHalfM + IwFlankM; g.lo = Vector2.Min(A, B) - Vector2.one * w; g.hi = Vector2.Max(A, B) + Vector2.one * w; iwLegs.Add(g);
            }
        }
        static bool IwIn(Vector3[] r, Vector2 p) { bool c = false; for (int i = 0, j = r.Length - 1; i < r.Length; j = i++) if ((r[i].z > p.y) != (r[j].z > p.y) && p.x < (r[j].x - r[i].x) * (p.y - r[i].z) / (r[j].z - r[i].z) + r[i].x) c = !c; return c; }

        struct IwV { public Vector3 p; public Vector2 uv; }
        /// <summary>The islands just laid, let down along the ways (after the median pass).</summary>
        static void IslePaths(CityMap map, Trims trims, TileMeshes tm, Vector2 min, Vector2 max)
        {
            iwLegs.Clear(); IwShut = 0; iwTile = min; if (!IslePathOn || !IwReady() || iwMarks.Count == 0) return; IwFind(map, trims, min, max); for (int i = iwLegs.Count - 1; i >= 0; i--) { var g = iwLegs[i]; if (IwReach(ref g, tm.origin)) iwLegs[i] = g; else { iwLegs.RemoveAt(i); IwShut++; } } IwRun(tm, min, max, "");
        }
        public static int IwShut;
        static readonly List<(Vector3 a, Vector3 b, Vector3 c)> iwOver = new List<(Vector3, Vector3, Vector3)>();
        /// <summary>A way has to come out on the street at both its ends. Where the island as laid still stands across one, it goes on to where the island ends (a median laid
        /// over a lane's own pavement); over 5 m: no way there at all, rather than one that ends inside the island.</summary>
        static bool IwReach(ref IwLeg g, Vector3 o)
        {
            const float More = 5f, Up = 0.05f; Vector2 d = g.d, a = g.a, A = a + d * (g.s0 - More), B = a + d * (g.s1 + More), lo = Vector2.Min(A, B), hi = Vector2.Max(A, B); iwOver.Clear();
            foreach (var (bk, t0, n0) in iwMarks) for (int side = 0; side < 2; side++)
                {
                    var tl = side == 0 ? bk.t : bk.tn; if (tl == null) continue;
                    for (int k = side == 0 ? t0 : n0; k + 2 < tl.Count; k += 3) { Vector3 p = bk.v[tl[k]] + o, q = bk.v[tl[k + 1]] + o, w = bk.v[tl[k + 2]] + o; if (Mathf.Max(p.x, Mathf.Max(q.x, w.x)) < lo.x || Mathf.Min(p.x, Mathf.Min(q.x, w.x)) > hi.x || Mathf.Max(p.z, Mathf.Max(q.z, w.z)) < lo.y || Mathf.Min(p.z, Mathf.Min(q.z, w.z)) > hi.y) continue; iwOver.Add((p, q, w)); }
                }
            float y0 = g.y0, sl = (g.y1 - g.y0) / Mathf.Max(0.4f, g.len);
            bool Shut(float s)
            {
                var p = a + d * s; float y = y0 + sl * s + Up;
                foreach (var (u, v, w) in iwOver) { float D = (v.x - u.x) * (w.z - u.z) - (v.z - u.z) * (w.x - u.x); if (Mathf.Abs(D) < 1e-7f) continue; float f1 = ((p.x - u.x) * (w.z - u.z) - (p.y - u.z) * (w.x - u.x)) / D, f2 = ((v.x - u.x) * (p.y - u.z) - (v.z - u.z) * (p.x - u.x)) / D; if (f1 < 0f || f2 < 0f || f1 + f2 > 1f) continue; float h = u.y + f1 * (v.y - u.y) + f2 * (w.y - u.y); if (h > y && h < y + 1.2f) return true; }
                return false;
            }
            float e0 = g.s0, e1 = g.s1; bool through = g.s1 > g.len + IwHalfM + 0.01f; for (float t = 0f; t <= More; t += 0.25f) if (Shut(e0)) e0 -= 0.25f; else break; if (e0 < g.s0 - More) return false; if (through) { for (float t = 0f; t <= More; t += 0.25f) if (Shut(e1)) e1 += 0.25f; else break; if (e1 > g.s1 + More) return false; }
            if (e0 >= g.s0 && e1 <= g.s1) return true;
            // (the new end's height is the street's there)
            float n0_ = e0 < g.s0 ? e0 + 0.3f : 0f, n1 = e1 > g.s1 ? e1 - 0.3f : g.len; Vector2 pa = a + d * n0_, pb = a + d * n1; float ya = n0_ < 0f ? CiRoadY(pa) + IwUpM : y0, yb = n1 > g.len ? CiRoadY(pb) + IwUpM : g.y1; if (float.IsNaN(ya)) ya = y0 + sl * n0_; if (float.IsNaN(yb)) yb = y0 + sl * n1;
            g = new IwLeg { a = pa, d = d, len = n1 - n0_, y0 = ya, y1 = yb, s0 = e0 - n0_, s1 = e1 - n0_ }; Vector2 P = pa + d * (g.s0 - IwFlankM), Q = pa + d * (g.s1 + IwFlankM); float hw = IwHalfM + IwFlankM; g.lo = Vector2.Min(P, Q) - Vector2.one * hw; g.hi = Vector2.Max(P, Q) + Vector2.one * hw; return true;
        }
        /// <summary>What the lots' slopes and lawns laid over an island afterwards (CityMeshes.LotStep.cs), let down along the same ways.</summary>
        static void IslePathsLawn(TileMeshes tm, Vector2 min, Vector2 max) { if (IslePathOn && iwMarks.Count > 0 && iwTile == min) IwRun(tm, min, max, " (laid over it later)"); }
        static void IwRun(TileMeshes tm, Vector2 min, Vector2 max, string what)
        {
            if (iwLegs.Count == 0) return; var o = tm.origin; int cut = 0, plants = 0, trees = 0; var path = MedianTopBucket(MedianTopConcrete);
            var keep = new List<int>(); var add = new List<(IwV a, IwV b, IwV c, bool walk)>(); var now = new List<List<IwV>>(); var next = new List<List<IwV>>();
            foreach (var g in iwLegs)
            {
                if (g.hi.x < min.x - 30f || g.lo.x > max.x + 30f || g.hi.y < min.y - 30f || g.lo.y > max.y + 30f) continue;
                for (int m = 0; m < iwMarks.Count; m++)
                {
                    var (bk, t0, n0) = iwMarks[m]; bool top = bk == buckets[(int)Slot.Ground] || bk == buckets[(int)Slot.MedianBed];
                    for (int side = 0; side < 2; side++)
                    {
                        var tl = side == 0 ? bk.t : bk.tn; if (tl == null) continue; int from = side == 0 ? t0 : n0; if (tl.Count <= from) continue; add.Clear(); int w = from, end = tl.Count;
                        for (int k = from; k + 2 < end; k += 3)
                        {
                            Vector3 a = bk.v[tl[k]] + o, b = bk.v[tl[k + 1]] + o, c = bk.v[tl[k + 2]] + o; int ia = tl[k], ib = tl[k + 1], ic = tl[k + 2];
                            if (Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > g.hi.x || Mathf.Max(a.x, Mathf.Max(b.x, c.x)) < g.lo.x || Mathf.Min(a.z, Mathf.Min(b.z, c.z)) > g.hi.y || Mathf.Max(a.z, Mathf.Max(b.z, c.z)) < g.lo.y || !IwCut(g, new IwV { p = a, uv = bk.uv[ia] }, new IwV { p = b, uv = bk.uv[ib] }, new IwV { p = c, uv = bk.uv[ic] }, now, next, add)) { tl[w++] = ia; tl[w++] = ib; tl[w++] = ic; }
                            else cut++;
                        }
                        tl.RemoveRange(w, tl.Count - w); bool was = Bucket.NoCollide;
                        foreach (var (a, b, c, walk) in add)
                        {
                            if (walk && top) { Bucket.NoCollide = false; path.Tri(a.p - o, c.p - o, b.p - o, MedianTopUV(MedianTopConcrete, a.p.x, a.p.z), MedianTopUV(MedianTopConcrete, c.p.x, c.p.z), MedianTopUV(MedianTopConcrete, b.p.x, b.p.z)); }
                            else { Bucket.NoCollide = side == 1; bk.Tri(a.p - o, c.p - o, b.p - o, a.uv, c.uv, b.uv); }
                        }
                        Bucket.NoCollide = was;
                    }
                }
                bool On(Vector2 p, float more) { var d = p - g.a; float s = Vector2.Dot(d, g.d), al = Mathf.Abs(Cross2(g.d, d)); return al < IwHalfM + more && s > g.s0 - more && s < g.s1 + more; }
                int wp = 0; for (int i = 0; i + 2 < mpT.Count; i += 3) { var c = (mpV[mpT[i]] + mpV[mpT[i + 1]] + mpV[mpT[i + 2]]) / 3f + o; if (On(new Vector2(c.x, c.z), 0.35f)) { plants++; continue; } mpT[wp++] = mpT[i]; mpT[wp++] = mpT[i + 1]; mpT[wp++] = mpT[i + 2]; } mpT.RemoveRange(wp, mpT.Count - wp);
                for (int k = tm.streetTrees.Count - 1; k >= 0; k--)
                {   // (a tree in the way steps aside on its island)
                    var t = tm.streetTrees[k]; if (t.dress != DressMedian) continue; var f = new Vector2(t.foot.x + o.x, t.foot.z + o.z); if (!On(f, 0.6f)) continue; float al = Cross2(g.d, f - g.a); var n = new Vector2(-g.d.y, g.d.x); f += n * ((al >= 0f ? 1f : -1f) * (IwHalfM + 1.2f) - al); trees++; t.foot = new Vector3(f.x - o.x, t.foot.y, f.y - o.z); tm.streetTrees[k] = t;
                }
            }
            if (cut + plants + trees == 0) return; var sb = new System.Text.StringBuilder(); var inv = System.Globalization.CultureInfo.InvariantCulture; foreach (var g in iwLegs) { var c = g.a + g.d * (0.5f * g.len); if (c.x >= min.x && c.x < max.x && c.y >= min.y && c.y < max.y) sb.Append(string.Format(inv, " {0:0.0},{1:0.0},{2:0.0}", c.x, c.y, g.len)); }
            Debug.Log($"[IslePath] tile {Mathf.FloorToInt(min.x / TileSize + 0.5f)}_{Mathf.FloorToInt(min.y / TileSize + 0.5f)}: {cut} triangles let down{what}, {plants} plant faces gone, {trees} trees aside, {IwShut} ways left out (no way out) | ways{sb}");
        }

        /// <summary>A triangle split along a way's edges, what lies on it let down. False: the way does not touch it.</summary>
        static bool IwCut(in IwLeg g, IwV a, IwV b, IwV c, List<List<IwV>> now, List<List<IwV>> next, List<(IwV, IwV, IwV, bool)> add)
        {
            Vector2 ga = g.a, gd = g.d; float Al(Vector3 p) => gd.x * (p.z - ga.y) - gd.y * (p.x - ga.x); float S(Vector3 p) => gd.x * (p.x - ga.x) + gd.y * (p.z - ga.y); float o1 = IwHalfM + IwFlankM, e0 = g.s0 - IwFlankM, e1 = g.s1 + IwFlankM; float al0 = Al(a.p), al1 = Al(b.p), al2 = Al(c.p), s0 = S(a.p), s1 = S(b.p), s2 = S(c.p);
            if (Mathf.Min(al0, Mathf.Min(al1, al2)) >= o1 || Mathf.Max(al0, Mathf.Max(al1, al2)) <= -o1 || Mathf.Min(s0, Mathf.Min(s1, s2)) >= e1 || Mathf.Max(s0, Mathf.Max(s1, s2)) <= e0) return false;
            now.Clear(); now.Add(new List<IwV> { a, b, c }); void Split(bool along, float at)
            {
                next.Clear(); foreach (var q in now)
                {
                    List<IwV> A = new List<IwV>(6), B = new List<IwV>(6); int n = q.Count;
                    for (int i = 0; i < n; i++)
                    {
                        var u = q[i]; var v = q[(i + 1) % n]; float du = (along ? S(u.p) : Al(u.p)) - at, dv = (along ? S(v.p) : Al(v.p)) - at; if (du >= -1e-4f) A.Add(u); if (du <= 1e-4f) B.Add(u);
                        if ((du > 1e-4f && dv < -1e-4f) || (du < -1e-4f && dv > 1e-4f)) { float t = du / (du - dv); var x = new IwV { p = Vector3.Lerp(u.p, v.p, t), uv = Vector2.Lerp(u.uv, v.uv, t) }; A.Add(x); B.Add(x); }
                    }
                    if (A.Count > 2) next.Add(A); if (B.Count > 2) next.Add(B);
                }
                (now, next) = (next, now);
            }
            Split(false, -o1); Split(false, -IwHalfM); Split(false, IwHalfM); Split(false, o1); Split(true, e0); Split(true, g.s0); Split(true, g.s1); Split(true, e1);
            foreach (var q in now)
            {
                var m = Vector3.zero; foreach (var v in q) m += v.p; m /= q.Count; bool on = Mathf.Abs(Al(m)) < o1 && S(m) > e0 && S(m) < e1;
                if (on) for (int i = 0; i < q.Count; i++) { var v = q[i]; float al = Mathf.Abs(Al(v.p)), s = S(v.p), r = Mathf.Clamp01(Mathf.Min((o1 - al) / IwFlankM, Mathf.Min((s - e0) / IwFlankM, (e1 - s) / IwFlankM))), y = Mathf.Lerp(g.y0, g.y1, s / g.len); if (v.p.y > y) v.p.y = Mathf.Lerp(v.p.y, y, r); q[i] = v; }
                for (int i = 1; i + 1 < q.Count; i++) { if (Vector3.Cross(q[i].p - q[0].p, q[i + 1].p - q[0].p).sqrMagnitude < 1e-10f) continue; add.Add((q[0], q[i], q[i + 1], on)); }
            }
            return true;
        }
    }
}
