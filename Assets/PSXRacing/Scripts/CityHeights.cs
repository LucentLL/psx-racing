using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// CHARLOTTE'S ROAD HEIGHTS, WORKED OUT ONCE (loadheights, 2026-12-24; the owner on PC140: Charlotte "took a very long
    /// time to load (even before loading bar appeared)"). Every load solved the heights of 25,560 roads again - 41 to 48 s
    /// on his PC, 85 s with another program at work beside it - and built the junction trims four times, twice inside
    /// that solve. All of it comes out the same every time.
    ///
    /// So the build works it out once (Editor/CityHeightsBake.cs) and ships what it leaves behind: every field of the
    /// city's classes, of the map and of its roads that the elevation solve, the lot entrances and the junction trims
    /// change - found by comparing all of them before and after, not from a list somebody has to keep - in one file
    /// (<see cref="FileName"/>). A load reads the graph as before, then this file instead of solving.
    ///
    /// THE FILE IS USED ONLY IF it is this build's: its fingerprint is the stamp the build put into the player (the
    /// generator's sources, the city's data and its switches: CityTileBake.Fingerprint), its generator switches are the
    /// running ones, the graph read just now is the one it was made from, and it arrived whole. Anything else: the solve
    /// runs as it always did, and the log says why ([CityHeights]).
    ///
    /// PSX_ROADHEIGHTS=0: never (the old way). =1: in the editor too (from &lt;project&gt;/CityHeights). =check: the old way,
    /// then every field compared with the file's, field by field, into the log. =verify: read from the file, then what
    /// stands in memory compared with what the bake had (equal in every player; check is equal only where the program is
    /// compiled as the bake was: the editor solves in Debug, a player in Release, and the two round differently - 4 of
    /// 444,857 stations, by 0.03 mm at most, 12-24; the baked tiles stand on the editor's). PSX_ROADHEIGHTS_FILE: another file.
    /// (Not a PSX_CITY_ name on purpose: those are the baked tiles' switches.)
    /// </summary>
    public static class CityHeights
    {
        public const int Format = 2;   // 2: the lane paint too (CityMeshes.EnsureMarks)
        const uint Magic = 0x48585350;   // "PSXH"
        public const string FileName = "cityheights.bin", FolderName = "CityHeights";
        /// <summary>Resources: the fingerprint of the file this player shipped with (written for the one BuildPlayer call).</summary>
        public const string StampResource = "cityheights_stamp";

        static readonly string mode = Environment.GetEnvironmentVariable("PSX_ROADHEIGHTS") ?? "";
        public static bool Checking => mode == "check";
        public static bool Verifying => mode == "verify";

        /// <summary>The bake's and the proof's ear: "parsed" (the graph is read, nothing solved), "solved", "lots".</summary>
        public static Action<CityMap, string> Stage;

        /// <summary>The heights came from the file in this process; why not, if not.</summary>
        public static bool FromFile { get; private set; }
        public static string Why { get; private set; } = "the city has not been loaded";
        /// <summary>What the file's last use cost: read and unpacked (beside the graph's own reading), turned into the city (ms).</summary>
        public static double UnpackMs { get; private set; }
        public static double ReadMs { get; private set; }

        // ---- what a loading screen says (SceneGate) ----
        /// <summary>0..1 of the city's load, and its line.</summary>
        public static float Progress { get; private set; }
        public static string Doing { get; private set; } = "";
        public static void Say(float done, string what) { Progress = done; Doing = what; }

        // ---- the file ----
        public sealed class Head
        {
            public string fingerprint = "", settings = "-", made = "", counts = "";
            public ulong input, bodyHash; public int bodyLength;
        }

        static string PathOf()
        {
            string f = Environment.GetEnvironmentVariable("PSX_ROADHEIGHTS_FILE");
            if (!string.IsNullOrEmpty(f)) return f;
            return Application.isEditor ? Path.Combine(Path.GetDirectoryName(Application.dataPath), FolderName, FileName) : Path.Combine(Application.streamingAssetsPath, FileName);
        }

        static Task<(Head head, byte[] body, string bad, double ms)> job;

        /// <summary>Start reading the file on a worker (main thread; the load's first act, so it runs beside the graph's
        /// reading). Nothing to read: <see cref="Why"/> says so.</summary>
        public static void Begin()
        {
            job = null; FromFile = false;
#if ENABLE_IL2CPP || UNITY_WEBGL
            Why = "this player has no heights file";
#else
            if (mode == "0") { Why = "switched off (PSX_ROADHEIGHTS=0)"; return; }
            if (Application.isEditor && mode != "1" && !Checking && !Verifying) { Why = "the editor solves (PSX_ROADHEIGHTS=1: from the file)"; return; }
            if (CityElevation.SolveHook != null || CityElevation.KeepTerrainProfiles || CityElevation.RprfOverride != null) { Why = "a tool is watching the solve"; return; }
            string path = PathOf();
            if (!File.Exists(path)) { Why = "no file at " + path; return; }
            string want;
            if (Application.isEditor) want = CityTileCache.EditorFingerprint != null ? CityTileCache.EditorFingerprint() : null;
            else { var ta = Resources.Load<TextAsset>(StampResource); want = ta != null ? ta.text.Trim() : null; }
            if (string.IsNullOrEmpty(want)) { Why = "this build carries no stamp for it"; return; }
            string settings = CityTileCache.Settings();
            job = Task.Run(() => Open(path, want, settings));
#endif
        }

        static string Short(string s) => string.IsNullOrEmpty(s) ? "-" : s.Length > 12 ? s.Substring(0, 12) : s;

        static (Head, byte[], string, double) Open(string path, string want, string settings)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Head h = null;
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
                {
                    h = ReadHead(fs);
                    if (h.fingerprint != want) return (h, null, $"STALE file (made from {Short(h.fingerprint)}, this build {Short(want)})", 0);
                    if (h.settings != settings) return (h, null, $"made with generator switches '{h.settings}', running with '{settings}'", 0);
                    var body = new byte[h.bodyLength];
                    using (var z = new DeflateStream(fs, CompressionMode.Decompress))
                    {
                        int at = 0;
                        while (at < body.Length) { int n = z.Read(body, at, Math.Min(1 << 20, body.Length - at)); if (n <= 0) break; at += n; }
                        if (at != body.Length) return (h, null, "the file ends early", 0);
                    }
                    if (HashBytes(HashStart, body) != h.bodyHash) return (h, null, "the file is damaged", 0);
                    return (h, body, null, clock.Elapsed.TotalMilliseconds);
                }
            }
            catch (Exception e) { return (h, null, "unreadable: " + e.Message, 0); }
        }

        public static Head ReadHead(Stream s)
        {
            var r = new BinaryReader(s, Encoding.UTF8);
            if (r.ReadUInt32() != Magic) throw new FormatException("not a heights file");
            int f = r.ReadInt32();
            if (f != Format) throw new FormatException("format " + f + ", this build reads " + Format);
            var h = new Head { fingerprint = r.ReadString(), settings = r.ReadString(), made = r.ReadString(), counts = r.ReadString() };
            h.input = r.ReadUInt64(); h.bodyHash = r.ReadUInt64(); h.bodyLength = r.ReadInt32();
            return h;
        }

        public static void WriteFile(string path, Head h, byte[] body)
        {
            h.bodyLength = body.Length; h.bodyHash = HashBytes(HashStart, body);
            using (var fs = File.Create(path))
            {
                var w = new BinaryWriter(fs, Encoding.UTF8);
                w.Write(Magic); w.Write(Format); w.Write(h.fingerprint); w.Write(h.settings); w.Write(h.made); w.Write(h.counts);
                w.Write(h.input); w.Write(h.bodyHash); w.Write(h.bodyLength);
                w.Flush();
                using (var z = new DeflateStream(fs, System.IO.Compression.CompressionLevel.Optimal)) z.Write(body, 0, body.Length);
            }
        }

        const ulong HashStart = 14695981039346656037UL;
        static ulong HashBytes(ulong h, ReadOnlySpan<byte> b)
        {
            unchecked
            {
                var w = MemoryMarshal.Cast<byte, ulong>(b);
                for (int i = 0; i < w.Length; i++) { h = (h ^ w[i]) * 1099511628211UL; h ^= h >> 29; }
                for (int i = w.Length * 8; i < b.Length; i++) { h = (h ^ b[i]) * 1099511628211UL; h ^= h >> 29; }
                return (h ^ (ulong)b.Length) * 1099511628211UL;
            }
        }

        /// <summary>The graph as it stands before the solve: nodes, every road's line, class, lanes, width, flags and measured
        /// profile, the crossings, waters and deck pairs. A file made from another graph is refused by this alone.</summary>
        public static ulong InputHash(CityMap map)
        {
            ulong h = HashStart;
            ulong F(ulong x, float[] a) => a == null ? HashBytes(x, default) : HashBytes(x, MemoryMarshal.AsBytes(new ReadOnlySpan<float>(a)));
            ulong V(ulong x, Vector2[] a) => a == null ? HashBytes(x, default) : HashBytes(x, MemoryMarshal.AsBytes(new ReadOnlySpan<Vector2>(a)));
            h = V(h, map.nodes);
            var n = new int[12];
            foreach (var e in map.edges)
            {
                n[0] = e.a; n[1] = e.b; n[2] = e.cls; n[3] = e.lanes; n[4] = BitConverter.SingleToInt32Bits(e.width); n[5] = BitConverter.SingleToInt32Bits(e.length);
                n[6] = (e.oneway ? 1 : 0) | (e.link ? 2 : 0) | (e.bridge ? 4 : 0) | (e.tunnel ? 8 : 0); n[7] = e.layer; n[8] = e.speedKmh;
                n[9] = map.footprints.Length; n[10] = map.lots != null ? map.lots.Length : -1; n[11] = map.deckPairs != null ? map.deckPairs.Length : -1;
                h = HashBytes(h, MemoryMarshal.AsBytes(new ReadOnlySpan<int>(n)));
                h = V(h, e.pts); h = F(h, e.s); h = F(h, e.mY);
            }
            foreach (var w in map.waters) { h = V(h, w.pts); h = F(h, w.bedASL); }
            return h;
        }

        // ---- the load's part ----
        /// <summary>The solve's place in the load: the file's state put into the map and the city's classes, in steps for a
        /// loading screen. True in <paramref name="ok"/> when it is done; anything amiss leaves the city untouched and the
        /// caller solves.</summary>
        public static IEnumerator Load(CityMap map, bool[] ok, float from, float to)
        {
            ok[0] = false;
            if (job == null) { Debug.Log("[CityHeights] the road heights are worked out now: " + Why); yield break; }
            while (!job.IsCompleted) { job.Wait(15); yield return null; }
            var (head, body, bad, ms) = job.Result;
            job = null;
            if (bad == null)
            {
                _ = CityElevation.HasDem;   // the ground, as the bake had it before its solve
                if (InputHash(map) != head.input) bad = "made from another road graph";
            }
            CityStateFormat.Reader rd = null;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            if (bad == null)
            {
                bool more = true; double shown = clock.Elapsed.TotalMilliseconds;
                while (more && bad == null)
                {
                    try { if (rd == null) rd = new CityStateFormat.Reader(body, map); more = rd.Next(); }
                    catch (Exception e) { bad = "does not fit this program: " + e.Message; }
                    if (clock.Elapsed.TotalMilliseconds - shown < 40) continue;
                    if (rd != null) Say(Mathf.Lerp(from, to, rd.done / (float)Mathf.Max(1, rd.roots)), Doing);
                    yield return null;
                    shown = clock.Elapsed.TotalMilliseconds;
                }
            }
            if (bad != null)
            {
                Why = bad;
                Debug.LogWarning("[CityHeights] THE HEIGHTS FILE IS NOT USED (" + bad + "): the road heights are worked out now");
                yield break;
            }
            if (Checking)
            {
                expected = rd.read; Why = "PSX_ROADHEIGHTS=check";
                Debug.Log("[CityHeights] check: the road heights are worked out the old way, then compared with the file");
                yield break;
            }
            rd.Apply();
            FromFile = true; UnpackMs = ms; ReadMs = clock.Elapsed.TotalMilliseconds;
            Why = "from the file";
            ok[0] = true;
            Debug.Log($"[CityHeights] road heights READ, not worked out: {head.counts}; unpacked in {ms:0} ms beside the graph, put in place in {ReadMs:0} ms ({rd.roots} fields, {rd.Unknown} of them the editor's own; {Short(head.fingerprint)}, made {head.made})");
            if (Verifying) { expected = rd.read; Compare(map); }
        }

        // ---- PSX_ROADHEIGHTS=check, =verify ----
        static List<(CityStateFormat.Root r, ulong hash)> expected;
        /// <summary>The state the file holds against the one worked out here (CityWorld.TrimsFor, once the trims are made).</summary>
        public static void Compare(CityMap map)
        {
            if (expected == null) return;
            var ex = expected; expected = null;
            var w = new CityStateHash(map);
            int same = 0, reports = 0; long values = 0; var differ = new List<string>();
            foreach (var (r, hash) in ex)
            {
                if (CityStateFormat.Reports.Contains(r.Name)) { reports++; continue; }
                if (w.Of(r, out long n) == hash) { same++; values += n; } else differ.Add(r.Name);
            }
            string l = $"[CityHeights] {mode}: {same} of {same + differ.Count} fields equal to the file's bit for bit ({values} values; {reports} reports with clock readings not compared)";
            if (differ.Count == 0) Debug.Log(l + ": EQUAL"); else Debug.LogError(l + ": DIFFERENT: " + string.Join(", ", differ.GetRange(0, Math.Min(40, differ.Count))));
        }
    }
}
