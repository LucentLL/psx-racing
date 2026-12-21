using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  SURVEY WIDTH (ROADS-2D, 2026-12-21; the coordinator's ruling: THE GAME'S KERB SITS ON THE SURVEYED EDGE OF
    //  PAVEMENT). PSX_CITY_SURVEYWIDTH=1 (baked; default OFF).
    //
    //  Data: TRUTH-1220's county_walks.bytes ("PCWK" v1, per map edge every 10 m, per side the distance from the
    //  centreline to Mecklenburg County's surveyed pavement edge): Resources/county_walks (staged by
    //  tools/county-pavement.ps1, gitignored, never committed) or the file PSX_CITY_TRUTH_WALKS names.
    //  Each side of an edge gains what is left from today's pavement edge out to the surveyed one as a PAVEMENT-ONLY
    //  WIDEN of the line model (the hand measures' mechanism, LineModel.Ease measure+widen: the lanes, their lines and
    //  the traffic's lane centre never see it; the ribbon draws the extra as plain pavement of the road's own surface
    //  on its own sections; the kerb, verge and walk follow the pavement edge out).
    //  The offset per side: the samples with county pavement under the centreline and an edge within 40 m; the median
    //  of three neighbours; widen only (a survey NARROWER than today's ribbon by over 0.5 m keeps today's edge, the
    //  metres counted by class); no change faster than 1 in 15 along the edge (the profile ramps from 0 at the ends and
    //  past unknown samples; the ends keep the survey's value so a junction's rows meet the surveyed edge); capped at 6 m.
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool SurveyWidthOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SURVEYWIDTH") == "1";
        public static int SwdEdges, SwdSides; public static double SwdM; public static readonly double[] SwdNarrowM = new double[8], SwdWidenM = new double[8];
        const float SwdStepM = 1f, SwdSlope = 1f / 15f, SwdMaxM = 6f, SwdNarrowTolM = 0.5f;

        /// <summary>Per edge, per side (0: side +1, 1: side -1): (s0, step, edge distance per sample, NaN = unknown).</summary>
        static float[][][] swdEdge; static float[] swdS0, swdStep; static bool swdTried;

        static bool SwdLoad(CityMap map)
        {
            if (swdEdge != null) return swdEdge.Length == map.edges.Length;
            if (swdTried) return false;
            swdTried = true;
            byte[] data = null;
            var ta = Resources.Load<TextAsset>("county_walks");
            if (ta != null) data = ta.bytes;
            else
            {
                string p = System.Environment.GetEnvironmentVariable("PSX_CITY_TRUTH_WALKS");
                if (!string.IsNullOrEmpty(p) && System.IO.File.Exists(p)) data = System.IO.File.ReadAllBytes(p);
            }
            if (data == null) { Debug.LogWarning("[SurveyWidth] county_walks missing: today's widths"); return false; }
            try
            {
                using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(data)))
                {
                    if (new string(r.ReadChars(4)) != "PCWK" || r.ReadInt32() != 1) throw new System.Exception("not PCWK v1");
                    int ne = r.ReadInt32();
                    var all = new float[ne][][]; var s0 = new float[ne]; var st = new float[ne];
                    for (int e = 0; e < ne; e++)
                    {
                        int n = r.ReadUInt16(); s0[e] = r.ReadSingle(); st[e] = r.ReadSingle();
                        var a = new float[n]; var b = new float[n];
                        for (int k = 0; k < n; k++)
                        {
                            bool d = r.ReadByte() != 0;
                            int ea = r.ReadUInt16(); r.ReadUInt16(); r.ReadUInt16();
                            int eb = r.ReadUInt16(); r.ReadUInt16(); r.ReadUInt16();
                            a[k] = d && ea != 65535 ? ea * 0.01f : float.NaN;
                            b[k] = d && eb != 65535 ? eb * 0.01f : float.NaN;
                        }
                        all[e] = new[] { a, b };
                    }
                    swdEdge = all; swdS0 = s0; swdStep = st;
                }
            }
            catch (System.Exception ex) { Debug.LogWarning("[SurveyWidth] county_walks unreadable: " + ex.Message); swdEdge = null; return false; }
            if (swdEdge.Length != map.edges.Length) { Debug.LogWarning($"[SurveyWidth] county_walks has {swdEdge.Length} edges, the map {map.edges.Length}: not used"); return false; }
            return true;
        }

        /// <summary>Adds the survey's pavement-only widen to every edge it covers (once per load, after the measures' feed:
        /// the extents it widens from are final).</summary>
        static void SurveyWidthFeed(CityMap map)
        {
            SwdEdges = SwdSides = 0; SwdM = 0; System.Array.Clear(SwdNarrowM, 0, 8); System.Array.Clear(SwdWidenM, 0, 8);
            if (!SurveyWidthOn || !SwdLoad(map)) return;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            foreach (var e in map.edges)
            {
                // two-way streets up to class 3 (TRUTH-2: class 0-1 within 1 m, 2 and 3 about 3 m narrower than the survey); a
                // one-way carriageway or a bigger road: the survey's edge may be a twin carriageway's, a ramp's or a paved median's
                if (e.a == e.b || e.length < 4f || e.bridge || e.tunnel || e.oneway || e.link || e.cls > 3) continue;
                var sides = swdEdge[e.index]; if (sides == null) continue;
                int n = Mathf.CeilToInt(e.length / SwdStepM) + 1;
                float[] wp = null, wm = null;
                for (int side = 0; side < 2; side++)
                {
                    var raw = sides[side]; int m = raw.Length; if (m == 0) continue;
                    // the extra per sample: survey edge less today's pavement edge there
                    var ex = new float[m];
                    for (int k = 0; k < m; k++)
                    {
                        float s = swdS0[e.index] + k * swdStep[e.index];
                        if (float.IsNaN(raw[k]) || s < 0f || s > e.length) { ex[k] = float.NaN; continue; }
                        LineModel.Extents(e, s, out float eM, out float eP);
                        ex[k] = raw[k] - (side == 0 ? eP : eM);
                    }
                    // the median of three (unknown neighbours left out)
                    var md = new float[m]; var tmp = new List<float>(3);
                    for (int k = 0; k < m; k++)
                    {
                        if (float.IsNaN(ex[k])) { md[k] = float.NaN; continue; }
                        tmp.Clear(); for (int q = k - 1; q <= k + 1; q++) if (q >= 0 && q < m && !float.IsNaN(ex[q])) tmp.Add(ex[q]);
                        tmp.Sort(); md[k] = tmp[tmp.Count / 2];
                    }
                    // per metre, widen only, capped; narrower counted
                    var prof = new float[n]; bool any = false;
                    for (int i = 0; i < n; i++)
                    {
                        float s = Mathf.Min(i * SwdStepM, e.length);
                        float f = (s - swdS0[e.index]) / Mathf.Max(0.01f, swdStep[e.index]);
                        int k0 = Mathf.Clamp(Mathf.FloorToInt(f), 0, m - 1), k1 = Mathf.Clamp(k0 + 1, 0, m - 1);
                        float a = md[k0], b = md[k1], v;
                        if (float.IsNaN(a) && float.IsNaN(b)) v = 0f;
                        else if (float.IsNaN(a)) v = b; else if (float.IsNaN(b)) v = a; else v = Mathf.Lerp(a, b, Mathf.Clamp01(f - k0));
                        if (v < -SwdNarrowTolM) SwdNarrowM[Mathf.Clamp(e.cls, 0, 7)] += SwdStepM;
                        v = Mathf.Clamp(v, 0f, SwdMaxM);
                        prof[i] = v; any |= v > 0.02f;
                    }
                    if (!any) continue;
                    // no faster than 1 in 15 along the edge; the ends keep the survey's value (the junction's rows meet the surveyed edge)
                    for (int i = 1; i < n; i++) prof[i] = Mathf.Min(prof[i], prof[i - 1] + SwdSlope * SwdStepM);
                    for (int i = n - 2; i >= 0; i--) prof[i] = Mathf.Min(prof[i], prof[i + 1] + SwdSlope * SwdStepM);
                    double sum = 0; foreach (float v in prof) sum += v * SwdStepM;
                    SwdWidenM[Mathf.Clamp(e.cls, 0, 7)] += sum; SwdSides++;
                    if (side == 0) wp = prof; else wm = prof;
                }
                if (wp == null && wm == null) continue;
                long tag = -(8000000L + e.index);
                var add = new List<LineModel.Ease>(2);
                if (wp != null) add.Add(new LineModel.Ease { widen = true, measure = true, side = 1, fromA = true, dw = 1f, len = e.length + 1f, d0 = 0f, prof = wp, profD0 = 0f, profDs = SwdStepM, tag = tag });
                if (wm != null) add.Add(new LineModel.Ease { widen = true, measure = true, side = -1, fromA = true, dw = 1f, len = e.length + 1f, d0 = 0f, prof = wm, profD0 = 0f, profDs = SwdStepM, tag = tag });
                var ez = e.lmEase; var all = new List<LineModel.Ease>((ez?.Length ?? 0) + add.Count);
                if (ez != null) all.AddRange(ez);
                all.AddRange(add);
                e.lmEase = all.ToArray();
                SwdEdges++;
            }
            SwdM = sw.Elapsed.TotalMilliseconds;
            var s2 = new System.Text.StringBuilder();
            for (int c = 0; c < 8; c++) if (SwdWidenM[c] > 0 || SwdNarrowM[c] > 0) s2.Append($" class {c}: widened {SwdWidenM[c] / 1000.0:0.0} km-m (area / 1000), narrower kept {SwdNarrowM[c] / 1000.0:0.0} km;");
            Debug.Log($"[SurveyWidth] PSX_CITY_SURVEYWIDTH: {SwdEdges} edges, {SwdSides} sides widened to the survey in {SwdM:0} ms;{s2}");
        }
    }
}
