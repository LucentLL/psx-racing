using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// FAR FOREST 2 (lure-far 12-06; LAB row "farforest2", World, live). The owner, after a test drive of Lake Lure
    /// on 12-06: "the distant mountains without trees looked very bare with 'tree textures' that only covered
    /// small portions. I reviewed Gran Turismo 2 and 4 and both look much better."
    ///
    /// What was measured (gtstudy1206): past the far tree cards (2.2 km from the eye) a mountainside was the
    /// painted canopy, 63-73 % smooth against 7 % on the real mountain, its fine texture 3.7-4.0 against 7.8;
    /// the ridges met the sky on a smooth line (0.9-5 turns per 100 px, GT4's forested hills 10-28); the tree
    /// band stopped on a near-straight line; the paint sat 1.11-1.24x brighter and 0.58-0.61x as saturated as
    /// the cards in front; and in winter the land past the cards read as bare tan earth.
    ///
    /// NEW (PSX/Lit _PSXFarForest2, all live): the far canopy keeps a forest's grain at every distance (the 9 m
    /// crowns while one spans about three pixels, their dark gaps only while a gap itself spans pixels; then
    /// 18-288 m groups of crowns, each drawn while it spans a pixel and a half - band-limited, world-anchored),
    /// evergreen specks, the stands' colours varied continuously, graded per dress toward the far cards
    /// (<see cref="Grade"/>, <see cref="Dress"/>); the far tree cards thinning out over a longer stretch
    /// (<see cref="Card"/>.x) and ending stand by stand, not on a circle round the eye (<see cref="Edge"/>); the
    /// land between the cards turning into canopy nearer (<see cref="Card"/>.zw). NO HAZE (the owner, 12-06: "No
    /// haze unless weather is foggy"): the far land's colour is its own canopy, rock and season. NOT in it: the
    /// ridges' crown fringe (job 1 of 12-06 drew it on every crest: dark blocky teeth along the skyline -
    /// withdrawn, the skyline is the land's own, as before).
    /// OLD = exactly the canopy as it was (every global below is read only under _PSXFarForest2).
    ///
    /// Tools override any constant with PSX_FF2_TEX / PSX_FF2_CARD / PSX_FF2_EDGE / PSX_FF2_GRADE&lt;dress&gt; /
    /// PSX_FF2_DRESS&lt;dress&gt; = "x,y,z,w" (dress 0 Winter, 1 Spring, 2 Summer, 3 Fall, 4 Snow).
    /// </summary>
    public static class FarForest2
    {
        static readonly int OnId = Shader.PropertyToID("_PSXFarForest2");
        static readonly int GradeId = Shader.PropertyToID("_PSXFF2Grade");
        static readonly int TexId = Shader.PropertyToID("_PSXFF2Tex");
        static readonly int CardId = Shader.PropertyToID("_PSXFF2Card");
        static readonly int DressId = Shader.PropertyToID("_PSXFF2Dress");
        static readonly int EdgeId = Shader.PropertyToID("_PSXFF2Edge");

        /// <summary>The row's default: OLD until every gate holds (see HANDOFF "LAKE LURE FAR MOUNTAINS 12-06").
        /// PSX_FARFOREST2=1 or the LAB row shows NEW.</summary>
        public static bool Default => false;
        static bool on = Env("PSX_FARFOREST2") ?? Default;

        public static bool On { get => on; set { on = value; Push(); } }

        /// <summary>Per dress (Winter, Spring, Summer, Fall, Snow): x luminance gain, y saturation gain, z warmth
        /// (+ warmer, - a cooler grey), w the evergreens' share gain. Fall from the study's measure (paint 1.11-1.24x
        /// the cards' brightness, 0.58-0.61x their saturation); winter greyer and cooler with more evergreens (white
        /// pine, hemlock and rhododendron in the coves: the leafless forest's dark specks), not the tan earth.</summary>
        public static readonly Vector4[] GradeDefault =
        {
            new Vector4(0.44f, 0.55f, -0.35f, 2.2f),   // Winter (12-06 fix: 0.60 left it 1.19x the cards' brightness, 0.52 1.27x)
            new Vector4(0.57f, 1.15f, 0.00f, 1.0f),    // Spring (12-06 fix: 0.64 was 1.13x the cards)
            new Vector4(0.59f, 1.15f, 0.00f, 1.0f),    // Summer (12-06 fix: 0.64 was 1.08x)
            new Vector4(0.76f, 1.15f, 0.06f, 1.2f),    // Fall (12-06 fix: 0.86 was 1.18x)
            new Vector4(1.00f, 1.00f, 0.00f, 1.0f),    // Snow
        };
        public static readonly Vector4[] Grade = (Vector4[])GradeDefault.Clone();

        /// <summary>Per dress: x the grain's strength (x _PSXFF2Tex.x), y how much of the 9 m crowns' own layer is
        /// drawn where they are big enough (a leafless wood from afar is a fine grey-brown, not a field of domes),
        /// z the darkest the grain takes a stand (x its mean: no near-black blotches), w the amplitude kept per
        /// octave (lower = finer: the small groups carry the grain, the big ones only a drift).</summary>
        public static readonly Vector4[] DressDefault =
        {
            new Vector4(1.00f, 0.35f, 0.62f, 0.50f),   // Winter (HISROWS 12-21: 2.5 was picked by a smoothness figure and cut a quarter of a hillside to two flat tones = the camouflage)
            new Vector4(1.30f, 1.00f, 0.50f, 0.55f),   // Spring
            new Vector4(1.30f, 1.00f, 0.50f, 0.55f),   // Summer
            new Vector4(1.10f, 1.00f, 0.50f, 0.55f),   // Fall (12-06 job 3b: 1.1 / 1.5 / 2.0 tried, 1.1 nearest the real smooth share and fine texture)
            new Vector4(1.00f, 0.60f, 0.55f, 0.72f),   // Snow
        };
        public static readonly Vector4[] Dress = (Vector4[])DressDefault.Clone();

        /// <summary>x grain (relative luminance per unit of noise), y amplitude kept per octave (when a dress gives
        /// none), z evergreen specks, w pixels a crown must span to be drawn as one (its dark gaps only where a gap spans pixels: 12-06 fix).</summary>
        public static readonly Vector4 TexDefault = new Vector4(0.60f, 0.72f, 0.85f, 3.0f);
        public static Vector4 Tex = TexDefault;
        /// <summary>x: the far tree cards' dissolve starts this many metres before the detail fade's own; y: rock on
        /// the steepest facets (old: every facet past ~37 degrees went grey); z..w: the land under the far cards
        /// turns into the canopy from z to w metres from the eye (old 300-1,800 m), so a gap between the cards shows
        /// more forest, not the floor (zw 0 = as old).</summary>
        /// (HISROWS 12-21) x was 450 and <see cref="EdgeDefault"/>.x 300: the row took the far trees away up to 750 m nearer the eye,
        /// on hills the owner calls bare. 0: every far tree stands as with the row off; the row only adds to the land behind them.
        public static readonly Vector4 CardDefault = new Vector4(0f, 0.55f, 500f, 1300f);
        public static Vector4 Card = CardDefault;
        /// <summary>x: metres a stand's far edge comes nearer (world-anchored), y: the stands' size in metres, z: the
        /// evergreen specks' lift toward the stand's colour (0 = the conifer colour itself), w unused.</summary>
        public static readonly Vector4 EdgeDefault = new Vector4(0f, 260f, 0.35f, 0f);
        public static Vector4 Edge = EdgeDefault;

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
            Edge = EnvVec("PSX_FF2_EDGE", EdgeDefault);
            for (int d = 0; d < Grade.Length; d++) Grade[d] = EnvVec("PSX_FF2_GRADE" + d, GradeDefault[d]);
            for (int d = 0; d < Dress.Length; d++) Dress[d] = EnvVec("PSX_FF2_DRESS" + d, DressDefault[d]);
            Push();
        }

        /// <summary>A dress was put on (SeasonDress.Apply): its grade and grain.</summary>
        public static void PushDress(int dress)
        {
            int d = Mathf.Clamp(dress < 0 ? (int)Season.Fall : dress, 0, Grade.Length - 1);
            Shader.SetGlobalVector(GradeId, Grade[d]);
            Shader.SetGlobalVector(DressId, Dress[d]);
        }

        public static void Push()
        {
            Shader.SetGlobalFloat(OnId, on ? 1f : 0f);
            Shader.SetGlobalVector(TexId, Tex);
            Shader.SetGlobalVector(CardId, Card);
            Shader.SetGlobalVector(EdgeId, Edge);
            PushDress(SeasonDress.AppliedDress);
        }
    }
}
