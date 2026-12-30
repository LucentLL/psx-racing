using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  THE LAST STEPS TO THE SPLIT HAVE AN OWNER (GROUND, PC145). Beside the rounded end of a median lay a pit: the median's concrete bed or grass, 3 to 9 in under the
    //  road, 27 of them in PC144's first bake, three of the same kind in PC143 (Statesville Avenue, Westinghouse Boulevard).
    //
    //  THE CAUSE. MsRead asks at every metre of a carriageway for the other half straight across. Where the two halves meet in one node, and where one of them changes its
    //  piece on a bend, the line across finds none over the last 1 to 4 m ("no twin"), and a station without an answer is laid by nobody: neither island nor asphalt.
    //  MsSplitGore paved that wedge, but only behind an opening, not behind an island that runs up to the split; and only up to 1.2 m inside the mapped inner edges, so
    //  where a surveyed junction ends its pavement further out than that a strip stayed open there too.
    //
    //  THE RULE    1. the wedge from the last station to the node, and SwPastM on along the road that goes on undivided, is paved behind an island and behind paved
    //                 stations as well, from one half's outer edge to the other's (less SwInM). Only what no drawn pavement covers is laid, so nothing is laid twice;
    //              2. up to SwGapM without an answer between two stations with one take theirs, eased from one to the other; where the pavement was not found under a narrow
    //                 strip (Kenilworth Avenue), up to SwLongM.
    //              3. the wedge lies on the heights of the pavement round it, not on the two mapped lines' own (a crossing's slab is up to 3 in above or below those).
    //  Land stays land: a wide green, a corner's own land, a deck and a track are left alone.
    //  PSX_CITY_SPLITWEDGE=1 (OFF: as PC144).
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool SplitWedgeOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SPLITWEDGE") != "0";
        const float SwGapM = 8f, SwLongM = 25f, SwOverM = 1.2f, SwInM = 0.6f, SwPastM = 2.5f, SwHoleM = 4f, SwBackM = 6f;
        public static int SwWedges, SwGaps; public static float SwGapsM;

        /// <summary>One end of an opening or an island at a split: the station's line, the way to the node, and from where to where the land takes the heights round it.</summary>
        sealed class SwEnd { public Vector2 P, T; public float S, back, len; }
        static SwEnd swNow;
        static SwEnd SwEndNear(MsRun R, int i) { if (R.swEnds != null) foreach (var q in R.swEnds) if (q.back > 0f && Mathf.Abs(R.S[i] - q.S) < q.back + 1.1f) return q; return null; }
        /// <summary>A point of the wedge on the pavement round it: what is drawn nearest in sixteen directions, the near ones most; eased in from the median's own height.</summary>
        static float SwSoft(SwEnd s, Vector3 p)
        {
            var q = new Vector2(p.x, p.z); float w = Mathf.Clamp01((Vector2.Dot(q - s.P, s.T) + s.back) / s.len); if (w <= 0f) return p.y; float sum = 0f, ys = 0f;
            for (int k = 0; k < 8; k++)
            {
                float a = k * Mathf.PI / 8f; MsCut(q, new Vector2(Mathf.Cos(a), Mathf.Sin(a)), 0.01f, p.y, p.y); float dp = 9f, yp = 0f, dm = 9f, ym = 0f;
                foreach (var v in msIv) { if (v.d0 >= 0f && v.d0 < dp) { dp = v.d0; yp = v.y0; } if (v.d1 <= 0f && -v.d1 < dm) { dm = -v.d1; ym = v.y1; } }
                if (dp < 9f && Mathf.Abs(yp - p.y) < 0.35f) { float g = 1f / Mathf.Max(1e-4f, dp * dp); sum += g; ys += g * yp; } if (dm < 9f && Mathf.Abs(ym - p.y) < 0.35f) { float g = 1f / Mathf.Max(1e-4f, dm * dm); sum += g; ys += g * ym; }
            }
            return sum > 0f ? Mathf.Lerp(p.y, ys / sum, w) : p.y;
        }
        /// <summary>How far out from a road's line the wedge may reach: to the edge the lines say, less SwInM, and no farther than pavement is drawn there.</summary>
        static float SwOuter(Vector2 c, Vector2 outw, float y, float from, float ext)
        {
            MsCut(c, outw, 1f, y, y); float at = from, far = float.NaN; foreach (var v in msIv) { if (v.d1 < from) continue; if (v.d0 > at + SwHoleM) break; at = Mathf.Max(at, v.d1); far = at; }
            return float.IsNaN(far) ? from : Mathf.Max(from, Mathf.Min(ext - SwInM, far));
        }
        // (the wings, over the two carriageways themselves, are laid where the pavement drawn there has a hole; they are no land of the median: nothing is cleared under them)
        /// <summary>The land between the last station and the node: rows across both halves, each from outer edge to outer edge over the two inner ones.</summary>
        static void SwGore(CityMap map, MsRun R, int d)
        {
            const int K = 8; var dn = Vector3.up * RoadsideRules.EdgeDropM;
            for (int i = 0; i < R.n; i++)
            {
                if (R.st[i] == MsNone || R.tw[i] < 0 || R.sub || (i + d >= 0 && i + d < R.n && R.st[i + d] != MsNone) || !CityParts.Here(R.P[i])) continue; var e = map.edges[R.e[i]]; var w = map.edges[R.tw[i]]; if (e.index == w.index) continue;
                bool open = R.st[i] == MsOpen; if (i + d >= 0 && i + d < R.n && (R.wide[i + d] || MsMeets(R, i + d))) continue; if (!open && MsJoint(R, i)) continue;
                float se = d > 0 ? e.length - R.s[i] : R.s[i]; int node = d > 0 ? e.b : e.a; if (se > (open ? MsGoreM : SwGapM)) continue; bool wA = w.a == node; if (!wA && w.b != node) continue; float sw = wA ? R.ts[i] : w.length - R.ts[i]; if (sw > (open ? MsGoreM : SwGapM)) continue;
                // a half's inner edge (towards the other) and its outer one, so far before the node
                void At(CityMap.Edge q, float back, bool atA, out Vector3 inn, out Vector3 outr) { float s = Mathf.Clamp(atA ? back : q.length - back, 0f, q.length); var T = q.TangentAt(s); var L = new Vector2(-T.y, T.x); LineModel.Extents(q, s, out float em, out float ep); var c = q.PointAt(s); float y = q.YAt(s); var a = c + L * ep; var b = c - L * SwOuter(c, -L, y, -ep, em); inn = new Vector3(a.x, y + MtDy(map, surfTrims, q, s, 1f), a.y) - dn; outr = new Vector3(b.x, y + MtDy(map, surfTrims, q, s, 0f), b.y) - dn; }
                At(e, se, d < 0, out _, out var eo0); At(w, sw, wA, out _, out var wo0); Vector3 ei0 = R.V(i, R.ra[i], 0f) - dn, wi0 = R.V(i, R.rb[i], 0f) - dn; var ab = new Vector2(wo0.x - eo0.x, wo0.z - eo0.z); bool shut = false; SwWedges++;
                var end = new SwEnd { P = R.P[i], T = new Vector2(R.N[i].y, -R.N[i].x) * d, S = R.S[i], back = open ? SwGapM : 0f, len = open ? SwGapM : Mathf.Clamp(se, 0.3f, 1.5f) }; (R.swEnds ??= new List<SwEnd>()).Add(end);
                void Lay(bool wing, Vector3 a, Vector3 b, Vector3 c, Vector3 f) { if (Mathf.Abs(MsArea(a, b, c)) + Mathf.Abs(MsArea(a, c, f)) < 1e-3f) return; if (wing) { (R.wings ??= new List<Vector3[]>()).Add(new[] { a, b, c, f }); (R.wingE ??= new List<int>()).Add(R.e[i]); (R.wingEnd ??= new List<SwEnd>()).Add(end); } else { (R.gores ??= new List<Vector3[]>()).Add(new[] { a, b, c, f }); (R.goreE ??= new List<int>()).Add(R.e[i]); (R.goreEnd ??= new List<SwEnd>()).Add(end); } if (MsTrace != null) MsTrace(string.Format(System.Globalization.CultureInfo.InvariantCulture, "GQ n{0} {1} ({2:0.00},{3:0.00}) ({4:0.00},{5:0.00}) ({6:0.00},{7:0.00}) ({8:0.00},{9:0.00})", node, wing ? "wing" : "mid", a.x, a.z, b.x, b.z, c.x, c.z, f.x, f.z)); }
                void Row(Vector3 eo1, Vector3 ei1, Vector3 wi1, Vector3 wo1)
                {
                    shut |= Vector2.Dot(new Vector2(wi1.x - ei1.x, wi1.z - ei1.z), ab) <= 0f; if (shut) ei1 = wi1 = 0.5f * (ei1 + wi1);   // (past the point where the two inner edges cross there is one seam)
                    Lay(true, eo0, ei0, ei1, eo1); Lay(false, ei0, wi0, wi1, ei1); Lay(true, wi0, wo0, wo1, wi1); eo0 = eo1; ei0 = ei1; wi0 = wi1; wo0 = wo1;
                }
                for (int k = 1; k <= K; k++) { float f = 1f - k / (float)K; At(e, se * f, d < 0, out var ei1, out var eo1); At(w, sw * f, wA, out var wi1, out var wo1); Row(eo1, ei1, wi1, wo1); }
                // and on over the seam with the one road that goes on undivided
                CityMap.Edge go = null; int others = 0; foreach (int oi in map.nodeEdges[node]) if (oi != e.index && oi != w.index) { others++; go = map.edges[oi]; }
                if (others == 1 && go.a != go.b && go.length > SwPastM + 1f)
                {
                    bool gA = go.a == node; float s = gA ? SwPastM : go.length - SwPastM; var T = go.TangentAt(s); var L = new Vector2(-T.y, T.x); LineModel.Extents(go, s, out float em, out float ep); var c = go.PointAt(s); float y = go.YAt(s); var p = c + L * SwOuter(c, L, y, 0f, ep); var m = c - L * SwOuter(c, -L, y, 0f, em);
                    var P = new Vector3(p.x, y + MtDy(map, surfTrims, go, s, 1f), p.y) - dn; var M = new Vector3(m.x, y + MtDy(map, surfTrims, go, s, 0f), m.y) - dn; if (Vector2.Dot(new Vector2(P.x - M.x, P.z - M.z), ab) < 0f) { var x = P; P = M; M = x; } var cc = new Vector3(c.x, y + MtDyAt(map, surfTrims, go, s, 0f), c.y) - dn; if (Vector2.Dot(new Vector2(cc.x - 0.5f * (eo0.x + wo0.x), cc.z - 0.5f * (eo0.z + wo0.z)), new Vector2(R.N[i].y, -R.N[i].x) * d) > 0f) { shut = true; Row(M, cc, cc, P); }
                }
                if (MsTrace != null) MsTrace(string.Format(System.Globalization.CultureInfo.InvariantCulture, "GORE c{0} S{1:0} e{2} tw e{3} n{4} se {5:0.0} sw {6:0.0} state {7} roads {8} ({9:0.0},{10:0.0})", R.c.id, R.S[i], e.index, w.index, node, se, sw, R.st[i], others, R.P[i].x, R.P[i].y));
                // the holes in the two carriageways themselves beside the last rows
                {
                    At(e, se, d < 0, out _, out var ep0); At(w, sw, wA, out _, out var wp0); int a = i;
                    for (int j = i - d; j >= 0 && j < R.n && Mathf.Abs(R.S[j] - R.S[i]) <= SwBackM && R.st[j] != MsNone && R.e[j] == R.e[i] && R.tw[j] == R.tw[i]; j -= d)
                    {
                        if (Mathf.Abs(R.S[j] - R.S[a]) < 1.4f) continue; At(e, d > 0 ? e.length - R.s[j] : R.s[j], d < 0, out _, out var ep1); At(w, wA ? R.ts[j] : w.length - R.ts[j], wA, out _, out var wp1);
                        Lay(true, ep1, R.V(j, R.ra[j], 0f) - dn, R.V(a, R.ra[a], 0f) - dn, ep0); Lay(true, R.V(j, R.rb[j], 0f) - dn, wp1, wp0, R.V(a, R.rb[a], 0f) - dn); ep0 = ep1; wp0 = wp1; a = j;
                    }
                }
                // (an opening's last rows reach into both halves too, where a surveyed junction ends its slab inside the lane)
                if (open) { R.fill ??= new bool[R.n]; for (int j = i; j >= 0 && j < R.n && Mathf.Abs(R.S[j] - R.S[i]) < SwGapM && R.st[j] == MsOpen; j -= d) R.fill[j] = true; }
            }
        }

        static void SwFill(CityMap map, Trims trims, MsRun R, byte[] reason, byte[] track, List<Vector2> own, string[] why)
        {
            if (!SplitWedgeOn) return; int n = R.n;
            for (int i = 0; i < n;)
            {
                if (R.st[i] != MsNone) { i++; continue; }
                int a = i; while (i < n && R.st[i] == MsNone) i++; int p = a - 1, q = i; if (p < 0 || q >= n || R.tw[p] < 0 || R.tw[q] < 0 || !CityParts.Here(R.P[a])) continue;
                float L = R.S[q] - R.S[p]; bool ok = L <= SwLongM && L > 0.1f, blind = false;
                for (int j = a; j < q && ok; j++) { ok = reason[j] != 0 && !R.wide[j] && !MsMeets(R, j) && (track == null || track[j] == 0) && !map.edges[R.e[j]].ElevatedAt(R.s[j]); blind |= reason[j] == 1; }
                if (!ok || (blind && L > SwGapM) || (track != null && (track[p] != 0 || track[q] != 0))) continue;
                R.fill ??= new bool[n]; SwGaps++; SwGapsM += L - 1f;
                for (int j = a; j < q; j++)
                {
                    float t = (R.S[j] - R.S[p]) / L; int g = t < 0.5f ? p : q; var e = map.edges[R.e[j]]; R.fill[j] = true;
                    if (R.tw[j] < 0) { R.tw[j] = R.tw[g]; R.ts[j] = R.ts[g]; R.D[j] = Mathf.Lerp(R.D[p], R.D[q], t); R.yP[j] = e.YAt(R.s[j]) + MtDy(map, surfTrims, e, R.s[j], 1f); R.yQ[j] = Mathf.Lerp(R.yQ[p], R.yQ[q], t); }
                    R.ra[j] = Mathf.Lerp(R.ra[p], R.ra[q], t); R.rb[j] = Mathf.Lerp(R.rb[p], R.rb[q], t); R.ya[j] = Mathf.Lerp(R.ya[p], R.ya[q], t); R.yb[j] = Mathf.Lerp(R.yb[p], R.yb[q], t); R.fan[j] = R.fan[g]; R.own[j] = R.own[g];
                    // an island runs on only between two islands with nothing in the way
                    bool isle = R.st[p] == MsIsland && R.st[q] == MsIsland && !MsInOpen(own, R.S[j]);
                    if (isle) { MsCut(R.P[j], R.N[j], R.D[j], R.yP[j], R.yQ[j]); foreach (var v in msIv) if (v.d0 > R.ra[j] + 0.06f && v.d1 < R.rb[j] - 0.06f && v.d1 - v.d0 > 0.15f) { isle = false; break; } }
                    R.st[j] = isle ? MsIsland : MsOpen; if (isle && R.seam != null) R.seam[j] = R.seam[p] && R.seam[q]; if (why != null) why[j] = "filled: " + why[j];
                }
            }
        }
    }
}
