using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PSXRacing.City;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// PATCH-7: every question of a survey-patch round in ONE Unity launch. Batch, silent:
    ///   Unity -batchmode -executeMethod PSXRacing.EditorTools.CityRefSpots.RunPatch7 -psx-mute
    ///   P7_DIR out folder; PSX_CITY_TRUTH the survey (county_pavement*.bytes outside the repo): the patches are solved from it,
    ///   written as the plan P7_DIR\charlotte_patchplan.bytes and used from memory (nothing is staged); P7_PLAN=file: that plan instead.
    ///   P7_NODES = nodes to shoot first (comma list); P7_RANDOM = how many random clean patches to shoot and play besides (default 8);
    ///   P7_CENSUS = random clean patches judged OFF and ON (default 150; 0 none); P7_ALL=1: the census of EVERY clean patch ON, then OFF
    ///   where ON shows any fault: a patch worse than the old junction in any class is left out (the final plan);
    ///   P7_PLAY=1: the silent play check at the random ones (and P7_PLAYNODES) last. P7_SEED (1221).
    /// Out: p7_report.txt (patched / left out by kind and reason), p7_nodes.tsv, clean.txt, fc_OLD / fc_NEW.tsv, shots, play.txt.
    /// </summary>
    public static partial class CityRefSpots
    {
        static string P7(string k, string d = "") { var v = Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
        static readonly string[] p7Cols = { "a_gap_m", "b_over_m2", "b_step_m", "c1_stack_m", "c2_wy", "c3_close", "d_ends", "e1_cycle", "e2_cut", "e3_double", "f1_surf_m", "f2_grain_m", "g_raised_m2", "h_seam_m", "i_bleed_m" };

        static Dictionary<string, Dictionary<string, float>> P7Read(string f)
        {
            var d = new Dictionary<string, Dictionary<string, float>>(); if (!File.Exists(f)) return d;
            var L = File.ReadAllLines(f); if (L.Length == 0) return d; var h = L[0].Split('\t');
            foreach (var l in L.Skip(1)) { var c = l.Split('\t'); if (c.Length < h.Length - 1) continue; var r = new Dictionary<string, float>(); for (int i = 0; i < c.Length && i < h.Length; i++) if (p7Cols.Contains(h[i]) || h[i] == "node" || h[i] == "tris") r[h[i]] = float.TryParse(c[i], NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 0f; d[c[0]] = r; }
            return d;
        }
        /// <summary>Why a patch is worse than the old junction at the same place (null: it is not).</summary>
        static string P7Worse(Dictionary<string, float> o, Dictionary<string, float> n)
        {
            var w = new List<string>();
            void Cls(string k, float tol, string tag) { if (n[k] > (o != null ? o[k] : 0f) + tol) w.Add(tag); }
            Cls("a_gap_m", 0.1f, "a gap"); Cls("b_step_m", 0.25f, "a step"); Cls("b_over_m2", 1f, "two sheets"); Cls("g_raised_m2", 0.02f, "something raised in the road");
            Cls("c2_wy", 0f, "white on yellow"); Cls("c3_close", 0f, "two lines too close"); Cls("d_ends", 0f, "a line that ends"); Cls("e1_cycle", 0f, "a dash out of step"); Cls("e2_cut", 0f, "a cut dash"); Cls("e3_double", 0f, "a doubled line");
            return w.Count > 0 ? string.Join(", ", w) : null;
        }

        public static void RunPatch7()
        {
            int code = 0; var log = new StringBuilder(); var inv = CultureInfo.InvariantCulture;
            string dir = P7("P7_DIR", "p7"); Directory.CreateDirectory(dir); var clock = System.Diagnostics.Stopwatch.StartNew();
            void Save() { File.WriteAllText(Path.Combine(dir, "p7_report.txt"), log.ToString()); }
            string playNodes = "";
            try
            {
                CityMap map; byte[] plan; var kinds = new Dictionary<int, string>(); var keep = new List<int>();
                var go = new GameObject("~cityP7");
                try
                {
                    CityMeshes.SurveyPatchOn = true; string pf = P7("P7_PLAN");
                    if (pf != "") { CityMeshes.SpSolveFromSurvey = false; CityMeshes.SpPlanSet(File.ReadAllBytes(pf)); } else CityMeshes.SpSolveFromSurvey = true;
                    CityMeshes.OnePaveReset(); map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures();
                    var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll(); var rule = world.NodeTrims;
                    CityMeshes.SurfaceTrims(map, rule);
                    log.AppendLine($"PATCH-7 {DateTime.Now:yyyy-MM-dd HH:mm} survey {P7("PSX_CITY_TRUTH", "-")} plan {pf}; solved at {clock.Elapsed.TotalSeconds:0} s (solver {CityMeshes.SpMs / 1000:0.0} s)");
                    log.AppendLine("patched: " + string.Join("; ", Enumerable.Range(0, 7).Select(k => $"{CityMeshes.SpKindOf(k)} {CityMeshes.SpTaken[k]}")));
                    if (CityMeshes.SpPlanOff > 0) log.AppendLine($"  WARNING: {CityMeshes.SpPlanOff} junctions of the plan do not lie on today's ribbons (another road-width switch than the plan was solved with): they keep the old builder; solve the plan again");
                    log.AppendLine($"  the weld (PSX_CITY_SP_WELD {(CityMeshes.SpWeldOn ? "on" : "OFF")}), since the editor started: {CityMeshes.SpWeldSheets} sheets, {CityMeshes.SpWeldInserted} points put on an edge, {CityMeshes.SpWeldRepaired} repaired; {CityMeshes.SpRimRows} rows met, {CityMeshes.SpRimMoved} points moved, {CityMeshes.SpRimSplit} triangles cut there, {CityMeshes.SpRimHigh} points over 12 mm off the row's height");
                    log.AppendLine($"  edges moved onto their ribbons {CityMeshes.SpShifted} (most {CityMeshes.SpShiftMax:0.0} m), drive mouths closed {CityMeshes.SpMouthsClosed}, clusters {CityMeshes.SpClusters}, wedges to the nose {CityMeshes.SpWedgeOut}, divided pairs {CityMeshes.SpDividedOk}, noses followed {CityMeshes.SpNoses}, out-of-order fixed {CityMeshes.SpOrderFixed}, rows moved to the old trim {CityMeshes.SpRowToTrim}");
                    log.AppendLine($"slip junctions: {CityMeshes.SpSlipSets} found, {CityMeshes.SpSlipTaken} solved as one pavement ({CityMeshes.SpSlipPart} without one or more of their slips) with {CityMeshes.SpSlipIslands} raised islands; {CityMeshes.SpSlots} medians followed in between the rows (all patches), {CityMeshes.SpSlotsOn} of them on past where the halves run together; own median side {CityMeshes.SpOwnSide} single junctions; divided crossings {CityMeshes.SpCrossSets} found, {CityMeshes.SpCrossTaken} solved as one pavement, not: " + string.Join("; ", CityMeshes.SpCrossWhy.OrderByDescending(k => k.Value).Select(k => k.Value + " " + k.Key)) + $" ||; not: " + string.Join("; ", CityMeshes.SpSlipWhy.OrderByDescending(k => k.Value).Select(k => k.Value + " " + k.Key)));
                    File.WriteAllText(Path.Combine(dir, "p7_slips.tsv"), string.Join("\n", CityMeshes.SpSlipNote.OrderBy(k => k.Key).Select(k => k.Key + "\t" + k.Value)) + "\n");
                    foreach (var kv in CityMeshes.SpFallback.OrderByDescending(k => k.Value)) log.AppendLine($"  left on the old builder [{kv.Key}] {kv.Value}   e.g. {(CityMeshes.SpExample.TryGetValue(kv.Key, out var ex) ? ex : "")}");
                    Save();
                    string cr = CityMeshes.SpCleanTest(map, rule); File.WriteAllText(Path.Combine(dir, "clean.txt"), cr); File.WriteAllText(Path.Combine(dir, "audit.txt"), CityMeshes.SpAuditText);
                    log.AppendLine(cr.Substring(0, cr.IndexOf("PAINT", StringComparison.Ordinal)).TrimEnd()); log.AppendLine($"  (clean test done at {clock.Elapsed.TotalSeconds:0} s)");
                    plan = CityMeshes.SpPlanWrite(map); File.WriteAllBytes(Path.Combine(dir, "charlotte_patchplan.bytes"), plan);
                    { var ex8 = CityMeshes.SpPlanExclude.ToArray(); CityMeshes.SpPlanExclude.Clear(); File.WriteAllBytes(Path.Combine(dir, "plan_every.bytes"), CityMeshes.SpPlanWrite(map)); foreach (int x8 in ex8) CityMeshes.SpPlanExclude.Add(x8); }   // (ROADSALL) with the ones the clean test holds back (pictures)
                    var nl = new StringBuilder("node\tkind\tx\tz\tinfo\n");
                    foreach (var b in JunctionSurfaces.All)
                    {
                        if (!b.survey || !b.Solved) continue; string kd = CityMeshes.SpKindOf(b.surveyKind); kinds[b.ownerNode] = kd; bool ok = !CityMeshes.SpPlanExclude.Contains(b.ownerNode); if (ok) keep.Add(b.ownerNode);
                        var p = map.nodes[b.ownerNode]; nl.Append(string.Format(inv, "{0}\t{1}\t{2:0.0}\t{3:0.0}\t{4}{5}\n", b.ownerNode, kd, p.x, p.y, ok ? "" : "[LEFT OUT] ", CityMeshes.SpInfo.TryGetValue(b.ownerNode, out var inf) ? inf : ""));
                    }
                    File.WriteAllText(Path.Combine(dir, "p7_nodes.tsv"), nl.ToString()); Save();
                    // every junction left on the old builder, with its reason (LANES: which repaired junctions another lane plan loses, and why)
                    File.WriteAllText(Path.Combine(dir, "p7_left.tsv"), "node\twhy\n" + string.Join("\n", CityMeshes.SpWhy.OrderBy(k => k.Key).Select(k => k.Key + "\t" + k.Value + (CityMeshes.SpWhere.TryGetValue(k.Key, out var at7) ? "\t" + at7 : ""))) + "\n");
                }
                finally { CityMeshes.SpSolveFromSurvey = false; UnityEngine.Object.DestroyImmediate(go); }
                CityMeshes.SpPlanSet(plan);   // from here on: the plan as a bake or a player reads it
                keep.Sort(); var rnd = new System.Random(int.Parse(P7("P7_SEED", "1221"), inv)); var order = keep.OrderBy(_ => rnd.Next()).ToList();
                Environment.SetEnvironmentVariable("PSX_FC_DIR", dir);

                List<int> Final() => order;
                void Census(string tag, bool on, IEnumerable<string> ids)
                {
                    string only = Path.Combine(dir, "only_" + tag + ".txt"); File.WriteAllText(only, string.Join("\n", ids) + "\n"); Environment.SetEnvironmentVariable("PSX_FC_ONLY", only);
                    CityMeshes.SurveyPatchOn = on; CityMeshes.OnePaveReset(); code |= FcCensusOnce(tag); CityMeshes.SurveyPatchOn = true; CityMeshes.OnePaveReset();
                    log.AppendLine($"  (census {tag} done at {clock.Elapsed.TotalSeconds:0} s)"); Save();
                }
                void Shots(IEnumerable<int> nodes, string sub)
                {
                    string d2 = Path.Combine(dir, sub); Directory.CreateDirectory(d2); var sb = new StringBuilder("id\tkind\tnode\tx\tz\tr\tarms\n");
                    foreach (int n in nodes) { if (n < 0 || n >= map.nodes.Length) continue; var p = map.nodes[n]; sb.Append(string.Format(inv, "n{0}\t{1}\t{0}\t{2:0.0}\t{3:0.0}\t30.0\t0\n", n, kinds.TryGetValue(n, out var kd) ? kd : "old builder", p.x, p.y)); }
                    string pf2 = Path.Combine(d2, "places.tsv"); File.WriteAllText(pf2, sb.ToString()); Environment.SetEnvironmentVariable("PSX_SP_DIR", d2); Environment.SetEnvironmentVariable("PSX_SP_PLACES", pf2);
                    code |= SurveyPatchShotsOnce(); log.AppendLine($"  (shots {sub} done at {clock.Elapsed.TotalSeconds:0} s)"); Save();
                }
                // the pictures come after the gates: the HD tier changes the materials' textures the census reads
                var named = P7("P7_NODES").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(s => int.Parse(s.Trim().TrimStart('n'), inv)).ToList();
                if (P7("P7_ALL") == "1")
                {
                    Census("ALLON", true, keep.Select(n => "n" + n));
                    var on = P7Read(Path.Combine(dir, "fc_ALLON.tsv"));
                    var sus = on.Where(kv => P7Worse(null, kv.Value) != null).Select(kv => kv.Key).ToList();
                    Census("ALLOFF", false, sus); var off = P7Read(Path.Combine(dir, "fc_ALLOFF.tsv"));
                    var why = new SortedDictionary<string, int>(StringComparer.Ordinal); var outL = new StringBuilder(); var lost = new HashSet<int>();
                    foreach (var id in sus)
                    {
                        string w = P7Worse(off.TryGetValue(id, out var o) ? o : null, on[id]); if (w == null) continue; int n = (int)on[id]["node"]; lost.Add(n);
                        foreach (var q in w.Split(new[] { ", " }, StringSplitOptions.None)) { string k = kinds[n] + ": " + q; why.TryGetValue(k, out int c); why[k] = c + 1; }
                        outL.Append($"n{n}\t{kinds[n]}\t{w}\n");
                    }
                    File.WriteAllText(Path.Combine(dir, "worse.tsv"), outL.ToString());
                    log.AppendLine($"EVERY CLEAN PATCH IN THE FINISHED TILES: {on.Count} judged, {sus.Count} with any fault, {lost.Count} worse than the old junction (left out):"); foreach (var kv in why) log.AppendLine($"    {kv.Key}: {kv.Value}");
                    var go2 = new GameObject("~cityP7b");
                    try
                    {
                        var world = go2.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll(); CityMeshes.SurfaceTrims(map, world.NodeTrims);
                        CityMeshes.SpPlanExclude.Clear(); foreach (int n in lost) CityMeshes.SpPlanExclude.Add(n); plan = CityMeshes.SpPlanWrite(map); File.WriteAllBytes(Path.Combine(dir, "charlotte_patchplan.bytes"), plan);
                    }
                    finally { UnityEngine.Object.DestroyImmediate(go2); }
                    order.RemoveAll(lost.Contains); keep.RemoveAll(lost.Contains); CityMeshes.SpPlanSet(plan); CityMeshes.OnePaveReset();
                }
                log.AppendLine($"THE PLAN: {keep.Count} junctions ({string.Join(", ", keep.GroupBy(n => kinds[n]).OrderByDescending(g => g.Count()).Select(g => g.Key + " " + g.Count()))}), {plan.Length:N0} bytes"); Save();

                int nr = int.Parse(P7("P7_RANDOM", "8"), inv); var rnd8 = order.Take(nr).ToList();
                int nc = int.Parse(P7("P7_CENSUS", "150"), inv);
                if (nc > 0)
                {
                    var ids = order.Skip(nr).Take(nc).Select(n => "n" + n).ToList(); Census("OLD", false, ids); Census("NEW", true, ids);
                    var o = P7Read(Path.Combine(dir, "fc_OLD.tsv")); var n2 = P7Read(Path.Combine(dir, "fc_NEW.tsv"));
                    log.AppendLine($"CENSUS at {n2.Count} random clean patches, OFF -> ON: places (sum)");
                    foreach (var c in p7Cols.Concat(new[] { "tris" })) log.AppendLine(string.Format(inv, "  {0,-12} {1,3} -> {2,3}   {3,9:0.0} -> {4,9:0.0}{5}", c, o.Values.Count(r => r[c] > 0), n2.Values.Count(r => r[c] > 0), o.Values.Sum(r => r[c]), n2.Values.Sum(r => r[c]), n2.Values.Sum(r => r[c]) > o.Values.Sum(r => r[c]) + 1e-3f ? "   ABOVE OFF" : ""));
                    var bad = n2.Where(kv => o.ContainsKey(kv.Key)).Select(kv => (kv.Key, w: P7Worse(o[kv.Key], kv.Value))).Where(t => t.w != null).ToList();
                    log.AppendLine($"  worse than OFF at {bad.Count} places: " + string.Join("; ", bad.Take(60).Select(t => t.Key + " " + t.w)));
                }
                if (rnd8.Count > 0) Shots(rnd8, "random");
                if (named.Count > 0) Shots(named, "named");
                log.AppendLine($"  (cleared out of the patches so far: {CityMeshes.SpClearCut} pieces cut, {CityMeshes.SpClearDropped} dropped, {CityMeshes.SpClearMs / 1000:0.0} s; by layer {string.Join(", ", CityMeshes.SpClearBy.Select(kv => kv.Key + " " + kv.Value))})");
                playNodes = string.Join(",", rnd8.Take(int.Parse(P7("P7_PLAYN", "8"), inv)).Concat(P7("P7_PLAYNODES").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(s => int.Parse(s, inv))));
                log.AppendLine($"P7 OK at {clock.Elapsed.TotalSeconds:0} s"); Save();
            }
            catch (Exception ex) { log.AppendLine("P7 FAILED " + ex); Debug.LogException(ex); code = 1; Save(); }
            Debug.Log("[P7]\n" + log);
            if (P7("P7_PLAY") == "1" && code == 0 && playNodes != "")
            {
                Environment.SetEnvironmentVariable("PSX_SPP_NODES", playNodes); Environment.SetEnvironmentVariable("PSX_CITY_CACHE", "0");
                CitySurveyPatchPlay.OutPath = Path.Combine(dir, "play.txt"); CityMeshes.SurveyPatchOn = true; CityMeshes.OnePaveReset();
                CitySurveyPatchPlay.Run(); return;   // (it exits the editor when it is done)
            }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
