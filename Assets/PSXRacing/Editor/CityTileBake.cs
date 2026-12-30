using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE CITY TILE BAKE (phase 1 of Forza-style streaming, 2026-11-02): every
    /// Charlotte tile built by the ONE generator (CityMeshes.Build - the
    /// TileJob's own steps) and written by <see cref="CityTileCache.Write"/>,
    /// one file a tile, then a manifest stamped with the fingerprint of what
    /// built it. A cache, never a copy: the fingerprint covers
    ///   * the generator's sources (<see cref="CodeDirs"/>, <see cref="CodeFiles"/>
    ///     - line endings ignored) and the bake's own format,
    ///   * the city data it reads (<see cref="DataFiles"/>),
    ///   * the generator's environment switches (CityTileCache.Settings),
    ///   * (format 2, city-tree-bake) the planting's one input from an asset: the
    ///     city kit's tree low-reach table (<see cref="KitHash"/>),
    /// so a change to any of them makes the bake STALE: the editor and a player
    /// built after it ignore it and build live, and the Win64 build
    /// (PSXBuildWin64) bakes again. Nothing here is ever committed (/CityTiles/
    /// is git-ignored); the bake lives in the project (sandbox) folder.
    ///
    /// Format 2 (city-tree-bake, 2026-11-03): each tile is planted as play
    /// plants it and its TREE FRAME is written with it (captured through
    /// CityWorld.TreeFrameReady the moment the planting ends), so a baked tile
    /// plants nothing at runtime.
    ///
    ///   Unity.exe -batchmode -projectPath &lt;sandbox&gt; -executeMethod PSXRacing.EditorTools.CityTileBake.BakeFromCommandLine
    ///             [-psxTileDir &lt;dir&gt;] [-psxTileForce]   (PSX_TILECACHE_TILES=x,z;x,z... bakes only those)
    /// Report: PSXRacing_citytiles.txt at the project root.
    ///
    /// Building on it: a generator that starts reading a source file outside
    /// Scripts/City, or a data file, adds it to the lists below.
    /// </summary>
    [InitializeOnLoad]
    public static class CityTileBake
    {
        static CityTileBake() { { string s = Environment.GetEnvironmentVariable("CITYSIM_STAMP"); if (string.IsNullOrEmpty(s)) CityTileCache.EditorFingerprint = Fingerprint; else CityTileCache.EditorFingerprint = () => s; } }

        static string ProjectDir => Path.GetDirectoryName(Application.dataPath);

        /// <summary>A bake stops rather than leave less than this free on its
        /// drive (the owner's floor: other sessions build on the same disk).</summary>
        public const long MinFreeBytes = 15L * 1024 * 1024 * 1024;

        /// <summary>PSX_BAKE_PROJECT=0 keeps the hard floor above and drops the
        /// PROJECTED stop. The projection divides the space the drive has lost by
        /// the bytes this bake has written, so anything else written to the drive
        /// in the bake's first minutes reads as a huge loss per byte: on
        /// 2026-11-15 a 7 GB sandbox copy made beside it stopped a bake at tile
        /// 2600 that would have fitted with 25 GB to spare.</summary>
        static readonly bool ProjectDisk = System.Environment.GetEnvironmentVariable("PSX_BAKE_PROJECT") != "0";

        // ---- RESUME (review136, 2026-12-21) ---------------------------------
        // A bake that stops part way (the disk floor above, a kill) leaves whole tile files and no manifest, and used to
        // begin again at tile 0: 12,100 of 39,140 tiles lost on the night of PC136. PSX_BAKE_RESUME_SINCE is the local time
        // the stopped bake began ("2026-12-21T17:29:00") and PSX_BAKE_RESUME_FP the first 12 characters of ITS fingerprint
        // (its log: "[CityTileCache] STALE bake (fingerprint <old>, this build <this one>)"). With the fingerprint unchanged a
        // tile whose file was written after that time is read back whole and kept; every other tile is built. Another
        // fingerprint, or either variable missing: the whole city is built, as always.
        static bool Resuming(string fp, out DateTime since)
        {
            since = DateTime.MaxValue;
            string s = Environment.GetEnvironmentVariable("PSX_BAKE_RESUME_SINCE"), f = Environment.GetEnvironmentVariable("PSX_BAKE_RESUME_FP");
            if (string.IsNullOrEmpty(s) || string.IsNullOrEmpty(f)) return false;
            if (f.Length < 12 || !fp.StartsWith(f, StringComparison.Ordinal))
            { Debug.LogWarning($"[CityTileBake] no resume: the stopped bake was {f}, this one is {Short(fp)} - every tile is built"); return false; }
            if (!DateTime.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeLocal, out since))
            { Debug.LogWarning($"[CityTileBake] no resume: PSX_BAKE_RESUME_SINCE '{s}' is not a time - every tile is built"); return false; }
            return true;
        }

        /// <summary>The stopped bake's file for this tile, read back to its end mark. False: build it.</summary>
        static bool Kept(string dir, Vector2Int t, DateTime since, out long n)
        {
            n = 0;
            var fi = new FileInfo(CityTileCache.PathOf(dir, t.x, t.y));
            if (!fi.Exists || fi.LastWriteTime < since) return false;
            var d = CityTileCache.Read(dir, t.x, t.y, false);
            bool ok = d.error == null;
            if (!ok) Debug.LogWarning($"[CityTileBake] tile {t.x},{t.y} of the stopped bake does not read back ({d.error}) - built again");
            d.Release();
            if (ok) n = fi.Length;
            return ok;
        }

        // ---- ONE CITY FROM SEVERAL EDITORS (review144, 2026-12-25) -----------
        // PSX_BAKE_ROWS = "z0:z1": only the tile rows z0 to z1 (both included, "" = open), in the city's own order, into a folder of
        // its own; tools/tile-parts.py joins the parts to one city. A few things in a tile hang on what was built BEFORE it (24 of 582
        // tiles baked alone on 12-25 had other bytes than in the one long bake: house fronts, corners of a road mesh). So wherever this
        // process has not built the tile before the next one (the start of a part, a bake that goes on after a stop), the
        // PSX_BAKE_WARM rows before it (0 = none, as always) are built first, in order, and thrown away.
        static int WarmRows => int.TryParse(Environment.GetEnvironmentVariable("PSX_BAKE_WARM"), out int w) && w > 0 ? w : 0;

        // (CITY PART 1, 12-30) PSX_BAKE_WARM_NEAR = k, for a list of tiles strewn over the city: only the tiles at most k away that come before one in the
        // city's order are built first and thrown away, each once, and the list is worked in the city's order whatever order it is named in. (Tile 15,59 without
        // 14,59 before it has 825 other road corners than in the one long bake.)
        static int WarmNear => int.TryParse(Environment.GetEnvironmentVariable("PSX_BAKE_WARM_NEAR"), out int w) && w > 0 ? w : 0;

        /// <summary>The rows of PSX_BAKE_ROWS, or null when it is not set. False: set and not understood.</summary>
        static bool RowsOrdered(CityMap map, out List<Vector2Int> rows)
        {
            rows = null;
            string s = Environment.GetEnvironmentVariable("PSX_BAKE_ROWS");
            if (string.IsNullOrEmpty(s)) return true;
            var p = s.Split(':');
            int z0 = int.MinValue, z1 = int.MaxValue;
            if (p.Length != 2 || (p[0].Length > 0 && !int.TryParse(p[0], out z0)) || (p[1].Length > 0 && !int.TryParse(p[1], out z1)) || z1 < z0) return false;
            rows = AllTiles(map).FindAll(t => t.y >= z0 && t.y <= z1);
            return rows.Count > 0;
        }

        /// <summary>The generator's sources: every .cs under these (recursively).</summary>
        public static readonly string[] CodeDirs = { "Assets/PSXRacing/Scripts/City" };
        /// <summary>...and these files outside them that shape a tile.</summary>
        public static readonly string[] CodeFiles = { "Assets/PSXRacing/Scripts/RoadsideRules.cs" };
        /// <summary>The city data a tile is built from (folder, pattern).</summary>
        public static readonly (string dir, string pattern)[] DataFiles =
        {
            ("Assets/PSXRacing/Resources", "charlotte_*.bytes"),
            ("Assets/PSXRacing/Resources/CityCrowns", "*.bytes"),
            // (DRIVES-1221) the survey's lot plan: outside Assets so no player ever packs it (CityMeshes.SurveyLots)
            ("CityPlan", "charlotte_*.bytes"),
        };

        // ---- the fingerprint ----------------------------------------------
        public static string Fingerprint() => Fingerprint(out _, out _);

        /// <summary>SHA-256 over the format, the sources, the data and the
        /// generator switches; <paramref name="code"/> / <paramref name="data"/>
        /// are the two halves' own hashes (the report says which moved).</summary>
        public static string Fingerprint(out string code, out string data)
        {
            var codeFiles = new List<string>();
            foreach (var d in CodeDirs)
            {
                string full = Path.Combine(ProjectDir, d);
                if (Directory.Exists(full)) codeFiles.AddRange(Directory.GetFiles(full, "*.cs", SearchOption.AllDirectories));
            }
            foreach (var f in CodeFiles) { string full = Path.Combine(ProjectDir, f); if (File.Exists(full)) codeFiles.Add(full); }
            var dataFiles = new List<string>();
            foreach (var (d, pat) in DataFiles)
            {
                string full = Path.Combine(ProjectDir, d);
                if (Directory.Exists(full)) dataFiles.AddRange(Directory.GetFiles(full, pat, SearchOption.TopDirectoryOnly));
            }
            code = HashFiles(codeFiles, true);
            data = HashFiles(dataFiles, false);
            using (var sha = SHA256.Create())
            {
                var all = Encoding.UTF8.GetBytes("format " + CityTileCache.Format + "\ncode " + code + "\ndata " + data + "\nkit " + KitHash() +
                                                 "\nsettings " + CityTileCache.Settings() + "\n");
                return Hex(sha.ComputeHash(all));
            }
        }

        /// <summary>The city kit's tree low-reach table (CityKit.treeLowReach,
        /// measured off the tree atlases by the scene build), hashed: the
        /// planting fits every tree near a road by it, so a new atlas plants
        /// differently. "none" without a kit.</summary>
        public static string KitHash()
        {
            var kit = CityKit.Get();
            var t = kit != null ? kit.treeLowReach : null;
            if (t == null) return "none";
            var b = new byte[t.Length * 4];
            Buffer.BlockCopy(t, 0, b, 0, b.Length);
            using (var sha = SHA256.Create()) return Hex(sha.ComputeHash(b));
        }

        static string HashFiles(List<string> files, bool text)
        {
            var rel = new List<(string rel, string full)>();
            foreach (var f in files) rel.Add((Path.GetFullPath(f).Substring(ProjectDir.Length + 1).Replace('\\', '/'), f));
            rel.Sort((a, b) => string.CompareOrdinal(a.rel, b.rel));
            using (var sha = SHA256.Create())
            {
                foreach (var (r, full) in rel)
                {
                    var name = Encoding.UTF8.GetBytes(r + "\n");
                    sha.TransformBlock(name, 0, name.Length, null, 0);
                    var bytes = File.ReadAllBytes(full); long counted = bytes.Length;
                    if (text)
                    {
                        // line endings are a checkout's, not the code's
                        int n = 0;
                        for (int i = 0; i < bytes.Length; i++) if (bytes[i] != (byte)'\r') bytes[n++] = bytes[i];
                        sha.TransformBlock(bytes, 0, n, null, 0); counted = n;
                    }
                    else sha.TransformBlock(bytes, 0, bytes.Length, null, 0);
                    var len = BitConverter.GetBytes(counted);   // (12-30) not the file's own length: that one counts the line endings
                    sha.TransformBlock(len, 0, len.Length, null, 0);
                }
                sha.TransformFinalBlock(new byte[0], 0, 0);
                return Hex(sha.Hash);
            }
        }

        static string Hex(byte[] b)
        {
            var sb = new StringBuilder(b.Length * 2);
            foreach (var x in b) sb.Append(x.ToString("x2"));
            return sb.ToString();
        }

        // ---- the tiles ------------------------------------------------------
        /// <summary>Every tile of the city: the box round every road and
        /// footprint, a tile of margin round it (the ring a car at the edge
        /// streams), in rows.</summary>
        public static List<Vector2Int> AllTiles(CityMap map)
        {
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            foreach (var e in map.edges)
            {
                if (e?.pts == null) continue;
                foreach (var p in e.pts) { x0 = Mathf.Min(x0, p.x); z0 = Mathf.Min(z0, p.y); x1 = Mathf.Max(x1, p.x); z1 = Mathf.Max(z1, p.y); }
            }
            if (map.footprints != null && map.footprints.Length > 0)
            {
                var r = map.footprintBounds;
                x0 = Mathf.Min(x0, r.xMin); z0 = Mathf.Min(z0, r.yMin); x1 = Mathf.Max(x1, r.xMax); z1 = Mathf.Max(z1, r.yMax);
            }
            var list = new List<Vector2Int>();
            if (x0 > x1) return list;
            float T = CityMeshes.TileSize;
            int tx0 = Mathf.FloorToInt(x0 / T) - 1, tz0 = Mathf.FloorToInt(z0 / T) - 1, tx1 = Mathf.FloorToInt(x1 / T) + 1, tz1 = Mathf.FloorToInt(z1 / T) + 1;
            // a radius (PSX_TILECACHE_RADIUS_KM) round uptown, for a partial bake
            float rad = RadiusKm(out float km) ? km * 1000f : float.MaxValue;
            for (int tz = tz0; tz <= tz1; tz++)
                for (int tx = tx0; tx <= tx1; tx++)
                {
                    var c = new Vector2((tx + 0.5f) * T, (tz + 0.5f) * T);
                    if (rad < float.MaxValue && (c - map.uptown).magnitude > rad) continue;
                    list.Add(new Vector2Int(tx, tz));
                }
            return list;
        }

        static bool RadiusKm(out float km) =>
            float.TryParse(Environment.GetEnvironmentVariable("PSX_TILECACHE_RADIUS_KM"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out km);

        /// <summary>What <see cref="AllTiles"/> covers in this process: "all", or
        /// "radius N km" under PSX_TILECACHE_RADIUS_KM (the manifest's cover).</summary>
        public static string Cover() =>
            RadiusKm(out float km) ? "radius " + km.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + " km" : "all";

        /// <summary>The bake in <paramref name="dir"/> is this editor's (same
        /// fingerprint, the same cover, every file of its manifest there).</summary>
        public static bool IsFresh(string dir, out CityTileCache.Manifest m, out string why)
        {
            m = CityTileCache.Manifest.Load(dir);
            if (m == null) { why = "no manifest at " + dir; return false; }
            if (m.format != CityTileCache.Format) { why = "format " + m.format; return false; }
            string fp = Fingerprint(out string code, out string data);
            if (m.fingerprint != fp) { why = $"STALE: baked {Short(m.fingerprint)}, sources+data now {Short(fp)} (code {Short(code)}, data {Short(data)}, kit {Short(KitHash())}, settings {CityTileCache.Settings()})"; return false; }
            // a partial bake (a radius, the gate's list) is fresh only for the same cover:
            // the build of the whole city must not ship a 4 km bake as the city's
            string cover = string.IsNullOrEmpty(m.cover) ? "all" : m.cover;
            if (cover != Cover()) { why = $"PARTIAL: baked {cover}, this bake covers {Cover()}"; return false; }
            foreach (var t in m.tiles)
                if (!File.Exists(CityTileCache.PathOf(dir, t.tx, t.tz))) { why = $"tile {t.tx},{t.tz} missing"; return false; }
            if (!KeptProven(dir, m, out why)) return false;
            why = $"fresh: {m.tiles.Count} tiles, {m.Bytes / 1048576.0:0} MB ({Short(fp)}{(m.by.Count > 0 ? $"; {m.by.Count} of them kept from {m.kept}" : "")})";
            return true;
        }

        /// <summary>(CITY PART 1, 12-30) Tiles of an earlier bake may stand in this one only when the manifest names that bake and the proof lies beside them, written by
        /// tools/city/part/swap_part.py after the ring check: every new tile that touches a kept one is equal to it along their border, and the control tiles
        /// baked anew with the new program and data are the shipped ones byte for byte. First line: "KEPT [bake] IN [this bake] TILES [n]".</summary>
        public static bool KeptProven(string dir, CityTileCache.Manifest m, out string why)
        {
            why = ""; if (m.by.Count == 0) return true;
            int kept = 0; foreach (var kv in m.by) { if (m.fingerprint.StartsWith(kv.Value, StringComparison.Ordinal)) continue; if (kv.Value != m.kept) { why = $"a tile comes from the bake {kv.Value}, the manifest keeps only '{m.kept}'"; return false; } kept++; }
            if (kept == 0) return true;
            string p = Path.Combine(dir, CityTileCache.Manifest.ProofName); string want = $"KEPT {m.kept} IN {Short(m.fingerprint)} TILES {kept}";
            string has = File.Exists(p) ? (File.ReadAllLines(p).Length > 0 ? File.ReadAllLines(p)[0].Trim() : "an empty file") : "no " + CityTileCache.Manifest.ProofName;
            if (has != want) { why = $"{kept} tiles of an earlier bake without their proof: wanted '{want}', found '{has}'"; return false; }
            return true;
        }

        static string Short(string s) => string.IsNullOrEmpty(s) ? "-" : s.Length > 12 ? s.Substring(0, 12) : s;

        /// <summary>Bake when stale (or <paramref name="force"/>): the Win64
        /// build's step. False when the bake failed.</summary>
        public static bool EnsureFresh(string dir, bool force, out string fingerprint, out string report)
        {
            fingerprint = Fingerprint();
            if (!force && IsFresh(dir, out _, out string why)) { report = "city tiles " + why; return true; }
            // (MEDIANS-1222) PSX_TILECACHE_KEEP = the first 12 characters of the standing bake's fingerprint: the person who builds says
            // that nothing changed since that bake shapes a tile (run-time code in Scripts/City only, proven by an identity run), so the
            // player is stamped for that bake instead of making a new one. Any other value, or a bake that is not whole: baked as always.
            string keep = Environment.GetEnvironmentVariable("PSX_TILECACHE_KEEP");
            if (!force && !string.IsNullOrEmpty(keep) && keep.Length >= 12)
            {
                var km = CityTileCache.Manifest.Load(dir);
                bool whole = km != null && km.format == CityTileCache.Format && km.fingerprint.StartsWith(keep, StringComparison.Ordinal) && (string.IsNullOrEmpty(km.cover) ? "all" : km.cover) == Cover();
                if (whole) foreach (var t in km.tiles) if (!File.Exists(CityTileCache.PathOf(dir, t.tx, t.tz))) { whole = false; break; }
                if (whole) { report = $"city tiles KEPT by PSX_TILECACHE_KEEP: {km.tiles.Count} tiles of {Short(km.fingerprint)}, sources + data now {Short(fingerprint)}"; fingerprint = km.fingerprint; return true; }
                Debug.LogWarning($"[CityTileBake] PSX_TILECACHE_KEEP {keep}: the bake in {dir} is {(km == null ? "not there" : Short(km.fingerprint))} or not whole - baked as always");
            }
            bool ok = Bake(dir, null, out report);
            CityTileCache.Reset();
            return ok;
        }

        [MenuItem("PSX Racing/City Tiles/Bake (when stale)")]
        public static void BakeMenu()
        {
            bool ok = EnsureFresh(CityTileCache.DefaultDir(), false, out _, out string report);
            Debug.Log("[CityTileBake] " + (ok ? "" : "FAILED ") + report);
        }

        public static void BakeFromCommandLine()
        {
            string dir = CityTileCache.DefaultDir();
            bool force = false;
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-psxTileDir" && i + 1 < args.Length) dir = args[i + 1];
                if (args[i] == "-psxTileForce") force = true;
            }
            bool ok;
            string report;
            string only = Environment.GetEnvironmentVariable("PSX_TILECACHE_TILES");
            if (!string.IsNullOrEmpty(only))
            {
                var tiles = new List<Vector2Int>();
                foreach (var t in only.Split(';'))
                {
                    var p = t.Split(',');
                    if (p.Length == 2 && int.TryParse(p[0], out int x) && int.TryParse(p[1], out int z)) tiles.Add(new Vector2Int(x, z));
                }
                ok = Bake(dir, tiles, out report);
            }
            else if (!RowsOrdered(CityMap.Get(), out var rows)) { ok = false; report = "PSX_BAKE_ROWS is not z0:z1 or holds no tile: " + Environment.GetEnvironmentVariable("PSX_BAKE_ROWS"); }
            else if (rows != null) ok = Bake(dir, rows, out report);
            else ok = EnsureFresh(dir, force, out _, out report);
            File.WriteAllText(Path.Combine(ProjectDir, "PSXRacing_citytiles.txt"), (ok ? "CITY TILES OK\n" : "CITY TILES FAILED\n") + report + "\n");
            Debug.Log("[CityTileBake] " + report);
            EditorApplication.Exit(ok ? 0 : 1);
        }

        /// <summary>The world a bake builds through (the trims, the lots, the
        /// warm tables), made the way the probes make it.</summary>
        static CityWorld MakeWorld(out GameObject go)
        {
            go = new GameObject("~cityTileBake") { hideFlags = HideFlags.DontSave };
            var world = go.AddComponent<CityWorld>();
            typeof(CityWorld).GetMethod("EnsureInit", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(world, null);
            return world;
        }

        /// <summary>One tile built, stood up and planted as <see cref="Bake"/> does it, and nothing written (see PSX_BAKE_WARM).</summary>
        static void WarmTile(CityWorld world, CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> blds, Vector2Int t, MethodInfo standUp, MethodInfo dropTile, FieldInfo pendField)
        {
            long key = ((long)t.x << 24) ^ (t.y & 0xFFFFFF);
            var tm = CityMeshes.Build(map, trims, blds, t.x, t.y);
            CityTileCache.Encode(tm);
            standUp.Invoke(world, new object[] { key, t.x, t.y, tm, 0.0, 0, 0f });
            if (pendField.GetValue(world) is System.Collections.IDictionary pend && pend.Contains(key))
            {
                for (int g = 0; g < 400 && world.PrepareSigns(key) != 0; g++) { }
                world.PlantTrees(key);
            }
            else CityMeshes.TakeLattice();
            dropTile.Invoke(world, new object[] { key });
        }

        /// <summary>Build and write <paramref name="only"/> (null: every tile
        /// of the city), then the manifest. A partial bake writes a manifest of
        /// just those tiles.</summary>
        public static bool Bake(string dir, IList<Vector2Int> only, out string report)
        {
            var sb = new StringBuilder();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            // the format must know every field the generator returns
            var known = new HashSet<string>(CityTileCache.KnownFields);
            foreach (var f in typeof(CityMeshes.TileMeshes).GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
                if (!known.Contains(f.Name))
                {
                    report = $"TileMeshes.{f.Name} is not in the tile file: add it to CityTileCache (WriteBody, Read, KnownFields) - refusing to bake";
                    return false;
                }
            // ...and every field the planting returns (format 2: the tree frame)
            string unknownTree = CityTileCache.UnknownTreeField();
            if (unknownTree != null)
            {
                report = $"{unknownTree} is not in the tile file's tree frame: carry it (CityTileCache.WriteTrees / ReadTrees) or name it left out (CityTileCache.TreeFields) - refusing to bake";
                return false;
            }
            var map = CityMap.Get();
            if (map == null) { report = "no city data"; return false; }
            GameObject go = null;
            try
            {
                var world = MakeWorld(out go);
                var trims = CityWorld.SharedTrims;
                var blds = CityWorld.SharedBuildings;
                if (!CityHouses.KeepCheck(map, trims, blds, out string keptWhy)) { report = keptWhy + " - refusing to bake"; Debug.LogError("[CityTileBake] " + report); return false; }
                Debug.Log("[CityTileBake] " + keptWhy);
                var tiles = only != null ? new List<Vector2Int>(only) : AllTiles(map);
                string fp = Fingerprint(out string code, out string data);
                Directory.CreateDirectory(dir);
                string drive = Path.GetPathRoot(Path.GetFullPath(dir));
                long free0 = new DriveInfo(drive).AvailableFreeSpace;
                if (free0 < MinFreeBytes) { report = $"{free0 / 1073741824.0:0.0} GB free on {drive}, under the {MinFreeBytes / 1073741824.0:0} GB floor - not baking"; return false; }
                // no manifest while it is being written: an interrupted bake is never fresh
                string man = Path.Combine(dir, CityTileCache.ManifestName);
                if (File.Exists(man)) File.Delete(man);
                var m = new CityTileCache.Manifest
                {
                    format = CityTileCache.Format, fingerprint = fp, settings = CityTileCache.Settings(),
                    note = $"code {Short(code)} data {Short(data)} kit {Short(KitHash())} baked {DateTime.Now:s} unity {Application.unityVersion}",
                    trees = CityTileCache.TreeDensities(),
                    cover = only != null ? "tiles " + tiles.Count : Cover(),
                };
                var keep = new HashSet<string>();
                long bytes = 0, verts = 0, maxBytes = 0, treeBytes = 0, treeCount = 0;
                int treeFrames = 0;
                double buildMs = 0, writeMs = 0, maxBuild = 0, standMs = 0;
                string maxTile = "";
                // THE TREE FRAME (format 2): the planting's result encoded the moment
                // it ends, before its stand-up attaches anything (CityWorld.TreeFrameReady)
                long keyNow = long.MinValue;
                byte[] treeBody = null;
                System.Action<long, CityTrees.TreeTile> grab = (k, tt) =>
                {
                    if (k != keyNow) return;
                    treeBody = CityTileCache.EncodeTrees(tt);
                    treeCount += tt.trees.Count;
                };
                // each tile is built, then STOOD UP and PLANTED as play does it (its
                // signs, poles and trees) before it is written: the lattice it carries
                // then holds every corner its stand-up and its planting read, each
                // worked out in this tile's own build - a baked tile never recomputes
                // one under whatever the builder last built
                var standUp = typeof(CityWorld).GetMethod("StandUp", BindingFlags.NonPublic | BindingFlags.Instance);
                var dropTile = typeof(CityWorld).GetMethod("DropTile", BindingFlags.NonPublic | BindingFlags.Instance);
                var pendField = typeof(CityWorld).GetField("treesPending", BindingFlags.NonPublic | BindingFlags.Instance);
                bool resume = Resuming(fp, out DateTime since);
                int kept = 0;
                // the tiles before each one in the city's order, for the warm-up (review144)
                int warmRows = WarmRows, warmed = 0, builtLast = int.MinValue;
                double warmMs = 0;
                var order = warmRows > 0 ? AllTiles(map) : null;
                var place = new Dictionary<Vector2Int, int>();
                if (order != null) for (int k = 0; k < order.Count; k++) place[order[k]] = k;
                int warmNear = warmRows > 0 || only == null ? 0 : WarmNear;
                var near = new HashSet<Vector2Int>(); var built = new HashSet<Vector2Int>();
                if (warmNear > 0)
                {
                    foreach (var v in AllTiles(map)) near.Add(v);
                    tiles.Sort((a, b) => a.y != b.y ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x));   // (AllTiles' order: row by row)
                }
                bool wasOn = CityTileCache.Enabled;
                CityTileCache.Enabled = false;
                CityWorld.TreeFrameReady += grab;
                CityMeshes.Sb12Reset();   // (SMALL BUILDINGS 12: the lots' own count, checked below)
                try
                {
                for (int i = 0; i < tiles.Count; i++)
                {
                    var t = tiles[i];
                    if (resume && Kept(dir, t, since, out long had))
                    {
                        bytes += had;
                        if (had > maxBytes) maxBytes = had;
                        m.tiles.Add((t.x, t.y, had));
                        keep.Add(CityTileCache.FileName(t.x, t.y));
                        if (++kept % 1000 == 0) Debug.Log($"[CityTileBake] resume: {kept} tiles kept, {clock.Elapsed.TotalSeconds:0} s");
                        continue;
                    }
                    if (order != null && place.TryGetValue(t, out int at))
                    {
                        if (builtLast != at - 1)
                        {
                            var cw = System.Diagnostics.Stopwatch.StartNew();
                            int from = at;
                            while (from > 0 && from - 1 > builtLast && order[from - 1].y >= t.y - warmRows) from--;
                            keyNow = long.MinValue;
                            for (int k = from; k < at; k++) { WarmTile(world, map, trims, blds, order[k], standUp, dropTile, pendField); warmed++; }
                            warmMs += cw.Elapsed.TotalMilliseconds;
                            Debug.Log($"[CityTileBake] warm: {at - from} tiles before {t.x},{t.y} built and thrown away, {cw.Elapsed.TotalSeconds:0} s");
                        }
                        builtLast = at;
                    }
                    if (warmNear > 0)
                    {
                        var cw = System.Diagnostics.Stopwatch.StartNew();
                        keyNow = long.MinValue;
                        for (int dz = -warmNear; dz <= 0; dz++)
                            for (int dx = -warmNear; dx <= warmNear && (dz < 0 || dx < 0); dx++)
                            {
                                var v = new Vector2Int(t.x + dx, t.y + dz);
                                if (near.Contains(v) && built.Add(v)) { WarmTile(world, map, trims, blds, v, standUp, dropTile, pendField); warmed++; }
                            }
                        built.Add(t); warmMs += cw.Elapsed.TotalMilliseconds;
                    }
                    long key = ((long)t.x << 24) ^ (t.y & 0xFFFFFF);
                    keyNow = key; treeBody = null;
                    var c = System.Diagnostics.Stopwatch.StartNew();
                    var tm = CityMeshes.Build(map, trims, blds, t.x, t.y);
                    double b = c.Elapsed.TotalMilliseconds;
                    buildMs += b;
                    if (b > maxBuild) { maxBuild = b; maxTile = t.x + "," + t.y; }
                    c.Restart();
                    foreach (var mesh in new[] { tm.ground, tm.roads, tm.barriers, tm.guardrails, tm.kerbs, tm.lampPosts, tm.banks, tm.water, tm.buildings, tm.buildingCollider, tm.structure, tm.medianPlants })
                        if (mesh != null) verts += mesh.vertexCount;
                    var body = CityTileCache.Encode(tm); var extra = CityTileCache.EncodeExtra(tm);   // the generator's result as it returned it
                    writeMs += c.Elapsed.TotalMilliseconds;
                    c.Restart();
                    standUp.Invoke(world, new object[] { key, t.x, t.y, tm, b, 0, 0f });
                    Dictionary<long, float> lattice;
                    if (pendField.GetValue(world) is System.Collections.IDictionary pend && pend.Contains(key))
                    {
                        lattice = (((CityMeshes.TileMeshes tm, Dictionary<long, float> lattice))pend[key]).lattice;
                        for (int g = 0; g < 400 && world.PrepareSigns(key) != 0; g++) { }
                        world.PlantTrees(key);   // its reads land in the same dictionary
                    }
                    else lattice = CityMeshes.TakeLattice();   // nothing to plant: the build's own
                    standMs += c.Elapsed.TotalMilliseconds;
                    c.Restart();
                    if (treeBody != null) { treeFrames++; treeBytes += treeBody.Length; }
                    long n = CityTileCache.Write(CityTileCache.PathOf(dir, t.x, t.y), t.x, t.y, body, lattice, treeBody, extra);
                    writeMs += c.Elapsed.TotalMilliseconds;
                    dropTile.Invoke(world, new object[] { key });   // its objects and meshes
                    bytes += n;
                    if (n > maxBytes) maxBytes = n;
                    m.tiles.Add((t.x, t.y, n));
                    keep.Add(CityTileCache.FileName(t.x, t.y));
                    // (SMALL BUILDINGS 12: a bake whose lots stay empty is stopped at two fifths of the city, not found out in the game)
                    if (i + 1 == tiles.Count * 2 / 5 && !CityMeshes.Sb12BakeCheck(i + 1 - kept, out string lotsNow)) { report = lotsNow; return false; }
                    if ((i + 1) % 100 == 0)
                    {
                        Debug.Log($"[CityTileBake] {i + 1}/{tiles.Count} tiles, {bytes / 1048576.0:0} MB, {clock.Elapsed.TotalSeconds:0} s");
                        // the guard the brief sets: the bake must fit the disk - what is
                        // still to write must leave 15 GB free on its drive. Projected at
                        // the rate the disk has really lost space per byte written: a
                        // rebake over its own files costs about nothing (each file replaces
                        // one), unless an older player's hard links keep those alive, and
                        // another session's build sharing the drive counts against it too
                        double projected = bytes / (double)(i + 1) * tiles.Count;
                        long free = new DriveInfo(drive).AvailableFreeSpace;
                        double rate = bytes > 0 ? System.Math.Max(0.0, (double)(free0 - free) / bytes) : 1.0;
                        double left = free - rate * (projected - bytes);
                        if (free < MinFreeBytes || (ProjectDisk && left < MinFreeBytes))
                        {
                            report = $"PROJECTED BAKE {projected / 1073741824.0:0.0} GB, the disk losing {rate:0.00} of a byte a byte written, would leave {left / 1073741824.0:0.0} GB free on {drive} ({free / 1073741824.0:0.0} now; the floor is {MinFreeBytes / 1073741824.0:0} GB) - stopped at tile {i + 1}";
                            return false;
                        }
                    }
                }
                }
                finally { CityTileCache.Enabled = wasOn; CityWorld.TreeFrameReady -= grab; }
                bool lotsOk = CityMeshes.Sb12BakeCheck(tiles.Count - kept, out string lotsLine);
                Debug.Log("[CityTileBake] " + lotsLine);
                if (!lotsOk) { report = lotsLine; return false; }   // (no manifest: never fresh)
                // tiles of an older bake that this one does not hold
                int removed = 0;
                if (only == null)
                    foreach (var f in Directory.GetFiles(dir, "t*.bin"))
                        if (!keep.Contains(Path.GetFileName(f))) { File.Delete(f); removed++; }
                foreach (var f in Directory.GetFiles(dir, "*.tmp")) File.Delete(f);
                m.Save(dir);
                CityTileCache.Reset();
                sb.AppendLine($"baked {tiles.Count} tiles into {dir} in {clock.Elapsed.TotalSeconds:0} s: {bytes / 1048576.0:0.0} MB ({bytes / Math.Max(1, tiles.Count) / 1024.0:0} KB a tile, largest {maxBytes / 1024.0:0} KB), {verts / 1e6:0.0} M vertices");
                sb.AppendLine($"  build {buildMs / 1000.0:0} s (avg {buildMs / Math.Max(1, tiles.Count):0} ms, worst {maxBuild:0} ms at {maxTile}), stand-up + planting {standMs / 1000.0:0} s, write {writeMs / 1000.0:0} s; {removed} stale files removed");
                if (kept > 0) sb.AppendLine($"  RESUMED: {kept} tiles kept from the bake that began after {since:s}, {tiles.Count - kept} built now (the vertex, tree and time counts are these)");
                if (warmed > 0) sb.AppendLine($"  WARMED: {warmed} tiles of the {warmRows} rows before built and thrown away, {warmMs / 1000.0:0} s");
                sb.AppendLine("  " + lotsLine);
                sb.AppendLine($"  tree frames {treeFrames} ({treeCount} trees, {treeBytes / 1048576.0:0.0} MB before deflate) planted at {m.trees}");
                sb.AppendLine($"  fingerprint {fp}  (code {Short(code)}, data {Short(data)}, kit {Short(KitHash())}, settings {m.settings})");
                report = sb.ToString().TrimEnd();
                return true;
            }
            catch (Exception e)
            {
                report = "BAKE THREW: " + e;
                return false;
            }
            finally
            {
                if (go != null)
                {
                    var w = go.GetComponent<CityWorld>();
                    if (w != null) w.DropAll();
                    UnityEngine.Object.DestroyImmediate(go);
                }
            }
        }

        // ---- the player's stamp (PSXBuildWin64) ------------------------------
        const string StampAsset = "Assets/PSXRacing/Resources/" + CityTileCache.StampResource + ".txt";

        /// <summary>Resources/citytiles_stamp.txt for ONE BuildPlayer call: the
        /// fingerprint the player will ask its bake for.</summary>
        public static void WriteStamp(string fingerprint)
        {
            File.WriteAllText(Path.Combine(ProjectDir, StampAsset), fingerprint + "\n");
            AssetDatabase.ImportAsset(StampAsset, ImportAssetOptions.ForceSynchronousImport);
        }

        /// <summary>...and gone again after it (a web build never carries one).</summary>
        public static void RemoveStamp()
        {
            if (File.Exists(Path.Combine(ProjectDir, StampAsset))) AssetDatabase.DeleteAsset(StampAsset);
        }

        /// <summary>The bake copied next to a player (its StreamingAssets);
        /// returns the bytes copied.</summary>
        public static long CopyTo(string src, string dst)
        {
            if (Directory.Exists(dst)) Directory.Delete(dst, true);
            Directory.CreateDirectory(dst);
            long n = 0;
            foreach (var f in Directory.GetFiles(src))
            {
                string name = Path.GetFileName(f);
                if (name.EndsWith(".tmp") || name == CityTileCache.Manifest.ProofName) continue;
                string to = Path.Combine(dst, name);
                // a hard link where both are on one volume (the bake is gigabytes:
                // the player's copy then takes no space of its own; a re-bake writes
                // new files, so the player keeps the tiles it was built with)
                bool linked = false;
                try { linked = CreateHardLink(to, f, IntPtr.Zero); } catch (Exception) { }
                if (!linked) File.Copy(f, to);
                n += new FileInfo(f).Length;
            }
            return n;
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        static extern bool CreateHardLink(string lpFileName, string lpExistingFileName, IntPtr lpSecurityAttributes);
    }
}
