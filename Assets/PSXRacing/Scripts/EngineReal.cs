using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE FINISHED ENGINES IN PLACE OF THE STAND-INS (engines147-1228; LAB row "realengines", PC only, OFF until
    /// the owner has seen them). Codex's models, baked by Editor/EngineRealBaker.cs into the same prefab format
    /// (<see cref="EngineKitDef"/>), beside the stand-ins:
    ///
    ///   ENG_I4_FR + Bay_Kit_FR   an inline-4 along the car (SR20DET) and its bay kit
    ///   ENG_I4_FF + Bay_Kit_FF   an inline-4 across a front-drive car (B18C, no turbo) and its bay kit
    ///   ENG_I6_FR + Bay_Kit_FR   an inline-6 along the car (1JZ)
    ///
    /// Everything else keeps its stand-in: V6, V8, flat-4, flat-6, rotary, and an inline-4 with a turbo across the
    /// car. <see cref="EngineLibrary.Choice.key"/> stays the block shape (ENG_I4 ...) whatever stands in the bay:
    /// only the asset that is loaded differs. OFF loads nothing of this.
    /// </summary>
    public static class EngineReal
    {
        /// <summary>The row's own static.</summary>
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_REALENGINES") is string v ? v == "1" : PlatformProfile.PC;
        public static bool Active => On && PlatformProfile.PC;

        public const string I4FR = "ENG_I4_FR", I4FF = "ENG_I4_FF", I6FR = "ENG_I6_FR", KitFR = "Bay_Kit_FR", KitFF = "Bay_Kit_FF";
        public static readonly string[] Engines = { I4FR, I4FF, I6FR };
        public static readonly string[] Kits = { KitFR, KitFF };

        /// <summary>The asset for this car's engine: the finished model where there is one, else the stand-in.</summary>
        public static string Engine(EngineLibrary.Choice c)
        {
            if (!Active) return c.key;
            bool across = c.layout == EngineLayout.Transverse;
            if (c.key == EngineLibrary.I4 && !c.supercharger) return !across ? I4FR : c.turbos == 0 ? I4FF : c.key;
            if (c.key == EngineLibrary.I6 && !across && !c.supercharger) return I6FR;
            return c.key;
        }

        /// <summary>The bay kit that belongs to it.</summary>
        public static string Kit(EngineLibrary.Choice c)
        {
            string e = Engine(c);
            return e == I4FR || e == I6FR ? KitFR : e == I4FF ? KitFF : EngineLibrary.BayKit;
        }

        /// <summary>The relief of the HD set: a keyword the HD tier owns, so it is put on at load and never saved.</summary>
        public static void Dress(EngineKitDef d)
        {
            var m = d != null && !d.standIn ? d.material : null;
            if (m == null || !TextureHD.Want || m.IsKeywordEnabled(TextureHD.Keyword)) return;
#if UNITY_EDITOR
            bool was = UnityEditor.EditorUtility.IsDirty(m);
            m.EnableKeyword(TextureHD.Keyword);
            if (!was) UnityEditor.EditorUtility.ClearDirty(m);
#else
            m.EnableKeyword(TextureHD.Keyword);
#endif
        }

        /// <summary>The row was flipped: every bay in the place takes the other models, live.</summary>
        public static void Flip() => CarEngineBay.FlipModels();
    }
}
