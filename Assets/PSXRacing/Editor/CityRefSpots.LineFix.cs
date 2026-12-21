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
