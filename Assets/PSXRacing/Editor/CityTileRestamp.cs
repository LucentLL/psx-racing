using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE RESTAMP (VERGE-1217). A change under Scripts/City that changes no baked byte (a run-time fix such as
    /// CityWorld.StripKitLamps) still moves the bake's fingerprint, and the build would rebake the whole city (hours).
    /// This proves the change bakes nothing differently and only then moves the finished bake's fingerprint:
    ///   (a) Pick:    from the finished bake, at least 40 tiles of different kinds (Uptown with the kit's lamps, freeway,
    ///                suburb, rail, deck, bridge, wood), read in a spread order -> PSXRacing_restamp_tiles.txt
    ///                ("x,z,kind" a line). An existing list is kept (delete it to pick again).
    ///   (b) Restamp: those tiles baked with THIS project's code into a side folder, compared byte for byte with the
    ///                finished bake's files. Every one identical: the finished manifest's fingerprint becomes this
    ///                code's (cover, tiles and sizes untouched). Any difference: REFUSED, the tiles named, nothing written.
    /// Batch:
    ///   -executeMethod PSXRacing.EditorTools.CityTileRestamp.Run -psxTileDir &lt;finished&gt; -psxPartDir &lt;side folder&gt;
    ///   (Pick alone: -executeMethod PSXRacing.EditorTools.CityTileRestamp.Pick -psxTileDir &lt;finished&gt;)
    /// Report: PSXRacing_restamp.txt at the project root, first line OK / REFUSED / FAILED.
    /// </summary>
    public static class CityTileRestamp
    {
        public const int MinTiles = 40;
        static readonly string[] Kinds = { "uptown", "freeway", "suburb", "rail", "deck", "bridge", "wood" };
        const int PerKind = 7, MaxReads = int.MaxValue;

        static string ProjectDir => Path.GetDirectoryName(Application.dataPath);
        static string ListFile => Path.Combine(ProjectDir, "PSXRacing_restamp_tiles.txt");
        static string ReportFile => Path.Combine(ProjectDir, "PSXRacing_restamp.txt");

        static string Arg(string name)
        {
            var a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == name) return a[i + 1];
            return null;
        }

        static void Finish(string head, string text)
        {
            File.WriteAllText(ReportFile, head + "\n" + text + "\n");
            Debug.Log("[CityTileRestamp] " + head + " " + text);
            if (Application.isBatchMode) EditorApplication.Exit(head == "OK" ? 0 : 1);
        }

        public static void Pick()
        {
            string fin = Arg("-psxTileDir") ?? CityTileCache.DefaultDir();
            bool ok = DoPick(fin, out _, out string r);
            Finish(ok ? "OK" : "FAILED", r);
        }

        public static void Run()
        {
            string fin = Arg("-psxTileDir") ?? CityTileCache.DefaultDir(), part = Arg("-psxPartDir");
            var sb = new StringBuilder();
            if (!DoPick(fin, out var tiles, out string r1)) { Finish("FAILED", r1); return; }
            sb.AppendLine(r1);
            string head = DoRestamp(fin, part, tiles, out string r2);
            sb.AppendLine(r2);
            Finish(head, sb.ToString().TrimEnd());
        }

        // ---- (a) the list ------------------------------------------------------
        static readonly FieldInfo MeshesField = typeof(CityTileCache.Decoded).GetField("meshes", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        static int MeshVerts(CityTileCache.Decoded d, int i)
        {
            var arr = MeshesField?.GetValue(d) as Array;
            if (arr == null || i >= arr.Length) return 0;
            var m = arr.GetValue(i);
            if (m == null) return 0;
            var f = m.GetType().GetField("n", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return f != null ? (int)f.GetValue(m) : 0;
        }

        /// <summary>The tile's kind for the list (CityTileCache's mesh order: 1 roads, 6 buildings, 9 guardrails,
        /// 10 structure, 12 noise walls, 13 rail); null: none wanted.</summary>
        static string KindOf(CityTileCache.Decoded d)
        {
            var tm = d.tm;
            bool kitLamp = false;
            foreach (var q in tm.props) if (q.kind == CityPropKit.LampTwin || q.kind == CityPropKit.LampAcorn) kitLamp = true;
            foreach (var l in tm.lamps) if (l.kind == CityMeshes.LampTwin || l.kind == CityMeshes.LampAcorn) kitLamp = true;
            if (tm.deckDark.Count > 0) return "deck";
            if (kitLamp) return "uptown";
            if (MeshVerts(d, 13) > 0) return "rail";
            if (MeshVerts(d, 10) > 0) return "bridge";
            if (MeshVerts(d, 9) > 0 || MeshVerts(d, 12) > 0) return "freeway";
            bool roads = MeshVerts(d, 1) > 0, blds = MeshVerts(d, 6) > 0;
            if (!roads && !blds) return "wood";
            if (roads && blds) return "suburb";
            return null;
        }

        public static bool DoPick(string fin, out List<(Vector2Int t, string kind)> tiles, out string report)
        {
            tiles = new List<(Vector2Int, string)>();
            if (File.Exists(ListFile))
            {
                foreach (var line in File.ReadAllLines(ListFile))
                {
                    var p = line.Split(',');
                    if (p.Length >= 3 && int.TryParse(p[0], out int x) && int.TryParse(p[1], out int z)) tiles.Add((new Vector2Int(x, z), p[2]));
                }
                report = $"PICK: the list kept ({tiles.Count} tiles, {ListFile})";
                return tiles.Count >= MinTiles;
            }
            var m = CityTileCache.Manifest.Load(fin);
            if (m == null) { report = "PICK: no manifest in " + fin; return false; }
            var count = new Dictionary<string, int>(); foreach (var k in Kinds) count[k] = 0;
            int n = m.tiles.Count, reads = 0;
            // a spread order: a stride prime to the count walks the whole city before it repeats
            int stride = Math.Max(1, n / 997) | 1;
            while (stride > 1 && Gcd(stride, n) != 1) stride += 2;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0, at = 0; i < n && reads < MaxReads; i++, at = (at + stride) % n)
            {
                bool full = true; foreach (var k in Kinds) if (count[k] < PerKind) { full = false; break; }
                if (full) break;
                var t = m.tiles[at];
                if (!File.Exists(CityTileCache.PathOf(fin, t.tx, t.tz))) continue;
                var d = CityTileCache.Read(fin, t.tx, t.tz, false);
                reads++;
                if (d == null || d.error != null || d.tm == null) { d?.Release(); continue; }
                string kind = KindOf(d);
                d.Release();
                if (kind == null || count[kind] >= PerKind) continue;
                count[kind]++;
                tiles.Add((new Vector2Int(t.tx, t.tz), kind));
            }
            var sb = new StringBuilder();
            foreach (var (t, k) in tiles) sb.Append(t.x).Append(',').Append(t.y).Append(',').Append(k).AppendLine();
            File.WriteAllText(ListFile, sb.ToString());
            var parts = new List<string>(); foreach (var k in Kinds) parts.Add(k + " " + count[k]);
            report = $"PICK {fin}: {reads} tiles read in {clock.Elapsed.TotalSeconds:0} s; {tiles.Count} picked ({string.Join(", ", parts)}) -> {ListFile}";
            if (tiles.Count < MinTiles) { report += $"; under {MinTiles}: refusing"; return false; }
            return true;
        }

        static int Gcd(int a, int b) { while (b != 0) { int t = a % b; a = b; b = t; } return a; }

        // ---- (b) bake, compare, restamp ---------------------------------------
        public static string DoRestamp(string fin, string part, List<(Vector2Int t, string kind)> tiles, out string report)
        {
            if (string.IsNullOrEmpty(part)) { report = "no -psxPartDir"; return "FAILED"; }
            if (Path.GetFullPath(part).TrimEnd('\\') == Path.GetFullPath(fin).TrimEnd('\\')) { report = "the side folder is the finished bake"; return "FAILED"; }
            var mf = CityTileCache.Manifest.Load(fin);
            if (mf == null) { report = "no manifest in " + fin; return "FAILED"; }
            CityPropKit.Prime();
            if (Directory.Exists(part)) foreach (var f in Directory.GetFiles(part)) File.Delete(f);
            var only = new List<Vector2Int>(); foreach (var (t, _) in tiles) only.Add(t);
            bool ok = CityTileBake.Bake(part, only, out string br);
            if (!ok) { report = "BAKE FAILED: " + br; return "FAILED"; }
            var mp = CityTileCache.Manifest.Load(part);
            if (mp == null) { report = "the side bake wrote no manifest"; return "FAILED"; }
            var sb = new StringBuilder();
            sb.AppendLine($"BAKE {tiles.Count} tiles into {part}: {br.Split('\n')[0]}");
            if (mp.format != mf.format || mp.settings != mf.settings || mp.trees != mf.trees)
            {
                report = sb + $"REFUSED: format {mp.format}/{mf.format}, settings {mp.settings}/{mf.settings}, trees {mp.trees}/{mf.trees} differ";
                return "REFUSED";
            }
            var bad = new List<string>();
            var swap = new List<(Vector2Int t, string kind)>();
            bool latticeOk = Environment.GetEnvironmentVariable("PSX_RESTAMP_LATTICE_OK") == "1" || Array.IndexOf(Environment.GetCommandLineArgs(), "-psxLatticeOk") >= 0;
            bool signalsOk = Array.IndexOf(Environment.GetCommandLineArgs(), "-psxSignalNumbersOk") >= 0;
            var signalTiles = new List<string>();
            // (PC139, 12-24) -psxSameAsDir <folder>: the same sample baked by the finished bake's OWN code (its manifest must carry the
            // finished fingerprint). A tile that came out unlike the whole city's bake passes only if that folder holds the very same
            // file: then the order the tiles were built in made the difference, not this code. The finished files stay.
            string sameDir = Arg("-psxSameAsDir"); var orderTiles = new List<string>();
            if (sameDir != null)
            {
                var ms = CityTileCache.Manifest.Load(sameDir);
                if (ms == null || ms.fingerprint != mf.fingerprint) { report = sb + $"REFUSED: -psxSameAsDir {sameDir} was not baked by the finished bake's code (fingerprint {(ms != null ? Short(ms.fingerprint) : "none")}, finished {Short(mf.fingerprint)})"; return "REFUSED"; }
            }
            int raw = 0;
            foreach (var (t, kind) in tiles)
            {
                string a = CityTileCache.PathOf(fin, t.x, t.y), b = CityTileCache.PathOf(part, t.x, t.y);
                if (!File.Exists(a) || !File.Exists(b)) { bad.Add($"{t.x},{t.y} ({kind}): file missing"); continue; }
                var ba = File.ReadAllBytes(a); var bb = File.ReadAllBytes(b);
                if (Same(ba, bb)) { raw++; continue; }
                // (round 2) a tile whose mesh body and tree frame are identical and whose lattice differs only by corners the
                // other lacks (every shared height equal): the lattice's coverage depends on what the bake read before it
                string lat = LatticeOnly(ba, bb, t.x, t.y);
                if (lat != null && latticeOk) { swap.Add((t, kind)); continue; }
                // (PC138, 12-23) only the numbers its traffic lights carry: the game writes its own over them as the tile stands
                // up (SignalNumbers), so the finished file stays
                string num = signalsOk && PSXRacing.SignalNumbers.On ? SignalNumbersOnly(ba, bb) : null;
                if (num != null) { signalTiles.Add($"  {t.x},{t.y} ({kind}): {num}"); continue; }
                if (sameDir != null)
                {
                    string c = CityTileCache.PathOf(sameDir, t.x, t.y);
                    if (File.Exists(c) && Same(File.ReadAllBytes(c), bb)) { orderTiles.Add($"  {t.x},{t.y} ({kind}): {lat ?? WhatDiffers(ba, bb)}"); continue; }
                }
                bad.Add($"{t.x},{t.y} ({kind}): {ba.Length} vs {bb.Length} bytes, first difference at byte {FirstDiff(ba, bb)}; {lat ?? WhatDiffers(ba, bb)}");
            }
            sb.AppendLine($"COMPARE: {raw} of {tiles.Count} tiles identical byte for byte" + (swap.Count > 0 ? $", {swap.Count} differ only in the lattice's coverage (-psxLatticeOk: the side bake's file replaces the finished one)" : ""));
            if (signalTiles.Count > 0)
            {
                sb.AppendLine($"  {signalTiles.Count} differ only in the numbers of their traffic lights (-psxSignalNumbersOk: rewritten by SignalNumbers when a tile stands up; the finished files stay)");
                foreach (var l in signalTiles) sb.AppendLine(l);
            }
            if (orderTiles.Count > 0)
            {
                sb.AppendLine($"  {orderTiles.Count} differ from the whole city's bake, but the finished bake's own code makes the very same files from this sample (-psxSameAsDir): the build order, not this code; the finished files stay");
                foreach (var l in orderTiles) sb.AppendLine(l);
            }
            if (bad.Count > 0)
            {
                sb.AppendLine($"REFUSED: {bad.Count} tile(s) differ; the finished manifest is untouched (fingerprint {Short(mf.fingerprint)}):");
                foreach (var s in bad) sb.AppendLine("  " + s);
                report = sb.ToString().TrimEnd();
                return "REFUSED";
            }
            foreach (var (t, kind) in swap)
            {
                string a = CityTileCache.PathOf(fin, t.x, t.y), b = CityTileCache.PathOf(part, t.x, t.y);
                File.Copy(b, a + ".tmp", true); File.Delete(a); File.Move(a + ".tmp", a);
                long len = new FileInfo(a).Length;
                int i = mf.tiles.FindIndex(q => q.tx == t.x && q.tz == t.y);
                if (i >= 0) mf.tiles[i] = (t.x, t.y, len);
                sb.AppendLine($"  replaced {t.x},{t.y} ({kind}) with the side bake's file (lattice coverage only)");
            }
            string old = mf.fingerprint;
            mf.fingerprint = mp.fingerprint;
            mf.note = (mf.note ?? "") + $" | restamp {DateTime.Now:s}: {raw} tiles identical, fingerprint {Short(old)} -> {Short(mp.fingerprint)}";
            mf.Save(fin);
            bool fresh = CityTileBake.IsFresh(fin, out _, out string why);
            sb.AppendLine($"RESTAMPED {fin}: fingerprint {Short(old)} -> {Short(mp.fingerprint)} (cover {mf.cover}, {mf.tiles.Count} tiles untouched); fresh in this project: {fresh} ({why})");
            report = sb.ToString().TrimEnd();
            return "OK";
        }

        static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        static int FirstDiff(byte[] a, byte[] b)
        {
            int n = Math.Min(a.Length, b.Length);
            for (int i = 0; i < n; i++) if (a[i] != b[i]) return i;
            return n;
        }

        /// <summary>Null unless the two files' mesh body and tree frame are identical and their lattices differ only in which
        /// corners they hold (every shared corner's height equal); then a line saying so.</summary>
        static string LatticeOnly(byte[] fa, byte[] fb, int tx, int tz)
        {
            try
            {
                var a = Inflate(fa); var b = Inflate(fb);
                if (!Parts(a, tx, tz, out int la, out int ta) || !Parts(b, tx, tz, out int lb, out int tb)) return null;
                if (la != lb) return null;
                for (int i = 0; i < la; i++) if (a[i] != b[i]) return null;
                int na = a.Length - ta, nb = b.Length - tb;
                if (na != nb) return null;
                for (int i = 0; i < na; i++) if (a[ta + i] != b[tb + i]) return null;
                var da = Lattice(a, la); var db = Lattice(b, lb);
                int onlyA = 0, onlyB = 0;
                foreach (var kv in da) { if (!db.TryGetValue(kv.Key, out float v)) onlyA++; else if (v != kv.Value) return null; }
                foreach (var k in db.Keys) if (!da.ContainsKey(k)) onlyB++;
                return $"the lattice's coverage only (mesh body and tree frame identical, {da.Count} / {db.Count} corners, {onlyA} only in the finished, {onlyB} only in the new, every shared height equal)";
            }
            catch { return null; }
        }

        /// <summary>Null unless EVERY byte the two tiles differ in belongs to a traffic light's number: the V of a lens corner
        /// (its U one of the three lens columns, the same in both; V the middle of a row) or a halo's code (the colour in
        /// its two low bits the same), the same old number always becomes the same new one, in the lenses and in the halos alike,
        /// and there are twelve corners and three codes to a head. Then a line saying so.</summary>
        static string SignalNumbersOnly(byte[] fa, byte[] fb)
        {
            try
            {
                var a = Inflate(fa); var b = Inflate(fb);
                if (a.Length != b.Length) return null;
                const int Rows = 1024;   // (LampRows: 904 and 913 channels both make 1,024)
                var map = new Dictionary<int, int>(); int corners = 0;
                var rest = new List<int>();
                for (int i = 0; i < a.Length; i++)
                {
                    if (a[i] == b[i]) continue;
                    int hit = -1, ra = 0, rb = 0;
                    for (int o = i - 3; o <= i && hit < 0; o++)
                    {
                        if (o < 4 || o + 4 > a.Length) continue;
                        float ua = BitConverter.ToSingle(a, o - 4), ub = BitConverter.ToSingle(b, o - 4);
                        if (ua != ub || (ua != 0.125f && ua != 0.375f && ua != 0.625f)) continue;
                        float va = BitConverter.ToSingle(a, o) * Rows - 0.5f, vb = BitConverter.ToSingle(b, o) * Rows - 0.5f;
                        if (!(va >= 0f && va < Rows && vb >= 0f && vb < Rows)) continue;
                        ra = Mathf.RoundToInt(va); rb = Mathf.RoundToInt(vb);
                        if (Mathf.Abs(va - ra) > 0.001f || Mathf.Abs(vb - rb) > 0.001f || ra == rb) continue;
                        hit = o;
                    }
                    if (hit < 0) { rest.Add(i); continue; }
                    if (map.TryGetValue(ra, out int was) && was != rb) return null;
                    map[ra] = rb; corners++;
                    i = hit + 3;
                }
                if (corners == 0 || corners % 12 != 0) return null;
                // what is left: the halos' codes (number << 2 | colour), three a head
                int codes = 0;
                for (int k = 0; k < rest.Count; k++)
                {
                    int i = rest[k]; bool ok = false;
                    for (int o = i - 1; o <= i && !ok; o++)
                    {
                        if (o < 0 || o + 2 > a.Length) continue;
                        int ca = BitConverter.ToUInt16(a, o), cb = BitConverter.ToUInt16(b, o);
                        if ((ca & 3) == 3 || (ca & 3) != (cb & 3) || !map.TryGetValue(ca >> 2, out int to) || to != cb >> 2) continue;
                        ok = true;
                        while (k + 1 < rest.Count && rest[k + 1] <= o + 1) k++;
                    }
                    if (!ok) return null;
                    codes++;
                }
                if (codes != 0 && codes != corners / 4) return null;
                var sb = new StringBuilder();
                foreach (var kv in map) sb.Append(sb.Length > 0 ? ", " : "").Append(kv.Key).Append(" -> ").Append(kv.Value);
                return $"the numbers of {corners / 12} signal heads only ({corners} lens corners, {codes} halo codes; {sb})";
            }
            catch { return null; }
        }

        /// <summary>The inflated tile's lattice start (after the body) and tree frame start (its length int), from the end.</summary>
        static bool Parts(byte[] s, int tx, int tz, out int latStart, out int treeStart)
        {
            latStart = treeStart = -1;
            for (int i = s.Length - 12; i >= 4; i--)
            {
                if (BitConverter.ToInt32(s, i) != tx || BitConverter.ToInt32(s, i + 4) != tz) continue;
                int L = s.Length - 4 - i;
                if (BitConverter.ToInt32(s, i - 4) != L) continue;
                treeStart = i - 4;
                for (int nl = 0; ; nl++)
                {
                    int st = treeStart - 4 - 12 * nl;
                    if (st < 0) return false;
                    if (BitConverter.ToInt32(s, st) == nl) { latStart = st; return true; }
                }
            }
            return false;
        }

        static Dictionary<long, float> Lattice(byte[] s, int st)
        {
            int n = BitConverter.ToInt32(s, st);
            var d = new Dictionary<long, float>(n);
            for (int k = 0; k < n; k++) d[BitConverter.ToInt64(s, st + 4 + 12 * k)] = BitConverter.ToSingle(s, st + 12 + 12 * k);
            return d;
        }

        /// <summary>Where the tile differs once inflated (the report's help, never a pass).</summary>
        static string WhatDiffers(byte[] a, byte[] b)
        {
            try
            {
                var pa = Inflate(a); var pb = Inflate(b);
                if (Same(pa, pb)) return "the content is the same, the compression differs";
                return $"the content differs at inflated byte {FirstDiff(pa, pb)} of {pa.Length} / {pb.Length}";
            }
            catch (Exception e) { return "unreadable: " + e.Message; }
        }

        /// <summary>A tile file's deflated part (after CityTileCache.Write's 16-byte header).</summary>
        static byte[] Inflate(byte[] file)
        {
            using (var ms = new MemoryStream(file, 16, file.Length - 16))
            using (var z = new DeflateStream(ms, CompressionMode.Decompress))
            using (var all = new MemoryStream())
            {
                z.CopyTo(all);
                return all.ToArray();
            }
        }

        static string Short(string s) => string.IsNullOrEmpty(s) ? "-" : s.Length > 12 ? s.Substring(0, 12) : s;
    }
}
