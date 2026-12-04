using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  ROAD LINES 12-04, PASS 2: ONE OWNER PER SHARED PAVEMENT (coordinator 12-04: "where two same-direction roads
    //  share pavement, BOTH ribbons paint a full set of lines").
    //  Runs first inside LineUnion, over the ribbon triangles of every driving-surface slot of the tile:
    //  - two ribbons of one-way roads that run the same way (tangents within 32 deg) and overlap in plan at one
    //    level (0.3 m) form a pair; the OWNER is the through road over a link (a ramp, a turn bay), then the road with
    //    more lanes, then the higher class, then the lower edge id (LuOwns);
    //  - every triangle of the NON-OWNER is cut exactly along the owner's DRAWN triangles (polygon subtraction in plan,
    //    UVs and heights by the triangle's own barycentrics); the part inside the owner's drawn pavement is not drawn
    //    when it lies no more than LuDropDy over the owner's surface there (so the road collider, built from these
    //    same triangles, moves by at most LuDropDy: the owner's surface is under every dropped piece). That takes ALL
    //    the non-owner's paint (lane lines, edge lines, dashes) and its asphalt off the shared pavement, and nothing
    //    can z-fight there any more. The cut follows the owner's own triangle edges, so no hole opens at the
    //    overlap's edge. An owner triangle that is itself inside a third, higher owner's pavement is not used as a
    //    cover (its own piece may go).
    //  - a non-owner piece standing MORE than LuDropDy over the owner (LAYERED) is kept as it is and counted
    //    (LuLayeredKept): dropping it would lower the collider by more than 1 cm.
    //  Then the paint pass (LineUnion.cs) runs on what is left: the non-owner's inner edge line facing the owner is not
    //  drawn while the two abut; the owner's edge line on that side is ONE dotted extension line.
    // ======================================================================
    public static partial class CityMeshes
    {
        public const float LuDropDy = 0.008f, LuPairDy = 0.3f, LuPairCos = 0.85f;
        public static long LuOwnTriCut, LuOwnTriDropped, LuLayeredKept; public static double LuOwnDropM2;
        /// <summary>For the collider check: the world centre of every dropped piece (null: off).</summary>
        public static List<Vector3> LuDropLog;

        /// <summary>The owner of a shared pavement: a through road over a link (ramp, turn bay), then more lanes, then
        /// the higher class (lower cls), then the lower edge id. True when A owns over B.</summary>
        public static bool LuOwns(CityMap.Edge A, CityMap.Edge B)
        {
            bool la = A.link || LineModel.IsBayEdge(A.index), lb = B.link || LineModel.IsBayEdge(B.index);
            if (la != lb) return !la;
            if (A.lanes != B.lanes) return A.lanes > B.lanes;
            if (A.cls != B.cls) return A.cls < B.cls;
            return A.index < B.index;
        }

        /// <summary>Both one-way and running the same way at plan point p (nearest stations, whole polylines).</summary>
        public static bool LuSameWayAt(CityMap.Edge A, CityMap.Edge B, Vector2 p)
        {
            if (!A.oneway || !B.oneway) return false;
            return Vector2.Dot(A.TangentAt(LuNearestS(A, p)), B.TangentAt(LuNearestS(B, p))) > LuPairCos;
        }
        static float LuNearestS(CityMap.Edge E, Vector2 c)
        {
            float best = float.MaxValue, s = 0f;
            for (int k = 0; k + 1 < E.pts.Length; k++)
            {
                var a = E.pts[k]; var ab = E.pts[k + 1] - a; float l2 = ab.sqrMagnitude;
                if (l2 < 1e-8f) continue;
                float t = Mathf.Clamp01(Vector2.Dot(c - a, ab) / l2);
                float d = (a + ab * t - c).sqrMagnitude;
                if (d < best) { best = d; s = E.s[k] + t * Mathf.Sqrt(l2); }
            }
            return s;
        }

        struct LuRT { public int slot, ti, edge; public Vector3 a, b, c; public float x0, z0, x1, z1; public sbyte covered; }
        static readonly List<LuRT> luRts = new List<LuRT>(4096);
        static readonly Dictionary<long, List<int>> luRtGrid = new Dictionary<long, List<int>>(1024);
        static readonly Stack<List<int>> luRtPool = new Stack<List<int>>();
        static readonly Dictionary<long, bool> luSameWay = new Dictionary<long, bool>(256);
        static readonly List<int> luCand = new List<int>(16);
        const float LuRtCell = 4f;

        static bool LuPairSameWay(CityMap map, int e1, int e2, Vector2 p)
        {
            long k = e1 < e2 ? ((long)e1 << 32) ^ (uint)e2 : ((long)e2 << 32) ^ (uint)e1;
            if (luSameWay.TryGetValue(k, out bool v)) return v;
            v = LuSameWayAt(map.edges[e1], map.edges[e2], p);
            luSameWay[k] = v;
            return v;
        }

        static bool LuInTri(Vector3 a, Vector3 b, Vector3 c, float x, float z, out float y)
        {
            y = 0f;
            float den = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
            if (Mathf.Abs(den) < 1e-9f) return false;
            float l1 = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / den;
            float l2 = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / den;
            float l3 = 1f - l1 - l2;
            if (l1 < -1e-4f || l2 < -1e-4f || l3 < -1e-4f) return false;
            y = l1 * a.y + l2 * b.y + l3 * c.y;
            return true;
        }

        /// <summary>Is ribbon triangle r itself inside a higher owner's drawn pavement (at its centre)?</summary>
        static bool LuRtCovered(CityMap map, int r)
        {
            var R = luRts[r];
            if (R.covered != 0) return R.covered > 0;
            var c = (R.a + R.b + R.c) / 3f;
            bool cov = false;
            long key = ((long)Mathf.FloorToInt(c.x / LuRtCell) << 32) ^ (uint)Mathf.FloorToInt(c.z / LuRtCell);
            if (luRtGrid.TryGetValue(key, out var l))
                foreach (int q in l)
                {
                    var Q = luRts[q];
                    if (Q.edge == R.edge) continue;
                    if (!LuInTri(Q.a, Q.b, Q.c, c.x, c.z, out float yq) || Mathf.Abs(yq - c.y) > LuPairDy) continue;
                    var EO = map.edges[Q.edge]; var ER = map.edges[R.edge];
                    if (!LuOwns(EO, ER)) continue;
                    if (!LuPairSameWay(map, Q.edge, R.edge, new Vector2(c.x + tileOrigin.x, c.z + tileOrigin.z))) continue;
                    cov = true; break;
                }
            R.covered = (sbyte)(cov ? 1 : -1); luRts[r] = R;
            return cov;
        }

        /// <summary>Clip a polygon (positions in the tile frame) by the half plane left of a->b (plan x, z).</summary>
        static void LuClipHalf(LuPoly src, Vector3 a, Vector3 b, bool keepLeft, LuPoly dst)
        {
            dst.Clear();
            int n = src.p.Count;
            float dx = b.x - a.x, dz = b.z - a.z;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                float si = dx * (src.p[i].z - a.z) - dz * (src.p[i].x - a.x), sj = dx * (src.p[j].z - a.z) - dz * (src.p[j].x - a.x);
                if (!keepLeft) { si = -si; sj = -sj; }
                if (si >= 0f) { dst.p.Add(src.p[i]); dst.uv.Add(src.uv[i]); }
                if ((si >= 0f) != (sj >= 0f))
                {
                    float t = si / (si - sj);
                    dst.p.Add(Vector3.Lerp(src.p[i], src.p[j], t)); dst.uv.Add(Vector2.Lerp(src.uv[i], src.uv[j], t));
                }
            }
        }
        static float LuArea(LuPoly p)
        {
            float a = 0f;
            for (int i = 0; i < p.p.Count; i++) { var u = p.p[i]; var w = p.p[(i + 1) % p.p.Count]; a += u.x * w.z - w.x * u.z; }
            return 0.5f * a;
        }

        static readonly List<LuPoly> luOwnA = new List<LuPoly>(16), luOwnB = new List<LuPoly>(16);

        /// <summary>The owner pass (see the file's comment). Adds the new vertex ranges to luSpans (their owner the
        /// non-owner's edge) so the paint pass sees them.</summary>
        static void LuOwnerPass(CityMap map, TileMeshes tm)
        {
            luRts.Clear(); luSameWay.Clear();
            foreach (var l in luRtGrid.Values) { l.Clear(); luRtPool.Push(l); }
            luRtGrid.Clear();
            // gather every ribbon triangle of the tile
            for (int slot = (int)Slot.RoadFirst; slot < (int)Slot.COUNT; slot++)
            {
                if (!RoadSlot(slot, out int prof, out _)) continue;
                if (prof == JunctionProfile || prof < 0 || prof >= RoadProfiles.ProfileCount) continue;
                var bk = buckets[slot];
                if (bk.t.Count == 0) continue;
                int nv = bk.v.Count;
                if (luOwner.Length < nv) luOwner = new int[Mathf.NextPowerOfTwo(nv)];
                for (int i = 0; i < nv; i++) luOwner[i] = -1;
                bool any = false;
                foreach (var sp in luSpans) if (sp.slot == slot) { any = true; for (int i = sp.v0; i < sp.v1 && i < nv; i++) luOwner[i] = sp.edge; }
                if (!any) continue;
                for (int ti = 0; ti + 2 < bk.t.Count; ti += 3)
                {
                    int ia = bk.t[ti], ib = bk.t[ti + 1], ic = bk.t[ti + 2];
                    if (ia >= nv || ib >= nv || ic >= nv) continue;
                    int ow = luOwner[ia];
                    if (ow < 0 || luOwner[ib] != ow || luOwner[ic] != ow) continue;
                    if (!map.edges[ow].oneway) continue;
                    var r = new LuRT { slot = slot, ti = ti, edge = ow, a = bk.v[ia], b = bk.v[ib], c = bk.v[ic] };
                    r.x0 = Mathf.Min(r.a.x, Mathf.Min(r.b.x, r.c.x)); r.x1 = Mathf.Max(r.a.x, Mathf.Max(r.b.x, r.c.x));
                    r.z0 = Mathf.Min(r.a.z, Mathf.Min(r.b.z, r.c.z)); r.z1 = Mathf.Max(r.a.z, Mathf.Max(r.b.z, r.c.z));
                    if (Mathf.Abs(LuTriArea(r.a, r.b, r.c)) < 1e-5f) continue;
                    int idx = luRts.Count; luRts.Add(r);
                    for (int cx = Mathf.FloorToInt(r.x0 / LuRtCell); cx <= Mathf.FloorToInt(r.x1 / LuRtCell); cx++)
                        for (int cz = Mathf.FloorToInt(r.z0 / LuRtCell); cz <= Mathf.FloorToInt(r.z1 / LuRtCell); cz++)
                        {
                            long key = ((long)cx << 32) ^ (uint)cz;
                            if (!luRtGrid.TryGetValue(key, out var l)) luRtGrid[key] = l = luRtPool.Count > 0 ? luRtPool.Pop() : new List<int>(8);
                            l.Add(idx);
                        }
                }
            }
            if (luRts.Count == 0) return;
            var seen = new HashSet<int>();
            int nr = luRts.Count;
            for (int r = 0; r < nr; r++)
            {
                var N = luRts[r];
                var EN = map.edges[N.edge];
                bool dbg = LuDbg(new Vector2((N.x0 + N.x1) * 0.5f + tm.origin.x, (N.z0 + N.z1) * 0.5f + tm.origin.z));
                luCand.Clear(); seen.Clear();
                for (int cx = Mathf.FloorToInt(N.x0 / LuRtCell); cx <= Mathf.FloorToInt(N.x1 / LuRtCell); cx++)
                    for (int cz = Mathf.FloorToInt(N.z0 / LuRtCell); cz <= Mathf.FloorToInt(N.z1 / LuRtCell); cz++)
                        if (luRtGrid.TryGetValue(((long)cx << 32) ^ (uint)cz, out var l))
                            foreach (int q in l)
                            {
                                if (!seen.Add(q)) continue;
                                var Q = luRts[q];
                                if (Q.edge == N.edge) continue;
                                if (Q.x1 < N.x0 || Q.x0 > N.x1 || Q.z1 < N.z0 || Q.z0 > N.z1) continue;
                                var EO = map.edges[Q.edge];
                                if (dbg) LuDebug.Append($"OWNERPASS N e{N.edge} (oneway {EN.oneway} lanes {EN.lanes} link {EN.link}) Q e{Q.edge} (lanes {EO.lanes} link {EO.link}) owns {LuOwns(EO, EN)} sameway {LuPairSameWay(map, Q.edge, N.edge, new Vector2((Q.a.x + Q.b.x + Q.c.x) / 3f + tm.origin.x, (Q.a.z + Q.b.z + Q.c.z) / 3f + tm.origin.z))} covered {LuRtCovered(map, q)}\n");
                                if (!LuOwns(EO, EN)) continue;
                                var qc = (Q.a + Q.b + Q.c) / 3f;
                                if (!LuPairSameWay(map, Q.edge, N.edge, new Vector2(qc.x + tm.origin.x, qc.z + tm.origin.z))) continue;
                                if (LuRtCovered(map, q)) continue;   // the owner's own piece may go under a higher owner
                                luCand.Add(q);
                            }
                if (luCand.Count == 0) continue;
                var bk = buckets[N.slot];
                int ti = N.ti;
                int ia = bk.t[ti], ib = bk.t[ti + 1], ic = bk.t[ti + 2];
                luOwnA.Clear();
                var first = LuNew();
                first.p.Add(bk.v[ia]); first.p.Add(bk.v[ib]); first.p.Add(bk.v[ic]);
                first.uv.Add(bk.uv[ia]); first.uv.Add(bk.uv[ib]); first.uv.Add(bk.uv[ic]);
                luOwnA.Add(first);
                bool dropped = false; float dropA = 0f;
                foreach (int q in luCand)
                {
                    var Q = luRts[q];
                    Vector3 qa = Q.a, qb = Q.b, qc = Q.c;
                    if (LuTriArea(qa, qb, qc) < 0f) { var t = qb; qb = qc; qc = t; }   // anticlockwise in plan (x, z)
                    luOwnB.Clear();
                    foreach (var piece in luOwnA)
                    {
                        // inside: the three half planes; outside: what lies beyond each edge in turn
                        var i1 = LuNew(); var i2 = LuNew(); var i3 = LuNew();
                        LuClipHalf(piece, qa, qb, true, i1); LuClipHalf(i1, qb, qc, true, i2); LuClipHalf(i2, qc, qa, true, i3);
                        bool inside = i3.p.Count >= 3 && Mathf.Abs(LuArea(i3)) > 1e-5f;
                        bool drop = false;
                        if (inside)
                        {
                            var cen = Vector3.zero; foreach (var v in i3.p) cen += v; cen /= i3.p.Count;
                            if (LuInTri(Q.a, Q.b, Q.c, cen.x, cen.z, out float yq) && cen.y - yq <= LuDropDy && cen.y - yq > -LuPairDy) drop = true;
                            else if (LuInTri(Q.a, Q.b, Q.c, cen.x, cen.z, out float yq2) && cen.y - yq2 > LuDropDy && cen.y - yq2 < LuPairDy) LuLayeredKept++;
                        }
                        if (!drop) { luOwnB.Add(piece); LuFree(i1); LuFree(i2); LuFree(i3); continue; }
                        dropped = true; dropA += Mathf.Abs(LuArea(i3));
                        if (LuDropLog != null) { var dc = Vector3.zero; foreach (var v in i3.p) dc += v; dc /= i3.p.Count; LuDropLog.Add(dc + tm.origin); }
                        var rem = LuNew(); rem.p.AddRange(piece.p); rem.uv.AddRange(piece.uv);
                        Vector3[] ea = { qa, qb, qc }, eb = { qb, qc, qa };
                        for (int k = 0; k < 3 && rem.p.Count >= 3; k++)
                        {
                            var outP = LuNew();
                            LuClipHalf(rem, ea[k], eb[k], false, outP);
                            if (outP.p.Count >= 3 && Mathf.Abs(LuArea(outP)) > 1e-6f) luOwnB.Add(outP); else LuFree(outP);
                            var keep = LuNew();
                            LuClipHalf(rem, ea[k], eb[k], true, keep);
                            LuFree(rem); rem = keep;
                        }
                        LuFree(rem); LuFree(i1); LuFree(i2); LuFree(i3); LuFree(piece);
                    }
                    luOwnA.Clear(); luOwnA.AddRange(luOwnB);
                    if (luOwnA.Count == 0) break;
                }
                if (!dropped) { foreach (var p in luOwnA) LuFree(p); luOwnA.Clear(); continue; }
                LuOwnTriCut++; LuOwnDropM2 += dropA;
                int vNew0 = bk.v.Count;
                bool firstTri = true;
                foreach (var pl in luOwnA)
                {
                    int v0 = bk.v.Count;
                    for (int k = 0; k < pl.p.Count; k++) { bk.v.Add(pl.p[k]); bk.uv.Add(pl.uv[k]); }
                    for (int k = 1; k + 1 < pl.p.Count; k++)
                    {
                        if (firstTri) { bk.t[ti] = v0; bk.t[ti + 1] = v0 + k; bk.t[ti + 2] = v0 + k + 1; firstTri = false; continue; }
                        int t0 = bk.t.Count; bk.t.Add(v0); bk.t.Add(v0 + k); bk.t.Add(v0 + k + 1); LuTrisAdded++;
                        ProvHook?.Invoke(bk, bk.t, t0);
                    }
                    LuFree(pl);
                }
                luOwnA.Clear();
                if (firstTri) { bk.t[ti] = bk.t[ti + 1] = bk.t[ti + 2] = ia; LuOwnTriDropped++; }   // wholly inside: a degenerate (no area, no collision)
                if (bk.v.Count > vNew0)
                {
                    luSpans.Add((N.slot, vNew0, bk.v.Count, N.edge));
                    if (tm.tap != null) tm.tap.pieces.Add(new RoadTap.Piece { slot = N.slot, bucketV = vNew0, count = bk.v.Count - vNew0, owner = N.edge });
                }
            }
        }
        static float LuTriArea(Vector3 a, Vector3 b, Vector3 c) => 0.5f * ((b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z));
    }
}
