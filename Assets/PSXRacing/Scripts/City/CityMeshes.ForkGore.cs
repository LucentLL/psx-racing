using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  ROADS 11-30: THE PAVED GORE (owner 11-27, Wendover; ROAD_RULES section 3: "a gore is paved to where it is about
    //  2.4 m wide; the land beyond ends in a rounded nose"; section 5: markings as the MUTCD draws them).
    //
    //  Before: the gore between a branch and its host was one quad per 6 m station in the junction slab's slot (u 0..1
    //  across whatever width it had: a stretched texel), paved out to where the pavements are 4.5 m apart and cut
    //  STRAIGHT across there, a verge strip laid from that cut; the two channelizing lines met in a point with nothing
    //  between them.
    //
    //  Now (PSX_CITY_SHALLOWFORK=1):
    //    FILL     the gore is paved in the host's own slot and texels (its paint-free band at the host's density, v on
    //             the host's chain distance), from where the pavements part to the NOSE.
    //    NOSE     where the two pavement edges are SfNoseGapM (2.4 m) apart the land begins with a half circle
    //             tangent to both edges (radius half the gap there, 1.2 m), its tip toward the paint; the pavement
    //             ends on that arc. No point, no straight cut.
    //    LAND     from the nose to where the branch lets go of its host (4.5 m apart) the wedge is ground between the
    //             two edges, closed against both (it reaches GoreSeamM under each pavement like the fill); the nose's
    //             own verge carries on from there as before.
    //    CHEVRON  in a merge zone's gore (the tier-1 hosts: where the two white channelizing lines bound a neutral
    //             area, MUTCD 2009 section 3B.05 and figures 3B-8 to 3B-10, chevrons for traffic passing both sides
    //             the same way, 3B.24): white chevron bars SfChevronBarM wide every SfChevronStepM, their point
    //             toward the traffic coming, from where the neutral area is SfChevronMinM wide to the nose. Each bar
    //             is cut into the three surfaces it crosses: the host's shoulder and the branch's (glyph marks, cut
    //             into those ribbons' own columns) and the fill between.
    // ======================================================================
    public static partial class CityMeshes
    {
        /// <summary>The pavement gap at which the paved gore ends in its rounded nose (ROAD_RULES section 3).</summary>
        public const float SfNoseGapM = 2.4f;
        /// <summary>Chevron bars: width square to the bar (MUTCD 3B.24: 12 in or more at 45 mph and over; 18 in here),
        /// the spacing of their points, the narrowest neutral area (line centre to line centre) that takes one, and how
        /// far a bar's ends stay off the two lines' centres.</summary>
        public const float SfChevronBarM = 0.45f, SfChevronStepM = 6f, SfChevronMinM = 1.2f, SfChevronOffM = 0.25f;
        /// <summary>Since the last marks: zones with chevrons, bars laid.</summary>
        public static int SfChevronZones, SfChevronBars;
        /// <summary>Tile builds since load: rounded noses laid, gore fill pieces, ground pieces beyond a nose.</summary>
        public static int SfNoses, SfFillPieces, SfLandPieces;

        // ---- the marks' side: a zone's chevrons ---------------------------------------------------------------

        /// <summary>The chevrons of one zone's gore, from the host's edge line dA(x) to the branch's lane-edge line
        /// dB(x) (host-chain x, distance toward the zone side), x from xFrom to xTo.</summary>
        static void ForkChevrons(CityMap map, Trims t, MergeZone z, Chain host, Chain br, float[] px, float[] pd, float xFrom, float xTo)
        {
            z.chevrons = null;
            if (!ShallowForkOn || px == null || px.Length < 2 || xTo - xFrom < 3f) return;
            float DB(float x)
            {
                if (x <= px[0]) return pd[0];
                if (x >= px[px.Length - 1]) return pd[pd.Length - 1];
                int lo = 0, hi = px.Length - 1;
                while (hi - lo > 1) { int mid = (lo + hi) >> 1; if (px[mid] <= x) lo = mid; else hi = mid; }
                return Mathf.Lerp(pd[lo], pd[hi], (x - px[lo]) / Mathf.Max(1e-4f, px[hi] - px[lo]));
            }
            var lines = new List<LineModel.LineAt>(16);
            bool DA(float x, out float d)
            {
                d = 0f;
                if (!z.HostAt(map, x, out var H, out float s, out int sideH)) return false;
                LineModel.LinesAt(H, s, lines);
                var lay = LineModel.LayoutOf(H);
                byte want = sideH > 0 ? LineModel.KEdgeP : LineModel.KEdgeM;
                foreach (var l in lines) if (lay.kind[l.k] == want) { d = sideH * l.lat; return true; }
                return false;
            }
            bool World(float x, float d, out Vector2 w)
            {
                w = default;
                if (x < 0f || x > host.Length || !host.Walk(x, out _, out _, out var p, out var dir)) return false;
                w = p + new Vector2(-dir.y, dir.x) * (z.side * d);
                return true;
            }
            float dirX = z.merge ? -1f : 1f;                    // the bars trail away from the traffic coming
            float wx = SfChevronBarM * 1.41421356f;             // a bar at 45 degrees, measured along x
            var world = new List<Vector2[]>(16);
            var perEdge = new Dictionary<int, (List<Vector2[]> pcs, List<float> bps)>();
            void Piece(int edge, Vector2[] pc)
            {
                if (!perEdge.TryGetValue(edge, out var e)) perEdge[edge] = e = (new List<Vector2[]>(8), new List<float>(32));
                e.pcs.Add(pc); foreach (var v in pc) e.bps.Add(v.y);
            }
            int bars = 0;
            for (float x0 = z.merge ? xTo - 0.5f : xFrom; z.merge ? x0 > xFrom : x0 < xTo - 0.5f; x0 += dirX * SfChevronStepM)
            {
                if (!DA(x0, out float a0)) continue;
                float b0 = DB(x0), wN = b0 - a0;
                if (wN < SfChevronMinM) continue;
                float dM = 0.5f * (a0 + b0), half = 0.5f * wN - SfChevronOffM;
                float xe = x0 + dirX * half;                    // where the two arms reach the lines
                float xLast = xe + dirX * wx;
                if (Mathf.Min(x0, xLast) < xFrom - 0.01f || Mathf.Max(x0, xLast) > xTo + 0.01f) continue;
                if (!DA(xe, out float ae) || !DA(xLast, out float al)) continue;
                float be = DB(xe), bl = DB(xLast);
                for (int arm = 0; arm < 2; arm++)
                {
                    // host-chain frame (d, x): the apex edge on the middle line, the far edge off the line's centre
                    float dE = arm == 0 ? ae + SfChevronOffM : be - SfChevronOffM, dL = arm == 0 ? al + SfChevronOffM : bl - SfChevronOffM;
                    var q = new[] { new Vector2(dM, x0), new Vector2(dM, x0 + dirX * wx), new Vector2(dL, xLast), new Vector2(dE, xe) };
                    var w = new Vector2[4]; bool ok = true;
                    for (int i = 0; i < 4 && ok; i++) ok = World(q[i].y, q[i].x, out w[i]);
                    if (!ok) continue;
                    world.Add(w);
                    // on the host piece under the apex: (lat, s) of that piece
                    if (z.HostAt(map, x0, out var H, out float sH, out int sideH))
                    {
                        float xh = x0; bool fromA = true; float c0 = 0f;
                        for (int j = 0; j < host.seg.Count; j++)
                            if (host.seg[j] == H) { fromA = host.sB[j] > host.sA[j]; c0 = host.cum[j] - (fromA ? host.sA[j] : H.length - host.sA[j]); break; }
                        var pc = new Vector2[4];
                        for (int i = 0; i < 4; i++) pc[i] = new Vector2(sideH * q[i].x, fromA ? q[i].y - c0 : H.length - (q[i].y - c0));
                        Piece(H.index, pc);
                    }
                    // on the branch piece beside it: project the bar's world corners on that piece
                    br.Project(0.5f * (w[2] + w[3]), out var E, out _, out _, out _);
                    if (E != null)
                    {
                        var pc = new Vector2[4]; bool okE = true;
                        for (int i = 0; i < 4 && okE; i++)
                        {
                            float sE = ArcOnEdge(E, w[i]);
                            var tE = E.TangentAt(sE);
                            pc[i] = new Vector2(Vector2.Dot(w[i] - E.PointAt(sE), new Vector2(-tE.y, tE.x)), sE);
                            okE = sE > 0.01f && sE < E.length - 0.01f;
                        }
                        if (okE) Piece(E.index, pc);
                    }
                }
                bars++;
            }
            if (bars == 0) return;
            z.chevrons = world;
            SfChevronZones++; SfChevronBars += bars;
            foreach (var kv in perEdge)
            {
                var bps = kv.Value.bps; bps.Sort();
                var uq = new List<float>(bps.Count);
                foreach (float v in bps) if (uq.Count == 0 || v - uq[uq.Count - 1] > 1e-3f) uq.Add(v);
                AddMark(new PaintMark { style = MkGlyph, edge = kv.Key, s0 = uq[0], s1 = uq[uq.Count - 1], pieces = kv.Value.pcs, bps = uq.ToArray(), side = 0, zone = z.id, what = "gore chevrons" });
            }
        }

        /// <summary>The arc of an edge nearest a plan point.</summary>
        static float ArcOnEdge(CityMap.Edge E, Vector2 p)
        {
            float best = float.MaxValue, bs = 0f;
            for (int k = 0; k + 1 < E.pts.Length; k++)
            {
                Vector2 a = E.pts[k], d = E.pts[k + 1] - a;
                float L2 = d.sqrMagnitude;
                float u = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, d) / L2) : 0f;
                float dd = (p - (a + d * u)).sqrMagnitude;
                if (dd < best) { best = dd; bs = Mathf.Lerp(E.s[k], E.s[k + 1], u); }
            }
            return bs;
        }

        // ---- the tile's side: the fill, the nose, the land beyond -------------------------------------------

        /// <summary>One cross-line of a gore: the host's edge point and the branch's inner edge point as drawn (seam
        /// reach and drop applied: vOut, vIn, tile-local), the true pavement gap and the host-chain arc.</summary>
        struct GoreX { public Vector3 vOut, vIn; public float gap, arc; }

        static GoreX GoreLerp(in GoreX a, in GoreX b, float t) => new GoreX
        { vOut = Vector3.Lerp(a.vOut, b.vOut, t), vIn = Vector3.Lerp(a.vIn, b.vIn, t), gap = Mathf.Lerp(a.gap, b.gap, t), arc = Mathf.Lerp(a.arc, b.arc, t) };

        static readonly List<List<Vector3>> fgPieces = new List<List<Vector3>>(8), fgNext = new List<List<Vector3>>(8), fgWhite = new List<List<Vector3>>(8);
        static readonly List<Vector2[]> fgChev = new List<Vector2[]>(8);

        /// <summary>
        /// The gore between two stations under the shallow-fork rule: pavement to the nose, the rounded nose where the
        /// gap passes SfNoseGapM, ground beyond. <paramref name="pastNose"/> runs on along one branch. Returns the
        /// pieces laid.
        /// </summary>
        static int ForkGoreSpan(CityMap map, TileMeshes tm, CityMap.Edge H, bool elev, in GoreX a, in GoreX b, MergeZone zone, ref bool pastNose)
        {
            float g0 = Mathf.Max(0f, a.gap), g1 = Mathf.Max(0f, b.gap);
            if (pastNose || g0 >= SfNoseGapM) { pastNose = true; return ForkLand(map, tm, a, b); }
            if (g1 < SfNoseGapM) return ForkFill(tm, H, elev, a, b, zone);
            // the nose lies in this span: where the gap is twice the radius, a radius past the last full cross-line
            float len = Vector2.Distance(new Vector2(0.5f * (a.vOut.x + a.vIn.x), 0.5f * (a.vOut.z + a.vIn.z)), new Vector2(0.5f * (b.vOut.x + b.vIn.x), 0.5f * (b.vOut.z + b.vIn.z)));
            if (len < 0.3f) { pastNose = true; return ForkFill(tm, H, elev, a, b, zone); }
            float tN = (SfNoseGapM - g0) / Mathf.Max(1e-3f, g1 - g0);
            float tR = g0 / Mathf.Max(0.2f, 2f * len - (g1 - g0));
            float tX = Mathf.Clamp(Mathf.Max(tN, tR), 0.02f, 1f);
            var X = GoreLerp(a, b, tX);
            float R = 0.5f * Mathf.Max(0.6f, X.gap);
            float tA = Mathf.Clamp01(tX - R / len);
            var Xa = GoreLerp(a, b, tA);
            int n = 0;
            if (tA > 0.01f) n += ForkFill(tm, H, elev, a, Xa, zone);
            n += ForkNose(map, tm, H, elev, Xa, X, R);
            if (tX < 0.99f) n += ForkLand(map, tm, X, b);
            pastNose = true;
            return n;
        }

        /// <summary>The host's pavement texels for a gore point: u at the band's density (no stretch), v on the chain.</summary>
        static Vector2 GoreUV(LineModel.Layout tex, in GoreX x, float f)
        {
            float tw = tex.texW;
            float bL = (tex.bandHi + 0.75f) / tw, bR = (tex.bandLo + 0.25f) / tw;
            float wd = Vector2.Distance(new Vector2(x.vOut.x, x.vOut.z), new Vector2(x.vIn.x, x.vIn.z));
            float u = bL - Mathf.Min(f * wd / Mathf.Max(1f, tex.W), bL - bR);
            return new Vector2(u, x.arc / RoadVTile);
        }

        /// <summary>The paved gore between two cross-lines, its chevrons cut in.</summary>
        static int ForkFill(TileMeshes tm, CityMap.Edge H, bool elev, in GoreX a, in GoreX b, MergeZone zone)
        {
            int slot = (int)RoadSlot(H, elev);
            var bk = buckets[slot];
            var lay = LineModel.LayoutOf(H); var tex = lay.tex ?? lay;
            int v0 = bk.Count;
            Vector2 uAO = GoreUV(tex, a, 0f), uBO = GoreUV(tex, b, 0f), uBI = GoreUV(tex, b, 1f), uAI = GoreUV(tex, a, 1f);
            // the chevrons that reach this span (tile-local plan)
            fgChev.Clear();
            if (zone != null && zone.chevrons != null)
            {
                float x0 = Mathf.Min(Mathf.Min(a.vOut.x, a.vIn.x), Mathf.Min(b.vOut.x, b.vIn.x)), x1 = Mathf.Max(Mathf.Max(a.vOut.x, a.vIn.x), Mathf.Max(b.vOut.x, b.vIn.x));
                float z0 = Mathf.Min(Mathf.Min(a.vOut.z, a.vIn.z), Mathf.Min(b.vOut.z, b.vIn.z)), z1 = Mathf.Max(Mathf.Max(a.vOut.z, a.vIn.z), Mathf.Max(b.vOut.z, b.vIn.z));
                var o = new Vector2(tm.origin.x, tm.origin.z);
                foreach (var w in zone.chevrons)
                {
                    float cx0 = float.MaxValue, cx1 = float.MinValue, cz0 = float.MaxValue, cz1 = float.MinValue;
                    foreach (var p in w) { cx0 = Mathf.Min(cx0, p.x - o.x); cx1 = Mathf.Max(cx1, p.x - o.x); cz0 = Mathf.Min(cz0, p.y - o.y); cz1 = Mathf.Max(cz1, p.y - o.y); }
                    if (cx1 < x0 || cx0 > x1 || cz1 < z0 || cz0 > z1) continue;
                    var q = new Vector2[w.Length];
                    for (int i = 0; i < w.Length; i++) q[i] = w[i] - o;
                    float area = 0f;
                    for (int i = 0; i < q.Length; i++) { var u = q[i]; var v = q[(i + 1) % q.Length]; area += u.x * v.y - v.x * u.y; }
                    if (area < 0f) System.Array.Reverse(q);   // anticlockwise: HalfPlane's inside is the left
                    fgChev.Add(q);
                }
            }
            float wU = 0f;
            {
                int jw = LineOfKind(tex, LineModel.KEdgeM);
                if (jw < 0) jw = 0;
                wU = (tex.x0[jw] + tex.x1[jw] + 1f) * 0.5f / tex.texW;
            }
            int n = 0;
            // the quad as its two triangles (a.vOut, b.vOut, b.vIn) and (a.vOut, b.vIn, a.vIn)
            for (int tri = 0; tri < 2; tri++)
            {
                Vector3 p0 = a.vOut, p1 = tri == 0 ? b.vOut : b.vIn, p2 = tri == 0 ? b.vIn : a.vIn;
                Vector2 u0 = uAO, u1 = tri == 0 ? uBO : uBI, u2 = tri == 0 ? uBI : uAI;
                float den = (p1.z - p2.z) * (p0.x - p2.x) + (p2.x - p1.x) * (p0.z - p2.z);
                if (Mathf.Abs(den) < 1e-6f) continue;
                Vector2 UV(Vector3 v)
                {
                    float w0 = ((p1.z - p2.z) * (v.x - p2.x) + (p2.x - p1.x) * (v.z - p2.z)) / den;
                    float w1 = ((p2.z - p0.z) * (v.x - p2.x) + (p0.x - p2.x) * (v.z - p2.z)) / den;
                    return u0 * w0 + u1 * w1 + u2 * (1f - w0 - w1);
                }
                fgPieces.Clear(); fgWhite.Clear();
                fgPieces.Add(new List<Vector3>(3) { p0, p1, p2 });
                foreach (var q in fgChev)
                {
                    fgNext.Clear();
                    foreach (var pc in fgPieces)
                    {
                        var inside = pc;
                        for (int j = 0; j < q.Length && inside.Count >= 3; j++) inside = HalfPlane(inside, q[j], q[(j + 1) % q.Length], true);
                        if (inside.Count < 3 || LcArea(inside) < 1e-4f) { fgNext.Add(pc); continue; }
                        fgWhite.Add(inside);
                        var rest = pc;
                        for (int j = 0; j < q.Length && rest.Count >= 3; j++)
                        {
                            var outPart = HalfPlane(rest, q[j], q[(j + 1) % q.Length], false);
                            if (outPart.Count >= 3 && LcArea(outPart) > 1e-4f) fgNext.Add(outPart);
                            rest = HalfPlane(rest, q[j], q[(j + 1) % q.Length], true);
                        }
                    }
                    fgPieces.Clear(); fgPieces.AddRange(fgNext);
                }
                foreach (var pc in fgPieces) { for (int m = 1; m + 1 < pc.Count; m++) GoreTri(bk, pc[0], pc[m], pc[m + 1], UV(pc[0]), UV(pc[m]), UV(pc[m + 1])); n++; }
                foreach (var pc in fgWhite)
                    for (int m = 1; m + 1 < pc.Count; m++)
                        GoreTri(bk, pc[0], pc[m], pc[m + 1], new Vector2(wU, UV(pc[0]).y), new Vector2(wU, UV(pc[m]).y), new Vector2(wU, UV(pc[m + 1]).y));
            }
            SfFillPieces += n;
            ForkTap(tm, bk, slot, v0, H.index);
            return n;
        }

        /// <summary>A triangle that faces up whatever order its corners arrive in.</summary>
        static void GoreTri(Bucket bk, Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc)
        {
            float area = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
            if (Mathf.Abs(area) < 1e-6f) return;
            // Tri(a, b, c) draws (a, c, b): up when a, b, c read anticlockwise from above (x right, z up: area > 0)
            if (area >= 0f) bk.Tri(a, b, c, ua, ub, uc); else bk.Tri(a, c, b, ua, uc, ub);
        }

        static void ForkTap(TileMeshes tm, Bucket bk, int slot, int v0, int hostEdge)
        {
            if (bk.Count <= v0) return;
            OsGore(bk, slot, v0, bk.Count, hostEdge);
            if (tm.tap != null) tm.tap.pieces.Add((slot, v0, bk.Count - v0, OsGoreBase + hostEdge));
        }

        /// <summary>The land between the two pavement edges beyond the nose: ground, closed against both.</summary>
        static int ForkLand(CityMap map, TileMeshes tm, in GoreX a, in GoreX b)
        {
            var bk = GroundBucket(false);
            var o = tm.origin;
            Vector2 G(Vector3 v) => GroundUV(false, v.x + o.x, v.z + o.z);
            int v0 = bk.Count;
            bk.Up(a.vOut, b.vOut, b.vIn, a.vIn, G(a.vOut), G(b.vOut), G(b.vIn), G(a.vIn));
            OsLand(bk, v0, bk.Count);   // ONE SHEET: no ground on a third road's pavement
            SfLandPieces++;
            return 1;
        }

        /// <summary>
        /// The nose between the cross-lines Xa (a radius before) and X (where the gap is 2R): the land's half circle
        /// about X's middle, tangent to both edges, its tip on Xa's middle; pavement in the two corners either side.
        /// </summary>
        static int ForkNose(CityMap map, TileMeshes tm, CityMap.Edge H, bool elev, in GoreX Xa, in GoreX X, float R)
        {
            int slot = (int)RoadSlot(H, elev);
            var bk = buckets[slot];
            var lay = LineModel.LayoutOf(H); var tex = lay.tex ?? lay;
            int v0 = bk.Count;
            var o = tm.origin;
            Vector3 M = 0.5f * (X.vOut + X.vIn), Ma = 0.5f * (Xa.vOut + Xa.vIn);
            var across3 = X.vOut - X.vIn; float wFull = new Vector2(across3.x, across3.z).magnitude;
            if (wFull < 0.5f) return 0;
            var acr = new Vector2(across3.x, across3.z) / wFull;                       // toward the host's edge
            var back = new Vector2(Ma.x - M.x, Ma.z - M.z);
            float lb = back.magnitude;
            back = lb > 1e-3f ? back / lb : new Vector2(-acr.y, acr.x);
            // the circle: tangent to the two TRUE edges, which lie GoreSeamM in from vOut / vIn
            float r = Mathf.Min(R, 0.5f * wFull - GoreSeamM + 0.001f);
            if (r < 0.3f) r = Mathf.Max(0.15f, 0.5f * wFull - 0.05f);
            const int Seg = 14;   // 12.9 degrees a piece: within 1 cm of the 1.2 m circle (ROAD_RULES section 3, no visible facets)
            var arc = new Vector3[Seg + 1];
            for (int i = 0; i <= Seg; i++)
            {
                float phi = Mathf.PI * i / Seg;                                          // 0: the host's edge, pi/2: the tip, pi: the branch's
                var p2 = new Vector2(M.x, M.z) + acr * (r * Mathf.Cos(phi)) + back * (r * Mathf.Sin(phi));
                float f = Mathf.Clamp01(0.5f - 0.5f * r * Mathf.Cos(phi) / (0.5f * wFull));   // 0 at vOut, 1 at vIn
                float y = Mathf.Lerp(Mathf.Lerp(X.vOut.y, X.vIn.y, f), Mathf.Lerp(Xa.vOut.y, Xa.vIn.y, f), Mathf.Clamp01(r * Mathf.Sin(phi) / Mathf.Max(0.05f, lb)));
                arc[i] = new Vector3(p2.x, y, p2.y);
            }
            // u, v of a point of the nose's two cross-lines' quad
            Vector3 q0 = Xa.vOut, q1 = X.vOut, q2 = X.vIn, q3 = Xa.vIn;
            Vector2 t0 = GoreUV(tex, Xa, 0f), t1 = GoreUV(tex, X, 0f), t2 = GoreUV(tex, X, 1f), t3 = GoreUV(tex, Xa, 1f);
            Vector2 UV(Vector3 v)
            {
                var d = new Vector2(v.x - M.x, v.z - M.z);
                float f = Mathf.Clamp01(0.5f - Vector2.Dot(d, acr) / wFull);
                float g = Mathf.Clamp01(Vector2.Dot(d, back) / Mathf.Max(0.05f, lb));   // 0 on X, 1 on Xa
                return Vector2.Lerp(Vector2.Lerp(t1, t2, f), Vector2.Lerp(t0, t3, f), g);
            }
            int n = 0;
            // the host's corner: Xa.vOut over the tip ... the host's tangent point, then X.vOut
            for (int i = Seg / 2; i > 0; i--) { GoreTri(bk, q0, arc[i], arc[i - 1], UV(q0), UV(arc[i]), UV(arc[i - 1])); n++; }
            GoreTri(bk, q0, arc[0], q1, UV(q0), UV(arc[0]), UV(q1)); n++;
            // the branch's corner
            for (int i = Seg / 2; i < Seg; i++) { GoreTri(bk, q3, arc[i], arc[i + 1], UV(q3), UV(arc[i]), UV(arc[i + 1])); n++; }
            GoreTri(bk, q3, arc[Seg], q2, UV(q3), UV(arc[Seg]), UV(q2)); n++;
            // between the two corners up to the tip (the tip sits a radius back from X's middle; Xa is that far back or less)
            GoreTri(bk, q0, q3, arc[Seg / 2], UV(q0), UV(q3), UV(arc[Seg / 2])); n++;
            ForkTap(tm, bk, slot, v0, H.index);
            // the land: the half disc
            var gb = GroundBucket(false);
            int g0 = gb.Count;
            Vector2 G(Vector3 v) => GroundUV(false, v.x + o.x, v.z + o.z);
            for (int i = 0; i < Seg; i++) GoreTri(gb, M, arc[i], arc[i + 1], G(M), G(arc[i]), G(arc[i + 1]));
            // ...and the seam strips beside it on X (under the two pavements' edges)
            GoreTri(gb, M, q1, arc[0], G(M), G(q1), G(arc[0]));
            GoreTri(gb, M, arc[Seg], q2, G(M), G(arc[Seg]), G(q2));
            OsLand(gb, g0, gb.Count);
            SfNoses++; SfLandPieces += Seg;
            return n;
        }
    }
}
