using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// PAINT REFLECTS ON EVERY COLOUR (paintrefl 12-05; the owner: "Currently black cars look great (because they
    /// are like windows), but non-black cars look dirty and with few reflections ... Make sure something is
    /// functional for older models"). LAB row "paintrefl" (Cars), live.
    ///
    /// The cause, in PSX/CarPaint: glass was "dark and colourless" on the sheet, so black PAINT took the glass
    /// path (a sharp, high-contrast mirror) while paint of any other colour took the coat path, whose
    /// reflection was mixed in as lit * (1 - k) + world * k - every dark thing the coat mirrored (the road, the
    /// shade under the car, a dark wall) pulled a white, red or yellow panel toward grey.
    ///
    /// NEW: (1) what is glass / bright metal / trim / paint comes from the shell's material mask
    /// (<see cref="CarMatMask"/>: a delivered <c>&lt;shell&gt;_matmask_hd.png</c>, or the fallback baked per shell
    /// in the editor), so black paint is paint and its windows are glass; (2) paint of every colour is a clear
    /// coat whose reflection sits ON TOP of the colour (shown where brighter than the paint, never darker than
    /// the paint with reflections off), as sharp as the black car's was. OLD: the look before this round.
    /// Pushed as the global _PSXPaintRefl (1 NEW); an unset global is the OLD look.
    /// </summary>
    public static class PaintRefl
    {
        static readonly int Id = Shader.PropertyToID("_PSXPaintRefl");
        static bool on = System.Environment.GetEnvironmentVariable("PSX_PAINTREFL") == "1";   // default OLD until no current shell loses a window (HANDOFF 12-05 follow-up)

        /// <summary>The row's default (OLD for now).</summary>
        public static bool Default => false;

        public static bool On { get => on; set { on = value; Push(); } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        public static void Push() => Shader.SetGlobalFloat(Id, on ? 1f : 0f);
    }
}
