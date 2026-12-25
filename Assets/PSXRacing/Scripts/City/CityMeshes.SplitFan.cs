using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    public static partial class LineModel
    {
        /// <summary>The lane lines over the pavement where a road parts round its median (CityMeshes.SfLines). OFF until it is counted.</summary>
        public static bool SplitFanOn = Part143("PSX_CITY_SPLITFAN", false);
        /// <summary>The concrete gutter goes on along a curb that has no sidewalk behind it (CityMeshes.Walks). The county has no walk on that side: the curb alone is laid, and only there
        /// the 2 ft of gutter were missing, while each corner and each slab next to it has them: the curb line stepped by 2 ft at both ends (North Tryon n10922, West Sugar Creek n8087). OFF until it is looked at.</summary>
        public static bool PanCurbOn = Part143("PSX_CITY_PANCURB", false);
        /// <summary>The traffic drives between the painted lines where the road changes along the way (CityTraffic.CarLines). OFF until it is looked at.</summary>
        public static bool CarLinesOn = Part143("PSX_CITY_CARLINES", false);
        /// <summary>The short islands on Beatties Ford Road stand in the center turn lane, as in the photograph (CityMeshes.IslandLineAt). OFF until it is looked at.</summary>
        public static bool IslandLinesOn = Part143("PSX_CITY_ISLANDLINES", false);
        /// <summary>The yellow line along the median runs on past a turn bay that goes through the median, open only where the bay crosses it (West Sugar Creek n11733; ThroughLines dropped it over the whole slab, up to 35 m). OFF until it is counted.</summary>
        public static bool CrossLineOn = Part143("PSX_CITY_CROSSLINE", false);
    }

    // ======================================================================
    //  A ROAD PARTS ROUND ITS MEDIAN AND KEEPS ITS LINES (LANES, 12-25)
    //
    //  Providence Road at n8901, West Sugar Creek Road at n8087, Old
    //  Statesville Road at n5045: about 100 ft of bare pavement before the
    //  median, in the baked tiles of PC142 as in every picture of mine. Such a
    //  junction without a surveyed outline is the plain slab between its arms,
    //  and the slab's lines (ThroughLines) want one road that goes straight
    //  through and side roads at 60 degrees and more: the second half of the
    //  divided road is neither, so nothing was painted.
    //
    //  Here each half takes its own side of the two-way road: the yellow line
    //  on that side runs to the half's yellow line along its median, the lane
    //  lines run from lane to lane, counted from the outer kerb, an edge line
    //  where both roads have one. A lane the half has more begins where there
    //  is width for it.
    // ======================================================================
    public static partial class CityMeshes
    {
        /// <summary>A link from this half of a divided road through the median to the other half (a left turn or U turn bay). dir: this half's travel at n.</summary>
        static bool MedianBay(CityMap map, CityMap.Edge link, int n, CityMap.Edge half, Vector2 dir)
        {
            if (!link.link || link.a == link.b || link.length > 120f || string.IsNullOrEmpty(half.name)) return false; int m = link.a == n ? link.b : link.a;
            foreach (int i in map.nodeEdges[m]) { var x = map.edges[i]; if (x == link || !x.oneway || x.link || x.name != half.name) continue; var t = x.a == m ? x.TangentAt(0f) : x.TangentAt(x.length); if (Vector2.Dot(t, dir) < -0.5f) return true; }
            return false;
        }
        /// <summary>The partners of A's lines among B's on one half of a divided road past a turn bay: counted from the outer curb inwards, each to the next of its kind. The half may still be
        /// moving sideways to its place there (West Sugar Creek: 6 m over the first 20), so the lines' places alone do not find them. At most 1 m aside for every 6 m of slab, or not at all.</summary>
        static int[] BayPartners(LineModel.Layout layA, LineModel.Layout layB, float sgnA, float sgnB, float dist)
        {
            int Rank(LineModel.Layout l, LineModel.LineAt x) => l.kind[x.k] == LineModel.KEdgeP || l.kind[x.k] == LineModel.KEdgeM ? 9 : l.kind[x.k];
            int[] Order(List<LineModel.LineAt> l, float sg) { var o = new int[l.Count]; for (int i = 0; i < o.Length; i++) o[i] = i; System.Array.Sort(o, (i, j) => (sg * l[i].lat).CompareTo(sg * l[j].lat)); return o; }   // from the right of travel to the left
            var oa = Order(tpLinesA, sgnA); var ob = Order(tpLinesB, sgnB); var r = new int[tpLinesA.Count]; for (int i = 0; i < r.Length; i++) r[i] = -1; int nx = 0;
            for (int i = 0; i < oa.Length; i++) for (int j = nx; j < ob.Length; j++)
                if (Rank(layA, tpLinesA[oa[i]]) == Rank(layB, tpLinesB[ob[j]]) && Mathf.Abs(sgnA * tpLinesA[oa[i]].lat - sgnB * tpLinesB[ob[j]].lat) <= Mathf.Max(0.3f, dist / 6f)) { r[oa[i]] = ob[j]; nx = j + 1; break; }
            return r;
        }
        /// <summary>SHORT ISLANDS IN A CENTER TURN LANE (LANES, 12-25). Beatties Ford Road north of LaSalle Street: four islands of 34 to 56 m in one center turn lane. The game hatched the
        /// lane from island to island and swung a yellow line round each nose and back; the photograph has two straight yellow lines, the turn lane's broken ones inside, and the
        /// island between them. At these eight ends no hatch and no curve: the lines of the halves lie on the two-way road's own already.</summary>
        static readonly HashSet<int> islandLineNodes = new HashSet<int> { 10229, 10230, 10231, 10232, 10233, 10234, 10236, 10238 };
        static bool IslandLineAt(CityMap map, int n) => LineModel.IslandLinesOn && map.listHash == 0xb2aa3453u && islandLineNodes.Contains(n);
        public static float PanCurbM;   // (tools) metres of gutter along a curb alone
        const float SfMinLane = 2.75f;   // 9 ft: narrower than that and the line between two lanes is not begun yet
        struct SfEnd { public CityMap.Edge e; public float s; public int k; public byte kind; public Vector2 p; public float q; }

        /// <summary>The two-way road, the half that leaves and the half that arrives, at a node with just these three.</summary>
        static bool SfArms(CityMap map, int n, out CityMap.Edge T, out CityMap.Edge O, out CityMap.Edge I)
        {
            T = O = I = null; var at = map.nodeEdges[n]; if (at == null || at.Count != 3) return false;
            foreach (int ei in at)
            {
                var x = map.edges[ei]; if (x.a == x.b || x.link || x.roundabout || IsJcl(x)) return false;
                if (!x.oneway) { if (T != null) return false; T = x; } else if (x.a == n) O = x; else I = x;
            }
            if (T == null || O == null || I == null) return false; var d = OutDir(T, n); return Vector2.Dot(OutDir(O, n), d) < -0.5f && Vector2.Dot(OutDir(I, n), d) < -0.5f;
        }

        static readonly List<int> sfOver = new List<int>(4);   // the nodes stepped over (the last split asked)
        /// <summary>A half whose first piece lies inside the junction's own pavement (a turn lane joins 15 m on: Sharon Road n7377) goes on in the next one straight ahead. The node its drawn part begins at.</summary>
        static int SfOut(CityMap map, Trims trims, ref CityMap.Edge H, int n)
        {
            if (H.a == n) sfOver.Clear(); int at = n; bool goes = H.a == n;   // (the leaving half is asked first)
            for (int step = 0; step < 3 && trims.Internal(H.index); step++)
            {
                int far = goes ? H.b : H.a; var d = goes ? H.TangentAt(H.length) : -H.TangentAt(0f); CityMap.Edge on = null; float best = 0.9f;
                foreach (int xi in map.nodeEdges[far]) { var x = map.edges[xi]; if (x.index == H.index || !x.oneway || x.link || x.a == x.b || (goes ? x.a : x.b) != far) continue; float f = Vector2.Dot(goes ? x.TangentAt(0f) : -x.TangentAt(x.length), d); if (f > best) { best = f; on = x; } }
                if (on == null) return at; H = on; at = far; sfOver.Add(far);
            }
            return at;
        }

        static Vector2 SfCurve(Vector2 a, Vector2 da, Vector2 b, Vector2 db, float u)
        {
            float L = (b - a).magnitude, u2 = u * u, u3 = u2 * u; return (2f * u3 - 3f * u2 + 1f) * a + (u3 - 2f * u2 + u) * L * da + (3f * u2 - 2f * u3) * b + (u3 - u2) * L * db;
        }

        static readonly List<LineModel.LineAt> sfT = new List<LineModel.LineAt>(12), sfH = new List<LineModel.LineAt>(12), sfD = new List<LineModel.LineAt>(12); const float SfHeadM = 3f;
        /// <summary>The lines over the slab where a road parts, into <see cref="throughStrips"/>. False: not such a place, or nothing to paint.</summary>
        static bool SfLines(CityMap map, Trims trims, int n, Vector3 origin, System.Text.StringBuilder tell = null)
        {
            if (!SfArms(map, n, out var T, out var O, out var I) || CpPatched(map, n)) return false; int nO = SfOut(map, trims, ref O, n), nI = SfOut(map, trims, ref I, n); if (trims.Internal(T.index) || trims.Internal(O.index) || trims.Internal(I.index)) return false;
            var cl = trims.ClusterOfNode(n); if (cl != null) foreach (int q in cl.nodes) if (q != n && !sfOver.Contains(q)) return false;   // (on a bridge too: the lines lie on the slab whatever carries it, West Tyvola Road n10743)
            int ctl = CitySignals.ControlAt(map, trims, n, T.index, O.index, out bool stops); if (ctl == 4 || ctl == 3 || stops) return false;
            bool tA = T.a == n; float sT = tA ? trims.atA[T.index] : T.length - trims.atB[T.index]; var layT = LineModel.LayoutOf(T); SpRibbonLines(T, sT, sfT); if (sfT.Count == 0) return false;
            // travel: out of the two-way road, into the halves; "left" of it is + in every number below
            float sgT = tA ? -1f : 1f; var dT = T.TangentAt(sT) * sgT; var pT = T.PointAt(sT); var rT = RightAt(map, trims, T, sT, out _);
            float yl = float.MinValue, yr = float.MaxValue; int kl = -1, kr = -1;
            foreach (var l in sfT) { byte k = layT.kind[l.k]; if (k != LineModel.KYellow) continue; float left = l.lat * sgT; if (left > yl) { yl = left; kl = l.k; } if (left < yr) { yr = left; kr = l.k; } }
            if (kl < 0 || kr < 0) return false; int before = throughStrips.Count; LineModel.Extents(T, sT, out float tM, out float tP);
            for (int side = 0; side < 2; side++)
            {
                bool right = side == 0; var H = right ? O : I; bool hA = H.a == (right ? nO : nI); float sH = hA ? trims.atA[H.index] : H.length - trims.atB[H.index], sgH = hA ? 1f : -1f, lr = right ? -1f : 1f;
                var layH = LineModel.LayoutOf(H); var dH = H.TangentAt(sH) * sgH; var pH = H.PointAt(sH); var rH = RightAt(map, trims, H, sH, out _); if (Vector2.Dot(dT, dH) < 0.5f) continue;
                int ky = LineOfKind(layH, LineModel.KEdgeP); if (ky < 0) continue; float yH = float.NaN; LineModel.LinesAt(H, sH, sfH); foreach (var l in sfH) if (l.k == ky) yH = l.lat; if (float.IsNaN(yH)) continue; SpRibbonLines(H, sH, sfH);
                // the outer kerb of both, and each line's distance from it
                LineModel.Extents(H, sH, out float hM, out _); float eT = right ? (sgT > 0f ? -tM : tP) : (sgT > 0f ? tP : -tM), eH = -hM; Vector2 E0 = pT + rT * eT, E1 = pH + rH * eH, Y0 = pT + rT * ((right ? yr : yl) * sgT), Y1 = pH + rH * yH;
                float chord = (Y1 - Y0).magnitude; if (chord < 0.5f) continue; 
                // (each line arrives as it runs there, not as the road's middle line does: the half swings out under its lines, and a yellow line that followed it jogged before the nose: North Tryon n10922, West Sugar Creek n8087)
                Vector2 At(CityMap.Edge e, float s, float lat) => e.PointAt(s) + LineModel.LineNormal(e, s) * lat; float LatOf(CityMap.Edge e, float s, int k, float or) { LineModel.LinesAt(e, s, sfD); foreach (var l in sfD) if (l.k == k) return l.lat; return or; }
                float KerbOf(CityMap.Edge e, float s, bool plus) { LineModel.Extents(e, s, out float m9, out float p9); return plus ? p9 : -m9; }
                Vector2 Dir(CityMap.Edge e, float s0, float s1, float l0, float l1, Vector2 or) { var d = At(e, s1, l1) - At(e, s0, l0); return d.sqrMagnitude > 0.01f && Vector2.Dot(d.normalized, or) > 0.7f ? d.normalized : or; }
                float bT = sT - sgT * SfHeadM, fH = sH + sgH * SfHeadM; int kT = right ? kr : kl; float yT = (right ? yr : yl) * sgT;
                Vector2 yT0 = Dir(T, bT, sT, LatOf(T, bT, kT, yT), LatOf(T, sT, kT, yT), dT), yH1 = Dir(H, sH, fH, LatOf(H, sH, ky, yH), LatOf(H, fH, ky, yH), dH), eT0 = Dir(T, bT, sT, KerbOf(T, bT, eT > 0f), KerbOf(T, sT, eT > 0f), dT), eH1 = Dir(H, sH, fH, KerbOf(H, sH, eH > 0f), KerbOf(H, fH, eH > 0f), dH);
                var way = SfWay(E0, eT0, E1, eH1); var yel = SfWay(Y0, yT0, Y1, yH1);
                Vector2 Off(float u, float q) { var c = SfAt(way, u); var g = SfAt(way, Mathf.Min(1f, u + 0.01f)) - SfAt(way, Mathf.Max(0f, u - 0.01f)); g = g.sqrMagnitude > 1e-9f ? g.normalized : dT; return c + new Vector2(-g.y, g.x) * (-lr * q); }
                float Room(Vector2 p) { float best = float.MaxValue; for (int i = 0; i + 1 < yel.Count; i++) { var a = yel[i]; var d = yel[i + 1] - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, d) / Mathf.Max(1e-6f, d.sqrMagnitude)); best = Mathf.Min(best, (a + d * t - p).magnitude); } return best; }
                // 1. the yellow line of this side
                SfStrip(T, right ? kr : kl, sT, sgT, u => SfAt(yel, u), rT * sgT, rH * sgH, origin, null);
                // 2. the lane lines, from the outer kerb in
                var a0 = new List<SfEnd>(4); var b0 = new List<SfEnd>(4);
                foreach (var l in sfT) if (layT.kind[l.k] == LineModel.KWhiteDash && (right ? l.lat * sgT < yr : l.lat * sgT > yl)) a0.Add(new SfEnd { e = T, s = sT, k = l.k, q = Mathf.Abs(l.lat - eT), p = pT + rT * l.lat });
                foreach (var l in sfH) if (layH.kind[l.k] == LineModel.KWhiteDash) b0.Add(new SfEnd { e = H, s = sH, k = l.k, q = Mathf.Abs(l.lat - eH), p = pH + rH * l.lat });
                a0.Sort((x, y) => x.q.CompareTo(y.q)); b0.Sort((x, y) => x.q.CompareTo(y.q)); int na = 0, nb = 0;
                while (na < a0.Count || nb < b0.Count)
                {
                    bool two = na < a0.Count && nb < b0.Count; float dq = two ? a0[na].q - b0[nb].q : 0f; if (two && Mathf.Abs(dq) > 1.7f) two = false;
                    if (two)
                    {
                        var A = a0[na++]; var B = b0[nb++]; float qa = A.q, qb = B.q; Vector2 pa = A.p, pb = B.p;
                        SfStrip(T, A.k, sT, sgT, u => u <= 0f ? pa : u >= 1f ? pb : Off(u, Mathf.Lerp(qa, qb, u * u * (3f - 2f * u))), rT * sgT, rH * sgH, origin, null);
                    }
                    else if (nb < b0.Count && (na >= a0.Count || b0[nb].q < a0[na].q))
                    {   // a lane more on the half: from where there is width for it on
                        var B = b0[nb++]; float q = B.q; var pb = B.p; SfStrip(H, B.k, sH, sgH, u => u >= 1f ? pb : Off(u, q), rT * sgT, rH * sgH, origin, p => Room(p) >= SfMinLane, true);
                    }
                    else { var A = a0[na++]; float q = A.q; var pa = A.p; SfStrip(T, A.k, sT, sgT, u => u <= 0f ? pa : Off(u, q), rT * sgT, rH * sgH, origin, p => Room(p) >= SfMinLane); }
                }
                // 3. an edge line, where both roads have one
                int et = -1, eh = -1; float lt = 0f, lh = 0f; foreach (var l in sfT) { byte k = layT.kind[l.k]; if ((k == LineModel.KEdgeP || k == LineModel.KEdgeM) && (l.lat * sgT < 0f) == right) { et = l.k; lt = l.lat; } }
                foreach (var l in sfH) if (layH.kind[l.k] == LineModel.KEdgeM) { eh = l.k; lh = l.lat; }
                if (et >= 0 && eh >= 0) { float qa = Mathf.Abs(lt - eT), qb = Mathf.Abs(lh - eH); Vector2 pa = pT + rT * lt, pb = pH + rH * lh; SfStrip(T, et, sT, sgT, u => u <= 0f ? pa : u >= 1f ? pb : Off(u, Mathf.Lerp(qa, qb, u)), rT * sgT, rH * sgH, origin, null); }
                tell?.Append($" [{(right ? "out" : "in")} e{H.index}: {chord:0.0} m, lane lines {a0.Count}->{b0.Count}, half way kerb to yellow {(SfAt(way, 0.5f) - SfAt(yel, 0.5f)).magnitude:0.0}]");
            }
            return throughStrips.Count > before;
        }
        static List<Vector2> SfWay(Vector2 a, Vector2 da, Vector2 b, Vector2 db) { int m = Mathf.Clamp(Mathf.CeilToInt((b - a).magnitude / 0.5f), 4, 120); var w = new List<Vector2>(m + 1); for (int i = 0; i <= m; i++) w.Add(SfCurve(a, da, b, db, i / (float)m)); return w; }
        static Vector2 SfAt(List<Vector2> w, float u) { float x = Mathf.Clamp01(u) * (w.Count - 1); int i = Mathf.Min(w.Count - 2, (int)x); return Vector2.Lerp(w[i], w[i + 1], x - i); }

        /// <summary>One line: line k of road e as its texture has it, along a way of 0 to 1 (two-way road to half), its dashes in step with the road it leaves (from its far end when <paramref name="fromEnd"/>).</summary>
        static void SfStrip(CityMap.Edge e, int k, float s, float sgn, System.Func<float, Vector2> at, Vector2 n0, Vector2 n1, Vector3 origin, System.Func<Vector2, bool> paint, bool fromEnd = false)
        {
            var lay = LineModel.LayoutOf(e); byte kind = lay.kind[k]; int m = 160; var P = new Vector2[m + 1]; var arc = new float[m + 1]; for (int i = 0; i <= m; i++) { P[i] = at(i / (float)m); if (i > 0) arc[i] = arc[i - 1] + (P[i] - P[i - 1]).magnitude; }
            float len = arc[m]; if (len < 0.3f) return; var cuts = new List<float>(64); int seg = Mathf.Max(2, Mathf.CeilToInt(len / 1.5f)); for (int i = 0; i <= seg; i++) cuts.Add(len * i / seg);
            float dv = e.vDir * sgn / RoadVTile, v0 = (e.vOff + e.vDir * s) / RoadVTile - (fromEnd ? dv * len : 0f); bool dash = lay.synth[k] || kind == LineModel.KWhiteDash || kind == LineModel.KYellowDash;
            if (dash) { float lo = Mathf.Min(v0, v0 + dv * len), hi = Mathf.Max(v0, v0 + dv * len); for (float r = Mathf.Floor(lo); r <= hi + 1f; r += 1f) for (int h = 0; h < 2; h++) { float b = r + 0.25f * h; if (b > lo && b < hi) cuts.Add((b - v0) / dv); } }
            cuts.Sort(); var st = throughPool.Count > 0 ? throughPool.Pop() : new ThroughStrip(); st.half = lay.half; st.slot = (int)SlotOf(e.profile, SurfaceOf(e, false)); st.uR = (lay.srcM[k] + lay.half) / lay.W; st.uL = (lay.srcM[k] - lay.half) / lay.W;
            if (sgn < 0f) { float t = st.uR; st.uR = st.uL; st.uL = t; }
            st.armA = e.index; st.x0 = st.z0 = float.MaxValue; st.x1 = st.z1 = float.MinValue; int j = 0; float last = -1f; var world = new Vector2(origin.x, origin.z);
            foreach (float c in cuts)
            {
                if (last >= 0f && c - last < 0.01f) continue; last = c; while (j < m - 1 && arc[j + 1] < c) j++; float f = Mathf.Clamp01((c - arc[j]) / Mathf.Max(1e-6f, arc[j + 1] - arc[j])); var p = Vector2.Lerp(P[j], P[j + 1], f);
                var g = P[Mathf.Min(m, j + 2)] - P[Mathf.Max(0, j - 1)]; var nl = c <= 0f ? n0 : c >= len - 0.01f ? n1 : new Vector2(-g.y, g.x); var q = p - world; st.c.Add(q); st.n.Add(nl.normalized); st.v.Add(v0 + dv * c);
                st.x0 = Mathf.Min(st.x0, q.x - st.half); st.x1 = Mathf.Max(st.x1, q.x + st.half); st.z0 = Mathf.Min(st.z0, q.y - st.half); st.z1 = Mathf.Max(st.z1, q.y + st.half);
            }
            for (int i = 0; i + 1 < st.c.Count; i++) st.paint.Add((!dash || Mathf.Repeat(0.5f * (st.v[i] + st.v[i + 1]), 1f) < 0.25f) && (paint == null || paint(0.5f * (st.c[i] + st.c[i + 1]) + world)));
            throughStrips.Add(st);
        }

        /// <summary>(tools) Every place where a road parts: is there a surveyed outline, what does its slab paint, and why not.</summary>
        public static string SfList(CityMap map, Trims world)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture; var sb = new System.Text.StringBuilder("node\tx\tz\tname\tpatched\tmitre\tslab\tcluster\tstructure\tctl\ttrimT\ttrimO\ttrimI\tstrips\tpainted\twhy\n"); var t0 = SurfaceTrims(map, world); var t = t0.control ?? t0;
            for (int n = 0; n < map.nodes.Length; n++)
            {
                if (!SfArms(map, n, out var T, out var O, out var I)) continue; ReleaseStrips(); bool any = false; string why = ""; int ctl = CitySignals.ControlAt(map, t, n, T.index, O.index, out bool stops);
                try { any = ThroughLines(map, t, n, Vector3.zero, false); if (LineModel.SplitFanOn && any) { ReleaseStrips(); var tell = new System.Text.StringBuilder(); if (!SfLines(map, t, n, Vector3.zero, tell)) ThroughLines(map, t, n, Vector3.zero, false); why = tell.ToString(); } } catch (System.Exception ex) { why = "ERROR " + ex.Message; }
                float on = 0f; foreach (var st in throughStrips) for (int q = 0; q + 1 < st.c.Count && q < st.paint.Count; q++) if (st.paint[q]) on += (st.c[q + 1] - st.c[q]).magnitude;
                sb.Append(string.Format(inv, "{0}\t{1:0.0}\t{2:0.0}\t{3}\t{4}\t{5}\t{6}\t{7}\t{8}\t{9}\t{10:0.0}\t{11:0.0}\t{12:0.0}\t{13}\t{14:0.0}\t{15}\n", n, map.nodes[n].x, map.nodes[n].y, T.name, CpPatched(map, n) ? 1 : 0, t.mitre != null && t.mitre[n] ? 1 : 0, t.patch[n] ? 1 : 0,
                    t.ClusterOfNode(n) != null ? 1 : 0, FanOnStructure(map, t, n) ? 1 : 0, ctl + (stops ? "s" : ""), t.TrimAt(T, n), t.TrimAt(O, n), t.TrimAt(I, n), throughStrips.Count, on, why)); ReleaseStrips();
            }
            return sb.ToString();
        }
    }
}
