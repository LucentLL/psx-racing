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
    ///   * evergreens (pines, spruce, laurel, rosebay, Christmas fern) to the green they have in fall;
    ///   * dead grass and fern to dull straw, held leaves to grey-brown, never brighter than they were;
    ///   * the beeches bare, near and far, in twigs without the old sheet's leaf outlines (<see cref="WinterTrees"/>), brown leaves on
    ///     the small beech only;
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
                                Straw = new Vector4(1.00f, 0.72f, 0.37f, 0.080f);
        const float HeldLum = 0.055f, HeldSat = 0.70f, FringeLum = 0.080f;
        /// <summary>By day PSX/Lit takes this off a leaf's colour (LEAF_ALBEDO_CUT, TREE_CALM_K: 0.30 both).</summary>
        const float DayCut = 0.30f;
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
        static Vector4 To(Kind kind) =>
            kind == Kind.Needle ? (Town ? FoliageLook.CityNeedle : FoliageLook.Needle) : kind == Kind.Green ? (Town ? CityGreen : Green) : Straw;

        /// <summary>How much of a leaf's light is left in winter: its kind's over what its sheet, tint and gain gave; never more than 1.</summary>
        static float Share(Material m, Kind kind)
        {
            var mean = Mean(m);
            float have = Lum(mean) * m.GetVector(VividId).y * (1f - DayCut);
            if (mean.w <= 0f || have <= 1e-4f) return 1f;
            return Mathf.Min(1f, (kind == Kind.Held ? HeldLum : kind == Kind.Fringe ? FringeLum : To(kind).w) / have);
        }

        /// <summary>A leaf material as it is worn in winter: a copy in its kind's colour at <paramref name="share"/> of its light. A far
        /// card takes the share of its own near leaves: the two were measured to the same light (TreeMatchGains.txt) and stay so.</summary>
        static Material Natural(Material m, Kind kind, float share, bool farSnow, Dictionary<Material, Material> made)
        {
            if (m == null || kind == Kind.AsItIs || !m.HasProperty(VividId) || m.GetVector(VividId).z < 0.5f) return m;
            if (made.TryGetValue(m, out var c) && c != null) return c;
            var old = m.GetVector(VividId);
            c = new Material(m) { name = m.name + "_winter145", hideFlags = HideFlags.DontSave };
            if (farSnow)
                // (a far card with the snow in its picture: its white stays, the green beside it is not neon)
                c.SetVector(VividId, new Vector4(0.70f, old.y, old.z, 0f));
            else
            {
                float hue = kind == Kind.Held ? 0f : kind == Kind.Fringe ? 0.6f : 0.80f;
                c.SetVector(VividId, new Vector4(kind == Kind.Held ? HeldSat : 0.90f, old.y * share, old.z, hue));
                var to = To(kind);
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
            var kind = KindOf(leaf, v.leafDress != null && v.leafDress.Length > 2 ? v.leafDress[(int)Season.Summer] : null);
            if (kind == Kind.AsItIs) return;
            float share = Share(leaf, kind);
            leaf = Natural(leaf, kind, share, false, made);
            far = Natural(far, kind, share, snow, made);
        }

        /// <summary>The city's pine cards at a freeway's edge (CityMeshTrees): their light to PC144's, as their own trees'.</summary>
        public static float CardGain(MeshForest.Variant pine, int dress)
        {
            if (!Worn(dress) || pine == null || pine.leafDress == null || dress >= pine.leafDress.Length) return 1f;
            var leaf = pine.leafDress[dress];
            var kind = KindOf(leaf, pine.leafDress[(int)Season.Summer]);
            return kind == Kind.Needle || kind == Kind.Green ? Share(leaf, kind) : 1f;
        }

        // ---- the pavement's fringe --------------------------------------------------------------------------------------------
        const string FringeName = "RP_PavementFringe";
        /// <summary>Is this one of the fringe's forms (Codex's four, one tuft every 1.2 m of both edges)?</summary>
        public static bool IsFringe(MeshForest.Variant v) =>
            v != null && v.leafDress != null && v.leafDress.Length == 5 && v.leafDress[0] != null && v.leafDress[0].name.StartsWith(FringeName);
    }
}
