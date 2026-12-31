using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE MOUNTAIN STAGES' THREE LOOKS OF 12-31 (the owner's slides 14, 13 and 10 at Lake Lure), each a LAB row, OFF until he has seen it:
    ///   FarTrees   "I'm not a fan of things faded in from transparency": a far tree stood in a screen-door dither from 1.2 to 2.2 km. NEW:
    ///              every planted tree's far card is there from the start, however far, and none fades.
    ///   FarFloor   "Ground textures in the distance are distractingly plain/barren": past 70 m a wood's floor keeps its undergrowth, its
    ///              drifts of leaves, its stones and the shade of its trees (PSX/Lit PSXFarFloor; the leaf picture there is one flat brown).
    ///   WoodShade  "Racing at noon, the foliage in the shade is all fully lit up": a leaf in another's shadow kept half the sun, the
    ///              shadow map had a third of the say, and under a high sun the shade was filled 2.6 times. NEW: shade is shade.
    /// </summary>
    public static class MountainLook
    {
        static readonly int FarTreesId = Shader.PropertyToID("_PSXFarTreesAll"), FloorId = Shader.PropertyToID("_PSXFarFloor");
        /// <summary>How far a far card is drawn with FarTrees (m): past the longest stage.</summary>
        public const float FarTreesM = 16000f;
        static bool farTrees = Env("PSX_FARTREES"), farFloor = Env("PSX_FARFLOOR"), woodShade = Env("PSX_WOODSHADE");
        /// <summary>ON for the PC since PC152 (seen in play 12-31); PSX_...=0 the old look, 1 the new one.</summary>
        static bool Env(string k) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? PlatformProfile.PC : v != "0"; }

        public static bool FarTrees { get => farTrees; [UnityEngine.Scripting.Preserve] set { farTrees = value; Push(); } }
        public static bool FarFloor { get => farFloor; [UnityEngine.Scripting.Preserve] set { farFloor = value; Push(); } }
        public static bool WoodShade { get => woodShade; [UnityEngine.Scripting.Preserve] set { if (woodShade == value) return; woodShade = value; Wood(); FoliageLook.Push(); } }

        /// <summary>FoliageLook.Light / Shade / Wrap with WoodShade (x the shade's light, y the sun's, z the crown's density, w the sun
        /// left in a leaf's shadow; x the shadow map's say).</summary>
        public static Vector4 Light = new Vector4(6.5f, 0.74f, 0.75f, 0.12f), Shade = new Vector4(0.80f, 0.50f, 0.55f, 0.75f); public static float Wrap = 0.45f;
        static Vector4 lightWas, shadeWas; static float wrapWas; static bool kept;
        static void Wood()
        {
            if (!kept) { lightWas = FoliageLook.Light; shadeWas = FoliageLook.Shade; wrapWas = FoliageLook.Wrap; kept = true; }
            FoliageLook.Light = woodShade ? Light : lightWas; FoliageLook.Shade = woodShade ? Shade : shadeWas; FoliageLook.Wrap = woodShade ? Wrap : wrapWas;
        }

        /// <summary>The city's trees keep the shade they were judged with (FoliageLook.Push in the town).</summary>
        public static Vector4 TownShade => kept ? shadeWas : FoliageLook.Shade; public static float TownWrap => kept ? wrapWas : FoliageLook.Wrap;

        public static void Push() { Shader.SetGlobalFloat(FarTreesId, farTrees ? 1f : 0f); Shader.SetGlobalFloat(FloorId, farFloor ? 1f : 0f); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot() { Push(); if (woodShade) { Wood(); FoliageLook.Push(); } }
    }
}
