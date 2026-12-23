using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE DAY'S SKY IN A CAR'S GLASS (rearglass-1223; LAB row "glasssky", live, OLD until the owner has judged it). The
    /// glass raises what it mirrors to a steep curve (PSX/CarPaint GLASS_CONTRAST 2.2, and up to x 2.6 on a clipped
    /// white): blue sky goes near black and a cloud twice as bright comes out about 13 times as bright - a white cut-out
    /// in the middle of a dark pane (noon 12-23: charger_70, both roadsters, the full-size saloons). NEW, by day and above
    /// the horizon: a curve near the sky's own, so the blue stands in the pane edge to edge and a cloud is a pale shape in
    /// it. Night, the road and the trees below the horizon: untouched. PSX_GLASSSKY = 0 or 1 holds the row.
    /// </summary>
    public static class GlassSky
    {
        static readonly int Id = Shader.PropertyToID("_PSXGlassSky");
        static bool on = System.Environment.GetEnvironmentVariable("PSX_GLASSSKY") == "1";
        static float curve = 0.6f, rise = 0.25f;

        public static bool On { get => on; set { on = value; Push(); } }
        /// <summary>The power on the luminance (OLD 1.2; 0 = a plain mirror).</summary>
        public static float Curve { get => curve; set { curve = value; Push(); } }
        /// <summary>The share of the lift a clipped white gets (OLD 1).</summary>
        public static float Rise { get => rise; set { rise = value; Push(); } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        public static void Init() => Push();

        static void Push() => Shader.SetGlobalVector(Id, new Vector4(on ? 1f : 0f, curve, rise, 0f));
    }
}
