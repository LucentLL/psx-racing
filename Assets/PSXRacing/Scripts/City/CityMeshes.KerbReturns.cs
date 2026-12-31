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
        public static bool KerbReturnOn = System.Environment.GetEnvironmentVariable("PSX_CITY_KERBRETURN") != "0";
        public static int KrCorners, KrNarrowed, KrOpens;
        /// <summary>(tools) PSX_CITY_KR_TELL=node,node: what every free side of these junctions was cut by, point by point, into the log.</summary>
        static readonly HashSet<int> KrTell = KrTellOf(); static HashSet<int> KrTellOf() { var h = new HashSet<int>(); foreach (var t in (System.Environment.GetEnvironmentVariable("PSX_CITY_KR_TELL") ?? "").Split(',')) if (int.TryParse(t, out int v)) h.Add(v); return h; }
        const float KrCutProbeM = 1.0f, KrStepM = 2.5f;

        /// <summary>The corner the old rule answered <paramref name="kind"/> for: kept where it was right, else a strip with its own width at
        /// every ring point (CornerWalk.wj).</summary>
        static int KrCorner(CityMap map, Trims trims, int node, List<FanCorner> ring, int i, Vector3 origin, int kind, ref CornerWalk cw)
        {
            int why = noneWhyNow, nR = ring.Count; bool tell = KrTell.Contains(node), dbg = KrTrace != null || CrTell || tell; if (dbg) krNote.Clear(); if (nR < 3 || ring[i].arc) return kind;
            if (kind == 0 && why == 9) return 0;   // (a median's side: CityMeshes.MedianSolid.cs)
            // the whole free side: from the arm's corner after a mouth to the next arm's before one (a point the edge was carried out to
            // round a bend is on the way, not an end: the old rule stopped there and gave the side up)
            int g0 = i, g1 = i, guard = 0; while (!ring[(g0 + nR - 1) % nR].mouthNext && guard++ < nR) g0 = (g0 + nR - 1) % nR; guard = 0; while (!ring[g1].mouthNext && guard++ < nR) g1 = (g1 + 1) % nR;
            bool bulb = trims.bulb != null && trims.bulb[node]; var k0 = ring[g0]; var k1 = ring[g1]; if (k0.arc || k1.arc || k0.mouthNext || !k1.mouthNext || g0 == g1 || k0.edge < 0 || k1.edge < 0 || (k0.edge == k1.edge && !bulb)) return kind;
            int cnt = (g1 - g0 + nR) % nR;
            // what each arm's own walk builder brings to its row (the walk plan's width there: a walk, the kerb alone, or nothing)
            var e0 = map.edges[k0.edge]; var e1 = map.edges[k1.edge]; float want0 = KrArmW(map, trims, e0, k0), want1 = KrArmW(map, trims, e1, k1); bool b0 = want0 > 0f, b1 = want1 > 0f;
            if (dbg) krNote.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, "want {0:0.00} {1:0.00} why {2};", want0, want1, why);
            if (!b0 && !b1) return 0;
            WsArm(map, trims, e0, k0, want0, out float st0, out float wk0); WsArm(map, trims, e1, k1, want1, out float st1, out float wk1); bool strip = st0 > 0f || st1 > 0f;   // (12-26) a planting strip runs round the corner: no slab to its point
            if (kind == 1 && !strip && want0 >= WalkMinM && want1 >= WalkMinM && !KrApronOn(map, ring, cw, g0, cnt, origin) && (!CurbRampOn || KrPointDeep(ring, cw, g0, cnt, origin))) return 1;   // (a corner paved to its point, no drive in it: as it is)
            for (int q = 0; q < cnt; q++) if (ChordRailed(map, trims, node, ring[(g0 + q) % nR], ring[(g0 + q + 1) % nR], origin)) return kind;
            // the side in steps of KrStepM: what stands at the edge, or a street without a kerb, ends the kerb there and not half a side away
            int og0 = g0, og1 = g1; var sub = new List<FanCorner>(cnt * 3 + 1); var cut = new List<bool>(cnt * 3 + 1);
            for (int q = 0; q <= cnt; q++)
            {
                var a = ring[(g0 + q) % nR]; sub.Add(a); cut.Add(false); if (q == cnt) break; var b = ring[(g0 + q + 1) % nR]; float L = new Vector2(b.pos.x - a.pos.x, b.pos.z - a.pos.z).magnitude; int n = Mathf.Clamp(Mathf.CeilToInt(L / (LandPadOn && LpAt(map, new Vector2(0.5f * (a.pos.x + b.pos.x) + origin.x, 0.5f * (a.pos.z + b.pos.z) + origin.z), Vector2.zero, 0.5f * L) ? LpStepM : KrStepM)), 1, 60);
                for (int m = 1; m < n; m++) { var x = a; float t = (float)m / n; x.pos = Vector3.Lerp(a.pos, b.pos, t); x.yArm = Mathf.Lerp(a.yArm, b.yArm, t); x.arc = x.extra = true; x.mouthNext = false; sub.Add(x); cut.Add(true); }
            }
            ring = sub; nR = sub.Count; cnt = nR - 1; g0 = 0; g1 = cnt;
            var c2 = new CornerWalk { g0 = g0, g1 = g1, n0 = ArmOut(map, trims, k0, origin), n1 = ArmOut(map, trims, k1, origin) };
            float midA = b0 ? want0 : CurbOnlyW, midB = b1 ? want1 : CurbOnlyW; var slip8 = SpSlipAt(trims, node); var at = new float[cnt + 1];
            for (int q = 1; q <= cnt; q++) { var a = ring[(g0 + q - 1) % nR].pos; var b = ring[(g0 + q) % nR].pos; at[q] = at[q - 1] + new Vector2(b.x - a.x, b.z - a.z).magnitude; }
            if (at[cnt] < 0.5f) return kind;
            var w = new float[cnt + 1]; bool any = false, narrowed = false;
            bool inside = WsInside(map, trims, node, ring, c2, origin, at, st0, wk0, st1, wk1, out var inS, out var inK); strip |= inside;   // (12-26) a street that lies inside the junction has its own strip
            for (int q = 0; q <= cnt; q++)
            {
                var kq = ring[(g0 + q) % nR]; var o = GroupOut(ring, c2, (g0 + q) % nR); var p = new Vector2(kq.pos.x + origin.x, kq.pos.z + origin.z); float want = q == 0 ? want0 : q == cnt ? want1 : Mathf.Lerp(midA, midB, LineModel.Smooth(at[q] / at[cnt])); if (slip8 != null && q > 0 && q < cnt) want = SpInsideWalkW(map, slip8, p, want); if (inside && q > 0 && q < cnt) want = inS[q] + inK[q]; if (want <= 0f) continue; if (LandPadOn && want < WalkMinM && LpAt(map, p, o)) want = LpWideM;   // (MEDIANS 145, CityMeshes.LandingPads.cs)
                if (Outline145On && OlMouth(node, p)) { narrowed = true; if (dbg) krNote.Append($" {q}mouth"); continue; }
                if (MsStripAt(p + o * 0.35f, kq.pos.y)) { narrowed = true; if (dbg) krNote.Append($" {q}med"); continue; }   // (the median pass paves it or stands there)
                if (OnPavement(map, trims, p + o * 0.3f, kq.pos.y, k0.edge, k1.edge, fans: false)) { narrowed = true; if (dbg) krNote.Append($" {q}pav"); continue; }
                float cl = WalkClear(map, trims, p, o, kq.pos.y + CurbH, want); if (cl < want - 0.05f) narrowed = true; w[q] = cl >= CurbOnlyMinM ? cl : 0f; if (dbg) krNote.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " {0}:{1:0.00}/{2:0.00}", q, cl, want); if (tell && cl < want - 0.05f) krNote.Append($"[{(clearRunBlockEdge >= 0 ? "e" + clearRunBlockEdge : "fan " + clearRunBlockFan)}]");
            }
            // between the points: another road's pavement under the strip narrows both its ends, down to nothing where it lies at the kerb
            for (int q = 0; q < cnt; q++)
            {
                if (w[q] <= 0f && w[q + 1] <= 0f) continue; var ka = ring[(g0 + q) % nR]; var kb = ring[(g0 + q + 1) % nR]; var oa = GroupOut(ring, c2, (g0 + q) % nR); var ob = GroupOut(ring, c2, (g0 + q + 1) % nR); int n = Mathf.Clamp(Mathf.CeilToInt((at[q + 1] - at[q]) / 1.5f), 1, 24);
                for (int m = 1; m < n; m++)
                {
                    float t = (float)m / n; var pq = Vector3.Lerp(ka.pos, kb.pos, t); var oq = Vector2.Lerp(oa, ob, t).normalized; var p = new Vector2(pq.x + origin.x, pq.z + origin.z); if (Outline145On && OlMouth(node, p)) { w[q] = w[q + 1] = 0f; narrowed = true; break; }
                    if (OnPavement(map, trims, p + oq * 0.3f, pq.y, k0.edge, k1.edge, fans: false)) { w[q] = w[q + 1] = 0f; narrowed = true; if (dbg) krNote.Append($" {q}-pav"); break; }
                    float now = Mathf.Lerp(w[q], w[q + 1], t); if (now < CurbOnlyMinM) continue; float cl = WalkClear(map, trims, p, oq, pq.y + CurbH, now); if (cl >= now - 0.05f) continue; narrowed = true;
                    if (cl < CurbOnlyMinM) { w[q] = w[q + 1] = 0f; break; } w[q] = Mathf.Min(w[q], Mathf.Max(CurbOnlyW, cl)); w[q + 1] = Mathf.Min(w[q + 1], Mathf.Max(CurbOnlyW, cl));
                }
            }
            // no kerb stands in a lane the pavement was not carried under
            for (int q = 0; q < cnt; q++) if ((w[q] > 0f || w[q + 1] > 0f) && !SpPatchNode(trims, node) && CurbInLanes(map, trims, node, ring, (g0 + q) % nR, (g0 + q + 1) % nR, origin)) { w[q] = w[q + 1] = 0f; narrowed = true; if (dbg) krNote.Append($" {q}lane{krLane}"); }
            // THE BACK OF THE STRIP NEVER TURNS ON ITSELF. The two arms' ends stay as wide as the arms' own walks (narrowed there they left a notch
            // in the walk at every row); between them a back point that would step back is carried on along the kerb, so a tight return's back
            // gathers into a point as a poured corner does
            var o2 = new Vector2[cnt + 1]; var pp = new Vector2[cnt + 1]; var bb = new Vector2[cnt + 1];
            for (int q = 0; q <= cnt; q++) { int g = (g0 + q) % nR; o2[q] = GroupOut(ring, c2, g); pp[q] = new Vector2(ring[g].pos.x, ring[g].pos.z); bb[q] = pp[q] + o2[q] * w[q]; }
            for (int pass = 0; pass < 40; pass++)
            {
                bool ok = true;
                for (int q = 0; q < cnt; q++)
                {
                    if (w[q] <= 0f || w[q + 1] <= 0f) continue; var ch = pp[q + 1] - pp[q]; float cl = ch.magnitude; if (cl < 1e-2f) continue; ch /= cl; float want = 0.05f * cl, have = Vector2.Dot(bb[q + 1] - bb[q], ch); if (have >= want - 1e-4f) continue; ok = false;
                    bool fwd = q + 1 < cnt && (q == 0 || at[q] < 0.5f * at[cnt]); if (fwd) bb[q + 1] += ch * (want - have); else if (q > 0) bb[q] -= ch * (want - have);
                }
                if (ok) break;
            }
            // (GROUND 12-28) round a curve tighter than the walk is wide the first half's backs are carried on and the second half's brought back, and the one point between them was pushed both ways
            // until it lay at the curb: a notch 11 ft deep in the middle of the corner (Tryon x Trade, Tryon x Bland). Its back lies between its neighbours' backs.
            if (CurbRampOn) for (int q = 1; q < cnt; q++) if (w[q] > 0f && w[q - 1] > 0f && w[q + 1] > 0f)
                    {
                        var m = 0.5f * (bb[q - 1] + bb[q + 1]) - pp[q]; float got = Vector2.Dot(bb[q] - pp[q], o2[q]), d = m.magnitude; if (got < 0.6f * w[q] && w[q] >= 0.6f * Mathf.Min(w[q - 1], w[q + 1]) && d <= 1.4f * w[q] && Vector2.Dot(m, o2[q]) > 0.6f * d) bb[q] = pp[q] + m;
                    }
            for (int q = 1; q < cnt; q++)
            {
                if (w[q] <= 0f) continue; var v = bb[q] - pp[q]; float d = v.magnitude; if (d < CurbOnlyMinM || Vector2.Dot(v, o2[q]) <= 0.2f * d) { w[q] = Mathf.Min(w[q], CurbOnlyW); continue; }
                o2[q] = v / d; w[q] = Mathf.Min(d, w[q] * 1.4f);
            }
            // (MEDIANS-1222) a scrap of kerb left between two cuts, joined to neither arm's own walk and under 6 m long, is no kerb: it stood alone in the asphalt beside a median's nose (n11023)
            if (MouthPlanOn && MedianSolidOn) for (int q = 1; q < cnt; q++)
                {
                    if (w[q] <= 0f) continue; int r = q; while (r < cnt && w[r] > 0f) r++; if (r < cnt && w[q - 1] <= 0f && at[r - 1] - at[q] < 6f) for (int m = q; m < r; m++) w[m] = 0f; q = r;
                }
            // the steps that say nothing (straight on, the same width) go again
            int cntAll = cnt;
            {
                var kr = new List<FanCorner>(nR); var kw = new List<float>(nR); var ko = new List<Vector2>(nR); var kf = strip ? new List<float>(nR) { 0f } : null; var kS = new List<float>(); var kK = new List<float>(); if (inside) { kS.Add(inS[0]); kK.Add(inK[0]); } int last = 0; kr.Add(ring[0]); kw.Add(w[0]); ko.Add(o2[0]);
                for (int q = 1; q <= cnt; q++)
                {
                    bool drop = q < cnt && cut[q];
                    for (int m = last + 1; m <= q && drop; m++) { float t = (at[m] - at[last]) / Mathf.Max(1e-3f, at[q + 1] - at[last]); drop = cut[m] && Mathf.Abs(Mathf.Lerp(w[last], w[q + 1], t) - w[m]) < 0.02f && (w[m] > 0f) == (w[last] > 0f) && (w[m] > 0f) == (w[q + 1] > 0f) && Vector2.Dot(Vector2.Lerp(o2[last], o2[q + 1], t).normalized, o2[m]) > 0.9995f && (!inside || Mathf.Abs(Mathf.Lerp(inS[last], inS[q + 1], t) - inS[m]) < 0.03f); }
                    if (drop) continue; if (inside) { kS.Add(inS[q]); kK.Add(inK[q]); } kr.Add(ring[q]); kw.Add(w[q]); ko.Add(o2[q]); kf?.Add(at[q] / at[cntAll]); last = q;
                }
                ring = kr; cnt = kr.Count - 1; w = kw.ToArray(); o2 = ko.ToArray(); if (strip) { c2.sj = inside ? WsCornerIn(w, kS, kK) : WsCorner(w, kf.ToArray(), st0, wk0, st1, wk1); c2.bare = inside ? 0 : (st0 <= 0f ? 1 : 0) | (st1 <= 0f ? 2 : 0); c2.pave = c2.bare | (WsPavedCorner(map, e0, k0.node, k0.side) ? 1 : 0) | (WsPavedCorner(map, e1, k1.node, k1.side) ? 2 : 0); }   // (a street without a strip has its side of the corner paved)
            }
            c2.rg = ring; c2.g0 = og0; c2.g1 = og1; c2.oj = o2; c2.w0 = w[0]; c2.w1 = w[cnt]; c2.wj = w;
            // (the arms' own walks keep their full width up to the row: a narrower first point is reached over the first chord)
            if (dbg) { krNote.Append(" ="); for (int q = 0; q <= cnt; q++) krNote.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " {0:0.00}", w[q]); }
            for (int q = 0; q <= cnt; q++) any |= w[q] > 0f; if (!any) { noneWhyNow = why; return 0; }
            if (tell) { var tb = new System.Text.StringBuilder(); for (int q = 0; q <= cnt; q++) tb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " {0:0.0},{1:0.0}:{2:0.00}", ring[q].pos.x + origin.x, ring[q].pos.z + origin.z, w[q]); Debug.Log($"[KrTell] n{node} e{k0.edge}-e{k1.edge}: {krNote} | points{tb}"); }
            c2.w0 = w[0]; c2.w1 = w[cnt]; cw = c2; if (CrTell) for (int q = 1; q < cnt; q++) if ((w[q] > 0f && w[q] < 0.6f * Mathf.Min(w[q - 1], w[q + 1])) || (w[q] < 0.6f * Mathf.Min(w[0], w[cnt]) && w[q - 1] >= 0.6f * Mathf.Min(w[0], w[cnt]))) { var P = ring[q].pos; Debug.Log($"[Dip] {P.x + origin.x:0.00},{P.z + origin.z:0.00} point {q} of {cnt} width {w[q]:0.00} between {w[q - 1]:0.00} and {w[q + 1]:0.00} side {at[at.Length - 1]:0.0} m: {krNote}"); } if (KrTrace != null) { KrCorners++; if (narrowed) KrNarrowed++; } return 2;
        }

        // ------------------------------------------------------------------ a lot's own mouth
        public static int KrMouths;
        const float KrMouthMinM = 2.6f, KrMouthMaxM = 16f, KrMouthReachM = 2.2f;
        /// <summary>
        /// A LOT THAT RUNS OUT TO THE STREET IS ITS OWN DRIVEWAY (the left yellow square: "chunks of ground missing"). A parking lot's outline
        /// often takes its driveway in: a lobe a few metres wide that ends at the road. Where no entrance of the data stands there, the asphalt
        /// stopped a metre short of the pavement with a wedge of grass and a slab between, and the street's kerb ran across or broke off.
        /// Such a lobe (its outline within two metres of the walk's back over 2.6 to 16 m) gets an entrance's apron: poured to the pavement's
        /// edge, the kerb down to the lip with its wings either side. A longer run beside a street is a frontage: the kerb stays shut there.
        /// </summary>
        static Dictionary<long, List<int>> krMouthsIn;
        static void KrLotMouths(CityMap map)
        {
            if (!LotsOn || map.lots == null) return; EnsureLots(map); if (krMouthsIn == apronsByTile) return; krMouthsIn = apronsByTile;   // once a map (and again whenever the lots' index is made anew)
            KrMouths = 0; var segs = new HashSet<int>(); var add = new List<Vector2[]>(); EnsureWalkCache(map);
            for (int li = 0; li < map.lots.Length; li++)
            {
                var lot = map.lots[li]; if (lot.aisleOnly || lot.survey != 0 || lot.ring == null || lot.ring.Length < 3 || LotEntHiddenLot(map, li)) continue;
                // the outline a metre at a time: how far each point lies from the nearest street's drawn edge
                var pts = new List<Vector2>(); int n = lot.ring.Length; for (int i = 0; i < n; i++) { var a = lot.ring[i]; var b = lot.ring[(i + 1) % n]; int k = Mathf.Max(1, Mathf.CeilToInt((b - a).magnitude)); for (int j = 0; j < k; j++) pts.Add(Vector2.Lerp(a, b, (float)j / k)); }
                int m = pts.Count; var gaps = new float[m]; for (int i = 0; i < m; i++) gaps[i] = 9f; var near = new bool[m]; var foot = new Vector2[m]; var outw = new Vector2[m]; bool some = false, all = true;
                for (int i = 0; i < m; i++) { near[i] = KrStreetNear(map, pts[i], segs, out foot[i], out outw[i], out float gap); gaps[i] = Mathf.Min(9f, gap); some |= near[i]; all &= near[i]; if (gap > 9f) i += (int)(gap - 8f); }   // (far from every street: the next metres are too)
                if (!some || all) continue; int st = 0; while (near[st]) st++;   // start off a run
                for (int q = 0; q < m; q++)
                {
                    int i = (st + q) % m; if (!near[i]) continue; int len = 0; while (q + len < m && near[(st + q + len) % m]) len++; int j = (st + q + len - 1) % m; q += len;
                    float wide = (foot[j] - foot[i]).magnitude; if (wide < KrMouthMinM || wide > KrMouthMaxM) continue;
                    // a mouth's flanks run away from the street; an outline that only swells towards it has none
                    if (gaps[(i + m - 2) % m] - gaps[i] < 1.1f || gaps[(j + 2) % m] - gaps[j] < 1.1f) continue;
                    int mid = (i + len / 2) % m; var c = Vector2.Lerp(pts[mid], foot[mid], 0.5f); if (ApronAt(map, c.x, c.y) || map.AnyFootprintNear(c, 1.5f)) continue;
                    var Q = new[] { foot[i] - outw[i] * 1f, foot[j] - outw[j] * 1f, pts[j] + outw[j] * 0.8f, pts[i] + outw[i] * 0.8f }; float s0 = 0f; bool ok = true;
                    for (int k = 0; k < 4 && ok; k++) { var a = Q[k]; var b = Q[(k + 1) % 4]; var d = Q[(k + 2) % 4]; float s = (b.x - a.x) * (d.y - b.y) - (b.y - a.y) * (d.x - b.x); if (k == 0) s0 = s; else ok = s * s0 > 0f; }
                    if (ok) add.Add(Q);
                }
            }
            if (add.Count == 0) return; int at = apronQuads.Length; System.Array.Resize(ref apronQuads, at + add.Count); KrMouths = add.Count;
            for (int i = 0; i < add.Count; i++)
            {
                var Q = apronQuads[at + i] = add[i]; Vector2 lo = Q[0], hi = Q[0]; foreach (var p in Q) { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
                for (int tx = Mathf.FloorToInt(lo.x / TileSize); tx <= Mathf.FloorToInt(hi.x / TileSize); tx++) for (int tz = Mathf.FloorToInt(lo.y / TileSize); tz <= Mathf.FloorToInt(hi.y / TileSize); tz++) { long k = LotTileKey(tx, tz); if (!apronsByTile.TryGetValue(k, out var l)) apronsByTile[k] = l = new List<int>(4); l.Add(at + i); }
            }
        }
        /// <summary>Is a street's walk back within KrMouthReachM of this point? foot: the pavement's edge there, outw: the way out of the road.</summary>
        static bool KrStreetNear(CityMap map, Vector2 p, HashSet<int> segs, out Vector2 foot, out Vector2 outw, out float gap)
        {
            foot = outw = default; float best = 18f; segs.Clear(); map.EdgeSegsInRect(p - Vector2.one * 22f, p + Vector2.one * 22f, segs); bool res = false;
            foreach (int pk in segs)
            {
                var e = map.edges[pk >> 12]; int si = pk & 0xFFF; if (si + 1 >= e.pts.Length || e.tunnel || e.a == e.b) continue; Vector2 a = e.pts[si], ab = e.pts[si + 1] - a; float l2 = ab.sqrMagnitude; if (l2 < 1e-6f) continue; float u = Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2); var q = a + ab * u; float s = e.s[si] + (e.s[si + 1] - e.s[si]) * u;
                var v = p - q; float d = v.magnitude; int side = ab.x * v.y - ab.y * v.x > 0f ? 1 : -1; LineModel.Extents(e, s, out float em, out float ep); float edge = side > 0 ? ep : em; if (d - edge >= best) continue; best = d - edge;
                var t = ab / Mathf.Sqrt(l2); outw = new Vector2(-t.y, t.x) * side; foot = q + outw * edge; res = !(e.link || e.cls >= 5 || e.bridge || e.ElevatedAt(s)) && best <= PlannedWalkW(map, e, side, s) + KrMouthReachM && best > -1.5f && u > 0f - 1e-6f && Vector2.Dot(v, outw) > 0.7f * d;
            }
            gap = best; return res;
        }

        // ------------------------------------------------------------------ a kerbless piece between kerbed ones
        static sbyte[] krRural; static CityMap krRuralFor;
        const float KrRuralMinM = 250f, KrStubM = 40f;
        /// <summary>
        /// The walk plan takes walk AND kerb from a street where it has no surveyed walk on either side (the rural section). Judged piece by
        /// piece of the map a kerbed city street lost its kerb for 94 m, or for the 6 m between two nodes of a junction, and took it up again:
        /// a street's section does not change like that. A piece is rural only where the same street has no walk for KrRuralMinM or more, or
        /// runs out of its last kerbed piece that way; a stub between junction nodes goes with the kerbed piece beside it.
        /// </summary>
        static bool KrRuralLong(CityMap map, CityMap.Edge e)
        {
            var c = krRural; if (krRuralFor != map || c == null) { c = new sbyte[map.edges.Length]; krRural = c; krRuralFor = map; }
            if (c[e.index] != 0) return c[e.index] > 0;
            float run = e.length; int kerbed = 0;
            for (int end = 0; end < 2; end++)
            {
                var cur = e; int node = end == 0 ? e.a : e.b; var seen = new HashSet<int> { e.index };
                while (run < KrRuralMinM)
                {
                    CityMap.Edge nx = null; float bestDot = 0.5f; var tc = cur.TangentAt(cur.a == node ? 0f : cur.length) * (cur.a == node ? -1f : 1f);
                    foreach (int ai in map.nodeEdges[node]) { var o = map.edges[ai]; if (seen.Contains(ai) || o.name != e.name || o.oneway != e.oneway || o.a == o.b) continue; float dt = Vector2.Dot(tc, o.TangentAt(o.a == node ? 0f : o.length) * (o.a == node ? 1f : -1f)); if (dt > bestDot) { bestDot = dt; nx = o; } }
                    if (nx == null) foreach (int ai in map.nodeEdges[node]) { var o = map.edges[ai]; if (seen.Contains(ai) || string.IsNullOrEmpty(e.name) || o.name != e.name || o.a == o.b) continue; float dt = Vector2.Dot(tc, o.TangentAt(o.a == node ? 0f : o.length) * (o.a == node ? 1f : -1f)); if (dt > bestDot) { bestDot = dt; nx = o; } }
                    if (nx == null) break; if (!SurveyRuralPiece(map, nx)) { kerbed++; break; }
                    seen.Add(nx.index); run += nx.length; cur = nx; node = nx.a == node ? nx.b : nx.a;
                }
            }
            bool rural = !(run < KrRuralMinM && (kerbed == 2 || (kerbed == 1 && run < KrStubM))); c[e.index] = (sbyte)(rural ? 1 : -1); return rural;
        }

        /// <summary>The width the arm's own walk has at the junction's row.</summary>
        static float KrArmW(CityMap map, Trims trims, CityMap.Edge e, in FanCorner k)
        {
            float s = e.a == k.node ? trims.atA[e.index] : e.length - trims.atB[e.index]; float w = PlannedWalkW(map, e, k.side, Mathf.Clamp(s, 0f, e.length)); if (w >= CurbOnlyMinM) return w;
            return MsInnerW(map, e, k.side, s + (e.a == k.node ? 1f : -1f));
        }

        const float KrSlipMaxM = 130f, KrSlipMinM = 8f;
        /// <summary>
        /// A TURNING LANE BETWEEN TWO KERBED STREETS HAS ITS KERBS TOO. The island it cuts off the corner (the pork chop) had a kerb on the
        /// junction's side only and lay open to the lane. A link of the map, whole up to KrSlipMaxM, at ground level, from one kerbed street to
        /// another: the kerb alone on both its sides. Ramps of a freeway keep their shoulders.
        /// </summary>
        public static bool KrSlip(CityMap map, CityMap.Edge e, out bool sure)
        {
            sure = CityHouses.BoundTo(map); float run = e.length; if (e.tunnel || e.bridge || e.a == e.b || run > KrSlipMaxM) return false; var seen = new HashSet<int> { e.index };
            for (int end = 0; end < 2; end++)
            {
                int node = end == 0 ? e.a : e.b;
                while (true)
                {
                    bool street = false; CityMap.Edge on = null; int links = 0;
                    foreach (int ai in map.nodeEdges[node]) { var o = map.edges[ai]; if (seen.Contains(ai)) continue; if (o.link) { links++; on = o; continue; } if (o.cls > 3 || o.tunnel || o.bridge) return false; street |= CurbClassOf(map, o) != CurbNone; }
                    if (street) break; if (map.nodeEdges[node].Count > 2 || links != 1 || on.bridge || on.tunnel) return false; run += on.length; if (run > KrSlipMaxM) return false; seen.Add(on.index); node = on.a == node ? on.b : on.a;
                }
            }
            return run >= KrSlipMinM;
        }

        static string krLane; const float KrTakeMaxM = 4f; static readonly HashSet<long> krKerbed = new HashSet<long>();
        /// <summary>
        /// THE PAVEMENT REACHES ROUND ITS LANES. A junction's edge between two streets was one straight chord from corner to corner; where a street
        /// bends on its way to the node (West Sugar Creek Road at Graham, a 49 m side) the chord cut its outer lane: grass in the lane, and no kerb
        /// on the whole side since a kerb may not stand in one (CurbInLanes). The edge goes out to the lanes' own edge, metre by metre.
        /// </summary>
        static void KrTakeLanes(CityMap map, Trims trims, List<FanArm> arms, Vector2 np, Vector3 origin, List<FanCorner> ring)
        {
            if (map.nodeY == null || ring.Count < 3) return;
            // (kerbed streets only: a country road's and a ramp's merge keeps its edge as it is)
            krKerbed.Clear(); foreach (var k in ring) if (!k.arc && !k.extra && k.edge >= 0) { var e = map.edges[k.edge]; if (e.cls >= 5 || e.stY == null || e.stY.Length == 0) continue; if (KrArmW(map, trims, e, k) > 0f) krKerbed.Add(((long)k.edge << 2) | (uint)(k.side + 1)); }
            if (krKerbed.Count == 0) return; int before = ring.Count;
            foreach (var A in arms)
            {
                var e = map.edges[A.edge]; if (e.stY == null || e.stY.Length == 0 || A.trim < LaneStepM || trims.BranchAt(e, A.node) >= 0) continue; bool atA = e.a == A.node; if (e.ElevatedAt(atA ? A.trim : e.length - A.trim)) continue;
                for (float d = A.trim - 0.5f; d > -1f; d -= 1f)
                {
                    if (d < 0f) d = 0f;
                    float s = Mathf.Clamp(atA ? d : e.length - d, 0f, e.length); var p = e.PointAt(s); var right = LineModel.SectionLeft(e, s); LineModel.Extents(e, s, out float eM, out float eP); float y = Mathf.Lerp(A.yArm, A.yNode, (A.trim - d) / A.trim);
                    KrTakeIn(map, ring, np, origin, p - right * eM, y, A.edge, -1, A.node); KrTakeIn(map, ring, np, origin, p + right * eP, y, A.edge, 1, A.node);
                }
            }
            if (ring.Count > before) KrUnzig(ring, np, origin);
        }
        /// <summary>Two arms' lanes taken in at one corner stand in turn round the node, the one's edge out and the other's in: the outline zigzags.
        /// Of two neighbours that turn sharply one way and back again the inner one goes.</summary>
        static void KrUnzig(List<FanCorner> ring, Vector2 c, Vector3 origin)
        {
            Vector2 At(int i) { var k = ring[((i % ring.Count) + ring.Count) % ring.Count]; return new Vector2(k.pos.x + origin.x, k.pos.z + origin.z); }
            float Turn(int i) { Vector2 a = At(i) - At(i - 1), b = At(i + 1) - At(i); return a.sqrMagnitude < 1e-6f || b.sqrMagnitude < 1e-6f ? 0f : Mathf.Atan2(Cross2(a, b), Vector2.Dot(a, b)); }
            bool Free(int i) { var k = ring[((i % ring.Count) + ring.Count) % ring.Count]; return k.extra && k.arc && !k.mouthNext; }
            for (int guard = 0; guard < 60; guard++)
            {
                int drop = -1;
                for (int i = 0; i < ring.Count && drop < 0 && ring.Count > 4; i++)
                {
                    if (Free(i) && Mathf.Abs(Turn(i)) > 0.7f && In(i) > 0.2f) { drop = i; break; }   // (one sharp dent)
                    float t0 = Turn(i), t1 = Turn(i + 1); if (Mathf.Abs(t0) < 0.6f || Mathf.Abs(t1) < 0.6f || t0 * t1 > 0f || (At(i + 1) - At(i)).sqrMagnitude > 16f) continue;
                    // which of the two lies in from the line past it
                    float In(int j) { Vector2 a = At(j - 1), b = At(j + 1), ab = b - a; float s = Cross2(ab, At(j) - a); return s * Mathf.Sign(Cross2(ab, c - a)) / Mathf.Max(0.05f, ab.magnitude); }
                    bool f0 = Free(i) && In(i) > 0f, f1 = Free(i + 1) && In(i + 1) > 0f; if (f0) drop = i; else if (f1) drop = (i + 1) % ring.Count;
                }
                if (drop < 0) return; ring.RemoveAt(drop);
            }
        }
        static float KrOutDot(CityMap map, in FanCorner a, in FanCorner b)
        {
            var ea = map.edges[a.edge]; var eb = map.edges[b.edge]; var ta = ea.a == a.node ? ea.TangentAt(0f) : -ea.TangentAt(ea.length); var tb = eb.a == b.node ? eb.TangentAt(0f) : -eb.TangentAt(eb.length); return Vector2.Dot(ta, tb);
        }
        static void KrTakeIn(CityMap map, List<FanCorner> ring, Vector2 c, Vector3 origin, Vector2 q, float y, int edge, int side, int node)
        {
            var d = q - c; float dm = d.magnitude; if (dm < 0.5f) return; int nR = ring.Count;
            for (int i = 0; i < nR; i++)
            {
                var k0 = ring[i]; if (k0.mouthNext) continue; var k1 = ring[(i + 1) % nR]; Vector2 a = new Vector2(k0.pos.x + origin.x, k0.pos.z + origin.z), b = new Vector2(k1.pos.x + origin.x, k1.pos.z + origin.z); var ab = b - a; float den = Cross2(d, ab); if (Mathf.Abs(den) < 1e-6f) continue;
                float t = Cross2(a - c, ab) / den, u = Cross2(a - c, d) / den; if (u <= 0f || u >= 1f || t <= 0f || t >= 1f) continue;
                float outBy = Mathf.Abs(Cross2(ab, q - a)) / Mathf.Max(ab.magnitude, 1e-4f); if (outBy < 0.12f || (1f - t) * dm > KrTakeMaxM) return;
                // (only the side beside this street: its lanes at the node may poke past the far edge of the one it ends on)
                int g0 = i, g1 = (i + 1) % nR, guard = 0; while (ring[g0].arc && guard++ < nR) g0 = (g0 + nR - 1) % nR; guard = 0; while (ring[g1].arc && guard++ < nR) g1 = (g1 + 1) % nR; if (ring[g0].edge != edge && ring[g1].edge != edge) return; if (map.edges[ring[g0].edge].link || map.edges[ring[g1].edge].link) { if (KrOutDot(map, ring[g0], ring[g1]) > 0.8f) return; }   // (a ramp's gore is no corner)
                if (!krKerbed.Contains(((long)ring[g0].edge << 2) | (uint)(ring[g0].side + 1)) && !krKerbed.Contains(((long)ring[g1].edge << 2) | (uint)(ring[g1].side + 1))) return;
                ring.Insert(i + 1, new FanCorner { ang = Mathf.Atan2(d.y, d.x), pos = new Vector3(q.x - origin.x, y + FanProudM, q.y - origin.z), edge = edge, side = side, yArm = y, mouthNext = false, extra = true, node = node, arc = true });
                return;
            }
        }

        /// <summary>(GROUND 12-28) Round a wide curve the two walks' back lines meet close behind the curb, or on it (South Tryon x Morehead, west corner): the slab's faces to that point then lay over the
        /// corner's curb ramps, and there was hardly a walk. Such a corner is a strip of the walk's own width instead. True: the point lies at least KrPointMinM behind the curb everywhere.</summary>
        const float KrPointMinM = 1.2f;
        static bool KrPointDeep(List<FanCorner> ring, in CornerWalk cw, int g0, int cnt, Vector3 origin)
        {
            int nR = ring.Count; var P = cw.P;
            for (int q = 0; q < cnt; q++)
            {
                var a = new Vector2(ring[(g0 + q) % nR].pos.x + origin.x, ring[(g0 + q) % nR].pos.z + origin.z); var b = new Vector2(ring[(g0 + q + 1) % nR].pos.x + origin.x, ring[(g0 + q + 1) % nR].pos.z + origin.z); var d = b - a;
                float t = d.sqrMagnitude < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(P - a, d) / d.sqrMagnitude); float far = (P - (a + d * t)).magnitude; if (far >= KrPointMinM) continue;
                if (CrTell) Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture, "[PointAtCurb] {0:0.0},{1:0.0} {2:0.00} m behind the curb: a strip", P.x, P.y, far)); return false;
            }
            return true;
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
        static void KrLay(CityMap map, Trims trims, TileMeshes tm, List<FanCorner> ring, CornerWalk cw, float cr, StripShape verge)
        {
            if (cw.rg != null) { ring = cw.rg; cw.g0 = 0; cw.g1 = ring.Count - 1; }   // (the side in its own steps: KrCorner)
            int nR = ring.Count; var o = tm.origin; var bk = WalkBucket; float u = 0f; bool was = cs3NoCutNow; float pv0 = float.NaN, pv1 = float.NaN; if (cw.pave != 0 && cw.sj != null) WsPavedSide(map, trims, ring, cw, o, out pv0, out pv1);
            if (CurbRampOn) { crPos.Clear(); crOut.Clear(); for (int j = cw.g0; ; j = (j + 1) % nR) { crPos.Add(ring[j].pos); crOut.Add(GroupOut(ring, cw, j)); if (j == cw.g1) break; } CrCorner(map, trims, crPos, crOut, GroupW(ring, cw, cw.g0), GroupW(ring, cw, cw.g1), o); }   // (12-26, CityMeshes.CurbRamps.cs)
            CsCorner(ring, cw, nR);   // (12-30, CityMeshes.CurbStart.cs)
            for (int j = cw.g0; j != cw.g1; j = (j + 1) % nR)
            {
                int jn = (j + 1) % nR; var a = ring[j].pos; var b = ring[jn].pos; var oa = GroupOut(ring, cw, j); var ob = GroupOut(ring, cw, jn); float wa = GroupW(ring, cw, j), wb = GroupW(ring, cw, jn); float len = Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z)); if (len < 0.02f) continue;
                if (wa <= 0f && wb <= 0f) { if (!(TracedOn && OlTracedMouthAt(map, new Vector2(0.5f * (a.x + b.x) + o.x, 0.5f * (a.z + b.z) + o.z)))) EmitVergeLine(map, trims, tm, a, b, oa, ob, VergeShoulderM); KrOpens++; u += len; continue; }   // (GROUND 12-31: no grass strip across the driveway mouth of a road laid as one surface; the lot behind is graded up to its end)
                cutT.Clear(); cutC.Clear(); cutA.Clear(); wingRampU.Clear(); CsReach(u, len); cs3NoCutNow = cr > 0.5f; cutWingNow = CutWingOf(map, ring[j].edge);
                float sa = cw.sj == null ? 0f : cw.sj[j], sb = cw.sj == null ? 0f : cw.sj[jn]; bool strip = sa > 0f || sb > 0f;   // (sj comes with rg: the ring's own numbers)
                wsNow = strip; bool cut = CurbCutWings(map, o, a, b, oa, ob, wa, wb, len, Mathf.Clamp(Mathf.CeilToInt(len / CurbWingStepM), 1, 63)); cs3NoCutNow = wsNow = false; if (strip) WsFindCuts(map, trims, o, a, b, oa, ob, len, pv0 - u, pv1 - u);
                if (strip && LotTell.HasValue) CutTold(map, new Vector2(a.x + o.x, a.z + o.z), new Vector2(b.x + o.x, b.z + o.z), $"corner n{(j < ring.Count ? ring[j].node : -1)} pave {cw.pave} {pv0 - u:0.0}..{pv1 - u:0.0}", sa, sb);
                if (!cut) { cutT.Clear(); cutC.Clear(); cutT.Add(0f); cutC.Add(1f); cutT.Add(1f); cutC.Add(1f); if (CurbRampOn) { cutA.Clear(); cutA.Add(1f); cutA.Add(1f); } }
                bool ramp = CrSplit(map, trims, o, a, b, oa, ob, wa, wb, len);
                for (int m = 1; m < cutT.Count; m++)
                {
                    float t0 = cutT[m - 1], t1 = cutT[m], w0 = Mathf.Lerp(wa, wb, t0), w1 = Mathf.Lerp(wa, wb, t1); Vector3 pA = Vector3.Lerp(a, b, t0), pB = Vector3.Lerp(a, b, t1); Vector2 qA = Vector2.Lerp(oa, ob, t0).normalized, qB = Vector2.Lerp(oa, ob, t1).normalized; float uA = (u + len * t0) / WalkTexM, uB = (u + len * t1) / WalkTexM;
                    if (strip) { wsTexA = Mathf.Lerp(sa, sb, t0); wsTexB = Mathf.Lerp(sa, sb, t1); }
                    WalkProfile(pA, qA, w0, walkProfA, cutC[m - 1], cr); WalkProfile(pB, qB, w1, walkProfB, cutC[m], cr); float r0 = ramp ? cutR[m - 1] : 0f, r1 = ramp ? cutR[m] : 0f; bool rp = r0 > 0f || r1 > 0f; float face = cs2FaceR; CrTellJoin(pA, pB, qA, qB, r0, r1, w0, o); if (rp) { CrProfile(pA, qA, w0, walkProfA, r0); CrProfile(pB, qB, w1, walkProfB, r1); cs2FaceR = 1f; }
                    LayWalk(bk, walkProfA, walkProfB, w0, w1, uA, uB); cs2FaceR = face; if (rp) CrDress(pA, pB, qA, qB, w0, w1, walkProfA, walkProfB, cutC[m - 1], cutC[m], r0, r1, cr, uA, uB, o);
                    wsTexA = wsTexB = 0f; if (strip) WsLawn(pA, pB, walkProfA, walkProfB, Mathf.Lerp(sa, sb, t0), Mathf.Lerp(sa, sb, t1), len * t0, len * t1, cr, o);
                    if (Curbs2On && w0 >= CurbOnlyMinM && w1 >= CurbOnlyMinM) Cs2CornerPan(pA, pB, qA, qB, uA, uB, cr);
                    var vA = qA; var vB = qB; if (TracedOn && Mathf.Abs(w0 - w1) > 0.5f) { var al = new Vector2(pB.x - pA.x, pB.z - pA.z); float dl = al.magnitude; if (dl > 1e-3f && Mathf.Abs(w0 - w1) > 0.7f * dl) { if (w0 > w1) vB = al / dl; else vA = -al / dl; } }   // (GROUND 12-31) where a landing ends beside a bare curb its side stood open, up to 16 in above the lawn: the grass slopes down from there along the curb too
                    EmitStrip(map, trims, tm, WalkBack(pA, qA, w0, cutC[m - 1], cr), WalkBack(pB, qB, w1, cutC[m], cr), vA, vB, verge);
                }
                u += len;
            }
            cs3NoCutNow = was; crMidOn = false; WalkStats.cornersStrip++;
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
