using UnityEngine;

namespace PSXRacing
{
    /// <summary>ARROWS AND LETTERS WORN LIKE THE LINES (12-30). The owner: "the turn lane arrows and "only" lettering all looks
    /// very poor compared to the high quality road textures and road lines". Arrows, letters, stop bars, crosswalk bars and hatches
    /// lie on the asphalt (not on the gutter's pale concrete) and wear by the road's age: patches, tire tracks, rubber. All in
    /// PSXLit.shader (_PSXMarkWear); with ROAD SURFACE on. OFF until it has been judged in the game. LAB row "mark_wear".</summary>
    [UnityEngine.Scripting.Preserve]
    public static class MarkWear
    {
        public const string Env = "PSX_MARK_WEAR";
        static readonly int Id = Shader.PropertyToID("_PSXMarkWear");
        static bool on = System.Environment.GetEnvironmentVariable(Env) == "1";

        public static bool On
        {
            get => on;
            [UnityEngine.Scripting.Preserve]
            set { on = value; Push(); }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Push() => Shader.SetGlobalFloat(Id, on ? 1f : 0f);
    }
}
