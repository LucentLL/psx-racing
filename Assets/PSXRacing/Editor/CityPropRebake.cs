using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE PARTIAL REBUILD for the street-prop kit (props-1217). A baked city tile holds its furniture as boxes (written
    /// into its buildings mesh when the bake ran without a model) and its ornamental lamp posts as boxes in its pole
    /// mesh. Once the kit has models (CityPropKitImport), those tiles must be built again so the boxes go and the
    /// placements are drawn from the kit; no other tile changes, and nothing under Scripts/City does, so the finished
    /// bake's fingerprint stays the build's.
    ///   (a) List:   every tile of a finished CityTiles folder holding a CityPropKit.Placement (TileMeshes.props) or an
    ///               ornamental lamp (twin globe / acorn: its pole tile's placement) -> PSXRacing_cityprops_tiles.txt,
    ///               one "x,z" a line, and the PSX_TILECACHE_TILES string;
    ///   (b) Bake:   CityTileBake.Bake of just those tiles into another folder, the kit imported in this project;
    ///   (c) Merge:  those tiles copied over the finished folder, its manifest's sizes corrected; the fingerprint must be
    ///               the finished one's (refused otherwise) and the cover stays "all", so the build reads it as fresh.
    /// Batch, in order (each writes PSXRacing_cityprops_rebake.txt, first line OK / FAILED):
    ///   -executeMethod PSXRacing.EditorTools.CityPropRebake.List  -psxTileDir &lt;finished&gt;
    ///   -executeMethod PSXRacing.EditorTools.CityPropRebake.Bake  -psxTileDir &lt;finished&gt; -psxPartDir &lt;work folder&gt;
    ///   -executeMethod PSXRacing.EditorTools.CityPropRebake.Merge -psxTileDir &lt;finished&gt; -psxPartDir &lt;work folder&gt;
    /// (Bake reads the list List wrote; PSX_CITYPROPS_MAX=N limits it to the first N tiles: the proof.)
    /// All = the three in one process.
    /// </summary>
    public static class CityPropRebake
    {
        static string ProjectDir => Path.GetDirectoryName(Application.dataPath);
        static string ListFile => Path.Combine(ProjectDir, "PSXRacing_cityprops_tiles.txt");
        static string ReportFile => Path.Combine(ProjectDir, "PSXRacing_cityprops_rebake.txt");

        static string Arg(string name)
        {
            var a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == name) return a[i + 1];
            return null;
        }

        static void Finish(bool ok, string text)
        {
            File.WriteAllText(ReportFile, (ok ? "OK\n" : "FAILED\n") + text + "\n");
            Debug.Log("[CityPropRebake] " + text);
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        public static void List() { bool ok = DoList(Arg("-psxTileDir") ?? CityTileCache.DefaultDir(), out string r); Finish(ok, r); }
        public static void Bake() { bool ok = DoBake(Arg("-psxPartDir"), out string r); Finish(ok, r); }
        public static void Merge() { bool ok = DoMerge(Arg("-psxTileDir") ?? CityTileCache.DefaultDir(), Arg("-psxPartDir"), out string r); Finish(ok, r); }
        public static void All()
        {
            string fin = Arg("-psxTileDir") ?? CityTileCache.DefaultDir(), part = Arg("-psxPartDir");
            var sb = new StringBuilder();
            bool ok = DoList(fin, out string r1); sb.AppendLine(r1);
            if (ok) { ok = DoBake(part, out string r2); sb.AppendLine(r2); }
            if (ok) { ok = DoMerge(fin, part, out string r3); sb.AppendLine(r3); }
            Finish(ok, sb.ToString().TrimEnd());
        }

        public static bool DoList(string fin, out string report)
        {
            var m = CityTileCache.Manifest.Load(fin);
            if (m == null) { report = "no manifest in " + fin; return false; }
            var hits = new List<(int x, int z, int props, int lamps)>();
            int read = 0, failed = 0, propsN = 0, lampsN = 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (var t in m.tiles)
            {
                var d = CityTileCache.Read(fin, t.tx, t.tz, false);
                read++;
                if (d == null || d.error != null || d.tm == null) { failed++; d?.Release(); continue; }
                int p = d.tm.props.Count, l = 0;
                foreach (var lamp in d.tm.lamps) if (lamp.kind == CityMeshes.LampTwin || lamp.kind == CityMeshes.LampAcorn) l++;
                d.Release();
                if (p + l > 0) { hits.Add((t.tx, t.tz, p, l)); propsN += p; lampsN += l; }
            }
            var sb = new StringBuilder();
            foreach (var h in hits) sb.Append(h.x).Append(',').Append(h.z).Append(',').Append(h.props).Append(',').Append(h.lamps).AppendLine();
            File.WriteAllText(ListFile, sb.ToString());
            var tiles = new List<string>(); foreach (var h in hits) tiles.Add(h.x + "," + h.z);
            report = $"LIST {fin}: {read} tiles read ({failed} unreadable) in {clock.Elapsed.TotalSeconds:0} s; {hits.Count} hold street props ({propsN} placements, {lampsN} ornamental lamps) -> {ListFile}\n  PSX_TILECACHE_TILES={string.Join(";", tiles)}";
            return failed == 0;
        }

        static List<Vector2Int> ReadList()
        {
            var l = new List<Vector2Int>();
            if (!File.Exists(ListFile)) return l;
            foreach (var line in File.ReadAllLines(ListFile))
            {
                var p = line.Split(',');
                if (p.Length >= 2 && int.TryParse(p[0], out int x) && int.TryParse(p[1], out int z)) l.Add(new Vector2Int(x, z));
            }
            int max;
            if (int.TryParse(Environment.GetEnvironmentVariable("PSX_CITYPROPS_MAX"), out max) && max > 0 && l.Count > max) l = l.GetRange(0, max);
            return l;
        }

        public static bool DoBake(string part, out string report)
        {
            if (string.IsNullOrEmpty(part)) { report = "no -psxPartDir"; return false; }
            CityPropKit.Prime();
            int kinds = 0; for (byte k = 0; k < CityPropKit.Names.Length; k++) if (CityPropKit.Has(k)) kinds++;
            if (kinds == 0) { report = "the kit has no model in this project (run CityPropKitImport first): nothing would change"; return false; }
            var tiles = ReadList();
            if (tiles.Count == 0) { report = "no tile list (run List first)"; return false; }
            if (Directory.Exists(part)) foreach (var f in Directory.GetFiles(part)) File.Delete(f);
            bool ok = CityTileBake.Bake(part, tiles, out string r);
            report = $"BAKE {tiles.Count} tiles with {kinds} kit kinds into {part}: " + (ok ? "OK " : "FAILED ") + r;
            return ok;
        }

        public static bool DoMerge(string fin, string part, out string report)
        {
            var mf = CityTileCache.Manifest.Load(fin);
            var mp = CityTileCache.Manifest.Load(part);
            if (mf == null || mp == null) { report = "MERGE: no manifest in " + (mf == null ? fin : part); return false; }
            if (mf.fingerprint != mp.fingerprint || mf.format != mp.format || mf.settings != mp.settings)
            {
                report = $"MERGE REFUSED: the partial bake is not the finished bake's (fingerprint {Short(mp.fingerprint)} vs {Short(mf.fingerprint)}, settings {mp.settings} vs {mf.settings}): rebake in the project that made {fin}";
                return false;
            }
            var size = new Dictionary<long, long>();
            int copied = 0; long delta = 0;
            foreach (var t in mp.tiles)
            {
                string src = CityTileCache.PathOf(part, t.tx, t.tz), dst = CityTileCache.PathOf(fin, t.tx, t.tz);
                if (!File.Exists(src)) { report = "MERGE: missing " + src; return false; }
                long before = File.Exists(dst) ? new FileInfo(dst).Length : 0;
                File.Copy(src, dst + ".tmp", true);
                if (File.Exists(dst)) File.Delete(dst);
                File.Move(dst + ".tmp", dst);
                long after = new FileInfo(dst).Length;
                size[((long)t.tx << 32) ^ (uint)t.tz] = after;
                delta += after - before; copied++;
            }
            for (int i = 0; i < mf.tiles.Count; i++)
            {
                var t = mf.tiles[i];
                if (size.TryGetValue(((long)t.tx << 32) ^ (uint)t.tz, out long b)) mf.tiles[i] = (t.tx, t.tz, b);
            }
            foreach (var t in mp.tiles)
                if (!mf.tiles.Exists(q => q.tx == t.tx && q.tz == t.tz)) mf.tiles.Add((t.tx, t.tz, size[((long)t.tx << 32) ^ (uint)t.tz]));
            mf.note = (mf.note ?? "") + $" | props-1217 partial rebuild {DateTime.Now:s}: {copied} tiles";
            mf.Save(fin);
            bool fresh = CityTileBake.IsFresh(fin, out _, out string why);
            report = $"MERGE {copied} tiles into {fin} ({delta / 1024.0:+0;-0} KB), manifest corrected (cover {mf.cover}); fresh in this project: {fresh} ({why})";
            return true;
        }

        static string Short(string s) => string.IsNullOrEmpty(s) ? "-" : s.Length > 12 ? s.Substring(0, 12) : s;
    }
}
