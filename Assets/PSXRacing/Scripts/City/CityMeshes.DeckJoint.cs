using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  A MEDIAN RUNS ON OVER A BRIDGE'S JOINT (MEDIANS-144). The owner, 12-24: "Why do some bridge medians not extend fully across bridge?"
    //
    //  Two builders meet at the joint. The strip on the deck (CityMeshes.DeckStrip.cs) ends where the first of the two decks ends. The island of the approach
    //  (CityMeshes.MedianSolid.cs) is read off the drawn pavement on the ground: a metre or three before the joint a carriageway is deck already, the reading stops,
    //  the island takes its rounded nose there, and what lies between nose and joint is the open country's grass (Blair Road, Rea Road, Harrisburg Road...). Where a
    //  street parts into its halves just before a bridge there is no island at all, and the whole wedge was grass (West Tyvola Road).
    //
    //  THE RULE   over the last metres the strip is read off the map (the two mapped edges facing each other): the approach's island runs on to the very arc where
    //             the deck's strip begins and ends there square, without a nose; painted or bare decks get pavement there instead, never grass.
    //  TOP        concrete within DjConcM of the joint, and on the whole island where it is no longer than DjSplitM (between a split and a deck).
    //  SKEW       the deck's strip runs on beside the longer of two decks that do not end square, up to DjSkewM.
    //  PSX_CITY_DECKJOINT=1 on (OFF by default until seen at the places).
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool DeckJointOn = System.Environment.GetEnvironmentVariable("PSX_CITY_DECKJOINT") == "1";
        const float DjConcM = 6f, DjSplitM = 60f, DjSkewM = 25f, DjStubM = 9f, DjLapM = 1.5f, DjNodeM = 1f, DjNarrowM = 40f, DjGapMaxM = 15f, DjGapMinM = 0.05f; const int DjFillN = 14, DjGapSt = 4;
        public static int DjJoints, DjPaved; public static float DjIslandM, DjPavedM;

        /// <summary>Is station i of the run the joint itself (the island goes on over it: no nose)?</summary>
        static bool MsJoint(MsRun R, int i) => R.joint != null && i >= 0 && i < R.n && R.joint[i] != 0;

        /// <summary>The strip a bridge carries between carriageway e and the road on its left at arc s: 0 none drawn here, 1 pavement (a painted or a bare deck), 2 a
        /// raised median, 3 a concrete wall on a flush strip.</summary>
        static int DjDeckStripAt(CityMap map, Trims t, CityMap.Edge e, float s)
        {
            var l = t.unions != null ? t.unions[e.index] : null; if (l == null) return 0; var p = e.PointAt(s);
            foreach (var r in l)
            {
                if (r.side != 1 || r.median == DeckPairs.Median.None || s < r.s0 - 1e-3f || s > r.s1 + 1e-3f) continue; var own = r.owner || r.mirror == null ? r : r.mirror;
                if (!e.ElevatedAt(s)) { if (r.across == null || !FootOn(map, r.across, p, 0.5f, out var y, out float ys, out _) || !y.ElevatedAt(ys)) continue; }
                DrawnRange(map, r, out float lo, out float hi); if (s < lo - 1e-3f || s > hi + 1e-3f) continue;
                var mid = e.PointAt(s); return !DjPaintAt(mid) && UnionDrawsSolid(own) && own.edge >= 0 && !DeckListed(map.edges[own.edge], own, deckBare) ? (own.median == DeckPairs.Median.Barrier ? 3 : 2) : 1;
            }
            return 0;
        }

        /// <summary>The two halves of one divided street that carry two names on the map; the only two such streets with a bridge.</summary>
        static readonly string[] djTwoNames = { "Eastway Drive", "North Wendover Road", "Statesville Avenue", "Statesville Road" };
        static bool DjOneStreet(CityMap.Edge a, CityMap.Edge b)
        {
            if (!DeckJointOn) return false; for (int i = 0; i + 1 < djTwoNames.Length; i += 2) if ((a.name == djTwoNames[i] && b.name == djTwoNames[i + 1]) || (b.name == djTwoNames[i] && a.name == djTwoNames[i + 1])) return true; return false;
        }

        /// <summary>The other half across from e at P, whatever it is made of there: a bridge's piece counts too (MsTwinAt knows only the ground's).</summary>
        static bool DjTwinAt(CityMap map, CityMap.Edge e, Vector2 P, Vector2 T, Vector2 N, out CityMap.Edge tw, out float sTw, out float D, bool anyName = false)
        {
            tw = null; sTw = 0f; D = 26f; msSegs2.Clear(); var Q = P + N * D; map.EdgeSegsInRect(Vector2.Min(P, Q) - Vector2.one, Vector2.Max(P, Q) + Vector2.one, msSegs2);
            foreach (int pk in msSegs2)
            {
                var o = map.edges[pk >> 12]; if (o == e || !o.oneway || o.link || o.tunnel || (o.name != e.name && !anyName && !DjOneStreet(o, e))) continue; int k = pk & 0xFFF; if (k + 1 >= o.pts.Length) continue;
                Vector2 a = o.pts[k], d = o.pts[k + 1] - a; float den = N.x * d.y - N.y * d.x; if (Mathf.Abs(den) < 1e-6f) continue; var ap = a - P; float r = (ap.x * d.y - ap.y * d.x) / den, u = (ap.x * N.y - ap.y * N.x) / den;
                if (r < 0.3f || r >= D || u < -1e-3f || u > 1.001f || Vector2.Dot(d.normalized, T) > -0.6f) continue; D = r; tw = o; sTw = o.s[k] + (o.s[k + 1] - o.s[k]) * Mathf.Clamp01(u);
            }
            return tw != null;
        }

        /// <summary>The deck's strip beside arc S of the chain, on past its end over the node onto the bridge's own piece too (S under 0, or over the length).</summary>
        static int DjStripAt(CityMap map, Trims t, MsChain c, float S)
        {
            if (S >= 0f && S <= c.len) { var e = MsEdgeAt(map, c, S, out float s); return DjDeckStripAt(map, t, e, s); }
            bool end = S > c.len; var l = map.edges[end ? c.e[c.e.Length - 1] : c.e[0]]; int node = end ? l.b : l.a; var ne = map.nodeEdges[node]; if (ne == null) return 0; float over = end ? S - c.len : -S;
            foreach (int i in ne) { var o = map.edges[i]; if (o == l || !o.oneway || o.link || !o.bridge || (end ? o.a : o.b) != node || Vector2.Dot(o.TangentAt(end ? 0f : o.length), l.TangentAt(end ? l.length : 0f)) < 0.7f) continue; float at = Mathf.Min(over, o.length); return DjDeckStripAt(map, t, o, end ? at : o.length - at); }
            return 0;
        }

        /// <summary>
        /// After the stations are read, before they become islands: from every joint back over the unread stations to the first one that is read. The station at the
        /// joint is moved onto it.
        /// </summary>
        static void DjReach(CityMap map, Trims t, MsRun R, string[] why)
        {
            // (-1: a deck beside the way without a strip of its own. Where a strip follows, one half's bridge only begins before the other's, and the island goes on to the
            // strip: Rea Road. Where none follows the deck is paint and the pavement ends at it: laid on over it, it covered Tyvola Road's concrete)
            int Kind(float S)
            {
                int k = DjStripAt(map, t, R.c, S); if (k != 0 || S < 0f || S > R.c.len) return k; var e = MsEdgeAt(map, R.c, S, out float s); if (e.ElevatedAt(s)) return -1; Vector2 T = e.TangentAt(s);
                return DjTwinAt(map, e, e.PointAt(s), T, new Vector2(-T.y, T.x), out var tw, out float sTw, out _) && tw.ElevatedAt(sTw) ? -1 : 0;
            }
            if (!DeckJointOn || t.unions == null) return; var c = R.c; int n = R.n;
            // (first from everything that is read, then the street's own ends with nothing behind them: the other way round such an end took the island's place at the joint)
            for (int d0 = 0; d0 < 4; d0++)
                for (int k = 0, d = (d0 & 1) == 0 ? -1 : 1; k < n; k++)
                {
                    // k: the last station read on the way to the joint (d: which way that is), or the chain's own start with nothing read behind it
                    bool read = R.st[k] != MsNone; if (read != d0 < 2 || MsJoint(R, k)) continue; if (read ? k + d >= 0 && k + d < n && R.st[k + d] != MsNone : !(k - d < 0 || k - d >= n) || !DjChainEnd(R, k, -d)) continue;
                    if (!read && (!DjTwinAt(map, map.edges[R.e[k]], R.P[k], new Vector2(R.N[k].y, -R.N[k].x), R.N[k], out var t0, out _, out _) || (msOf[t0.index] != null && msOf[t0.index].id < c.id))) continue;   // (one owner a pair)
                    int j = read ? k + d : k, last = int.MinValue, kind = 0, deckAt = int.MinValue; float at = 0f, atDeck = 0f; for (int m = 0; m < DjFillN; m++, j += d)
                    {
                        float S = R.i0 + j; if (j < 0 || j >= n) { if (S > 0f && S < c.len) break; }   // (the tile's own window ends here, not the street)
                        kind = Kind(S);
                        if (kind < 0 && deckAt == int.MinValue) { float l0 = S - d, h0 = S; for (int h = 0; h < 7; h++) { float x = 0.5f * (l0 + h0); if (Kind(x) != 0) h0 = x; else l0 = x; } atDeck = Mathf.Clamp(h0, 0f, c.len); deckAt = j; }
                        if (kind <= 0) { if (j < 0 || j >= n) { if (S < -1.5f || S > c.len + 1.5f) break; continue; } if (R.st[j] != MsNone) break; last = j; continue; }
                        // (the boundary itself, to the centimetre)
                        float lo = S - d, hi = S; for (int h = 0; h < 7; h++) { float x = 0.5f * (lo + hi); if (Kind(x) > 0) hi = x; else lo = x; } at = Mathf.Clamp(hi + (kind == 2 ? d * DjLapM : 0f), 0f, c.len); last = j; break;   // (on under the strip, a finger lower than its top: no slit between the two; its drawn end lies up to a metre in from the reckoned one: Tuckaseegee Road)
                    }
                    if (kind <= 0 && deckAt != int.MinValue) { kind = 1; last = deckAt; at = atDeck; }
                    if (MsTrace != null) MsTrace(string.Format(System.Globalization.CultureInfo.InvariantCulture, "JOINT c{0} e{1} '{2}' S {3} of {4:0.0} d {5} {6} : strip {7} at {8:0.00}, from ({9:0.0},{10:0.0})", c.id, R.e[k], map.edges[R.e[k]].name, R.i0 + k, c.len, d, read ? "state " + R.st[k] : "nothing read", kind, at, R.P[k].x, R.P[k].y));
                    if (kind == 0 || last == int.MinValue) continue; last = Mathf.Clamp(last, 0, n - 1); if (R.st[last] != MsNone) { if (R.st[last] == MsIsland && kind >= 2) { DjStation(map, R, c, last, at, R.ya[last] - R.yP[last], R.yb[last] - R.yQ[last], MsIsland, kind == 2); DjMark(R, last, kind); } continue; }   // (the island is read up to the node: only its nose goes)
                    int isl = k; if (kind >= 2 && read && R.st[k] == MsOpen) for (int b = 1; b <= DjGapSt; b++) { int g = k - d * b; if (g < 0 || g >= n || (R.st[g] != MsOpen && R.st[g] != MsIsland)) break; if (R.st[g] == MsIsland) { isl = g; break; } }
                    // (a metre or two "open" at the very joint because a ramp leaves the other half there is no opening: Concord Mills Boulevard)
                    if (isl != k) for (int g = isl + d; ; g += d) { R.st[g] = MsIsland; R.ya[g] = R.yP[g] + R.ya[isl] - R.yP[isl]; R.yb[g] = R.yQ[g] + R.yb[isl] - R.yQ[isl]; if (why != null) why[g] = "on to the bridge's joint"; if (g == k) break; }
                    bool isle = kind >= 2 && read && R.st[k] == MsIsland, shut = read && R.st[k] == MsShut; float liftA = read && !shut ? R.ya[k] - R.yP[k] : 0.08f, liftB = read && !shut ? R.yb[k] - R.yQ[k] : 0.08f; int laid = 0; bool ok = true;
                    for (int i = read ? k + d : k; ok; i += d)
                    {
                        ok = DjStation(map, R, c, i, i == last ? at : R.i0 + i, liftA, liftB, isle ? MsIsland : MsOpen, i == last && isle && kind == 2); if (!ok) break; laid++; if (why != null) why[i] = i == last ? "the bridge's joint" : "on to the bridge's joint"; if (i == last) break;
                    }
                    if (!ok && MsTrace != null) MsTrace($"JOINT c{c.id} : stopped after {laid} stations"); if (laid == 0) continue; float m2 = Mathf.Abs(R.S[last] - (read ? R.S[k] : R.i0 + k)); if (isle) { DjIslandM += m2; DjJoints++; } else { DjPavedM += m2; DjPaved++; } if (ok) DjMark(R, last, kind);
                }
        }
        /// <summary>Does the sheet of asphalt under an opening lie against a bridge's deck here (no lap over its concrete)?</summary>
        static bool DjOnDeck(CityMap map, int[] e, float[] s, int i)
        {
            for (int j = i; j <= i + 1 && j < e.Length; j++) { if (e[j] < 0) continue; var q = map.edges[e[j]]; if (q.ElevatedAt(s[j]) || q.ElevatedAt(Mathf.Max(0f, s[j] - 1f)) || q.ElevatedAt(Mathf.Min(q.length, s[j] + 1f))) return true; }   // (or begins within a metre)
            return false;
        }
        /// <summary>The bridge builder's own strip over the approach, where the median pass lays its island on up to the joint: two strips lay in each other and the wider
        /// one looked out on both sides (North Kings Drive).</summary>
        static bool DjYields(CityMap map, Trims t, CityMap.Edge e, UnionRun run, int side, float s)
            => DeckJointOn && side > 0 && !run.skew && run.median == DeckPairs.Median.Raised && MsOwns(e, s) && DjDeckStripAt(map, t, e, s) == 0;
        /// <summary>A stretch of the strip that touches a deck on either side: it wears the island's concrete, as on the deck.</summary>
        static bool DjAtDeck(CityMap map, CityMap.Edge e, UnionRun run, float s0, float s1)
        {
            if (!DeckJointOn || run.pair < 0 || run.median != DeckPairs.Median.Raised) return false; if (e.ElevatedAt(s0) || e.ElevatedAt(s1)) return true; if (run.across == null) return false;
            for (int k = 0; k < 2; k++) { FootAny(map, run.across, e.PointAt(k == 0 ? s0 : s1), out var y, out float ys); if (y != null && y.ElevatedAt(ys)) return true; }
            return false;
        }

        /// <summary>
        /// NO WALL BESIDE THE MEDIAN. A bridge's parapet runs on for ApproachRailM (20 m) over the ground on both sides of each carriageway. Between two halves whose
        /// decks carry one median there is nothing to guard: from the driver's seat the island of the approach was hidden behind two walls that broke off at the joint
        /// (North Sharon Amity Road, Rea Road, North Tryon Street; none in the photo). The deck's own first span, which reaches over the joint, stands down too where the
        /// strip is drawn within DjStubM: a block of concrete a metre or two long stood there alone.
        /// </summary>
        static bool DjNoRail(CityMap map, Trims t, CityMap.Edge e, float s, int side, float reach)
        {
            if (side <= 0 || !e.oneway || e.link || t.unions == null) return false; MsChains(map); var c = msOf[e.index]; if (c == null ? !e.bridge : c.loop) return false; float S = c != null ? msAt[e.index] + s : 0f;   // (a bridge's own piece is in no chain)
            var P = e.PointAt(s); Vector2 T = e.TangentAt(s), N = new Vector2(-T.y, T.x); if (!DjTwinAt(map, e, P, T, N, out var tw, out float sTw, out float D, true)) return false; LineModel.Extents(e, s, out _, out float ep); LineModel.Extents(tw, sTw, out _, out float tp);   // (whatever its name: Eastway Drive and North Wendover Road are the two halves of one street)
            if (D - tp - ep > DjGapMaxM || Mathf.Abs(e.YAt(s) - tw.YAt(sTw)) > UnionSplitDyM) return false;
            // (on the deck: over the skew as long as the other half is still on the ground beside it; where both are decks only right at the strip, never at an open edge)
            if (e.ElevatedAt(s)) reach = Mathf.Min(reach, tw.ElevatedAt(sTw) ? 2f : DjStubM);
            bool At(float d) => c != null ? DjStripAt(map, t, c, S + d) != 0 : s + d >= 0f && s + d <= e.length && DjDeckStripAt(map, t, e, s + d) != 0;
            for (float d = 0f; d <= reach; d += 1f) if (At(d) || (d > 0f && At(-d))) return true;
            return false;
        }
        /// <summary>Does the road reach the ground within 12 m past this end of a deck's raised strip? Then the two short walls that guard a slab's end in mid-air (the V of
        /// EmitUnionLegs) stand down: they stood as concrete blocks at both edges of the median (North Sharon Amity Road, Johnston Road; none in the photos).</summary>
        static bool DjLands(CityMap map, CityMap.Edge e, UnionRun run, int end)
        {
            if (!DeckJointOn || run.median != DeckPairs.Median.Raised) return false; float s = end == 0 ? run.s0 : run.s1, d = end == 0 ? -1f : 1f;
            for (float x = 0.5f; x <= 12f; x += 0.5f)
            {
                float at = s + d * x; if (at >= 0f && at <= e.length) { if (!e.ElevatedAt(at)) return true; continue; }
                int node = end == 0 ? e.a : e.b; var ne = map.nodeEdges[node]; if (ne == null) return false; float over = at < 0f ? -at : at - e.length; var T = e.TangentAt(end == 0 ? 0f : e.length);
                foreach (int i in ne) { var o = map.edges[i]; if (o == e || o.link || o.a == o.b) continue; bool fwd = o.a == node; float h = Mathf.Min(over, o.length); if (Vector2.Dot(o.TangentAt(fwd ? 0f : o.length) * (fwd ? 1f : -1f), T * d) < 0.7f) continue; if (!o.ElevatedAt(fwd ? h : o.length - h)) return true; }
            }
            return false;
        }
        /// <summary>(tools) a wall that still stands on the median's side of a carriageway near a joint the median runs over.</summary>
        static void DjWallLeft(CityMap map, Trims t, CityMap.Edge e, float s0, float s1, int side, bool elev)
        {
            if (MsTrace == null || side <= 0 || !e.oneway || e.link) return; float s = 0.5f * (s0 + s1), S; MsChains(map); var c = msOf[e.index]; if (c == null && !e.bridge) return; S = c != null ? msAt[e.index] + s : 0f; float near = 99f;
            for (float d = 0f; d <= 26f && near > 98f; d += 1f) if (c != null ? DjStripAt(map, t, c, S + d) != 0 || DjStripAt(map, t, c, S - d) != 0 : (s + d <= e.length && DjDeckStripAt(map, t, e, s + d) != 0) || (s - d >= 0f && DjDeckStripAt(map, t, e, s - d) != 0)) near = d; if (near > 98f) return;
            var p = e.PointAt(s); Vector2 T = e.TangentAt(s); string tws = DjTwinAt(map, e, p, T, new Vector2(-T.y, T.x), out var tw, out float sTw, out float D, true) ? string.Format(System.Globalization.CultureInfo.InvariantCulture, "across e{0} {1:0.0} at {2:0.0} m {3}", tw.index, sTw, D, tw.ElevatedAt(sTw) ? "deck" : "ground") : "nothing across";
            MsTrace(string.Format(System.Globalization.CultureInfo.InvariantCulture, "WALL e{0} '{1}' {2:0.0}..{3:0.0} {4} strip {5:0} m off, {6} ({7:0.0},{8:0.0})", e.index, e.name, s0, s1, elev ? "deck" : "ground", near, tws, p.x, p.y));
        }

        /// <summary>The island of the approach, as wide as the survey has it, opens out to the strip on the deck over the last metres (1 in 20, or quicker where it has to).</summary>
        static void DjWiden(MsRun R)
        {
            if (R.joint == null) return;
            for (int q = 0; q < R.n; q++)
            {
                if (R.joint[q] == 0 || R.st[q] != MsIsland) continue;
                for (int d = -1; d <= 1; d += 2)
                {
                    float w = 0f; for (int j = q; j >= 0 && j < R.n && R.st[j] == MsIsland && Mathf.Abs(j - q) < 24; j += d) if (R.pk[j] != MpUnknown) w = Mathf.Max(w, Mathf.Max(R.pa[j] - R.ra[j], R.rb[j] - R.pb[j])); float slope = Mathf.Max(0.05f, w / 20f);
                    for (int j = q; j >= 0 && j < R.n && R.st[j] == MsIsland; j += d) { if (R.pk[j] == MpUnknown) continue; float x = slope * Mathf.Abs(R.S[j] - R.S[q]); R.pa[j] = Mathf.Min(R.pa[j], R.ra[j] + x); R.pb[j] = Mathf.Max(R.pb[j], R.rb[j] - x); }
                }
            }
        }
        /// <summary>A few metres of "paint" in the plan between the strip on a bridge and the island of its approach: the plan was read off the photo along the map's line, and its
        /// piece ends a little before the bridge does. No median is painted for three metres between two curbed ones (West W. T. Harris Boulevard): the island runs on.</summary>
        static bool DjPaintSlip(CityMap map, MsRun R, int i, out float a, out float b)
        {
            a = b = 0f; if (!DeckJointOn || R.joint == null) return false;
            bool Way(int j) => j >= 0 && j < R.n && (R.st[j] == MsIsland || (R.st[j] == MsOpen && MedianPlanAt(R.e[j], R.s[j], out _, out _) == MpPaint));
            for (int d = -1; d <= 1; d += 2)
            {
                int q = i, m = 0; while (m < DjFillN && Way(q) && R.joint[q] != 2) { q += d; m++; } if (m >= DjFillN || !Way(q) || R.joint[q] != 2) continue;
                int j = i; for (m = 0; m < DjFillN && Way(j); m++, j -= d)
                {
                    byte k = MedianPlanAt(R.e[j], R.s[j], out float ja, out float jb); if (k == MpPaint) continue; if (k == MpUnknown || k == MpPaved || R.st[j] != MsIsland) return false;
                    float oa = Mathf.Max(0f, ja - R.ra[j]), ob = Mathf.Max(0f, R.rb[j] - jb), w = R.rb[i] - R.ra[i]; if (oa + ob > w - MpMinM) { float f = Mathf.Max(0f, w - MpMinM) / Mathf.Max(0.01f, oa + ob); oa *= f; ob *= f; }
                    a = R.ra[i] + oa; b = R.rb[i] - ob; return b > a;
                }
            }
            return false;
        }
        static void DjMark(MsRun R, int i, int kind) => (R.joint ??= new byte[R.n])[i] = (byte)kind;
        /// <summary>Does the chain itself begin (or end) at this station, on the side away from the bridge?</summary>
        static bool DjChainEnd(MsRun R, int k, int d) => d < 0 ? R.i0 + k <= 0 : R.i0 + k >= R.c.len;

        static bool DjStation(CityMap map, MsRun R, MsChain c, int i, float S, float liftA, float liftB, byte st, bool joint)
        {
            S = Mathf.Clamp(S, 0f, c.len); var e = MsEdgeAt(map, c, S, out float s); var ea = MsEdgeAt(map, c, Mathf.Max(0f, S - 3f), out float sa); var eb = MsEdgeAt(map, c, Mathf.Min(c.len, S + 3f), out float sb); var T = (eb.PointAt(sb) - ea.PointAt(sa)).normalized;
            var P = e.PointAt(s); var N = new Vector2(-T.y, T.x); if (!DjTwinAt(map, e, P, T, N, out var tw, out float sTw, out float D)) return false; LineModel.Extents(e, s, out _, out float ep); LineModel.Extents(tw, sTw, out _, out float tp); float g = D - tp - ep;
            if (g < DjGapMinM || g > DjGapMaxM || Mathf.Abs(e.YAt(s) - tw.YAt(sTw)) > UnionSplitDyM) return false;
            R.S[i] = S; R.s[i] = s; R.e[i] = e.index; R.tw[i] = tw.index; R.ts[i] = sTw; R.P[i] = P; R.N[i] = N; R.D[i] = D; R.yP[i] = e.YAt(s); R.yQ[i] = tw.YAt(sTw); R.ra[i] = ep; R.rb[i] = D - tp; R.ya[i] = R.yP[i] + liftA; R.yb[i] = R.yQ[i] + liftB;
            // (a joint that lies on the street's own end: a metre on over the node, under the strip, further where the strip is wide; two decks do not end square: Harrisburg Road)
            if (joint && (S <= 0f || S >= c.len)) { float over = Mathf.Clamp(0.25f * g, DjNodeM, 2.5f); R.P[i] = P + T * (S <= 0f ? -over : over); }
            R.own[i] = e.index; R.fan[i] = -1; R.st[i] = st; R.wide[i] = false; if (R.meet != null) R.meet[i] = false; return true;
        }

        // ------------------------------------------------ the deck's median as the photo has it
        /// <summary>Bridges whose median is a kerbed island in the photo where the rule says a concrete wall (signed faster than 50 mph) or paint (narrower than 1.2 m)
        /// (x, z, metres round it): North Tryon Street at the north end (e1651: the wall's end parted in a Y on the deck, with a hole to the grass between its legs);
        /// South Clarkson Street (0.8 m wide, over the whole bridge and past both ends); South Boulevard over I-277 (one island over the whole bridge, a round end at the junction); West
        /// Woodlawn Road over I-77 (its wall parted in a Y at the west joint; the photo shows one narrow curbed island on over it).</summary>
        static readonly Vector3[] deckKerb = { new Vector3(8772f, 16548f, 70f), new Vector3(-4449f, 4269f, 20f), new Vector3(-2642f, 3866f, 40f), new Vector3(-6279f, -511f, 30f) };
        public static bool DeckKerbByPhoto(CityMap.Edge e)
        {
            if (!DeckJointOn || e == null) return false; var p = e.PointAt(0.5f * e.length); foreach (var c in deckKerb) if ((p - new Vector2(c.x, c.y)).sqrMagnitude < c.z * c.z) return true; return false;
        }
        /// <summary>Two carriageways the game carried on two bridges with the open air between them, where the overhead photo of 2023 shows ONE deck with one median
        /// over it (x, z of the middle between the two; 1 a curbed island, 0 paint alone). Fifteen others are two decks in the photo as well and stay so.</summary>
        static readonly Vector3[] deckOne =
        {
            new Vector3(-13137.5f, 6117f, 1f),     // Tuckaseegee Road, the south half (e20808 / e13143)
            new Vector3(15324.3f, 3917.9f, 1f),    // Albemarle Road over I-485
            new Vector3(8749.9f, 22053.7f, 0f),    // Derita Road
            new Vector3(-3641.9f, 24958.2f, 1f),   // Gilead Road over I-77
            new Vector3(14832.4f, 7600.3f, 1f),    // Harrisburg Road over I-485
            new Vector3(4563f, -16467.7f, 1f),     // Providence Road
            new Vector3(-5351.5f, 3199.6f, 1f),    // Remount Road over Irwin Creek
            new Vector3(-13447.9f, -1965.4f, 0f),  // Steele Creek Road over I-485
            new Vector3(5377.3f, 14151.1f, 1f),    // West W. T. Harris Boulevard over I-85
        };
        public static bool DeckOneByPhoto(CityMap.Edge a, CityMap.Edge b) => DeckOneMedian(a, b) != DeckPairs.Median.None;
        public static DeckPairs.Median DeckOneMedian(CityMap.Edge a, CityMap.Edge b)
        {
            if (!DeckJointOn || a.name != b.name) return DeckPairs.Median.None; var m = 0.5f * (a.PointAt(0.5f * a.length) + b.PointAt(0.5f * b.length));
            foreach (var c in deckOne) if ((m - new Vector2(c.x, c.y)).sqrMagnitude < 9f) return c.z > 0f ? DeckPairs.Median.Raised : DeckPairs.Median.Flush; return DeckPairs.Median.None;
        }
        /// <summary>(tools) the two halves of one street whose decks carry no median between them.</summary>
        public static void DjTwoDecks(CityMap.Edge a, CityMap.Edge b, float gap, string why)
        {
            if (MsTrace == null || !DeckJointOn || a.name != b.name) return; var p = a.PointAt(0.5f * a.length); MsTrace(string.Format(System.Globalization.CultureInfo.InvariantCulture, "TWODECKS e{0} e{1} '{2}' {3:0.0} m apart: {4} ({5:0},{6:0})", a.index, b.index, a.name, gap, why, p.x, p.y));
        }
        /// <summary>Stretches of a bridge parted by paint alone, end to end down the middle of the street (x, z, x, z), read from the overhead photos of 2023: the
        /// raised median of the deck stops at them with a round end.</summary>
        static readonly Vector4[] djPaint =
        {
            new Vector4(-9173.3f, -147.9f, -9190.0f, -133.6f),   // West Tyvola Road: from the island's round end, 13 m in from the west joint, on to where the halves meet
            new Vector4(-1090.6f, 4923.2f, -1138.2f, 4881.5f),   // North Davidson Street: the whole bridge
            new Vector4(-1731.1f, 2331.2f, -1758.2f, 2355.9f),   // East Morehead Street: the whole bridge and the short piece of the west half behind it (a turn lane between two yellow lines)
        };
        const float DjPaintW = 16f;
        /// <summary>How far p lies inside a painted stretch, along the street (under 0: outside by so much; -99 nowhere near one).</summary>
        static float DjPaintIn(Vector2 p)
        {
            float best = -99f;
            foreach (var q in djPaint)
            {
                Vector2 a = new Vector2(q.x, q.y), d = new Vector2(q.z, q.w) - a; float L = d.magnitude; if (L < 0.1f) continue; d /= L; var v = p - a; float x = Vector2.Dot(v, d);
                if (Mathf.Abs(v.x * d.y - v.y * d.x) > DjPaintW) continue; best = Mathf.Max(best, Mathf.Min(x, L - x));
            }
            return best;
        }
        static bool DjPaintAt(Vector2 p) => DeckJointOn && djPaint.Length > 0 && DjPaintIn(p) > 0f;
        static bool DjPainted(Vector3 a0, Vector3 b0, Vector3 a1, Vector3 b1, Vector3 org)
        {
            if (!DeckJointOn || djPaint.Length == 0) return false; Vector3 m0 = 0.5f * (a0 + b0) + org, m1 = 0.5f * (a1 + b1) + org; float w = 0.5f * Mathf.Max(Vector3.Distance(a0, b0), Vector3.Distance(a1, b1));
            return Mathf.Max(DjPaintIn(new Vector2(m0.x, m0.z)), DjPaintIn(new Vector2(m1.x, m1.z))) > -w;
        }

        /// <summary>One piece of the deck's strip with a painted stretch in it or just past it: the deck lies through under all of it, and the island on it as far as
        /// it goes, drawn in to its round end.</summary>
        static void DjPiece(Bucket bk, Bucket con, Vector3 a0, Vector3 b0, Vector3 a1, Vector3 b1, float v0, float v1, float gA, float gB, Vector3 org, float dk, bool deck)
        {
            Profile(DeckPairs.Median.Flush, a0, b0, prof0, out int n0); Profile(DeckPairs.Median.Flush, a1, b1, prof1, out int n1);
            for (int j = 0; j + 1 < Mathf.Min(n0, n1); j++) { float u0 = Mathf.Lerp(gA, gB, Mathf.Clamp01(profU[j])), u1 = Mathf.Lerp(gA, gB, Mathf.Clamp01(profU[j + 1])); bk.Up(prof0[j], prof1[j], prof1[j + 1], prof0[j + 1], new Vector2(u0, v0), new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, v0)); }
            if (deck) con.Down(a0 + Vector3.down * dk, b0 + Vector3.down * dk, b1 + Vector3.down * dk, a1 + Vector3.down * dk, new Vector2(0f, v0), new Vector2(1f, v0), new Vector2(1f, v1), new Vector2(0f, v1));
            int N = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(0.5f * (a0 + b0), 0.5f * (a1 + b1)) / 0.12f), 1, 64); var P = new Vector3[4]; var Q = new Vector3[4]; bool have = false;
            for (int i = 0; i <= N; i++)
            {
                float t = (float)i / N; Vector3 a = Vector3.Lerp(a0, a1, t), b = Vector3.Lerp(b0, b1, t); float w = new Vector2(b.x - a.x, b.z - a.z).magnitude; var m = 0.5f * (a + b) + org; float into = -DjPaintIn(new Vector2(m.x, m.z)), r = 0.5f * w; bool on = into >= 0f && w > 0.3f;
                if (on)
                {
                    float ins = into < r ? r - Mathf.Sqrt(Mathf.Max(0f, r * r - (r - into) * (r - into))) : 0f, bat = Mathf.Min(RaisedBatterM, r - ins), up = RaisedCurbM * Mathf.Clamp01(into / RaisedBatterM); var d = (b - a) / w; d.y = 0f; var dn = Vector3.down * RoadsideRules.EdgeDropM;
                    float ya(float x) => Mathf.Lerp(a.y, b.y, x / w); Vector3 At(float x, float y) { var p = a + d * x; p.y = ya(x) + y; return p; }
                    Q[0] = At(ins, 0f) + dn; Q[1] = At(ins + bat, up); Q[2] = At(w - ins - bat, up); Q[3] = At(w - ins, 0f) + dn;
                    if (have) for (int j = 0; j < 3; j++) DeckIsleQuad(con, P[j], Q[j], Q[j + 1], P[j + 1], org);
                    (P, Q) = (Q, P);
                }
                have = on;
            }
        }

        /// <summary>A narrow median does not open for a few metres just before the bridge because it measures a hand under the least width of an island there (Fred D.
        /// Alexander Boulevard: 1.18 m, 7 m of it paved between two noses; the photo has it unbroken).</summary>
        static bool DjNear(MsRun R, int i)
        {
            if (R.joint == null) return false;
            for (int d = -1; d <= 1; d += 2) for (int j = i; j >= 0 && j < R.n && R.st[j] != MsNone && Mathf.Abs(R.S[j] - R.S[i]) <= DjNarrowM; j += d) if (R.joint[j] != 0 && R.st[j] == MsIsland) return true;
            return false;
        }

        /// <summary>Asphalt under the joint itself, from edge to edge and a metre to either side: where two decks do not end square, a wedge of grass looked up between
        /// the island's end and the strip's (Harrisburg Road).</summary>
        static void DjFloor(MsRun R, Bucket bk, Vector3 o, Vector2 min, Vector2 max)
        {
            if (R.joint == null) return; const float L = 1f;
            for (int q = 0; q < R.n; q++)
            {
                if (R.joint[q] == 0 || R.st[q] == MsNone) continue; int p = q > 0 && R.st[q - 1] != MsNone ? q - 1 : q + 1 < R.n && R.st[q + 1] != MsNone ? q + 1 : -1; if (p < 0) continue; float ds = R.S[q] - R.S[p]; if (Mathf.Abs(ds) < 0.05f) continue;
                Vector3 a = R.V(q, R.ra[q], -MsDrop - 0.004f), b = R.V(q, R.rb[q], -MsDrop - 0.004f), t = new Vector3(R.N[q].y, 0f, -R.N[q].x), m = 0.5f * (a + b); if (m.x < min.x || m.x >= max.x || m.z < min.y || m.z >= max.y) continue; t.y = (0.5f * (R.yP[q] + R.yQ[q]) - 0.5f * (R.yP[p] + R.yQ[p])) / ds; float on = R.joint[q] == 2 ? L : 0.03f, b0 = ds > 0f ? L : on, b1 = ds > 0f ? on : L;   // (over a deck without a raised strip not a hand: it lay on the concrete)
                Vector3 v0 = a - t * b0, v1 = b - t * b0, v2 = b + t * b1, v3 = a + t * b1; if (MsArea(v0, v1, v2) < 0f) { (v0, v1) = (v1, v0); (v2, v3) = (v3, v2); } bk.Up(v0 - o, v1 - o, v2 - o, v3 - o, new Vector2(v0.x / 12f, v0.z / 12f), new Vector2(v1.x / 12f, v1.z / 12f), new Vector2(v2.x / 12f, v2.z / 12f), new Vector2(v3.x / 12f, v3.z / 12f));
            }
        }

        /// <summary>The asphalt the median pass laid round a joint (MsKeep) keeps off a bridge's own lanes: the pass knows the pavement on the ground only, and a flap of dark
        /// asphalt lay on the light deck beside the island's end (Johnston Road).</summary>
        static void DjClearDecks(CityMap map)
        {
            if (!DeckJointOn || msOut.Count == 0) return; List<Vector2> J = null; foreach (var R in msRuns) if (R.joint != null) for (int q = 0; q < R.n; q++) if (R.joint[q] != 0) (J ??= new List<Vector2>()).Add(R.P[q] + R.N[q] * (0.5f * (R.ra[q] + R.rb[q]))); if (J == null) return;
            for (int i = msOut.Count - 1; i >= 0; i--)
            {
                var c = Vector3.zero; foreach (var v in msOut[i].p) c += v.p; c /= msOut[i].p.Count; var m = new Vector2(c.x, c.z); bool near = false; foreach (var j in J) if ((j - m).sqrMagnitude < 144f) { near = true; break; } if (near && DjOverDeck(map, m)) msOut.RemoveAt(i);
            }
        }
        static bool DjOverDeck(CityMap map, Vector2 q)
        {
            msSegs2.Clear(); map.EdgeSegsInRect(q - Vector2.one * 16f, q + Vector2.one * 16f, msSegs2);
            foreach (int pk in msSegs2)
            {
                var o = map.edges[pk >> 12]; int k = pk & 0xFFF; if (o.tunnel || k + 1 >= o.pts.Length) continue; Vector2 a = o.pts[k], d = o.pts[k + 1] - a; float L = d.magnitude; if (L < 1e-3f) continue; d /= L; float t = Vector2.Dot(q - a, d); if (t < 0f || t > L) continue;
                float s = o.s[k] + (o.s[k + 1] - o.s[k]) * (t / L); if (!o.ElevatedAt(s)) continue; float lat = Vector2.Dot(q - a, new Vector2(-d.y, d.x)); LineModel.Extents(o, s, out float m, out float p); if (lat > -m + 0.02f && lat < p - 0.02f) return true;
            }
            return false;
        }
        /// <summary>Trace only: why a deck's strip ends here.</summary>
        static void DjStripStop(CityMap map, CityMap.Edge X, int side, int[] across, float x)
        {
            var p = X.PointAt(x); string why = "nothing across";
            if (FootOn(map, across, p, 0.5f, out var Y, out float y, out float d) && Y != X) { LineModel.Extents(X, x, out float xm, out float xp); LineModel.Extents(Y, y, out float ym, out float yp); why = $"e{Y.index} at {y:0.0}: side {SideToward(X, x, Y.PointAt(y))}, step {X.YAt(x) - Y.YAt(y):0.00}, gap {d - (side > 0 ? xp : xm) - (SideToward(Y, y, p) > 0 ? yp : ym):0.00}, deck {X.ElevatedAt(x)}/{Y.ElevatedAt(y)}"; }
            MsTrace(System.FormattableString.Invariant($"STOP e{X.index} '{X.name}' side {side} at {x:0.0} of {X.length:0.0}: {why}"));
        }
        /// <summary>The tops at a joint: concrete, and all of a short island between a split and a deck.</summary>
        static void DjTops(MsRun R)
        {
            if (R.joint == null) return;
            for (int q = 0; q < R.n; q++)
            {
                if (R.joint[q] == 0 || R.st[q] != MsIsland) continue; int a = q, b = q; while (a > 0 && R.st[a - 1] == MsIsland) a--; while (b < R.n - 1 && R.st[b + 1] == MsIsland) b++;
                bool all = R.S[b] - R.S[a] <= DjSplitM && a > 0 && b < R.n - 1 && !R.wide[a - 1] && !R.wide[b + 1]; for (int i = a; i <= b; i++) if (all || Mathf.Abs(R.S[i] - R.S[q]) <= DjConcM) R.top[i] = MedianTopConcrete;
                if (R.joint[q] == 2) R.k[q] = Mathf.Min(R.k[q], (RaisedCurbM - 0.012f + RoadsideRules.EdgeDropM) / (CurbH + RoadsideRules.EdgeDropM));   // (down to the height of the strip on the deck)
            }
        }
    }
}
