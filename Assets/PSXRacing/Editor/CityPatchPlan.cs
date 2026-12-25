using System.Collections.Generic;
using System.IO;
using System.Text;
using PSXRacing.City;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// PATCH-2: WRITES THE GAME'S PATCH PLAN (Resources/charlotte_patchplan.bytes, "PPLN" v1) at bake prep. The survey
    /// patches are solved ONCE here from the county's surveyed pavement (PSX_CITY_TRUTH = county_pavement.bytes outside the
    /// repo; never in Resources) and written as the game's own decisions; bake and run time read only the plan
    /// (CityMeshes.SurveyPatchOn is AUTO: on when the plan is present). Batch:
    ///   PSX_CITY_TRUTH=...\county_pavement.bytes PSX_SP_PLAN_OUT=...\charlotte_patchplan.bytes
    ///   Unity -batchmode -executeMethod PSXRacing.EditorTools.CityPatchPlan.Write
    /// Report beside the plan (patchplan_report.txt): patched by kind, fallbacks by reason, and THE PAINT IN THE PATCHES per
    /// kind (glyph pieces by what, line gaps, stop bars, lines carried) - a mark the patch cannot carry made its node fall back.
    /// </summary>
    public static class CityPatchPlan
    {
        static string SpTags(int n) { if (!CityMeshes.SpInfo.TryGetValue(n, out var s) || s == null) return ""; var t = new System.Collections.Generic.List<string>(); foreach (var k in new[] { "CLUSTER", "WEDGE TO NOSE", "DIVIDED PAIR", "BEYOND THE DISC" }) if (s.Contains("[" + k)) t.Add(k.Replace(" ", "_")); return string.Join(",", t); }
        /// <summary>(CROSSING 144, 12-25) THE STORED PLAN WRITTEN AGAIN AS IT IS USED TODAY: every surface with its rows on the road's own edges (RaRefit) and with the points on its lines to islands and on its
        /// long outer edges (JunctionOutline.CutStoredBridges). Nothing is solved, no survey is read, no junction comes or goes but those the refit gives up. The finished game never reads this plan (it has the tiles
        /// and charlotte_patchnodes.bytes); a bake from the plan written here has nothing left to fill again.
        ///   PSX_SP_PLAN_OUT=...\charlotte_patchplan.bytes   Unity -batchmode -executeMethod PSXRacing.EditorTools.CityPatchPlan.WriteAgain</summary>
        public static void WriteAgain()
        {
            int code = 0; string outPath = System.Environment.GetEnvironmentVariable("PSX_SP_PLAN_OUT");
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew(); var map = CityMap.Get(); var rule = CityWorld.TrimsFor(map); CityMeshes.SurfaceTrims(map, rule); double load = sw.Elapsed.TotalSeconds;
                int n = 0; foreach (var b in JunctionSurfaces.All) if (b.survey && b.Solved) n++; if (n == 0) throw new System.Exception("no stored surface was loaded");
                CityMeshes.SpPlanExclude.Clear(); var bytes = CityMeshes.SpPlanWrite(map); File.WriteAllBytes(outPath, bytes);
                Debug.Log($"[PatchPlan] written again: {n} surfaces ({CityMeshes.SpPlanCount} in the plan that was read, {CityMeshes.SpBridgesCut} filled again on reading in {CityMeshes.SpBridgeMs:0} ms), {bytes.Length:N0} bytes, {load:0} s to load, {sw.Elapsed.TotalSeconds:0} s in all -> {outPath}\n{CityMeshes.RaRefitReport()}");
            }
            catch (System.Exception ex) { Debug.LogException(ex); code = 1; }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        public static void Write()
        {
            int code = 0; var log = new StringBuilder();
            string outPath = System.Environment.GetEnvironmentVariable("PSX_SP_PLAN_OUT") ?? @"C:\Users\mcgee\PSXWork\county_pavement_2026-11-27\baked\charlotte_patchplan.bytes";
            var go = new GameObject("~cityPlan");
            try
            {
                if (Resources.Load<TextAsset>("county_pavement") != null) log.AppendLine("NOTE: Resources/county_pavement is present in this project (editor only; it must never be in a build)");
                CityMeshes.SurveyPatchOn = true; CityMeshes.SpSolveFromSurvey = true; CityMeshes.OnePaveReset();
                var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures();
                var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll();
                var rule = world.NodeTrims;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var surf = CityMeshes.SurfaceTrims(map, rule);
                log.AppendLine($"solved in {sw.Elapsed.TotalSeconds:0.0} s");
                int n = 0; foreach (var b in JunctionSurfaces.All) if (b.survey && b.Solved) n++;
                if (n == 0) throw new System.Exception("no survey patch solved (is PSX_CITY_TRUTH set to county_pavement.bytes?)");
                CityMeshes.SpPlanExclude.Clear();
                string exf = System.Environment.GetEnvironmentVariable("PSX_SP_EXCLUDE");
                if (!string.IsNullOrEmpty(exf) && File.Exists(exf))
                {
                    // (PATCH-6) the clean subset decided by CitySurveyPatchAudit (PSX_SPA_CLEAN=1): its failing owners left out
                    foreach (var l in File.ReadAllLines(exf)) if (int.TryParse(l.Trim(), out int xn)) CityMeshes.SpPlanExclude.Add(xn);
                    int ex = 0; foreach (var b in JunctionSurfaces.All) if (b.survey && b.Solved && CityMeshes.SpPlanExclude.Contains(b.ownerNode)) ex++;
                    log.AppendLine($"CLEAN SUBSET: {ex} patches left out by {exf}"); n -= ex;
                }
                if (System.Environment.GetEnvironmentVariable("PSX_SP_CLEAN") == "1")
                {
                    // (PATCH-6) the clean subset: a patch failing a visible test is left out of the plan (it falls back)
                    string cr = CityMeshes.SpCleanTest(map, rule);
                    File.WriteAllText(Path.Combine(Path.GetDirectoryName(outPath), "patchplan_clean.txt"), cr);
                    log.AppendLine(cr.Substring(0, cr.IndexOf("PAINT")));
                    // (PATCH-7) both lists: the clean test's and the file's (the census of the finished tiles)
                    if (!string.IsNullOrEmpty(exf) && File.Exists(exf)) foreach (var l in File.ReadAllLines(exf)) if (int.TryParse(l.Trim().TrimStart('n'), out int xn)) CityMeshes.SpPlanExclude.Add(xn);
                    n = 0; foreach (var b in JunctionSurfaces.All) if (b.survey && b.Solved && !CityMeshes.SpPlanExclude.Contains(b.ownerNode)) n++;
                }
                var bytes = CityMeshes.SpPlanWrite(map);
                Directory.CreateDirectory(Path.GetDirectoryName(outPath));
                File.WriteAllBytes(outPath, bytes);
                log.AppendLine($"PLAN {outPath}: {bytes.Length:N0} bytes, {n} patched junctions");
                { var nl = new StringBuilder("node\tkind\tmembers\tx\tz\ttags\n"); foreach (var b in JunctionSurfaces.All) if (b.survey && b.Solved && !CityMeshes.SpPlanExclude.Contains(b.ownerNode)) { var p0 = map.nodes[b.ownerNode]; nl.Append(b.ownerNode).Append('\t').Append(CityMeshes.SpKindOf(b.surveyKind)).Append('\t').Append(b.nodes.Count).Append('\t').Append(p0.x.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)).Append('\t').Append(p0.y.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)).Append('\t').Append(SpTags(b.ownerNode)).Append('\n'); } File.WriteAllText(Path.Combine(Path.GetDirectoryName(outPath), "patchplan_nodes.tsv"), nl.ToString()); }
                var s = new StringBuilder("patched:"); for (int k = 0; k < CityMeshes.SpTaken.Length; k++) s.Append($" {CityMeshes.SpKindOf(k)} {CityMeshes.SpTaken[k]};");
                log.AppendLine(s.ToString());
                foreach (var kv in CityMeshes.SpFallback) log.AppendLine($"  fallback [{kv.Key}] {kv.Value}   e.g. {(CityMeshes.SpExample.TryGetValue(kv.Key, out var ex) ? ex : "")}");
                log.AppendLine($"  clusters patched {CityMeshes.SpClusters}; rows beyond the disc {CityMeshes.SpBeyond}; out-of-order fixed {CityMeshes.SpOrderFixed}; wedges paved to the nose {CityMeshes.SpWedgeOut}; divided pairs shared {CityMeshes.SpDividedOk}; rows moved out for room to blend {CityMeshes.SpRoomOut}; rows moved out to the rule's trim {CityMeshes.SpRowToTrim}; noses followed {CityMeshes.SpNoses}");
                foreach (var kv in CityMeshes.SpClusterWhy) log.AppendLine($"  cluster owners left: [{kv.Key}] {kv.Value}");
                // THE PAINT IN THE PATCHES (what the patch draws itself), per kind
                CityMeshes.EnsureMarks(map, rule);
                var bars = new Dictionary<string, int>(); var glyph = new Dictionary<string, int>(); var off = new Dictionary<string, int>(); var lines = new Dictionary<string, int>();
                var la = new List<LineModel.LineAt>();
                foreach (var b in JunctionSurfaces.All)
                {
                    if (!b.survey || !b.Solved) continue;
                    string kd = CityMeshes.SpKindOf(b.surveyKind);
                    foreach (var kv in b.rowOf)
                    {
                        var e = map.edges[kv.Key]; bool atA = e.a == b.ownerNode; float row = kv.Value;
                        var ms = CityMeshes.MarksOf(e.index);
                        if (ms != null)
                            foreach (var mk in ms)
                            {
                                float d0 = atA ? Mathf.Min(mk.s0, mk.s1) : e.length - Mathf.Max(mk.s0, mk.s1);
                                if (d0 >= row - 0.05f) continue;
                                if (mk.style == CityMeshes.MkGlyph) { string key = kd + " | " + (mk.what ?? "glyph"); glyph.TryGetValue(key, out int c); glyph[key] = c + (mk.pieces?.Count ?? 0); }
                                else if (mk.style == CityMeshes.MkOff) { off.TryGetValue(kd, out int c); off[kd] = c + 1; }
                                else { string key = kd + " | line mark style " + mk.style + " (" + System.Text.RegularExpressions.Regex.Replace(mk.what ?? "", @" of e\d+", "") + ")"; glyph.TryGetValue(key, out int c); glyph[key] = c + 1; }
                            }
                        foreach (var j in CitySignals.All(map, rule))
                            if (j.approaches != null)
                                foreach (var a in j.approaches)
                                    if (a.edge == e.index && a.node == b.ownerNode && (j.signal || a.ctl == 2) && (atA ? a.sStop : e.length - a.sStop) < row) { bars.TryGetValue(kd, out int c); bars[kd] = c + 1; }
                        LineModel.LinesAt(e, atA ? Mathf.Min(row, e.length) : Mathf.Max(0f, e.length - row), la);
                        var lay = LineModel.LayoutOf(e); int nl = 0;
                        foreach (var l in la) { byte k = lay.kind[l.k]; if (k != LineModel.KEdgeP && k != LineModel.KEdgeM) nl++; }
                        lines.TryGetValue(kd, out int c2); lines[kd] = c2 + nl;
                    }
                }
                log.AppendLine("PAINT INSIDE THE PATCHES, drawn on the patch itself (a mark it cannot carry = the node fell back: see 'painted' fallbacks):");
                foreach (var kv in glyph) log.AppendLine($"  glyph pieces {kv.Key}: {kv.Value}");
                foreach (var kv in off) log.AppendLine($"  line gaps (MkOff) honoured, {kv.Key}: {kv.Value}");
                foreach (var kv in bars) log.AppendLine($"  stop bars inside a patch (drawn on it), {kv.Key}: {kv.Value}");
                foreach (var kv in lines) log.AppendLine($"  lane / centre lines meeting a row, {kv.Key}: {kv.Value} (carried row to row, or to the stop bar / old trim)");
                log.AppendLine("PLAN OK");
            }
            catch (System.Exception ex) { log.AppendLine("PLAN FAILED " + ex); Debug.LogException(ex); code = 1; }
            finally
            {
                CityMeshes.SpSolveFromSurvey = false; CityMeshes.OnePaveReset();
                Object.DestroyImmediate(go);
            }
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(outPath), "patchplan_report.txt"), log.ToString());
            Debug.Log("[PatchPlan]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
