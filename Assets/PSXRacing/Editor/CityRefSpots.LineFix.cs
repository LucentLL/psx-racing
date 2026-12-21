using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    public static partial class CityRefSpots
    {
        /// <summary>LINEFIX-1221: ONE run for the slow D: sandbox - the fault census OLD then NEW (PSX_CITY_LINEFIX off, on;
        /// PSX_FC_PART, PSX_FC_DIR as RunFaultCensus), then the fixed sample's pictures OLD | NEW (RunFaultShots with
        /// PSX_FC_AB=linefix; PSX_FC_SAMPLE, PSX_FC_HD). -executeMethod PSXRacing.EditorTools.CityRefSpots.RunLineFixBundle</summary>
        /// <summary>(LINEFIX-3) Every line end class d counts, one row an end: place, world x z, colour, piece length, and how far
        /// ahead along the line (up to 8 m, within 1 m to either side) a raised kerb top begins (-1: none) - a line that stops
        /// where a curb begins a few metres on is a real end the census's 1.5 m reach does not see.</summary>
        static System.Text.StringBuilder fcEnds;
        static void FcEndNote(FcPlace pl, Vector2 E, Vector2 ax, Vector2 nrm, byte col, float L, int N, float half, float c, float jx, float jz)
        {
            int Ci(float x) => Mathf.FloorToInt((x - jx + half) / c); int Cj(float z) => Mathf.FloorToInt((z - jz + half) / c);
            float kerb = -1f;
            for (float d = 0f; d <= 8f && kerb < 0f; d += 0.25f)
                for (float lt = -1f; lt <= 1.01f; lt += 0.25f)
                {
                    var P = E + ax * d + nrm * lt; int i = Ci(P.x), j = Cj(P.y);
                    if (i < 0 || j < 0 || i >= N || j >= N) continue;
                    int id = j * N + i;
                    if (!float.IsNaN(fcRaised[id]) && (fcLay[id] == 0 || fcRaised[id] - fcTop[id] > 0.04f)) { kerb = d; break; }
                }
            fcEnds.Append(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}\t{1}\t{2:0.00}\t{3:0.00}\t{4}\t{5:0.00}\t{6:0.00}\n",
                pl.id, pl.kind, pl.p.x + E.x, pl.p.y + E.y, col == 2 ? "yellow" : "white", L, kerb));
        }

        /// <summary>(LINEFIX-3) The census OLD and variants with every line end written (fc_ends_TAG.tsv in PSX_FC_DIR).
        /// -executeMethod PSXRacing.EditorTools.CityRefSpots.RunLineFixEnds</summary>
        public static void RunLineFixEnds()
        {
            bool on0 = CityMeshes.LineFixOn, e0 = CityMeshes.lineFixEdgeEnv, n0 = CityMeshes.lineFixEndsEnv, l0 = CityMeshes.lineFixLapsEnv;
            string dir = FcEnv("PSX_FC_DIR") ?? "fc"; System.IO.Directory.CreateDirectory(dir);
            var variants = new (string n, bool on, bool edge, bool ends, bool laps)[]
            {
                ("OLD", false, true, true, true), ("NEW", true, true, true, true), ("NOENDS", true, true, false, true), ("NOEDGE", true, false, true, true), ("LAPS", true, true, true, false),
            };
            try
            {
                foreach (var v in variants)
                {
                    CityMeshes.LineFixOn = v.on; CityMeshes.lineFixEdgeEnv = v.edge; CityMeshes.lineFixEndsEnv = v.ends; CityMeshes.lineFixLapsEnv = v.laps;
                    CityMeshes.OnePaveReset();
                    fcEnds = new System.Text.StringBuilder("id\tkind\tx\tz\tcolour\tlen\tkerb_ahead_m\n");
                    FcCensusOnce(v.n);
                    System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "fc_ends_" + v.n + ".tsv"), fcEnds.ToString());
                    fcEnds = null;
                }
            }
            finally
            {
                CityMeshes.LineFixOn = on0; CityMeshes.lineFixEdgeEnv = e0; CityMeshes.lineFixEndsEnv = n0; CityMeshes.lineFixLapsEnv = l0; CityMeshes.OnePaveReset();
            }
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(0);
        }

        /// <summary>The census pair alone (OLD, NEW), no exit: for a tool already running (CityLineFixPlay's tail).</summary>
        public static void LineFixCensusPair()
        {
            bool was = CityMeshes.LineFixOn;
            try
            {
                CityMeshes.LineFixOn = false; CityMeshes.OnePaveReset(); FcCensusOnce("OLD");
                CityMeshes.LineFixOn = true; CityMeshes.OnePaveReset(); FcCensusOnce("NEW");
            }
            finally { CityMeshes.LineFixOn = was; CityMeshes.OnePaveReset(); }
        }

        /// <summary>The line gate on two boxes, OFF and ON and ON less one part at a time (which part moves a class), each
        /// run's txt and csv copied to linefix_lg_&lt;box&gt;_&lt;variant&gt;; then the fixed sample's pictures (PSX_FC_SAMPLE).
        /// -executeMethod PSXRacing.EditorTools.CityRefSpots.RunLineFixGates</summary>
        public static void RunLineFixGates()
        {
            string root = System.IO.Path.GetDirectoryName(Application.dataPath);
            bool on0 = CityMeshes.LineFixOn, w0 = CityMeshes.lineFixWeldEnv, l0 = CityMeshes.lineFixLapsEnv, a0 = CityMeshes.lineFixAgeEnv, m0 = CityMeshes.lineFixMarkEnv, e0 = CityMeshes.lineFixEdgeEnv;
            var variants = new (string n, bool on, bool weld, bool laps, bool age, bool mark, bool edge)[]
            {
                ("off", false, true, true, true, true, true), ("on", true, true, true, true, true, true),
                ("on-nomark", true, true, true, true, false, true), ("on-noedge", true, true, true, true, true, false),
                ("on-laps", true, true, false, true, true, true), ("on-noweld", true, false, true, true, true, true),
            };
            try
            {
                foreach (var bx in new[] { ("std", "-2700,3100,-2200,3600"), ("north", "-3400,17600,-2600,18300") })
                    foreach (var v in variants)
                    {
                        CityMeshes.LineFixOn = v.on; CityMeshes.lineFixWeldEnv = v.weld; CityMeshes.lineFixLapsEnv = v.laps; CityMeshes.lineFixAgeEnv = v.age; CityMeshes.lineFixMarkEnv = v.mark; CityMeshes.lineFixEdgeEnv = v.edge;
                        CityMeshes.OnePaveReset();
                        System.Environment.SetEnvironmentVariable("PSX_LG_BOX", bx.Item2);
                        System.Environment.SetEnvironmentVariable("PSX_LG_TAG", "LF_" + bx.Item1 + "_" + v.n);
                        System.Environment.SetEnvironmentVariable("PSX_LG_PLANS", "40");
                        try { CityAudit.RunLineGate(); } catch (System.Exception ex) { Debug.LogException(ex); }
                        foreach (var ext in new[] { ".txt", ".csv" })
                        {
                            string src = System.IO.Path.Combine(root, "city_linegate" + ext);
                            if (System.IO.File.Exists(src)) System.IO.File.Copy(src, System.IO.Path.Combine(root, "linefix_lg_" + bx.Item1 + "_" + v.n + ext), true);
                        }
                    }
            }
            finally
            {
                CityMeshes.LineFixOn = on0; CityMeshes.lineFixWeldEnv = w0; CityMeshes.lineFixLapsEnv = l0; CityMeshes.lineFixAgeEnv = a0; CityMeshes.lineFixMarkEnv = m0; CityMeshes.lineFixEdgeEnv = e0; CityMeshes.OnePaveReset();
            }
            System.Environment.SetEnvironmentVariable("PSX_FC_AB", "linefix");
            if (!string.IsNullOrEmpty(FcEnv("PSX_FC_SAMPLE"))) RunFaultShots();
            else if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(0);
        }

        /// <summary>The census with the switch off, on, and on less one part at a time (tags OLD, NEW, NOENDS, NOEDGE, LAPS,
        /// NOWELD): which part moves a class. PSX_FC_PART / PSX_FC_DIR as RunFaultCensus.
        /// -executeMethod PSXRacing.EditorTools.CityRefSpots.RunLineFixCensusParts</summary>
        public static void RunLineFixCensusParts()
        {
            bool on0 = CityMeshes.LineFixOn, w0 = CityMeshes.lineFixWeldEnv, l0 = CityMeshes.lineFixLapsEnv, e0 = CityMeshes.lineFixEdgeEnv, n0 = CityMeshes.lineFixEndsEnv;
            var variants = new (string n, bool on, bool weld, bool laps, bool edge, bool ends)[]
            {
                ("OLD", false, true, true, true, true), ("LAPS", true, true, false, true, true),
                ("LAPS_NOENDS", true, true, false, true, false), ("LAPS_NOEDGE", true, true, false, false, true),
            };
            try
            {
                foreach (var v in variants)
                {
                    CityMeshes.LineFixOn = v.on; CityMeshes.lineFixWeldEnv = v.weld; CityMeshes.lineFixLapsEnv = v.laps; CityMeshes.lineFixEdgeEnv = v.edge; CityMeshes.lineFixEndsEnv = v.ends;
                    CityMeshes.OnePaveReset(); FcCensusOnce(v.n);
                }
            }
            finally
            {
                CityMeshes.LineFixOn = on0; CityMeshes.lineFixWeldEnv = w0; CityMeshes.lineFixLapsEnv = l0; CityMeshes.lineFixEdgeEnv = e0; CityMeshes.lineFixEndsEnv = n0; CityMeshes.OnePaveReset();
            }
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(0);
        }

        public static void RunLineFixBundle()
        {
            bool was = CityMeshes.LineFixOn;
            try
            {
                CityMeshes.LineFixOn = false; CityMeshes.OnePaveReset(); FcCensusOnce("OLD");
                CityMeshes.LineFixOn = true; CityMeshes.OnePaveReset(); FcCensusOnce("NEW");
            }
            finally { CityMeshes.LineFixOn = was; CityMeshes.OnePaveReset(); }
            System.Environment.SetEnvironmentVariable("PSX_FC_AB", "linefix");
            if (!string.IsNullOrEmpty(FcEnv("PSX_FC_SAMPLE"))) RunFaultShots();
            else if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(0);
        }
    }
}
