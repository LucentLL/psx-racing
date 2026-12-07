using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing
{
    /// <summary>
    /// WET SSR v2 (12-07, afterdark round 2; the study's step 3, items 1, 2 and 4; the owner with the NFSU2
    /// "Afterdark" video: "I want game/Charlotte to look at least this good"). The wet road's world-in-the-water
    /// (<see cref="WetReflections"/>, PSXWetSSR.cginc) was a SHARP mirror: one tap of the frame where the ray met
    /// something. Wet asphalt is a ROUGH mirror, and the video's rain nights are its long soft vertical streaks of
    /// lamps, tail lamps and shopfronts:
    ///   1 CONTACT HARDENING: a half-size copy of the frame gets a mip chain (_PSXSSRMips), and the tap's
    ///     footprint is the cone's width where the ray met (<see cref="FilmCone"/> per metre of ray,
    ///     <see cref="PoolCone"/> in a standing pool);
    ///   2 THE STREAK: the footprint stretched down the screen (<see cref="Stretch"/>, fully at a grazing look) -
    ///     one anisotropic tap - and, off by default, on a ray that misses its nearest pass over an emitter
    ///     standing up off the water (<see cref="NearPass"/>: the half of a lamp's streak toward the lens);
    ///   4 the tap filters the emitter mask (the frame's alpha) with the colour, so the streaks glow as lamps do,
    ///     and an emitter's light is lifted back over the 8-bit clip (<see cref="EmitterBoost"/>).
    ///
    /// LAB row "wetssr2" (Lights, NOW, PC only), DEFAULT OFF; PSX_WETSSR2 = 0 or 1 holds it.
    /// OFF COSTS NOTHING (round 1's review): the new code is a shader VARIANT of the "PSXWetSSR" pass alone - the
    /// global keyword <see cref="KeywordName"/>, which SpeedBlurFeature's WetPass enables around its own draw and
    /// only while <see cref="On"/> - and the half copy and its mips are made only then. With the row off the
    /// WetPass records the passes it always did and every PSX/Lit program is the one it was. ON: +0.36-0.38 ms a
    /// 3832 x 2054 frame on an RTX 3070 (D3D12, 12-07, r2\a11: the pass +0.21-0.23, the half copy and mips 0.15).
    /// </summary>
    public static class WetSSR2
    {
        /// <summary>The variant's keyword (PSX/Lit's WetSSR pass: multi_compile_fragment).</summary>
        public const string KeywordName = "PSX_WETSSR2";
        static GlobalKeyword keyword;
        static bool keywordMade;
        /// <summary>Made on first use (the render thread's recording, on the main thread), not in a type initializer.</summary>
        public static GlobalKeyword Keyword
        {
            get
            {
                if (!keywordMade) { keyword = GlobalKeyword.Create(KeywordName); keywordMade = true; }
                return keyword;
            }
        }
        /// <summary>_PSXWetSSR2: x the film's cone, y a pool's, z the stretch, w 1 = near passes.</summary>
        public static readonly int ParamsId = Shader.PropertyToID("_PSXWetSSR2");

        /// <summary>The LAB row's default: OLD until the owner has judged it in the game.</summary>
        public static bool Default => false;

        static bool Env(string name, bool def)
        {
            string v = System.Environment.GetEnvironmentVariable(name);
            return v == "1" ? true : v == "0" ? false : def;
        }

        /// <summary>The row: read by the WetPass every frame (live).</summary>
        public static bool On = Env("PSX_WETSSR2", Default);

        // ---- the numbers (the tools turn them: WetSSR2Shots) ----
        /// <summary>The rain film's cone: the reflection's blur RADIUS across the screen per metre the mirrored ray
        /// travels before it meets something (0.005: a window met 40 m up the ray blurs 0.2 m either side and
        /// smears 6 times that down the screen; a wall's foot on the road stays sharp). The 12-07 sweeps
        /// (r2\a2_sweep, r2\a4_sweep): 0.008-0.035, or a half-length past 0.04 of the frame, washed the Square's
        /// tower out to a dull sheen at dusk; 0.005 x 6 x 0.04 keeps it as bright streaks of its window columns.</summary>
        public static float FilmCone = 0.005f;
        /// <summary>A standing pool's (RAIN 2's pools): flatter water, a nearly sharp mirror.</summary>
        public static float PoolCone = 0.002f;
        /// <summary>How much longer the footprint is down the screen than across it at a grazing look (the
        /// lobe of a rough mirror seen at a low angle; 1 = round, looking straight down; 16 at most, the texture
        /// unit's anisotropy limit).</summary>
        public static float Stretch = 6f;
        /// <summary>A ray that misses takes its nearest pass over an emitter standing up off the water (a lamp
        /// head, a tail lamp) by how much of the cone it fills: the half of a streak toward the lens. OFF (12-07):
        /// at the four proof spots it changed nothing measurable (r2\a3: new vs nonm within 0.0002 of road luma)
        /// and cost 0.05-0.09 ms a 4K frame; kept for a later round to tune.</summary>
        public static bool NearPass = false;
        /// <summary>An emitter's light (the frame's emitter mask, its alpha) over the 8-bit frame's clip: a lamp
        /// head written at 1.0 is many times brighter, and smeared down a long streak at its clipped value it
        /// would fade to nothing. 1 = no boost (8: the sweep's; the Square's lit windows stay bright streaks).</summary>
        public static float EmitterBoost = 8f;
        /// <summary>The footprint's half-length at most this share of the frame's height (0.04 = 82 px at 2054
        /// lines; 0.10 smeared every far hit into one tone).</summary>
        public static float MaxHalfLength = 0.04f;

        public static readonly int ParamsBId = Shader.PropertyToID("_PSXWetSSR2b");

        /// <summary>The copy's anisotropy: the stretch's, rounded up to a power of two (the streak needs no more,
        /// and every step of it is texture fetches a pixel).</summary>
        public static int AnisoLevel => Mathf.Clamp(Mathf.NextPowerOfTwo(Mathf.CeilToInt(Mathf.Max(Stretch, 1f))), 1, 16);

        public static Vector4 Params => new Vector4(Mathf.Max(FilmCone, 0f), Mathf.Max(PoolCone, 0f), Mathf.Max(Stretch, 1f), NearPass ? 1f : 0f);
        public static Vector4 ParamsB => new Vector4(Mathf.Max(EmitterBoost, 1f), 0f, Mathf.Clamp(MaxHalfLength, 0.03f, 0.5f), 0f);
    }
}
