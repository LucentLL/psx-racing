using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// (relief 12-25, LAB "hdrelief") EVERY NORMAL MAP THE RIGHT WAY ROUND. PSX/Lit builds the frame a normal map is read in from the
    /// screen's derivatives; the meshes carry no tangents. That frame lacked the sign of the way the picture is drawn: Unity draws into a
    /// texture bottom to top, the sign is negative there, and both axes pointed backwards. On every HD surface - roads, walls, ground, bark
    /// and leaves - a bump was lit as a dent and a joint as a ridge, and a pane's rim mirrored the sky from the wrong side. The rock of the
    /// cuts has its own frame, turned the wrong way on the faces that look west and north. The switch is one global number (_PSXHDFrame) in
    /// PSX/Lit: no variant, no texture, no baked tile changes, and with it at 0 the picture is the old one to the bit.
    /// </summary>
    public static class HDRelief
    {
        /// <summary>OFF until the pictures are seen (PSX_HDRELIEF=1 = on). Seven maps whose green points down are turned at import WITH this
        /// default (Editor/HDReliefMaps.cs), never without it: in the old frame they were right from top to bottom by accident.</summary>
        public static bool Default => false;
        const string EnvName = "PSX_HDRELIEF";
        static readonly int Id = Shader.PropertyToID("_PSXHDFrame");
        static bool on = Start();
        static bool Start() { var e = System.Environment.GetEnvironmentVariable(EnvName); return string.IsNullOrEmpty(e) ? Default : e != "0"; }

        /// <summary>The switch (the LAB row writes it).</summary>
        public static bool On
        {
            get => on;
            [UnityEngine.Scripting.Preserve]
            set { on = value; Push(); }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Push() => Shader.SetGlobalFloat(Id, on ? 1f : 0f);

        /// <summary>The maps whose green points down as their packs drew them, by the names they have in a player.</summary>
        public static readonly string[] GreenDown = { "house_brick_old_normal", "house_brick_paint_normal", "barkOak001_N", "BranchesOak001_N", "Poplar_Bark001_N", "BranchesPoplar001_N", "T_Grey_willow_N" };

        /// <summary>Which way green points in a normal map as this program has it (imported, compressed): near +1 up, near -1 down. A relief has
        /// one height, so its slope across, taken upward, equals its slope upward, taken across; with green the other way they are opposite.</summary>
        public static float Green(Texture2D t)
        {
            const int S = 512; var rt = RenderTexture.GetTemporary(S, S, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear); var keep = RenderTexture.active;
            Graphics.Blit(t, rt); RenderTexture.active = rt; var c = new Texture2D(S, S, TextureFormat.RGBAHalf, false, true); c.ReadPixels(new Rect(0, 0, S, S), 0, 0);
            RenderTexture.active = keep; RenderTexture.ReleaseTemporary(rt); var p = c.GetPixels(); if (Application.isPlaying) Object.Destroy(c); else Object.DestroyImmediate(c);
            var x = new float[S * S]; var y = new float[S * S];
            for (int i = 0; i < p.Length; i++) { float a = p[i].r * p[i].a * 2f - 1f, b = p[i].g * 2f - 1f, z = Mathf.Max(.25f, Mathf.Sqrt(Mathf.Max(0f, 1f - a * a - b * b))); x[i] = a / z; y[i] = b / z; }
            double ab = 0, aa = 1e-12, bb = 1e-12;
            for (int v = 0; v < S; v++) for (int u = 0; u < S; u++)
            {
                double a = x[(v + 1) % S * S + u] - x[(v + S - 1) % S * S + u], b = y[v * S + (u + 1) % S] - y[v * S + (u + S - 1) % S];
                ab += a * b; aa += a * a; bb += b * b;
            }
            return (float)(ab / System.Math.Sqrt(aa * bb));
        }

        /// <summary>PSX_HDRELIEF_CHECK=1: says in the log which way green points in those maps IN THIS PLAYER, as each is loaded (five minutes
        /// long, every 10 s), and in the old asphalt, which points up as it came.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Check()
        {
            if (System.Environment.GetEnvironmentVariable("PSX_HDRELIEF_CHECK") != "1") return;
            var go = new GameObject("HDReliefCheck") { hideFlags = HideFlags.HideAndDontSave }; Object.DontDestroyOnLoad(go); go.AddComponent<Checker>();
        }

        sealed class Checker : MonoBehaviour
        {
            IEnumerator Start()
            {
                var seen = new HashSet<string>(); Debug.Log($"[HDRelief] check: the row is {(HDRelief.On ? "ON" : "OFF")}, default {(Default ? "ON" : "OFF")}");
                for (int i = 0; i < 30; i++)
                {
                    foreach (var t in Resources.FindObjectsOfTypeAll<Texture2D>())
                    {
                        if ((System.Array.IndexOf(GreenDown, t.name) < 0 && t.name != "city_road_base_asphalt_old_normal") || !seen.Add(t.name)) continue;
                        Debug.Log($"[HDRelief] check: {t.name} {t.width}x{t.height} {t.format}: green {HDRelief.Green(t):+0.00;-0.00}");
                    }
                    yield return new WaitForSecondsRealtime(10f);
                }
                Debug.Log($"[HDRelief] check done: {seen.Count} of {GreenDown.Length + 1} maps were loaded"); Destroy(gameObject);
            }
        }
    }
}
