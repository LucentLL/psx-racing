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
    /// anything of the graphics card (none is there), and the editor is slower than the game.
    ///   PSX_PROFILE=PC PSX_RACEFLOW=1 PSX_TILECACHE=1 PSX_TILECACHE_DIR=a bake's folder  PSX_RACESTART_LEGS=old,new,old,new
    ///   (old! / new!: with the sun shadows' governor counting the loading screen's frames, as before 12-24)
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
            CityMeshes.PlayerViewForTools = true;
            // the bake is another build's: taken as this one's, for the time it takes to open it. The heights file the same way.
            string dir = Env("PSX_TILECACHE_DIR"), own = CityTileCache.EditorFingerprint != null ? CityTileCache.EditorFingerprint() : null;
            var m = dir.Length > 0 ? CityTileCache.Manifest.Load(dir) : null;
            if (m != null) { CityTileCache.EditorFingerprint = () => m.fingerprint; CityTileCache.Reset(); bool on = CityTileCache.On; log.AppendLine((on ? "tiles: " : "NO TILES: ") + CityTileCache.Why); }
            string heights = Env("PSX_RACESTART_HEIGHTS"); if (heights.Length == 0) heights = own;
            CityTileCache.EditorFingerprint = () => heights;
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
        int slow, thrown;
        void OnEnable()
        {
            Application.logMessageReceived += Heard;
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) UnityEngine.Rendering.RenderPipelineManager.beginContextRendering += Blind;
        }
        void OnDisable() { Application.logMessageReceived -= Heard; UnityEngine.Rendering.RenderPipelineManager.beginContextRendering -= Blind; }
        static void Blind(UnityEngine.Rendering.ScriptableRenderContext ctx, List<Camera> cams) { foreach (var c in cams) if (c != null) c.cullingMask = 0; }
        void Heard(string what, string stack, LogType type)
        {
            if (what.StartsWith("[RaceFlow]") || what.StartsWith("[CityWorld] course") || what.StartsWith("SunShadows:") || what.StartsWith("[CityTileCache]"))
                RaceStartCheck.log.AppendLine("    " + what);
            if (type == LogType.Exception && thrown++ < 5) RaceStartCheck.log.AppendLine("  thrown: " + what + " " + (stack ?? "").Split('\n')[0]);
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
        static string City(CityWorld w, out string parts)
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
                drawn += Mix(Mix(h, m != null ? (ulong)m.vertexCount : 0UL), r.enabled && r.gameObject.activeInHierarchy ? 1UL : 2UL);
            }
            ulong far = 14695981039346656037UL; int verts = 0;
            if (w.Proxies != null && typeof(CityProxies).GetField("front", Inst).GetValue(w.Proxies) is Mesh fm)
                using (var data = Mesh.AcquireReadOnlyMeshData(fm))
                {
                    verts = w.Proxies.ShownVerts; var raw = data[0].GetVertexData<byte>(0); int n = (int)((long)raw.Length * verts / Mathf.Max(1, data[0].vertexCount));
                    for (int i = 0; i < n; i++) far = Mix(far, raw[i]);
                }
            ulong fades = 14695981039346656037UL; int whole = 0;
            if (typeof(CityTileFade).GetField("px", Stat).GetValue(null) is Color32[] px)
                foreach (var c in px) { fades = Mix(Mix(Mix(Mix(fades, c.r), c.g), c.b), c.a); if (c.r == 255) whole++; }
            parts = $"{live.Count} tiles, {renderers} renderers, {verts} far corners, {whole} tiles whole, {RaceFlow.WorldLoad.Fading} fading, {RaceFlow.WorldLoad.MeshTrees} with cards";
            return $"tiles {tiles:x16} drawn {drawn:x16} far {far:x16} fades {fades:x16}";
        }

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
                bool now = leg.Trim().TrimEnd('!') == "new";
                SunShadows.GovernorCountsCovered = leg.Trim().EndsWith("!");
                RaceStart.CookOnWorkers = now; RaceStart.FinishFar = now;
                RaceStartCheck.log.AppendLine($"== {++n} {leg} (colliders on the workers {(now ? "on" : "off")}, far buildings in full {(now ? "on" : "off")}, {slow} ms added to a frame)");
                if (!CityFrontEnd.FillRace(track, car, 14, 0, out int s) || !TrackCatalog.TryLoadScene(s, "race start check")) { RaceStartCheck.failures++; RaceStartCheck.log.AppendLine("  FAIL the race did not open"); break; }
                float t0 = Time.realtimeSinceStartup, up = -1f, lift = -1f, worst = 0f; int frames = 0;
                while (Time.realtimeSinceStartup - t0 < 420f)
                {
                    yield return null;
                    if (up < 0f) { if (RaceFlow.Covering) up = Time.realtimeSinceStartup; continue; }
                    if (RaceFlow.Covering) { frames++; worst = Mathf.Max(worst, Time.unscaledDeltaTime); continue; }
                    lift = Time.realtimeSinceStartup; break;
                }
                if (lift < 0f) { RaceStartCheck.failures++; RaceStartCheck.log.AppendLine($"  FAIL no lift in 420 s (screen up: {(up >= 0f ? "yes" : "no")})"); break; }
                var w = CityWorld.Active;
                RaceStartCheck.log.AppendLine($"  {leg}: the race's screen stood {lift - up:0.0} s, {frames} frames, the longest {worst * 1000f:0} ms; {w.LiveColliders} colliders, {CityWorld.BakedStood} tiles from the bake so far, {CityWorld.BakedFailed} failed; " +
                                              $"{(w.Proxies != null ? w.Proxies.Summary : "no far buildings")}; fades on {CityTileFade.On}; sun shadows level {SunShadows.Level} at the lift, strength {SunShadows.Strength:0.00}");
                RaceStartCheck.log.AppendLine("  at the lift: " + City(w, out string at) + " (" + at + ")");
                // what arrives in the next 3 s arrives before his eyes
                for (float t = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t < 3f;) yield return null;
                RaceStartCheck.log.AppendLine("  3 s later:   " + City(w, out at) + " (" + at + ")");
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
