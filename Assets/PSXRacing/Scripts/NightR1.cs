using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// CHARLOTTE NIGHT, ROUND 1 (12-07; the owner with the NFSU2 "Afterdark" video: "I want game/Charlotte to look
    /// at least this good"). Three of the study's cheap lessons, each a LIVE LAB row (shader globals, Lights tab):
    ///
    ///   wetspecocc   NO SKY IN THE WET ROAD UNDER COVER (study M1; PSXWet.cginc PSXWetSpecOcc). The water mirrors
    ///                the sky only as far as the point still sees it - the ambient's own sky map by day, and at dusk
    ///                and night a sky map SunShadows draws for the mirror alone (SunShadows.WetMapWanted).
    ///   retroreflect LANE PAINT AND SIGNS SEND THE HEADLIGHTS BACK (study M7; PSXHeadlights.cginc PSXHeadRetro).
    ///                A narrow lobe on the angle at the surface between the lamp and the eye, for the camera's own
    ///                car's two lamps only (CarLights: _PSXRetroOwn), on the lane paint (the HD road base's paint
    ///                mask; on a Classic/Enhanced road its white and yellow paint texels) and the guide signs'
    ///                sheeting; the beam's own reach, cut-off and occlusion, and a share of the beam above its flat
    ///                top (retroreflective sheeting returns what reaches it many times over).
    ///   lampglints   STREET LAMPS GLINT IN DRY GLASS AND METAL (study M6; PSX/Lit's facade materials). The
    ///                street lamps' glints, which only a wet surface had, on the facades' glass and metal at night,
    ///                from their own small table (StreetLights: the six best-ranked street lamps); roads stay matte.
    ///
    /// Every number is a global with its default here (the tools flip them: NightR1Shots). PSX_WETSPECOCC /
    /// PSX_RETROREFLECT / PSX_LAMPGLINTS = 0 or 1 hold a row (the LAB's precedence).
    /// </summary>
    public static class NightR1
    {
        static readonly int WetSOId = Shader.PropertyToID("_PSXWetSO");
        static readonly int RetroId = Shader.PropertyToID("_PSXRetro");
        static readonly int GlintId = Shader.PropertyToID("_PSXLampGlints");

        // ---- the rows' defaults (NEW only where the round's proof held; NightR1 hand-back) ----
        // (12-07 fix round) OLD: over its 0.05 ms budget - GPU +0.10 ms a 4K frame at the Square in the rain (+0.14
        // with REFLECTIONS off; +0.02..0.03 under I-77 at W Trade), +-0.04, plus 0.17-0.21 ms for each night sky-map
        // redraw (one per 10 m driven) - and on a phone's 60 m map a redraw steps a far patch of wet road at the
        // map's rim (zero pop-in; the PC's 180 m map showed no step)
        public static bool DefWetSpecOcc => PlatformProfile.PC;   // (12-07, coordinator, PC105) ON on PC only (a phone's 60 m sky map steps at its rim): the owner wants to judge it in the game; a wet road under a deck no longer mirrors open sky (cost +0.03-0.14 ms measured in the editor)
        // (12-07 fix round) OLD: the step is not complete - the number plates are PSX/CarPaint's texels (not this
        // round's file) - and the lobe that keeps the return tight leaves the chase camera's lane paint near the
        // same (+0.02..0.04 luma on 0.03-0.16 % of the frame); only the driver's eye on a guide sign changes plainly
        public static bool DefRetroReflect => false;
        public static bool DefLampGlints => false;   // (12-07) glints visible at one of three uptown views: OLD until shown more widely

        static bool Env(string name, bool def)
        {
            string v = System.Environment.GetEnvironmentVariable(name);
            return v == "1" ? true : v == "0" ? false : def;
        }

        static bool wetSO = Env("PSX_WETSPECOCC", DefWetSpecOcc);
        static bool retro = Env("PSX_RETROREFLECT", DefRetroReflect);
        static bool glints = Env("PSX_LAMPGLINTS", DefLampGlints);

        public static bool WetSpecOcc { get => wetSO; set { wetSO = value; Push(); } }
        public static bool RetroReflect { get => retro; set { retro = value; Push(); } }
        public static bool LampGlints { get => glints; set { glints = value; Push(); } }

        // ---- the numbers ----
        /// <summary>wetspecocc: the occlusion's roughness r (Lagarde's exponent 2^(-16 r - 1)): 0 the sharpest; 0.1
        /// keeps ~5 % of the sky under a roof (0.22) and ~half under a crown (0.55) at a chase camera's look.</summary>
        public static float WetSORough = 0.10f;
        /// <summary>wetspecocc: the sky map's answer is blended over a world cell this many metres wide
        /// (PSXSunShadow.cginc PSXSkyOpenSoft): one tap drew a deck's footprint as a jagged hard line in the water.</summary>
        public static float WetSOCellM = 2.5f;
        /// <summary>wetspecocc: true = every wet point blends its cell's four corners (the ramp both sides of a
        /// deck's outline, four taps everywhere); false = only a point under something does (one tap on open road,
        /// the ramp inward from the outline).</summary>
        public static bool WetSOFull = false;
        /// <summary>retroreflect: the return's gain over the beam's diffuse plateau (sign sheeting; the paint takes
        /// PSX/Lit's RETRO_PAINT of it).</summary>
        public static float RetroGain = 6.0f;
        /// <summary>retroreflect: the lobe, exp2(-K (1 - cos a)) on the observation angle a: K 1000 halves it at ~2.1
        /// degrees (paint 40 m ahead seen from the chase camera, ~2.5 degrees), a tenth at ~4.9; from the driver's
        /// seat (under a degree) it is nearly whole.</summary>
        public static float RetroLobeK = 1000f;
        /// <summary>retroreflect: the share of the beam a sheet above the low beam's flat top still gets (the
        /// beam's light over its cut-off, which a diffuse surface shows as nothing and a sign returns).</summary>
        public static float RetroAboveCut = 0.15f;
        /// <summary>lampglints: the Blinn-Phong power of a lamp's glint in glass and metal: 400 is a lamp's image
        /// ~7 degrees across, the haze of a pane that is not quite flat (220, the first cut, was a broad dim sheen
        /// over the wall; 1200 a pin seen almost nowhere).</summary>
        public static float GlintPow = 400f;
        /// <summary>lampglints: the glints' gains on glass (x its Fresnel, ~0.05-0.15 seen square-on: a lamp's
        /// image is the head's brightness, not the light it throws) and on metal (x its albedo).</summary>
        public static float GlintGlass = 20f, GlintMetal = 3f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        public static void Init() => Push();

        public static void Push()
        {
            Shader.SetGlobalVector(WetSOId, new Vector4(wetSO ? 1f : 0f, WetSORough, Mathf.Max(WetSOCellM, 0.25f), WetSOFull ? 1f : 0f));
            Shader.SetGlobalVector(RetroId, new Vector4(retro ? 1f : 0f, RetroGain, RetroLobeK, RetroAboveCut));
            Shader.SetGlobalVector(GlintId, new Vector4(glints ? 1f : 0f, GlintPow, GlintGlass, GlintMetal));
        }
    }
}
