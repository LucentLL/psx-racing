using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// (winter145) WINTER AS IT IS IN THE NC MOUNTAINS; LAB row "winterlook", live. PC144 on February 9, four faults, all of them only in
    /// winter: ferns, laurel and pines in neon green, half of the wood still in orange leaf, a row of ochre tufts along the pavement,
    /// and white torn patches on the brown ground whatever the weather.
    ///
    /// The cause of the first and third is one: the colour rule for leaves (<see cref="FoliageLook"/>) stops at the end of fall, and
    /// the leaf sheets are then drawn with the old gains (saturation x1.3, brightness x1.6) that were made for the pack's dull summer
    /// sheets. Here, in winter and in snow, every leaf that has those gains is brought to the light and dark of its kind:
    ///   * evergreens (pines, spruce, Christmas fern) to the green they have in fall, rosebay and laurel darker and duller;
    ///   * dead grass and fern to dull straw, held leaves to grey-brown, never brighter than they were;
    ///   * the beeches bare, near and far, in twigs without the old sheet's leaf outlines (<see cref="WinterTrees"/>), brown leaves on
    ///     the small beech only; the young maples, sourwoods and dogwoods without a leaf;
    ///   * the bare wood lighter (<see cref="WoodLift"/>), and the soft herbs gone to the ground;
    ///   * the pavement's fringe dull, and one tuft in four;
    ///   * no snow on the ground of a stage where the GROUND layer says there is none (<see cref="SeasonDress"/>), and where it says
    ///     patchy snow, thin snow with a soft edge (<see cref="PatchySnow"/>).
    /// Materials only (copies, made once a forest): no shader line, no draw more, and fewer tufts. Spring, summer and fall are not
    /// touched. The mountain stages and Charlotte; nothing in the city's tiles.
    /// PSX_WINTERLOOK=1 / 0.
    /// </summary>
    public static class WinterLook
    {
        /// <summary>The row's default: ONE static.</summary>
        public static readonly bool Default = false;   // (until the coordinator has seen the pictures)
        static bool on = EnvOr("PSX_WINTERLOOK", Default);
        static bool EnvOr(string k, bool d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v != "0"; }

        /// <summary>THE LAB ROW "winterlook", LIVE. False = PC144's winter.</summary>
        public static bool On
        {
            get => on;
            set
            {
                if (on == value) return;
                on = value;
                FoliageLook.Push(); SeasonDress.Redress(); MeshForest.RedressAll();
                var trees = PSXRacing.City.CityMeshTrees.Instance;
                if (trees != null) trees.RetunePineCards();
            }
        }
        /// <summary>For the LAB row: what this build has.</summary>
        public static string Built => WinterTrees.Built;

        /// <summary>Is this dress a winter one that the row changes here? (the coast keeps its own)</summary>
        public static bool Worn(int dress) => on && (dress == (int)Season.Winter || dress == Seasons.DressSnow) && (FoliageLook.Stage || FoliageLook.City);
        /// <summary>A stage's leaves in winter under the crown light they have in fall, whatever TREES: SUN AND SHADE says.</summary>
        public static bool StageLight => FoliageLook.Stage && Worn(SeasonDress.AppliedDress);

        // ---- the kinds of leaf ----------------------------------------------------------------------------------------------
        enum Kind { AsItIs, Needle, Green, Held, Dead, Fringe }

        /// <summary>rgb a hue (linear), w the luminance a leaf of the kind has by day (linear albedo).</summary>
        static readonly Vector4 Green = new Vector4(0.74f, 1.00f, 0.22f, 0.059f),      // FoliageLook's fall evergreen: Greens[3] x 0.80
                                CityGreen = new Vector4(0.66f, 1.00f, 0.24f, 0.056f),
                                Leather = new Vector4(0.72f, 1.00f, 0.40f, 0.034f),    // rosebay and mountain laurel: thick, dark, dull
                                Fern = new Vector4(0.74f, 1.00f, 0.32f, 0.045f),       // Christmas fern, flat on the litter
                                Straw = new Vector4(1.00f, 0.72f, 0.37f, 0.080f);
        const float HeldLum = 0.055f, HeldSat = 0.70f, FringeLum = 0.080f;
        /// <summary>By day PSX/Lit takes this off a leaf's colour (LEAF_ALBEDO_CUT, TREE_CALM_K: 0.30 both).</summary>
        const float DayCut = 0.30f;
        /// <summary>What a stage's far evergreen card needs over its near needles to be as light (measured).</summary>
        public static float FarNeedle = EnvF("PSX_WINTERFARNEEDLE", 1.9f);
        /// <summary>A FAR EVERGREEN HAS ITS TRUNK ON THE SAME CARD: drawn to the needles' colour, the grey bark went green (audit pictures,
        /// Gillespie Gap and the city, 12-26). So the card keeps its own hues, which are the needles' already, and only gives colour away.</summary>
        public static float FarSat = EnvF("PSX_WINTERFARSAT", 0.60f), TownFarSat = EnvF("PSX_WINTERFARSAT_CITY", 0.60f);
        /// <summary>The leaf gains of the builder start here (LeafBrightness 1.6); a sheet drawn at its own light is left alone.</summary>
        const float Lifted = 1.3f;

        static readonly int VividId = Shader.PropertyToID("_LeafVivid"), TargetId = Shader.PropertyToID("_LeafTarget"), TulipId = Shader.PropertyToID("_LeafTulip"),
                            NeedleId = Shader.PropertyToID("_NeedleShade");

        static bool IsLifted(Material m)
        {
            if (m == null || !m.HasProperty(VividId)) return false;
            var v = m.GetVector(VividId);
            return v.z > 0.5f && v.y >= Lifted;
        }
        static float Lum(Vector4 c) => 0.2126f * c.x + 0.7152f * c.y + 0.0722f * c.z;
        /// <summary>The mean leaf texel of a material's sheet under its tint (linear); w 0 = not known.</summary>
        static Vector4 Mean(Material m)
        {
            if (m == null || m.mainTexture == null) return Vector4.zero;
            var c = FoliageLook.MeanOf(m.mainTexture); var t = m.color.linear;
            return new Vector4(c.x * t.r, c.y * t.g, c.z * t.b, c.w);
        }

        static Kind KindOf(Material leaf, Material summer)
        {
            if (!IsLifted(leaf)) return Kind.AsItIs;
            if (leaf.HasProperty(NeedleId) && leaf.GetVector(NeedleId).x > 0f) return Kind.Needle;
            if (leaf.name.StartsWith(FringeName)) return Kind.Fringe;
            var c = Mean(leaf);
            if (c.w <= 0f) return Kind.AsItIs;
            // (an evergreen wears one sheet all year, and it is green)
            if (summer != null && summer.mainTexture == leaf.mainTexture && c.y > c.x) return Kind.Green;
            return c.x > c.y * 1.15f ? Kind.Held : Kind.Dead;
        }

        static bool Town => FoliageLook.City && !FoliageLook.Stage;
        static Vector4 To(Kind kind, string leaf) =>
            kind == Kind.Needle ? (Town ? FoliageLook.CityNeedle : FoliageLook.Needle)
            : kind != Kind.Green ? Straw
            : leaf.StartsWith("RP_Rosebay") || leaf.StartsWith("RP_MountainLaurel") ? Leather
            : leaf.StartsWith("RP_ChristmasFern") ? Fern
            : Town ? CityGreen : Green;

        /// <summary>How much of a leaf's light is left in winter: its kind's over what its sheet, tint and gain gave; never more than 1.</summary>
        static float Share(Material m, Kind kind)
        {
            var mean = Mean(m);
            float have = Lum(mean) * m.GetVector(VividId).y * (1f - DayCut);
            if (mean.w <= 0f || have <= 1e-4f) return 1f;
            return Mathf.Min(1f, (kind == Kind.Held ? HeldLum : kind == Kind.Fringe ? FringeLum : To(kind, m.name).w) / have);
        }

        /// <summary>A leaf material as it is worn in winter: a copy in its kind's colour at <paramref name="share"/> of its light. A far
        /// card takes the share of its own near leaves: the two were measured to the same light (TreeMatchGains.txt) and stay so.</summary>
        static Material Natural(Material m, Kind kind, float share, bool farSnow, Dictionary<Material, Material> made, bool card = false)
        {
            if (m == null || kind == Kind.AsItIs || !m.HasProperty(VividId) || m.GetVector(VividId).z < 0.5f) return m;
            if (made.TryGetValue(m, out var c) && c != null) return c;
            var old = m.GetVector(VividId);
            c = new Material(m) { name = m.name + "_winter145", hideFlags = HideFlags.DontSave };
            if (farSnow)
                // (a far card with the snow in its picture: its white stays, the green beside it is not neon)
                c.SetVector(VividId, new Vector4(0.70f, old.y, old.z, 0f));
            else if (card && (kind == Kind.Needle || kind == Kind.Green))
                c.SetVector(VividId, new Vector4(Town ? TownFarSat : FarSat, old.y * share, old.z, 0f));
            else
            {
                float hue = kind == Kind.Held ? 0f : kind == Kind.Fringe ? 0.6f : 0.80f;
                c.SetVector(VividId, new Vector4(kind == Kind.Held ? HeldSat : 0.90f, old.y * share, old.z, hue));
                var to = To(kind, m.name);
                if (hue > 0f) c.SetColor(TargetId, new Color(to.x, to.y, to.z, 1f).gamma);
                // (each plant a little warmer or cooler than the next, as the fall rule has it; no share in another colour)
                if (c.HasProperty(TulipId)) c.SetColor(TulipId, new Color(1f, 1f, 1f, 0.0001f));
            }
            made[m] = c;
            return c;
        }

        /// <summary>One species of a forest in a winter dress (MeshForest.DressMaterials): its leaves and its far card.</summary>
        public static void Dress(MeshForest.Variant v, int dress, Material[] kitDress, Dictionary<Material, Material> made, ref Material leaf, ref Material far)
        {
            if (v == null || leaf == null) return;
            bool snow = dress == Seasons.DressSnow;
            if (leaf.name.StartsWith("NM_beech_leaves_painted") || leaf.name.StartsWith("NM_beech_twigs"))
            {
                var t = WinterTrees.For(v.matchLod);
                if (t != null) { leaf = t.leaf; if (far != null) far = snow && t.farSnow != null ? t.farSnow : t.far; }
                else if (v.matchLod == null && far == null && WinterTrees.Twigs != null) leaf = WinterTrees.Twigs;
                else if (leaf.name.StartsWith("NM_beech_leaves_painted"))
                {
                    if (kitDress != null && dress < kitDress.Length) leaf = kitDress[dress];
                    if (far != null) far = Natural(far, Kind.Held, Share(far, Kind.Held), snow, made);
                }
                return;
            }
            // (maple, sourwood and dogwood drop every leaf: a young beech or oak holds some)
            var sprig = far == null ? WinterTrees.Sapling(leaf.name) : null;
            if (sprig != null) { leaf = sprig; return; }
            var kind = KindOf(leaf, v.leafDress != null && v.leafDress.Length > 2 ? v.leafDress[(int)Season.Summer] : null);
            if (kind == Kind.AsItIs) return;
            float share = Share(leaf, kind);
            leaf = Natural(leaf, kind, share, false, made);
            // (a stage's far evergreen was a third darker than the tree it stands for: TreeMatchAudit at Gillespie Gap, winter, 16 species)
            far = Natural(far, kind, kind == Kind.Needle && !Town ? share * FarNeedle : share, snow, made, true);
        }

        // ---- the bare wood ----------------------------------------------------------------------------------------------------
        /// <summary>BARK STANDS IN THE LIGHT IN WINTER. A trunk's shaded side has a tenth of its sunny side's light here; in a bare wood
        /// under an open sky with leaf litter below it is about a fifth, and in photos of these very places (Gillespie Gap, the Little
        /// Switzerland tunnel, Linn Cove: ART/Reference_Photos/Ridge_Coast_2026-12-25) bare woods have a middle value of 60, the light
        /// trunks 100 to 150; the row had 39 and 60 to 90. The light is the shader's and stays: bark, twigs and far card together are
        /// this much lighter (linear), so that near and far stay one tree.</summary>
        public static float WoodLift = EnvF("PSX_WINTERWOOD", 1.7f), TownWoodLift = EnvF("PSX_WINTERWOOD_CITY", 1.4f);
        static float EnvF(string k, float d) => float.TryParse(System.Environment.GetEnvironmentVariable(k), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : d;

        /// <summary>A tree that stands without its leaves in this dress (or with the few a small beech keeps): trunk and limbs of its own, and
        /// for leaves nothing, twigs or held leaves.</summary>
        public static bool BareTree(MeshForest.Variant v, Material leaf)
        {
            if (v == null || v.leafSub == null || (v.height < 2.5f && !WinterTrees.IsSapling(leaf))) return false;
            bool leaves = false, wood = false;
            foreach (bool s in v.leafSub) { leaves |= s; wood |= !s; }
            return leaves && wood && (leaf == null || leaf.name.StartsWith("NM_beech") || WinterTrees.IsSapling(leaf));
        }
        /// <summary>Its bark, twigs or far card as they are worn in winter: the same material, lighter.</summary>
        public static Material Wood(Material m, Dictionary<Material, Material> made)
        {
            float k = Town ? TownWoodLift : WoodLift;
            if (m == null || k <= 0f || Mathf.Approximately(k, 1f)) return m;
            if (made.TryGetValue(m, out var c) && c != null) return c;
            var t = m.color.linear;
            c = new Material(m) { name = m.name + "_winter145", hideFlags = HideFlags.DontSave };
            c.color = new Color(t.r * k, t.g * k, t.b * k, m.color.a).gamma;
            made[m] = c;
            return c;
        }

        /// <summary>The city's pine cards at a freeway's edge (CityMeshTrees): their light to PC144's, as their own trees'.</summary>
        public static float CardGain(MeshForest.Variant pine, int dress)
        {
            if (!Worn(dress) || pine == null || pine.leafDress == null || dress >= pine.leafDress.Length) return 1f;
            var leaf = pine.leafDress[dress];
            var kind = KindOf(leaf, pine.leafDress[(int)Season.Summer]);
            return kind == Kind.Needle || kind == Kind.Green ? Share(leaf, kind) : 1f;
        }

        /// <summary>The wood's soft herbs (the pack's plant_beech_forest and shaggy_soldier): gone to the ground in winter. Pale green leaves on
        /// bare stalks in February were theirs.</summary>
        public static bool IsHerb(MeshForest.Variant v) =>
            v != null && v.lods != null && v.lods.Length > 0 && v.lods[0] != null &&
            (v.lods[0].name.StartsWith("plant_beech_forest", System.StringComparison.OrdinalIgnoreCase) || v.lods[0].name.StartsWith("shaggy_soldier", System.StringComparison.OrdinalIgnoreCase));

        // ---- the pavement's fringe --------------------------------------------------------------------------------------------
        const string FringeName = "RP_PavementFringe";
        /// <summary>Is this one of the fringe's forms (Codex's four, one tuft every 1.2 m of both edges)?</summary>
        public static bool IsFringe(MeshForest.Variant v) =>
            v != null && v.leafDress != null && v.leafDress.Length == 5 && v.leafDress[0] != null && v.leafDress[0].name.StartsWith(FringeName);
    }
}
