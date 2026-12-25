using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// RAIN BEADS ON THE PAINT (carbeads 12-07, the afterdark round; the owner 12-01, over the black coupe in the
    /// rain: "Same car, in rain, is shiny on rear bumper, but matte hood/trunk lid with no water beads"). LAB row
    /// "carbeads" (Cars), live.
    ///
    /// The cause, in PSX/CarPaint (CARDROPS 2, PSXCarDrops.cginc): a bead was drawn as itself only while its radius
    /// was over 0.6 of the pixel's footprint measured along the footprint's LONG axis, so on the panels the chase
    /// camera sees at a grazing angle - the bonnet, the roof, the boot lid, exactly the ones that hold the water -
    /// every bead was swapped for its sub-pixel average and nearly vanished, while the rear panel seen square
    /// kept its speckle.
    ///
    /// NEW (PSXCarBeads.cginc): on the PAINT that faces the sky (the mask's paint class), CD2's own beads from the
    /// rain falling OR the film it leaves (_PSXCarWet), none on a dry car; each bead a water dome holding a spark of
    /// the sun, the lamp table, the sky and a following car's beams, and (drawn large) its own mirror of the world
    /// where that is brighter - never darker; a spark or bead under a pixel keeps its energy (one-pixel kernel on
    /// the true footprint), so it reads the same at every distance and in every viewer. The sides, the glass, trim,
    /// wheels, rivulets and snow keep the old look exactly.
    /// FIX ROUND (12-07): light paint (white, silver, yellow) shows each bead's dark rim, laid on the picture after the
    /// shoulder (a spark cannot read there); beads under a pixel are laid in through a bilinear tent from the 3 x 3
    /// cells round the pixel, a 14 mm level past that, then the mean - steady under sub-pixel motion.
    /// DEFAULT OLD: the GPU cost (~0.5 ms per million sky-facing wet paint pixels, measured over the roof) is not
    /// proven inside the 0.1 ms budget for a field of wet cars. PSX_CARBEADS=1 or the LAB row: NEW.
    /// NO DOTS (dots-1225): a bead under 3 pixels across is the panel's mean, no longer one dark pixel (Fade, on with the
    /// row; PSX_BEADFADE=0 or a probe's set:CarBeads.Fade:0 shows the dots again).
    /// Pushed as the global _PSXCarBeads.x (1 NEW), z (1 NO DOTS); an unset global is the OLD look.
    /// </summary>
    public static class CarBeads
    {
        static readonly int Id = Shader.PropertyToID("_PSXCarBeads");
        static bool on = System.Environment.GetEnvironmentVariable("PSX_CARBEADS") == "1";

        /// <summary>The row's default: OLD until the cost is proven (see above).</summary>
        public static bool Default => false;

        public static bool On { get => on; set { on = value; Push(); } }

        static bool fade = System.Environment.GetEnvironmentVariable("PSX_BEADFADE") != "0";
        /// <summary>A bead too small to see is not drawn as a dot (see above): part of the row, off only for a comparison.</summary>
        public static bool Fade { get => fade; set { fade = value; Push(); } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        public static void Push() => Shader.SetGlobalVector(Id, new Vector4(on ? 1f : 0f, 0f, fade ? 1f : 0f, 0f));
    }
}
