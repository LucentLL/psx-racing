using System.IO;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>(PATCH-5) The survey patches' paint and outline audit over the whole city (CityMeshes.SpPaintAudit).
    /// Needs the patch plan in Resources (or PSX_CITY_SURVEYPATCH=1). PSX_SPA_OUT = report path.
    /// -executeMethod PSXRacing.EditorTools.CitySurveyPatchAudit.Run</summary>
    public static class CitySurveyPatchAudit
    {
        public static void Run()
        {
            int code = 0; string outPath = System.Environment.GetEnvironmentVariable("PSX_SPA_OUT") ?? "spaudit.txt";
            var go = new GameObject("~citySPA");
            try
            {
                var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures();
                var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll();
                var sw = System.Diagnostics.Stopwatch.StartNew();
                bool clean = System.Environment.GetEnvironmentVariable("PSX_SPA_CLEAN") == "1";
                string rep = clean ? CityMeshes.SpCleanTest(map, world.NodeTrims) : CityMeshes.SpPaintAudit(map, world.NodeTrims);
                if (clean) File.WriteAllText(outPath + ".exclude", string.Join("\n", CityMeshes.SpPlanExclude));
                File.WriteAllText(outPath, rep + $"(audit {sw.Elapsed.TotalSeconds:0.0} s; SURVEYPATCH {(CityMeshes.SurveyPatchOn ? "on" : "off")})\n");
                Debug.Log("[SPAUDIT] " + rep.Split('\n')[0]);
            }
            catch (System.Exception ex) { File.WriteAllText(outPath, "AUDIT FAILED " + ex); code = 1; }
            finally { Object.DestroyImmediate(go); }
            if (Application.isBatchMode) EditorApplicationExit(code);
        }
        static void EditorApplicationExit(int c) => UnityEditor.EditorApplication.Exit(c);
    }
}