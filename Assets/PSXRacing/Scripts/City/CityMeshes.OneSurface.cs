using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  ONE SURFACE UP TO THE KERB (ROADSALL, 12-23; n1403 from the driver's seat). Three faults of the closed islands (CityMeshes.MedianSolid.cs,
    //  CityMeshes.CornerIslands.cs) that no drawing from above shows:
    //  1. The asphalt between the drawn pavement and an island's kerb was a second sheet, 12 mm under the road's edge: a dark line and a green
    //     hair along the road. The sheet is cut on the pavement's own edge now and takes its height there: one surface. What lay under the edge
    //     stays as a lap 15 mm down, so no light shows through a joint.
    //  2. The kerb's face was one column of texels pulled down over its whole height (CurbFaceQuad), a dark ramp, where every other kerb of
    //     the city is drawn plumb and to scale (Cs2RenderFace). It gets the same drawn face.
    //  3. The kerb followed the raster and the survey's points in small waves. Each side between two noses is one line or one arc now where
    //     that holds within CiFitM, else the smoothest line within it.
    //  Each ON unless "0"; all of them act on closed islands only (PSX_CITY_MEDIANSOLID=1).
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool OneSheetOn = System.Environment.GetEnvironmentVariable("PSX_CITY_ONESHEET") != "0", MsFaceOn = System.Environment.GetEnvironmentVariable("PSX_CITY_MSFACE") != "0", CiFairOn = System.Environment.GetEnvironmentVariable("PSX_CITY_CIFAIR") != "0";
        static float MsDrop => OneSheetOn ? 0f : MsDropM;
        const float MsLapDownM = 0.015f, CiFitM = 0.22f;
        struct MsOut { public Bucket bk; public List<SpV> p; public bool lap; public SwEnd soft; }   // (soft: CityMeshes.SplitWedge.cs)
        static readonly List<MsOut> msOut = new List<MsOut>(512);
        public static int MsWelds, MsLaps, CiLines, CiArcs, CiFree, CiRaw, CiRounds; public static float MsWeldMax;

        /// <summary>The height of a piece of pavement (its plane) at a plan point.</summary>
        static bool MsPlaneY(in MsPiece p, Vector2 q, out float y)
        {
            Vector3 A = p.a, B = p.b, C = p.c; y = 0f; if (p.n == 4 && MsArea(p.a, p.c, new Vector3(q.x, 0f, q.y)) > 0f) { B = p.c; C = p.d; } float det = (B.x - A.x) * (C.z - A.z) - (C.x - A.x) * (B.z - A.z); if (Mathf.Abs(det) < 1e-6f) return false;
            float u = ((q.x - A.x) * (C.z - A.z) - (C.x - A.x) * (q.y - A.z)) / det, v = ((B.x - A.x) * (q.y - A.z) - (q.x - A.x) * (B.z - A.z)) / det; y = A.y + u * (B.y - A.y) + v * (C.y - A.y); return true;
        }
        /// <summary>The highest pavement drawn at the point, or within a few millimetres of it, near this level.</summary>
        static bool MsRoadAt(Vector2 q, float y0, float tol, out float y)
        {
            MsNear(q.x - tol, q.y - tol, q.x + tol, q.y + tol); y = float.MinValue;
            foreach (int i in msCand)
            {
                var p = msPieces[i]; bool on = true; for (int k = 0; k < p.n && on; k++) { var a = MsCorner(p, k); var b = MsCorner(p, (k + 1) % p.n); float ex = b.x - a.x, ez = b.z - a.z; on = ex * (q.y - a.z) - (q.x - a.x) * ez >= -tol * Mathf.Sqrt(ex * ex + ez * ez); }
                if (on && MsPlaneY(p, q, out float h) && Mathf.Abs(h - y0) < 0.35f && h > y) y = h;
            }
            return y > float.MinValue;
        }
        /// <summary>What MsSheet has left of a triangle (msA): the part past the pavement's edge, and the laps under it.</summary>
        static void MsKeep(Bucket bk, List<int> ids, float y0)
        {
            var cur = new List<List<SpV>>(msA);
            foreach (int id in ids)
            {
                var p = msPieces[id]; if (p.outer == 0 || p.outer == 255 || Mathf.Abs(p.a.y - y0) > 1.2f) continue; var next = new List<List<SpV>>(cur.Count + 2); Vector2 At(int k) { var v = MsCorner(p, k % p.n); return new Vector2(v.x, v.z); }
                foreach (var pc in cur)
                {
                    var ins = pc; for (int k = 0; k < p.n && ins.Count >= 3; k++) ins = SpHalf(ins, At(k), At(k + 1), 0f, true); if (ins.Count < 3 || SpArea3(ins) < 1e-6f) { next.Add(pc); continue; }
                    var l = new List<SpV>(ins.Count);
                    foreach (var v in ins)
                    {
                        var q = new Vector2(v.p.x, v.p.z); float deep = float.MaxValue; for (int k = 0; k < p.n; k++) if ((p.outer & (1 << k)) != 0) { Vector2 a = At(k), d = At(k + 1) - a; float L = d.magnitude; if (L > 1e-5f) deep = Mathf.Min(deep, Cross2(d, q - a) / L); }
                        if (!MsPlaneY(p, q, out float y) || Mathf.Abs(y - v.p.y) > 0.35f) y = v.p.y; l.Add(new SpV { p = new Vector3(q.x, y - (deep > 0.01f ? MsLapDownM : 0f), q.y) });
                    }
                    msOut.Add(new MsOut { bk = bk, p = l, lap = true }); var rest = pc; for (int k = 0; k < p.n && rest.Count >= 3; k++) { var outp = SpHalf(rest, At(k), At(k + 1), 0f, false); if (outp.Count >= 3 && SpArea3(outp) > 1e-6f) next.Add(outp); rest = SpHalf(rest, At(k), At(k + 1), 0f, true); }
                }
                cur = next;
            }
            foreach (var pc in cur) if (pc.Count >= 3 && SpArea3(pc) > 2e-5f) msOut.Add(new MsOut { bk = bk, p = pc, soft = swNow });
        }
        /// <summary>The tile's kept asphalt laid: on the pavement's height along its edge, every piece on its neighbours' points.</summary>
        static void MsWeldLay(Vector3 o)
        {
            if (msOut.Count == 0) return; const float Cell = 0.5f; var grid = new Dictionary<long, List<Vector3>>();
            for (int i = 0; i < msOut.Count; i++)
            {
                var m = msOut[i]; if (m.lap) continue;
                for (int k = 0; k < m.p.Count; k++)
                {
                    var v = m.p[k]; if (MsRoadAt(new Vector2(v.p.x, v.p.z), v.p.y, 0.004f, out float y)) { MsWelds++; MsWeldMax = Mathf.Max(MsWeldMax, Mathf.Abs(y - v.p.y)); v.p.y = y; m.p[k] = v; } else if (m.soft != null) { v.p.y = SwSoft(m.soft, v.p); m.p[k] = v; }
                    long key = LKey(Mathf.FloorToInt(v.p.x / Cell), Mathf.FloorToInt(v.p.z / Cell)); if (!grid.TryGetValue(key, out var l)) grid[key] = l = new List<Vector3>(4); bool have = false; foreach (var w in l) if ((w - v.p).sqrMagnitude < 1e-8f) { have = true; break; } if (!have) l.Add(v.p);
                }
            }
            Vector2 UV(Vector3 p) => new Vector2(p.x / 12f, p.z / 12f); void Tri(Bucket bk, Vector3 a, Vector3 b, Vector3 c) { if (Vector3.Cross(b - a, c - a).sqrMagnitude < 1e-11f) return; bk.Tri(a - o, b - o, c - o, UV(a), UV(b), UV(c)); MsSheetTris++; }
            var ring = new List<Vector3>(); var on = new List<(float t, Vector3 p)>();
            foreach (var m in msOut)
            {
                if (m.lap) { MsLaps++; for (int q = 1; q + 1 < m.p.Count; q++) Tri(m.bk, m.p[0].p, m.p[q].p, m.p[q + 1].p); continue; }
                ring.Clear(); int n = m.p.Count; bool more = false;
                for (int k = 0; k < n; k++)
                {
                    Vector3 a = m.p[k].p, b = m.p[(k + 1) % n].p; ring.Add(a); var d = new Vector2(b.x - a.x, b.z - a.z); float L = d.magnitude; if (L < 0.01f) continue; d /= L; on.Clear();
                    int x0 = Mathf.FloorToInt((Mathf.Min(a.x, b.x) - 0.002f) / Cell), x1 = Mathf.FloorToInt((Mathf.Max(a.x, b.x) + 0.002f) / Cell), z0 = Mathf.FloorToInt((Mathf.Min(a.z, b.z) - 0.002f) / Cell), z1 = Mathf.FloorToInt((Mathf.Max(a.z, b.z) + 0.002f) / Cell);
                    for (int cx = x0; cx <= x1; cx++) for (int cz = z0; cz <= z1; cz++)
                    {
                        if (L > 3f) { float px = (cx + 0.5f) * Cell - a.x, pz = (cz + 0.5f) * Cell - a.z; if (Mathf.Abs(d.x * pz - d.y * px) > Cell) continue; }
                        if (!grid.TryGetValue(LKey(cx, cz), out var l)) continue; foreach (var w in l) { float px = w.x - a.x, pz = w.z - a.z, t = px * d.x + pz * d.y; if (t < 0.003f || t > L - 0.003f || Mathf.Abs(d.x * pz - d.y * px) > 0.0015f || Mathf.Abs(w.y - Mathf.Lerp(a.y, b.y, t / L)) > 0.3f) continue; on.Add((t, w)); }
                    }
                    if (L > 1.5f && MtRunsBy(a, b)) MtOnRoad(a, b, L, on);   // (GROUND 145) beside a street that runs out in a curve
                    if (on.Count == 0) continue; on.Sort((x, y) => x.t.CompareTo(y.t)); float last = 0f; foreach (var (t, w) in on) { if (t - last < 0.002f) continue; ring.Add(w); last = t; more = true; }
                }
                if (!more) { for (int q = 1; q + 1 < ring.Count; q++) Tri(m.bk, ring[0], ring[q], ring[q + 1]); continue; }
                var c = Vector3.zero; foreach (var v in m.p) c += v.p; c /= n; for (int q = 0; q < ring.Count; q++) Tri(m.bk, c, ring[q], ring[(q + 1) % ring.Count]);
            }
            msOut.Clear();
        }

        /// <summary>The kerb as every other kerb of the city is drawn (Cs2RenderFace), between two places: foot and top line of each.</summary>
        static void MsDrawnKerb(Vector3 p0, Vector3 p2, Vector3 q0, Vector3 q2, float u0, float u1, Vector3 o)
        {
            if (!MsFaceOn || !Curbs2On || !CurbChamferOn || Cs2TestFaceOut >= 0f) return; const float lift = 0.003f;
            bool At(Vector3 a, Vector3 c, Vector3[] r)
            {
                var d = c - a; d.y = 0f; float run = d.magnitude, h = c.y - a.y; if (run < VNoseOut + 0.02f || h < 0.02f) return false; d /= run; float k = Mathf.Clamp01(h / VCurbH);
                r[0] = a - o; r[1] = a + d * VFaceOut - o; r[1].y = c.y + lift - (VCurbH - VFaceY) * k - o.y; r[2] = a + d * VNoseOut - o; r[2].y = c.y + lift - o.y; r[3] = c - o; r[3].y += lift; r[4] = d; return true;
            }
            if (!At(p0, p2, rfA) || !At(q0, q2, rfB)) return; var band = UvPan; Vector2 U(float u, float m) => new Vector2(u * WalkTexM / 8f, band.y + band.height * Mathf.Min(1f, m / CurbGutterM)); var outw = -(rfA[4] + rfB[4]);
            float fA = rfA[1].y - rfA[0].y, fB = rfB[1].y - rfB[0].y, nM = 0.045f, tA = (rfA[3] - rfA[2]).magnitude, tB = (rfB[3] - rfB[2]).magnitude;
            structBucket.Face(rfA[0], rfA[1], rfB[1], rfB[0], outw, U(u0, 0f), U(u0, fA), U(u1, fB), U(u1, 0f));
            structBucket.Face(rfA[1], rfA[2], rfB[2], rfB[1], Vector3.up + 0.5f * outw, U(u0, fA), U(u0, fA + nM), U(u1, fB + nM), U(u1, fB));
            structBucket.Up(rfA[2], rfA[3], rfB[3], rfB[2], U(u0, fA + nM), U(u0, fA + nM + tA), U(u1, fB + nM + tB), U(u1, fB + nM));
        }

        // ------------------------------------------------------------------ the kerb's line
        /// <summary>An island's outline from the raster, faired: the noses as they are, each side between them one line or one arc within CiFitM, else
        /// the smoothest line within it. Null where that does not hold (the caller keeps the raster's own line).</summary>
        static List<Vector2> CiFair(List<Vector2> raw)
        {
            int n0 = raw.Count; if (n0 < 24) return null; var p = raw; for (int pass = 0; pass < 3; pass++) { var q = new List<Vector2>(n0); for (int i = 0; i < n0; i++) q.Add(0.25f * p[(i + n0 - 1) % n0] + 0.5f * p[i] + 0.25f * p[(i + 1) % n0]); p = q; }
            // even steps of a quarter metre
            float per = 0f; for (int i = 0; i < n0; i++) per += (p[(i + 1) % n0] - p[i]).magnitude; int n = Mathf.RoundToInt(per / 0.25f); if (n < 24) return null; var P = new Vector2[n]; { float step = per / n, at = 0f; int j = 0; float seg = (p[1] - p[0]).magnitude; for (int i = 0; i < n; i++) { float s = i * step; while (s > at + seg && j < n0 - 1) { at += seg; j++; seg = (p[(j + 1) % n0] - p[j]).magnitude; } P[i] = Vector2.Lerp(p[j], p[(j + 1) % n0], seg > 1e-6f ? Mathf.Clamp01((s - at) / seg) : 0f); } }
            Vector2 G(int i) => P[((i % n) + n) % n]; const int W = 3; var nose = new bool[n]; int noses = 0;
            for (int i = 0; i < n; i++) { Vector2 a = G(i) - G(i - W), b = G(i + W) - G(i); if (Mathf.Abs(Mathf.Atan2(Cross2(a, b), Vector2.Dot(a, b))) > 0.42f) { nose[i] = true; noses++; } }
            if (noses == 0 || noses == n) return null;
            // a side under two metres belongs to its nose
            int s0 = 0; while (nose[s0]) s0++; while (!nose[(s0 + n - 1) % n]) s0 = (s0 + n - 1) % n;   // (a side's first point)
            var sides = new List<(int a, int b)>(); for (int k = 0; k < n;) { int i = s0 + k; if (nose[i % n]) { k++; continue; } int e = k; while (e < n && !nose[(s0 + e) % n]) e++; if (e - k >= 8) sides.Add((i, s0 + e - 1)); k = e; }
            if (sides.Count == 0) return null; var fit = new List<List<Vector2>>(); foreach (var (a, b) in sides) { var Q = new List<Vector2>(b - a + 1); for (int i = a; i <= b; i++) Q.Add(G(i)); fit.Add(CiSide(Q)); }
            var res = new List<Vector2>(); void Put(Vector2 q) { if (res.Count == 0 || (res[res.Count - 1] - q).magnitude > 0.12f) res.Add(q); }
            for (int k = 0; k < sides.Count; k++)
            {
                foreach (var q in fit[k]) Put(q); int a = sides[k].b, b = sides[(k + 1) % sides.Count].a; if (b <= a) b += n; var F1 = fit[(k + 1) % sides.Count]; Vector2 da = fit[k][fit[k].Count - 1] - G(a), db = F1[0] - G(b); var N = new List<Vector2>(); for (int i = a; i <= b; i++) N.Add(G(i) + Vector2.Lerp(da, db, (i - a) / (float)(b - a)));
                // one round between the two sides where they meet at a point (its own points kept the raster's round, a knob on the faired sides)
                var F0 = fit[k]; if (CiRound(F0[F0.Count - 1], (F0[F0.Count - 1] - F0[F0.Count - 2]).normalized, F1[0], (F1[1] - F1[0]).normalized, N, out var rd)) { foreach (var q in rd) Put(q); continue; }
                // the nose's own points, those a chord does not stand in for
                int c = 0; while (c < N.Count - 1) { int e = c + 1; while (e + 1 < N.Count && (N[e + 1] - N[c]).magnitude < 1.5f) { bool ok = true; var ab = N[e + 1] - N[c]; float L = ab.magnitude; for (int i = c + 1; i <= e && ok; i++) ok = L > 1e-4f && Mathf.Abs(Cross2(ab, N[i] - N[c])) / L < 0.02f; if (!ok) break; e++; } c = e; if (c < N.Count - 1) Put(N[c]); }
            }
            while (res.Count > 3 && (res[0] - res[res.Count - 1]).magnitude < 0.12f) res.RemoveAt(res.Count - 1); if (res.Count < 6) return null;
            float A0 = CiArea(raw), A1 = CiArea(res); if (A1 < 0.85f * A0 || A1 > 1.1f * A0) return null; return res;
        }
        /// <summary>The round of a nose: the arc that touches both sides, as far out as the nose's own points reach. False where the sides do not meet ahead
        /// or the arc would leave those points by more than CiFitM and a hand.</summary>
        static bool CiRound(Vector2 a, Vector2 ta, Vector2 b, Vector2 tb, List<Vector2> N, out List<Vector2> r)
        {
            r = null; float th = Mathf.Atan2(Cross2(ta, tb), Vector2.Dot(ta, tb)); if (th < 0.35f || th > 2.9f) return false; float cr = Cross2(ta, tb); float s = Cross2(b - a, tb) / cr, u = Cross2(b - a, ta) / cr; if (s < 0.05f || -u < 0.05f) return false;
            var X = a + ta * s; float tip = float.MaxValue; foreach (var q in N) tip = Mathf.Min(tip, (q - X).magnitude); float c = Mathf.Cos(0.5f * th), t = Mathf.Tan(0.5f * th), R = Mathf.Min(tip / (1f / c - 1f), Mathf.Min(s, -u) / t); if (R < 0.25f) return false;
            Vector2 A = X - ta * (R * t), nl = new Vector2(-ta.y, ta.x), ce = A + nl * R; int n = Mathf.Max(3, Mathf.CeilToInt(th / 0.35f)); r = new List<Vector2>(); for (int i = 0; i <= n; i++) { float w = th * i / n; r.Add(ce - nl * (R * Mathf.Cos(w)) + ta * (R * Mathf.Sin(w))); }
            foreach (var q in N) { float d = float.MaxValue; var p0 = a; for (int i = 0; i <= n + 1; i++) { var p1 = i <= n ? r[i] : b; d = Mathf.Min(d, PcSeg(q, p0, p1)); p0 = p1; } if (d > CiFitM + 0.12f) return false; }
            CiRounds++; return true;
        }
        /// <summary>One side: a line, an arc, or the smoothest line near its points. Never out over the road by more than a hand.</summary>
        static List<Vector2> CiSide(List<Vector2> Q)
        {
            int m = Q.Count; var c = Vector2.zero; foreach (var q in Q) c += q; c /= m; float xx = 0f, xy = 0f, yy = 0f; foreach (var q in Q) { var d = q - c; xx += d.x * d.x; xy += d.x * d.y; yy += d.y * d.y; }
            float th = 0.5f * Mathf.Atan2(2f * xy, xx - yy); var u = new Vector2(Mathf.Cos(th), Mathf.Sin(th)); if (Vector2.Dot(u, Q[m - 1] - Q[0]) < 0f) u = -u; var o = new Vector2(u.y, -u.x);   // (out: the right hand of an outline that runs anticlockwise)
            float lo = 0f, hi = 0f; foreach (var q in Q) { float d = Vector2.Dot(q - c, o); lo = Mathf.Min(lo, d); hi = Mathf.Max(hi, d); }
            if (hi - lo <= 2f * CiFitM) { CiLines++; float off = Mathf.Min(0f, lo + 0.10f); Vector2 L(Vector2 q) => c + u * Vector2.Dot(q - c, u) + o * off; return CiSteps(L(Q[0]), L(Q[m - 1]), t => Vector2.Lerp(L(Q[0]), L(Q[m - 1]), t), (Q[m - 1] - Q[0]).magnitude, 3f); }
            // a circle (Kasa), about the middle
            { double sxx = 0, sxy = 0, syy = 0, sxz = 0, syz = 0, sx = 0, sy = 0, sz = 0; foreach (var q0 in Q) { double x = q0.x - c.x, y = q0.y - c.y, z = x * x + y * y; sxx += x * x; sxy += x * y; syy += y * y; sxz += x * z; syz += y * z; sx += x; sy += y; sz += z; }
              // (sx = sy = 0 about the middle)
              double det = sxx * syy - sxy * sxy; if (System.Math.Abs(det) > 1e-6) { double B = (sxz * syy - syz * sxy) / det, C = (syz * sxx - sxz * sxy) / det; var ce = c + new Vector2((float)(B * 0.5), (float)(C * 0.5)); float R = Mathf.Sqrt((float)(sz / m + 0.25 * (B * B + C * C))); float dmin = 0f, dmax = 0f; foreach (var q in Q) { float d = (q - ce).magnitude - R; dmin = Mathf.Min(dmin, d); dmax = Mathf.Max(dmax, d); }
                if (R > 3f && dmax - dmin <= 2f * CiFitM)
                {
                    // out is away from the centre where the outline turns left round it, else towards it
                    CiArcs++; bool left = Cross2(Q[m / 2] - Q[0], Q[m - 1] - Q[0]) > 0f; if (left) R += Mathf.Min(0f, dmin + 0.10f); else R += Mathf.Max(0f, dmax - 0.10f); float a0 = Mathf.Atan2(Q[0].y - ce.y, Q[0].x - ce.x), a1 = Mathf.Atan2(Q[m - 1].y - ce.y, Q[m - 1].x - ce.x), sw = a1 - a0; if (left) { while (sw < 0f) sw += 2f * Mathf.PI; } else { while (sw > 0f) sw -= 2f * Mathf.PI; }
                    Vector2 E(float t) => ce + R * new Vector2(Mathf.Cos(a0 + sw * t), Mathf.Sin(a0 + sw * t)); if (Mathf.Abs(sw) * R < 1.5f * (m - 1) * 0.25f + 1f) return CiSteps(E(0f), E(1f), E, Mathf.Abs(sw) * R, Mathf.Min(3f, Mathf.Sqrt(8f * R * 0.015f)));
                } } }
            // the smoothest line within reach of the points
            CiFree++; int h = Mathf.Max(4, Mathf.RoundToInt((m - 1) * 0.25f)); var X = new Vector2[h + 1]; var X0 = new Vector2[h + 1]; for (int i = 0; i <= h; i++) { float s = i * (m - 1) / (float)h; int k = Mathf.Min((int)s, m - 2); X[i] = X0[i] = Vector2.Lerp(Q[k], Q[k + 1], s - k); }
            for (int it = 0; it < 400; it++) for (int i = 0; i <= h; i++) { Vector2 v; if (i == 0) v = 2f * X[1] - X[2]; else if (i == h) v = 2f * X[h - 1] - X[h - 2]; else if (i == 1 || i == h - 1) { int s = i == 1 ? 1 : -1; v = (2f * X[i - s] + 4f * X[i + s] - X[i + 2 * s]) / 5f; } else v = (4f * (X[i - 1] + X[i + 1]) - X[i - 2] - X[i + 2]) / 6f; var d = v - X0[i]; float l = d.magnitude; X[i] = l > CiFitM ? X0[i] + d * (CiFitM / l) : v; }
            // (its points a metre apart, a smooth line through them)
            return CiSteps(X[0], X[h], t => { float s = Mathf.Clamp01(t) * h; int k = Mathf.Min((int)s, h - 1); float f = s - k; Vector2 a = X[Mathf.Max(0, k - 1)], b = X[k], d = X[k + 1], e = X[Mathf.Min(h, k + 2)]; return 0.5f * (2f * b + (d - a) * f + (2f * a - 5f * b + 4f * d - e) * f * f + (3f * b - a - 3f * d + e) * f * f * f); }, (m - 1) * 0.25f, 3f);
        }
        /// <summary>A curve in steps no longer than <paramref name="most"/>, shorter where it bends (1.5 cm off its chord).</summary>
        static List<Vector2> CiSteps(Vector2 a, Vector2 b, System.Func<float, Vector2> at, float len, float most)
        {
            var r = new List<Vector2> { a }; void Go(float t0, Vector2 p0, float t1, Vector2 p1, int depth) { float tm = 0.5f * (t0 + t1); var pm = at(tm); var ab = p1 - p0; float L = ab.magnitude; if (depth < 9 && L > 0.5f && (L > most || Mathf.Abs(Cross2(ab, pm - p0)) / L > 0.015f)) { Go(t0, p0, tm, pm, depth + 1); Go(tm, pm, t1, p1, depth + 1); return; } r.Add(p1); }
            int k = Mathf.Max(1, Mathf.CeilToInt(len / 12f)); var last = a; for (int i = 1; i <= k; i++) { var q = i == k ? b : at(i / (float)k); Go((i - 1) / (float)k, last, i / (float)k, q, 0); last = q; } return r;
        }
    }
}
