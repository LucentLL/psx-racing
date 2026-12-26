using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing
{
    /// <summary>
    /// THE HALATION'S GLOW, BUILT AS A REAL BLUR (2026-10-16).
    ///
    /// PSX/Blit glows round lights - the framebuffer's excess over a knee,
    /// weighted by the EMITTER MASK in its alpha. It used to gather that glow
    /// itself, for every SCREEN pixel, from sixteen taps on two rings turned
    /// by the Bayer cell. Round a small, very bright emitter close to the lens
    /// (the R32's owner-authored braking lamps, which clip at 1.8x) that kernel
    /// printed faint COPIES of the lamp in a ring round it: sparse taps show
    /// themselves whenever what they blur is smaller than the gaps between
    /// them. The owner: "Brake-light halo: this should be corrected for R32.
    /// All cars will get the similar texture overhaul like R32."
    ///
    /// Now the glow is built once a frame at about 120 lines
    /// (Hidden/PSX/Halation, Shaders/PSXHalation.shader): the excess taken
    /// per source pixel and averaged into f x f blocks, then two separable
    /// Gaussians - one as wide as the old inner ring at that level, one as
    /// wide as the outer ring at half of it - mixed 62.5 / 37.5 as the old
    /// rings' weights were. Normalised, so a lit AREA glows exactly as much as
    /// it did; round a small emitter the glow is a smooth round halo. PSX/Blit
    /// reads it with ONE bilinear tap at the source pixel's centre, so the
    /// glow still steps with the PSX pixels.
    ///
    /// It is also far cheaper: the old rings were sixteen taps for every pixel
    /// of the SCREEN (the display canvas runs PSX/Blit at device resolution,
    /// ~30M taps a frame on a 2000x923 phone); the pyramid is ~1M taps at the
    /// framebuffer's size plus one tap per screen pixel.
    ///
    /// WHO BUILDS IT. In the game, <see cref="PSXCameraOutput"/>: after the
    /// PSX camera (and the HUD camera stacked on it) has drawn the frame and
    /// before the screen camera draws the display canvas. The shot tools,
    /// which blit an arbitrary render through a copy of the display material
    /// (PSXScreenshotTool.Dithered), build it from that render with
    /// <see cref="BuildNow"/>. A display material whose glow was never built
    /// (_GlowOn 0) has no halation at all - never another frame's.
    /// </summary>
    public static class Halation
    {
        public const string ShaderName = "Hidden/PSX/Halation";
        /// <summary>The profiler sample round the passes (the cost check reads it).</summary>
        public const string Sampler = "PSX Halation";
        /// <summary>The old rings' radii, as a fraction of the picture's
        /// height (PSX/Blit's GLOW_R1 / GLOW_R2), and the inner one's share of
        /// the energy (eight taps of weight 1 out of 12.8).</summary>
        public const float InnerRing = 0.011f, OuterRing = 0.026f, InnerShare = 0.625f;
        /// <summary>The glow's own resolution, in lines, near enough: the
        /// framebuffer's height over a whole factor of 1-4.</summary>
        public const float GlowLines = 120f;

        public static readonly int GlowTexId = Shader.PropertyToID("_GlowTex");
        public static readonly int GlowOnId = Shader.PropertyToID("_GlowOn");
        static readonly int GradeId = Shader.PropertyToID("_Grade");
        static readonly int GlowOffId = Shader.PropertyToID("_GlowOff");
        static readonly int StepId = Shader.PropertyToID("_PSXHalStep");
        static readonly int MixId = Shader.PropertyToID("_PSXHalMix");
        static readonly int FactorId = Shader.PropertyToID("_PSXHalFactor");
        static readonly int SrcId = Shader.PropertyToID("_PSXHalSrc");
        static readonly int AuxId = Shader.PropertyToID("_PSXHalAux");
        static readonly int EId = Shader.PropertyToID("_PSXHalE");
        static readonly int TaId = Shader.PropertyToID("_PSXHalTA");
        static readonly int TbId = Shader.PropertyToID("_PSXHalTB");
        static readonly int GbId = Shader.PropertyToID("_PSXHalGB");
        const int PrefilterPass = 0, BlurPass = 1;

        /// <summary>
        /// (clouds-1224, LAB "glowround") THE GLOW RUNS OUT SOFTLY. The blocks stop at 4 pixels, so above 480 lines the Gaussians
        /// here and in the lens' grime (SpeedBlurFeature's LensPass) grew wider than their taps reach: at 2054 lines the grime's
        /// was cut 48 pixels out with 82 % of its strength left, and stood round the moon as a square (PC143). On: more taps, and
        /// a width that leaves the middle and the sum as they were (<see cref="Even"/>); half floats, for eight bits drew
        /// red and yellow edges. Up to 480 lines nothing is cut and nothing changes. PSX_GLOWROUND=0 / 1.
        /// </summary>
        public const bool RoundDefault = true;   // seen in the game 12-25: the square is gone, the moon as large and as bright as it was
        public static bool Round { get => round; set => round = value && !Application.isMobilePlatform; }
        static bool round = !Application.isMobilePlatform &&
            (System.Environment.GetEnvironmentVariable("PSX_GLOWROUND") is string v && v.Length > 0 ? v == "1" : RoundDefault);
        /// <summary>...from this many lines up. Where the square breaks off, a moon's stands 3 of 255 high in the dirt's own buffer at 998
        /// lines, 5 at 1400, 7 at 1600, 9 at 2054. At 998 the old picture is round and smooth (seen 12-25), and the round one drew the
        /// edges of the lens' dust there. So: below this the row changes nothing at all (byte for byte, tested).</summary>
        public const int RoundLines = 1400;
        static int roundFrom = RoundLines;   // (the tools set it)
        /// <summary>Is the glow of a picture of <paramref name="lines"/> lines the round one? The picture as it is rendered, not the window.</summary>
        public static bool RoundAt(int lines) => Round && lines >= roundFrom;

        /// <summary>What is bright near each pixel, for the lens' grime (SpeedBlurFeature's LensPass, passes 2 and 3 of PSX/Lens), of a picture
        /// this large: the block f, the level's size, the Gaussian's sigma and reach in its texels, toe and gain, half floats or bytes.</summary>
        public struct Dirt { public int f, aw, ah, bw, bh, reach; public float taps; public Vector4 toe; public bool half; }

        /// <summary>The old dirt ring's radius, picture heights (PSX/Lens DIRT_RING), and its share of the weight (twelve taps of thirteen;
        /// the last was the pixel itself): the Gaussian that replaced it (2026-10-16) is as wide, RMS.</summary>
        const float DirtRing = 0.055f, DirtRingShare = 12f / 13f;

        public static Dirt DirtOf(int w, int h)
        {
            var d = new Dirt { f = Factor(h), reach = 6 }; int f = d.f;
            d.aw = (w + f - 1) / f; d.ah = (h + f - 1) / f; d.bw = Mathf.Max(1, (d.aw + 1) / 2); d.bh = Mathf.Max(1, (d.ah + 1) / 2);
            float sigma = DirtRing * Mathf.Sqrt(DirtRingShare) * h / Mathf.Sqrt(2f);
            d.taps = Mathf.Sqrt(Mathf.Max(sigma * sigma - f * f, 0.25f * f * f)) / (2f * f);
            // (clouds-1224) round to its end, as bright in the middle and in all as it was
            if (RoundAt(h)) { RoundBlur(ref d.taps, out d.reach, out float gain); d.toe = new Vector4(RoundToe, gain, 0f, 0f); d.half = true; }
            return d;
        }

        /// <summary>What the rounding to eight bits took from the faintest light, taken softly instead (many far lamps would add up to a haze).</summary>
        public const float RoundToe = 0.0005f;

        /// <summary>The lens' grime round a light, 0..1. 0: as much light in all as the square had, so its ring at 4 % of the picture's
        /// height is a fifth weaker. 1: the old glow where the square was, and it runs out beyond (more light in all).</summary>
        public static float RoundWide = 0f;
        /// <summary>For the grime's blur: sigma (taps), taps each way, and the gain that keeps the middle.</summary>
        static void RoundBlur(ref float taps, out int reach, out float gain)
        {
            float even = Even(taps, 6);
            taps = Mathf.Lerp(even, taps, RoundWide);
            reach = Mathf.Max(12, Mathf.CeilToInt(2.6f * taps)); gain = taps * taps / (even * even);
        }

        /// <summary>The Gaussian (sigma in taps) whose middle is as bright as that of one of <paramref name="sigma"/> cut after
        /// <paramref name="taps"/> taps each way: as much weight in all, in a bell instead of a block.</summary>
        public static float Even(float sigma, int taps)
        {
            float sum = 0f;
            for (int k = -taps; k <= taps; k++) sum += Mathf.Exp(-0.5f * k * k / (sigma * sigma));
            return sum / Mathf.Sqrt(2f * Mathf.PI);
        }

        static RenderTextureFormat Format(int lines) =>
            RoundAt(lines) && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf) ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32;

        static Shader shader;
        static Material material;
        static UnityEngine.Profiling.CustomSampler sampler;

        /// <summary>The passes' profiler sample, GPU time included (the play
        /// check's cost line reads it).</summary>
        public static UnityEngine.Profiling.CustomSampler Profile =>
            sampler != null ? sampler : sampler = UnityEngine.Profiling.CustomSampler.Create(Sampler, true);

        /// <summary>Source pixels per glow pixel, per axis.</summary>
        public static int Factor(int sourceHeight) =>
            Mathf.Clamp(Mathf.RoundToInt(sourceHeight / GlowLines), 1, 4);

        /// <summary>Does this display material show a halation at all? Only
        /// inside its film grade, and not with the measuring switch on.</summary>
        public static bool Wanted(Material blit) =>
            blit != null && blit.HasProperty(GradeId) && blit.GetFloat(GradeId) > 0.001f &&
            !(blit.HasProperty(GlowOffId) && blit.GetFloat(GlowOffId) > 0.5f);

        /// <summary>Make (or remake) <paramref name="glow"/> for a source of
        /// this size; true when it is a new texture.</summary>
        public static bool Ensure(ref RenderTexture glow, int sourceWidth, int sourceHeight)
        {
            int f = Factor(sourceHeight);
            int w = Mathf.Max(1, (sourceWidth + f - 1) / f), h = Mathf.Max(1, (sourceHeight + f - 1) / f);
            if (glow != null && glow.width == w && glow.height == h && glow.format == Format(sourceHeight) && glow.IsCreated()) return false;
            Release(ref glow);
            glow = new RenderTexture(w, h, 0, Format(sourceHeight), RenderTextureReadWrite.Linear)
            {
                name = "PSXHalation",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                useMipMap = false,
                hideFlags = HideFlags.DontSave,
            };
            glow.Create();
            return true;
        }

        public static void Release(ref RenderTexture glow)
        {
            if (glow == null) return;
            glow.Release();
            if (Application.isPlaying) Object.Destroy(glow);
            else Object.DestroyImmediate(glow);
            glow = null;
        }

        /// <summary>Point a display material at a glow (or at none).</summary>
        public static void Apply(Material blit, RenderTexture glow)
        {
            if (blit == null || !blit.HasProperty(GlowOnId)) return;
            blit.SetTexture(GlowTexId, glow);
            blit.SetFloat(GlowOnId, glow != null ? 1f : 0f);
        }

        static bool EnsureMaterial()
        {
            if (material != null) return true;
            if (shader == null) shader = Shader.Find(ShaderName);
            // No shader in this build: no halation. Never a pink frame.
            if (shader == null || !shader.isSupported) return false;
            material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            return true;
        }

        /// <summary>
        /// Record the passes that turn <paramref name="source"/> (the frame,
        /// <paramref name="sourceWidth"/> x <paramref name="sourceHeight"/>,
        /// emitter mask in its alpha) into <paramref name="glow"/> (made by
        /// <see cref="Ensure"/> for that size). False = nothing recorded.
        /// </summary>
        public static bool Record(CommandBuffer cmd, RenderTargetIdentifier source, int sourceWidth, int sourceHeight,
                                  RenderTexture glow)
        {
            if (cmd == null || glow == null || !EnsureMaterial()) return false;
            int f = Factor(sourceHeight);
            int aw = glow.width, ah = glow.height;
            int bw = Mathf.Max(1, (aw + 1) / 2), bh = Mathf.Max(1, (ah + 1) / 2);

            // The Gaussians, in taps of their own level. Each level's blur is
            // what is left of the ring's width after the block average and the
            // bilinear reads have spread it already (variances add): the
            // inner level is boxed by f and read back by a tent of f; the
            // outer by 2f, read back by a tent of 2f, then of f.
            float H = sourceHeight;
            float s1 = InnerRing * H / Mathf.Sqrt(2f), s2 = OuterRing * H / Mathf.Sqrt(2f);
            float sa = Mathf.Sqrt(Mathf.Max(s1 * s1 - f * f / 4f, 0.09f * f * f)) / f;
            float sb = Mathf.Sqrt(Mathf.Max(s2 * s2 - 7f * f * f / 6f, 0.36f * f * f)) / (2f * f);
            int n = 4;
            bool round = RoundAt(sourceHeight);
            if (round) { sa = Even(sa, n); sb = Even(sb, n); n = 6; }
            var fmt = Format(sourceHeight);

            cmd.BeginSample(Profile);
            cmd.GetTemporaryRT(EId, aw, ah, 0, FilterMode.Bilinear, fmt, RenderTextureReadWrite.Linear);
            cmd.GetTemporaryRT(TaId, aw, ah, 0, FilterMode.Bilinear, fmt, RenderTextureReadWrite.Linear);
            cmd.GetTemporaryRT(TbId, bw, bh, 0, FilterMode.Bilinear, fmt, RenderTextureReadWrite.Linear);
            cmd.GetTemporaryRT(GbId, bw, bh, 0, FilterMode.Bilinear, fmt, RenderTextureReadWrite.Linear);

            // The excess, block-averaged.
            cmd.SetGlobalFloat(FactorId, f);
            cmd.SetGlobalVector(SrcId, new Vector4(1f / sourceWidth, 1f / sourceHeight, sourceWidth, sourceHeight));
            cmd.Blit(source, EId, material, PrefilterPass);
            cmd.SetGlobalVector(MixId, new Vector4(1f, 0f, 0f, 0f));
            // The outer ring's level: across (reading the inner level two
            // texels a step, which also halves it), then down.
            cmd.SetGlobalVector(StepId, new Vector4(1f / bw, 0f, sb, n));
            cmd.Blit(EId, TbId, material, BlurPass);
            cmd.SetGlobalVector(StepId, new Vector4(0f, 1f / bh, sb, n));
            cmd.Blit(TbId, GbId, material, BlurPass);
            // The inner ring's level: across, then down with the outer added.
            cmd.SetGlobalVector(StepId, new Vector4(1f / aw, 0f, sa, n));
            cmd.Blit(EId, TaId, material, BlurPass);
            cmd.SetGlobalTexture(AuxId, GbId);
            cmd.SetGlobalVector(MixId, new Vector4(InnerShare, 1f - InnerShare, round ? RoundToe : 0f, 0f));
            cmd.SetGlobalVector(StepId, new Vector4(0f, 1f / ah, sa, n));
            cmd.Blit(TaId, glow, material, BlurPass);

            cmd.ReleaseTemporaryRT(EId);
            cmd.ReleaseTemporaryRT(TaId);
            cmd.ReleaseTemporaryRT(TbId);
            cmd.ReleaseTemporaryRT(GbId);
            cmd.EndSample(Profile);
            return true;
        }

        /// <summary>
        /// For the shot tools: the glow of <paramref name="source"/>, built
        /// now, in a texture the caller releases (<see cref="Release"/>).
        /// Null when the shader is missing.
        /// </summary>
        public static RenderTexture BuildNow(Texture source)
        {
            if (source == null) return null;
            RenderTexture glow = null;
            Ensure(ref glow, source.width, source.height);
            var cmd = new CommandBuffer { name = Sampler };
            bool ok = Record(cmd, source, source.width, source.height, glow);
            if (ok) Graphics.ExecuteCommandBuffer(cmd);
            cmd.Release();
            if (!ok) Release(ref glow);
            return glow;
        }
    }
}
