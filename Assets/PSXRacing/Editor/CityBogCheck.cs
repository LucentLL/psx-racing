using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// CHARLOTTE'S BOGS, OLD AND NEW IN ONE RUN, WITHOUT A GRAPHICS CARD (perf3-1225, 12-25).
    ///  1. THE MAP: its road mesh at several hundred poses along the Uptown Loop, made as shipped and from a worker's lists:
    ///     the same corners, colours and triangles to the bit, and what each costs the main thread.
    ///  2. THE DRIVE: PerfTour's own drive (PSX_PERFTOUR, with &amp;legs=old=...|new=...), every leg in one load of the city.
    ///     Its _frames.csv hold the main thread's work of every frame; what the card does is not in them.
    ///     And, at the start and the end of each leg: every tile that came in during it against the same tile of an earlier leg,
    ///     mesh by mesh and collider by collider (small steps against whole), and how near to the car the tiles came in.
    ///  3. Between the legs: the far buildings' drawn mesh against the chunks it was made of, corner by corner (OFF only: a
    ///     mesh sent in parts keeps nothing in main memory, and without a card nothing is sent in parts).
    ///  Beside it, PSX_BOG_STAGES=id,id: how long those stages' collider meshes take to cook.
    ///   PSX_PROFILE=PC PSX_TILECACHE=1 PSX_TILECACHE_DIR=a bake's folder PSX_PERFTOUR=... PSX_PERFOUT=...
    ///   Unity -batchmode -nographics -projectPath P -executeMethod PSXRacing.EditorTools.CityBogCheck.Run   (no -quit)
    /// -> PSXRacing_bog_check.txt, and PerfTour's files
    /// </summary>
    public static class CityBogCheck
    {
        const BindingFlags Inst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        internal static readonly StringBuilder log = new StringBuilder();
        internal static string ReportFile => Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_bog_check.txt");
        internal static void Say(string s) { log.AppendLine(s); Debug.Log("[BOGS] " + s); File.WriteAllText(ReportFile, log.ToString()); }

        public static void Run()
        {
            Say($"{DateTime.Now:HH:mm:ss} {SystemInfo.graphicsDeviceType}, {SystemInfo.processorCount} processors");
            try { Map(); } catch (Exception e) { Say("FAIL the map's check stopped: " + e); }
            try { Stages(); } catch (Exception e) { Say("FAIL the stages' colliders stopped: " + e); }
            // the bake is another build's: taken as this one's, for the time it takes to open it (as RaceStartCheck does)
            System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(CityTileBake).TypeHandle);
            CityMeshes.PlayerViewForTools = true; typeof(CityWorld).Assembly.GetType("PSXRacing.CityPlayerLines")?.GetMethod("Off")?.Invoke(null, null);   // (as in the player: it has no patch plan, and two rules ask for it; PC143 has no such class, its rules ask first)
            string dir = RaceStartCheck.Env("PSX_TILECACHE_DIR"), own = CityTileCache.EditorFingerprint != null ? CityTileCache.EditorFingerprint() : null;
            var m = dir.Length > 0 ? CityTileCache.Manifest.Load(dir) : null;
            if (m != null) { CityTileCache.EditorFingerprint = () => m.fingerprint; CityTileCache.Reset(); bool on = CityTileCache.On; Say((on ? "tiles: " : "FAIL no tiles: ") + CityTileCache.Why); }
            string heights = RaceStartCheck.Env("PSX_RACESTART_HEIGHTS"); if (heights.Length == 0) heights = own; CityTileCache.EditorFingerprint = () => heights;
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                CityMeshTrees.Enabled = false;
                foreach (LogType t in Enum.GetValues(typeof(LogType))) if (t != LogType.Exception) Application.SetStackTraceLogType(t, StackTraceLogType.None);
                UnityEngine.Rendering.RenderPipelineManager.beginContextRendering += (ctx, cams) => { foreach (var c in cams) if (c != null) c.cullingMask = 0; };
            }
            if (RaceStartCheck.Env("PSX_PERFTOUR").Length == 0) { Say("no drive asked for"); EditorApplication.Exit(0); return; }
            EditorApplication.playModeStateChanged += s =>
            {
                if (s != PlayModeStateChange.EnteredPlayMode) return;
                var go = new GameObject("CityBogRunner"); UnityEngine.Object.DontDestroyOnLoad(go); go.AddComponent<CityBogRunner>();
            };
            PerfTourEditor.Run();
        }

        // ---- 1. the map ----
        static void Map()
        {
            var map = CityMap.Get(); var route = PerfTour.RouteFor(map, "uptown");
            var pgo = new GameObject("BogPath"); var path = pgo.AddComponent<TrackPath>(); CityMode.BuildPath(map, route, path);
            var hud = new GameObject("BogHud", typeof(RectTransform), typeof(Canvas)); var car = new GameObject("BogCar").transform;
            var mm = HudMinimap.Create(hud.transform, Vector2.zero, Vector2.zero, 144f, car, map, null, null, false);
            object Get(string n) => typeof(HudMinimap).GetField(n, Inst).GetValue(mm);
            void Set(string n, object v) => typeof(HudMinimap).GetField(n, Inst).SetValue(mm, v);
            MethodInfo M(string n, params Type[] a) => a.Length > 0 ? typeof(HudMinimap).GetMethod(n, Inst, null, a, null) : typeof(HudMinimap).GetMethod(n, Inst);
            var jobType = typeof(HudMinimap).GetNestedType("StreetJob", BindingFlags.NonPublic); var job = Activator.CreateInstance(jobType);
            var build = (Action)Delegate.CreateDelegate(typeof(Action), job, jobType.GetMethod("Build", Inst)); var pose = jobType.GetField("pose"); jobType.GetField("streets").SetValue(job, map); Set("street", job);
            var populate = (Action<VertexHelper>)Delegate.CreateDelegate(typeof(Action<VertexHelper>), mm, M("OnPopulateMesh", typeof(VertexHelper)));
            var capture = (Action)Delegate.CreateDelegate(typeof(Action), mm, M("CapturePose")); var live = M("LivePose");
            var a = new Mesh(); var b = new Mesh(); var va = new VertexHelper(); var vb = new VertexHelper(); var w = new System.Diagnostics.Stopwatch();
            var tOld = new List<double>(); var tMade = new List<double>(); var tPut = new List<double>(); var tFill = new List<double>(); int poses = 0, differ = 0, most = 0; long corners = 0;
            var rnd = new System.Random(5);
            for (int warm = 0; warm < 2; warm++)
                for (int i = 0; i < path.Count; i += warm == 0 ? 400 : 10)
                {
                    car.SetPositionAndRotation(path.GetPoint(i), Quaternion.LookRotation(path.GetTangent(i)) * Quaternion.Euler(0f, (float)rnd.NextDouble() * 50f - 25f, 0f));
                    mm.PreviewNow();
                    // (the zoom of a random speed: PreviewNow takes that of a parked car)
                    Set("lScale", (float)Get("half") / Mathf.Lerp(HudMinimap.RangeMinM, HudMinimap.RangeMaxM, (float)rnd.NextDouble())); capture();
                    double Ms(Action q) { w.Restart(); q(); return w.Elapsed.TotalMilliseconds; }
                    Set("streetsReady", false);
                    double o = Ms(() => populate(va)), f = Ms(() => va.FillMesh(a));
                    pose.SetValue(job, live.Invoke(mm, null)); double made = Ms(build);
                    Set("streetsReady", true); double put = Ms(() => populate(vb)); vb.FillMesh(b);
                    if (warm == 0) continue;
                    poses++; corners += a.vertexCount; most = Mathf.Max(most, a.vertexCount); tOld.Add(o); tMade.Add(made); tPut.Add(put); tFill.Add(f);
                    if (!a.vertices.SequenceEqual(b.vertices) || !a.colors32.SequenceEqual(b.colors32) || !a.uv.SequenceEqual(b.uv) || !a.triangles.SequenceEqual(b.triangles)) differ++;
                }
            string Q(List<double> v) { v.Sort(); return v[v.Count / 2].ToString("0.00", CultureInfo.InvariantCulture) + " (99 %: " + v[(int)(.99 * (v.Count - 1))].ToString("0.00", CultureInfo.InvariantCulture) + ")"; }
            Say($"{(differ == 0 && poses > 100 ? "OK" : "FAIL")} the map at {poses} poses, {corners / Mathf.Max(1, poses)} corners each, {most} at most: {differ} differ between the main thread's and the worker's");
            Say($"  ms, median: main thread as shipped {Q(tOld)}; on the worker {Q(tMade)}; what stays on the main thread {Q(tPut)}; the canvas' own copy, both ways {Q(tFill)}");
            foreach (var g in new[] { pgo, hud, car.gameObject }) UnityEngine.Object.DestroyImmediate(g);
        }

        // ---- what "Prebake Collision Meshes" would save: a stage's collider meshes cooked once each, as its load does ----
        static void Stages()
        {
            foreach (string id in RaceStartCheck.Env("PSX_BOG_STAGES").Split(',').Where(x => x.Length > 0))
            {
                EditorSceneManager.OpenScene("Assets/PSXRacing/Scenes/" + id + ".unity");
                var seen = new HashSet<(Mesh, bool, MeshColliderCookingOptions)>(); double ms = 0, worst = 0, bare = 0; long tris = 0; int colliders = 0; var w = new System.Diagnostics.Stopwatch();
                foreach (var c in UnityEngine.Object.FindObjectsByType<MeshCollider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    colliders++; if (c.sharedMesh == null || !seen.Add((c.sharedMesh, c.convex, c.cookingOptions))) continue;
                    var copy = UnityEngine.Object.Instantiate(c.sharedMesh); w.Restart(); Physics.BakeMesh(copy.GetEntityId(), c.convex, c.cookingOptions); double one = w.Elapsed.TotalMilliseconds;   // (a copy: nobody has cooked it)
                    ms += one; worst = Math.Max(worst, one); for (int k = 0; k < copy.subMeshCount; k++) tris += copy.GetIndexCount(k) / 3; UnityEngine.Object.DestroyImmediate(copy);
                    copy = UnityEngine.Object.Instantiate(c.sharedMesh); w.Restart(); Physics.BakeMesh(copy.GetEntityId(), c.convex, c.cookingOptions & ~MeshColliderCookingOptions.CookForFasterSimulation); bare += w.Elapsed.TotalMilliseconds; UnityEngine.Object.DestroyImmediate(copy);
                }
                Say($"stage {id}: {colliders} mesh colliders of {seen.Count} meshes, {tris} triangles: cooked in {ms:0} ms (the longest {worst:0.0}); without 'cook for faster simulation' {bare:0} ms");
            }
        }

        // ---- 3. the far buildings' mesh against its chunks ----
        internal static string Far(CityProxies p)
        {
            object Get(string n) => typeof(CityProxies).GetField(n, Inst).GetValue(p);
            var front = (Mesh)Get("front"); var shown = (HashSet<long>)Get("shown"); var built = (IDictionary)Get("built"); var mats = typeof(CityProxies).GetMethod("Mats", Inst);
            if (front == null || p.ShownVerts == 0) return "no far mesh"; if (CityFarMesh.Streamed(front)) return "sent in parts, nothing in main memory";
            var keys = shown.ToList(); keys.Sort(); if (keys.Any(k => !built.Contains(k))) return "chunks forgotten, not compared";
            var ct = built[keys[0]].GetType(); var fv = ct.GetField("v"); var ft = ct.GetField("t"); int slots = (int)CityMeshes.Slot.COUNT;
            using (var data = Mesh.AcquireReadOnlyMeshData(front))
            {
                var v = data[0].GetVertexData<CityMeshes.ProxyVert>(); var ix = data[0].GetIndexData<int>(); int at = 0, sub = 0, bad = 0, tris = 0; var bases = new List<int>();
                foreach (var k in keys) { var c = (CityMeshes.ProxyVert[])fv.GetValue(built[k]); bases.Add(at); if (!System.Runtime.InteropServices.MemoryMarshal.AsBytes(new ReadOnlySpan<CityMeshes.ProxyVert>(c)).SequenceEqual(System.Runtime.InteropServices.MemoryMarshal.AsBytes(v.GetSubArray(at, c.Length).AsReadOnlySpan()))) bad++; at += c.Length; }
                for (int s = 0; s < slots; s++)
                {
                    int n = 0; foreach (var k in keys) { var t = ((int[][])ft.GetValue(built[k]))[s]; if (t != null) n += t.Length; }
                    if (n == 0 || mats.Invoke(p, new object[] { s }) == null) continue;
                    var d = front.GetSubMesh(sub++); if (d.indexCount != n) { bad++; continue; }
                    int o = d.indexStart; for (int c = 0; c < keys.Count; c++) { var t = ((int[][])ft.GetValue(built[keys[c]]))[s]; if (t == null) continue; foreach (int i in t) if (ix[o++] != i + bases[c]) bad++; }
                    tris += n / 3;
                }
                for (; sub < front.subMeshCount; sub++) if (front.GetSubMesh(sub).indexCount != 0) bad++;
                return $"{(bad == 0 && at == p.ShownVerts && tris == p.ShownTris ? "OK" : "FAIL " + bad)} {keys.Count} chunks, {at} corners, {tris} triangles, largest chunk {keys.Max(k => ((CityMeshes.ProxyVert[])fv.GetValue(built[k])).Length)}";
            }
        }
    }

    public class CityBogRunner : MonoBehaviour
    {
        // ---- 4. a tile made in small steps is the same tile, and stands no nearer to the car ----
        const BindingFlags Inst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly Dictionary<long, (string leg, bool steps, Dictionary<string, ulong> parts)> seen = new Dictionary<long, (string, bool, Dictionary<string, ulong>)>();
        static readonly Dictionary<Mesh, ulong> known = new Dictionary<Mesh, ulong>();
        string leg = "?"; readonly List<float> dist = new List<float>(); readonly HashSet<long> stoodThisLeg = new HashSet<long>();
        static ulong Hash(Mesh m)
        {
            if (m == null) return 0; if (known.TryGetValue(m, out ulong h)) return h; h = 14695981039346656037UL;
            using (var data = Mesh.AcquireReadOnlyMeshData(m))
            {
                var d = data[0]; void Mix(ReadOnlySpan<byte> b) { var u = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, ulong>(b); foreach (ulong x in u) h = (h ^ x) * 1099511628211UL; for (int i = u.Length * 8; i < b.Length; i++) h = (h ^ b[i]) * 1099511628211UL; }
                for (int s = 0; s < d.vertexBufferCount; s++) Mix(d.GetVertexData<byte>(s).AsReadOnlySpan());
                Mix(d.GetIndexData<byte>().AsReadOnlySpan()); h = (h ^ (ulong)d.subMeshCount) * 1099511628211UL;
                for (int s = 0; s < d.subMeshCount; s++) { var q = d.GetSubMesh(s); h = (h ^ (ulong)q.indexStart) * 1099511628211UL; h = (h ^ (ulong)q.indexCount) * 1099511628211UL; }
            }
            var c = m.bounds; h = (h ^ (ulong)c.GetHashCode()) * 1099511628211UL; return known[m] = h;
        }
        void Tiles(string when)
        {
            var w = CityWorld.Active; if (w == null) return; known.Clear();
            var live = (IDictionary)typeof(CityWorld).GetField("live", Inst).GetValue(w); int same = 0, first = 0, differ = 0, inSteps = 0; var names = new List<string>(); var t0 = System.Diagnostics.Stopwatch.StartNew();
            foreach (DictionaryEntry kv in live)
            {
                long k = (long)kv.Key; if (!stoodThisLeg.Contains(k)) continue;   // (a tile that stood before this leg was made by the leg before)
                var go = (GameObject)kv.Value.GetType().GetField("go").GetValue(kv.Value); if (go == null) continue; var parts = new Dictionary<string, ulong>();
                foreach (var f in go.GetComponentsInChildren<MeshFilter>(true)) { string n = "drawn " + f.name; parts.TryGetValue(n, out ulong h); parts[n] = h + Hash(f.sharedMesh) * 31 + (ulong)f.transform.position.GetHashCode(); }
                foreach (var c in go.GetComponentsInChildren<MeshCollider>(true)) { string n = "solid " + c.name; parts.TryGetValue(n, out ulong h); parts[n] = h + Hash(c.sharedMesh) * 31 + (ulong)c.gameObject.layer + (c.enabled ? 7UL : 0UL) + (ulong)c.cookingOptions; }
                if (!seen.TryGetValue(k, out var was)) { seen[k] = (leg, CityStandUp.SmallSteps, parts); first++; continue; }
                var bad = parts.Keys.Union(was.parts.Keys).Where(n => !parts.TryGetValue(n, out ulong a) || !was.parts.TryGetValue(n, out ulong b) || a != b).ToList();
                if (was.steps != CityStandUp.SmallSteps) inSteps++;
                if (bad.Count == 0) same++; else { differ++; if (names.Count < 6) names.Add($"{(int)(k >> 24)}:{(int)((k << 40) >> 40)} ({was.leg}) {string.Join(", ", bad.Take(4))}"); }
            }
            CityBogCheck.Say($"  tiles {when} of {leg}: {first} new, {same} the same as an earlier leg's, {differ} differ ({inSteps} compared between whole and small steps), {t0.ElapsedMilliseconds} ms{(names.Count > 0 ? "; " + string.Join(" | ", names) : "")}");
        }
        void Stood(CityWorld.TileTiming t)
        {
            var mode = CityMode.Instance; if (t.treeFrame || mode == null || mode.player == null) return;
            stoodThisLeg.Add(((long)t.tx << 24) ^ (t.tz & 0xFFFFFF)); if (PerfClock.FrameDone == null) return;
            var p = mode.player.transform.position; float s = CityMeshes.TileSize, dx = Mathf.Max(t.tx * s - p.x, p.x - (t.tx + 1) * s, 0f), dz = Mathf.Max(t.tz * s - p.z, p.z - (t.tz + 1) * s, 0f); dist.Add(Mathf.Sqrt(dx * dx + dz * dz));
        }

        int thrown, looked = -1, checks; float next;
        void OnEnable() { Application.logMessageReceived += Heard; CityWorld.TileBuilt += Stood; }
        void OnDisable() { Application.logMessageReceived -= Heard; CityWorld.TileBuilt -= Stood; }
        void Heard(string what, string stack, LogType type)
        {
            if (what.StartsWith("[PerfTour]") || what.StartsWith("[CityProxies]") || what.StartsWith("[CityTileCache]") || what.StartsWith("[HudMinimap]")) CityBogCheck.Say("    " + what.Split('\n')[0]);
            if (what.StartsWith("[PerfTour] LEG ")) { leg = what.Substring(15); stoodThisLeg.Clear(); dist.Clear(); }
            if (what.StartsWith("[PerfTour] DRIVE ")) Tiles("at the start");
            if (what.StartsWith("[PerfTour] ROUTE "))
            {
                Tiles("at the end"); dist.Sort();
                if (dist.Count > 0) CityBogCheck.Say($"  tiles that came in while driving, {leg}: {dist.Count}, nearest edge from the car at that moment: least {dist[0]:0} m, median {dist[dist.Count / 2]:0} m, under 200 m {dist.Count(x => x < 200f)}");
            }
            if (type == LogType.Exception && thrown++ < 6) CityBogCheck.Say("  thrown: " + what + " " + (stack ?? "").Split('\n')[0]);
        }
        void Update()
        {
            // (never while the drive is timed)
            if (PerfClock.FrameDone != null || Time.unscaledTime < next || checks >= 8) return;
            var w = CityWorld.Active; if (w == null || w.Proxies == null || w.Proxies.Rebuilds == looked || w.Proxies.Rebuilds == 0) return;
            looked = w.Proxies.Rebuilds; next = Time.unscaledTime + 2f; checks++;
            CityBogCheck.Say("  far mesh " + looked + ": " + CityBogCheck.Far(w.Proxies));
        }
    }
}
