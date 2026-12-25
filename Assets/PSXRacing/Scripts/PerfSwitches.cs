using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PSXRacing
{
    /// <summary>
    /// THE PERF ROUND (2026-11-16; owner: "we need to start focusing HEAVILY
    /// on performance" - 40-49 fps on the mountain stages at 3832x2054 on an
    /// RTX 3070, the target 60 minimum and 144 the goal). Work the frame was
    /// paying for and nobody sees, each behind its own switch
    /// (<c>PSX_&lt;NAME&gt;=0</c> = the frame as PC48 drew it), each
    /// switchable inside one run by the perf tour's probe
    /// (<c>set:PerfSwitches.X:1</c>).
    ///
    ///   * LEAN OUTPUT (PSX_LEAN_OUTPUT). The scene's OutputCamera draws
    ///     nothing (culling mask 0): it is there to clear the back buffer
    ///     behind the display canvas. But it is a plain camera on the PC
    ///     renderer, so at the display's resolution it also copied its (empty)
    ///     depth, copied its (black) colour for the opaque texture, ran the
    ///     ambient occlusion and its blurs over nothing, and blitted the
    ///     result to the screen. With this on it asks for none of that, and
    ///     is not an HDR camera (which URP cannot draw straight to the screen).
    ///   * AO ONLY IN THE VIEWS THAT SHOW IT (PSX_AO_DRIVER_ONLY). URP's SSAO
    ///     is a renderer feature: it ran for every camera on the renderer -
    ///     each car-reflection face, each mirror, the HUD overlay and the
    ///     output camera - with a depth copy for each. Those four kinds no
    ///     longer run it (SecondaryView): the ground's darkening under a tree
    ///     is not readable in a 512-pixel reflection face or a door mirror
    ///     (measured: 0.14 / 0.67 levels of 255 on average). The driver's
    ///     view, a replay's, the garage's car viewer and the pizza cam keep it.
    ///   * COPIES ON DEMAND (PSX_COPIES_ON_DEMAND). The PC pipeline asset asks
    ///     every camera for the opaque-colour copy and the depth copy. The
    ///     only reader of the colour copy is the HD water (PSX_WATER_HD,
    ///     ON on a PC since water part B, WaterLook; only for a camera with water in its view), and the depth copy's only reader is the SSAO,
    ///     which asks for its own. So the asset's two flags follow what is
    ///     on: the colour copy only where the HD water draws, the depth copy
    ///     only for a camera whose passes ask.
    ///
    /// All three are ON by default since their lossless pairs passed (on
    /// screen at 3840x2066, the clock stopped): lean output and copies on
    /// demand 0 pixels different; AO driver only 0 pixels different in the
    /// world seen directly, the mirror images and the car's own paint (it
    /// reflects the probe's views) 0.14 / 0.67 levels of 255 on average.
    /// The HD water still gets its copies.
    /// </summary>
    /// <summary>
    /// AMBIENT SHADE (VISUALS, the PC picture): how the ambient occlusion is
    /// drawn in the driver's view. FULL is the picture as it was (every
    /// pixel, a three-pass blur: measured 2.0 ms of a 24.7 ms frame in the
    /// chase view at 3840x2066, 4.2 ms in the cockpit before the mirrors
    /// stopped running it); HALF draws it at half the lines each way and
    /// scales it up (the same shade, a touch softer at its edges); OFF is no
    /// occlusion at all. The default is FULL: the choice is the player's.
    /// </summary>
    public static class AOQualityPrefs
    {
        const string PrefKey = "psx.aoquality";
        static readonly string[] Names = { "FULL", "HALF", "OFF" };
        static int cached = -1;
        public static int Level
        {
            get { if (cached < 0) cached = Mathf.Clamp(PlayerPrefs.GetInt(PrefKey, 0), 0, 2); return cached; }
            set { int v = Mathf.Clamp(value, 0, 2); if (v == cached) return; cached = v; PlayerPrefs.SetInt(PrefKey, v); PlayerPrefs.Save(); }
        }
        public static string Label => Names[Level];
        public static void Cycle() => Level = (Level + 1) % 3;
    }

    /// <summary>
    /// GRAPHICS (VISUALS, the PC picture): one row that sets the rows that
    /// trade picture for frame rate, together. QUALITY is the game's own
    /// defaults; a player who has set any of those rows by hand reads CUSTOM
    /// until the row is pressed. What each sets (measured, perf round
    /// 2026-11-16: the report's table):
    ///                 RENDER SCALE  AMBIENT SHADE  FOREST DETAIL  CAR REFLECT  MIRRORS
    ///   QUALITY       100 %         FULL           MEDIUM         AUTO         30
    ///   BALANCED      85 %          HALF           MEDIUM         AUTO         30
    ///   PERFORMANCE   67 %          HALF           LOW            AUTO         20
    /// </summary>
    public static class GraphicsPresetPrefs
    {
        public static readonly string[] Names = { "QUALITY", "BALANCED", "PERFORMANCE" };
        struct Set { public int scale, ao, forest, refl, mirror; }
        static readonly Set[] Sets =
        {
            new Set { scale = 100, ao = 0, forest = 1, refl = 0, mirror = 30 },
            new Set { scale = 85, ao = 1, forest = 1, refl = 0, mirror = 30 },
            new Set { scale = 67, ao = 1, forest = 0, refl = 0, mirror = 20 },
        };

        /// <summary>The preset the rows stand at now; -1 = none (CUSTOM).</summary>
        public static int Current
        {
            get
            {
                for (int i = 0; i < Sets.Length; i++)
                {
                    var s = Sets[i];
                    if (RenderScalePrefs.Percent == s.scale && AOQualityPrefs.Level == s.ao && ForestDetailPrefs.Level == s.forest &&
                        ViewRatePrefs.Rate(ViewRatePrefs.View.CarReflections) == s.refl &&
                        ViewRatePrefs.Rate(ViewRatePrefs.View.RearMirror) == s.mirror &&
                        ViewRatePrefs.Rate(ViewRatePrefs.View.DriverMirror) == s.mirror &&
                        ViewRatePrefs.Rate(ViewRatePrefs.View.PassengerMirror) == s.mirror) return i;
                }
                return -1;
            }
        }

        public static string Label => Current < 0 ? "CUSTOM" : Names[Current];

        public static void Apply(int i)
        {
            var s = Sets[Mathf.Clamp(i, 0, Sets.Length - 1)];
            RenderScalePrefs.Percent = s.scale;
            AOQualityPrefs.Level = s.ao;
            ForestDetailPrefs.Level = s.forest;
            ViewRatePrefs.Set(ViewRatePrefs.View.CarReflections, s.refl);
            ViewRatePrefs.Set(ViewRatePrefs.View.RearMirror, s.mirror);
            ViewRatePrefs.Set(ViewRatePrefs.View.DriverMirror, s.mirror);
            ViewRatePrefs.Set(ViewRatePrefs.View.PassengerMirror, s.mirror);
        }

        /// <summary>The row's press: QUALITY, BALANCED, PERFORMANCE, round again (from CUSTOM: QUALITY).</summary>
        public static void Cycle() { int c = Current; Apply(c < 0 ? 0 : (c + 1) % Sets.Length); }
    }

    public static class PerfSwitches
    {
        static bool Env(string name, bool fallback)
        {
            string v = System.Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrEmpty(v)) return fallback;
            return v != "0";
        }

        /// <summary>See the class comment; PSX_..=0 = as PC48. Players only: in the editor the
        /// pipeline asset is a file, and a flag changed in play mode could be saved into it.</summary>
        public static bool LeanOutput = Env("PSX_LEAN_OUTPUT", true);
        public static bool AODriverOnly = Env("PSX_AO_DRIVER_ONLY", true);
        public static bool CopiesOnDemand = Env("PSX_COPIES_ON_DEMAND", true);
        /// <summary>Measuring only (the perf tour's probe): no ambient occlusion at all.</summary>
        public static bool AOOff;

        /// <summary>
        /// (12-23, LAB "aosmooth") THE OCCLUSION'S GRAIN ON THE WORLD. Its blur asks at every pixel whether the neighbour faces the
        /// same way, by a normal rebuilt from depth; close to the lens that answer is noise, the neighbour is refused, and the sample
        /// noise stays as black dots: on the pavement beside the car, on a crosswalk, on a kerb. ON: URP's plain blur (Gaussian, two
        /// passes in place of three). OLD, the default, until it is judged in the game. PSX_AOSMOOTH=1.
        /// </summary>
        public static bool AOSmooth = Env("PSX_AOSMOOTH", false);
        /// <summary>
        /// (12-25, LAB "aotrue") THE DOTS IN SHADE, their cause. PlatformProfile.ApplyAO turns the occlusion's source to DEPTH when the
        /// game starts, but the build keeps only the shader variants of the renderer asset AS SAVED (Source: depth normals), so the
        /// depth one was in no exe ("SSAO_Occlusion ... 96 -> 2"). Unity then draws the nearest one, which reads _CameraNormalsTexture;
        /// nothing renders that texture, and unbound it is one flat gray. Every surface got the same wrong normal: flat paint, glass and
        /// asphalt lose 30-60 % of their light, and since that normal is short (its square is under 0.8) the blur gives every
        /// neighbour a weight of zero, so the raw noise stays as black dots one pixel wide. (The editor compiles what is asked for and never
        /// showed it.) ON: the depth variant, which AOVariantKeep now leaves in the exe. OLD, the default until it is judged in the
        /// game: the variant every exe has drawn so far. PSX_AOTRUE=1.
        /// </summary>
        public const bool AOTrueDefault = false;   // (one word; a row never touched has no saved key, so it follows this)
        public static bool AOTrue = Env("PSX_AOTRUE", AOTrueDefault);
        /// <summary>
        /// THE OCCLUSION'S STRENGTH WITH THE TRUE NORMALS. PlatformProfile.AOIntensity (0.85) stands for the wrong variant, which spread its
        /// dark over everything. With the true one the flat road keeps all its light and the same number falls into the folds alone: PC142,
        /// Lake Lure at dusk, a guard rail's fold kept 0.2 of its light, with a saw's edge, a curb's face and a balcony's posts 0.3. The dark
        /// goes with the number to the power 0.6 (SSAO.hlsl kContrast): at 0.4 those keep about 0.5, and the teeth are not seen
        /// (calculated from the pictures without and with it; to be looked at in PC143).
        /// </summary>
        public static float AOTrueStrength = 0.4f;
        public const string AODepthKeyword = "_SOURCE_DEPTH_MEDIUM", AONormalsKeyword = "_SOURCE_DEPTH_NORMALS";
        static System.Reflection.FieldInfo aoMaterialField;
        static readonly List<Material> aoMaterials = new List<Material>();

        /// <summary>The occlusion material's variant. The pass writes its keywords only when a setting changes, so a look per camera
        /// holds it; its material is made on the first frame, and again after the renderer is rebuilt.</summary>
        static void HoldAOVariant()
        {
            for (int i = 0; i < ao.Count; i++)
            {
                if (aoMaterials.Count <= i) aoMaterials.Add(null);
                var m = aoMaterials[i];
                if (m == null)
                {
                    if (aoMaterialField == null) aoMaterialField = ao[i].GetType().GetField("m_Material", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    m = aoMaterials[i] = aoMaterialField?.GetValue(ao[i]) as Material;
                    if (m == null) continue;
                }
                if (m.IsKeywordEnabled(AODepthKeyword) == AOTrue && m.IsKeywordEnabled(AONormalsKeyword) != AOTrue) continue;
                if (AOTrue) { m.DisableKeyword(AONormalsKeyword); m.EnableKeyword(AODepthKeyword); }
                else { m.DisableKeyword(AODepthKeyword); m.EnableKeyword(AONormalsKeyword); }
            }
        }

        static System.Reflection.FieldInfo aoBlur;
        static int aoBlurWas = -1;
        static bool aoSmoothSet;

        static bool hooked;
        static List<ScriptableRendererFeature> ao;
        static readonly List<object> aoSettings = new List<object>();
        static System.Reflection.FieldInfo aoDownsample, aoIntensity;
        static float aoStrengthSet = -1f;
        static int aoHalfSet = -1;
        static bool aoForced, copiesForced, copiesWasOpaque, copiesWasDepth;
        static readonly List<UniversalAdditionalCameraData> leaned = new List<UniversalAdditionalCameraData>();
        static readonly List<Camera> leanedHdr = new List<Camera>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook()
        {
            if (hooked) return;
            hooked = true;
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
            Debug.Log($"[PerfSwitches] lean output {(LeanOutput ? "ON" : "off")}, AO driver only {(AODriverOnly ? "ON" : "off")}, copies on demand {(CopiesOnDemand ? "ON" : "off")}");
        }

        /// <summary>
        /// A view that never shows the occlusion (PSX_AO_DRIVER_ONLY): the
        /// car-reflection probe's faces, the cabin's mirrors, a camera that
        /// draws only the HUD's layer or nothing, and any overlay camera.
        /// NAMED, not "everything but Camera.main": the garage's car viewer,
        /// the pizza cam, a replay's lens or a tool's camera are views
        /// somebody looks at, and keep theirs. (A camera's name is asked once:
        /// the answer is kept by instance.)
        /// </summary>
        static bool SecondaryView(Camera cam)
        {
            if (secondary.TryGetValue(cam, out bool known)) return known;
            if (secondary.Count > 256) secondary.Clear();
            string n = cam.name;
            bool s = n == "EnvProbe" || n == "CockpitMirrorCamera" || n == "MirrorCamera" || n.StartsWith("DoorMirrorCamera")
                  || (cam.cullingMask & ~(1 << SpeedBlur.HudLayer)) == 0
                  || (cam.TryGetComponent(out UniversalAdditionalCameraData d) && d.renderType == CameraRenderType.Overlay);
            secondary[cam] = s;
            return s;
        }
        static readonly Dictionary<Camera, bool> secondary = new Dictionary<Camera, bool>();

        static void FindAO()
        {
            ao = new List<ScriptableRendererFeature>();
            try
            {
                var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
                var list = urp == null ? null : typeof(UniversalRenderPipelineAsset)
                    .GetField("m_RendererDataList", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?
                    .GetValue(urp) as ScriptableRendererData[];
                if (list == null) return;
                foreach (var data in list)
                    if (data != null)
                        foreach (var f in data.rendererFeatures)
                            if (f != null && f.GetType().Name == "ScreenSpaceAmbientOcclusion")
                            {
                                ao.Add(f);
                                // (its settings object, for AMBIENT SHADE's half size)
                                var st = f.GetType().GetField("m_Settings", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(f);
                                if (st != null)
                                {
                                    aoSettings.Add(st);
                                    if (aoIntensity == null) aoIntensity = st.GetType().GetField("Intensity", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                                    if (aoBlur == null) aoBlur = st.GetType().GetField("BlurQuality", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                                    if (aoDownsample == null) aoDownsample = st.GetType().GetField("Downsample", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                                }
                            }
            }
            catch (System.Exception e) { Debug.LogWarning("[PerfSwitches] SSAO features not found: " + e.Message); }
        }

        static void OnBeginCamera(ScriptableRenderContext ctx, Camera cam)
        {
            if (cam == null || Application.isEditor || cam.cameraType != CameraType.Game) return;

            // ---- the output camera: its clear and nothing else ----
            bool empty = cam.cullingMask == 0;
            if (LeanOutput && empty)
            {
                if (!cam.TryGetComponent(out UniversalAdditionalCameraData d)) d = cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
                if (d.requiresColorOption != CameraOverrideOption.Off || d.requiresDepthOption != CameraOverrideOption.Off)
                {
                    d.requiresColorOption = CameraOverrideOption.Off;
                    d.requiresDepthOption = CameraOverrideOption.Off;
                    d.renderPostProcessing = false;
                    d.renderShadows = false;
                    d.antialiasing = AntialiasingMode.None;
                    // (an HDR camera cannot draw into the back buffer: URP gives it a float texture and a
                    // full-screen blit at the end - for a camera that draws a clear)
                    if (cam.allowHDR) { cam.allowHDR = false; leanedHdr.Add(cam); }
                    if (!leaned.Contains(d)) leaned.Add(d);
                }
            }
            else if (!LeanOutput && leaned.Count > 0)
            {
                foreach (var d in leaned)
                    if (d != null) { d.requiresColorOption = CameraOverrideOption.UsePipelineSettings; d.requiresDepthOption = CameraOverrideOption.UsePipelineSettings; }
                leaned.Clear();
                foreach (var c in leanedHdr) if (c != null) c.allowHDR = true;
                leanedHdr.Clear();
            }

            // ---- the ambient occlusion: which cameras run it ----
            if (ao == null) FindAO();
            if (ao.Count > 0)
            {
                // AMBIENT SHADE: HALF = the occlusion at half size (the feature's own Downsample), OFF = none
                int level = AOQualityPrefs.Level;
                int half = level == 1 ? 1 : 0;
                if (half != aoHalfSet && aoDownsample != null && (aoHalfSet >= 0 || half == 1))
                {
                    foreach (var st in aoSettings) aoDownsample.SetValue(st, half == 1);
                    aoHalfSet = half;
                }
                if (AOSmooth != aoSmoothSet && aoBlur != null && aoSettings.Count > 0)
                {
                    if (aoBlurWas < 0) aoBlurWas = System.Convert.ToInt32(aoBlur.GetValue(aoSettings[0]));   // (the asset's own: 0 High, 1 Medium, 2 Low)
                    foreach (var st in aoSettings) aoBlur.SetValue(st, System.Enum.ToObject(aoBlur.FieldType, AOSmooth ? 1 : aoBlurWas));
                    aoSmoothSet = AOSmooth;
                }
                float strength = AOTrue ? AOTrueStrength : PlatformProfile.AOIntensity;
                if (strength != aoStrengthSet && aoIntensity != null)
                {
                    foreach (var st in aoSettings) aoIntensity.SetValue(st, strength);
                    aoStrengthSet = strength;
                }
                HoldAOVariant();
                bool off = AOOff || level == 2;
                bool rule = AODriverOnly || off || (LeanOutput && empty);
                if (rule)
                {
                    bool want = !off && !(LeanOutput && empty) && (!AODriverOnly || !SecondaryView(cam));
                    for (int i = 0; i < ao.Count; i++) if (ao[i].isActive != want) ao[i].SetActive(want);
                    aoForced = true;
                }
                else if (aoForced)
                {
                    // (back to the feature as the PC profile left it: on)
                    for (int i = 0; i < ao.Count; i++) if (!ao[i].isActive) ao[i].SetActive(PlatformProfile.PCAO);
                    aoForced = false;
                }
            }

            // ---- the pipeline's copies: only where something reads them ----
            if (CopiesOnDemand || copiesForced)
            {
                var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
                if (urp != null)
                {
                    if (CopiesOnDemand)
                    {
                        if (!copiesForced) { copiesWasOpaque = urp.supportsCameraOpaqueTexture; copiesWasDepth = urp.supportsCameraDepthTexture; copiesForced = true; }
                        // the HD water is the colour copy's one reader: on for a camera
                        // with HD water in its view (water part B: WaterLook.CopiesWanted,
                        // which also tells the water the copy will be there)
                        WaterLook.CopiesOnDemand = copiesWasOpaque;
                        bool water = copiesWasOpaque && WaterLook.CopiesWanted(cam);
                        // (grass 12-22) the lawn's blades take the ground's colour from it too (LawnBlades, LAB "lawnblades")
                        bool colour = water || (copiesWasOpaque && LawnBlades.DrawnFor(cam));
                        if (urp.supportsCameraOpaqueTexture != colour) urp.supportsCameraOpaqueTexture = colour;
                        bool depth = copiesWasDepth && water;
                        if (urp.supportsCameraDepthTexture != depth) urp.supportsCameraDepthTexture = depth;
                    }
                    else
                    {
                        urp.supportsCameraOpaqueTexture = copiesWasOpaque;
                        urp.supportsCameraDepthTexture = copiesWasDepth;
                        copiesForced = false;
                        WaterLook.CopiesOnDemand = false;
                    }
                }
            }
        }
    }
}
