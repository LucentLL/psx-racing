using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE SUN IN A CAR'S GLASS (glasssun-1224; LAB row "glasssun", live, OLD until its picture is seen). The paint shader's
    /// glint for the sun is a power of N.H, 320 on glass: half its light at 3.8 degrees of the normal, so 7.5 degrees of
    /// the mirror ray each side, and far over white to twice that - from behind, a fifth of a rear window went white with
    /// a soft edge (noon 12-24: the full-size police car, roadster_99), as if only that part of the pane mirrored.
    /// NEW, on glass by day: a small core where the pane's own mirror image of the sky shows the sun, and a faint narrow
    /// halo round it. The core never gets smaller than a pixel's own footprint on the mirror (it would flicker from frame
    /// to frame as the car turns); the sun behind a cloud or a tree has none, because the panorama is asked. The paint
    /// keeps its glint, and so does the glass at dusk and at night. PSX_GLASSSUN = 0 or 1 holds the row.
    /// </summary>
    public static class GlassSun
    {
        static readonly int Id = Shader.PropertyToID("_PSXGlassSun");
        static bool on = System.Environment.GetEnvironmentVariable("PSX_GLASSSUN") == "1";
        static float core = 0.5f, reach = 1.5f, halo = 0.15f;

        public static bool On { get => on; set { on = value; Push(); } }
        /// <summary>The core's radius, degrees (the real sun 0.27; the game's sky draws 1.0); 0 = no core.</summary>
        public static float Core { get => core; set { core = value; Push(); } }
        /// <summary>The halo's reach, degrees: a third of its middle there.</summary>
        public static float Reach { get => reach; set { reach = value; Push(); } }
        /// <summary>The halo's middle, x the sun's light.</summary>
        public static float Halo { get => halo; set { halo = value; Push(); } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        public static void Init() => Push();

        static void Push() => Shader.SetGlobalVector(Id, new Vector4(on ? 1f : 0f, core * Mathf.Deg2Rad, Mathf.Max(reach, 0.1f) * Mathf.Deg2Rad, halo));
    }
}
