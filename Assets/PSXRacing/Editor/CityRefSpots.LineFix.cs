using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    public static partial class CityRefSpots
    {
        /// <summary>LINEFIX-1221: ONE run for the slow D: sandbox - the fault census OLD then NEW (PSX_CITY_LINEFIX off, on;
        /// PSX_FC_PART, PSX_FC_DIR as RunFaultCensus), then the fixed sample's pictures OLD | NEW (RunFaultShots with
        /// PSX_FC_AB=linefix; PSX_FC_SAMPLE, PSX_FC_HD). -executeMethod PSXRacing.EditorTools.CityRefSpots.RunLineFixBundle</summary>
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
                ("OLD", false, true, true, true, true), ("NEW", true, true, true, true, true), ("NOENDS", true, true, true, true, false),
                ("NOEDGE", true, true, true, false, true), ("LAPS", true, true, false, true, true), ("NOWELD", true, false, true, true, true),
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
