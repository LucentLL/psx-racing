using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  CURB RAMPS (GROUND, 12-26). Every crosswalk ended at a full-height curb. Now the curb goes down to a lip where a crosswalk lands, 5 ft
    //  wide with a flare of 3 ft on both sides, and the concrete climbs from the lip to the walk behind it over up to 5 ft; a corner between two
    //  streets with sidewalks and no crosswalk has one such ramp in the middle of its curve. A brick-red plate lies at its foot.
    //
    //  It is the walk's own cross-section with two of its four points moved (the face's top down, the nose back), so a car's wheel climbs a
    //  slope there, and the face it drives on has only the few triangles of the ramp's four extra sections. How far a section is a ramp is a
    //  number read from where it lies (CrAt), so the two pieces that meet in a joint agree.
    //  PSX_CITY_CURBRAMP=1 (off: the curbs as they were).
    // ======================================================================
    public static partial class CityMeshes
    {
        public static readonly bool CurbRampOn = System.Environment.GetEnvironmentVariable("PSX_CITY_CURBRAMP") != "0";
        const float CrHalfM = 0.75f, CrFlareM = 0.9f, CrDeepM = 1.6f, CrLipM = 0.015f, CrPlateM = 0.6f, CrBesideM = 4.6f, CrThinM = 0.9f;
        public static int CrRamps, CrMids;
        /// <summary>(tools, PSX_CITY_CURBRAMP_TELL=1) every ramp's plate and every crosswalk's two ends of a tile go to the log, for the count.</summary>
        static readonly bool CrTell = System.Environment.GetEnvironmentVariable("PSX_CITY_CURBRAMP_TELL") == "1"; static readonly System.Text.StringBuilder crTold = new System.Text.StringBuilder();
        public static void CrSay(CityMap map, Trims trims, int tx, int tz)
        {
            if (!CrTell || !CurbRampOn) return; var inv = System.Globalization.CultureInfo.InvariantCulture; var sb = new System.Text.StringBuilder(); int n = 0;
            foreach (var cw in CitySignals.Crosswalks(map, trims))
            {
                var e = map.edges[cw.edge]; float m = 0.5f * (cw.sNear + cw.sFar); var at = WsBar(e, m, cw.k, 0f); if (Mathf.FloorToInt(at.x / TileSize) != tx || Mathf.FloorToInt(at.y / TileSize) != tz) continue; n++; LineModel.Extents(e, Mathf.Clamp(m, 0f, e.length), out float eM, out float eP);
                for (int side = -1; side <= 1; side += 2) { float x = side > 0 ? eP : eM; Vector2 a = WsBar(e, m, cw.k, side * x), d = (WsBar(e, m, cw.k, side * (x + 1f)) - a).normalized; sb.Append(string.Format(inv, " {0},{1},{2:0.00},{3:0.00},{4:0.000},{5:0.000},{6:0.0},{7}", cw.edge, side, a.x, a.y, d.x, d.y, PlannedWalkW(map, e, side, Mathf.Clamp(m, 0f, e.length)), PpZoneAt(at) ? 1 : 0)); }
            }
            Debug.Log($"[CurbRamp] tile {tx}_{tz}: {n} crosswalks | plates{crTold} | ends{sb}"); Debug.Log($"[CurbMeet] tile {tx}_{tz}:{crMet}"); crTold.Clear(); crMet.Clear();
        }
        /// <summary>Beside cutT: how much of a ramp each section is (0 the curb, 1 the lip).</summary>
        static readonly List<float> cutR = new List<float>(64);
        /// <summary>A corner's own ramp (no crosswalk lands there), while the corner is laid.</summary>
        static bool crMidOn; static float crMidF = CrFlareM; static Vector2 crMidC, crMidT, crMidN;

        /// <summary>How much of a ramp the curb is at a point of its edge, the way out there being outw (wsLand gathered: WsLandingsNear).</summary>
        static float CrAt(Vector2 p, Vector2 outw)
        {
            float r = 0f;
            foreach (var c in wsLand) if (CrOn(c, p, outw, out float al)) { float k = CrSlant(outw, c), q = 1f - (Mathf.Abs(al) - Mathf.Min(CrHalfM, c.half) * k) / (CrFlareM * k); r = Mathf.Max(r, q > 0.94f ? 1f : q); }
            if (crMidOn) { var d = p - crMidC; if (Mathf.Abs(Vector2.Dot(d, crMidN)) < 2.5f && Vector2.Dot(outw, crMidN) > 0.5f) r = Mathf.Max(r, 1f - (Mathf.Abs(Vector2.Dot(d, crMidT)) - CrHalfM) / crMidF); }
            return Mathf.Clamp01(r);
        }
        /// <summary>A crosswalk may meet its curb at a slant; under this share (75 degrees off) the curb runs along it.</summary>
        const float CrGraze = 0.25f;
        /// <summary>Where it meets the curb at more than 60 degrees off, the ramp is measured shorter across the crosswalk's line, so it does not get longer along the curb than there.</summary>
        static float CrSlant(Vector2 outw, in WsLandRec c) => Mathf.Clamp(2f * Vector2.Dot(outw, c.d), 0.1f, 1f);
        /// <summary>Does this step of a crosswalk's line reach the curb at this point, and how far beside its middle? Not where the curb runs along the crosswalk.</summary>
        static bool CrOn(in WsLandRec c, Vector2 p, Vector2 outw, out float al)
        {
            var d = p - c.a; al = d.x * c.d.y - d.y * c.d.x; float along = Vector2.Dot(d, c.d); return along > -0.05f && along < c.len + 0.05f && Vector2.Dot(outw, c.d) > CrGraze;
        }

        /// <summary>(tools) every crosswalk's line that crosses this piece of curb: where, how slanted, how wide the walk is, how much of its height the curb has, how much of a ramp comes of it.</summary>
        static readonly System.Text.StringBuilder crMet = new System.Text.StringBuilder();
        static void CrMeet(CityMap map, Trims trims, Vector2 a, Vector2 b, Vector2 oA, Vector2 oB, float wA, float wB, float len)
        {
            WsLandingsNear(map, trims, 0.5f * (a + b), 0.5f * len + 4f); var ab = b - a;
            foreach (var c in wsLand)
            {
                float den = Cross2(c.d, ab); if (Mathf.Abs(den) < 1e-6f) continue; float s = Cross2(a - c.a, ab) / den, t = Cross2(a - c.a, c.d) / den; if (t < 0f || t > 1f || s < 0f || s > c.len) continue;
                var p = a + ab * t; var ow = Vector2.Lerp(oA, oB, t).normalized; if (Vector2.Dot(ow, c.d) < 0.05f) continue; int j = 1; while (j < cutT.Count - 1 && cutT[j] < t) j++; float cc = cutT.Count > 1 ? Mathf.Lerp(cutC[j - 1], cutC[j], Mathf.InverseLerp(cutT[j - 1], cutT[j], t)) : 1f;
                crMet.Append(string.Format(System.Globalization.CultureInfo.InvariantCulture, " {0:0.0},{1:0.0},{2:0.00},{3:0.00},{4:0.00},{5:0.00}", p.x, p.y, Vector2.Dot(ow, c.d), Mathf.Lerp(wA, wB, t), cc, CrAt(p, ow)));
            }
        }

        /// <summary>The sections a ramp needs on a piece of curb go into the cut lists (cutT, cutC, cutA), and cutR is filled beside them. False: no ramp here.</summary>
        static bool CrSplit(CityMap map, Trims trims, Vector3 o, Vector3 eA, Vector3 eB, Vector2 outA, Vector2 outB, float wA, float wB, float len)
        {
            cutR.Clear(); if (!CurbRampOn || len < 1e-3f) return false; var a = new Vector2(eA.x + o.x, eA.z + o.z); var b = new Vector2(eB.x + o.x, eB.z + o.z); if (!CityParts.Here(0.5f * (a + b))) return false; if (CrTell) CrMeet(map, trims, a, b, outA, outB, wA, wB, len); if (Mathf.Max(wA, wB) < WalkMinM) return false;
            WsLandingsNear(map, trims, 0.5f * (a + b), 0.5f * len + 4f); if (wsLand.Count == 0 && !crMidOn) return false;
            void Put(float t)
            {
                if (t <= 0.002f || t >= 0.998f) return; int j = 1; while (j < cutT.Count && cutT[j] < t) j++; if (j >= cutT.Count || t - cutT[j - 1] < 0.002f || cutT[j] - t < 0.002f) return;
                float f = (t - cutT[j - 1]) / (cutT[j] - cutT[j - 1]); float c = Mathf.Lerp(cutC[j - 1], cutC[j], f), ca = Mathf.Lerp(cutA[j - 1], cutA[j], f); cutT.Insert(j, t); cutC.Insert(j, c); cutA.Insert(j, ca);
            }
            // (how far beside the ramp's middle a point of the piece lies goes evenly along it: its four sections solved)
            var oa = outA; var ob = outB; var om = (oa + ob).normalized;
            void Four(float la, float lb, float hw, WsLandRec? of)
            {
                float dl = lb - la; if (Mathf.Abs(dl) < 1e-3f) return;
                float k = of == null ? 1f : CrSlant(om, of.Value); for (int q = 0; q < 4; q++) { float v = ((q & 1) == 0 ? hw : hw + (of == null ? crMidF : CrFlareM)) * k; if (q > 1) v = -v; float t = (v - la) / dl; if (of != null) { float along = Vector2.Dot(Vector2.LerpUnclamped(a, b, t) - of.Value.a, of.Value.d); if (along < -0.05f || along > of.Value.len + 0.05f) continue; } Put(t); }
            }
            foreach (var c in wsLand) { if (Vector2.Dot(om, c.d) <= CrGraze) continue; CrOn(c, a, oa, out float la); CrOn(c, b, ob, out float lb); Four(la, lb, Mathf.Min(CrHalfM, c.half), c); }
            if (crMidOn) Four(Vector2.Dot(a - crMidC, crMidT), Vector2.Dot(b - crMidC, crMidT), CrHalfM, null);
            // (12-28) where the walk gets too narrow the ramp fades out with it: a piece with one narrow end had none at all, and the ramp beside it broke off
            if (Mathf.Min(wA, wB) < WalkMinM) { Put(Mathf.InverseLerp(wA, wB, WalkMinM)); Put(Mathf.InverseLerp(wA, wB, CrThinM)); }
            bool any = false;
            for (int j = 0; j < cutT.Count; j++) { float t = cutT[j], r = CrAt(Vector2.Lerp(a, b, t), Vector2.Lerp(oa, ob, t).normalized) * Mathf.InverseLerp(0.5f, 0.9f, cutC[j]) * Mathf.InverseLerp(CrThinM, WalkMinM, Mathf.Lerp(wA, wB, t)); cutR.Add(r); any |= r > 0f; }
            if (CrTell && any) for (int j = 1; j < cutT.Count; j++) if ((cutT[j] - cutT[j - 1]) * len < 0.15f && Mathf.Abs(cutR[j] - cutR[j - 1]) > 0.35f) CrTellJump(Vector2.Lerp(a, b, cutT[j - 1]), Vector2.Lerp(oa, ob, cutT[j - 1]).normalized, Vector2.Lerp(a, b, cutT[j]), Vector2.Lerp(oa, ob, cutT[j]).normalized, cutR[j - 1], cutR[j], cutC[j - 1], cutC[j]);
            if (!any) cutR.Clear(); return any;
        }

        /// <summary>(tools) a ramp that breaks off within a hand's breadth: which crosswalk's line gave it, and why not the next section.</summary>
        static void CrTellJump(Vector2 p, Vector2 op, Vector2 q, Vector2 oq, float rp, float rq, float cp, float cq)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture; crMet.Append(string.Format(inv, "\n   BREAK {0:0.00},{1:0.00} {2:0.00}/{3:0.00} -> {4:0.00},{5:0.00} {6:0.00}/{7:0.00} own {8}", p.x, p.y, rp, cp, q.x, q.y, rq, cq, crMidOn ? 1 : 0));
            foreach (var c in wsLand) { bool on0 = CrOn(c, p, op, out float a0), on1 = CrOn(c, q, oq, out float a1); if (on0 != on1 && Mathf.Min(Mathf.Abs(a0), Mathf.Abs(a1)) < 2f) crMet.Append(string.Format(inv, " | line at {0:0.00},{1:0.00} way {2:0.00},{3:0.00} long {4:0.00}: {5} {6:0.00} along {7:0.00} way out {8:0.00} -> {9} {10:0.00} along {11:0.00} way out {12:0.00}", c.a.x, c.a.y, c.d.x, c.d.y, c.len, on0, a0, Vector2.Dot(p - c.a, c.d), Vector2.Dot(op, c.d), on1, a1, Vector2.Dot(q - c.a, c.d), Vector2.Dot(oq, c.d))); }
        }

        static Vector2 crLastP, crLastQ; static float crLastR;
        /// <summary>(tools) does this piece of curb begin with as much of a ramp as the last one ended with?</summary>
        static void CrTellJoin(Vector3 a, Vector3 b, Vector2 oa, Vector2 ob, float r0, float r1, float w, Vector3 o)
        {
            if (!CrTell) return; var p = new Vector2(a.x + o.x, a.z + o.z); if (crMidOn && (p - crMidC).magnitude < 14f) crMet.Append(string.Format(System.Globalization.CultureInfo.InvariantCulture, "\n     piece {0:0.00},{1:0.00} -> {2:0.00},{3:0.00} walk {4:0.00} share {5:0.00} {6:0.00}", p.x, p.y, b.x + o.x, b.z + o.z, w, r0, r1)); if ((p - crLastP).magnitude < 0.06f && Mathf.Abs(r0 - crLastR) > 0.35f) { crMet.Append(string.Format(System.Globalization.CultureInfo.InvariantCulture, " (width {0:0.00}, own ramp at {1:0.00},{2:0.00})", w, crMidC.x, crMidC.y)); CrTellJump(crLastP, crLastQ, p, oa, crLastR, r0, 1f, 1f); }
            crLastP = new Vector2(b.x + o.x, b.z + o.z); crLastQ = ob; crLastR = r1;
        }

        /// <summary>A walk's section as a ramp by the share r: the face's top goes down to the lip, the nose back to the ramp's head; the back stays.</summary>
        static void CrProfile(Vector3 e, Vector2 outw, float w, Vector3[] p, float r)
        {
            if (r <= 0f || w <= 0f) return; float deep = Mathf.Min(CrDeepM, w - 0.35f), nose = Flat(p[2] - e); if (deep <= nose + 0.05f) return; var o3 = new Vector3(outw.x, 0f, outw.y);
            var head = e + o3 * deep; head.y = Mathf.Lerp(p[2].y, p[3].y, (deep - nose) / Mathf.Max(0.05f, w - nose)); var lip = p[1]; lip.y = Mathf.Min(p[1].y, e.y + CrLipM); p[1] = Vector3.Lerp(p[1], lip, r); p[2] = Vector3.Lerp(p[2], head, r);
        }

        /// <summary>The same in a corner paved to its inner point P: the head lies on the slab's own line from the nose to P. (12-28: straight behind the curb it lay past P round a wide curve, or beside
        /// the slab's faces round a slanting one, and ramp and slab went through each other: open steps of 2 to 5 in at nine of the ten crossings.)</summary>
        static void CrFanProfile(Vector3 e, Vector2 outw, Vector3 P, Vector3[] p, float r)
        {
            if (r <= 0f) return; var d = P - p[2]; float l = Flat(d), away = d.x * outw.x + d.z * outw.y, deep = CrDeepM - Flat(p[2] - e); if (l < 0.1f) return;
            float f = Mathf.Min(0.9f, Mathf.Min(deep / Mathf.Max(0.05f, away), 1.6f * deep / l)); var lip = p[1]; lip.y = Mathf.Min(p[1].y, e.y + CrLipM); p[1] = Vector3.Lerp(p[1], lip, r); p[2] = Vector3.Lerp(p[2], Vector3.Lerp(p[2], P, f), r);
        }
        /// <summary>The first and the last section of the corner laid last (the face's top, the head) and how much of a ramp each is: the slab's end pieces join there (CrFanEnd).</summary>
        static readonly Vector3[] crEndTop = new Vector3[2], crEndHead = new Vector3[2]; static readonly float[] crEndR = new float[2];
        /// <summary>The slab between a corner's end section and the street's own walk where the ramp lies across that joint: to the walk's own ramp head there, and the ramp's strip between the two heads.</summary>
        static void CrFanEnd(int z, Vector3 pos, Vector2 n, float w, float cr, Vector3 P, Vector3 B, Bucket slab, Bucket bk, float texM, Vector3 o)
        {
            Vector2 UV(Vector3 p, float m) => new Vector2((p.x + o.x) / m, (p.z + o.z) / m); WalkProfile(pos, n, w, crA, 1f, cr); CrProfile(pos, n, w, crA, crEndR[z]);
            UpTri(slab, P, B, crA[2], UV(P, texM), UV(B, texM), UV(crA[2], texM)); UpTri(slab, P, crA[2], crEndHead[z], UV(P, texM), UV(crA[2], texM), UV(crEndHead[z], texM));
            UpTri(bk, crEndTop[z], crA[2], crEndHead[z], UV(crEndTop[z], WalkTexM), UV(crA[2], WalkTexM), UV(crEndHead[z], WalkTexM));
        }
        static readonly Vector3[] crA = new Vector3[4], crB = new Vector3[4];
        /// <summary>The drawn curb over a ramp's flare (it runs down with it), and the plate at the ramp's foot. ra, rb: the shares at the two ends; sr: the rolled share.</summary>
        static void CrDress(Vector3 eA, Vector3 eB, Vector2 oA, Vector2 oB, float wA, float wB, Vector3[] pa, Vector3[] pb, float ca, float cb, float ra, float rb, float sr, float uA, float uB, Vector3 o)
        {
            if (sr < 0.5f && (ra < 0.999f || rb < 0.999f)) { float was = cs2FaceR; cs2FaceR = sr; WalkProfile(eA, oA, wA, crA, ca * (1f - ra), sr); WalkProfile(eB, oB, wB, crB, cb * (1f - rb), sr); Cs2RenderFace(crA, crB, uA, uB); cs2FaceR = was; }
            if (ra < 0.999f || rb < 0.999f) return; CrRamps++;
            Vector3 At(Vector3[] p, float x) { float n0 = Flat(p[1] - p[0]), n1 = Flat(p[2] - p[0]); var q = Vector3.Lerp(p[1], p[2], (x - n0) / Mathf.Max(0.05f, n1 - n0)); q.y += 0.006f; return q; }
            if (CrTell) crTold.Append(string.Format(System.Globalization.CultureInfo.InvariantCulture, " {0:0.00},{1:0.00}", 0.5f * (eA.x + eB.x) + o.x, 0.5f * (eA.z + eB.z) + o.z));
            float x0 = Flat(pa[1] - pa[0]) + 0.05f; var bk = PaverBucket; bool nc = Bucket.NoCollide; Bucket.NoCollide = true; Vector2 U(Vector3 p) => new Vector2((p.x + o.x) / PaverTexM, (p.z + o.z) / PaverTexM);
            Vector3 a0 = At(pa, x0), a1 = At(pa, x0 + CrPlateM), b1 = At(pb, x0 + CrPlateM), b0 = At(pb, x0); bk.Up(a0, a1, b1, b0, U(a0), U(a1), U(b1), U(b0)); Bucket.NoCollide = nc;
        }

        const float CrStraightDeg = 40f;
        /// <summary>A corner's side (pos in tile space, the way out at each point): its own ramp in the bend where both its streets have a sidewalk and no crosswalk lands on it.</summary>
        static void CrCorner(CityMap map, Trims trims, List<Vector3> pos, List<Vector2> outw, float w0, float w1, Vector3 o)
        {
            crMidOn = false; if (!CurbRampOn || pos.Count < 2 || w0 < WalkMinM || w1 < WalkMinM || !CityParts.Here(new Vector2(pos[0].x + o.x, pos[0].z + o.z))) return; float all = 0f; for (int q = 1; q < pos.Count; q++) all += Flat(pos[q] - pos[q - 1]); if (all < 3f) return;
            var m = 0.5f * (pos[0] + pos[pos.Count - 1]); WsLandingsNear(map, trims, new Vector2(m.x + o.x, m.z + o.z), all + 4f); float at = 0f; bool got = false; Vector2 c = default, t = default, n = default; bool have = false;
            for (int q = 1; q < pos.Count && !got; q++)
            {
                float l = Flat(pos[q] - pos[q - 1]); if (l < 1e-3f) continue; int k = Mathf.Max(1, Mathf.CeilToInt(l / 0.3f));
                for (int j = 0; j <= k && !got; j++) { float f = (float)j / k; var p = Vector3.Lerp(pos[q - 1], pos[q], f); got = CrAt(new Vector2(p.x + o.x, p.z + o.z), Vector2.Lerp(outw[q - 1], outw[q], f).normalized) > 0.9f; }
                if (!have && at + l >= 0.5f * all) { float f = (0.5f * all - at) / l; var p = Vector3.Lerp(pos[q - 1], pos[q], f); c = new Vector2(p.x + o.x, p.z + o.z); n = Vector2.Lerp(outw[q - 1], outw[q], f).normalized; t = new Vector2(-n.y, n.x); have = true; }
                at += l;
            }
            // (12-28) in the bend, not in the middle of the side: half the turn on either hand (Tryon x Catherine: the side runs some 45 ft along Tryon before it bends, and the ramp stood on the straight)
            float all2 = 0f;
            if (have && !got)
            {
                float now = 0f; for (int q = 1; q < pos.Count; q++) all2 += Vector2.Angle(outw[q - 1], outw[q]);
                if (all2 >= CrStraightDeg) for (int q = 1; q < pos.Count; q++)
                    {
                        float turn = Vector2.Angle(outw[q - 1], outw[q]); if (now + turn < 0.5f * all2) { now += turn; continue; } float f = (0.5f * all2 - now) / Mathf.Max(1e-3f, turn); var p = Vector3.Lerp(pos[q - 1], pos[q], f);
                        c = new Vector2(p.x + o.x, p.z + o.z); n = Vector2.Lerp(outw[q - 1], outw[q], f).normalized; t = new Vector2(-n.y, n.x); break;
                    }
            }
            // (12-28) a crosswalk that lands on the arm just beside the curve serves this corner too: the curb looked at straight on past both ends (Tryon x Trade had a third ramp between two)
            for (int z = 0; z < 2 && !got; z++)
            {
                int i0 = z == 0 ? 0 : pos.Count - 1, i1 = z == 0 ? 1 : pos.Count - 2; var on = pos[i0] - pos[i1]; var dir = new Vector2(on.x, on.z); if (dir.sqrMagnitude < 1e-6f) continue; dir.Normalize(); var ow = outw[i0].normalized;
                dir = (dir - ow * Vector2.Dot(dir, ow)); if (dir.sqrMagnitude < 1e-6f) continue; dir.Normalize(); var e0 = new Vector2(pos[i0].x + o.x, pos[i0].z + o.z);
                for (float x = 0.3f; x <= CrBesideM && !got; x += 0.3f) got = CrAt(e0 + dir * x, ow) > 0.9f;
            }
            if (got || !have || all2 < CrStraightDeg) return;   // (12-28) the straight curb across from a side street has a ramp only where a crosswalk lands (South Tryon x South College, x Winona, North Tryon x 10th: a ramp to nowhere, none on the photo)
            crMidC = c; crMidT = t; crMidN = n; crMidOn = true; CrMids++;
            float Way(Vector3 p) => Mathf.Abs(Vector2.Dot(new Vector2(p.x + o.x, p.z + o.z) - c, t)); crMidF = Mathf.Clamp(Mathf.Min(Way(pos[0]), Way(pos[pos.Count - 1])) - CrHalfM - 0.02f, 0.3f, CrFlareM);   // (its flares end inside the curve: the street's walk knows nothing of them)
        }
        static readonly List<Vector3> crPos = new List<Vector3>(24); static readonly List<Vector2> crOut = new List<Vector2>(24);
        /// <summary>The curb and the slab of a corner paved to its point P (EmitCornerWalkCore, kind 1) with its ramps: the same faces, cut at a ramp's sections.</summary>
        static bool CrFan(CityMap map, Trims trims, List<FanCorner> ring, in CornerWalk cw, float cr, Vector3 P, Bucket slab, float texM, Bucket bk, Vector3 o)
        {
            int nR = ring.Count; crEndR[0] = crEndR[1] = 0f; crPos.Clear(); crOut.Clear(); for (int j = cw.g0; ; j = (j + 1) % nR) { crPos.Add(ring[j].pos); crOut.Add(GroupOut(ring, cw, j)); if (j == cw.g1) break; }
            CrCorner(map, trims, crPos, crOut, cw.w0, cw.w1, o); float w = Mathf.Min(cw.w0, cw.w1), u = 0f, faceWas = cs2FaceR; Vector2 UV(Vector3 p) => new Vector2((p.x + o.x) / texM, (p.z + o.z) / texM);
            for (int q = 1; q < crPos.Count; q++)
            {
                var a = crPos[q - 1]; var b = crPos[q]; var oa = crOut[q - 1]; var ob = crOut[q]; float len = Flat(b - a); cutT.Clear(); cutC.Clear(); cutA.Clear(); for (int k = 0; k < 2; k++) { cutT.Add(k); cutC.Add(1f); cutA.Add(1f); }
                bool ramp = CrSplit(map, trims, o, a, b, oa, ob, w, w, len);
                for (int m = 1; m < cutT.Count; m++)
                {
                    float t0 = cutT[m - 1], t1 = cutT[m], r0 = ramp ? cutR[m - 1] : 0f, r1 = ramp ? cutR[m] : 0f, uA = (u + len * t0) / WalkTexM, uB = (u + len * t1) / WalkTexM; Vector3 pA = Vector3.Lerp(a, b, t0), pB = Vector3.Lerp(a, b, t1); Vector2 qA = Vector2.Lerp(oa, ob, t0).normalized, qB = Vector2.Lerp(oa, ob, t1).normalized;
                    WalkProfile(pA, qA, w, walkProfA, 1f, cr); WalkProfile(pB, qB, w, walkProfB, 1f, cr); bool rp = r0 > 0f || r1 > 0f; if (rp) { CrFanProfile(pA, qA, P, walkProfA, r0); CrFanProfile(pB, qB, P, walkProfB, r1); }
                    CrTellJoin(pA, pB, qA, qB, r0, r1, w, o);
                    if (q == 1 && m == 1) { crEndTop[0] = walkProfA[1]; crEndHead[0] = walkProfA[2]; crEndR[0] = r0; } if (q == crPos.Count - 1 && m == cutT.Count - 1) { crEndTop[1] = walkProfB[1]; crEndHead[1] = walkProfB[2]; crEndR[1] = r1; }
                    for (int k = 0; k < 2; k++) { bk.Up(walkProfA[k], walkProfA[k + 1], walkProfB[k + 1], walkProfB[k], new Vector2(uA, walkBandV[k]), new Vector2(uA, walkBandV[k + 1]), new Vector2(uB, walkBandV[k + 1]), new Vector2(uB, walkBandV[k])); LogWalkQuad(" curb band" + k, walkProfA[k], walkProfA[k + 1], walkProfB[k + 1], walkProfB[k]); }
                    if (rp) CrDress(pA, pB, qA, qB, w, w, walkProfA, walkProfB, 1f, 1f, r0, r1, cr, uA, uB, o); else if (Curbs2On) Cs2RenderFace(walkProfA, walkProfB, uA, uB);
                    UpTri(slab, P, walkProfA[2], walkProfB[2], UV(P), UV(walkProfA[2]), UV(walkProfB[2]));
                }
                if (Curbs2On) Cs2CornerPan(a, b, oa, ob, u / WalkTexM, (u + len) / WalkTexM, cr);
                u += len;
            }
            cs2FaceR = faceWas; crMidOn = false; return true;
        }
    }
}
