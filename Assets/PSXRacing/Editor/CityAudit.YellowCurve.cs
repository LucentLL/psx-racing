using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// LANES 12-24: what CityMeshes.YellowCurveMarks does at every road that parts into its halves, without a tile (a minute):
    /// -executeMethod PSXRacing.EditorTools.CityAudit.RunYellowCurve, PSX_YC_OUT=folder -> yellowcurve.tsv (node, x, z, laid or why not, the numbers, street).
    /// </summary>
    public static partial class CityAudit
    {
        public static void RunYellowCurve()
        {
            int code = 0; string dir = Environment.GetEnvironmentVariable("PSX_YC_OUT"); if (string.IsNullOrEmpty(dir)) dir = Directory.GetParent(Application.dataPath).FullName;
            try
            {
                var map = CityMap.Get(); LineModel.YellowCurveOn = LineModel.PatchLinesOn = LineModel.NoDotsSeenOn = true; var trims = CityMeshes.ComputeTrims(map); CityMeshes.YcTell = new List<string>(); CityMeshes.ResetMarks(); CityMeshes.EnsureMarks(map, trims);
                File.WriteAllText(Path.Combine(dir, "yellowcurve.tsv"), "node\tx\tz\tresult\tnumbers\tstreet\n" + string.Join("\n", CityMeshes.YcTell) + "\n"); CityMeshes.YcTell = null; Debug.Log("[YellowCurve] listed");
                // the surveyed patches whose painted lines the round changes
                var on = CityMeshes.SpStripSums(map, trims); LineModel.YellowCurveOn = LineModel.PatchLinesOn = LineModel.NoDotsSeenOn = false; CityMeshes.ResetMarks(); CityMeshes.EnsureMarks(map, trims); var off = CityMeshes.SpStripSums(map, trims); var l = new List<string>(); foreach (var kv in on) if (!off.TryGetValue(kv.Key, out long w) || w != kv.Value) l.Add($"{kv.Key}\t{map.nodes[kv.Key].x:0.0}\t{map.nodes[kv.Key].y:0.0}\t{w}\t{kv.Value}");
                File.WriteAllText(Path.Combine(dir, "patchlines.tsv"), string.Join("\n", l) + "\n"); Debug.Log($"[YellowCurve] surveyed patches whose lines change: {l.Count} of {on.Count}");
            }
            catch (Exception ex) { Debug.LogError("[YellowCurve] FAILED " + ex); code = 1; }
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
    }
}
