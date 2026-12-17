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
            // an asset (the city tree kit keeps references to it): made once, then copied over from its source each time
            string path = MatDir + "/" + src.name + "_" + tag + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(src); AssetDatabase.CreateAsset(m, path); }
            else m.CopyPropertiesFromMaterial(src);
            m.shader = src.shader;
            set(m);
            EditorUtility.SetDirty(m);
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

        /// <summary>The kit is staged (tools/plants-kit.ps1).</summary>
        internal static bool HasPlant(string form) => AssetDatabase.LoadAssetAtPath<GameObject>(PlantDir + "/Models/" + form + ".fbx") != null;
        static bool EnvOn(string key, bool dflt) { var e = System.Environment.GetEnvironmentVariable(key); return string.IsNullOrEmpty(e) ? dflt : e != "0"; }

        /// <summary>One of Codex's plants as a mesh-forest variant: his three levels, wood in slot 0 and leaf in slot 1, his own
        /// season maps per dress [winter, spring, summer, fall, snow] (the game's leaf recolouring is off on them: _LeafMean.w 0,
        /// no _LeafFall).</summary>
        internal static MeshForest.Variant PlantVariant(string form, string[] seasons, System.Func<string, string, Material> leafFor = null)
        {
            string group = form.Substring(0, form.IndexOf('_'));
            var v = LoadVariant(PlantDir + "/Models", form, PlantWoodMat(group), ".fbx");
            if (v == null) return null;
            if (v.mats.Length >= 2) for (int s = 0; s < v.mats.Length; s++) v.leafSub[s] = s == 1;
            else for (int s = 0; s < v.mats.Length; s++) v.leafSub[s] = true;
            v.leafDress = new Material[seasons.Length];
            for (int d = 0; d < seasons.Length; d++) v.leafDress[d] = leafFor != null ? leafFor(group, seasons[d]) : PlantLeafMat(group, seasons[d]);
            return v;
        }

        /// <summary>(plants-1217) CRAPE MYRTLES: Codex's in the places of the tinted grey willows (kit role Shrub; the willows'
        /// names are kept, so round 3's vase forms and the far cards follow), in bloom in summer, red-orange in fall.
        /// PSX_CITY_MYRTLE=0 = the willows.</summary>
        internal static bool CityMyrtleOn => EnvOn("PSX_CITY_MYRTLE", true) && HasPlant("CrapeMyrtle_A");
        internal static MeshForest.Variant CityMyrtle(int i) =>
            PlantVariant("CrapeMyrtle_" + "ABCA"[(i - 1) & 3], new[] { "Winter", "Summer", "Pink", "Fall", "Winter" });

        /// <summary>(plants-1217) THE WOOD'S EDGE: Codex's thicket in the places of the magnolia brush, his bramble in the cedar
        /// brush's (a third of the brush), drawn low to 190 m as the brush was; the bramble's fall red a step down.
        /// PSX_CITY_THICKET=0 = the owner's magnolia and cedar brush.</summary>
        internal static bool CityThicketOn => EnvOn("PSX_CITY_THICKET", true) && HasPlant("Thicket_A") && HasPlant("Blackberry_A");
        internal static MeshForest.Variant CityBrush(bool bramble)
        {
            var v = PlantVariant(bramble ? "Blackberry_B" : "Thicket_B", new[] { "Winter", "Summer", "Summer", "Fall", "Winter" },
                                 (g, s) => PlantLeafMatFor(g, s, false));
            if (v == null) return null;
            v.maxDist = 190f; v.thin = 0.55f; v.shadows = false;
            return v;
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
