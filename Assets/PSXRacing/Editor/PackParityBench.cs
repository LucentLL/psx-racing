using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Debug = UnityEngine.Debug;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// PACK PARITY BENCH (12-03, agent "pack-parity"). A measuring instrument, nothing of it ships: Mount Mitchell's
    /// built stage in play mode (its own sky, sun, fog, season dress and post, noon, day PB_DAY, weather PB_WEATHER),
    /// and inside a disc of PB_R metres round the road point PB_AT metres along, the wood rebuilt one change at a time
    /// from Forest 2's own winter pieces (Assets/StoreAssets/F2Bench, staged by tools/store-assets.ps1 -Only "Forest 2"):
    ///   A  the game today (the stage as built)
    ///   B  the stage's plants inside the disc taken out; the pack's snow prefabs at the store picture's density, the
    ///      pack's own LOD groups (LOD0 near), every piece on a PSX/Lit twin of the game's own beech leaf / bark material
    ///      (the pack's colour map + normal map, as NMLitMat makes them)
    ///   C  B + one fine ground mesh draped on the stage ground, the pack's per-pixel leaves-under-snow material
    ///   D  C + the plants on the pack's own URP shaders (NM3 Master Foliage / Bark / Cross / Master), full map set
    ///   E  D + the air: SSAO stronger, a distance haze (Unity fog for URP shaders, the stage fog nearer for PSX/Lit),
    ///      a URP volume grade towards the store picture's cold grey
    ///   F  E + every PSX/Lit renderer within 400 m on URP Lit (the renderer's ceiling without PSX/Lit)
    /// plus the controls: A and D without SSAO (does SSAO touch PSX/Lit at all?) and D without C (the order).
    /// Two cameras: the chase view of the car at that point, and a standing eye 1.7 m over the ground in the wood.
    ///   Unity.exe -batchmode -projectPath &lt;sandbox&gt; -executeMethod PSXRacing.EditorTools.PackParityBench.Run -psx-forest-cpu
    /// PB_OUT = output folder; PB_WEATHER = Snow | Clear; PB_DAY = calendar day (20); PB_AT = metres along (1500).
    /// </summary>
    public static class PackParityBench
    {
        internal static string Env(string n, string d) { var v = System.Environment.GetEnvironmentVariable(n); return string.IsNullOrEmpty(v) ? d : v; }

        public static void Run()
        {
            EditionParking.RecoverIfNeeded();
            string stage = Env("PB_STAGE", "MtMitchell");
            int vi = TrackCatalog.IndexOf(stage);
            var scenes = EditorBuildSettings.scenes;
            int s = vi >= 0 ? TrackCatalog.SceneIndex(vi) : -1;
            // (a sandbox's build list may not carry a stage built for the lab: add it there, the sandbox only)
            string built = "Assets/PSXRacing/Scenes/" + stage + ".unity";
            if ((s < 0 || s >= scenes.Length) && File.Exists(built))
            {
                var l = new List<EditorBuildSettingsScene>(scenes) { new EditorBuildSettingsScene(built, true) };
                EditorBuildSettings.scenes = l.ToArray();
                scenes = EditorBuildSettings.scenes;
                s = TrackCatalog.SceneIndex(vi);
                Debug.Log($"[PackParity] {built} added to the sandbox's build list at {s}");
            }
            if (vi < 0 || s < 0 || s >= scenes.Length || !File.Exists(scenes[s].path))
            {
                Debug.LogError("[PackParity] no built scene for " + stage);
                EditorApplication.Exit(1);
                return;
            }
            EditorSceneManager.OpenScene(scenes[s].path);
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.FreeRoam = false;
            RaceHandoff.TrackIndex = vi;
            RaceHandoff.Solo = true;
            RaceHandoff.TrafficLevel = TrafficLevels.None;
            var cars = CarCatalog.All;
            if (cars.Count > 0) RaceHandoff.CarSpecId = cars[0].id;
            RaceHandoff.StartFuelPct = 100f;
            RaceHandoff.TimeOfDayIndex = TimeOfDay.Noon;
            RaceHandoff.WeatherOverride = Env("PB_WEATHER", "Snow") == "Snow" ? (int)Weather.Snow : (int)Weather.Clear;
            if (int.TryParse(Env("PB_DAY", "20"), out int day) && day > 0) RaceHandoff.CalendarDay = day;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange st)
        {
            if (st != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("PackParityRunner").AddComponent<PackParityRunner>();
        }
    }

    public class PackParityRunner : MonoBehaviour
    {
        const string F2 = "Assets/StoreAssets/F2Bench";
        readonly StringBuilder rep = new StringBuilder();
        string outDir, wx;
        float hardStop;
        int muted;
        bool failed;
        Camera cam;
        CarController car;
        TrackPath path;
        Light sun;
        PSXGlobals globals;
        RainLookView view;
        Texture2D tex;
        const int W = 1920, H = 1080;
        float R;
        Vector3 P, tg, right;
        readonly List<Vector3> roadPts = new List<Vector3>();
        Pose drive, stand;
        float driveFov, standFov = 60f;

        // the bench
        GameObject root;
        readonly List<Renderer> plantR = new List<Renderer>();
        readonly Dictionary<Renderer, Material[]> packMats = new Dictionary<Renderer, Material[]>();
        readonly Dictionary<Renderer, Material[]> gameMats = new Dictionary<Renderer, Material[]>();
        readonly Dictionary<Material, Material> twins = new Dictionary<Material, Material>();
        GameObject ground;
        Volume volume;
        object ssaoSettings; ScriptableRendererFeature ssao; float ssaoI0, ssaoR0;
        readonly Dictionary<Renderer, Material[]> fOld = new Dictionary<Renderer, Material[]>();
        readonly List<string> table = new List<string>();
        readonly Dictionary<string, Color32[]> frames = new Dictionary<string, Color32[]>();

        void Say(string s) { rep.AppendLine(s); Debug.Log("[PackParity] " + s); }
        void Flush() { try { File.WriteAllText(Path.Combine(outDir, $"report_{wx}.txt"), rep.ToString()); } catch { } }
        void Awake() { Application.logMessageReceived += OnLog; }
        void OnLog(string msg, string stack, LogType type)
        {
            if (msg != null && msg.Contains("[MasterOut] test run: the sound is muted")) muted++;
            if (type == LogType.Exception && !failed && stack != null && stack.Contains("PackParity")) { failed = true; Say("EXCEPTION: " + msg + " " + stack); Flush(); EditorApplication.Exit(1); }
        }
        void Update() { if (hardStop > 0f && Time.realtimeSinceStartup > hardStop) { Say("TIMEOUT"); Flush(); EditorApplication.Exit(1); } }

        IEnumerator Settle() { for (int i = 0; i < 4; i++) yield return null; float t1 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - t1 < 0.25f) yield return null; }
        Color32[] GrabPx()
        {
            var prev = RenderTexture.active;
            RenderTexture.active = view.blit && view.blitMat != null ? view.screen : view.rt;
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0, false); tex.Apply(false);
            RenderTexture.active = prev;
            return tex.GetPixels32();
        }
        void Hour(int h) { if (sun != null) TimeOfDay.Apply(h, sun); if (globals != null) globals.Apply(); }

        float GroundY(Vector3 p, out Vector3 n, out Collider col)
        {
            n = Vector3.up; col = null;
            var hits = Physics.RaycastAll(p + Vector3.up * 400f, Vector3.down, 900f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            foreach (var h in hits)
            {
                if (h.collider.attachedRigidbody != null) continue;
                if (root != null && h.collider.transform.IsChildOf(root.transform)) continue;
                var nm = h.collider.name.ToLowerInvariant();
                if (nm.Contains("trunk") || nm.Contains("tree")) continue;
                if (h.point.y > best) { best = h.point.y; n = h.normal; col = h.collider; }
            }
            return best;
        }
        float RoadDist(Vector3 p)
        {
            float bd = float.MaxValue;
            for (int i = 1; i < roadPts.Count; i++)
            {
                Vector2 a = new Vector2(roadPts[i - 1].x, roadPts[i - 1].z), b = new Vector2(roadPts[i].x, roadPts[i].z), q = new Vector2(p.x, p.z);
                var ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f));
                bd = Mathf.Min(bd, (a + ab * t - q).magnitude);
            }
            return bd;
        }

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            hardStop = Time.realtimeSinceStartup + 2400f;
            wx = PackParityBench.Env("PB_WEATHER", "Snow");
            outDir = PackParityBench.Env("PB_OUT", Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "parity"));
            Directory.CreateDirectory(outDir);
            R = float.Parse(PackParityBench.Env("PB_R", "110"), System.Globalization.CultureInfo.InvariantCulture);
            for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 200f;)
            {
                if (RaceManager.Instance != null && RaceManager.Instance.playerCar != null) car = RaceManager.Instance.playerCar;
                if (car != null && Camera.main != null) break;
                yield return null;
            }
            path = FindFirstObjectByType<TrackPath>();
            var forests = FindObjectsByType<MeshForest>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            if (car == null || Camera.main == null || path == null || forests.Length == 0) { Say("FAIL: car / camera / path / forest missing"); Flush(); EditorApplication.Exit(1); yield break; }
            cam = Camera.main;
            sun = GameObject.Find("Sun")?.GetComponent<Light>();
            globals = FindFirstObjectByType<PSXGlobals>();
            var pin = car.GetComponent<PlayerCarInput>(); if (pin != null) { pin.inputEnabled = false; pin.enabled = false; }
            for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 6f;) { car.throttleInput = 0f; car.brakeInput = 1f; yield return null; }

            var holder = new GameObject("ParityView"); holder.SetActive(false);
            view = holder.AddComponent<RainLookView>();
            view.cam = cam;
            view.rt = new RenderTexture(W, H, 32, RenderTextureFormat.Default) { antiAliasing = 1 }; view.rt.Create();
            view.screen = new RenderTexture(W, H, 0, RenderTextureFormat.Default) { antiAliasing = 1 }; view.screen.Create();
            var outp = cam.GetComponent<PSXCameraOutput>();
            if (outp != null && outp.display != null) { view.blitMat = outp.display.material; view.blit = true; }
            view.measure = true;
            holder.SetActive(true);
            tex = new Texture2D(W, H, TextureFormat.RGB24, false);

            // ---- the spot: PB_AT metres along, as the winter sheets' chase1500 ----
            float along = float.Parse(PackParityBench.Env("PB_AT", "1500"), System.Globalization.CultureInfo.InvariantCulture);
            int at = path.Count / 2; float acc = 0f;
            for (int i = 1; i < path.Count; i++) { acc += Vector3.Distance(path.GetPoint(i - 1), path.GetPoint(i)); if (acc >= along) { at = i; break; } }
            P = path.GetPoint(at);
            tg = path.GetTangent(at); tg.y = 0f; tg.Normalize();
            right = Vector3.Cross(Vector3.up, tg).normalized;
            for (int i = 0; i < path.Count; i++) { var q = path.GetPoint(i); if (new Vector2(q.x - P.x, q.z - P.z).magnitude < R + 60f) roadPts.Add(q); }
            Say($"BENCH {PackParityBench.Env("PB_STAGE", "MtMitchell")} weather {wx}, day {RaceHandoff.CalendarDay}, dress {SeasonDress.AppliedDress}, at {along:0} m along = wp {at}, world y {P.y:0.0}; disc R {R:0} m; forests {forests.Length}; GPU-driven forest {MeshForest.GpuDriven}");
            Say($"PIPELINE {GraphicsSettings.currentRenderPipeline?.name}; camera post {cam.GetComponent<UniversalAdditionalCameraData>()?.renderPostProcessing}; RenderSettings.fog {RenderSettings.fog}; PSX fog {globals?.fogNear:0}-{globals?.fogFar:0} m");
            FindSsao();

            // ---- the cameras ----
            Time.timeScale = 1f; VolumetricClouds.Paused = false;
            var chase = cam.GetComponent<ChaseCamera>() ?? FindAnyObjectByType<ChaseCamera>();
            if (chase != null) chase.enabled = true;
            ChaseCamera.PreviewView(ChaseCamera.View.Chase);
            var carPos = P + right * 1.6f + Vector3.up * 0.45f;
            for (float t1 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t1 < 3f;) { car.ResetTo(carPos, Quaternion.LookRotation(tg), seated: true); car.brakeInput = 1f; yield return null; }
            Time.timeScale = 0f; VolumetricClouds.Paused = true;
            if (chase != null) chase.enabled = false;
            drive = new Pose(cam.transform.position, cam.transform.rotation); driveFov = cam.fieldOfView;
            // the standing eye: 24 m off the road on the UPHILL side (the frame filled with wood, as picture 1), looking
            // along the road and 30 degrees into the hill, level
            float yR = GroundY(P + right * 30f, out _, out _), yL = GroundY(P - right * 30f, out _, out _);
            float side = yR >= yL ? 1f : -1f, bestScore = side > 0 ? yR - P.y : yL - P.y;
            var sp = P + right * side * 24f - tg * 30f;
            float sy = GroundY(sp, out _, out _);
            var look = Quaternion.AngleAxis(side * 30f, Vector3.up) * tg;
            stand = new Pose(new Vector3(sp.x, sy + 1.7f, sp.z), Quaternion.LookRotation(look, Vector3.up));
            Say($"CAMERAS drive eye {drive.position} fov {driveFov:0}; stand eye {stand.position} (side {side}, ground slope ok {bestScore}/8) fov {standFov:0}");

            Hour(TimeOfDay.Noon);
            for (int z = 0; z < 6; z++) yield return Settle();

            // ---- RUN 2: the game's own stage, OLD | NEW by the live rows (PB_GAME=1), no bench ----
            if (PackParityBench.Env("PB_GAME", "0") == "1")
            {
                yield return GameFrames();
                Say("TABLE frame | camera | hour | OLD ms | NEW ms | OLD tris / calls | NEW tris / calls | NEW/OLD luma by class and band");
                foreach (var l in table) Say(l);
                Say($"MUTED lines seen: {muted}");
                Flush(); Time.timeScale = 1f; EditorApplication.Exit(0); yield break;
            }

            // ---- A: the game today ----
            Density(forests);
            yield return Frames("A", "the game as built");
            SetSsao(false); yield return Frames("A_noSSAO", "control: A with the SSAO feature off", compareTo: "A"); SetSsao(true);
            Flush();

            // ---- B ----
            HideStageInDisc(forests);
            BuildWood();
            UseGame(true);
            yield return Frames("B", "stage plants in the disc out; Forest 2 snow prefabs at store density, LOD0 near, on PSX/Lit twins");
            // (diagnostic) where the bench's trees stand: near the standing eye, and their feet against the ground under them
            {
                int near = 0, off = 0; float maxOff = 0f;
                foreach (Transform t in root.transform)
                {
                    if (!t.name.Contains("beech_tree")) continue;
                    var p = t.position;
                    if (new Vector2(p.x - stand.position.x, p.z - stand.position.z).magnitude < 30f) near++;
                    float gy = GroundY(p, out _, out _);
                    float d = Mathf.Abs(p.y - gy); if (d > 1f) off++; maxOff = Mathf.Max(maxOff, d);
                }
                Say($"B CHECK: beech trees within 30 m of the standing eye {near} (store density wants about {Mathf.PI * 900f / 10000f * 420f:0}); trees whose foot is over 1 m off the ground {off}, worst {maxOff:0.0} m");
                cam.transform.SetPositionAndRotation(P + Vector3.up * 140f, Quaternion.LookRotation(Vector3.down, tg)); cam.fieldOfView = 70f;
                for (int z = 0; z < 3; z++) yield return Settle();
                GrabPx(); File.WriteAllBytes(Path.Combine(outDir, $"{wx}_top_B.jpg"), tex.EncodeToJPG(85));
            }
            Flush();
            // ---- D without C (order control) ----
            UseGame(false);
            yield return Frames("D_noC", "control: pack shaders on the plants over the stage's own ground");
            UseGame(true);
            // ---- C ----
            BuildGround();
            yield return Frames("C_packdefault", "C with the pack floor material exactly as shipped (cover mask remap as in the .mat)");
            yield return GroundSweep();
            yield return Frames("C","B + fine draped ground, the pack's per-pixel leaves-under-snow material");
            // ---- C_tuned: route (b)'s cheapest preview - the PSX/Lit twins with the pack's leaf cut and no leaf boost ----
            TuneTwins(true);
            yield return Frames("C_tuned", "control: C with the PSX/Lit leaf twins at the pack's alpha cut and _LeafVivid 1/1 (NMLitMat's 0.33 cut and x1.3 sat / x1.6 bright off)");
            // ---- C_tuned2: + the pack material's own leaf tint (_BaseColor x the mean of _HealthyColor / _DryColor) on _Color ----
            var col0 = new Dictionary<Material, Color>();
            foreach (var kv in twins)
            {
                var pm = kv.Key; var t = kv.Value;
                if (t == null || t == pm || !t.HasProperty("_Color") || !t.HasProperty("_LeafVivid") || t.GetVector("_LeafVivid").z < 0.5f) continue;
                Color b = pm.HasProperty("_BaseColor") ? pm.GetColor("_BaseColor") : Color.white;
                Color h = pm.HasProperty("_HealthyColor") ? pm.GetColor("_HealthyColor") : Color.white, d = pm.HasProperty("_DryColor") ? pm.GetColor("_DryColor") : h;
                col0[t] = t.GetColor("_Color");
                var c = col0[t] * b * Color.Lerp(h, d, 0.5f); c.a = col0[t].a;
                t.SetColor("_Color", c);
            }
            Say($"C_tuned2: {col0.Count} leaf twins tinted by the pack's own leaf colours");
            yield return Frames("C_tuned2", "control: C_tuned + the pack's leaf tint (_BaseColor x Healthy/Dry mean) on the PSX/Lit twins");
            foreach (var kv in col0) kv.Key.SetColor("_Color", kv.Value);
            TuneTwins(false);
            // ---- D ----
            UseGame(false);
            yield return Frames("D", "C + plants on the pack's own URP shaders");
            {
                var cf = new Dictionary<Material, float>();
                foreach (var kv in packMats) foreach (var m in kv.Value) if (m != null && m.HasProperty("_CullFarStart") && !cf.ContainsKey(m)) { cf[m] = m.GetFloat("_CullFarStart"); m.SetFloat("_CullFarStart", 100000f); }
                yield return Frames("D_nocull", $"control: D with the pack foliage's far leaf cull off ({cf.Count} materials; shipped _CullFarStart 60 m + 20 m fade)");
                foreach (var kv in cf) kv.Key.SetFloat("_CullFarStart", kv.Value);
            }
            SetSsao(false); yield return Frames("D_noSSAO", "control: D with the SSAO feature off", compareTo: "D"); SetSsao(true);
            Flush();
            if (PackParityBench.Env("PB_ISO", "0") == "1") { yield return Isolate(); Flush(); Time.timeScale = 1f; EditorApplication.Exit(0); yield break; }
            // ---- E ----
            Air(true);
            yield return Frames("E", "D + SSAO x2.5, distance haze, cold grey grade");
            // ---- F ----
            AllUrp(true);
            yield return Frames("F", "E + every PSX/Lit renderer within 400 m on URP Lit");
            AllUrp(false); Air(false);

            Say("TABLE step | camera | render ms (GPU-synced, mean of 8) | bench tris drawn (LOD-true, frustum) | bench renderers drawn | UnityStats tris / draw calls | what");
            foreach (var l in table) Say(l);
            Say($"MUTED lines seen: {muted}");
            Flush();
            Time.timeScale = 1f;
            EditorApplication.Exit(0);
        }

        // ------------------------------------------------------------------
        void Density(MeshForest[] forests)
        {
            float ha = Mathf.PI * R * R / 10000f;
            int tree = 0, under = 0, cover = 0;
            var names = new Dictionary<string, int>();
            foreach (var f in forests)
            {
                if (f.inst == null) continue;
                var m = f.transform.localToWorldMatrix;
                for (int i = 0; i < f.inst.Length; i++)
                {
                    var w = m.MultiplyPoint3x4((Vector3)f.inst[i]);
                    if (new Vector2(w.x - P.x, w.z - P.z).magnitude > R) continue;
                    int v = (int)f.instScaleVar[i].y;
                    var vr = f.variants[v];
                    float h = vr.height * f.instScaleVar[i].x;
                    if (h > 6f) tree++; else if (h > 1.2f) under++; else cover++;
                    string nm = vr.lods != null && vr.lods.Length > 0 && vr.lods[0] != null ? vr.lods[0].name : "v" + v;
                    names[nm] = (names.TryGetValue(nm, out int c) ? c : 0) + 1;
                }
            }
            Say($"DENSITY A (stage, disc {ha:0.00} ha): trees over 6 m {tree} = {tree / ha:0}/ha, understory 1.2-6 m {under} = {under / ha:0}/ha, cover {cover} = {cover / ha:0}/ha");
            var sb = new StringBuilder("  forms:");
            foreach (var kv in names) sb.Append($" {kv.Key} {kv.Value};");
            Say(sb.ToString());
        }

        void HideStageInDisc(MeshForest[] forests)
        {
            var fLocal = typeof(MeshForest).GetField("localM", BindingFlags.NonPublic | BindingFlags.Instance);
            var fBaked = typeof(MeshForest).GetField("bakedRoot", BindingFlags.NonPublic | BindingFlags.Instance);
            int hid = 0, cards = 0;
            var zero = Matrix4x4.TRS(new Vector3(0f, -20000f, 0f), Quaternion.identity, Vector3.zero);
            foreach (var f in forests)
            {
                var lm = fLocal?.GetValue(f) as Matrix4x4[];
                if (lm == null) { Say($"WARN forest {f.name}: no CPU lists (GPU path) - its plants in the disc stay"); continue; }
                var m = f.transform.localToWorldMatrix;
                for (int i = 0; i < f.inst.Length && i < lm.Length; i++)
                {
                    var w = m.MultiplyPoint3x4((Vector3)f.inst[i]);
                    if (new Vector2(w.x - P.x, w.z - P.z).magnitude > R) continue;
                    lm[i] = zero; hid++;
                }
                fBaked?.SetValue(f, Matrix4x4.zero);
                if (f.chunks != null)
                    foreach (var c in f.chunks)
                    {
                        var cw = m.MultiplyPoint3x4(c.centre);
                        if (new Vector2(cw.x - P.x, cw.z - P.z).magnitude > R + c.radius * 0.5f || c.cards == null) continue;
                        foreach (var r in c.cards) if (r != null) { SunShadows.ShadowStandIns.Remove(r); r.enabled = false; r.gameObject.SetActive(false); cards++; }
                    }
            }
            Say($"B: {hid} stage plants inside the disc taken out, {cards} chunk cards / shadow stand-ins with them");
        }

        // ---- the wood: Forest 2's snow prefabs at the store picture's density ----
        static readonly (string dir, string rx, float perHa, float clear)[] Kinds =
        {
            ("Beech Trees/Prefabs_Snow", "prefab_beech_tree_0[1-9]_Snow", 190f, 6.5f),
            ("Beech Trees/Prefabs_Snow", "prefab_beech_tree_00_[A-D]_Snow", 230f, 6f),
            ("Beech Trees/Prefabs_Snow", "prefab_beech_plant_0[0-3]_Snow", 320f, 5f),
            ("Bushes/Prefabs_Autumn_Snow", "black_cherry_0[0-5]_Snow", 110f, 5f),
            ("Rocks/Prefabs Snow", ".", 18f, 6f),
            ("Stumps Roots and Branches/Prefabs Snow Cover", ".", 45f, 5.5f),
            ("Details/Prefabs_Snow", ".", 380f, 4.5f),
        };

        void BuildWood()
        {
            root = new GameObject("PackParityWood");
            var rnd = new System.Random(1203);
            float ha = Mathf.PI * R * R / 10000f;
            var sb = new StringBuilder("DENSITY B (store picture 1, by eye):");
            foreach (var k in Kinds)
            {
                var list = new List<GameObject>();
                foreach (var g in AssetDatabase.FindAssets("t:Prefab", new[] { F2 + "/" + k.dir }))
                {
                    var p = AssetDatabase.GUIDToAssetPath(g);
                    if (System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileNameWithoutExtension(p), k.rx)) list.Add(AssetDatabase.LoadAssetAtPath<GameObject>(p));
                }
                if (list.Count == 0) { Say($"WARN no prefabs in {k.dir} matching {k.rx}"); continue; }
                int want = Mathf.RoundToInt(k.perHa * ha), placed = 0;
                for (int tries = 0; placed < want && tries < want * 6; tries++)
                {
                    float a = (float)rnd.NextDouble() * Mathf.PI * 2f, d = R * Mathf.Sqrt((float)rnd.NextDouble());
                    var q = P + new Vector3(Mathf.Cos(a) * d, 0f, Mathf.Sin(a) * d);
                    if (RoadDist(q) < k.clear) continue;
                    float y = GroundY(q, out var n, out _);
                    if (float.IsNegativeInfinity(y) || n.y < 0.35f) continue;   // (the stage at 1,500 m is a 30-45 degree hillside: a flat-only rule left it bare)
                    var pf = list[rnd.Next(list.Count)];
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, root.transform);
                    if (go == null) go = Instantiate(pf, root.transform);
                    go.transform.SetPositionAndRotation(new Vector3(q.x, y - 0.05f, q.z), Quaternion.Euler(0f, (float)rnd.NextDouble() * 360f, 0f));
                    go.transform.localScale *= 0.85f + 0.3f * (float)rnd.NextDouble();
                    placed++;
                }
                sb.Append($" {k.rx} {placed} ({placed / ha:0}/ha);");
            }
            Say(sb.ToString());
            // THE SAME GUID, TWO FILES: Forest 2's beech FBX 00_A-D, 01-03, 06-08 carry the GUIDs of the owned Forest
            // Environment's, which the game already stages (NMForest/Trees) with that package's .meta - legacy mesh ids
            // (4300000...) where Forest 2's prefabs name new hashed ids. Those prefabs come in with no mesh: each empty
            // filter takes the mesh of its own node name from the file the GUID resolves to.
            int fixedN = 0, still = 0; var stillNames = new HashSet<string>();
            var byFile = new Dictionary<string, Dictionary<string, Mesh>>();
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh != null) continue;
                // the node's FBX: any staged beech / plant FBX whose meshes hold this node name
                Mesh found = null;
                foreach (var dir in new[] { "Assets/StoreAssets/NMForest", F2 })
                {
                    if (found != null) break;
                    if (!byFile.TryGetValue(dir, out var map))
                    {
                        map = new Dictionary<string, Mesh>();
                        foreach (var g in AssetDatabase.FindAssets("t:Mesh", new[] { dir }))
                            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GUIDToAssetPath(g)))
                                if (o is Mesh m && !map.ContainsKey(m.name)) map[m.name] = m;
                        byFile[dir] = map;
                    }
                    map.TryGetValue(mf.gameObject.name, out found);
                }
                if (found != null) { mf.sharedMesh = found; fixedN++; } else { still++; if (stillNames.Count < 12) stillNames.Add(mf.gameObject.name); }
            }
            Say($"MESH FIX: {fixedN} empty mesh filters given their node's mesh from the staged FBX; {still} left empty{(stillNames.Count > 0 ? " (" + string.Join(", ", stillNames) + ")" : "")}");
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                plantR.Add(r);
                packMats[r] = r.sharedMaterials;
                var gm = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < gm.Length; i++) gm[i] = Twin(r.sharedMaterials[i]);
                gameMats[r] = gm;
            }
            int bad = 0; var badNames = new HashSet<string>();
            foreach (var kv in packMats) foreach (var m in kv.Value) if (m != null && (m.shader == null || !m.shader.isSupported || m.shader.name == "Hidden/InternalErrorShader")) { bad++; badNames.Add(m.name + " (" + m.shader?.name + ")"); }
            var shaders = new HashSet<string>(); foreach (var kv in packMats) foreach (var m in kv.Value) if (m != null) shaders.Add(m.shader.name);
            Say($"PACK SHADERS on the plants: {string.Join(", ", shaders)}; unsupported material slots {bad} {string.Join(", ", badNames)}");
            // LOD0 NEAR: the pack's prefabs hold LOD0 only above 1.7 screen heights (a few metres) and go to the crossed card
            // under 0.21; the bench holds LOD0 to 0.35, LOD1 to 0.12, LOD2 to 0.04, the card to 0.006 (x the quality's LOD bias)
            float[] lodWant = { 0.35f, 0.12f, 0.04f, 0.006f };
            int lgN = 0;
            foreach (var lg in root.GetComponentsInChildren<LODGroup>())
            {
                var lods = lg.GetLODs();
                if (lods.Length < 3) continue;
                if (lgN == 0) { var sbl = new StringBuilder($"LOD the pack's ({lg.name}):"); foreach (var l in lods) sbl.Append($" {l.screenRelativeTransitionHeight:0.###}"); Say(sbl + $"; quality LOD bias {QualitySettings.lodBias}"); }
                for (int i = 0; i < lods.Length; i++) lods[i].screenRelativeTransitionHeight = lodWant[Mathf.Min(i + (4 - lods.Length), 3)] * (i == lods.Length - 1 && lods.Length < 4 ? 1f : 1f);
                for (int i = 1; i < lods.Length; i++) if (lods[i].screenRelativeTransitionHeight >= lods[i - 1].screenRelativeTransitionHeight) lods[i].screenRelativeTransitionHeight = lods[i - 1].screenRelativeTransitionHeight * 0.5f;
                lg.SetLODs(lods); lgN++;
            }
            Say($"WOOD: {plantR.Count} renderers, {twins.Count} PSX/Lit twins; {lgN} LOD groups set to LOD0 near");
        }

        Material leafT, barkT;
        void Templates()
        {
            if (leafT != null) return;
            int di = Mathf.Clamp(SeasonDress.AppliedDress, 0, 4);
            foreach (var f in FindObjectsByType<MeshForest>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                foreach (var vr in f.variants)
                {
                    if (vr == null || vr.lods == null || vr.lods[0] == null || !vr.lods[0].name.StartsWith("beech_tree")) continue;
                    var lf = vr.leafDress != null && vr.leafDress.Length == 5 ? vr.leafDress[di] : null;
                    if (leafT == null && lf != null) leafT = lf;
                    if (barkT == null) for (int s = 0; s < vr.mats.Length; s++) if (!vr.leafSub[s] && vr.mats[s] != null) { barkT = vr.mats[s]; break; }
                }
            Say($"GAME TEMPLATES (dress {di}): leaves {leafT?.name} [{leafT?.shader.name}, keywords {string.Join(" ", leafT != null ? leafT.shaderKeywords : new string[0])}], bark {barkT?.name}");
        }

        static Texture PackTex(Material m, params string[] props)
        {
            foreach (var p in props) if (m.HasProperty(p) && m.GetTexture(p) != null) return m.GetTexture(p);
            return null;
        }

        Material Twin(Material pm)
        {
            if (pm == null) return null;
            if (twins.TryGetValue(pm, out var t)) return t;
            Templates();
            string sh = pm.shader != null ? pm.shader.name : "";
            // (run 2: the pack's BARK shader is ".../Foliage/NM3 Master Bark" - run 1 matched "Foliage" and gave every trunk the LEAF
            // twin, the winter leaf atlas on the boughs: the rust-brown mass of B / C. A bark is now the game's own beech bark, as built.)
            bool bark = sh.Contains("Master Bark"), cross = sh.Contains("Cross"), leaf = !bark && (sh.Contains("Master Foliage") || cross);
            var tpl = leaf ? leafT : barkT;
            if (tpl == null) { twins[pm] = pm; return pm; }
            t = new Material(tpl) { name = tpl.name + " PB " + pm.name, hideFlags = HideFlags.DontSave };
            if (!bark)
            {
                var bc = PackTex(pm, "_BaseColorMap", "_MainTex", "_BaseMap");
                if (bc != null) t.mainTexture = bc;
                var nm = PackTex(pm, "_NormalMap", "_BumpMap", "_BaseNormalMap");
                if (nm != null) { t.SetTexture("_HDNormal", nm); t.EnableKeyword("PSX_HD"); } else t.DisableKeyword("PSX_HD");
            }
            if (cross) t.SetFloat("_PBCross", 1f);
            twins[pm] = t;
            return t;
        }

        // ---- RUN 2 PART 2: the game's stage, OLD | NEW ----
        static readonly string[] IdNames = { "-", "conifer needles", "beech leaves", "far cards", "kit solids", "ground", "rock", "sky" };
        void IdColours()
        {
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (m == null || m.shader == null || m.shader.name != "PSX/Lit") continue;
                string n = m.name; var t = m.HasProperty("_MainTex") ? m.mainTexture : null; string tn = t != null ? t.name : "";
                int c = 0;
                if (n.StartsWith("TM_stageconifer_")) c = 3;
                else if (n.StartsWith("NM_Fir_Needles_") || n.StartsWith("NM_Fir_SnowNeedles_")) c = 1;
                else if (n.StartsWith("NM_beech_leaves") || n.StartsWith("NM_beech_twigs") || n.StartsWith("TM_stage")) c = 2;
                else if (n.StartsWith("NM_T_Fir_bark") || n.StartsWith("NM_T_Pine_trunk")) c = 0;
                else if (m.IsKeywordEnabled("PSX_ROCKFACE")) c = 6;
                else if (tn.StartsWith("T_ground_beech") || tn.StartsWith("Turf_") || tn.StartsWith("T_forest_ground") || tn.StartsWith("T_ground_meadow") || tn.StartsWith("T_snow") || tn == "Grass01_BigUV") c = 5;
                else if (m.HasProperty("_LeafSnow") && m.GetVector("_LeafSnow").x < 0f) c = 4;
                m.SetVector("_PSXIdCol", c == 0 ? Vector4.zero : new Vector4((c & 1) != 0 ? 1 : 0, (c & 2) != 0 ? 1 : 0, (c & 4) != 0 ? 1 : 0, 1));
            }
        }
        /// <summary>Mean luma per class (1-6) and band (rows from the bottom: near = the lower third, middle, far = the rest).</summary>
        float[,] ClassBands(Color32[] col, Color32[] id)
        {
            var s = new double[8, 3]; var n = new int[8, 3];
            for (int i = 0; i < col.Length; i += 2)
            {
                var c = id[i];
                int k = (c.r > 127 ? 1 : 0) | (c.g > 127 ? 2 : 0) | (c.b > 127 ? 4 : 0);
                if (k == 0 || k == 7) continue;
                int row = i / W; int b = row < H / 3 ? 0 : row < H * 2 / 3 ? 1 : 2;
                var p = col[i]; s[k, b] += (0.2126 * p.r + 0.7152 * p.g + 0.0722 * p.b) / 255.0; n[k, b]++;
            }
            var r = new float[8, 3];
            for (int k = 0; k < 8; k++) for (int b = 0; b < 3; b++) r[k, b] = n[k, b] > 400 ? (float)(s[k, b] / n[k, b]) : -1f;
            return r;
        }
        void Rows(bool nw) { MeshForest.PackShadeLive = nw; SeasonDress.WinterGroundLive = nw; }

        IEnumerator Shot(string tag, bool nw)
        {
            Rows(nw);
            for (int z = 0; z < 4; z++) yield return Settle();
            float ms = 0f; int k = 0;
            for (int z = 0; z < 10; z++) { yield return null; if (view.lastMs > 0f) { ms += view.lastMs; k++; } }
            var col = GrabPx();
            File.WriteAllBytes(Path.Combine(outDir, tag + (nw ? "_NEW" : "_OLD") + ".jpg"), tex.EncodeToJPG(90));
            int ut = 0, uc = 0; try { ut = UnityStats.triangles; uc = UnityStats.drawCalls; } catch { }
            Shader.SetGlobalFloat("_PSXIdMask", 4f); yield return Settle();
            var id = GrabPx();
            Shader.SetGlobalFloat("_PSXIdMask", 0f); yield return Settle();
            shot = (k > 0 ? ms / k : 0f, ut, uc, ClassBands(col, id), col);
        }
        (float ms, int tris, int calls, float[,] cb, Color32[] px) shot;

        IEnumerator Pair(string tag, string cam, string hour)
        {
            yield return Shot(tag, false); var o = shot;
            yield return Shot(tag, true); var nw = shot;
            var sb = new StringBuilder();
            for (int c = 1; c < 7; c++)
                for (int b = 0; b < 3; b++)
                    if (o.cb[c, b] > 0f && nw.cb[c, b] > 0f && Mathf.Abs(nw.cb[c, b] / o.cb[c, b] - 1f) > 0.005f) sb.Append($" {IdNames[c]}/{(b == 0 ? "near" : b == 1 ? "mid" : "far")} {nw.cb[c, b] / o.cb[c, b]:0.00}");
            double d = 0; for (int i = 0; i < o.px.Length; i += 3) d += Mathf.Abs(o.px[i].r - nw.px[i].r) + Mathf.Abs(o.px[i].g - nw.px[i].g) + Mathf.Abs(o.px[i].b - nw.px[i].b);
            table.Add($"{tag} | {cam} | {hour} | {o.ms:0.0} | {nw.ms:0.0} | {o.tris:N0} / {o.calls} | {nw.tris:N0} / {nw.calls} | diff {d / (o.px.Length / 3 * 3.0):0.00}/255 |{(sb.Length > 0 ? sb.ToString() : " no class changed")}");
            Say("PAIR " + table[table.Count - 1]);
        }

        IEnumerator GameFrames()
        {
            IdColours();
            string pre = PackParityBench.Env("PB_STAGE", "MtMitchell") + "_" + wx + "_d" + RaceHandoff.CalendarDay;
            Say($"GAME: packshade built {MeshForest.PackShadeBuilt ?? "NO"}, snow floor built {SeasonDress.WinterGroundBuilt ?? "LIVE"}, dress {SeasonDress.AppliedDress}, day {RaceHandoff.CalendarDay}, weather {wx}");
            var hours = new List<int>();
            foreach (var h in PackParityBench.Env("PB_HOURS", "Noon").Split(','))
                hours.Add(h == "Dusk" ? TimeOfDay.Dusk : h == "Night" ? TimeOfDay.Night : TimeOfDay.Noon);
            var chase = cam.GetComponent<ChaseCamera>() ?? FindAnyObjectByType<ChaseCamera>();
            foreach (int h in hours)
            {
                string hn = h == TimeOfDay.Dusk ? "Dusk" : h == TimeOfDay.Night ? "Night" : "Noon";
                Hour(h); for (int z = 0; z < 6; z++) yield return Settle();
                cam.transform.SetPositionAndRotation(drive.position, drive.rotation); cam.fieldOfView = driveFov;
                yield return Pair($"{pre}_chase1500_{hn}", "chase", hn);
                if (PackParityBench.Env("PB_STAND", "1") == "1")
                {
                    cam.transform.SetPositionAndRotation(stand.position, stand.rotation); cam.fieldOfView = standFov;
                    yield return Pair($"{pre}_stand_{hn}", "stand", hn);
                }
                Flush();
            }
            Hour(TimeOfDay.Noon); for (int z = 0; z < 4; z++) yield return Settle();
            // from above: no lattice triangle in the floor
            if (PackParityBench.Env("PB_TOP", "1") == "1")
            {
                cam.transform.SetPositionAndRotation(P + right * 40f + Vector3.up * 70f, Quaternion.LookRotation(Vector3.down + tg * 0.35f, tg)); cam.fieldOfView = 60f;
                yield return Pair($"{pre}_top_Noon", "top", "Noon");
            }
            // the snowhaze trial (snow only)
            if (SeasonDress.AppliedDress == Seasons.DressSnow && PackParityBench.Env("PB_HAZE", "1") == "1")
            {
                cam.transform.SetPositionAndRotation(drive.position, drive.rotation); cam.fieldOfView = driveFov;
                Rows(true);
                foreach (float vis in new[] { 600f, 1500f })
                {
                    PSXGlobals.SnowHazeLive = true; PSXGlobals.SnowHazeM = vis;
                    for (int z = 0; z < 4; z++) yield return Settle();
                    GrabPx(); File.WriteAllBytes(Path.Combine(outDir, $"{pre}_chase1500_Noon_HAZE{vis:0}.jpg"), tex.EncodeToJPG(90));
                }
                // the pack's own winter demo: linear fog to 5,000 m in (0.663, 0.729, 0.820) (coordinator 12-03, read from Forest 2)
                PSXGlobals.SnowHazeLive = true; PSXGlobals.SnowHazeM = 5000f; PSXGlobals.SnowHazeColor = new Color(0.663f, 0.729f, 0.820f, 1f);
                for (int z = 0; z < 4; z++) yield return Settle();
                GrabPx(); File.WriteAllBytes(Path.Combine(outDir, $"{pre}_chase1500_Noon_HAZE5000pack.jpg"), tex.EncodeToJPG(90));
                PSXGlobals.SnowHazeColor = new Color(0f, 0f, 0f, 0f);
                PSXGlobals.SnowHazeLive = false;
                Say("HAZE frames 600 / 1500 m (stage fog colour) and 5000 m (the pack demo's fog colour) written");
            }
            if (chase != null) chase.enabled = false;
        }

        // ---- RUN 2 PART 1: what in D carries the look (PB_ISO=1) ----
        readonly Dictionary<(Material, string), float> isoF = new Dictionary<(Material, string), float>();
        readonly Dictionary<(Material, string), Vector4> isoV = new Dictionary<(Material, string), Vector4>();
        IEnumerable<Material> PackSet() { var hs = new HashSet<Material>(); foreach (var kv in packMats) foreach (var m in kv.Value) if (m != null) hs.Add(m); return hs; }
        IEnumerable<Material> TwinLeaves() { foreach (var kv in twins) if (kv.Value != null && kv.Value != kv.Key && kv.Value.HasProperty("_LeafVivid") && kv.Value.GetVector("_LeafVivid").z > 0.5f) yield return kv.Value; }
        IEnumerable<Material> TwinAll() { foreach (var kv in twins) if (kv.Value != null && kv.Value != kv.Key) yield return kv.Value; }
        int SetF(IEnumerable<Material> ms, string p, float v) { int n = 0; foreach (var m in ms) if (m.HasProperty(p)) { if (!isoF.ContainsKey((m, p))) isoF[(m, p)] = m.GetFloat(p); m.SetFloat(p, v); n++; } return n; }
        int SetV(IEnumerable<Material> ms, string p, Vector4 v) { int n = 0; foreach (var m in ms) if (m.HasProperty(p)) { if (!isoV.ContainsKey((m, p))) isoV[(m, p)] = m.GetVector(p); m.SetVector(p, v); n++; } return n; }
        void IsoRestore() { foreach (var kv in isoF) kv.Key.Item1.SetFloat(kv.Key.Item2, kv.Value); foreach (var kv in isoV) kv.Key.Item1.SetVector(kv.Key.Item2, kv.Value); isoF.Clear(); isoV.Clear(); }
        static string TexName(Material m, string p) => m != null && m.HasProperty(p) && m.GetTexture(p) != null ? m.GetTexture(p).name : "-";

        IEnumerator Isolate()
        {
            // 1. what the twin and the pack material hold, on one big beech
            foreach (Transform t in root.transform)
            {
                if (!t.name.StartsWith("prefab_beech_tree_02")) continue;
                var r0 = t.GetComponentInChildren<MeshRenderer>();
                var mf = r0.GetComponent<MeshFilter>();
                Say($"ISO mesh {mf.sharedMesh?.name}: {mf.sharedMesh?.subMeshCount} submeshes; LOD renderers {t.GetComponentsInChildren<MeshRenderer>().Length}");
                var pm = packMats[r0]; var gm = gameMats[r0];
                for (int s = 0; s < pm.Length; s++)
                {
                    var p = pm[s]; var g = gm[s];
                    Say($"ISO sub {s}: PACK {p?.name} [{p?.shader.name}] base {TexName(p, "_BaseColorMap")} main {TexName(p, "_MainTex")} cut {(p != null && p.HasProperty("_AlphaCutoff") ? p.GetFloat("_AlphaCutoff") : -1):0.00} " +
                        $"| TWIN {g?.name} main {TexName(g, "_MainTex")} cut {(g != null && g.HasProperty("_Cutoff") ? g.GetFloat("_Cutoff") : -1):0.00} vivid {(g != null && g.HasProperty("_LeafVivid") ? g.GetVector("_LeafVivid") : Vector4.zero)} col {(g != null && g.HasProperty("_Color") ? g.GetColor("_Color") : Color.clear)} snow {(g != null && g.HasProperty("_LeafSnow") ? g.GetVector("_LeafSnow") : Vector4.zero)} kw [{(g != null ? string.Join(" ", g.shaderKeywords) : "")}]");
                }
                break;
            }
            foreach (var f in FindObjectsByType<MeshForest>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                foreach (var vr in f.variants ?? new MeshForest.Variant[0])
                    if (vr != null && vr.lods != null && vr.lods.Length > 0 && vr.lods[0] != null && vr.lods[0].name.StartsWith("beech_tree_02"))
                    {
                        try
                        {
                            var lf = vr.leafDress != null && vr.leafDress.Length == 5 ? vr.leafDress[4] : null;
                            string subs = vr.leafSub != null ? string.Join(",", vr.leafSub) : "-";
                            string mats = vr.mats != null ? string.Join(", ", System.Array.ConvertAll(vr.mats, m => m != null ? m.name + "(" + TexName(m, "_MainTex") + ")" : "null")) : "-";
                            Say($"ISO GAME variant {vr.lods[0].name}: leafSub [{subs}], mats [{mats}], snow-dress leaf {(lf != null ? lf.name : "-")} ({TexName(lf, "_MainTex")}, cut {(lf != null && lf.HasProperty("_Cutoff") ? lf.GetFloat("_Cutoff") : -1):0.00})");
                        }
                        catch (System.Exception e) { Say("ISO GAME variant log failed: " + e.Message); }
                        break;
                    }
            var atl = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/StoreAssets/NMForest/Trees/T_beech_atlas_winter_BC_M.png");
            if (atl != null && AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(atl)) is TextureImporter ti)
                Say($"ISO winter atlas import: preserve coverage {ti.mipMapsPreserveCoverage} at {ti.alphaTestReferenceValue:0.00}, max {ti.maxTextureSize}, {atl.width}x{atl.height}");

            // 2. the pack material, one feature off at a time (all pack plant materials)
            var P = PackSet();
            UseGame(false);
            Say($"ISO D_nocover: {SetF(P, "_Cover_Amount", 0f)} mats"); yield return Frames("D_nocover", "D, the pack's snow cover off"); IsoRestore();
            Say($"ISO D_notransl: {SetF(P, "_Translucency_Intensivity", 0f) + SetF(P, "_Cover_Translucency_Intensivity", 0f)}"); yield return Frames("D_notransl", "D, translucency off"); IsoRestore();
            int nm = 0; foreach (var p in new[] { "_AORemapMin", "_AORemapMax", "_BarkAORemapMin", "_BarkAORemapMax", "_TrunkAORemapMin", "_TrunkAORemapMax" }) nm += SetF(P, p, 1f);
            foreach (var p in new[] { "_SmoothnessRemapMax", "_SmoothnessRemapMin", "_BarkSmoothnessRemapMax", "_TrunkSmoothnessRemapMax" }) nm += SetF(P, p, 0f);
            Say($"ISO D_nomask: {nm}"); yield return Frames("D_nomask", "D, the mask's AO (1) and smoothness (0) off"); IsoRestore();
            int nn = 0; foreach (var p in new[] { "_NormalScale", "_BarkNormalScale", "_TrunkNormalScale", "_CoverNormalScale", "_DetailNormalScale" }) nn += SetF(P, p, 0f);
            Say($"ISO D_nonormal: {nn}"); yield return Frames("D_nonormal", "D, the normal maps flat"); IsoRestore();
            var leafP = new List<Material>(); foreach (var m in P) if (m.shader.name.Contains("Foliage")) leafP.Add(m);
            SetF(leafP, "_AlphaCutoff", 1.01f); yield return Frames("D_noleaves", "D, the pack's leaf cards cut away entirely (boughs only)"); IsoRestore();

            // 3. the twin, one change at a time
            UseGame(true);
            var TL = new List<Material>(TwinLeaves());
            SetF(TL, "_Cutoff", 1.01f); yield return Frames("T_noleaves", "PSX/Lit twins, leaf cards cut away (boughs only)"); IsoRestore();
            SetF(TL, "_Cutoff", 0.5f); yield return Frames("T_cut50", "twins, leaf cut 0.50"); IsoRestore();
            SetF(TL, "_Cutoff", 0.7f); yield return Frames("T_cut70", "twins, leaf cut 0.70"); IsoRestore();
            foreach (var m in TL) { var v = m.GetVector("_LeafVivid"); SetV(new[] { m }, "_LeafVivid", new Vector4(1f, 1f, 0f, v.w)); }
            yield return Frames("T_nofoliagelight", "twins, _LeafVivid 1/1 and PSX/Lit's FOLIAGE LIGHT (wrap + translucency) off"); IsoRestore();
            UseGame(false);
        }

        readonly Dictionary<Material, (float cut, Vector4 vivid)> tuned0 = new Dictionary<Material, (float, Vector4)>();
        void TuneTwins(bool on)
        {
            int n = 0;
            foreach (var kv in twins)
            {
                var pm = kv.Key; var t = kv.Value;
                if (t == null || t == pm || t.shader == null || t.shader.name != "PSX/Lit" || !t.HasProperty("_LeafVivid")) continue;
                var v = t.GetVector("_LeafVivid");
                if (v.z < 0.5f) continue;   // (the leaves only: NMLitMat sets z = 1 on leaves)
                if (on)
                {
                    tuned0[t] = (t.GetFloat("_Cutoff"), v);
                    t.SetFloat("_Cutoff", pm.HasProperty("_AlphaCutoff") ? pm.GetFloat("_AlphaCutoff") : 0.5f);
                    t.SetVector("_LeafVivid", new Vector4(1f, 1f, v.z, v.w));
                    n++;
                }
                else if (tuned0.TryGetValue(t, out var o)) { t.SetFloat("_Cutoff", o.cut); t.SetVector("_LeafVivid", o.vivid); }
            }
            if (on) Say($"C_tuned: {n} leaf twins at the pack's cut (e.g. {(tuned0.Count > 0 ? string.Join(", ", System.Linq.Enumerable.Take(System.Linq.Enumerable.Select(tuned0, k => $"{k.Key.name.Split(' ')[0]} {k.Value.cut:0.00}->{k.Key.GetFloat("_Cutoff"):0.00}"), 3)) : "-")}), _LeafVivid 1/1");
        }

        void UseGame(bool game)
        {
            foreach (var r in plantR)
            {
                if (r == null) continue;
                var mats = game ? gameMats[r] : packMats[r];
                r.sharedMaterials = mats;
                // the pack's crossed far cards have no game twin of their own (the game makes its far level itself): off in B / C
                bool cross = false; foreach (var m in packMats[r]) if (m != null && m.shader != null && m.shader.name.Contains("Cross")) cross = true;
                // (the crossed far cards draw in B / C on a PSX/Lit twin of their own sheet, as the game draws its own far level)
                r.enabled = true;
            }
        }

        // ---- C: one fine ground mesh draped on the stage ground, the pack's per-pixel leaves-under-snow material ----
        void BuildGround()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(F2 + "/Demo Scenes/Background Materials/M_Background Plane Leaves Snow.mat");
            if (mat == null) mat = AssetDatabase.LoadAssetAtPath<Material>(F2 + "/Ground/Materials/M_ground_beech_forest_leaves_01_snow.mat");
            float cell = 1f; int n = Mathf.CeilToInt(2f * R / cell) + 1;
            var verts = new Vector3[n * n]; var uvs = new Vector2[n * n]; var ok = new bool[n * n]; var nrm = new Vector3[n * n];
            Vector3 o = P - new Vector3(R, 0f, R);
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    var q = o + new Vector3(i * cell, 0f, j * cell);
                    int k = j * n + i;
                    float y = GroundY(q, out var nn, out _);
                    ok[k] = !float.IsNegativeInfinity(y) && nn.y > 0.35f && RoadDist(q) > 5.2f && new Vector2(q.x - P.x, q.z - P.z).magnitude <= R;
                    verts[k] = new Vector3(q.x, (ok[k] ? y : P.y) + 0.04f, q.z) - P;
                    uvs[k] = new Vector2(q.x, q.z) / 4f; nrm[k] = nn;
                }
            var tris = new List<int>();
            for (int j = 0; j < n - 1; j++)
                for (int i = 0; i < n - 1; i++)
                {
                    int a = j * n + i, b = a + 1, c = a + n, d = c + 1;
                    if (!(ok[a] && ok[b] && ok[c] && ok[d])) continue;
                    tris.Add(a); tris.Add(c); tris.Add(b); tris.Add(b); tris.Add(c); tris.Add(d);
                }
            var mesh = new Mesh { indexFormat = IndexFormat.UInt32, name = "PB_ground" };
            mesh.vertices = verts; mesh.uv = uvs; mesh.normals = nrm; mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            ground = new GameObject("PB_ground", typeof(MeshFilter), typeof(MeshRenderer));
            ground.transform.position = P;
            ground.GetComponent<MeshFilter>().sharedMesh = mesh;
            groundMat = mat != null ? new Material(mat) { name = mat.name + " (bench)", hideFlags = HideFlags.DontSave } : null;
            var gr = ground.GetComponent<MeshRenderer>();
            gr.sharedMaterial = groundMat;
            gr.shadowCastingMode = ShadowCastingMode.Off;   // (a floor casts nothing: its own URP shadow stripes it otherwise)
            Say($"C: ground {tris.Count / 3} tris at {cell} m, material {mat?.name} [{mat?.shader.name}, supported {mat?.shader.isSupported}]");
        }

        Material groundMat;
        /// <summary>The pack's floor material leaves most of a 30-degree slope as leaves (its cover mask remapped 0-0.4); the
        /// store pictures' floor is mostly snow. A few cover-mask remaps from the standing eye, the snow share of the lower
        /// frame measured (luma over 0.72); the one nearest PB_SNOWSHARE (0.6) is kept for C onwards.</summary>
        IEnumerator GroundSweep()
        {
            if (groundMat == null || !groundMat.HasProperty("_Cover_Mask_A_Remap_Min")) yield break;
            float target = float.Parse(PackParityBench.Env("PB_SNOWSHARE", "0.6"), System.Globalization.CultureInfo.InvariantCulture);
            var cands = new[] { new Vector2(groundMat.GetFloat("_Cover_Mask_A_Remap_Min"), groundMat.GetFloat("_Cover_Mask_A_Remap_Max")), new Vector2(0f, 1f), new Vector2(0.2f, 1f), new Vector2(-0.4f, 0.4f), new Vector2(0f, 0.15f), new Vector2(0.5f, 1f) };
            cam.transform.SetPositionAndRotation(stand.position, stand.rotation); cam.fieldOfView = standFov;
            Vector2 best = cands[0]; float bd = 9f;
            var sb = new StringBuilder("C GROUND SWEEP (cover mask remap min/max -> snow share of the lower 45 % of the standing frame):");
            foreach (var c in cands)
            {
                groundMat.SetFloat("_Cover_Mask_A_Remap_Min", c.x); groundMat.SetFloat("_Cover_Mask_A_Remap_Max", c.y);
                for (int z = 0; z < 2; z++) yield return Settle();
                var px = GrabPx(); int n = 0, s = 0;
                for (int i = 0; i < px.Length; i += 3) { if (i / W > (int)(H * 0.45f)) continue; n++; var p = px[i]; if ((0.2126f * p.r + 0.7152f * p.g + 0.0722f * p.b) / 255f > 0.72f) s++; }
                float share = n > 0 ? (float)s / n : 0f;
                sb.Append($" {c.x:0.##}/{c.y:0.##} -> {share:0.00};");
                if (Mathf.Abs(share - target) < bd) { bd = Mathf.Abs(share - target); best = c; }
            }
            groundMat.SetFloat("_Cover_Mask_A_Remap_Min", best.x); groundMat.SetFloat("_Cover_Mask_A_Remap_Max", best.y);
            sb.Append($" KEPT {best.x:0.##}/{best.y:0.##} (the pack's own: {cands[0].x:0.##}/{cands[0].y:0.##})");
            Say(sb.ToString());
        }

        // ---- E: the air ----
        float fogN0, fogF0; Color fogC0; bool rsFog0; FogMode rsMode0; Color rsCol0; float rsS0, rsE0; bool post0;
        void Air(bool on)
        {
            var acd = cam.GetComponent<UniversalAdditionalCameraData>();
            if (on)
            {
                if (globals != null) { fogN0 = globals.fogNear; fogF0 = globals.fogFar; fogC0 = globals.fogColor; }
                rsFog0 = RenderSettings.fog; rsMode0 = RenderSettings.fogMode; rsCol0 = RenderSettings.fogColor; rsS0 = RenderSettings.fogStartDistance; rsE0 = RenderSettings.fogEndDistance;
                post0 = acd != null && acd.renderPostProcessing;
                var haze = new Color(0.70f, 0.74f, 0.79f);
                if (globals != null) { globals.fogNear = 25f; globals.fogFar = 420f; globals.fogColor = haze; }
                RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear; RenderSettings.fogColor = haze;
                RenderSettings.fogStartDistance = 25f; RenderSettings.fogEndDistance = 420f;
                if (ssaoSettings != null) { SetF(ssaoSettings, "Intensity", ssaoI0 * 2.5f); SetF(ssaoSettings, "Radius", Mathf.Max(ssaoR0, 0.6f)); }
                var go = new GameObject("PB_grade"); volume = go.AddComponent<Volume>(); volume.isGlobal = true; volume.priority = 100;
                var prof = ScriptableObject.CreateInstance<VolumeProfile>();
                var ca = prof.Add<ColorAdjustments>(true); ca.saturation.Override(-28f); ca.contrast.Override(-8f);
                var wb = prof.Add<WhiteBalance>(true); wb.temperature.Override(-14f);
                volume.sharedProfile = prof;
                if (acd != null) acd.renderPostProcessing = true;
            }
            else
            {
                if (globals != null) { globals.fogNear = fogN0; globals.fogFar = fogF0; globals.fogColor = fogC0; }
                RenderSettings.fog = rsFog0; RenderSettings.fogMode = rsMode0; RenderSettings.fogColor = rsCol0; RenderSettings.fogStartDistance = rsS0; RenderSettings.fogEndDistance = rsE0;
                if (ssaoSettings != null) { SetF(ssaoSettings, "Intensity", ssaoI0); SetF(ssaoSettings, "Radius", ssaoR0); }
                if (volume != null) Destroy(volume.gameObject);
                if (acd != null) acd.renderPostProcessing = post0;
            }
        }

        void FindSsao()
        {
            try
            {
                var rp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
                var list = typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(rp) as ScriptableRendererData[];
                if (list != null)
                    foreach (var d in list)
                        if (d != null) foreach (var f in d.rendererFeatures) if (f != null && f.GetType().Name.Contains("AmbientOcclusion")) { ssao = f; break; }
                if (ssao != null)
                {
                    ssaoSettings = ssao.GetType().GetField("m_Settings", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(ssao);
                    ssaoI0 = GetF(ssaoSettings, "Intensity"); ssaoR0 = GetF(ssaoSettings, "Radius");
                }
                Say($"SSAO feature: {(ssao != null ? ssao.name + " active " + ssao.isActive + ", intensity " + ssaoI0 + ", radius " + ssaoR0 : "not found")}");
            }
            catch (System.Exception e) { Say("SSAO lookup failed: " + e.Message); }
        }
        void SetSsao(bool on) { if (ssao != null) ssao.SetActive(on); }
        static float GetF(object o, string f) { var fi = o?.GetType().GetField(f, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); return fi != null ? System.Convert.ToSingle(fi.GetValue(o)) : 0f; }
        static void SetF(object o, string f, float v) { var fi = o?.GetType().GetField(f, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); if (fi != null) fi.SetValue(o, v); }

        // ---- F: every PSX/Lit renderer near the bench on URP Lit ----
        readonly Dictionary<Material, Material> urp = new Dictionary<Material, Material>();
        void AllUrp(bool on)
        {
            if (!on) { foreach (var kv in fOld) if (kv.Key != null) kv.Key.sharedMaterials = kv.Value; fOld.Clear(); return; }
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            int n = 0;
            var all = new List<Renderer>(FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None));
            foreach (var r in all)
            {
                if (r == null || r.bounds.size.magnitude > 6000f || (r.bounds.center - P).magnitude > 400f + r.bounds.extents.magnitude) continue;
                var ms = r.sharedMaterials; bool any = false;
                for (int i = 0; i < ms.Length; i++)
                {
                    var m = ms[i];
                    if (m == null || m.shader == null || m.shader.name != "PSX/Lit") continue;
                    if (!urp.TryGetValue(m, out var u))
                    {
                        u = new Material(lit) { name = "URP " + m.name, hideFlags = HideFlags.DontSave };
                        if (m.mainTexture != null) { u.SetTexture("_BaseMap", m.mainTexture); u.mainTextureScale = m.mainTextureScale; }
                        u.SetColor("_BaseColor", m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white);
                        if (m.HasProperty("_HDNormal") && m.GetTexture("_HDNormal") != null) { u.SetTexture("_BumpMap", m.GetTexture("_HDNormal")); u.EnableKeyword("_NORMALMAP"); }
                        float cut = m.HasProperty("_Cutoff") ? m.GetFloat("_Cutoff") : 0f;
                        if (cut > 0.01f) { u.SetFloat("_AlphaClip", 1f); u.SetFloat("_Cutoff", cut); u.EnableKeyword("_ALPHATEST_ON"); u.SetFloat("_Cull", 0f); }
                        u.SetFloat("_Smoothness", 0.15f);
                        urp[m] = u;
                    }
                    if (!any) { fOld[r] = (Material[])ms.Clone(); any = true; }
                    ms[i] = u;
                }
                if (any) { r.sharedMaterials = ms; n++; }
            }
            Say($"F: {n} renderers within 400 m moved off PSX/Lit onto URP Lit ({urp.Count} materials); the stage's instanced forest outside the disc stays PSX/Lit");
        }

        // ---- frames ----
        IEnumerator Frames(string step, string what, string compareTo = null)
        {
            foreach (var (nm, pose, fov) in new[] { ("drive", drive, driveFov), ("stand", stand, standFov) })
            {
                cam.transform.SetPositionAndRotation(pose.position, pose.rotation);
                cam.fieldOfView = fov;
                for (int z = 0; z < 3; z++) yield return Settle();
                float ms = 0f; int k = 0;
                for (int z = 0; z < 8; z++) { yield return null; if (view.lastMs > 0f) { ms += view.lastMs; k++; } }
                var px = GrabPx();
                string tag = $"{wx}_{nm}_{step}";
                File.WriteAllBytes(Path.Combine(outDir, tag + ".jpg"), tex.EncodeToJPG(90));
                frames[tag] = px;
                string diff = "";
                if (compareTo != null && frames.TryGetValue($"{wx}_{nm}_{compareTo}", out var b))
                {
                    double s = 0; for (int i = 0; i < px.Length; i++) s += Mathf.Abs(px[i].r - b[i].r) + Mathf.Abs(px[i].g - b[i].g) + Mathf.Abs(px[i].b - b[i].b);
                    diff = $" | mean abs diff vs {compareTo} {s / (px.Length * 3.0):0.00} /255";
                }
                double lum = 0, sat = 0; for (int i = 0; i < px.Length; i += 7) { var c = px[i]; float mx = Mathf.Max(c.r, Mathf.Max(c.g, c.b)), mn = Mathf.Min(c.r, Mathf.Min(c.g, c.b)); lum += 0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b; sat += mx > 0 ? (mx - mn) / mx : 0; }
                int cnt = (px.Length + 6) / 7;
                BenchCount(out long tris, out int rends);
                int ut = 0, ub = 0;
                try { ut = UnityStats.triangles; ub = UnityStats.drawCalls; } catch { }
                table.Add($"{step} | {nm} | {(k > 0 ? ms / k : 0f):0.0} | {tris:N0} | {rends} | {ut:N0} / {ub} | mean luma {lum / cnt / 255.0:0.000}, mean sat {sat / cnt:0.000}{diff} | {what}");
                Say($"FRAME {tag}: {table[table.Count - 1]}");
            }
        }

        void BenchCount(out long tris, out int rends)
        {
            tris = 0; rends = 0;
            var planes = GeometryUtility.CalculateFrustumPlanes(cam);
            float halfTan = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            var seen = new HashSet<Renderer>();
            if (root != null)
                foreach (var lg in root.GetComponentsInChildren<LODGroup>())
                {
                    var lods = lg.GetLODs();
                    var t = lg.transform;
                    float sz = lg.size * Mathf.Max(Mathf.Abs(t.lossyScale.x), Mathf.Abs(t.lossyScale.y), Mathf.Abs(t.lossyScale.z));
                    float d = Vector3.Distance(cam.transform.position, t.TransformPoint(lg.localReferencePoint));
                    float rel = sz / (2f * Mathf.Max(d, 0.01f) * halfTan) / Mathf.Max(QualitySettings.lodBias, 0.01f);
                    int pick = -1;
                    for (int i = 0; i < lods.Length; i++) if (rel >= lods[i].screenRelativeTransitionHeight) { pick = i; break; }
                    for (int i = 0; i < lods.Length; i++) foreach (var r in lods[i].renderers) if (r != null) seen.Add(r);
                    if (pick < 0) continue;
                    foreach (var r in lods[pick].renderers) Count(r, planes, ref tris, ref rends);
                }
            if (root != null) foreach (var r in root.GetComponentsInChildren<Renderer>()) if (!seen.Contains(r)) Count(r, planes, ref tris, ref rends);
            if (ground != null) Count(ground.GetComponent<Renderer>(), planes, ref tris, ref rends);
        }
        static void Count(Renderer r, Plane[] planes, ref long tris, ref int rends)
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy || !GeometryUtility.TestPlanesAABB(planes, r.bounds)) return;
            var mf = r.GetComponent<MeshFilter>(); var m = mf != null ? mf.sharedMesh : null;
            if (m == null) return;
            for (int s = 0; s < m.subMeshCount; s++) tris += m.GetIndexCount(s) / 3;
            rends++;
        }
    }
}
