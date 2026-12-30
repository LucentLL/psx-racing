using System.Collections.Generic;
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

        // ---- how near the model is to the engine the car really has (INSPECT, pc149) ------------------------------------------------

        /// <summary>Own: this very engine. Family: the same family, another version of it (a smaller bore, no turbo). Layout: only the
        /// number and the row of its cylinders are right. None: no finished model at all.</summary>
        public enum Likeness { None, Layout, Family, Own }

        /// <summary>LAB row "standinengine": the inspection page also shows an engine of which only the layout is right, and says so.
        /// OFF: such a car keeps the drawing.</summary>
        public static bool ShowLayout = System.Environment.GetEnvironmentVariable("PSX_STANDINENGINE") == "1";

        /// <summary>Catalogue cars whose engine one of the three models is, or is a near relative of (the engine codes are from the
        /// engine table of 2026-12-28; every other car is Layout or None).</summary>
        static readonly Dictionary<string, (string model, Likeness how)> Known = new Dictionary<string, (string, Likeness)>
        {
            ["nissan_silvia_k_s__s13___91"] = (I4FR, Likeness.Own),
            ["nissan_240sx__96"] = (I4FR, Likeness.Own),
            ["nissan_silvia_k_s_aero__s14___93"] = (I4FR, Likeness.Own),
            ["sileighty__98"] = (I4FR, Likeness.Own),
            ["nissan_240sx__s14___96"] = (I4FR, Likeness.Own),
            ["nissan_silvia_spec_r_aero__s15___99"] = (I4FR, Likeness.Own),
            ["nismo_270r__94"] = (I4FR, Likeness.Own),
            ["honda_integra_type_r__dc2___95"] = (I4FF, Likeness.Own),
            ["honda_integra_type_r__dc2___98"] = (I4FF, Likeness.Own),
            ["honda_integra_type_r__dc2___99"] = (I4FF, Likeness.Own),
            ["spoon_integra_type_r__dc2___99"] = (I4FF, Likeness.Own),
            ["lexus_sc300__97"] = (I6FR, Likeness.Own),
            ["nissan_silvia_q_s__s13___91"] = (I4FR, Likeness.Family),
            ["nissan_silvia_q_s_aero__s14___93"] = (I4FR, Likeness.Family),
            ["nissan_silvia_q_s_aero__s14___96"] = (I4FR, Likeness.Family),
            ["nissan_silvia_spec_s_aero__s15___99"] = (I4FR, Likeness.Family),
            ["honda_cr_x_sir__90"] = (I4FF, Likeness.Family),
            ["honda_civic_sir_ii__eg___91"] = (I4FF, Likeness.Family),
            ["honda_civic_sir_ii__eg___92"] = (I4FF, Likeness.Family),
            ["honda_civic_sir_ii__eg___93"] = (I4FF, Likeness.Family),
            ["honda_civic_sir_ii__eg___95"] = (I4FF, Likeness.Family),
            ["honda_cr_x_del_sol_sir__92"] = (I4FF, Likeness.Family),
            ["honda_civic_type_r__ek___97"] = (I4FF, Likeness.Family),
            ["honda_civic_type_r__ek___98"] = (I4FF, Likeness.Family),
            ["honda_gathers_drider_civic_race_car__98"] = (I4FF, Likeness.Family),
            ["toyota_supra_2_5gt_twin_turbo_r__90"] = (I6FR, Likeness.Family),
            ["toyota_supra_sz_r__97"] = (I6FR, Likeness.Family),
            ["toyota_supra_rz__97"] = (I6FR, Likeness.Family),
            ["lexus_gs300__91"] = (I6FR, Likeness.Family),
        };
        /// <summary>For the self-test: the ids of that table.</summary>
        public static IEnumerable<string> KnownIds => Known.Keys;

        /// <summary>How near the model this car would wear is to its own engine.</summary>
        public static Likeness LikenessOf(CarSpec spec, EngineLibrary.Choice c)
        {
            if (!Active || spec == null) return Likeness.None;
            string e = Engine(c);
            if (System.Array.IndexOf(Engines, e) < 0) return Likeness.None;
            return Known.TryGetValue(spec.id, out var k) && k.model == e ? k.how : Likeness.Layout;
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
