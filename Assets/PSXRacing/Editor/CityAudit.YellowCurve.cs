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
                LineModel.StTell = new List<string>(); LineModel.LoTell = new List<string>(); var map = CityMap.Get(); LineModel.YellowCurveOn = LineModel.PatchLinesOn = LineModel.NoDotsSeenOn = true; var trims = CityMeshes.ComputeTrims(map); CityMeshes.YcTell = new List<string>(); CityMeshes.ResetMarks(); CityMeshes.EnsureMarks(map, trims);
                File.WriteAllText(Path.Combine(dir, "yellowcurve.tsv"), "node\tx\tz\tresult\tnumbers\tstreet\n" + string.Join("\n", CityMeshes.YcTell) + "\n"); CityMeshes.YcTell = null; Debug.Log("[YellowCurve] listed");
                // the outer edges of the splits: the corner before and after the taper (LineModel.SplitTaper.cs)
                File.WriteAllText(Path.Combine(dir, "splittaper.tsv"), "node\tx\tz\thalf\tcorner\tafter\tm_before\tm_past\twidest\tstreet\n" + string.Join("\n", LineModel.StTell) + "\n"); LineModel.StTell = null; File.WriteAllText(Path.Combine(dir, "laneopen.tsv"), "node\troad\tend\tside\twide\trule_m\tphoto_m\tat_most\tstreet\n" + string.Join("\n", new HashSet<string>(LineModel.LoTell)) + "\n"); LineModel.LoTell = null;
                {
                    var o = new System.Text.StringBuilder("node\trecord\tscope\tframes\tskipped\n"); var rec = new HashSet<int>(); if (map.splt != null) foreach (var x in map.splt) rec.Add(x.node); var fr = new Dictionary<int, int>(); foreach (var f in LineModel.SplitFrames) { fr.TryGetValue(f.node, out int c); fr[f.node] = c + 1; }
                    var why = new Dictionary<int, string>(); foreach (var x in LineModel.SplitSkipped) { int sp = x.IndexOf(' '); if (sp > 1 && int.TryParse(x.Substring(1, sp - 1), out int m)) why[m] = (why.TryGetValue(m, out var w) ? w + " | " : "") + x.Substring(sp + 1); }
                    foreach (var row in File.ReadAllLines(Path.Combine(dir, "yellowcurve.tsv"))) if (int.TryParse(row.Split('\t')[0], out int m)) o.Append($"{m}\t{rec.Contains(m)}\t{LineModel.InSplitScope(map, m)}\t{(fr.TryGetValue(m, out int c) ? c : 0)}\t{(why.TryGetValue(m, out var w) ? w : "")}\n");
                    File.WriteAllText(Path.Combine(dir, "splits.tsv"), o.ToString());
                }
                // PSX_YC_LINES=edge,s0,s1,step|...: where a road's lines stand, and the rows of its patches
                string ql = Environment.GetEnvironmentVariable("PSX_YC_LINES");
                if (!string.IsNullOrEmpty(ql))
                {
                    var o = new System.Text.StringBuilder(); var inv = System.Globalization.CultureInfo.InvariantCulture; var la = new List<LineModel.LineAt>(); CityMeshes.SurfaceTrims(map, trims);
                    foreach (var one in ql.Split('|'))
                    {
                        var a = one.Split(','); var e = map.edges[int.Parse(a[0])]; float s0 = float.Parse(a[1], inv), s1 = Mathf.Min(e.length, float.Parse(a[2], inv)), st = float.Parse(a[3], inv); o.Append($"e{e.index} {e.name} {e.a}->{e.b} {e.length:0.00} m\n"); foreach (var j in JunctionSurfaces.All) if (j.rowOf.TryGetValue(e.index, out float rw)) o.Append($"  row {rw:0.00} m from n{j.ownerNode}\n");
                        foreach (var mk in CityMeshes.MarksOf(e.index) ?? new List<CityMeshes.PaintMark>()) o.Append(string.Format(inv, "  mark style {0} k {1} {2:0.00}-{3:0.00} {4}\n", mk.style, mk.k, mk.s0, mk.s1, mk.what));
                        for (float s = s0; s <= s1 + 1e-3f; s += st) { LineModel.LinesAt(e, s, la); LineModel.Extents(e, s, out float eM, out float eP); o.Append(string.Format(inv, "  s {0:0.00} edge {1:0.00} {2:0.00} |", s, -eM, eP)); foreach (var q in la) o.Append(string.Format(inv, " {0}{1}:{2:0.00}", q.k, "PMYyw"[Mathf.Min(4, (int)LineModel.LayoutOf(e).kind[q.k])], q.lat)); o.Append('\n'); }
                    }
                    File.WriteAllText(Path.Combine(dir, "lines.txt"), o.ToString());
                }
                // the surveyed patches whose painted lines the round changes
                CityMeshes.SpTieTell = new List<string>(); var on = CityMeshes.SpStripSums(map, trims); File.WriteAllText(Path.Combine(dir, "rowtie.tsv"), "node\tx\tz\troad\tcolour\tstep\tstreet\n" + string.Join("\n", CityMeshes.SpTieTell) + "\n# " + string.Join(" ", CityMeshes.SpTieWhy) + "\n"); CityMeshes.SpTieTell = null; LineModel.YellowCurveOn = LineModel.PatchLinesOn = LineModel.NoDotsSeenOn = false; CityMeshes.ResetMarks(); CityMeshes.EnsureMarks(map, trims); var off = CityMeshes.SpStripSums(map, trims); var l = new List<string>(); foreach (var kv in on) if (!off.TryGetValue(kv.Key, out long w) || w != kv.Value) l.Add($"{kv.Key}\t{map.nodes[kv.Key].x:0.0}\t{map.nodes[kv.Key].y:0.0}\t{w}\t{kv.Value}");
                File.WriteAllText(Path.Combine(dir, "patchlines.tsv"), string.Join("\n", l) + "\n"); Debug.Log($"[YellowCurve] surveyed patches whose lines change: {l.Count} of {on.Count}");
            }
            catch (Exception ex) { Debug.LogError("[YellowCurve] FAILED " + ex); code = 1; }
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
    }
}
