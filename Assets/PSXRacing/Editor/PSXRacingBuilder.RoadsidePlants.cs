using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// PLANTS-1217: Codex's roadside plant kit (Assets/RoadsidePlants, gitignored, copied from the owner's art folder
    /// Roadside_Plants\Unity\RoadsidePlants). Its PSX/Lit materials as its Handoff.md asks: _MainTex + _HDNormal, two-sided,
    /// cut at 0.33, no affine; on the foliage _LeafVivid (1.035, 0.91, 1, 0) and _LeafMean.w = 0 so the game's uniform green
    /// does not paint over its own season maps (Summer / Fall / Winter, or Green for the evergreens); the wood (slot 0) keeps
    /// StemWood (StemMyrtle on the crape myrtle) in every season.
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        internal const string PlantDir = "Assets/RoadsidePlants";
        static readonly Dictionary<string, Material> plantMats = new Dictionary<string, Material>();

        /// <summary>The leaf material of one plant group in one season ("Summer", "Fall", "Winter"; evergreens wear Green).</summary>
        internal static Material PlantLeafMat(string group, string season)
        {
            string key = group + "|" + season;
            if (plantMats.TryGetValue(key, out var got) && got != null) return got;
            string tex = PlantDir + "/Textures";
            string bc = group + "_Leaves_" + season + "_overhaul1_hd", n = group + "_Leaves_overhaul1_hd_normal";
            if (FindTex(tex, bc) == null) { bc = group + "_Evergreen_Green_overhaul1_hd"; n = group + "_Evergreen_overhaul1_hd_normal"; }
            if (FindTex(tex, bc) == null) { Log("WARN: plants: no leaf map for " + group + " " + season); return null; }
            var m = NMLitMat("RP_" + group + "_" + season, tex, bc, n, null, true, Color.white);
            m.SetVector("_LeafVivid", new Vector4(1.035f, 0.91f, 1f, 0f));
            if (m.HasProperty("_LeafMean")) { var lm = m.GetVector("_LeafMean"); lm.w = 0f; m.SetVector("_LeafMean", lm); }
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
            if (m.HasProperty("_Cutoff")) m.SetFloat("_Cutoff", 0.33f);
            if (m.HasProperty("_Affine")) m.SetFloat("_Affine", 0f);
            EditorUtility.SetDirty(m);
            return plantMats[key] = m;
        }

        /// <summary>(plants-1217 round 2) The leaf a plant wears in the game. <paramref name="matched"/> false = Codex's own setting
        /// (<see cref="PlantLeafMat"/>), except the bramble's fall red a step down. Matched: in SUMMER the game's own leaf light, as
        /// every leaf on the stages (NMLitMat's _LeafVivid and the foliage look's luminance and hue, FoliageLook.Stamp; rosebay and
        /// laurel a step darker, towards the needles' value); in FALL his own maps with the value brought down to the wood's (ferns:
        /// pale straw, saturation halved). PSX_PLANT_FALLVALUE = the fall value (default 0.72).</summary>
        internal static Material PlantLeafMatFor(string group, string season, bool matched)
        {
            bool fall = season == "Fall";
            if (group == "CrapeMyrtle" && season == "Summer") season = "Pink";   // (crape myrtles in bloom in summer)
            if (!matched)
            {
                if (group != "Blackberry" || !fall) return PlantLeafMat(group, season);
                return Variant(group, season, "BrambleDown", m => { m.SetVector("_LeafVivid", new Vector4(0.75f, 0.80f, 1f, 0f)); });
            }
            if (!fall)
            {
                var src = PlantLeafMat(group, season);
                if (src == null) return null;
                return Variant(group, season, "Matched", m =>
                {
                    m.SetVector("_LeafVivid", new Vector4(LeafSaturation, LeafBrightness, 1f, 0f));
                    if (group == "Rosebay" || group == "MountainLaurel") m.color = new Color(0.78f, 0.80f, 0.74f);
                    FoliageLook.Stamp(m, m);
                });
            }
            float v = EnvF("PSX_PLANT_FALLVALUE", 0.72f);
            bool fern = group.EndsWith("Fern");
            return Variant(group, season, "MatchedFall", m =>
            {
                m.SetVector("_LeafVivid", new Vector4(fern ? 0.5f : (group == "Blackberry" ? 0.75f : 1.0f), fern ? v * 1.1f : v, 1f, 0f));
            });
        }

        static Material Variant(string group, string season, string tag, System.Action<Material> set)
        {
            string key = group + "|" + season + "|" + tag;
            if (plantMats.TryGetValue(key, out var got) && got != null) return got;
            var src = PlantLeafMat(group, season);
            if (src == null) return null;
            var m = new Material(src) { name = src.name + "_" + tag };
            set(m);
            return plantMats[key] = m;
        }

        /// <summary>(plants-1217) CODEX'S PIEDMONT TILE ON THE CITY'S GRASS: the CityGround materials (the fall dress and its
        /// winter / spring / summer copies; the snow turf stays) wear PiedmontSummer (PiedmontDormant in winter) at a 2 m repeat
        /// (the ground's UVs run 24 m a unit: scale 12), white, with its own normal. A material change only: no tile changes.
        /// PSX_CITY_PIEDMONT=0 = the old grass. Needs the kit staged (tools/plants-kit.ps1).</summary>
        internal static bool CityPiedmontDefault => true;
        static void PiedmontGround()
        {
            var e = System.Environment.GetEnvironmentVariable("PSX_CITY_PIEDMONT");
            bool on = string.IsNullOrEmpty(e) ? CityPiedmontDefault : e != "0";
            string tex = PlantDir + "/Textures/";
            var sum = AssetDatabase.LoadAssetAtPath<Texture2D>(tex + "PiedmontSummer_overhaul1_hd.png");
            var dor = AssetDatabase.LoadAssetAtPath<Texture2D>(tex + "PiedmontDormant_overhaul1_hd.png");
            if (!on || sum == null) { if (on) Log("City ground: no " + tex + "PiedmontSummer (tools/plants-kit.ps1) - the old grass"); return; }
            int n = 0;
            foreach (var d in new[] { "", "_Winter", "_Spring", "_Summer" })
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/CityGround" + d + ".mat");
                if (m == null) continue;
                bool dormant = d == "_Winter" && dor != null;
                m.mainTexture = dormant ? dor : sum; m.mainTextureScale = new Vector2(12f, 12f); m.color = Color.white;
                var nt = AssetDatabase.LoadAssetAtPath<Texture2D>(tex + (dormant ? "PiedmontDormant" : "PiedmontSummer") + "_overhaul1_hd_normal.png");
                if (nt != null && m.HasProperty("_HDNormal")) SetHDNormal(m, tex + (dormant ? "PiedmontDormant" : "PiedmontSummer") + "_overhaul1_hd_normal.png");
                EditorUtility.SetDirty(m); n++;
            }
            Log($"City ground: Codex's Piedmont tile on {n} grass materials (2 m repeat)");
        }

        /// <summary>The stems' wood (StemWood, or StemMyrtle for the crape myrtle) with its roughness and AO where PSX/Lit reads them.</summary>
        internal static Material PlantWoodMat(string group)
        {
            string stem = group == "CrapeMyrtle" ? "StemMyrtle" : "StemWood";
            if (plantMats.TryGetValue(stem, out var got) && got != null) return got;
            string tex = PlantDir + "/Textures";
            var m = NMLitMat("RP_" + stem, tex, stem + "_overhaul1_hd", stem + "_overhaul1_hd_normal", null, false, Color.white);
            foreach (var (prop, suf) in new[] { ("_HDRough", "_rough"), ("_HDAO", "_ao") })
            {
                var p = FindTex(tex, stem + "_overhaul1_hd" + suf);
                if (p != null && m.HasProperty(prop)) m.SetTexture(prop, AssetDatabase.LoadAssetAtPath<Texture2D>(p));
            }
            EditorUtility.SetDirty(m);
            return plantMats[stem] = m;
        }
    }
}
