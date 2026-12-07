using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// FAR FOREST 3 (lure-far3 12-07; LAB row "farforest3", World, PC only, live). The owner, after a test drive of
    /// Lake Lure on 12-06: "the distant mountains without trees looked very bare with 'tree textures' that only
    /// covered small portions. I reviewed Gran Turismo 2 and 4 and both look much better." Round A (farforest2, a
    /// procedural grain on the painted canopy) read as camouflage smudges in winter and drew no treeline.
    ///
    /// NEW (PSX/Lit _PSXFarForest3, on materials the scene build gave a crown sheet, _FF3On):
    ///   * THE FAR CANOPY IS OUR OWN TREES SEEN FROM ABOVE: at the scene build the stage's own far trees (its far
    ///     forest's species in their planted shares, each dress's leaves or bare twigs, the evergreens dark) are
    ///     drawn from straight above through PSX/Lit's own albedo and scattered into a seamless crown sheet per dress
    ///     (PSXRacingBuilder.FarForest3: crowns, the dark gaps between them, the taller crowns over the lower). The
    ///     far land reads it in world space at true crown scale (<see cref="TileM"/> metres a sheet), mipped and
    ///     trilinear, so nothing shimmers at 2-9 km.
    ///   * A TREELINE ON THE RIDGES: upright strips on the far land's crests that make the skyline from the route
    ///     (found from the DEM at the build), world-anchored, their top a row of crowns, coloured from the same
    ///     sheet and lit as the land under them; dithered in past the far cards' reach (<see cref="Line"/>).
    ///   * NO SEAM AT THE CARDS' END: the sheet graded per dress to the far cards in front (<see cref="Grade"/>,
    ///     measured), and the cards' far edge ending stand by stand (<see cref="Edge"/>).
    ///   NO HAZE (the owner, 12-06): nothing greys the far land toward the sky.
    /// OLD = exactly as before (every global here is read only under _PSXFarForest3, and only on a material that
    /// carries a sheet). With farforest2 on as well, farforest3 wins on every material that carries a sheet.
    ///
    /// Tools override any constant with PSX_FF3_TILE / PSX_FF3_EDGE / PSX_FF3_LINE / PSX_FF3_GRADE&lt;dress&gt; =
    /// "x,y,z,w" (dress 0 Winter, 1 Spring, 2 Summer, 3 Fall, 4 Snow).
    /// </summary>
    public static class FarForest3
    {
        static readonly int OnId = Shader.PropertyToID("_PSXFarForest3");
        static readonly int GradeId = Shader.PropertyToID("_PSXFF3Grade");
        static readonly int TileId = Shader.PropertyToID("_PSXFF3Tile");
        static readonly int EdgeId = Shader.PropertyToID("_PSXFF3Edge");
        static readonly int LineId = Shader.PropertyToID("_PSXFF3Line");

        /// <summary>The row's default: OLD until every gate holds (HANDOFF "LAKE LURE FAR MOUNTAINS ROUND 3").
        /// PSX_FARFOREST3=1 or the LAB row shows NEW.</summary>
        public static bool Default => false;
        static bool on = Env("PSX_FARFOREST3") ?? Default;

        public static bool On { get => on; set { on = value; Push(); } }

        /// <summary>Metres one crown sheet covers on each axis, and its texels a side (the bake's own: 0.375 m a
        /// texel, a 10 m crown 27 texels).</summary>
        public const float TileM = 384f;
        public const int SheetPx = 1024;

        /// <summary>Per dress (Winter, Spring, Summer, Fall, Snow): x luminance gain, y saturation gain, z contrast
        /// about the sheet's own mean, w the stands' slow drift (300-900 m, world-anchored: no tile repeat reads).
        /// x / y MEASURED against the far tree cards in front (see HANDOFF).</summary>
        public static readonly Vector4[] GradeDefault =
        {
            // MEASURED 12-07 (FarForestShots "calib", Lake Lure, the study's stations at noon and afternoon, his dynamic
            // sky, 1,027 lines): the far land's luma against the far card band as seen (the cards and the land showing
            // between them), two passes; saturation the same way - job 3's, on job 3's sheets (job 3's frames use
            // exactly these). z (contrast) from job 2's fine texture against the real mountain's 7.8 (contrast 1.15
            // gave fall 18.9, summer / spring 11.6, winter 2.7): fall 0.55, summer / spring 0.8; winter 1.4 with job
            // 3's leafless crowns.
            // (z again from job 3's fine texture, ~ z x gain: fall 5.74 at 0.55, summer / spring 5.07 at 0.8, winter
            // 2.95 at 1.4 -> fall 0.75 and summer / spring 1.2 for the real 7.8; winter 2.1 for ~4.5 at its darker level)
            // (fix 12-07, D6: winter is a twig haze over the litter now, not dark crowns x 2.1 contrast - the cobbles)
            // (fix round 12-07, f3: winter MEASURED on the retuned twig haze at contrast 2.4, two passes, 14 frames: land /
            // cards median 1.012 (0.660-1.214), hue 12.3 deg apart)
            new Vector4(0.148f, 1.428f, 2.40f, 0.22f),   // Winter
            // (fix round 12-07, f2: MEASURED again on the fix's sheets - lattice stands, planted shares, 6 % openings -
            // two passes each at noon and afternoon: fall 12 frames, land / cards median 1.001 (0.890-1.439), hue 1.2 deg
            // apart; summer / spring 6 frames 1.001 (0.868-1.507), hue 0.8 deg)
            new Vector4(0.501f, 0.968f, 1.20f, 0.22f),   // Spring
            new Vector4(0.501f, 0.968f, 1.20f, 0.22f),   // Summer
            new Vector4(0.490f, 0.984f, 0.75f, 0.22f),   // Fall
            new Vector4(1.00f, 1.00f, 1.00f, 0.15f),     // Snow (not measured: no snow dress on Lake Lure's clear days)
        };
        public static readonly Vector4[] Grade = (Vector4[])GradeDefault.Clone();

        /// <summary>x 1 / the sheet's metres; y..z the land under the far cards turns into the sheet from y to z
        /// metres from the eye; w the sun the far canopy takes (its crowns' own shade is in the sheet).</summary>
        public static readonly Vector4 TileDefault = new Vector4(1f / TileM, 500f, 1300f, 0.88f);
        public static Vector4 Tile = TileDefault;
        /// <summary>x: the far tree cards' dissolve starts this many metres before the detail fade's own; y: metres a
        /// stand's far edge comes nearer (world-anchored); z: the stands' size (m); w unused.
        /// FIX 12-07 (review D1, blocker): 0 / 0 - the far cards end exactly as OLD. The pull (450 / 300) dissolved the
        /// cards standing on ridges 1.2-2.2 km away into see-through ghost crowns over a bare crest, where nothing
        /// replaces them (the treeline stands past 2.05 km from the route). Kept as a tool override (PSX_FF3_EDGE).</summary>
        public static readonly Vector4 EdgeDefault = new Vector4(0f, 0f, 260f, 0f);
        public static Vector4 Edge = EdgeDefault;
        /// <summary>The treeline strips: x..y dithered in from x to y metres from the eye (the far cards dissolve
        /// 1,980-2,200 m); z the crowns' spacing (m); w the canopy's mean top over the strip's foot (m: the foot
        /// stands <see cref="LineSinkM"/> under the land).</summary>
        public static readonly Vector4 LineDefault = new Vector4(1900f, 2250f, 8f, 24f);
        public static Vector4 Line = LineDefault;
        /// <summary>The strip's foot under the land (m) and its height (m) (the build's own).</summary>
        public const float LineSinkM = 10f, LineHeightM = 40f;
        /// <summary>The most PSX/Lit's crown profile (PSXFF3Top) rises over <see cref="Line"/>.w: a crown +3, a tall one
        /// +2, the clumps +3 and +2 (m). The build asserts Line.w + this stays under <see cref="LineHeightM"/> (a crown
        /// cut flat by the strip's own top drew job 1's battlements).</summary>
        public const float TopOverMeanM = 10f;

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
            Tile = EnvVec("PSX_FF3_TILE", TileDefault);
            Edge = EnvVec("PSX_FF3_EDGE", EdgeDefault);
            Line = EnvVec("PSX_FF3_LINE", LineDefault);
            for (int d = 0; d < Grade.Length; d++) Grade[d] = EnvVec("PSX_FF3_GRADE" + d, GradeDefault[d]);
            Push();
        }

        /// <summary>A dress was put on (SeasonDress.Apply): its grade, and the treeline's sheet for it (row on).</summary>
        public static void PushDress(int dress)
        {
            int d = Mathf.Clamp(dress < 0 ? (int)Season.Fall : dress, 0, Grade.Length - 1);
            Shader.SetGlobalVector(GradeId, Grade[d]);
            FarForest3Scene.ApplyAll(on, dress);
        }

        /// <summary>The globals, and every stage scene's far forest 3 parts (FarForest3Scene, fix 12-07 D9): row OFF =
        /// the treeline's renderers off and no sheet bound on any material - the scene draws and binds what a scene
        /// built without far forest 3 does.</summary>
        public static void Push()
        {
            Shader.SetGlobalFloat(OnId, on ? 1f : 0f);
            Shader.SetGlobalVector(TileId, Tile);
            Shader.SetGlobalVector(EdgeId, Edge);
            Shader.SetGlobalVector(LineId, Line);
            PushDress(SeasonDress.AppliedDress);
        }
    }
}
