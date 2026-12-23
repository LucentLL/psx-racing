using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  KERB RETURNS (MEDIANS-1222; the owner's yellow squares on slide 20 of PC136: "a slightly lesser issue, but suffer from same
    //  underlying issue").
    //
    //  THE CAUSE. A street's kerb and walk belong to its ribbon and end on the junction's row. Round the corner a second builder may carry
    //  them on (CornerWalkOf), and it answered yes or no for the whole side at once: one spot a little narrow, a tight return, a sharp
    //  corner, a street without a walk on one arm, a lot's drive in the way, and the entire side got NO kerb. Both ribbons then ended in a
    //  ramp at the crosswalk, and the ground between them was whatever the 8 m land cells and the paved frontage said: a slab here, a wedge
    //  of grass there, the parking lot's asphalt stopping two metres short of the road.
    //
    //  THE RULE HERE (KrCorner). Where either arm's side has a kerb, the kerb goes all the way round, on the pavement's own edge, station by
    //  station: the walk behind it as wide as the two arms' walks (eased from one to the other), narrowed only where something stands in its
    //  way and only there, down to the kerb alone; at a lot's or a house's drive the kerb drops to the lip with its wings, as along a
    //  street. Only where another road's pavement lies right at the edge is there none. Behind the walk's back the verge starts on that same
    //  line, so kerb, walk and ground share one outline: the junction's. A survey patch (PSX_CITY_SURVEYPATCH) only moves that outline: the
    //  same rule runs on its ring.
    //  PSX_CITY_KERBRETURN=1 (baked; OFF: the corners as before, the tiles identical).
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool KerbReturnOn = System.Environment.GetEnvironmentVariable("PSX_CITY_KERBRETURN") == "1";
        public static int KrCorners, KrNarrowed, KrOpens;
        const float KrCutProbeM = 1.0f;

        /// <summary>The corner the old rule answered <paramref name="kind"/> for: kept where it was right, else a strip with its own width at
        /// every ring point (CornerWalk.wj).</summary>
        static int KrCorner(CityMap map, Trims trims, int node, List<FanCorner> ring, int i, Vector3 origin, int kind, ref CornerWalk cw)
        {
            int why = noneWhyNow, nR = ring.Count; bool dbg = KrTrace != null; if (dbg) krNote.Clear(); if (nR < 3 || ring[i].arc) return kind;
            if (kind == 0 && why == 9) return 0;   // (a median's side: CityMeshes.MedianSolid.cs)
            // the whole free side: from the arm's corner after a mouth to the next arm's before one (a point the edge was carried out to
            // round a bend is on the way, not an end: the old rule stopped there and gave the side up)
            int g0 = i, g1 = i, guard = 0; while (!ring[(g0 + nR - 1) % nR].mouthNext && guard++ < nR) g0 = (g0 + nR - 1) % nR; guard = 0; while (!ring[g1].mouthNext && guard++ < nR) g1 = (g1 + 1) % nR;
            var k0 = ring[g0]; var k1 = ring[g1]; if (k0.arc || k1.arc || k0.mouthNext || !k1.mouthNext || g0 == g1 || k0.edge < 0 || k1.edge < 0 || k0.edge == k1.edge) return kind;
            int cnt = (g1 - g0 + nR) % nR;
            // what each arm's own walk builder brings to its row (the walk plan's width there: a walk, the kerb alone, or nothing)
            var e0 = map.edges[k0.edge]; var e1 = map.edges[k1.edge]; float want0 = KrArmW(map, trims, e0, k0), want1 = KrArmW(map, trims, e1, k1); bool b0 = want0 > 0f, b1 = want1 > 0f;
            if (dbg) krNote.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, "want {0:0.00} {1:0.00} why {2};", want0, want1, why);
            if (!b0 && !b1) return 0;
            if (kind == 1 && want0 >= WalkMinM && want1 >= WalkMinM && !KrApronOn(map, ring, cw, g0, cnt, origin)) return 1;   // (a corner paved to its point, no drive in it: as it is)
            for (int q = 0; q < cnt; q++) if (ChordRailed(map, trims, node, ring[(g0 + q) % nR], ring[(g0 + q + 1) % nR], origin)) return kind;
            var c2 = new CornerWalk { g0 = g0, g1 = g1, n0 = ArmOut(map, trims, k0, origin), n1 = ArmOut(map, trims, k1, origin) };
            float midA = b0 ? want0 : CurbOnlyW, midB = b1 ? want1 : CurbOnlyW; var at = new float[cnt + 1];
            for (int q = 1; q <= cnt; q++) { var a = ring[(g0 + q - 1) % nR].pos; var b = ring[(g0 + q) % nR].pos; at[q] = at[q - 1] + new Vector2(b.x - a.x, b.z - a.z).magnitude; }
            if (at[cnt] < 0.5f) return kind;
            var w = new float[cnt + 1]; bool any = false, narrowed = false;
            for (int q = 0; q <= cnt; q++)
            {
                var kq = ring[(g0 + q) % nR]; var o = GroupOut(ring, c2, (g0 + q) % nR); var p = new Vector2(kq.pos.x + origin.x, kq.pos.z + origin.z); float want = q == 0 ? want0 : q == cnt ? want1 : Mathf.Lerp(midA, midB, LineModel.Smooth(at[q] / at[cnt])); if (want <= 0f) continue;
                if (OnPavement(map, trims, p + o * 0.3f, kq.pos.y, k0.edge, k1.edge, fans: false)) { narrowed = true; if (dbg) krNote.Append($" {q}pav"); continue; }
                float cl = WalkClear(map, trims, p, o, kq.pos.y + CurbH, want); if (cl < want - 0.05f) narrowed = true; w[q] = cl >= CurbOnlyMinM ? cl : 0f; if (dbg) krNote.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " {0}:{1:0.00}/{2:0.00}", q, cl, want);
            }
            // between the points: another road's pavement under the strip narrows both its ends, down to nothing where it lies at the kerb
            for (int q = 0; q < cnt; q++)
            {
                if (w[q] <= 0f && w[q + 1] <= 0f) continue; var ka = ring[(g0 + q) % nR]; var kb = ring[(g0 + q + 1) % nR]; var oa = GroupOut(ring, c2, (g0 + q) % nR); var ob = GroupOut(ring, c2, (g0 + q + 1) % nR); int n = Mathf.Clamp(Mathf.CeilToInt((at[q + 1] - at[q]) / 1.5f), 1, 24);
                for (int m = 1; m < n; m++)
                {
                    float t = (float)m / n; var pq = Vector3.Lerp(ka.pos, kb.pos, t); var oq = Vector2.Lerp(oa, ob, t).normalized; var p = new Vector2(pq.x + origin.x, pq.z + origin.z);
                    if (OnPavement(map, trims, p + oq * 0.3f, pq.y, k0.edge, k1.edge, fans: false)) { w[q] = w[q + 1] = 0f; narrowed = true; if (dbg) krNote.Append($" {q}-pav"); break; }
                    float now = Mathf.Lerp(w[q], w[q + 1], t); if (now < CurbOnlyMinM) continue; float cl = WalkClear(map, trims, p, oq, pq.y + CurbH, now); if (cl >= now - 0.05f) continue; narrowed = true;
                    if (cl < CurbOnlyMinM) { w[q] = w[q + 1] = 0f; break; } w[q] = Mathf.Min(w[q], Mathf.Max(CurbOnlyW, cl)); w[q + 1] = Mathf.Min(w[q + 1], Mathf.Max(CurbOnlyW, cl));
                }
            }
            // no kerb stands in a lane the pavement was not carried under
            for (int q = 0; q < cnt; q++) if ((w[q] > 0f || w[q + 1] > 0f) && !SpPatchNode(trims, node) && CurbInLanes(map, trims, node, ring, (g0 + q) % nR, (g0 + q + 1) % nR, origin)) { w[q] = w[q + 1] = 0f; narrowed = true; if (dbg) krNote.Append($" {q}lane"); }
            // THE BACK OF THE STRIP NEVER TURNS ON ITSELF. The two arms' ends stay as wide as the arms' own walks (narrowed there they left a notch
            // in the walk at every row); between them a back point that would step back is carried on along the kerb, so a tight return's back
            // gathers into a point as a poured corner does
            var o2 = new Vector2[cnt + 1]; var pp = new Vector2[cnt + 1]; var bb = new Vector2[cnt + 1];
            for (int q = 0; q <= cnt; q++) { int g = (g0 + q) % nR; o2[q] = GroupOut(ring, c2, g); pp[q] = new Vector2(ring[g].pos.x, ring[g].pos.z); bb[q] = pp[q] + o2[q] * w[q]; }
            for (int pass = 0; pass < 12; pass++)
            {
                bool ok = true;
                for (int q = 0; q < cnt; q++)
                {
                    if (w[q] <= 0f || w[q + 1] <= 0f) continue; var ch = pp[q + 1] - pp[q]; float cl = ch.magnitude; if (cl < 1e-2f) continue; ch /= cl; float want = 0.05f * cl, have = Vector2.Dot(bb[q + 1] - bb[q], ch); if (have >= want - 1e-4f) continue; ok = false;
                    bool fwd = q + 1 < cnt && (q == 0 || at[q] < 0.5f * at[cnt]); if (fwd) bb[q + 1] += ch * (want - have); else if (q > 0) bb[q] -= ch * (want - have);
                }
                if (ok) break;
            }
            for (int q = 1; q < cnt; q++)
            {
                if (w[q] <= 0f) continue; var v = bb[q] - pp[q]; float d = v.magnitude; if (d < CurbOnlyMinM || Vector2.Dot(v, o2[q]) <= 0.2f * d) { w[q] = Mathf.Min(w[q], CurbOnlyW); continue; }
                o2[q] = v / d; w[q] = Mathf.Min(d, w[q] * 1.4f);
            }
            c2.oj = o2; c2.w0 = w[0]; c2.w1 = w[cnt]; c2.wj = w;
            // (the arms' own walks keep their full width up to the row: a narrower first point is reached over the first chord)
            if (dbg) { krNote.Append(" ="); for (int q = 0; q <= cnt; q++) krNote.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " {0:0.00}", w[q]); }
            for (int q = 0; q <= cnt; q++) any |= w[q] > 0f; if (!any) { noneWhyNow = why; return 0; }
            c2.w0 = w[0]; c2.w1 = w[cnt]; cw = c2; if (KrTrace != null) { KrCorners++; if (narrowed) KrNarrowed++; } return 2;
        }

        /// <summary>The width the arm's own walk has at the junction's row.</summary>
        static float KrArmW(CityMap map, Trims trims, CityMap.Edge e, in FanCorner k)
        {
            float s = e.a == k.node ? trims.atA[e.index] : e.length - trims.atB[e.index]; float w = PlannedWalkW(map, e, k.side, Mathf.Clamp(s, 0f, e.length)); return w >= CurbOnlyMinM ? w : 0f;
        }

        /// <summary>Does a lot's or a house's drive cross the walk round this corner?</summary>
        static bool KrApronOn(CityMap map, List<FanCorner> ring, in CornerWalk cw, int g0, int cnt, Vector3 origin)
        {
            int nR = ring.Count;
            for (int q = 0; q < cnt; q++)
            {
                var a = ring[(g0 + q) % nR].pos; var b = ring[(g0 + q + 1) % nR].pos; var oa = GroupOut(ring, cw, (g0 + q) % nR); var ob = GroupOut(ring, cw, (g0 + q + 1) % nR); int n = Mathf.Clamp(Mathf.CeilToInt(new Vector2(b.x - a.x, b.z - a.z).magnitude / KrCutProbeM), 1, 40);
                for (int m = 0; m <= n; m++) { float t = (float)m / n; var p = Vector3.Lerp(a, b, t); var o = Vector2.Lerp(oa, ob, t).normalized; if (ApronAt(map, p.x + origin.x + o.x * 1.2f, p.z + origin.z + o.y * 1.2f)) return true; }
            }
            return false;
        }

        /// <summary>The strip laid: chord by chord, cut at every drive, its verge from the walk's own back; the bare pavement edge's verge
        /// where it has no width.</summary>
        static void KrLay(CityMap map, Trims trims, TileMeshes tm, List<FanCorner> ring, in CornerWalk cw, float cr, StripShape verge)
        {
            int nR = ring.Count; var o = tm.origin; var bk = WalkBucket; float u = 0f; bool was = cs3NoCutNow;
            for (int j = cw.g0; j != cw.g1; j = (j + 1) % nR)
            {
                int jn = (j + 1) % nR; var a = ring[j].pos; var b = ring[jn].pos; var oa = GroupOut(ring, cw, j); var ob = GroupOut(ring, cw, jn); float wa = GroupW(ring, cw, j), wb = GroupW(ring, cw, jn); float len = Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z)); if (len < 0.02f) continue;
                if (wa <= 0f && wb <= 0f) { EmitVergeLine(map, trims, tm, a, b, oa, ob, VergeShoulderM); KrOpens++; u += len; continue; }
                cutT.Clear(); cutC.Clear(); cutA.Clear(); wingRampU.Clear(); cs3NoCutNow = cr > 0.5f;
                bool cut = CurbCutWings(map, o, a, b, oa, ob, wa, wb, len, Mathf.Clamp(Mathf.CeilToInt(len / CurbWingStepM), 1, 63)); cs3NoCutNow = false;
                if (!cut) { cutT.Clear(); cutC.Clear(); cutT.Add(0f); cutC.Add(1f); cutT.Add(1f); cutC.Add(1f); }
                for (int m = 1; m < cutT.Count; m++)
                {
                    float t0 = cutT[m - 1], t1 = cutT[m], w0 = Mathf.Lerp(wa, wb, t0), w1 = Mathf.Lerp(wa, wb, t1); Vector3 pA = Vector3.Lerp(a, b, t0), pB = Vector3.Lerp(a, b, t1); Vector2 qA = Vector2.Lerp(oa, ob, t0).normalized, qB = Vector2.Lerp(oa, ob, t1).normalized; float uA = (u + len * t0) / WalkTexM, uB = (u + len * t1) / WalkTexM;
                    WalkProfile(pA, qA, w0, walkProfA, cutC[m - 1], cr); WalkProfile(pB, qB, w1, walkProfB, cutC[m], cr); LayWalk(bk, walkProfA, walkProfB, w0, w1, uA, uB);
                    if (Curbs2On && w0 >= CurbOnlyMinM && w1 >= CurbOnlyMinM) Cs2CornerPan(pA, pB, qA, qB, uA, uB, cr);
                    EmitStrip(map, trims, tm, WalkBack(pA, qA, w0, cutC[m - 1], cr), WalkBack(pB, qB, w1, cutC[m], cr), qA, qB, verge);
                }
                u += len;
            }
            cs3NoCutNow = was; WalkStats.cornersStrip++;
        }

        /// <summary>Tools: one free side of a junction as its builder saw it: the ring's points from one arm's corner to the next's
        /// (world), what the corner rule answered (0 none, 1 fanned from P, 2 a strip; why none).</summary>
        public sealed class KrRec { public int node, e0, s0, e1, s1, kind, why; public Vector3[] pts; public bool walk0, walk1; public string note; }
        static readonly System.Text.StringBuilder krNote = new System.Text.StringBuilder();
        /// <summary>Tools: every corner built is told here (null: off).</summary>
        public static System.Action<KrRec> KrTrace;

        static void KrNote(CityMap map, int node, List<FanCorner> ring, int i, Vector3 origin, int kind, int why)
        {
            if (KrTrace == null) return; int nR = ring.Count; if (nR < 3) return; int j = i, guard = 0; var l = new List<Vector3> { ring[i].pos + origin };
            do { j = (j + 1) % nR; l.Add(ring[j].pos + origin); } while ((KerbReturnOn ? !ring[j].mouthNext : ring[j].arc) && guard++ < nR);
            var a = ring[i]; var b = ring[j];
            KrTrace(new KrRec { node = node, e0 = a.edge, s0 = a.side, e1 = b.edge, s1 = b.side, kind = kind, why = why, pts = l.ToArray(), note = KerbReturnOn ? krNote.ToString() : "", walk0 = a.edge >= 0 && WalkSide(map, map.edges[a.edge], a.side), walk1 = b.edge >= 0 && WalkSide(map, map.edges[b.edge], b.side) });
        }
    }
}
