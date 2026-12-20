using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// CARS-1219 (owner 12-19, slide 10: "Need license plate lights for cars"). Every car - the player's, rivals and
    /// traffic - lights its rear plate with the running lamps: a small warm incandescent wash over the plate panel,
    /// brightest under the lamp at its top edge, the way a 1999 car's two 5 W plate bulbs light it. No light source of
    /// its own: one additive quad per car (PSX/Glow, one shared material), on and off with the tail lamps.
    ///
    /// Where: <see cref="Table"/> (PlateLamps.Table.cs), measured on every shell by PlateLampProbe.Measure - the flat
    /// upright panel on the centre line nearest under the tail-lamp line. A shell not in it: a hand under the tail lamps.
    /// LAB row "platelamps" (PSX_PLATELAMPS=0 = none, as PC132).
    /// </summary>
    public static partial class PlateLamps
    {
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_PLATELAMPS") != "0";

        /// <summary>A US plate is 12 x 6 in; the lit patch is the plate and a finger of panel round it.</summary>
        public static readonly Vector2 Size = new Vector2(0.34f, 0.17f);
        /// <summary>Incandescent, a touch warmer than the headlamp's halogen.</summary>
        public static readonly Color Warm = new Color(1.00f, 0.82f, 0.58f);
        /// <summary>PSX/Glow strength: a lit plate, well under the halation knee (no halo, no star).</summary>
        public const float Strength = 0.45f;

        /// <summary>The plate's centre and outward normal in the car's frame, from the table; false if the shell was
        /// not measured.</summary>
        /// <summary>TOOLS: a fresh measurement (PlateLampProbe.Measure) read before the compiled table, so one editor
        /// job can measure and shoot.</summary>
        public static System.Collections.Generic.Dictionary<string, Vector4> Measured;

        public static bool For(string key, out Vector3 pos, out Vector3 normal)
        {
            Vector4 v = default;
            if (!string.IsNullOrEmpty(key) && ((Measured != null && Measured.TryGetValue(key, out v)) || Table.TryGetValue(key, out v)))
            {
                pos = new Vector3(0f, v.x, v.y);
                normal = new Vector3(0f, v.z, v.w).normalized;
                return true;
            }
            pos = Vector3.zero; normal = Vector3.back;
            return false;
        }

        public static int Count => Table.Count;

        static Texture2D washTex;
        /// <summary>The wash: a soft-edged rectangle, full at the top edge (the bulbs) falling to about half at the
        /// bottom. Generated, like CarLights' glow blob.</summary>
        public static Texture2D WashTex
        {
            get
            {
                if (washTex != null) return washTex;
                const int w = 64, h = 32;
                washTex = new Texture2D(w, h, TextureFormat.RGBA32, false)
                { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "PlateWash" };
                var px = new Color32[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float u = (x + 0.5f) / w, v = (y + 0.5f) / h;        // v 1 = top
                        float edge = Mathf.Clamp01(Mathf.Min(Mathf.Min(u, 1f - u) / 0.10f, Mathf.Min(v, 1f - v) / 0.14f));
                        edge = edge * edge * (3f - 2f * edge);
                        float fall = Mathf.Lerp(0.45f, 1f, v * v);
                        px[y * w + x] = new Color32(255, 255, 255, (byte)(edge * fall * 255f));
                    }
                washTex.SetPixels32(px);
                washTex.Apply();
                return washTex;
            }
        }
    }
}
