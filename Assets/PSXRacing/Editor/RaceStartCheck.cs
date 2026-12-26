using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using PSXRacing.City;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// HOW LONG A CHARLOTTE RACE STANDS BEHIND ITS LOADING SCREEN (12-24: 25.8 s of his Uptown Loop), headless: the same race
    /// loaded several times in one run, the old start and the new one in turn, on a real bake's tiles. What it can say: the
    /// course's main-thread work (meshes, colliders, stand-ups, trees), the waiting, the three hidden views. What it cannot:
    /// anything of the graphics card (none is there; the trees stay cards), and the editor is slower than the game.
    ///   PSX_PROFILE=PC PSX_RACEFLOW=1 PSX_TILECACHE=1 PSX_TILECACHE_DIR=a bake's folder  PSX_RACESTART_LEGS=old,new,old,new
    ///   (cook / far: only the one switch; old! / new!: with the sun shadows' governor counting the loading screen's frames, as before 12-24)
    ///   (new+twice: as new, but a tile's colliders cooked as before 12-25, up to three times: CityStandUp.CookOnce off)
    ///   (new+room: the far buildings' memory made at the load, CityStandUp.FarRoom; without it: off)
    ///   PSX_RACESTART_FAR=1: after each start the eye goes along the whole course, 128 m at a time, the far buildings filled at
    ///   each stop: how often their buffers grew on the way, and the drawn mesh byte by byte as one number (equal legs = the
    ///   same far city all along the road)
    ///   PSX_RACESTART_FAR=only (with PSX_RACEFLOW=0): only that, as soon as the far city stands: it needs no tiles, and a slow machine
    ///   runs into the screen's own 300 s with them (12-25: the far buildings were not begun at the lift)
    ///   PSX_RACESTART_SLOW=ms added to every frame behind the screen (a slow start's frames: his took 90 ms)
    ///   Unity -batchmode -nographics -projectPath P -executeMethod PSXRacing.EditorTools.RaceStartCheck.Run   (no -quit)
    /// -> PSXRacing_racestart_check.txt
    /// </summary>
    public static class RaceStartCheck
    {
        internal static StringBuilder log; internal static int failures; internal static string venue;
        static EditorBuildSettingsScene[] scenesWere;
        internal static string ReportFile => Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_racestart_check.txt");
        internal static string Env(string k) => Environment.GetEnvironmentVariable(k) ?? "";

        public static void Run()
        {
            log = new StringBuilder(); failures = 0;
            venue = Env("PSX_RACESTART_VENUE"); if (venue.Length == 0) venue = "UptownLoop";
            System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(CityTileBake).TypeHandle);
            CityMeshes.PlayerViewForTools = true; typeof(CityWorld).Assembly.GetType("PSXRacing.CityPlayerLines")?.GetMethod("Off")?.Invoke(null, null);   // (as in the player: it has no patch plan, and two rules ask for it; PC143 has no such class, its rules ask first)
            // the bake is another build's: taken as this one's, for the time it takes to open it. The heights file the same way.
            string dir = Env("PSX_TILECACHE_DIR"), own = CityTileCache.EditorFingerprint != null ? CityTileCache.EditorFingerprint() : null;
            var m = dir.Length > 0 ? CityTileCache.Manifest.Load(dir) : null;
            if (m != null) { CityTileCache.EditorFingerprint = () => m.fingerprint; CityTileCache.Reset(); bool on = CityTileCache.On; log.AppendLine((on ? "tiles: " : "NO TILES: ") + CityTileCache.Why); }
            string heights = Env("PSX_RACESTART_HEIGHTS"); if (heights.Length == 0) heights = own;
            CityTileCache.EditorFingerprint = () => heights;
            // without a card there is no forest: the trees' fitting would wait for one until the screen's own limit (300 s)
            // (and every frame the engine complains of the missing card, a stack trace each: 120 MB of log in one run, and the frames' own time)
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                CityMeshTrees.Enabled = false;
                foreach (LogType t in Enum.GetValues(typeof(LogType))) if (t != LogType.Exception) Application.SetStackTraceLogType(t, StackTraceLogType.None);
            }
            LifeSimManager.UseScratchSave("racestart");
            LifeSimManager.StartNewGame("Start Check", 24, LifeRules.DefaultJobIndex);
            RaceHandoff.ClearAll();
            scenesWere = EditorBuildSettings.scenes;
            var all = new List<EditorBuildSettingsScene>(scenesWere); string race = "Assets/PSXRacing/Scenes/" + venue + ".unity";
            if (!all.Exists(s => s.path == race)) { all.Add(new EditorBuildSettingsScene(race, true)); EditorBuildSettings.scenes = all.ToArray(); }
            EditorSceneManager.OpenScene(all[0].path);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            var go = new GameObject("RaceStartRunner");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<RaceStartRunner>();
        }

        internal static void Finish()
        {
            string s = (failures == 0 ? "OK every start lifted its screen" : "FAIL " + failures) + "\n" + log;
            File.WriteAllText(ReportFile, s);
            Debug.Log("[RACESTART] " + s);
            EditorBuildSettings.scenes = scenesWere;
            EditorApplication.Exit(failures == 0 ? 0 : 1);
        }
    }

    public class RaceStartRunner : MonoBehaviour
    {
        int slow, thrown, rooms; bool over;
        void OnEnable()
        {
            Application.logMessageReceived += Heard;
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) UnityEngine.Rendering.RenderPipelineManager.beginContextRendering += Blind;
        }
        void OnDisable() { Application.logMessageReceived -= Heard; UnityEngine.Rendering.RenderPipelineManager.beginContextRendering -= Blind; }
        static void Blind(UnityEngine.Rendering.ScriptableRenderContext ctx, List<Camera> cams) { foreach (var c in cams) if (c != null) c.cullingMask = 0; }
        void Heard(string what, string stack, LogType type)
        {
            if (what.StartsWith("[RaceFlow]") || what.StartsWith("[CityWorld] course") || what.StartsWith("[CityProxies] CityProxies") || what.StartsWith("SunShadows:") || what.StartsWith("[CityTileCache]"))
                RaceStartCheck.log.AppendLine("    " + what);
            if (what.StartsWith("[CityProxies] CityProxies")) rooms++;
            if (type == LogType.Exception && !(stack ?? "").Contains("UnityEditor.Search") && thrown++ < 5) RaceStartCheck.log.AppendLine("  thrown: " + what + " " + (stack ?? "").Split('\n')[0]);
            // (the check itself threw: its coroutine is dead, nothing would ever end the run)
            if (type == LogType.Exception && (stack ?? "").Contains("RaceStartRunner") && !over) { over = true; RaceStartCheck.failures++; RaceStartCheck.log.AppendLine("  FAIL the check itself threw, over here: " + stack); RaceStartCheck.Finish(); }
        }
        // (without a card no camera draws, so nothing calls the shadows' governor: once a frame from here)
        readonly Action govern = (Action)Delegate.CreateDelegate(typeof(Action), typeof(SunShadows).GetMethod("Govern", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static));
        void LateUpdate()
        {
            if (slow > 0 && RaceFlow.Covering) System.Threading.Thread.Sleep(slow);
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) govern();
        }

        /// <summary>What the picture stands on, in numbers: the same text is the same city round the cars. The tiles, their
        /// renderers' meshes and places, the far buildings' drawn mesh, every fade share, the trees' cards left.</summary>
        static string City(CityWorld w, out string parts, Dictionary<MeshRenderer, string> each = null)
        {
            const System.Reflection.BindingFlags Inst = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, Stat = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
            ulong Mix(ulong h, ulong x) => (h ^ x) * 1099511628211UL;
            ulong F(float x) => (uint)BitConverter.SingleToInt32Bits(x);
            var live = (IDictionary)typeof(CityWorld).GetField("live", Inst).GetValue(w);
            ulong tiles = 0; foreach (var k in live.Keys) tiles += Mix(14695981039346656037UL, (ulong)(long)k);   // (sums: in any order)
            ulong drawn = 0; int renderers = 0;
            foreach (var r in w.GetComponentsInChildren<MeshRenderer>(true))
            {
                var f = r.GetComponent<MeshFilter>(); var m = f != null ? f.sharedMesh : null; var p = r.transform.position; renderers++;
                ulong h = Mix(Mix(Mix(14695981039346656037UL, F(p.x)), F(p.y)), F(p.z)); foreach (char c in r.name) h = Mix(h, c);
                bool seen = r.enabled && r.gameObject.activeInHierarchy;
                drawn += Mix(Mix(h, m != null ? (ulong)m.vertexCount : 0UL), seen ? 1UL : 2UL);
                if (each != null) each[r] = $"{r.transform.parent?.name}/{r.name} at {p.x:0.00} {p.y:0.00} {p.z:0.00}, {(m != null ? m.vertexCount : 0)} corners, {(seen ? "drawn" : "off")}";
            }
            // (the corners' places summed: the same buildings in another order are the same picture)
            ulong far = 0; int verts = 0;
            if (w.Proxies != null && typeof(CityProxies).GetField("front", Inst).GetValue(w.Proxies) is Mesh fm && fm.vertexCount > 0)
                using (var data = Mesh.AcquireReadOnlyMeshData(fm))
                {
                    verts = w.Proxies.ShownVerts; var at = new Unity.Collections.NativeArray<Vector3>(data[0].vertexCount, Unity.Collections.Allocator.Temp); data[0].GetVertices(at);
                    for (int i = 0; i < verts && i < at.Length; i++) far += Mix(Mix(Mix(14695981039346656037UL, F(at[i].x)), F(at[i].y)), F(at[i].z));
                    at.Dispose();
                }
            ulong fades = 14695981039346656037UL; int whole = 0;
            if (typeof(CityTileFade).GetField("px", Stat).GetValue(null) is Color32[] px)
                foreach (var c in px) { fades = Mix(Mix(Mix(Mix(fades, c.r), c.g), c.b), c.a); if (c.r == 255) whole++; }
            parts = $"{live.Count} tiles, {renderers} renderers, {verts} far corners, {whole} tiles whole, {RaceFlow.WorldLoad.Fading} fading, {RaceFlow.WorldLoad.MeshTrees} with cards";
            return $"tiles {tiles:x16} drawn {drawn:x16} far {far:x16} fades {fades:x16}";
        }

        /// <summary>What a car stands on and hits: every tile collider's make, and rays from above and to both sides along the whole
        /// course, each hit's distance and slope to the bit. Colliders cooked another way that are not the same show here.</summary>
        static string Solid(CityWorld w)
        {
            ulong Mix(ulong h, ulong x) => (h ^ x) * 1099511628211UL;
            ulong F(float x) => (uint)BitConverter.SingleToInt32Bits(x);
            ulong made = 0, solid = 0; int n = 0, rays = 0, hits = 0, misses = 0; var mine = new HashSet<Collider>();
            foreach (var c in w.GetComponentsInChildren<MeshCollider>(true))
            {
                n++; mine.Add(c); var m = c.sharedMesh; var p = c.transform.position; ulong h = Mix(Mix(Mix(14695981039346656037UL, F(p.x)), F(p.y)), F(p.z)); foreach (char q in c.name) h = Mix(h, q);
                h = Mix(Mix(Mix(h, (ulong)c.cookingOptions), c.convex ? 1UL : 2UL), c.enabled && c.gameObject.activeInHierarchy ? 1UL : 2UL); if (m != null) { h = Mix(h, (ulong)m.vertexCount); for (int i = 0; i < m.subMeshCount; i++) h = Mix(h, m.GetIndexCount(i)); } else h = Mix(h, 7UL); made += h;
            }
            TrackPath path = null; foreach (var t in UnityEngine.Object.FindObjectsByType<TrackPath>(FindObjectsSortMode.None)) if (path == null || t.Count > path.Count) path = t;
            if (path == null || path.Count < 10) return "NO COURSE to cast rays along";
            void Cast(Vector3 from, Vector3 dir, float len)
            {
                rays++; bool any = false;
                foreach (var h in Physics.RaycastAll(from, dir, len, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (!mine.Contains(h.collider)) continue; any = true; hits++; ulong x = Mix(Mix(Mix(Mix(Mix(14695981039346656037UL, (ulong)rays), F(h.distance)), F(h.normal.x)), F(h.normal.y)), F(h.normal.z)); foreach (char q in h.collider.name) x = Mix(x, q); solid += x;
                }
                if (!any) misses++;
            }
            int step = Mathf.Max(1, path.Count / 3000);
            for (int i = 0; i < path.Count; i += step)
            {
                var p = path.GetPoint(i); var t = path.GetTangent(i); t.y = 0f; t.Normalize(); var side = new Vector3(t.z, 0f, -t.x);
                for (int k = -10; k <= 10; k++) Cast(p + side * (k * 5f) + Vector3.up * 40f, Vector3.down, 90f);
                Cast(p + Vector3.up * 0.6f, side, 80f); Cast(p + Vector3.up * 0.6f, -side, 80f);
            }
            // (roofreadonce) where the towers' red lights stand: each one's place and its move onto the drawn roof, to the bit
            // (what was read off the drawn roofs, not where the lights stand now: that also follows the camera)
            ulong roof = 0; int lights = 0, moved = 0; var bc = w.GetComponentInChildren<CityBeacons>(true);
            var delta = bc != null ? typeof(CityBeacons).GetField("towerDelta", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(bc) as Vector3[][] : null;
            for (int t = 0; delta != null && t < delta.Length; t++) if (delta[t] != null) for (int i = 0; i < delta[t].Length; i++) { var d = delta[t][i]; lights++; if (d != Vector3.zero) moved++; roof += Mix(Mix(Mix(Mix(Mix(14695981039346656037UL, (ulong)t), (ulong)i), F(d.x)), F(d.y)), F(d.z)); }
            RaceStartCheck.log.AppendLine($"  roof lights {roof:x16} ({lights} lights of standing towers read, {moved} moved onto their drawn roof, {(bc != null ? bc.SnapTowers : 0)} towers)");
            return $"solid {solid:x16} made {made:x16} ({n} mesh colliders, {rays} rays, {hits} hits on them, {misses} rays without one)";
        }

        /// <summary>The far buildings along the whole course (PSX_RACESTART_FAR=1): see the class. All in one frame, so that
        /// nobody else moves the eye meanwhile.</summary>
        void FarDrive(CityWorld w)
        {
            const System.Reflection.BindingFlags Inst = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var far = w.Proxies; TrackPath path = null; foreach (var t in UnityEngine.Object.FindObjectsByType<TrackPath>(FindObjectsSortMode.None)) if (path == null || t.Count > path.Count) path = t;
            if (far == null || path == null || path.Count < 10) { RaceStartCheck.failures++; RaceStartCheck.log.AppendLine("  FAIL no far buildings or no course"); return; }
            var front = typeof(CityProxies).GetField("front", Inst);
            var cam = new GameObject("FarDriveEye").AddComponent<Camera>(); cam.enabled = false; cam.farClipPlane = 3000f;
            int before = rooms, atStart = 0, stops = 0, most = 0; ulong sum = 14695981039346656037UL; double worst = 0; Vector3 last = Vector3.one * 1e9f;
            for (int i = 0; i < path.Count; i++)
            {
                var p = path.GetPoint(i); if ((p - last).sqrMagnitude < 128f * 128f) continue; last = p;
                cam.transform.position = p + Vector3.up * 1.6f; var c0 = System.Diagnostics.Stopwatch.StartNew(); far.Refresh(cam); far.FillNow(); worst = Math.Max(worst, c0.Elapsed.TotalMilliseconds); if (stops++ == 0) { atStart = rooms - before; before = rooms; } most = Mathf.Max(most, far.ShownVerts);
                sum = Bytes((Mesh)front.GetValue(far), far.ShownVerts, sum);
            }
            Destroy(cam.gameObject);
            RaceStartCheck.log.AppendLine($"  far city along the course: {stops} stops, bytes {sum:x16}, at most {most} vertices, buffers grown {atStart} times filling the start's view and {rooms - before} times on the way, the longest stop {worst:0} ms; main memory {UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong((Mesh)front.GetValue(far)) / 1048576.0:0.0} MB the drawn one");
        }
        /// <summary>A mesh as it is drawn, as one number: its used vertices' bytes, and every submesh's triangles.</summary>
        static ulong Bytes(Mesh m, int verts, ulong h)
        {
            using (var d = Mesh.AcquireReadOnlyMeshData(m))
            {
                int stride = m.GetVertexBufferStride(0); var v = d[0].GetVertexData<byte>(0).Reinterpret<uint>(1); int n = verts * (stride / 4); for (int i = 0; i < n; i++) h = (h ^ v[i]) * 1099511628211UL;
                var ix = d[0].GetIndexData<uint>();
                for (int s = 0; s < d[0].subMeshCount; s++) { var q = d[0].GetSubMesh(s); h = (h ^ (ulong)q.indexCount) * 1099511628211UL; for (int i = 0; i < q.indexCount; i++) h = (h ^ ix[q.indexStart + i]) * 1099511628211UL; }
            }
            return h;
        }

        // every frame after the lift: which part of the city has another mesh, place or switch than the frame before (null: begin)
        static readonly Dictionary<MeshRenderer, (int v, bool on, Vector3 at)> seenLast = new Dictionary<MeshRenderer, (int, bool, Vector3)>(); static int told;
        static void Watch(CityWorld w, float lift, string leg)
        {
            if (leg == null) { seenLast.Clear(); told = 0; }
            foreach (var r in w.GetComponentsInChildren<MeshRenderer>(true))
            {
                var f = r.GetComponent<MeshFilter>(); var m = f != null ? f.sharedMesh : null; var now = (m != null ? m.vertexCount : 0, r.enabled && r.gameObject.activeInHierarchy, r.transform.position);
                if (seenLast.TryGetValue(r, out var was) && was.Equals(now)) continue; bool had = seenLast.ContainsKey(r); seenLast[r] = now;
                if (leg != null && told++ < 40) RaceStartCheck.log.AppendLine($"    changed {Time.realtimeSinceStartup - lift:0.00} s after the lift: {r.transform.parent?.name}/{r.name}: " + (had ? $"{was.v} corners, {(was.on ? "drawn" : "off")}" : "not there") + $" -> {now.Item1} corners, {(now.Item2 ? "drawn" : "off")}{(had && was.at != now.Item3 ? ", moved" : "")}");
            }
        }

        // ---- WHERE A COVERED FRAME'S TIME GOES: computed by the main thread, or waited for (a disk, a lock, a busier program)
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool GetThreadTimes(IntPtr t, out long made, out long gone, out long kernel, out long user);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr p, out long made, out long gone, out long kernel, out long user);
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct Io { public ulong rn, wn, on, rb, wb, ob; }
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool GetProcessIoCounters(IntPtr p, out Io io);
        struct Now { public double wall, main, all, course, waited; public ulong read; public int gc, left; }
        static readonly System.Reflection.FieldInfo courseMs = typeof(CityWorld).GetField("courseMs", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic),
                                                    courseWaitMs = typeof(CityWorld).GetField("courseWaitMs", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        static readonly System.Diagnostics.Stopwatch wall = System.Diagnostics.Stopwatch.StartNew();
        static Now Read()
        {
            var n = new Now { wall = wall.Elapsed.TotalMilliseconds, gc = GC.CollectionCount(0) }; var w = CityWorld.Active;
            if (GetThreadTimes(GetCurrentThread(), out _, out _, out long k, out long u)) n.main = (k + u) / 1e4;
            if (GetProcessTimes(GetCurrentProcess(), out _, out _, out k, out u)) n.all = (k + u) / 1e4;
            if (GetProcessIoCounters(GetCurrentProcess(), out var io)) n.read = io.rb;
            if (w != null) { n.course = (double)courseMs.GetValue(w); n.waited = (double)courseWaitMs.GetValue(w); n.left = RaceFlow.WorldLoad.CourseLeft(w); }
            return n;
        }
        static string Told(Now a, Now b) => $"{(b.wall - a.wall) / 1000.0:0.00} s: main thread computing {(b.main - a.main) / 1000.0:0.00}, the whole program {(b.all - a.all) / 1000.0:0.00}; " +
            $"in the course's preload {Math.Max(0.0, b.course - a.course) / 1000.0:0.00} (of it waiting for the workers {Math.Max(0.0, b.waited - a.waited) / 1000.0:0.00}), course tiles to go {a.left} -> {b.left}; read {(b.read - a.read) / 1e6:0} MB, {b.gc - a.gc} collections";

        IEnumerator Start()
        {
            for (int i = 0; i < 20; i++) yield return null;
            int.TryParse(RaceStartCheck.Env("PSX_RACESTART_SLOW"), out slow);
            string legs = RaceStartCheck.Env("PSX_RACESTART_LEGS"); if (legs.Length == 0) legs = "old,new,old,new";
            string car = CarCatalog.All[0].id; int track = -1;
            for (int i = 0; i < TrackCatalog.Count; i++) if (TrackCatalog.All[i].id == RaceStartCheck.venue) track = i;
            int n = 0;
            foreach (string leg in legs.Split(','))
            {
                string which = leg.Trim().TrimEnd('!'); bool room = which.EndsWith("+room"); if (room) which = which.Substring(0, which.Length - 5); bool read = !which.EndsWith("+reread"); if (!read) which = which.Substring(0, which.Length - 7); bool once = !which.EndsWith("+twice"); if (!once) which = which.Substring(0, which.Length - 6); bool cook = which == "new" || which == "cook", ends = which == "new" || which == "far";
                SunShadows.GovernorCountsCovered = leg.Trim().EndsWith("!");
                RaceStart.CookOnWorkers = cook; RaceStart.FinishFar = ends;
                // (through their LAB rows too: a row writes its own choice at every load. 12-24: two starts called new ran as old ones)
                LabSwitches.Set(LabSwitches.Find("racestartcook"), cook, false); LabSwitches.Set(LabSwitches.Find("racestartfar"), ends, false);
                CityStandUp.CookOnce = once; LabSwitches.Set(LabSwitches.Find("cookonce"), once, false); CityStandUp.ReadOnce = read; LabSwitches.Set(LabSwitches.Find("roofreadonce"), read, false); CityStandUp.FarRoom = room; LabSwitches.Set(LabSwitches.Find("farroom"), room, false); rooms = 0;   // (perf3-1225: +twice, a tile's colliders cooked as before)
                RaceStartCheck.log.AppendLine($"== {++n} {leg} (colliders on the workers {(cook ? "on" : "off")}, far buildings in full {(ends ? "on" : "off")}, colliders cooked once {(once ? "on" : "off")}, roofs read once {(read ? "on" : "off")}, far room {(room ? "on" : "off")}, {slow} ms added to a frame)");
                if (!CityFrontEnd.FillRace(track, car, 14, 0, out int s) || !TrackCatalog.TryLoadScene(s, "race start check")) { RaceStartCheck.failures++; RaceStartCheck.log.AppendLine("  FAIL the race did not open"); break; }
                if (RaceStartCheck.Env("PSX_RACESTART_FAR") == "only")
                {
                    float since = Time.realtimeSinceStartup; bool stands = false;
                    while (!stands && Time.realtimeSinceStartup - since < 600f)
                    {
                        yield return null; if (CityWorld.Active == null || CityWorld.Active.Proxies == null) continue;
                        foreach (var t in UnityEngine.Object.FindObjectsByType<TrackPath>(FindObjectsSortMode.None)) if (t.Count > 9) stands = true;
                    }
                    if (!stands) { RaceStartCheck.failures++; RaceStartCheck.log.AppendLine("  FAIL no far city and road in 600 s"); break; }
                    if (CityStandUp.FarRoom != room) { RaceStartCheck.failures++; RaceStartCheck.log.AppendLine("  FAIL this start did not run as " + leg); }
                    RaceStartCheck.log.AppendLine($"  the far city stood {Time.realtimeSinceStartup - since:0.0} s after the order, {rooms} buffers made at the load");
                    FarDrive(CityWorld.Active);
                    File.WriteAllText(RaceStartCheck.ReportFile, "NOT FINISHED, " + n + " starts so far\n" + RaceStartCheck.log);
                    RaceHandoff.ClearAll(); SceneManager.LoadScene(0); for (int i = 0; i < 30; i++) yield return null;
                    continue;
                }
                float t0 = Time.realtimeSinceStartup, up = -1f, lift = -1f, worst = 0f; int frames = 0; Now begun = default, before = default;
                while (Time.realtimeSinceStartup - t0 < 420f)
                {
                    yield return null;
                    if (up < 0f) { if (RaceFlow.Covering) { up = Time.realtimeSinceStartup; begun = before = Read(); } continue; }
                    var here = Read();
                    if (here.wall - before.wall > 400.0) RaceStartCheck.log.AppendLine($"    long frame {(before.wall - begun.wall) / 1000.0:0.0} s after the screen, " + Told(before, here));
                    before = here;
                    if (RaceFlow.Covering) { frames++; worst = Mathf.Max(worst, Time.unscaledDeltaTime); continue; }
                    RaceStartCheck.log.AppendLine("    all frames behind the screen, " + Told(begun, here));
                    lift = Time.realtimeSinceStartup; break;
                }
                if (lift < 0f) { RaceStartCheck.failures++; RaceStartCheck.log.AppendLine($"  FAIL no lift in 420 s (screen up: {(up >= 0f ? "yes" : "no")})"); break; }
                var w = CityWorld.Active;
                if (RaceStart.CookOnWorkers != cook || RaceStart.FinishFar != ends || CityStandUp.CookOnce != once || CityStandUp.ReadOnce != read || CityStandUp.FarRoom != room) { RaceStartCheck.failures++; RaceStartCheck.log.AppendLine($"  FAIL this start did not run as {leg}: colliders on the workers {RaceStart.CookOnWorkers}, far buildings in full {RaceStart.FinishFar}"); }
                RaceStartCheck.log.AppendLine($"  {leg}: the race's screen stood {lift - up:0.0} s, {frames} frames, the longest {worst * 1000f:0} ms; {w.LiveColliders} colliders, {CityWorld.BakedStood} tiles from the bake so far, {CityWorld.BakedFailed} failed; " +
                                              $"{(w.Proxies != null ? w.Proxies.Summary : "no far buildings")}; fades on {CityTileFade.On}; sun shadows level {SunShadows.Level} at the lift, strength {SunShadows.Strength:0.00}");
                var first = new Dictionary<MeshRenderer, string>(); var then = new Dictionary<MeshRenderer, string>();
                RaceStartCheck.log.AppendLine("  at the lift: " + City(w, out string at, first) + " (" + at + ")");
                // what arrives now arrives before his eyes: after 3 s, and until nothing has come for 5 s
                Watch(w, lift, null); for (float t = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t < 3f;) { yield return null; Watch(w, lift, leg); }
                var mid = new Dictionary<MeshRenderer, string>(); RaceStartCheck.log.AppendLine("  3 s later:   " + City(w, out at, mid) + " (" + at + ")");
                float from = lift, still = Time.realtimeSinceStartup; string last = "";
                while (Time.realtimeSinceStartup - still < 5f && Time.realtimeSinceStartup - from < 60f)
                {
                    string now3 = (w.Proxies != null ? w.Proxies.ShownVerts + " " + w.Proxies.BuiltChunks : "") + " " + RaceFlow.WorldLoad.Fading;
                    if (now3 != last) { last = now3; still = Time.realtimeSinceStartup; } Watch(w, lift, leg);
                    yield return null;
                }
                RaceStartCheck.log.AppendLine($"  at rest {still - from:0.0} s after the lift: " + City(w, out at, then) + " (" + at + ")");
                RaceStartCheck.log.AppendLine("  " + Solid(w));
                if (RaceStartCheck.Env("PSX_RACESTART_FAR") == "1") FarDrive(w);
                int other = 0;
                foreach (var kv in then) if (!first.TryGetValue(kv.Key, out string was) || was != kv.Value) { if (other++ < 6) RaceStartCheck.log.AppendLine("    not as at the lift: " + kv.Value + "   <- " + (was ?? "not there")); }
                foreach (var kv in first) if (!then.ContainsKey(kv.Key)) { if (other++ < 6) RaceStartCheck.log.AppendLine("    gone since the lift: " + kv.Value); }
                RaceStartCheck.log.AppendLine("    " + other + " of " + then.Count + " renderers not as at the lift");
                int midway = 0; foreach (var kv in then) if (!mid.TryGetValue(kv.Key, out string was) || was != kv.Value) { if (midway++ < 6) RaceStartCheck.log.AppendLine("    not as 3 s after the lift: " + kv.Value + "   <- " + (was ?? "not there")); }
                foreach (var kv in mid) if (!then.ContainsKey(kv.Key)) { if (midway++ < 6) RaceStartCheck.log.AppendLine("    gone since 3 s after the lift: " + kv.Value); }
                RaceStartCheck.log.AppendLine("    " + midway + " of " + then.Count + " renderers not as 3 s after the lift");
                Debug.Log("[RACESTART] " + leg + " done");
                File.WriteAllText(RaceStartCheck.ReportFile, "NOT FINISHED, " + n + " starts so far\n" + RaceStartCheck.log);
                RaceHandoff.ClearAll(); SceneManager.LoadScene(0);
                for (int i = 0; i < 30; i++) yield return null;
            }
            if (thrown > 0) RaceStartCheck.failures++;
            RaceStartCheck.Finish();
        }
    }
}
