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
    /// NEW (PSXCarBeads.cginc): beads on every painted panel, dense on the ones that face the sky; from the rain
    /// falling or the film it leaves (_PSXCarWet), none on a dry car; each bead a water dome that mirrors the
    /// world along its own normal and holds a spark of the sun, the lamp table, the sky and a following car's
    /// beams; a spark or bead under a pixel keeps its energy (one-pixel kernel on the true footprint), so it reads
    /// the same at every distance and in every viewer. The glass keeps its beads as they were.
    /// Pushed as the global _PSXCarBeads.x (1 NEW); an unset global is the OLD look. PSX_CARBEADS=0: OLD.
    /// </summary>
    public static class CarBeads
    {
        static readonly int Id = Shader.PropertyToID("_PSXCarBeads");
        static bool on = System.Environment.GetEnvironmentVariable("PSX_CARBEADS") != "0";

        /// <summary>The row's default.</summary>
        public static bool Default => true;

        public static bool On { get => on; set { on = value; Push(); } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        public static void Push() => Shader.SetGlobalVector(Id, new Vector4(on ? 1f : 0f, 0f, 0f, 0f));
    }
}
