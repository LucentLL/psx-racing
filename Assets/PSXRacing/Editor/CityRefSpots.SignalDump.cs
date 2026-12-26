using System;
using System.Globalization;
using System.IO;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>(MEDIANS-1226) What FINISHED tiles carry of their traffic signals, to hold against the light list of <see cref="RunPolePlan"/>: every pole and pedestal, and per tile the triangles of the
    /// furniture, of the lit faces and of the halos (the columns of weight_TAG.tsv). PSX_PR_TILES=folder, PSX_PR_ONLY=file with "x,z" lines, PSX_PR_DIR, PSX_PR_TAG -> tileposts_TAG.tsv, tileweight_TAG.tsv.</summary>
    public static partial class CityRefSpots
    {
        public static void RunSignalDump()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0; string dir = FcEnv("PSX_PR_DIR") ?? "pr", tag = FcEnv("PSX_PR_TAG") ?? "x", tiles = FcEnv("PSX_PR_TILES"); Directory.CreateDirectory(dir); var clock = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                int n = 0, none = 0, posts = 0, ped = 0;
                using (var w = new StreamWriter(Path.Combine(dir, $"tileposts_{tag}.tsv"))) using (var h = new StreamWriter(Path.Combine(dir, $"tileweight_{tag}.tsv")))
                {
                    w.NewLine = h.NewLine = "\n"; w.WriteLine("x\tz\tfoot_y\ttop\tkind\ttile"); h.WriteLine("tile\tjunctions\tpoles\tpedestals\ttris_furniture\ttris_lamps\ttris_halos");
                    foreach (var l in File.ReadAllLines(FcEnv("PSX_PR_ONLY")))
                    {
                        var s = l.Trim().Split(','); if (s.Length < 2) continue; int tx = int.Parse(s[0], inv), tz = int.Parse(s[1], inv); if (!File.Exists(CityTileCache.PathOf(tiles, tx, tz))) { none++; continue; }
                        var dec = CityTileCache.Read(tiles, tx, tz, true); var tt = dec.trees != null ? CityTileCache.MakeTrees(dec.trees) : null; n++; var sg = tt?.signals; if (sg == null) { h.WriteLine($"{tx},{tz}\t0\t0\t0\t0\t0\t0"); continue; }
                        for (int i = 0; i < sg.poles.Count; i++) { bool p = sg.postPoles.Contains(i); posts++; if (p) ped++; var q = sg.poles[i]; w.WriteLine(string.Format(inv, "{0:0.00}\t{1:0.00}\t{2:0.00}\t{3:0.00}\t{4}\t{5},{6}", q.foot.x, q.foot.z, q.foot.y, q.top, p ? "pedestal" : "pole", tx, tz)); }
                        int T(Mesh m) { int c = 0; if (m != null) for (int k = 0; k < m.subMeshCount; k++) c += (int)m.GetIndexCount(k) / 3; return c; }
                        h.WriteLine($"{tx},{tz}\t{sg.signalJunctions}\t{sg.poles.Count}\t{sg.postPoles.Count}\t{T(sg.mesh)}\t{T(sg.lamps)}\t{T(sg.halos)}"); foreach (var m in new[] { sg.mesh, sg.lamps, sg.halos }) if (m != null) UnityEngine.Object.DestroyImmediate(m);
                    }
                }
                Debug.Log($"[SignalDump] {tag}: {n} tiles ({none} without a file), {posts} signal posts, {ped} of them pedestals; {clock.Elapsed.TotalSeconds:0} s");
            }
            catch (Exception ex) { Debug.LogError("[SignalDump] " + ex); code = 1; }
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
    }
}
