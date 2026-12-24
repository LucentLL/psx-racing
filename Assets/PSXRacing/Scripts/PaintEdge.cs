using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// SOFT EDGES IN THE PAINT'S MIRROR (rearglass-1223; LAB row "paintedge", live, OFF until the owner has judged it). The
    /// clear coat has two brightness gates of its own (PSX/CarPaint darkW, softW) that cut a tree or a cloud out hard. On
    /// 12-17 they were made to fade away on light paint, by the LUMINANCE OF THE LIT paint from 0.06 to 0.22. Two holes:
    /// a strong red, orange or blue has a luminance of 0.03 to 0.11 in full sun, so it counts as black paint; and in
    /// shade every colour falls back towards the cut, silver from a light of 0.4 down, white from 0.2. NEW, by day: the
    /// brightest channel instead; <see cref="Sheet"/> 0 = of the lit paint, 1 = of the paint's own colour, the same in sun
    /// and shade. Black paint and the night are untouched. PSX_PAINTEDGE = 0 or 1 holds the row.
    /// </summary>
    public static class PaintEdge
    {
        static readonly int Id = Shader.PropertyToID("_PSXPaintEdge");
        static bool on = System.Environment.GetEnvironmentVariable("PSX_PAINTEDGE") == "1";
        static float sheet = 1f;

        public static bool On { get => on; set { on = value; Push(); } }
        public static float Sheet { get => sheet; set { sheet = Mathf.Clamp01(value); Push(); } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        public static void Init() => Push();

        static void Push() => Shader.SetGlobalVector(Id, new Vector4(on ? 1f : 0f, sheet, 0f, 0f));
    }
}
