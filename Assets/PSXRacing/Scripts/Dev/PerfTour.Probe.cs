using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PSXRacing
{
    /// <summary>
    /// THE FRAME PROBE (perf round, 2026-11-16; owner: "we need to start
    /// focusing HEAVILY on performance" - 40-49 fps on the mountain stages at
    /// 3832x2054). A tour's frame time says how slow a frame is, not where it
    /// goes; and with other Unity jobs on the machine, two runs of one build
    /// differ by more than most single features cost. So each feature is
    /// measured INSIDE ONE RUN, at one place, by switching it off and on in
    /// short alternating blocks:
    ///
    ///   -perftour "stage=LakeLure&amp;from=2400&amp;probe=park&amp;offscreen=3832x2054&amp;view=chase
    ///              [&amp;pv=name=op,op;name=op...][&amp;pcfg=reps,settle,frames]"
    ///   -perftour "routes=trade&amp;from=1700&amp;probe=park&amp;offscreen=3832x2054"      (the city)
    ///
    /// probe=park: the car stands at <c>from</c>; probe=drive: the race AI
    /// drives while the blocks alternate (speed blur and streaming included).
    /// The main view is drawn into a texture of the asked size and the frame
    /// WAITS for the GPU (PerfTour.Stage's offscreen way), so a frame's time
    /// is main thread + render thread + GPU end to end, and what a switch
    /// saves shows whichever of them it saves it on. Columns: the whole frame,
    /// the main view's render call (main thread), the wait (render thread +
    /// GPU), and Unity's triangle and set-pass counts.
    ///
    /// A variant is a name and one or more ops (comma-separated):
    ///   res:0.5              the main view at that share of the offscreen size
    ///   set:Class.Member:v   a static bool / int / float field or property
    ///   g:_Global:v          Shader.SetGlobalFloat
    ///   layer:8.9 | layer:all   those layers out of the main view
    ///   only:10              ONLY those layers in the main view
    ///   feat:Name            a URP renderer feature off (name contains)
    ///   urp:opaque|depth|hdr the pipeline asset's opaque / depth texture / HDR off
    ///   fs:Feature:Field:v   a field of a renderer feature's settings (fs:ScreenSpaceAmbientOcclusion:Downsample:1)
    ///   rd:Member:v          a field or property of the renderer data (rd:renderingMode:0 = Forward)
    ///   comp:Type            every enabled behaviour of that type off
    ///   farsky:old|walls     the city's far skyline as before farcopies-1225 | with the towers' cure alone
    ///   go:Name              that GameObject inactive
    ///   rend:token           renderers whose shader name contains token not drawn
    ///   kw:NAME | nkw:NAME   a global shader keyword on | off
    ///   q:aniso:0 q:mip:1 q:lod:0.5   QualitySettings
    ///   add:blit | add:halation   the display blit (PSX/Blit, FXAA) / the halation's glow, drawn too
    /// &amp;onscreen=1 (a windowed run, no offscreen=): the frame as the window draws it - every camera,
    /// the display's blit and the present - by its own time and Unity's GPU time; res: and add: are skipped.
    /// Output: &lt;tag&gt;_&lt;id&gt;_probe.txt (a table) and _probe.csv.
    /// </summary>
    public partial class PerfTour
    {
        string probeArg, pvArg, probeCfg;

        // ---- Unity's own frame timing (needs the player built with Frame Timing Stats) and every camera's cost ----
        float[] cGpu, cRT, cMainFT, cWaitFT;
        readonly FrameTiming[] ftBuf = new FrameTiming[1];

        void TimingAlloc()
        {
            if (cGpu != null) return;
            cGpu = new float[Cap]; cRT = new float[Cap]; cMainFT = new float[Cap]; cWaitFT = new float[Cap];
        }

        void TimingFrame(int i)
        {
            if (cGpu == null) return;
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, ftBuf) > 0)
            {
                cGpu[i] = (float)ftBuf[0].gpuFrameTime; cRT[i] = (float)ftBuf[0].cpuRenderThreadFrameTime;
                cMainFT[i] = (float)ftBuf[0].cpuMainThreadFrameTime; cWaitFT[i] = (float)ftBuf[0].cpuMainThreadPresentWaitTime;
            }
            else { cGpu[i] = 0f; cRT[i] = 0f; cMainFT[i] = 0f; cWaitFT[i] = 0f; }
        }

        /// <summary>Two lines for a tour's summary: Unity's GPU / render
        /// thread / main thread times, and each camera's main-thread cost.</summary>
        string ExtraSummary(int frames)
        {
            var sb = new StringBuilder();
            if (cGpu != null && frames > 0)
            {
                var g = new List<float>(frames); double sg = 0, sr = 0, sm = 0, sw = 0; int got = 0;
                for (int i = 0; i < frames; i++)
                {
                    if (cGpu[i] <= 0f && cRT[i] <= 0f && cMainFT[i] <= 0f) continue;
                    got++; g.Add(cGpu[i]); sg += cGpu[i]; sr += cRT[i]; sm += cMainFT[i]; sw += cWaitFT[i];
                }
                if (got > 0)
                {
                    g.Sort();
                    sb.AppendLine($"Unity frame timing ({got} frames): GPU mean {sg / got:0.00} p50 {g[got / 2]:0.00} p95 {g[Mathf.Min(got - 1, got * 95 / 100)]:0.00} ms; render thread {sr / got:0.00}; main thread {sm / got:0.00}; main thread waiting for present {sw / got:0.00}");
                }
                else sb.AppendLine("Unity frame timing: none (this player was built without Frame Timing Stats)");
            }
            if (PerfClock.CamMs.Count > 0 && frames > 0)
            {
                var names = new List<string>(PerfClock.CamMs.Keys);
                names.Sort((a, b) => PerfClock.CamMs[b].CompareTo(PerfClock.CamMs[a]));
                sb.Append("cameras, main-thread ms a frame (draws a frame):");
                foreach (var k in names)
                {
                    PerfClock.CamCalls.TryGetValue(k, out int calls);
                    sb.Append($" {k} {PerfClock.CamMs[k] / frames:0.00} ({calls / (float)frames:0.00});");
                }
                sb.AppendLine();
            }
            {
                var mc = Camera.main;
                var tt = mc != null ? mc.targetTexture : null;
                sb.AppendLine($"frame cap at the end: Unity's targetFrameRate {Application.targetFrameRate}, vSyncCount {QualitySettings.vSyncCount}, window focused {Application.isFocused}");
                sb.AppendLine($"screen at the end {Screen.width}x{Screen.height}, framebuffer {(tt != null ? tt.width + "x" + tt.height : "none")}, render scale {RenderScalePrefs.Label}; " +
                              $"switches: forest pre-pass {(MeshForest.DepthPre ? "on" : "off")}, AO driver only {(PerfSwitches.AODriverOnly ? "on" : "off")}, lean output {(PerfSwitches.LeanOutput ? "on" : "off")}, copies on demand {(PerfSwitches.CopiesOnDemand ? "on" : "off")}, ambient shade {AOQualityPrefs.Label}; " +
                              $"view rates: car reflect {ViewRatePrefs.Label(ViewRatePrefs.View.CarReflections)}, mirrors {ViewRatePrefs.Label(ViewRatePrefs.View.RearMirror)} / {ViewRatePrefs.Label(ViewRatePrefs.View.DriverMirror)} / {ViewRatePrefs.Label(ViewRatePrefs.View.PassengerMirror)}");
            }
            double sh = 0;
            for (int i = 0; i < frames; i++) sh += cSlot[(int)PerfClock.Slot.SunShadowMaps][i];
            if (frames > 0) sb.AppendLine($"sun shadow maps recorded: {sh / frames:0.00} ms a frame (inside render submit); casters last frame {SunShadows.DrawnLast}, draw calls {SunShadows.DrawCallsLast}");
            return sb.ToString();
        }

        /// <summary>
        /// A HIDDEN EDITOR'S PICTURES HAD NO TREES, NO GRASS, NO PROPS (srpbatch-1221, 12-23): nothing of all that is drawn with
        /// Graphics.RenderMesh* was in them (a cube queued in front of the eye left the picture as it was, to the byte). Two
        /// things a player has not: a class inside another has no script order there (the tour's cameras drew at 0, not at 20000,
        /// before the forest had queued anything), and the editor draws every camera with a texture once more after the frame,
        /// when the queue is empty - over the tour's picture. So in the editor the tour draws at the end of the late updates, by a
        /// step of the player loop, and its camera is off from there to the next frame's start.
        /// </summary>
        static class AfterLate
        {
            static readonly List<(MonoBehaviour who, System.Action what, Camera cam)> calls = new List<(MonoBehaviour, System.Action, Camera)>();
            static readonly List<Camera> resting = new List<Camera>();
            public static bool Holds => Application.isEditor;
            class Wake { }
            public static void Add(MonoBehaviour who, System.Action what, Camera cam)
            {
                if (!Holds) return;
                Remove(who); calls.Add((who, what, cam));
                var loop = UnityEngine.LowLevel.PlayerLoop.GetCurrentPlayerLoop();
                for (int p = 0; p < loop.subSystemList.Length; p++)
                {
                    bool first = loop.subSystemList[p].type == typeof(UnityEngine.PlayerLoop.Initialization), late = loop.subSystemList[p].type == typeof(UnityEngine.PlayerLoop.PreLateUpdate);
                    if (!first && !late) continue;
                    var subs = new List<UnityEngine.LowLevel.PlayerLoopSystem>(loop.subSystemList[p].subSystemList);
                    subs.RemoveAll(s => s.type == typeof(AfterLate) || s.type == typeof(Wake));
                    if (first) subs.Insert(0, new UnityEngine.LowLevel.PlayerLoopSystem { type = typeof(Wake), updateDelegate = WakeUp });
                    else subs.Add(new UnityEngine.LowLevel.PlayerLoopSystem { type = typeof(AfterLate), updateDelegate = Run });
                    loop.subSystemList[p].subSystemList = subs.ToArray();
                }
                UnityEngine.LowLevel.PlayerLoop.SetPlayerLoop(loop);
            }
            public static void Remove(MonoBehaviour who) { WakeUp(); calls.RemoveAll(c => c.who == who || c.who == null); }
            static void WakeUp()
            {
                foreach (var c in resting) if (c != null) c.enabled = true;
                resting.Clear();
            }
            static void Run()
            {
                for (int i = 0; i < calls.Count; i++)
                {
                    var c = calls[i];
                    if (c.who == null || !c.who.isActiveAndEnabled) continue;
                    c.what();
                    if (c.cam != null && c.cam.enabled) { c.cam.enabled = false; resting.Add(c.cam); }
                }
            }
        }

        /// <summary>The main view into a texture, waited for; the texture can
        /// change between frames (res:), and the display's own passes can be
        /// drawn after it (add:).</summary>
        [DefaultExecutionOrder(20000)]
        class ProbeView : MonoBehaviour
        {
            public Camera cam;
            public RenderTexture rt, screen;
            public Material blitMat;
            public bool blit, halation, mirrors;
            RenderTexture was, glow;
            bool held;
            public void Hold() { if (cam != null && !held) { was = cam.targetTexture; held = true; } }
            void OnEnable() => AfterLate.Add(this, Draw, cam);
            void OnDisable() { AfterLate.Remove(this); if (cam != null && held) cam.targetTexture = was; }
            void LateUpdate() { if (!AfterLate.Holds) Draw(); }
            void Draw()
            {
                if (cam == null || rt == null) return;
                Hold();
                if (cam.targetTexture != rt) cam.targetTexture = rt;
                // &mirrors=1 (12-22): a hidden run draws no camera of its own accord, so a cockpit's mirrors stayed black in
                // every picture; here each one that is due is drawn first, by its own camera, as the window's frame draws it
                if (mirrors && Application.isBatchMode)
                    foreach (var c in Camera.allCameras)
                        if (c != cam && c.targetTexture != null && c.name.Contains("Mirror")) c.Render();
                long t0 = PerfClock.Now();
                cam.Render();
                // (the glow was built and thrown away: a new texture a frame, and never in the picture)
                if (glow != null) { glow.Release(); Destroy(glow); glow = null; }
                if (halation) glow = Halation.BuildNow(rt);
                Texture last = rt;
                if (blit && blitMat != null && screen != null) { Halation.Apply(blitMat, glow); Graphics.Blit(rt, screen, blitMat); last = screen; }
                PerfClock.Add(PerfClock.Slot.OffscreenCpu, t0);
                t0 = PerfClock.Now();
                var req = AsyncGPUReadback.Request(last, 0, 0, 1, 0, 1, 0, 1, TextureFormat.RGBA32, null);
                req.WaitForCompletion();
                PerfClock.Add(PerfClock.Slot.OffscreenGpu, t0);
            }

            /// <summary>The view as a picture: with add:blit on, as the player's screen shows it (the display's film
            /// grade, FXAA and, with add:halation, the glow round lights), else the bare render.</summary>
            public byte[] Snap(int maxW, bool png = false)
            {
                int w = Mathf.Min(maxW, rt.width), h = Mathf.Max(16, Mathf.RoundToInt(rt.height * (w / (float)rt.width)));
                var small = RenderTexture.GetTemporary(w, h, 0, rt.format);
                Graphics.Blit(blit && blitMat != null && screen != null ? screen : rt, small);
                var prev = RenderTexture.active;
                RenderTexture.active = small;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(small);
                var jpg = png ? tex.EncodeToPNG() : tex.EncodeToJPG(90);
                Destroy(tex);
                return jpg;
            }
        }

        /// <summary>The window's own picture (an on-screen probe's snap), as a PNG.</summary>
        IEnumerator ScreenSnap(string name)
        {
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            var png = tex.EncodeToPNG();
            Destroy(tex);
            PSXPerfTour_Post(name, png, png.Length);
        }

        class ProbeOp { public System.Action on, off; public string what; }
        class ProbeVariant { public string name; public List<ProbeOp> ops = new List<ProbeOp>(); public bool snap; }

        // what a block's frames record
        const int PM_FRAME = 0, PM_CALL = 1, PM_WAIT = 2, PM_LATE = 3, PM_REFL = 4, PM_TRIS = 5, PM_SETPASS = 6, PM_UPD = 7, PM_FIX = 8, PM_SHADOW = 9,
                  PM_GPU = 10, PM_RT = 11, PM_REND = 12, PM_SRP = 13, PM_STD = 14, PM_N = 15;
        static readonly string[] PmNames = { "frame", "viewcall", "gpuwait", "late", "carrefl", "trisM", "setpass", "upd", "fixed", "shadowcpu", "gpuFT", "renderthreadFT", "rendersubmit", "srpdraws", "stddraws" };
        readonly FrameTiming[] probeFt = new FrameTiming[1];

        /// <summary>The default variants: every feature of the frame once.</summary>
        const string DefaultProbe =
            "res75=res:0.75;res50=res:0.5;res25=res:0.25;" +
            "nothing=layer:all;" +
            "noDefault=layer:0;noRoad=layer:8;noSolid=layer:9;noFoliage=layer:10;noHorizon=layer:11;noWater=layer:4;noWeather=layer:1;" +
            "noSSAO=feat:ScreenSpaceAmbientOcclusion;noPostFeature=feat:SpeedBlur;" +
            "noOpaqueTex=urp:opaque;noDepthTex=urp:depth;" +
            "noSunShadows=set:SunShadows.ForceOff:1;" +
            "noCarRefl=comp:CarReflections;" +
            "noFarCanopy=g:_PSXFarCanopyOff:1;" +
            "cloudsPaused=set:VolumetricClouds.Paused:1;" +
            "aniso0=q:aniso:0;mipHalf=q:mip:1;" +
            "plusBlit=add:blit;plusHalation=add:halation";

        static System.Type FindType(string name)
        {
            foreach (var ns in new[] { "PSXRacing.", "PSXRacing.City.", "PSXRacing.LifeSim.", "" })
            {
                var t = System.Type.GetType(ns + name);
                if (t != null) return t;
            }
            foreach (var asm in System.AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = asm.GetType("PSXRacing." + name) ?? asm.GetType(name);
                if (t != null) return t;
            }
            return null;
        }

        static object ParseAs(System.Type t, string v)
        {
            var ci = CultureInfo.InvariantCulture;
            if (t == typeof(bool)) return v != "0" && !string.Equals(v, "false", System.StringComparison.OrdinalIgnoreCase);
            if (t == typeof(int)) return int.Parse(v, ci);
            if (t == typeof(float)) return float.Parse(v, ci);
            if (t == typeof(double)) return double.Parse(v, ci);
            if (t.IsEnum) return System.Enum.ToObject(t, int.Parse(v, ci));
            if (t == typeof(string)) return v;
            return null;
        }

        static int LayerMaskOf(string list)
        {
            if (list == "all") return ~0;
            int m = 0;
            foreach (var s in list.Split('.')) if (int.TryParse(s, out int l) && l >= 0 && l < 32) m |= 1 << l;
            return m;
        }

        ProbeOp MakeOp(string spec, ProbeView view, List<RenderTexture> made)
        {
            var f = spec.Split(':');
            string kind = f[0].Trim();
            string A(int i) => i < f.Length ? f[i].Trim() : "";
            var ci = CultureInfo.InvariantCulture;
            const BindingFlags SF = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            switch (kind)
            {
                case "res":
                {
                    if (!float.TryParse(A(1), NumberStyles.Float, ci, out float s) || s <= 0f) return null;
                    var full = view.rt;
                    int w = Mathf.Max(16, Mathf.RoundToInt(full.width * s) & ~1), h = Mathf.Max(16, Mathf.RoundToInt(full.height * s));
                    var small = new RenderTexture(w, h, PlatformProfile.PC ? 32 : 24, RenderTextureFormat.Default) { antiAliasing = 1, name = "PerfProbe" + w };
                    small.Create();
                    made.Add(small);
                    return new ProbeOp { what = "view " + w + "x" + h, on = () => view.rt = small, off = () => view.rt = full };
                }
                case "set":
                {
                    string cm = A(1); int dot = cm.LastIndexOf('.');
                    if (dot <= 0) return null;
                    var type = FindType(cm.Substring(0, dot));
                    string mn = cm.Substring(dot + 1);
                    var fi = type?.GetField(mn, SF);
                    var pi = fi == null ? type?.GetProperty(mn, SF) : null;
                    if (fi == null && (pi == null || !pi.CanWrite || !pi.CanRead)) { Say("probe: no static " + cm); return null; }
                    var mt = fi != null ? fi.FieldType : pi.PropertyType;
                    object val = ParseAs(mt, A(2));
                    if (val == null) { Say("probe: cannot set a " + mt.Name + " (" + cm + ")"); return null; }
                    object was = null;
                    return new ProbeOp
                    {
                        what = cm + "=" + A(2),
                        on = () => { was = fi != null ? fi.GetValue(null) : pi.GetValue(null); if (fi != null) fi.SetValue(null, val); else pi.SetValue(null, val); },
                        off = () => { if (was == null) return; if (fi != null) fi.SetValue(null, was); else pi.SetValue(null, was); },
                    };
                }
                case "g":
                {
                    int id = Shader.PropertyToID(A(1));
                    if (!float.TryParse(A(2), NumberStyles.Float, ci, out float v)) return null;
                    float was = 0f;
                    return new ProbeOp { what = A(1) + "=" + A(2), on = () => { was = Shader.GetGlobalFloat(id); Shader.SetGlobalFloat(id, v); }, off = () => Shader.SetGlobalFloat(id, was) };
                }
                case "layer":
                case "only":
                {
                    int m = LayerMaskOf(A(1));
                    bool only = kind == "only";
                    int was = 0;
                    var cam = view.cam;
                    return new ProbeOp { what = kind + " " + A(1), on = () => { was = cam.cullingMask; cam.cullingMask = only ? (was & m) : (was & ~m); }, off = () => cam.cullingMask = was };
                }
                case "feat":
                {
                    var feats = new List<ScriptableRendererFeature>();
                    var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
                    var list = urp == null ? null : typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(urp) as ScriptableRendererData[];
                    if (list != null)
                        foreach (var data in list)
                            if (data != null)
                                foreach (var rf in data.rendererFeatures)
                                    if (rf != null && (rf.name.Contains(A(1)) || rf.GetType().Name.Contains(A(1)))) feats.Add(rf);
                    if (feats.Count == 0) { Say("probe: no renderer feature " + A(1)); return null; }
                    var was = new bool[feats.Count];
                    return new ProbeOp
                    {
                        what = "feature " + A(1) + " x" + feats.Count,
                        on = () => { for (int i = 0; i < feats.Count; i++) { was[i] = feats[i].isActive; feats[i].SetActive(false); } },
                        off = () => { for (int i = 0; i < feats.Count; i++) feats[i].SetActive(was[i]); },
                    };
                }
                case "urp":
                {
                    var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
                    if (urp == null) return null;
                    string which = A(1);
                    bool was = false;
                    return new ProbeOp
                    {
                        what = "urp " + which + " off",
                        on = () =>
                        {
                            if (which == "opaque") { was = urp.supportsCameraOpaqueTexture; urp.supportsCameraOpaqueTexture = false; }
                            else if (which == "hdr") { was = urp.supportsHDR; urp.supportsHDR = false; }
                            else { was = urp.supportsCameraDepthTexture; urp.supportsCameraDepthTexture = false; }
                        },
                        off = () =>
                        {
                            if (which == "opaque") urp.supportsCameraOpaqueTexture = was;
                            else if (which == "hdr") urp.supportsHDR = was;
                            else urp.supportsCameraDepthTexture = was;
                        },
                    };
                }
                case "fs":
                case "rd":
                {
                    // fs:Feature:Field:value - a field of a renderer feature's settings object;
                    // rd:Member:value - a field or property of the renderer data itself (renderingMode, ...)
                    bool isFeat = kind == "fs";
                    string member = isFeat ? A(2) : A(1), value = isFeat ? A(3) : A(2);
                    const BindingFlags IF = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                    var targets = new List<object>(); var dirty = new List<ScriptableRendererData>();
                    var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
                    var list = urp == null ? null : typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", IF)?.GetValue(urp) as ScriptableRendererData[];
                    if (list != null)
                        foreach (var data in list)
                        {
                            if (data == null) continue;
                            if (!isFeat) { targets.Add(data); dirty.Add(data); continue; }
                            foreach (var rf in data.rendererFeatures)
                            {
                                if (rf == null || !(rf.name.Contains(A(1)) || rf.GetType().Name.Contains(A(1)))) continue;
                                var st = rf.GetType().GetField("m_Settings", IF)?.GetValue(rf);
                                if (st != null) { targets.Add(st); dirty.Add(data); }
                            }
                        }
                    if (targets.Count == 0) { Say("probe: nothing to set for " + spec); return null; }
                    var tt = targets[0].GetType();
                    FieldInfo tf = null; PropertyInfo tp = null;
                    for (var ty = tt; ty != null && tf == null && tp == null; ty = ty.BaseType) { tf = ty.GetField(member, IF | BindingFlags.DeclaredOnly); if (tf == null) tp = ty.GetProperty(member, IF | BindingFlags.DeclaredOnly); }
                    if (tf == null && (tp == null || !tp.CanWrite)) { Say("probe: no member " + member + " on " + tt.Name); return null; }
                    var mt2 = tf != null ? tf.FieldType : tp.PropertyType;
                    object val2 = ParseAs(mt2, value);
                    if (val2 == null) { Say("probe: cannot set a " + mt2.Name); return null; }
                    var was2 = new object[targets.Count];
                    return new ProbeOp
                    {
                        what = (isFeat ? A(1) + "." : "renderer.") + member + "=" + value,
                        on = () => { for (int i = 0; i < targets.Count; i++) { was2[i] = tf != null ? tf.GetValue(targets[i]) : tp.GetValue(targets[i]); if (tf != null) tf.SetValue(targets[i], val2); else tp.SetValue(targets[i], val2); } foreach (var d in dirty) d.SetDirty(); },
                        off = () => { for (int i = 0; i < targets.Count; i++) { if (tf != null) tf.SetValue(targets[i], was2[i]); else tp.SetValue(targets[i], was2[i]); } foreach (var d in dirty) d.SetDirty(); },
                    };
                }
                case "comp":
                {
                    var type = FindType(A(1));
                    if (type == null) { Say("probe: no type " + A(1)); return null; }
                    var hit = new List<Behaviour>();
                    return new ProbeOp
                    {
                        what = "components " + A(1),
                        on = () =>
                        {
                            hit.Clear();
                            foreach (var o in FindObjectsByType(type, FindObjectsSortMode.None))
                                if (o is Behaviour b && b.enabled) { b.enabled = false; hit.Add(b); }
                        },
                        off = () => { foreach (var b in hit) if (b != null) b.enabled = true; },
                    };
                }
                // (farskyprobe 12-25) farsky:old | farsky:walls = the city's far skyline as before farcopies-1225 (old), or with the towers' cure
                // alone (walls), built beside the live one and put in its place: what the cures cost, in one run. The variant is the OLD one: a
                // minus says the new one costs that much more
                case "farsky":
                {
                    var world = City.CityWorld.Active;
                    var live = world != null ? world.Skyline : null;
                    var matFor = typeof(City.CityWorld).GetMethod("MatFor", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                    var slotOf = typeof(City.CityWorld).GetProperty("Skyline");
                    if (live == null || matFor == null || slotOf == null) { Say("probe: no far skyline here"); return null; }
                    bool walls = City.CitySkyline.SameWalls, flats = City.CitySkyline.SameFlats;
                    City.CitySkyline other = null;
                    try
                    {
                        City.CitySkyline.SameWalls = A(1) == "walls"; City.CitySkyline.SameFlats = false;
                        other = City.CitySkyline.Create(world.transform, world.Map, City.CityWorld.SharedTrims, slot => (Material)matFor.Invoke(world, new object[] { slot }));
                    }
                    finally { City.CitySkyline.SameWalls = walls; City.CitySkyline.SameFlats = flats; }
                    if (other == null) { Say("probe: the old far skyline was not made"); return null; }
                    other.gameObject.SetActive(false);
                    void Stand(City.CitySkyline up, City.CitySkyline down) { slotOf.SetValue(world, up); up.gameObject.SetActive(true); down.gameObject.SetActive(false); up.LiveVersion++; }
                    Say("probe: far skyline now " + live.Triangles + " triangles, " + A(1) + " " + other.Triangles);
                    return new ProbeOp { what = "far skyline " + A(1) + " (" + other.Triangles + " triangles, now " + live.Triangles + ")", on = () => Stand(other, live), off = () => Stand(live, other) };
                }
                case "go":
                {
                    var go = GameObject.Find(A(1));
                    if (go == null) { Say("probe: no object " + A(1)); return null; }
                    return new ProbeOp { what = "object " + A(1), on = () => go.SetActive(false), off = () => go.SetActive(true) };
                }
                case "rend":
                {
                    string token = A(1);
                    var hit = new List<Renderer>();
                    var mats = new List<Material>();
                    return new ProbeOp
                    {
                        what = "renderers of " + token,
                        on = () =>
                        {
                            hit.Clear();
                            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                            {
                                if (r == null || r.forceRenderingOff || !r.enabled) continue;
                                r.GetSharedMaterials(mats);
                                bool any = false;
                                foreach (var m in mats) if (m != null && m.shader != null && m.shader.name.Contains(token)) { any = true; break; }
                                if (any) { r.forceRenderingOff = true; hit.Add(r); }
                            }
                        },
                        off = () => { foreach (var r in hit) if (r != null) r.forceRenderingOff = false; },
                    };
                }
                case "kw":
                case "nkw":
                {
                    string k = A(1); bool want = kind == "kw"; bool was = false;
                    return new ProbeOp
                    {
                        what = (want ? "keyword " : "no keyword ") + k,
                        on = () => { was = Shader.IsKeywordEnabled(k); if (want) Shader.EnableKeyword(k); else Shader.DisableKeyword(k); },
                        off = () => { if (was) Shader.EnableKeyword(k); else Shader.DisableKeyword(k); },
                    };
                }
                case "q":
                {
                    string what = A(1);
                    if (!float.TryParse(A(2), NumberStyles.Float, ci, out float v)) return null;
                    float was = 0f;
                    if (what == "aniso") return new ProbeOp { what = "aniso " + v, on = () => { was = (int)QualitySettings.anisotropicFiltering; QualitySettings.anisotropicFiltering = (AnisotropicFiltering)(int)v; }, off = () => QualitySettings.anisotropicFiltering = (AnisotropicFiltering)(int)was };
                    if (what == "mip") return new ProbeOp { what = "mip limit " + v, on = () => { was = QualitySettings.globalTextureMipmapLimit; QualitySettings.globalTextureMipmapLimit = (int)v; }, off = () => QualitySettings.globalTextureMipmapLimit = (int)was };
                    if (what == "lod") return new ProbeOp { what = "lod bias " + v, on = () => { was = QualitySettings.lodBias; QualitySettings.lodBias = v; }, off = () => QualitySettings.lodBias = was };
                    return null;
                }
                case "add":
                {
                    if (A(1) == "blit")
                    {
                        if (view.blitMat == null || view.screen == null) { Say("probe: no display material to blit with"); return null; }
                        return new ProbeOp { what = "+ display blit", on = () => view.blit = true, off = () => view.blit = false };
                    }
                    if (A(1) == "halation") return new ProbeOp { what = "+ halation glow", on = () => view.halation = true, off = () => view.halation = false };
                    return null;
                }
            }
            Say("probe: unknown op " + spec);
            return null;
        }

        static float Median(List<float> v)
        {
            if (v.Count == 0) return 0f;
            v.Sort();
            return (v.Count & 1) == 1 ? v[v.Count / 2] : 0.5f * (v[v.Count / 2 - 1] + v[v.Count / 2]);
        }

        // the block being measured (read by the frame callback)
        List<float>[] probeInto;
        ProfilerRecorderPair probeCounters;

        struct ProfilerRecorderPair
        {
            public Unity.Profiling.ProfilerRecorder tris, setPass, srp, std;   // (srpbatch-1221: draws through the SRP batcher, and draws paid in full)
        }

        int capResets;

        void ProbeFrame(double frameMs, double outsideMs)
        {
            if (Application.targetFrameRate != -1 || QualitySettings.vSyncCount != 0)
            {
                capResets++;
                Application.targetFrameRate = -1;
                QualitySettings.vSyncCount = 0;
            }
            var into = probeInto;
            if (into == null) return;
            into[PM_FRAME].Add((float)frameMs);
            into[PM_CALL].Add((float)PerfClock.Slots[(int)PerfClock.Slot.OffscreenCpu]);
            into[PM_WAIT].Add((float)PerfClock.Slots[(int)PerfClock.Slot.OffscreenGpu]);
            into[PM_LATE].Add(Sys(iLate));
            into[PM_REFL].Add((float)PerfClock.Slots[(int)PerfClock.Slot.CarReflect]);
            into[PM_TRIS].Add(probeCounters.tris.Valid ? probeCounters.tris.LastValue / 1e6f : 0f);
            into[PM_SETPASS].Add(probeCounters.setPass.Valid ? probeCounters.setPass.LastValue : 0f);
            into[PM_SRP].Add(probeCounters.srp.Valid ? probeCounters.srp.LastValue : 0f);
            into[PM_STD].Add(probeCounters.std.Valid ? probeCounters.std.LastValue : 0f);
            into[PM_UPD].Add(Sys(iUpd));
            float fix = 0f; foreach (int k in iFix) fix += Sys(k);
            into[PM_FIX].Add(fix);
            into[PM_SHADOW].Add((float)PerfClock.Slots[(int)PerfClock.Slot.SunShadowMaps]);
            // Unity's own timing (a few frames late; none without Frame Timing Stats in the player)
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, probeFt) > 0 && probeFt[0].gpuFrameTime > 0.0)
            {
                into[PM_GPU].Add((float)probeFt[0].gpuFrameTime);
                into[PM_RT].Add((float)probeFt[0].cpuRenderThreadFrameTime);
            }
            into[PM_REND].Add(Sys(iRend));
        }

        static List<float>[] NewBlock()
        {
            var b = new List<float>[PM_N];
            for (int i = 0; i < PM_N; i++) b[i] = new List<float>(64);
            return b;
        }

        /// <summary>The median and the worst tenth of a block's frames: the whole frame, the processor's share (all but the wait
        /// for the picture) and that wait (the graphics card and the render thread behind it).</summary>
        static string Times(List<float>[] b)
        {
            var cpu = new List<float>();
            for (int i = 0; i < b[PM_FRAME].Count && i < b[PM_WAIT].Count; i++) cpu.Add(b[PM_FRAME][i] - b[PM_WAIT][i]);
            string T(List<float> v)
            {
                if (v.Count == 0) return "-";
                var s = new List<float>(v); s.Sort();
                return s[s.Count / 2].ToString("0.0", CultureInfo.InvariantCulture) + "/" + s[Mathf.Min(s.Count - 1, s.Count * 9 / 10)].ToString("0.0", CultureInfo.InvariantCulture);
            }
            return "frame " + T(b[PM_FRAME]) + " processor " + T(cpu) + " graphics " + T(b[PM_WAIT]) + (b[PM_GPU].Count > 0 ? " (Unity's own GPU time " + T(b[PM_GPU]) + ")" : "") + " n " + b[PM_FRAME].Count;
        }

        /// <summary>A renderer's name without its number (the census' parts).</summary>
        static string PartName(string n)
        {
            int e = n.Length;
            while (e > 1 && (char.IsDigit(n[e - 1]) || n[e - 1] == '_' || n[e - 1] == ' ' || n[e - 1] == '-' || n[e - 1] == ')' || n[e - 1] == '(')) e--;
            return n.Substring(0, e);
        }

        /// <summary>
        /// THE CENSUS (&amp;census=1): what stands inside a view, counted from the
        /// scene itself - every enabled MeshRenderer and SkinnedMeshRenderer
        /// whose bounds touch the view's frustum, with its mesh's triangles -
        /// by layer and by top-level object, and the heaviest renderers. For
        /// the driver's camera (its own far plane and per-layer distances) and
        /// for the car-reflection probe's six 90-degree views (220 m), whose
        /// cost no counter splits. It does not see what is drawn without a
        /// renderer (the mesh forest's and the city trees' indirect lists).
        /// </summary>
        string Census(Camera cam)
        {
            var sb = new StringBuilder();
            var meshTris = new Dictionary<Mesh, int>();
            int Tris(Mesh m)
            {
                if (m == null) return 0;
                if (meshTris.TryGetValue(m, out int t)) return t;
                long n = 0;
                for (int s = 0; s < m.subMeshCount; s++) n += m.GetIndexCount(s) / 3;
                meshTris[m] = (int)n;
                return (int)n;
            }
            var rends = new List<(Renderer r, int tris, int mats)>();
            // (perf-1221: the DontSave objects too - the far city's whole 360-degree meshes stood in no census)
            foreach (var r in Resources.FindObjectsOfTypeAll<Renderer>())
            {
                if (r == null || !r.gameObject.scene.IsValid() || !r.enabled || r.forceRenderingOff || !r.gameObject.activeInHierarchy) continue;
                Mesh m = null;
                if (r is MeshRenderer) { var mf = r.GetComponent<MeshFilter>(); m = mf != null ? mf.sharedMesh : null; }
                else if (r is SkinnedMeshRenderer smr) m = smr.sharedMesh;
                else continue;
                int t = Tris(m);
                if (t > 0) rends.Add((r, t, r.sharedMaterials.Length));
            }
            string Root(Transform t)
            {
                // the top-level object, and one level under a streamed or generated parent
                var chain = new List<string>();
                for (var x = t; x != null; x = x.parent) chain.Add(x.name);
                chain.Reverse();
                return chain.Count > 1 ? chain[0] + "/" + chain[1] : chain[0];
            }
            void View(string title, Matrix4x4[] vps, Vector3 eye, float[] layerFar, int mask, int views)
            {
                var byLayer = new long[32]; var byLayerN = new int[32]; var byLayerMats = new int[32];
                var byRoot = new Dictionary<string, long>();
                var top = new List<(long tris, string name, float dist, int layer)>();
                // (perf-1221) by the part's own name: how many, how many draws, and how large on a 2,054-line screen -
                // what a draw distance for small parts could save, and where it would show
                var byPart = new Dictionary<string, float[]>();
                float pxPerRad = 2054f / (2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad));
                var planes = new Plane[6];
                long all = 0; int allN = 0, allMats = 0;
                foreach (var vp in vps)
                {
                    GeometryUtility.CalculateFrustumPlanes(vp, planes);
                    foreach (var e in rends)
                    {
                        int layer = e.r.gameObject.layer;
                        if ((mask & (1 << layer)) == 0) continue;
                        var b = e.r.bounds;
                        if (!GeometryUtility.TestPlanesAABB(planes, b)) continue;
                        float dist = Mathf.Sqrt(b.SqrDistance(eye));
                        if (layerFar != null && layerFar[layer] > 0f && dist > layerFar[layer]) continue;
                        all += e.tris; allN++; allMats += e.mats;
                        byLayer[layer] += e.tris; byLayerN[layer]++; byLayerMats[layer] += e.mats;
                        string root = Root(e.r.transform);
                        byRoot.TryGetValue(root, out long was); byRoot[root] = was + e.tris;
                        top.Add((e.tris, e.r.name + " <" + root + ">", dist, layer));
                        string part = PartName(e.r.name);
                        if (!byPart.TryGetValue(part, out var pt)) byPart[part] = pt = new float[9];
                        float px = dist < 1f ? 1e6f : 2f * b.extents.magnitude / dist * pxPerRad;
                        pt[0]++; pt[1] += e.mats; pt[2] += e.tris;
                        if (dist > 200f) { pt[3]++; pt[4] += e.mats; }
                        if (dist > 500f) { pt[5]++; pt[6] += e.mats; }
                        if (px < 16f) { pt[7]++; pt[8] += e.mats; }
                    }
                }
                sb.AppendLine($"{title}: {all / (float)views / 1e6f:0.00} M triangles, {allN / (float)views:0} renderers, {allMats / (float)views:0} material slots a view ({views} view(s))");
                for (int l = 0; l < 32; l++)
                    if (byLayerN[l] > 0) sb.AppendLine($"   layer {l,2} {LayerMask.LayerToName(l),-14} {byLayer[l] / (float)views / 1e6f,6:0.000} M tris  {byLayerN[l] / (float)views,6:0} renderers  {byLayerMats[l] / (float)views,6:0} slots");
                var roots = new List<KeyValuePair<string, long>>(byRoot);
                roots.Sort((a, b) => b.Value.CompareTo(a.Value));
                for (int i = 0; i < roots.Count && i < 14; i++) sb.AppendLine($"   under {roots[i].Key,-44} {roots[i].Value / (float)views / 1e6f,6:0.000} M tris a view");
                var parts = new List<KeyValuePair<string, float[]>>(byPart);
                parts.Sort((a, b) => b.Value[1].CompareTo(a.Value[1]));
                sb.AppendLine("   by part name (all views): renderers / draws / k tris | past 200 m: renderers / draws | past 500 m | smaller than 16 px of 2054 lines");
                for (int i = 0; i < parts.Count && i < 30; i++)
                {
                    var v = parts[i].Value;
                    sb.AppendLine($"   part {parts[i].Key,-26} {v[0],5:0} /{v[1],5:0} /{v[2] / 1000f,7:0} | {v[3],5:0} /{v[4],5:0} | {v[5],5:0} /{v[6],5:0} | {v[7],5:0} /{v[8],5:0}");
                }
                top.Sort((a, b) => b.tris.CompareTo(a.tris));
                for (int i = 0; i < top.Count && i < 12; i++) sb.AppendLine($"   heavy {top[i].tris / 1e3f,7:0.0} k  {top[i].dist,5:0} m  layer {top[i].layer,2}  {top[i].name}");
            }
            // the driver's view
            View("DRIVER'S VIEW (far " + cam.farClipPlane.ToString("0") + " m)", new[] { cam.projectionMatrix * cam.worldToCameraMatrix },
                 cam.transform.position, cam.layerCullDistances, cam.cullingMask, 1);
            // the reflection probe's six views from the car's roof
            if (car != null)
            {
                Vector3 eye = car.transform.position + car.transform.up * 1.15f;
                var proj = Matrix4x4.Perspective(90f, 1f, 0.3f, 220f);
                var dirs = new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
                var ups = new[] { Vector3.up, Vector3.up, Vector3.back, Vector3.forward, Vector3.up, Vector3.up };
                var vps = new Matrix4x4[6];
                for (int i = 0; i < 6; i++)
                {
                    var view = Matrix4x4.TRS(eye, Quaternion.LookRotation(dirs[i], ups[i]), Vector3.one).inverse;
                    view.SetRow(2, -view.GetRow(2));   // a view matrix looks down -z
                    vps[i] = proj * view;
                }
                View("REFLECTION PROBE (six views, 220 m), average of the six", vps, eye, null, cam.cullingMask & ~((1 << 5) | (1 << 1)), 6);
            }
            return sb.ToString();
        }

        /// <summary>The probe at the place the car is (parked, or driven by
        /// the AI the caller attached). <paramref name="id"/> names the files.</summary>
        IEnumerator Probe(string id)
        {
            var cam = Camera.main;
            if (cam == null) { Say("PROBE " + id + ": no main camera"); yield break; }
            if ((Request() ?? "").Contains("census=1"))
            {
                string cs = "";
                try { cs = Census(cam); } catch (System.Exception e) { cs = "census failed: " + e.Message; }
                Post(id + "_census.txt", cs);
                Say("CENSUS " + id + " written");
            }
            // &onscreen=1: the frame as the window draws it (every camera, the display's blit, the present),
            // measured by its own time and Unity's GPU time - no texture, no wait. A switch then shows on
            // whichever of the main thread and the GPU bounds the frame.
            bool onscreen = (Request() ?? "").Contains("onscreen=1");
            int reps = 4, settle = onscreen ? 10 : 3, frames = onscreen ? 24 : 8;
            if (!string.IsNullOrEmpty(probeCfg))
            {
                var c = probeCfg.Split(',');
                if (c.Length > 0) int.TryParse(c[0], out reps);
                if (c.Length > 1) int.TryParse(c[1], out settle);
                if (c.Length > 2) int.TryParse(c[2], out frames);
                reps = Mathf.Clamp(reps, 1, 40); settle = Mathf.Clamp(settle, 1, 60); frames = Mathf.Clamp(frames, 2, 240);
            }
            // the view: offscreen=WxH, or the owner's screen
            int ow = 3832, oh = 2054;
            if (!string.IsNullOrEmpty(offscreenArg))
            {
                var wh = offscreenArg.ToLowerInvariant().Split('x');
                if (wh.Length == 2) { int.TryParse(wh[0], out ow); int.TryParse(wh[1], out oh); }
            }
            ow = Mathf.Clamp(ow, 64, 8192); oh = Mathf.Clamp(oh, 64, 8192);
            var made = new List<RenderTexture>();
            var full = new RenderTexture(ow, oh, PlatformProfile.PC ? 32 : 24, RenderTextureFormat.Default) { antiAliasing = 1, name = "PerfProbeFull" };
            full.Create(); made.Add(full);
            var screen = new RenderTexture(ow, oh, 0, RenderTextureFormat.Default) { antiAliasing = 1, name = "PerfProbeScreen" };
            screen.Create(); made.Add(screen);
            var holder = new GameObject("PerfTourProbe");
            holder.SetActive(false);
            var view = holder.AddComponent<ProbeView>();
            view.cam = cam; view.rt = full; view.screen = screen;
            view.mirrors = (Request() ?? "").Contains("mirrors=1");
            var outp = cam.GetComponent<PSXCameraOutput>();
            if (outp != null && outp.display != null) view.blitMat = outp.display.material;
            if (onscreen) { view.enabled = false; ow = Screen.width; oh = Screen.height; full.Release(); screen.Release(); }
            else view.Hold();
            holder.SetActive(true);

            // the variants
            var vars = new List<ProbeVariant>();
            foreach (var raw in (string.IsNullOrEmpty(pvArg) ? DefaultProbe : pvArg.Replace("default", DefaultProbe)).Split(';'))
            {
                string s = raw.Trim();
                if (s.Length == 0) continue;
                int eq = s.IndexOf('=');
                if (eq <= 0) continue;
                var pv = new ProbeVariant { name = s.Substring(0, eq) };
                foreach (var os in s.Substring(eq + 1).Split(','))
                {
                    if (os.Trim() == "snap") { pv.snap = true; continue; }
                    if (onscreen && (os.Trim().StartsWith("res:") || os.Trim().StartsWith("add:"))) continue;   // (they need the offscreen view)
                    var op = MakeOp(os.Trim(), view, made);
                    if (op != null) pv.ops.Add(op);
                }
                if (pv.ops.Count > 0) vars.Add(pv); else Say("probe: variant " + pv.name + " has no usable op");
            }

            Alloc();
            probeCounters.tris = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Triangles Count");
            probeCounters.setPass = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "SetPass Calls Count");
            probeCounters.srp = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "SRP Batcher Draw Calls Count");
            probeCounters.std = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Standard Draw Calls Count");
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            // warm: the first maps, the clouds' history, the reflection set
            for (int i = 0; i < 90; i++) yield return null;
            // &freeze=1: the clock stopped (wind, water, traffic, the clouds' drift) so that a picture
            // drawn twice is the same picture - the snaps (lossless, full size) then differ only by the switch
            bool freeze = (Request() ?? "").Contains("freeze=1");
            float wasScale = Time.timeScale; bool wasPaused = VolumetricClouds.Paused;
            // &clock=90: stopped at exactly that second of the game's time, so that two RUNS (two versions of the game) can be
            // laid over each other: wind, water and waves then stand alike. The clouds, the rain and the car's paint do not.
            if (freeze && float.TryParse(ShotLink.Query(Request() ?? "", "clock") ?? "", NumberStyles.Float, CultureInfo.InvariantCulture, out float at))
            {
                while (at - Time.time > 0.0005f) { float left = at - Time.time; Time.captureDeltaTime = left > 0.2f ? 0.1f : left; yield return null; }
                Time.captureDeltaTime = 0f;
                Say($"PROBE {id}: the clock stopped at {Time.time:0.00000} s (asked for {at})");
            }
            if (freeze) { Time.timeScale = 0f; VolumetricClouds.Paused = true; for (int i = 0; i < 12; i++) yield return null; }
            var pcity = City.CityWorld.Active;
            if (freeze && pcity != null && car != null)
            {
                // (12-23: pictures that are to match to the pixel wait until the city round the car has all stood up)
                float w0 = Time.realtimeSinceStartup;
                for (int calm = 0; calm < 25 && Time.realtimeSinceStartup - w0 < 420f;) { yield return null; calm = CityUp(pcity, car.transform.position) ? calm + 1 : 0; }
                Say($"PROBE {id}: {(CityUp(pcity, car.transform.position) ? "the city all up" : "STILL LOADING")} after {Time.realtimeSinceStartup - w0:0.0} s, {pcity.LiveTiles} tiles, {(City.CityMeshTrees.Instance != null ? City.CityMeshTrees.Instance.LivePlants() : 0)} plants");
            }
            PerfClock.FrameDone = ProbeFrame;

            // the baseline alone first: its level and its own noise
            var baseAll = NewBlock();
            probeInto = null;
            for (int i = 0; i < settle; i++) yield return null;
            probeInto = baseAll;
            for (int i = 0; i < frames * 6; i++) yield return null;
            probeInto = null;
            if (!onscreen)
            {
                var basePng = view.Snap(freeze ? 8192 : 1916, freeze);
                PSXPerfTour_Post(tag + "_" + id + "_probe_base." + (freeze ? "png" : "jpg"), basePng, basePng.Length);
                if (freeze)
                {
                    // the same picture again: what two draws of one thing differ by (the noise floor)
                    for (int i = 0; i < 6; i++) yield return null;
                    var again = view.Snap(8192, true);
                    PSXPerfTour_Post(tag + "_" + id + "_probe_base2.png", again, again.Length);
                }
            }
            else if (freeze)
            {
                yield return ScreenSnap(tag + "_" + id + "_probe_base.png");
                for (int i = 0; i < 6; i++) yield return null;
                yield return ScreenSnap(tag + "_" + id + "_probe_base2.png");
            }

            var ci = CultureInfo.InvariantCulture;
            var table = new StringBuilder();
            var csv = new StringBuilder("variant,what,metric,base,variant_value,delta,delta_sd,reps\n");
            var p = car != null ? car.transform.position : cam.transform.position;
            table.AppendLine($"PROBE {id} mode {probeArg}{(onscreen ? " ON SCREEN" : " offscreen")} view {ow}x{oh} {ChaseCamera.Current} at {p.x:0},{p.z:0}; {reps} x ({settle} settle + {frames} frames) each way; hour {(RaceHandoff.TimeOfDayIndex >= 0 && RaceHandoff.TimeOfDayIndex < TimeOfDay.All.Length ? TimeOfDay.All[RaceHandoff.TimeOfDayIndex].name : "?")} weather {Seasons.CurrentWeather}");
            float[] b0 = new float[PM_N];
            for (int m = 0; m < PM_N; m++) b0[m] = Median(baseAll[m]);
            var fm = baseAll[PM_FRAME]; fm.Sort();
            table.AppendLine($"BASE  frame {b0[PM_FRAME]:0.00} ms (p10 {fm[fm.Count / 10]:0.00} p90 {fm[fm.Count * 9 / 10]:0.00}) = view call {b0[PM_CALL]:0.00} + gpu wait {b0[PM_WAIT]:0.00} + rest {b0[PM_FRAME] - b0[PM_CALL] - b0[PM_WAIT]:0.00} (late scripts {b0[PM_LATE]:0.00} incl. car reflections {b0[PM_REFL]:0.00} and the view; update {b0[PM_UPD]:0.00}; fixed {b0[PM_FIX]:0.00}; shadow maps cpu {b0[PM_SHADOW]:0.00}); triangles {b0[PM_TRIS]:0.00} M set-pass {b0[PM_SETPASS]:0} draws batched {b0[PM_SRP]:0} + in full {b0[PM_STD]:0}");
            table.AppendLine($"      Unity timing: GPU {b0[PM_GPU]:0.00} ms, render thread {b0[PM_RT]:0.00} ms, render submit (main thread) {b0[PM_REND]:0.00} ms");
            table.AppendLine("variant              | d frame ms (sd) | d view call | d gpu wait (sd) | d late | d GPU(Unity) | d submit | tris M      | set-pass    | what");

            foreach (var pv in vars)
            {
                var dFrame = new List<float>(); var dCall = new List<float>(); var dWait = new List<float>(); var dLate = new List<float>();
                var onAll = NewBlock(); var offAll = NewBlock();
                byte[] snap = null;
                for (int r = 0; r < reps; r++)
                {
                    // variant applied
                    foreach (var op in pv.ops) { try { op.on(); } catch (System.Exception e) { Say("probe: " + pv.name + " on: " + e.Message); } }
                    if (freeze) PictureClock.Settle(1f, "the probe");   // (a stopped clock keeps the paint's panorama: made anew at each flip)
                    var onB = NewBlock();
                    probeInto = null;
                    for (int i = 0; i < settle; i++) yield return null;
                    probeInto = onB;
                    for (int i = 0; i < frames; i++) yield return null;
                    probeInto = null;
                    if (pv.snap && r == 0 && !onscreen) snap = view.Snap(freeze ? 8192 : 1916, freeze);
                    if (pv.snap && r == 0 && onscreen) yield return ScreenSnap(tag + "_" + id + "_probe_" + pv.name + ".png");
                    // back to the baseline
                    for (int k = pv.ops.Count - 1; k >= 0; k--) { try { pv.ops[k].off(); } catch (System.Exception e) { Say("probe: " + pv.name + " off: " + e.Message); } }
                    if (freeze) PictureClock.Settle(1f, "the probe");
                    var offB = NewBlock();
                    for (int i = 0; i < settle; i++) yield return null;
                    probeInto = offB;
                    for (int i = 0; i < frames; i++) yield return null;
                    probeInto = null;
                    dFrame.Add(Median(onB[PM_FRAME]) - Median(offB[PM_FRAME]));
                    dCall.Add(Median(onB[PM_CALL]) - Median(offB[PM_CALL]));
                    dWait.Add(Median(onB[PM_WAIT]) - Median(offB[PM_WAIT]));
                    dLate.Add(Median(onB[PM_LATE]) - Median(offB[PM_LATE]));
                    for (int m = 0; m < PM_N; m++) { onAll[m].AddRange(onB[m]); offAll[m].AddRange(offB[m]); }
                }
                if (snap != null) PSXPerfTour_Post(tag + "_" + id + "_probe_" + pv.name + (freeze ? ".png" : ".jpg"), snap, snap.Length);
                float Mean(List<float> v) { float s = 0f; foreach (var x in v) s += x; return v.Count > 0 ? s / v.Count : 0f; }
                float Sd(List<float> v) { if (v.Count < 2) return 0f; float mu = Mean(v), s = 0f; foreach (var x in v) s += (x - mu) * (x - mu); return Mathf.Sqrt(s / (v.Count - 1)); }
                var what = new StringBuilder();
                foreach (var op in pv.ops) { if (what.Length > 0) what.Append(" + "); what.Append(op.what); }
                float tOn = Median(onAll[PM_TRIS]), tOff = Median(offAll[PM_TRIS]), sOn = Median(onAll[PM_SETPASS]), sOff = Median(offAll[PM_SETPASS]);
                float gOn = Median(onAll[PM_GPU]), gOff = Median(offAll[PM_GPU]), rOn = Median(onAll[PM_REND]), rOff = Median(offAll[PM_REND]);
                table.AppendLine($"{pv.name,-20} | {Mean(dFrame),7:0.00} ({Sd(dFrame):0.00}) | {Mean(dCall),11:0.00} | {Mean(dWait),7:0.00} ({Sd(dWait):0.00}) | {Mean(dLate),6:0.00} | {gOn - gOff,12:0.00} | {rOn - rOff,8:0.00} | {tOff:0.00}>{tOn:0.00} | {sOff:0}>{sOn:0} | {what} | draws batched {Median(offAll[PM_SRP]):0}>{Median(onAll[PM_SRP]):0}, in full {Median(offAll[PM_STD]):0}>{Median(onAll[PM_STD]):0}");
                table.AppendLine($"  TIMES {pv.name} (ms, median/worst tenth) with it: {Times(onAll)} | before and after it: {Times(offAll)}");
                for (int m = 0; m < PM_N; m++)
                {
                    float on = Median(onAll[m]), off = Median(offAll[m]);
                    float sd = m == PM_FRAME ? Sd(dFrame) : m == PM_CALL ? Sd(dCall) : m == PM_WAIT ? Sd(dWait) : m == PM_LATE ? Sd(dLate) : 0f;
                    csv.Append(pv.name).Append(',').Append(what.ToString().Replace(',', ' ')).Append(',').Append(PmNames[m]).Append(',')
                       .Append(off.ToString("0.000", ci)).Append(',').Append(on.ToString("0.000", ci)).Append(',').Append((on - off).ToString("0.000", ci)).Append(',')
                       .Append(sd.ToString("0.000", ci)).Append(',').Append(reps).Append('\n');
                }
                Say("PROBE " + pv.name + $": frame {Mean(dFrame):0.00} ({Sd(dFrame):0.00}) wait {Mean(dWait):0.00} call {Mean(dCall):0.00}");
            }

            // the baseline again: did the place drift while the probe ran?
            var baseEnd = NewBlock();
            for (int i = 0; i < settle; i++) yield return null;
            probeInto = baseEnd;
            for (int i = 0; i < frames * 6; i++) yield return null;
            probeInto = null;
            table.AppendLine($"BASE again: frame {Median(baseEnd[PM_FRAME]):0.00} view call {Median(baseEnd[PM_CALL]):0.00} gpu wait {Median(baseEnd[PM_WAIT]):0.00} (drift {Median(baseEnd[PM_FRAME]) - b0[PM_FRAME]:0.00} ms)");
            table.AppendLine("d = variant minus baseline, mean of the reps' medians (sd across reps); negative = what switching it off saves. gpu wait = render thread + GPU for everything drawn this frame.");
            if (onscreen) table.AppendLine($"screen at the end {Screen.width}x{Screen.height}" + (Screen.width != ow || Screen.height != oh ? "  *** THE WINDOW CHANGED SIZE DURING THE RUN: discard ***" : ""));
            table.AppendLine($"frame cap: Unity's targetFrameRate {Application.targetFrameRate}, vSyncCount {QualitySettings.vSyncCount}; put back by the game {capResets} time(s) during the probe; window focused {Application.isFocused}; display {Screen.currentResolution.refreshRateRatio.value:0.0} Hz");

            PerfClock.FrameDone = null;
            if (freeze) { Time.timeScale = wasScale; VolumetricClouds.Paused = wasPaused; }
            probeCounters.tris.Dispose(); probeCounters.setPass.Dispose(); probeCounters.srp.Dispose(); probeCounters.std.Dispose();
            Post(id + "_probe.txt", table.ToString());
            Post(id + "_probe.csv", csv.ToString());
            Say("PROBE DONE " + id);
            Destroy(holder);
            yield return null;
            foreach (var t in made) if (t != null) { t.Release(); Destroy(t); }
            FrameRatePrefs.Apply();
        }
    }
}
