using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE STREET LAMPS' STREAKS IN A CAR'S GLASS (rearglass-1223; LAB row "lampstreak", live, OLD until the owner has
    /// judged it). On a dry night the cars' lamp table holds no street lamp (NIGHT 3 keeps a dry road from glinting), and
    /// from the chase camera a rear window mirrors the sky 40 to 60 degrees up: the pane was right and dark. A real one
    /// wears a film of dust and damp, and each lamp he passes runs along it as a soft streak. PSXLamps.cginc
    /// PSXLampStreaks, from the glint table StreetLights fills (six lamps), on PSX/CarPaint's glass pixels alone.
    /// PSX_LAMPSTREAK = 0 or 1 holds the row.
    /// </summary>
    public static class LampStreak
    {
        static readonly int Id = Shader.PropertyToID("_PSXLampStreak");
        static bool on = System.Environment.GetEnvironmentVariable("PSX_LAMPSTREAK") == "1";
        static float gain = 0.16f, across = 0.070f, along = 0.120f;

        public static bool On { get => on; set { on = value; Push(); } }
        /// <summary>The streak's brightness, x the lamp table's light (2 at a street lamp).</summary>
        public static float Gain { get => gain; set { gain = value; Push(); } }
        /// <summary>How far the film's facets lean across the pane and down it, in radians of the normal: a lamp's own
        /// lens is +-0.014 at 9 m.</summary>
        public static float Across { get => across; set { across = value; Push(); } }
        public static float Along { get => along; set { along = value; Push(); } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        public static void Init() => Push();

        static void Push() => Shader.SetGlobalVector(Id, new Vector4(on ? 1f : 0f, gain, across, along));
    }
}
