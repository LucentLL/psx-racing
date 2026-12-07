using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// FAR FOREST 2 (lure-far 12-06; LAB rows "farforest2" and "farair", World, live). The owner, after a test
    /// drive of Lake Lure on 12-06: "the distant mountains without trees looked very bare with 'tree textures'
    /// that only covered small portions. I reviewed Gran Turismo 2 and 4 and both look much better."
    ///
    /// What was measured (gtstudy1206): past the far tree cards (2.2 km from the eye) a mountainside was the
    /// painted canopy, 63-73 % smooth against 7 % on the real mountain, its fine texture 3.7-4.0 against 7.8;
    /// the ridges met the sky on a smooth line (0.9-5 turns per 100 px, GT4's forested hills 10-28); the tree
    /// band stopped on a near-straight line; the paint sat 1.11-1.24x brighter and 0.58-0.61x as saturated as
    /// the cards in front; and in winter the land past the cards read as bare tan earth.
    ///
    /// NEW (PSX/Lit _PSXFarForest2, all live): the far canopy keeps a forest's grain at every distance (crowns
    /// while they span about two pixels, then 18-288 m groups of crowns, each drawn while it spans a pixel and a
    /// half - band-limited, world-anchored, so nothing shimmers), evergreen specks, the stands' colours varied
    /// continuously, graded per dress toward the far cards (<see cref="Grade"/>); the far tree cards thinning out
    /// over a longer stretch (<see cref="Card"/>.x) so the forest's edge is a gradient; the land between the cards
    /// turning into canopy nearer (<see cref="Card"/>.zw). NOT in it: the ridges' crown fringe (job 1 of 12-06 drew
    /// it on every crest: dark blocky teeth along the skyline and dark stripes down the spurs - withdrawn, the
    /// skyline is the land's own, as before).
    /// OLD = exactly the canopy as it was (every global below is read only under _PSXFarForest2).
    ///
    /// THE AIR (row "farair", an OPTION, default OFF by the owner's rule for any haze): the far land takes a
    /// warm grey with distance (the real Lake Lure mountain at 2-5 km sits at 0.45 of the roadside's colour
    /// distance from the sky, desaturated toward warm grey, not GT4's blue): <see cref="AirStartM"/>,
    /// <see cref="AirLengthM"/>, <see cref="AirMost"/> in TimeOfDay's blue-distance slot (LookChoices.AerialDepth).
    ///
    /// Tools override any constant with PSX_FF2_TEX / PSX_FF2_CARD / PSX_FF2_GRADE&lt;dress&gt; = "x,y,z,w".
    /// </summary>
    public static class FarForest2
    {
        static readonly int OnId = Shader.PropertyToID("_PSXFarForest2");
        static readonly int GradeId = Shader.PropertyToID("_PSXFF2Grade");
        static readonly int TexId = Shader.PropertyToID("_PSXFF2Tex");
        static readonly int CardId = Shader.PropertyToID("_PSXFF2Card");
        static readonly int CrownsId = Shader.PropertyToID("_PSXFF2Crowns");
        /// <summary>Per dress: how much of the 9 m crowns' own layer (domes and gaps) is drawn where they are big
        /// enough - a leafless wood seen from afar is a fine grey-brown, not a field of domes (job 1: "cobblestones").</summary>
        public static readonly float[] Crowns = { 0.25f, 1f, 1f, 1f, 0.6f };

        /// <summary>The row's default: OLD (12-06: the round's gates did not hold - no treeline, the colour distance
        /// moved away from the real mountain's, the far air reads dark in the editor, no second stage checked; see
        /// HANDOFF "LAKE LURE FAR MOUNTAINS 12-06"). PSX_FARFOREST2=1 or the LAB row shows NEW.</summary>
        public static bool Default => false;
        static bool on = Env("PSX_FARFOREST2") ?? Default;

        public static bool On { get => on; set { on = value; Push(); } }

        /// <summary>Per dress (Winter, Spring, Summer, Fall, Snow): x luminance gain, y saturation gain, z warmth
        /// (+ warmer, - a cooler grey), w the evergreens' share gain. Fall from the study's measure (paint 1.11-1.24x
        /// the cards' brightness, 0.58-0.61x their saturation); winter greyer and cooler with more evergreens (white
        /// pine, hemlock and rhododendron in the coves: the leafless forest's dark specks), not the tan earth.</summary>
        public static readonly Vector4[] GradeDefault =
        {
            new Vector4(0.60f, 0.60f, -0.35f, 2.2f),   // Winter
            new Vector4(0.64f, 1.15f, 0.00f, 1.0f),    // Spring
            new Vector4(0.64f, 1.15f, 0.00f, 1.0f),    // Summer
            new Vector4(0.86f, 1.15f, 0.06f, 1.2f),    // Fall
            new Vector4(1.00f, 1.00f, 0.00f, 1.0f),    // Snow
        };
        public static readonly Vector4[] Grade = (Vector4[])GradeDefault.Clone();
        /// <summary>x grain (relative luminance per unit of noise), y amplitude kept per octave, z evergreen specks,
        /// w pixels a crown must span to be drawn as one crown.</summary>
        public static readonly Vector4 TexDefault = new Vector4(0.60f, 0.72f, 0.85f, 3.0f);
        public static Vector4 Tex = TexDefault;
        /// <summary>x: the far tree cards' dissolve starts this many metres before the detail fade's own (it ran
        /// 1,900-2,200 m); y: rock on the steepest facets (old: every facet past ~37 degrees went grey); z..w: the
        /// land under the far cards turns into the canopy from z to w metres from the eye (old 300-1,800 m), so a gap
        /// between the cards shows more forest, not the floor (zw 0 = as old).</summary>
        public static readonly Vector4 CardDefault = new Vector4(450f, 0.55f, 500f, 1300f);
        public static Vector4 Card = CardDefault;

        /// <summary>THE AIR (row "farair", option, default OFF): where it starts, its length (1 - exp(-d / L)),
        /// and the most it takes.</summary>
        public const float AirStartM = 700f, AirLengthM = 7500f, AirMost = 0.62f;
        /// <summary>The air's colour: the sky's horizon colour taken this far toward a warm grey of its own
        /// luminance, times this share of that luminance.</summary>
        public const float AirGrey = 0.75f, AirLevel = 0.92f;
        /// <summary>PSX_AERIAL_OLDLAW=1: the blue distance v2 as it was (tools only).</summary>
        public static bool AirOldLaw => System.Environment.GetEnvironmentVariable("PSX_AERIAL_OLDLAW") == "1";

        /// <summary>The far air's row: LookChoices.AerialDepth, re-applied to the hour at once.</summary>
        public static bool Air
        {
            get => LookChoices.AerialDepth;
            set
            {
                LookChoices.AerialForce = value;
                var sun = GameObject.Find("Sun");
                if (TimeOfDay.HorizonM > 0f) TimeOfDay.Apply(TimeOfDay.Current, sun != null ? sun.GetComponent<Light>() : null);
            }
        }

        static bool? Env(string k)
        {
            var v = System.Environment.GetEnvironmentVariable(k);
            if (string.IsNullOrEmpty(v)) return null;
            return v != "0";
        }

        static Vector4 EnvVec(string k, Vector4 d)
        {
            var v = System.Environment.GetEnvironmentVariable(k);
            if (string.IsNullOrEmpty(v)) return d;
            var p = v.Split(',');
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            for (int i = 0; i < 4 && i < p.Length; i++)
                if (float.TryParse(p[i], System.Globalization.NumberStyles.Float, ci, out float f)) d[i] = f;
            return d;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        public static void Init()
        {
            Tex = EnvVec("PSX_FF2_TEX", TexDefault);
            Card = EnvVec("PSX_FF2_CARD", CardDefault);
            for (int d = 0; d < Grade.Length; d++) Grade[d] = EnvVec("PSX_FF2_GRADE" + d, GradeDefault[d]);
            Push();
        }

        /// <summary>A dress was put on (SeasonDress.Apply): its grade.</summary>
        public static void PushDress(int dress)
        {
            int d = Mathf.Clamp(dress < 0 ? (int)Season.Fall : dress, 0, Grade.Length - 1);
            Shader.SetGlobalVector(GradeId, Grade[d]);
            Shader.SetGlobalFloat(CrownsId, Crowns[d]);
        }

        public static void Push()
        {
            Shader.SetGlobalFloat(OnId, on ? 1f : 0f);
            Shader.SetGlobalVector(TexId, Tex);
            Shader.SetGlobalVector(CardId, Card);
            PushDress(SeasonDress.AppliedDress);
        }
    }
}
