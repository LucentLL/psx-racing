using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROADSALL (2026-12-22): WHAT MUST STILL BE THERE. The fault census and the line gate look for what is wrong in what is
    /// drawn; neither sees a thing that is gone. The lane plan lost half the city's turn arrows (2,711 -> 1,391 groups) and paved
    /// over medians and corner islands while both read "no worse". Five columns more at each place, and the arrows of the whole
    /// city by approach: today against new, a smaller number is a loss.
    ///   isl_n, isl_m2   islands: ground, kerb or walk with pavement all round it inside the circle, 1.5 m2 and up, 0.5 m wide
    ///   med_m2          median: the same surfaces between the two opposite carriageways of a divided street
    ///   walk_m2         raised kerb and walk seen anywhere in the circle
    ///   arrows          arrow (+ ONLY) groups painted within the circle and 25 m past it
    ///   isl_at          each island's middle and area, for the pictures
    /// </summary>
    public static partial class CityRefSpots
    {
        const float KpStep = 0.25f;

        static void FcKeep(CityMap map, FcPlace pl, int N, float half, float c, float jx, float jz, FcRes res)
        {
            var inv = CultureInfo.InvariantCulture;
            int k = Mathf.Max(1, Mathf.RoundToInt(KpStep / c)), M = N / k; float R = pl.r - 0.2f;
            var open = new byte[M * M]; var med = new Dictionary<long, bool>(); int walk = 0, medCells = 0;   // 1 no pavement seen, 2 taken
            for (int j = 0; j < M; j++) for (int i = 0; i < M; i++)
            {
                int idx = (j * k + k / 2) * N + i * k + k / 2; float x = -half + (i * k + k / 2 + 0.5f) * c + jx, z = -half + (j * k + k / 2 + 0.5f) * c + jz;
                if (x * x + z * z > R * R) continue;
                float rz = fcRaised[idx]; bool up = !float.IsNaN(rz) && (fcLay[idx] == 0 || (rz - fcTop[idx] >= 0.04f && rz - fcTop[idx] <= 0.6f));
                if (up) walk++;
                if (fcLay[idx] != 0 && !up) continue;
                open[j * M + i] = 1;
                long mk = ((long)Mathf.FloorToInt(x) << 32) ^ (uint)Mathf.FloorToInt(z);
                if (!med.TryGetValue(mk, out bool m)) med[mk] = m = FcBetweenTwins(map, pl.p + new Vector2(Mathf.Floor(x) + 0.5f, Mathf.Floor(z) + 0.5f));
                if (m) medCells++;
            }
            float a = KpStep * KpStep; res.walkM2 = walk * a; res.medM2 = medCells * a;
            var st = new Stack<int>();
            for (int s0 = 0; s0 < open.Length; s0++)
            {
                if (open[s0] != 1) continue;
                int n = 0; bool rim = false; double sx = 0, sz = 0; int wide = 0; open[s0] = 2; st.Push(s0);
                while (st.Count > 0)
                {
                    int cur = st.Pop(), ci = cur % M, cj = cur / M; n++; sx += ci; sz += cj; int nb4 = 0;
                    for (int d = 0; d < 4; d++)
                    {
                        int ni = ci + (d == 0 ? 1 : d == 1 ? -1 : 0), nj = cj + (d == 2 ? 1 : d == 3 ? -1 : 0);
                        if (ni < 0 || nj < 0 || ni >= M || nj >= M) { rim = true; continue; }
                        float x = -half + (ni * k + k / 2 + 0.5f) * c + jx, z = -half + (nj * k + k / 2 + 0.5f) * c + jz;
                        if (x * x + z * z > R * R) { rim = true; continue; }
                        byte o = open[nj * M + ni]; if (o == 0) continue; nb4++;
                        if (o == 1) { open[nj * M + ni] = 2; st.Push(nj * M + ni); }
                    }
                    if (nb4 == 4) wide++;
                }
                if (rim || n * a < 1.5f || wide * a < 0.25f) continue;   // the roadside, a hole (class a), a slit
                res.islN++; res.islM2 += n * a;
                if (res.islAt.Length < 160) res.islAt.Append(string.Format(inv, "{0:0.0},{1:0.0},{2:0.0} ", pl.p.x - half + (sx / n * k + k * 0.5) * c, pl.p.y - half + (sz / n * k + k * 0.5) * c, n * a));
            }
            // the arrows
            float ra = pl.r + 25f; fcSegScratch.Clear(); map.EdgeSegsInRect(pl.p - new Vector2(ra, ra), pl.p + new Vector2(ra, ra), fcSegScratch);
            var seen = new HashSet<int>(); foreach (int packed in fcSegScratch) seen.Add(packed >> 12);
            foreach (int ei in seen)
            {
                var l = CityMeshes.MarksOf(ei); if (l == null) continue; var e = map.edges[ei];
                foreach (var m in l) if (m.style == CityMeshes.MkGlyph && (e.PointAt(0.5f * (m.s0 + m.s1)) - pl.p).sqrMagnitude < ra * ra) res.arrows++;
            }
        }

        /// <summary>Does p lie between two one-way carriageways that run opposite ways, one on each side, 40 m or less apart in
        /// all? The map's lines alone: the answer is the same in every switch state.</summary>
        static bool FcBetweenTwins(CityMap map, Vector2 p)
        {
            const float R = 30f; fcSegScratch.Clear(); map.EdgeSegsInRect(p - new Vector2(R, R), p + new Vector2(R, R), fcSegScratch);
            var best = new Dictionary<int, (float d, Vector2 q, Vector2 t)>();
            foreach (int packed in fcSegScratch)
            {
                int ei = packed >> 12, si = packed & 0xFFF; var e = map.edges[ei]; if (!e.oneway || e.link) continue;
                Vector2 a = e.pts[si], dd = e.pts[si + 1] - a; float L2 = dd.sqrMagnitude; if (L2 < 1e-8f) continue;
                float raw = Vector2.Dot(p - a, dd) / L2; var q = a + dd * Mathf.Clamp01(raw); float d = (p - q).magnitude;
                if (!best.TryGetValue(ei, out var bb) || d < bb.d) best[ei] = (d, q, dd / Mathf.Sqrt(L2));
            }
            foreach (var u in best) foreach (var v in best)
            {
                if (u.Key >= v.Key || u.Value.d + v.Value.d > 40f || Vector2.Dot(u.Value.t, v.Value.t) > -0.9f) continue;
                Vector2 pu = u.Value.q - p, pv = v.Value.q - p; float lu = pu.magnitude, lv = pv.magnitude; if (lu < 0.01f || lv < 0.01f) return true;
                if (Vector2.Dot(pu, pv) < -0.9f * lu * lv && Mathf.Abs(Vector2.Dot(pu, u.Value.t)) < 0.3f * lu) return true;   // square across, one on each side
            }
            return false;
        }

        /// <summary>PSX_FC_CURBS=1: every kerb piece of the surveyed lots in the tiles built, laid (0) or left out and by which
        /// test (CityMeshes.lotCurbWhy).</summary>
        static void FcLotCurbs(string file)
        {
            var inv = CultureInfo.InvariantCulture; var seen = new HashSet<(int, int)>(); var sb = new StringBuilder("lot\tpiece\tx\tz\tlen\twhy\n");
            foreach (var q in CityMeshes.lotCurbLog) if (seen.Add((q.lot, q.piece))) sb.Append(string.Format(inv, "{0}\t{1}\t{2:0.0}\t{3:0.0}\t{4:0.00}\t{5}\n", q.lot, q.piece, q.at.x, q.at.y, q.len, q.why));
            File.WriteAllText(file, sb.ToString());
        }

        /// <summary>Every approach's arrow groups in the whole city (fc_arrows_TAG.tsv) and their sum.</summary>
        static string FcArrowsOfCity(CityMap map, string file)
        {
            var sb = new StringBuilder("edge\tdir\tnode\tgroups\tclass\tname\n"); int apps = 0; var inv = CultureInfo.InvariantCulture;
            var by = new SortedDictionary<long, int>();
            foreach (var kv in CityMeshes.Marks) foreach (var m in kv.Value) if (m.style == CityMeshes.MkGlyph) { var e = map.edges[kv.Key]; long ak = ((long)kv.Key << 1) | (0.5f * (m.s0 + m.s1) > e.length * 0.5f ? 1L : 0L); by.TryGetValue(ak, out int n); by[ak] = n + 1; }
            foreach (var kv in by) { var e = map.edges[(int)(kv.Key >> 1)]; bool f = (kv.Key & 1) == 1; apps++; sb.Append(string.Format(inv, "{0}\t{1}\t{2}\t{3}\t{4}\t{5}\n", e.index, f ? "b" : "a", f ? e.b : e.a, kv.Value, e.cls, e.name)); }
            File.WriteAllText(file, sb.ToString());
            // (LANES-8) the ramps and turn bays carried as their host's lane, and those refused with the reason: what a plan costs there
            var zb = new StringBuilder("node\tbranch\thost\tstate\n");
            foreach (var z in CityMeshes.Zones) zb.Append(z.node).Append('\t').Append(z.branch).Append('\t').Append(z.host).Append('\t').Append(z.bay ? "bay" : z.merge ? "merge " : "leaves ").Append(z.style).Append('\n');
            if (CityMeshes.ZoneRejectAll != null) foreach (var (ze, zn, zw) in CityMeshes.ZoneRejectAll) zb.Append(zn).Append('\t').Append(ze).Append("\t-1\tno: ").Append(zw).Append('\n');
            File.WriteAllText(file + ".zones.tsv", zb.ToString());
            // (LANES-7) every painted group by what it is and the road it is on: a loss can be told from a mark that only moved
            var ky = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (var kv in CityMeshes.Marks) foreach (var m in kv.Value) if (m.style == CityMeshes.MkGlyph) { string kk = kv.Key + "\t" + (m.what ?? "-"); ky.TryGetValue(kk, out int kn); ky[kk] = kn + 1; }
            var kb = new StringBuilder("edge\twhat\tgroups\n"); foreach (var kv in ky) kb.Append(kv.Key).Append('\t').Append(kv.Value).Append('\n');
            File.WriteAllText(file + ".kinds.tsv", kb.ToString());
            if (CityMeshes.groupWhy != null)   // PSX_FC_WHY=1: every group refused, and by which test (fc_arrows_TAG.tsv.why.tsv)
            {
                var wy = new StringBuilder("edge\tdir\ts\twhy\ta\tb\tplanned\tclass\tname\n");
                foreach (var q in CityMeshes.groupWhy) { var e = map.edges[q.edge]; wy.Append(string.Format(inv, "{0}\t{1}\t{2:0.0}\t{3}\t{4:0.000}\t{5:0.000}\t{6}\t{7}\t{8}\n", q.edge, q.fwd ? "b" : "a", q.s, q.why, q.a, q.b, e.plan != null ? 1 : 0, e.cls, e.name)); }
                File.WriteAllText(file + ".why.tsv", wy.ToString());
            }
            return string.Format(inv, "  TURN ARROWS IN THE CITY: {0} arrow (+ ONLY) groups; painted groups of every kind at {1} road ends (fc_arrows)", CityMeshes.MarkStats.groups, apps);
        }
    }
}
