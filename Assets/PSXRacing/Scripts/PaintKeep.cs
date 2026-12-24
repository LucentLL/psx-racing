using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// PAINT KEEPS ITS COLOUR (paintkeep-1224; LAB row "paintkeep", live, OFF until the owner has judged it). From behind in the
    /// shade his full-size sedan in dark red was brown and in green grey: the clear coat (PSX/CarPaint CLEAR_F0, CLEAR_FMAX)
    /// mirrors 12 % of the world face-on and 65 % at a flat angle, almost untinted, so a wide pale sky lies over a dark colour
    /// like a veil. On: a coloured paint mirrors an EVEN world with the share of a real lacquer (<see cref="Face"/> 4 % face-on,
    /// 36 % at a flat angle), and what stands out of it - lamps, the sun, the edge of a cloud, a gap in the trees - as before.
    /// Black, grey, silver and white paint, glass, chrome, trim and wet paint are the same in both. On 12-05 he asked for MORE
    /// reflection on coloured cars: this must not come on without him. PSX_PAINTKEEP = 0 or 1 holds the row.
    /// </summary>
    public static class PaintKeep
    {
        static readonly int Id = Shader.PropertyToID("_PSXPaintKeep");
        static bool on = System.Environment.GetEnvironmentVariable("PSX_PAINTKEEP") == "1";
        static float face = 0.04f;

        public static bool On { get => on; set { on = value; Push(); } }
        /// <summary>What the lacquer mirrors seen square on.</summary>
        public static float Face { get => face; set { face = Mathf.Clamp(value, 0f, 0.12f); Push(); } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        public static void Init() => Push();

        static void Push() => Shader.SetGlobalVector(Id, new Vector4(on ? 1f : 0f, face, 0f, 0f));
    }
}
