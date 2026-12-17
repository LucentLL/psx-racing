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
            if (FindTex(tex, bc) == null && FindTex(tex, group + "_Evergreen_" + season + "_overhaul1_hd") != null) { bc = group + "_Evergreen_" + season + "_overhaul1_hd"; n = group + "_Evergreen_overhaul1_hd_normal"; }   // (verge-1217: the azalea's Bloom)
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
        // (verge-1217, the fair test: PC130's lawn is grass_7_city through the ENHANCED tier - the texhd bundle has no grass set -
        // and beside it at 3 and 30 m Piedmont reads as one flat olive felt, not clearly better: OFF by default; PSX_CITY_PIEDMONT=1 = on)
        internal static bool CityPiedmontDefault => false;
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

        /// <summary>(verge-1217) REAL GRASS: Codex's tall verge, fescue and broomsedge in the city tree kit, named "RP_" + form,
        /// group <see cref="CityVergeGroup"/> (picked by name only: CityMeshTrees.RealVerge puts them at the understory's grass
        /// cards' feet). His own leaf (it passed by picture as he set it), thinned from 48 m, gone by 120 m, no shadows.
        /// PSX_CITY_VERGE=0 = the kit without them.</summary>
        internal static bool CityVergeOn => EnvOn("PSX_CITY_VERGE", true) && HasPlant("TallVerge_A") && HasPlant("Fescue_A") && HasPlant("Broomsedge_A");
        internal const byte CityVergeGroup = 9;
        internal static readonly string[] CityVergeForms =
        {
            "TallVerge_A", "TallVerge_B", "TallVerge_C", "TallVerge_D", "Fescue_A", "Fescue_B", "Fescue_C", "Broomsedge_A", "Broomsedge_B", "Broomsedge_C",
        };
        internal static MeshForest.Variant CityVerge(string form)
        {
            var v = PlantVariant(form, new[] { "Winter", "Summer", "Summer", "Fall", "Winter" }, (g, s) => PlantLeafMatFor(g, s, false));
            if (v == null) return null;
            v.maxDist = 120f; v.thin = 0.4f; v.shadows = false;
            v.matchLod = null; v.matchDress = null; v.impostorDress = null;
            if (v.lods.Length > 3) v.lods[3] = null;
            return v;
        }

        /// <summary>(verge-1217) THE STAGES' UNDERSTORY: the owner's "red weeds" (PC128 slide 8; PC130 at Blowing Rock in October)
        /// were the understory's tinted beech seedlings and the meadow pack's maple bushes, large flat leaves in one scarlet in fall.
        /// Their places (PSXRacingBuilder.AddUnderstory: same feet, same count, every rule kept) now take Codex's red maple, sourwood
        /// and dogwood saplings (the seedlings' pool) and his rosebay and mountain laurel (the bushes' pool), and his Christmas and
        /// hay-scented ferns join the ground cover's pool, all in our own leaf light (PlantLeafMatFor matched, "PlantsMatch").
        /// PSX_STAGE_PLANTS=0 = the pack's seedlings and bushes as before.</summary>
        internal static bool StagePlantsOn => EnvOn("PSX_STAGE_PLANTS", true) && HasPlant("RedMaple_A") && HasPlant("Rosebay_A") && HasPlant("MountainLaurel_A") && HasPlant("ChristmasFern_A");
        static readonly string[] StageSaplings = { "RedMaple_A", "RedMaple_B", "Sourwood_A", "Sourwood_B", "FloweringDogwood_A", "FloweringDogwood_B" };
        static readonly string[] StageShrubs = { "Rosebay_A", "Rosebay_B", "Rosebay_C", "Rosebay_D", "MountainLaurel_A", "MountainLaurel_B", "MountainLaurel_C" };
        static readonly string[] StageFerns = { "ChristmasFern_A", "ChristmasFern_B", "ChristmasFern_C", "HayScentedFern_A", "HayScentedFern_B", "HayScentedFern_C" };
        /// <summary>(verge-1217 round 2) Where a bush's place takes rosebay / laurel: low-frequency noise (blobs of about 8 m: a
        /// clump of 3-7 plants), a lower bar on north-facing ground (it falls to +z). About 30 % of the bushes' places.</summary>
        internal static int StageEvergreenN, StageBushN, StageClearDropped, StageFernClamped;
        static bool StageEvergreenAt(float x, float z)
        {
            StageBushN++;
            float n = Mathf.PerlinNoise(x / 14f + 311.3f, z / 14f + 97.1f);
            bool north = StageLatticeY(x, z + 2f) < StageLatticeY(x, z - 2f) - 0.4f;
            bool yes = n > (north ? 0.56f : 0.62f);
            if (yes) StageEvergreenN++;
            return yes;
        }

        /// <summary>(verge-1217 round 2, the coordinator) Near the paved edge: nothing over 1 m within 4.5 m of it, nothing over
        /// 0.5 m within 2.5 m; his plants never scaled above 1.15, his ferns at their modelled size (at most 0.7 m). The large
        /// leaf at Blowing Rock's lane edge was one of his ferns in the ground cover's places: AddGroundCover scales the pack's
        /// small cover 1.5-2.6x and lets it stand 0.9 m off the edge, so a 0.7 m fern stood up to 1.8 m tall there.</summary>
        static bool CodexPlantFits(MeshTreeKit kit, float x, float z, bool overBore, ref float sc, int vi)
        {
            var v = kit.variants != null && vi >= 0 && vi < kit.variants.Length ? kit.variants[vi] : null;
            if (v == null) return true;
            bool codex = kit.codexFern.Contains(vi) || System.Array.IndexOf(kit.bushes, vi) >= 0 || System.Array.IndexOf(kit.smallBeech, vi) >= 0 || System.Array.IndexOf(kit.codexEvergreen, vi) >= 0;
            if (codex && sc > 1.15f) sc = 1.15f;
            if (kit.codexFern.Contains(vi) && v.height * sc > 0.7f) { sc = 0.7f / Mathf.Max(0.1f, v.height); StageFernClamped++; }
            if (overBore || !StageCorridor(x, z, 60f, out RoadFoot f)) return true;
            float edge = f.d - RoadWidth * 0.5f, hgt = v.height * sc;
            if ((edge < 2.5f && hgt > 0.5f) || (edge < 4.5f && hgt > 1.0f)) { StageClearDropped++; return false; }
            return true;
        }

        /// <summary>(verge-1217 round 2) The same limits over EVERY plant of the stage forest that is his or ground cover, whatever
        /// placed it (a canopy tree's swap to a sapling at 1.4-2.3x, a ledge plant, a bank's cover): his never above 1.15, his ferns at
        /// most 0.7 m; near the paved edge cover is brought down to the height allowed there, a woody plant that does not fit is
        /// hidden (scale ~0: the instance and its index stay, nothing draws). Trees, rocks and litter are left alone.</summary>
        static void StageNearEdgeLimits(MeshTreeKit kit, List<Vector4> inst, List<Vector2> sv)
        {
            if (kit == null || !kit.codexUnder) return;
            var cover = new HashSet<int>(kit.cover); var woody = new HashSet<int>(kit.bushes); woody.UnionWith(kit.smallBeech); woody.UnionWith(kit.codexEvergreen);
            int shrunk = 0, hidden = 0, clamped = 0;
            for (int i = 0; i < inst.Count; i++)
            {
                int vi = (int)sv[i].y; float sc = sv[i].x;
                bool isCover = cover.Contains(vi), isWoody = woody.Contains(vi);
                if (!isCover && !isWoody) continue;
                var v = kit.variants[vi];
                bool codex = isWoody || kit.codexFern.Contains(vi);
                if (codex && sc > 1.15f) { sc = 1.15f; clamped++; }
                if (kit.codexFern.Contains(vi) && v.height * sc > 0.7f) { sc = 0.7f / Mathf.Max(0.1f, v.height); clamped++; }
                float x = inst[i].x, z = inst[i].z;
                if (StageCorridor(x, z, 60f, out RoadFoot f) && !T3OverBore(f, x, z))
                {
                    float edge = f.d - RoadWidth * 0.5f;
                    float limit = edge < 2.5f ? 0.5f : edge < 4.5f ? 1.0f : float.MaxValue;
                    if (v.height * sc > limit)
                    {
                        if (isCover) { sc = limit / Mathf.Max(0.05f, v.height); shrunk++; }
                        else { sc = 0.0001f; hidden++; }
                    }
                }
                sv[i] = new Vector2(sc, vi);
            }
            Log($"Stage plants (verge-1217) near the paved edge: {shrunk} ground-cover plants brought down to the height allowed (0.5 m within 2.5 m, 1 m within 4.5 m), {hidden} woody plants hidden there, {clamped} scales clamped (his at most 1.15, ferns 0.7 m)");
        }

        /// <summary>(verge-1217 round 3) THE CITY'S SINGLE SHRUBS (lawns, medians, beds): Codex's evergreens, green all year, the
        /// azalea in bloom in spring (CityMeshTrees.AddBrush picks: clipped boxwood in a median bed, wax myrtle where the place
        /// is 2 m or more, else boxwood / azalea). The thicket and bramble stay at the wood's edge only.</summary>
        internal static readonly string[] CityShrubForms = { "Boxwood_A", "Boxwood_B", "Boxwood_Clipped", "Azalea_A", "Azalea_B", "WaxMyrtle_A", "WaxMyrtle_B" };
        internal static bool CityShrubsOn => EnvOn("PSX_CITY_SHRUBS", true) && HasPlant("Boxwood_A") && HasPlant("Azalea_A") && HasPlant("WaxMyrtle_A");
        internal static MeshForest.Variant CityShrub(string form)
        {
            bool azalea = form.StartsWith("Azalea");
            var v = PlantVariant(form, azalea ? new[] { "Green", "Bloom", "Green", "Green", "Green" } : new[] { "Green", "Green", "Green", "Green", "Green" },
                                 (g, s) => PlantLeafMatFor(g, s, false));
            if (v == null) return null;
            v.maxDist = 190f; v.thin = 0.55f; v.shadows = false;
            v.matchLod = null; v.matchDress = null; v.impostorDress = null;
            if (v.lods.Length > 3) v.lods[3] = null;
            return v;
        }

        const int StageConiferRoom = 18;
        static readonly string[] StageBramble = { "Blackberry_A", "Blackberry_B", "Blackberry_C" };
        static bool StagePlants(MeshTreeKit kit, List<MeshForest.Variant> list, List<int> small, List<int> bushes, List<int> cover)
        {
            var seasons = new[] { "Winter", "Summer", "Summer", "Fall", "Winter" };
            var sap = new List<int>(); var shr = new List<int>(); var bra = new List<int>(); var fernL = new List<int>(); int ferns = 0;
            void Add(string form, List<int> into, float maxD, float thin, bool shadows)
            {
                // (12-17, PC132: Mount Mitchell stood without one spruce or fir) the forest holds 128 kinds, and the conifers load after
                // these: 22 new plants left the store's spruce, fir and snags no room. The conifers' 18 places are kept free.
                if (list.Count >= 128 - StageConiferRoom) { Log("Stage plants: no room kept for " + form + " (the conifers' places)"); return; }
                var v = PlantVariant(form, seasons, (g, s) => PlantLeafMatFor(g, s, true));
                if (v == null) { Log("WARN: stage plants: no " + form); return; }
                v.maxDist = maxD; v.thin = thin; v.shadows = shadows;
                into.Add(list.Count); list.Add(v);
                Log($"Stage plants: {form} {v.height:0.0} m, tris {Tris(v.lods[0])}");
            }
            foreach (var f in StageSaplings) Add(f, sap, 220f, 0.45f, true);
            foreach (var f in StageShrubs) Add(f, shr, 220f, 0.45f, true);
            foreach (var f in StageBramble) Add(f, bra, 220f, 0.45f, false);
            if (sap.Count == 0 || shr.Count == 0) { Log("WARN: stage plants: the kit is incomplete - the pack's understory stays"); return false; }
            int c0 = cover.Count;
            foreach (var f in StageFerns) Add(f, fernL, 120f, 0.3f, false);
            cover.AddRange(fernL);
            ferns = cover.Count - c0;
            small.Clear(); small.AddRange(sap);
            // (verge-1217 round 2, the coordinator: the fall wood turned evergreen) the bushes' places are mostly his saplings and
            // bramble in fall colour; rosebay and laurel only in low-frequency clumps (AddUnderstory, StageEvergreenShare)
            bushes.Clear(); bushes.AddRange(sap); bushes.AddRange(bra);
            kit.codexEvergreen = shr.ToArray();
            kit.codexFern = new HashSet<int>(fernL);
            Log($"Stage plants: {sap.Count} saplings in the seedlings' places, {sap.Count + bra.Count} saplings and bramble in the bushes' places with {shr.Count} rosebay / laurel in clumps (the maple and cherry bushes out), {ferns} ferns among the ground cover");
            return true;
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
