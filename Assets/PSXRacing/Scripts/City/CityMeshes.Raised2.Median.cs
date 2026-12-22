using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  RAISED THINGS KEEP ONE HEIGHT, part K: THE CURBED MEDIAN (RAISED, 2026-12-21; PSX_CITY_RAISED2=1).
    //
    //  THE CAUSE. A divided street's island (CityMeshes.CurbMedian) is decided at each section, 4 to 10 m apart: at
    //  every stop - a side street, a node where the carriageway goes on as a deck, a section whose ray missed the
    //  twin - it ramped from 15 cm to nothing in 1.5 m, or over the whole span to the next section, and its curb
    //  faded out and in again wherever the median's width wavered about 12 m.
    //  A REAL ONE (NCDOT 852.01, monolithic islands and median curbs; AASHTO Green Book 9.8, median ends): one curb,
    //  one height, and a rounded or bullet nose at each opening. Where a raised median widens into open grass its
    //  curb is let down once, over 10 ft.
    //
    //  THE RULE. Full height along the whole run (cmH 1). Its end is where the island's own tests stop holding,
    //  found between the two sections by halving (R2IslandAt: the section test, run at any arc), so the two
    //  carriageways' halves, whose sections lie at different places, end on one line; the nose is half an ellipse
    //  from the curb to the axis at that line. The last of it stands R2NoseBackM before the end of the road it
    //  stands on. A stretch of flat grass under R2KindM between two curbed ones is curbed, a curbed one under half
    //  that between two flat ones is flat: decided inside the tile's own evaluation window (MedianEvalNearM), so two
    //  tiles agree. A round tried full-height noses on 12-04 and took them back: it put each half's nose at its own
    //  section, and where one half stopped a section before the other the noses cut notches into the median's top.
    // ======================================================================
    public static partial class CityMeshes
    {
        const float R2NoseBackM = 0.5f, R2NoseMaxM = 3f, R2CurbTaperM = 3f, R2MedianFillM = 14f, R2MedianRunMinM = 6f, R2KindM = 40f;
        static Trims r2Trims; static float r2SFrom, r2STo, r2DotA2, r2DotB2;
        public static int R2MedianNoses, R2KindFixed;

        static void R2MedianLimits(CityMap map, Trims trims, CityMap.Edge e, ref float sFrom, ref float sTo, float dotA2, float dotB2)
        {
            if (CurbMedianStops(map, e, e.a)) sFrom = Mathf.Max(sFrom, sections[0].s + R2NoseBackM);
            if (CurbMedianStops(map, e, e.b)) sTo = Mathf.Min(sTo, sections[sections.Count - 1].s - R2NoseBackM);
            r2Trims = trims; r2SFrom = sFrom; r2STo = sTo; r2DotA2 = dotA2; r2DotB2 = dotB2;
        }

        /// <summary>One kind along a run: short flat stretches between curbed ones are curbed, then short curbed ones
        /// between flat ones are flat.</summary>
        static void R2MedianKinds(int n)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                bool want = pass == 1;   // pass 0 looks for flat stretches, pass 1 for curbed ones
                for (int k = 0; k < n;)
                {
                    if (cmW[k] <= 0f || (cmK[k] > 0.5f) != want) { k++; continue; }
                    int r0 = k;
                    while (k < n && cmW[k] > 0f && (cmK[k] > 0.5f) == want) k++;
                    int r1 = k - 1;
                    bool other0 = r0 > 0 && cmW[r0 - 1] > 0f, other1 = r1 + 1 < n && cmW[r1 + 1] > 0f;
                    if (!other0 || !other1) continue;
                    if (sections[r1 + 1].s - sections[r0 - 1].s > (pass == 0 ? R2KindM : 0.5f * R2KindM)) continue;
                    for (int j = r0; j <= r1; j++)
                    {
                        // (a fast trunk's flat grass stays flat: it has no curb by its class)
                        if (pass == 0 && cmFast[j] && FastMedianFlatOn) continue;
                        cmK[j] = cmC[j] = pass == 0 ? 1f : 0f; R2KindFixed++;
                    }
                }
            }
        }

        /// <summary>The section test of PrepareCurbMedian at any point of the drawn edge: does the island stand there?
        /// ed: the edge (tile-local), pw: its world plan point, outw: the way to the twin.</summary>
        static bool R2IslandAt(CityMap map, CityMap.Edge e, float s, Vector3 ed, Vector2 pw, Vector2 outw, out float run, out float oy)
        {
            run = 0f; oy = ed.y;
            if (s < r2SFrom || s > r2STo) return false;
            if (NoseFlushAt(map, r2Trims, pw, outw, ed.y, out _) > 0f) return false;
            float reach = CurbMedianAll ? CurbMedianWideMaxM : CurbMedianMaxM;
            GatherNear(map, pw, pw, reach + 1f);
            ClearRun(map, r2Trims, pw, outw, ed.y, reach, out oy, out run, out bool intoFan);
            int blk = clearRunBlockEdge;
            if (float.IsNaN(run) || intoFan || blk < 0 || run < CurbMedianMinM || run > reach || Mathf.Abs(oy - ed.y) > CurbMedianMaxDyM) return false;
            var tw = map.edges[blk];
            if (tw.index == e.index || !tw.oneway || tw.name != e.name || (CurbMedianAll && !CurbMedianClass(tw))) return false;
            CityElevation.ProjectOn(tw, pw + outw * run, out float sTw);
            if (Vector2.Dot(tw.TangentAt(sTw).normalized, e.TangentAt(s).normalized) > -0.7f) return false;
            if (!CurbMedianAll) return true;
            if ((sTw < CurbMedianSplitSetbackM && SplitNode(map, tw, tw.a) && !NoseShaped(tw.a)) || (tw.length - sTw < CurbMedianSplitSetbackM && SplitNode(map, tw, tw.b) && !NoseShaped(tw.b))) return false;
            float r = run, y = oy;
            ClearRun(map, r2Trims, pw + outw * run, -outw, oy, reach, out _, out float back, out bool backFan);
            if (float.IsNaN(back) || backFan || clearRunBlockEdge != e.index || Mathf.Abs(back - r) > 1f) return false;
            if ((CurbMedianStops(map, tw, tw.a) && sTw < R2NoseBackM) || (CurbMedianStops(map, tw, tw.b) && tw.length - sTw < R2NoseBackM)) return false;
            return true;
        }

        static readonly Vector3[] r2ProfA = new Vector3[5], r2ProfB = new Vector3[5];

        /// <summary>
        /// The span where a curbed island stops (one of its two sections holds it): the island at full height to its
        /// real end, a rounded nose there, and flush concrete an inch under the road past it.
        /// </summary>
        static bool R2MedianStop(CityMap map, TileMeshes tm, CityMap.Edge e, int i, Vector3 eA, Vector3 eB, Vector2 outA, Vector2 outB, float sA, float sB)
        {
            bool endAtB = cmW[i - 1] > 0f; int ks = endAtB ? i - 1 : i;
            Vector3 p0 = endAtB ? eA : eB, p1 = endAtB ? eB : eA; Vector2 o0 = endAtB ? outA : outB, o1 = endAtB ? outB : outA;
            float s0 = endAtB ? sA : sB, s1 = endAtB ? sB : sA;
            float len = Vector2.Distance(new Vector2(p0.x, p0.z), new Vector2(p1.x, p1.z));
            if (len < 0.05f) return true;
            var org = tm.origin;
            float w0 = cmW[ks], y0 = cmY[ks];
            // where between the two sections it stops
            bool At(float t, out float run, out float oy)
            {
                var ed = Vector3.Lerp(p0, p1, t); var ow = Vector2.Lerp(o0, o1, t).normalized;
                return R2IslandAt(map, e, Mathf.Lerp(s0, s1, t), ed, new Vector2(ed.x + org.x, ed.z + org.z), ow, out run, out oy);
            }
            float lo = 0f, hi = 1f, wT = w0, yT = y0;
            if (At(1f, out float rr, out float ry)) { lo = 1f; wT = 0.5f * rr; yT = 0.5f * (p1.y + ry); }
            else
                for (int q = 0; q < 6; q++)
                {
                    float m = 0.5f * (lo + hi);
                    if (At(m, out rr, out ry)) { lo = m; wT = 0.5f * rr; yT = 0.5f * (Mathf.Lerp(p0.y, p1.y, m) + ry); } else hi = m;
                }
            var dirE = Flat2(p1 - p0);
            // the axis point at the end, and the nose's own length back from it
            Vector3 Edge(float t) => Vector3.Lerp(p0, p1, t);
            Vector2 Out(float t) => Vector2.Lerp(o0, o1, t).normalized;
            float reach = lo * len, L = Mathf.Clamp(Mathf.Min(wT, w0), 0.5f, R2NoseMaxM);
            float tc = reach > L ? (reach - L) / len : 0f;
            float fc = lo > 1e-4f ? tc / lo : 0f;
            float wc = Mathf.Lerp(w0, wT, fc), yc = Mathf.Lerp(y0, yT, fc);
            CurbMedianProfile(Edge(0f), Out(0f), w0, y0, 1f, 1f, r2ProfA);
            CurbMedianProfile(Edge(tc), Out(tc), wc, yc, 1f, 1f, r2ProfB);
            Vector3 C = r2ProfB[3], tip = Edge(lo) + Flat(Out(lo)) * wT;
            var ax = new Vector2(tip.x - C.x, tip.z - C.z);
            float along = ax.magnitude;
            Vector2 fwd = along > 0.45f && Vector2.Dot(ax / along, dirE) > 0.7f ? ax / along : dirE;
            along = Mathf.Clamp(along, 0.5f, R2NoseMaxM + 0.5f);
            float dir = endAtB ? 1f : -1f;
            float u0 = s0 / WalkTexM, uc = (s0 + dir * tc * len) / WalkTexM;
            var tb = MedianTopBucket(MedianTopConcrete);
            Vector2 T(Vector3 p) => MedianTopUV(MedianTopConcrete, p.x + org.x, p.z + org.z);
            if (tc * len > 0.03f)
            {
                CurbFaceQuad(WalkBucket, r2ProfA[0], r2ProfA[1], r2ProfB[1], r2ProfB[0], u0, uc);
                WalkBucket.Up(r2ProfA[1], r2ProfA[2], r2ProfB[2], r2ProfB[1],
                              new Vector2(u0, walkBandV[1]), new Vector2(u0, walkBandV[2]), new Vector2(uc, walkBandV[2]), new Vector2(uc, walkBandV[1]));
                for (int q = 2; q < 4; q++) tb.Up(r2ProfA[q], r2ProfA[q + 1], r2ProfB[q + 1], r2ProfB[q], T(r2ProfA[q]), T(r2ProfA[q + 1]), T(r2ProfB[q + 1]), T(r2ProfB[q]));
            }
            // the nose: half an ellipse from the curb to the axis (this half's quarter of the whole)
            {
                var p = r2ProfB;
                var toCurb = new Vector2(p[2].x - C.x, p[2].z - C.z); float a = toCurb.magnitude;
                if (a < 0.05f) return true;
                var dc = toCurb / a;
                float foot = Mathf.Abs(Vector2.Dot(new Vector2(p[2].x - p[0].x, p[2].z - p[0].z), dc)), face = Mathf.Abs(Vector2.Dot(new Vector2(p[2].x - p[1].x, p[2].z - p[1].z), dc));
                Vector3 N(float grow, float th, float y) { var d = dc * ((a + grow) * Mathf.Cos(th)) + fwd * ((along + grow) * Mathf.Sin(th)); return new Vector3(C.x + d.x, y, C.z + d.y); }
                const int Steps = 8; float m = 0f;
                for (int k = 0; k < Steps; k++)
                {
                    float t0 = 0.5f * Mathf.PI * k / Steps, t1 = 0.5f * Mathf.PI * (k + 1) / Steps;
                    Vector3 n0 = N(0f, t0, p[2].y), n1 = N(0f, t1, p[2].y), f0 = N(foot, t0, p[0].y), f1 = N(foot, t1, p[0].y), c0 = N(face, t0, p[1].y), c1 = N(face, t1, p[1].y);
                    tb.Up(C, n0, n1, n1, T(C), T(n0), T(n1), T(n1));
                    float m1 = m + Vector3.Distance(n0, n1), ua = uc + m / WalkTexM, ub = uc + m1 / WalkTexM; m = m1;
                    CurbFaceQuad(WalkBucket, f0, c0, c1, f1, ua, ub);
                    WalkBucket.Up(c0, n0, n1, c1, new Vector2(ua, walkBandV[1]), new Vector2(ua, walkBandV[2]), new Vector2(ub, walkBandV[2]), new Vector2(ub, walkBandV[1]));
                }
                // its side along the axis, tucked down as the island's is (nothing open where the other half ends a hand short)
                var e1 = N(0f, 0.5f * Mathf.PI, p[2].y); var tk = new Vector3(-dc.x, 0f, -dc.y) * CurbMedianTuckM + Vector3.down * CurbMedianTuckDownM;
                tb.Up(C, e1, e1 + tk, C + tk, T(C), T(e1), T(e1 + tk), T(C + tk));
            }
            // past it: flush concrete to the next section (a controlled junction's own asphalt lies there already: DotPaveSection)
            float sEnd = Mathf.Lerp(s0, s1, 1f);
            if (!(DotNoseOn && (sEnd <= r2DotA2 || sEnd >= r2DotB2)))
            {
                CurbMedianProfile(Edge(tc), Out(tc), wc, yc, 0f, 1f, r2ProfA);
                CurbMedianProfile(Edge(1f), Out(1f), lo > 0.99f ? wT : wc, lo > 0.99f ? yT : 0.5f * (p1.y + yc - Edge(tc).y + p1.y), 0f, 1f, r2ProfB);
                for (int q = 0; q < 4; q++) tb.Up(r2ProfA[q], r2ProfA[q + 1], r2ProfB[q + 1], r2ProfB[q], T(r2ProfA[q]), T(r2ProfA[q + 1]), T(r2ProfB[q + 1]), T(r2ProfB[q]));
                CurbMedianCap(tb, org, r2ProfB, dirE);
            }
            R2Places?.Add(("median nose", tip + org, e.index));
            CurbMedianSpans++; R2MedianNoses++;
            CurbMedianM += reach; MedianConcreteSpans++; MedianConcreteM += reach;
            lock (CurbMedianByEdge) { CurbMedianByEdge.TryGetValue(e.index, out float mm); CurbMedianByEdge[e.index] = mm + reach; }
            return true;
        }
    }
}
