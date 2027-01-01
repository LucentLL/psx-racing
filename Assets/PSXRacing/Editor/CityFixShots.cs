using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// CITYFIX'S PICTURES AND COUNT (cityfix-1231, the owner's slides 2, 16, 17, 19 of 12-31), on the city as it ships.
    ///   Run    free roam in Charlotte, played, his RX-7: one picture a line of CFX_POSES ("name|hour|x,y,z,yaw|cam" - the car, stood on what
    ///          is under it; cam = "chase", the game's own view, or "x,y,z,lx,ly,lz,fov"). A name that starts with "rail" is taken once more
    ///          with the cars' sun shadow taken away: is it what lies on the far bank?
    ///   Tiles  every tile of CFX_TILES ("tx tz" a line) read through CityTileCache with CityTileFixes on: what it did, and where each piece
    ///          of furniture stands afterwards (cityfix_props.tsv), for a check that does not share its code. No card, no scene.
    /// PSX_TILECACHE_DIR = the shipped tiles, PSX_PROFILE=PC, PSX_HD=1; CFX_OUT = the folder, CFX_TAG = before / after.
    /// </summary>
    public static class CityFixShots
    {
        internal static string dir, tag; internal static readonly StringBuilder log = new StringBuilder();
        internal static string Env(string k, string d) { var v = Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
        internal static void Line(string s) { log.AppendLine(s); Debug.Log("[CityFix] " + s); File.WriteAllText(Path.Combine(dir, "cityfix_" + tag + ".txt"), log.ToString()); }

        static void Open()
        {
            dir = Env("CFX_OUT", "."); tag = Env("CFX_TAG", "after"); Directory.CreateDirectory(dir); log.Clear();
            System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(CityTileBake).TypeHandle);
            var m = CityTileCache.Manifest.Load(Env("PSX_TILECACHE_DIR", "")); if (m == null) { Line("NO TILES"); return; }
            string own = CityTileCache.EditorFingerprint != null ? CityTileCache.EditorFingerprint() : null;
            CityTileCache.EditorFingerprint = () => m.fingerprint; CityTileCache.Reset();
            Line((CityTileCache.On ? "tiles: " : "NO TILES: ") + CityTileCache.Why + (own == m.fingerprint ? "; this code's own number is the bake's" : "; NOT this code's number, " + own));
        }

        public static void Tiles()
        {
            Open(); CityTileFixes.On = true; CityTileFixes.Arm();
            var t = new StringBuilder("tile\tkind\tx\ty\tz\tyaw\n"); int n = 0, bad = 0;
            foreach (var l in File.ReadAllLines(Env("CFX_TILES", "")))
            {
                var f = l.Split(' '); if (f.Length < 2) continue;
                var d = CityTileCache.Read(CityTileCache.Dir, int.Parse(f[0]), int.Parse(f[1])); n++;
                if (d.error != null) { bad++; continue; }
                foreach (var p in d.tm.props) if (p.kind <= 9 || p.kind == 37) t.Append(FormattableString.Invariant($"{d.tx},{d.tz}\t{p.kind}\t{d.tm.origin.x + p.pos.x:0.000}\t{d.tm.origin.y + p.pos.y:0.000}\t{d.tm.origin.z + p.pos.z:0.000}\t{p.yaw:0.00}\n"));
                d.Release();
            }
            File.WriteAllText(Path.Combine(dir, "cityfix_props.tsv"), t.ToString());
            Line($"{n} tiles read, {bad} not readable; {Did()}");
            EditorApplication.Exit(0);
        }
        /// <summary>(glass 12-31) PSX/Lit's wall and facade, with and without the HD pictures, compiled for the player's Direct3D (no card asked for).</summary>
        public static void Compile()
        {
            Open(); int bad = 0; var pass = ShaderUtil.GetShaderData(Shader.Find("PSX/Lit")).GetSubshader(0).GetPass(0);
            foreach (var set in Env("CFX_KINDS", ";PSX_HD;PSX_FACADE;PSX_FACADE PSX_HD;PSX_FACADE PSX_HD PSX_SKYVIS;PSX_FACADE PSX_HD PSX_UPTOWN_LOOK").Split(';'))
            {
                var r = pass.CompileVariant(UnityEditor.Rendering.ShaderType.Fragment, set.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries), UnityEditor.Rendering.ShaderCompilerPlatform.D3D, BuildTarget.StandaloneWindows64, true);
                string err = ""; foreach (var m in r.Messages) if (m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error) err += $" [{m.message} line {m.line}]";
                if (!r.Success || err != "") bad++;
                Line($"PSX/Lit [{set}]: {(r.Success && err == "" ? "compiles" : "FAILS" + err)}, {(r.TextureBindings != null ? r.TextureBindings.Length : 0)} textures, {(r.ShaderData != null ? r.ShaderData.Length : 0)} bytes");
            }
            Line(bad == 0 ? "ALL COMPILE" : bad + " FAIL"); EditorApplication.Exit(bad == 0 ? 0 : 1);
        }

        /// <summary>(glass 12-31) A test box whose kit is older than the houses' own sheets draws them in siding: this run's copy gets them (nothing is saved).</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Houses()
        {
            if (Env("CFX_TAG", "") == "") return;
            // (not by its PSX_CITY_ switch: that is one of the bake's own, and the tiles are refused) only what the views draw is compiled
            if (Env("CFX_NOWARM", "") == "1") CityShaderWarm.Enabled = false;
            var kit = CityKit.Get(); if (kit == null || kit.slots == null) return;
            foreach (var (slot, name) in new[] { (CityMeshes.Slot.HouseDetail, "CityHouseDetail"), (CityMeshes.Slot.HouseShingle, "CityHouseShingle") })
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>("Assets/PSXRacing/Materials/" + name + ".mat"); int i = (int)slot;
                if (m == null || (i < kit.slots.Length && kit.slots[i] == m)) continue;
                if (i >= kit.slots.Length) Array.Resize(ref kit.slots, i + 1);
                kit.slots[i] = m; Debug.Log("[CityFix] the kit had no " + name + ": given for this run");
            }
        }

        internal static string Did() => FormattableString.Invariant($"left out {CityTileFixes.Removed}, not found {CityTileFixes.NotFound}, set on the ground {CityTileFixes.Settled} (at most {CityTileFixes.MostMoved:0.00} m), gates shut {CityTileFixes.Shut} (not {CityTileFixes.NotShut}), slabs {CityTileFixes.Aprons}, entrances {CityTileFixes.Entrances}, the longest tile {CityTileFixes.WorstMs:0.0} ms");

        public static void Run()
        {
            foreach (LogType t in Enum.GetValues(typeof(LogType))) if (t != LogType.Exception) Application.SetStackTraceLogType(t, StackTraceLogType.None);
            ShaderUtil.allowAsyncCompilation = true;      // (no cyan stand-ins in the pictures: Grab waits until none is missing)
            Open(); CityMeshes.PlayerViewForTools = true;
            int pc = Array.IndexOf(QualitySettings.names, "PC"); if (pc >= 0) QualitySettings.SetQualityLevel(pc, true);
            TexturePrefs.Enhanced = true;
            EditorSceneManager.OpenScene("Assets/PSXRacing/Scenes/Charlotte.unity");
            RaceHandoff.ClearAll(); RaceHandoff.FromLifeSim = true; RaceHandoff.FreeRoam = true; RaceHandoff.TrackIndex = TrackCatalog.IndexOf("Charlotte");
            RaceHandoff.TimeOfDayIndex = TimeOfDay.Sunset; RaceHandoff.TrafficLevel = int.Parse(Env("CFX_TRAFFIC", "0")); RaceHandoff.WeatherOverride = (int)Weather.Clear;
            RaceHandoff.CarSpecId = "mazda_rx_7_type_r__fd__j___91"; RaceHandoff.StartFuelPct = 100f;
            EditorSettings.enterPlayModeOptionsEnabled = true; EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState; EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            var g = new GameObject("CityFixShotsRunner"); UnityEngine.Object.DontDestroyOnLoad(g); g.AddComponent<CityFixShotsRunner>();
        }
    }

    [DefaultExecutionOrder(32000)]
    public class CityFixShotsRunner : MonoBehaviour
    {
        const int Ground = ~((1 << 2) | (1 << 9) | (1 << 10) | (1 << 11));
        float born;
        // (an editor busy with the city draws under 20 frames a second, and the guard would take the sun's shadows away: slide 19 is about them)
        static readonly System.Reflection.MethodInfo level = typeof(SunShadows).GetProperty("Level").GetSetMethod(true);
        void Update() { if (SunShadows.Level != 0) level.Invoke(null, new object[] { 0 }); if (Time.realtimeSinceStartup - born > 1500f) { CityFixShots.Line("HUNG"); EditorApplication.Exit(1); } }

        static float[] F(string s) => Array.ConvertAll(s.Split(','), x => float.Parse(x, CultureInfo.InvariantCulture));

        IEnumerator Start()
        {
            born = Time.realtimeSinceStartup; QualitySettings.vSyncCount = 0; Application.targetFrameRate = 60;
            for (int i = 0; i < 20; i++) yield return new WaitForFixedUpdate();
            var mode = CityMode.Instance; var car = mode != null ? mode.player : null; var world = mode != null ? mode.world : null;
            if (car == null) { CityFixShots.Line("no car"); EditorApplication.Exit(1); yield break; }
            var rb = car.GetComponent<Rigidbody>();
            foreach (var mb in car.GetComponents<MonoBehaviour>()) if (mb is PlayerCarInput) mb.enabled = false;
            foreach (var sr in car.GetComponentsInChildren<StuckRecovery>(true)) sr.enabled = false;
            var row = LabSwitches.Find("uptownr2");
            CityFixShots.Line($"UPTOWN LOOK: {(row == null ? "no row" : "a row")}, the look {(UptownFacades.Look ? "ON" : "off")}, drawn {UptownFacades.Tier}; the hook has {(CityTileCache.Edit == null ? 0 : CityTileCache.Edit.GetInvocationList().Length)} readers; PC {PlatformProfile.PC}, HD wanted {TextureHD.Want}, contact shade {SunShadows.ContactShade}");
            var cam = GameObject.Find("PSXCamera").GetComponent<Camera>(); var rig = cam.GetComponent<ChaseCamera>();
            int hour = -1;
            foreach (var l in File.ReadAllLines(CityFixShots.Env("CFX_POSES", "")))
            {
                var f = l.Split('|'); if (f.Length < 4 || l[0] == '#') continue;
                var p = F(f[2]); var at = new Vector3(p[0], p[1], p[2]); var rot = Quaternion.Euler(0f, p[3], 0f);
                int h = Array.FindIndex(TimeOfDay.All, t => t.name.Equals(f[1], StringComparison.OrdinalIgnoreCase));
                if (h != hour) { hour = h; RaceHandoff.TimeOfDayIndex = h; var sun = RenderSettings.sun; if (sun == null) foreach (var x in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (x.type == LightType.Directional) sun = x; TimeOfDay.Apply(h, sun); }
                // (glass 12-31) a fifth field: "bldg" = the LAB row for the buildings' HD pictures on; "nohd" = no HD picture at all, from here on
                if (f.Length > 4 && f[4] == "bldg") TextureHD.BuildingsHD = true;
                if (f.Length > 4 && f[4] == "nohd") { TextureHD.BuildingsHD = false; Environment.SetEnvironmentVariable("PSX_HD", "0"); CityFixShots.Line("HD pictures off: " + TextureHD.OffAll() + " materials"); }
                rb.isKinematic = true; car.TeleportTo(at + Vector3.up * 1.2f, rot); world.EnsureRing(at, 1);
                bool there = false; RaycastHit g = default;
                for (float w = Time.realtimeSinceStartup; !there && Time.realtimeSinceStartup - w < 60f;) { yield return null; there = Physics.Raycast(at + Vector3.up * 2.5f, Vector3.down, out g, 9f, Ground, QueryTriggerInteraction.Ignore); }
                for (int i = 0; i < 60; i++) yield return null;
                there = Physics.Raycast(at + Vector3.up * 2.5f, Vector3.down, out g, 9f, Ground, QueryTriggerInteraction.Ignore);
                if (!there) { CityFixShots.Line(f[0] + ": no ground there"); continue; }
                // on its wheels, along the slope, and held: a car on a bank would roll into the picture before
                var fwd = Vector3.ProjectOnPlane(rot * Vector3.forward, g.normal).normalized;
                car.TeleportTo(g.point + g.normal * 0.45f, Quaternion.LookRotation(fwd, g.normal)); rb.isKinematic = false; car.handbrakeInput = true;
                for (int i = 0; i < 25; i++) yield return new WaitForFixedUpdate();
                rb.isKinematic = true;
                SunShadows.ContactShade = f[0].StartsWith("rail");      // (the shade at the tires: his LAB row CARS: STAND ON THE ROAD is ON)
                bool chase = f[3] == "chase"; if (rig != null) rig.enabled = chase;
                if (!chase) { var c = F(f[3]); var e = new Vector3(c[0], c[1], c[2]); cam.transform.SetPositionAndRotation(e, Quaternion.LookRotation(new Vector3(c[3], c[4], c[5]) - e)); if (c.Length > 6) cam.fieldOfView = c[6]; }
                for (int i = 0; i < (f[0].EndsWith("street") ? 500 : 45); i++) yield return null;   // (a street: its traffic comes past)
                // (light-1231) a fifth field "vars:name:Type.Member=value,...;name:...": the same view once more a variant
                if (f.Length > 4 && f[4].StartsWith("vars:")) foreach (var v in f[4].Substring(5).Split(';'))
                {
                    int c = v.IndexOf(':'); var back = LightPackRunner.Turn(v.Substring(c + 1)); for (int i = 0; i < 6; i++) yield return null;
                    yield return Grab(cam, f[0] + "_" + v.Substring(0, c)); foreach (var x in back) x(); for (int i = 0; i < 6; i++) yield return null;
                }
                yield return Grab(cam, f[0]);
                CityFixShots.Line($"{f[0]}: {f[1]}, car at {car.transform.position:0.0}, ground's slope {Vector3.Angle(g.normal, Vector3.up):0} deg; sun reaches the car {SunShadows.NearSun:0.00}, cars in the shadow map {SunShadows.CarsLast} ({SunShadows.CarCallsLast} calls), strength {SunShadows.Strength:0.00}");
                if (f[0].StartsWith("rail"))
                {
                    var was = new List<Renderer>(); foreach (var r in car.GetComponentsInChildren<Renderer>()) if (r.enabled) { r.enabled = false; was.Add(r); }
                    for (int i = 0; i < 3; i++) yield return null;
                    yield return Grab(cam, f[0] + "_nocar"); foreach (var r in was) r.enabled = true;
                }
                if (rig != null) rig.enabled = true;
                if (f[0].StartsWith("s16")) { var k = KnockWorld.Instance; if (k != null) { var c = new StringBuilder("    standing: " + k.Standing); foreach (KnockKind q in Enum.GetValues(typeof(KnockKind))) c.Append(", " + q + " " + k.CountOf(q)); CityFixShots.Line(c.ToString()); } }
            }
            var kw = KnockWorld.Instance; CityFixShots.Line("the tiles: " + CityFixShots.Did() + "; things that give way: " + (kw != null ? kw.Standing : 0));
            EditorApplication.Exit(0);
        }

        // Trees, benches and cans are queued anew every frame (Graphics.RenderMesh, up to LateUpdate): the picture is taken last of all in
        // that frame, or they are not in it. (No end of a frame ever comes in batch mode.)
        string want; Camera by;
        IEnumerator Grab(Camera cam, string name)
        {
            for (int calm = 0, tries = 0; calm < 3 && tries < 3000; tries++)
            {
                by = cam; want = name; while (want != null) yield return null;
                if (ShaderUtil.anythingCompiling) { calm = 0; System.Threading.Thread.Sleep(200); } else calm++;
            }
        }
        void LateUpdate() { if (want != null) { Take(by, want); want = null; } }

        void Take(Camera cam, string name)
        {
            const int w = 1920, h = 1080; var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32); var target = cam.targetTexture; cam.targetTexture = rt;
            var req = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = rt };
            if (UnityEngine.Rendering.RenderPipeline.SupportsRenderRequest(cam, req)) UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req); else cam.Render();
            var prev = RenderTexture.active; RenderTexture.active = rt; var tex = new Texture2D(w, h, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            // (glass 12-31) CFX_COST=1: what this view costs, thirty times over, the card waited for every time
            if (CityFixShots.Env("CFX_COST", "0") == "1")
            {
                var ms = new List<double>(); var watch = new System.Diagnostics.Stopwatch();
                for (int i = 0; i < 34; i++)
                {
                    watch.Restart(); UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req);
                    RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); watch.Stop();
                    if (i > 3) ms.Add(watch.Elapsed.TotalMilliseconds);
                }
                ms.Sort(); CityFixShots.Line($"{name}: a picture takes {ms[ms.Count / 2]:0.00} ms (middle of {ms.Count}; quickest {ms[0]:0.00})");
                RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            }
            RenderTexture.active = prev; cam.targetTexture = target; RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(Path.Combine(CityFixShots.dir, name + "_" + CityFixShots.tag + ".jpg"), tex.EncodeToJPG(90)); Destroy(tex);
        }
    }
}
