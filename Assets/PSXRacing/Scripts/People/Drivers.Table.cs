using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.People
{
    // THE LINES OF EVERY SHELL WITH A DRIVER (12-31), measured off the shell and its glass mask by Editor/DriverShots.cs (PSX_DRV_PARTS=panes, lines "TABLE"):
    // a build cannot read the shells. A new shell needs its row; without one he sits where the cockpit view's eye is.
    public sealed partial class Drivers
    {
        /// <summary>His eye stands this far before the rear edge of the front side window; his brow is this far over his eye; air between hair or hat and the shell's
        /// outer skin; no lower than this.</summary>
        public const float BehindM = 0.17f, BrowM = 0.045f, AirM = 0.022f, MostDownM = 0.13f;

        /// <summary>In the shell's own metres: the front side window's rear edge (z), that window's upper edge beside his face (y), the roof over his head (y).</summary>
        public readonly struct Cab { public readonly float rear, pane, roof; public Cab(float rear, float pane, float roof) { this.rear = rear; this.pane = pane; this.roof = roof; } }

        public static readonly Dictionary<string, Cab> Cabs = new Dictionary<string, Cab>
        {
            ["charger_70"] = new Cab(-0.46f, 1.27f, 1.355f),   // eye -0.16, 1.23; stretch 1.000, lift 0.014
            ["civic_eg"] = new Cab(-0.48f, 1.23f, 1.273f),   // eye -0.31, 1.17; stretch 1.000, lift 0.054
            ["coupe_03"] = new Cab(-0.48f, 1.27f, 1.310f),   // eye -0.21, 1.19; stretch 1.000, lift 0.030
            ["coupe_97"] = new Cab(-0.51f, 1.19f, 1.257f),   // eye -0.44, 1.19; stretch 1.000, lift 0.034
            ["coupe_99"] = new Cab(-0.55f, 1.21f, 1.271f),   // eye -0.34, 1.17; stretch 1.000, lift 0.042
            ["fastback_96"] = new Cab(-0.57f, 1.13f, 1.178f),   // eye -0.40, 1.07; stretch 1.000, lift 0.038
            ["fixed_roof_99"] = new Cab(-0.74f, 1.10f, 1.145f),   // eye -0.51, 1.08; stretch 1.000, lift 0.024
            ["flatsix_coupe"] = new Cab(-0.57f, 1.08f, 1.154f),   // eye -0.29, 1.11; stretch 1.000, lift 0.063
            ["flatsix_coupe_87"] = new Cab(-0.57f, 1.08f, 1.154f),   // eye -0.29, 1.11; stretch 1.000, lift 0.063
            ["gt_coupe_92"] = new Cab(-0.59f, 1.20f, 1.244f),   // eye -0.47, 1.16; stretch 1.000, lift 0.008
            ["gt_hardtop_73"] = new Cab(-0.90f, 1.20f, 1.281f),   // eye -0.28, 1.17; stretch 1.000, lift 0.035
            ["gt_liftback_88"] = new Cab(-0.69f, 1.18f, 1.228f),   // eye -0.40, 1.17; stretch 1.000, lift 0.024
            ["gt_liftback_97"] = new Cab(-0.82f, 1.12f, 1.175f),   // eye -0.50, 1.14; stretch 1.000, lift 0.029
            ["gtr_89"] = new Cab(-0.46f, 1.21f, 1.265f),   // eye -0.36, 1.19; stretch 1.000, lift 0.034
            ["gtr_97"] = new Cab(-0.40f, 1.25f, 1.316f),   // eye -0.35, 1.22; stretch 1.000, lift 0.024
            ["gtr_99"] = new Cab(-0.45f, 1.21f, 1.268f),   // eye -0.38, 1.18; stretch 1.000, lift 0.024
            ["hatch_76"] = new Cab(-0.37f, 1.21f, 1.295f),   // eye -0.10, 1.17; stretch 1.000, lift 0.068
            ["hatch_83_popup"] = new Cab(-0.49f, 1.24f, 1.298f),   // eye -0.42, 1.22; stretch 1.000, lift 0.045
            ["liftback_95"] = new Cab(-0.45f, 1.22f, 1.247f),   // eye -0.28, 1.16; stretch 1.000, lift 0.051
            ["longnose_71"] = new Cab(-0.80f, 1.15f, 1.198f),   // eye -0.53, 1.14; stretch 1.000, lift 0.006
            ["lux_coupe_97"] = new Cab(-0.55f, 1.21f, 1.269f),   // eye -0.43, 1.18; stretch 1.000, lift 0.038
            ["midship_coupe"] = new Cab(-0.47f, 1.10f, 1.101f),   // eye -0.16, 1.04; stretch 1.000, lift 0.053
            ["pony_coupe_67"] = new Cab(-0.52f, 1.17f, 1.250f),   // eye -0.25, 1.17; stretch 1.000, lift 0.023
            ["pony_coupe_96"] = new Cab(-0.66f, 1.20f, 1.268f),   // eye -0.40, 1.20; stretch 1.000, lift 0.018
            ["pony_fastback_69"] = new Cab(-0.62f, 1.18f, 1.257f),   // eye -0.29, 1.18; stretch 1.000, lift 0.024
            ["rally_coupe_98"] = new Cab(-0.47f, 1.25f, 1.294f),   // eye -0.33, 1.18; stretch 1.000, lift 0.038
            ["rally_sedan_99"] = new Cab(-0.24f, 1.29f, 1.323f),   // eye -0.25, 1.19; stretch 1.000, lift 0.034
            ["roadster_99"] = new Cab(-0.72f, 1.13f, 1.221f),   // eye -0.54, 1.15; stretch 1.000, lift 0.033
            ["roadster_na_popup"] = new Cab(-0.55f, 1.09f, 1.163f),   // eye -0.44, 1.14; stretch 1.000, lift 0.051
            ["rotary_coupe_87"] = new Cab(-0.68f, 1.15f, 1.198f),   // eye -0.50, 1.14; stretch 1.000, lift 0.047
            ["rx7_fd_93"] = new Cab(-0.72f, 1.05f, 1.124f),   // eye -0.56, 1.08; stretch 1.000, lift 0.040
            ["rx7_fd_99"] = new Cab(-0.72f, 1.05f, 1.124f),   // eye -0.56, 1.08; stretch 1.000, lift 0.040
            ["sedan_98"] = new Cab(-0.24f, 1.29f, 1.367f),   // eye -0.20, 1.22; stretch 1.000, lift 0.037
            ["viper_gts"] = new Cab(-1.01f, 1.07f, 1.144f),   // eye -0.78, 1.09; stretch 1.000, lift 0.023
        };

        /// <summary>TOOLS: how light a figure's face is, 0..1: its sheet read back at the middles of the faces of its head, the lighter ones of them (hair and hat are the darker).</summary>
        public static float FaceOf(int id)
        {
            var f = PeopleKit.Load(id); if (f == null) return -1f; var sheet = f.color != null ? f.color : f.sheet; var rt = RenderTexture.GetTemporary(256, 256, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear); Graphics.Blit(sheet, rt); var was = RenderTexture.active; RenderTexture.active = rt;
            var t = new Texture2D(256, 256, TextureFormat.RGB24, false, true); t.ReadPixels(new Rect(0, 0, 256, 256), 0, 0); RenderTexture.active = was; RenderTexture.ReleaseTemporary(rt); var l = new List<float>();
            for (int k = 0; k < f.tris.Length; k += 3) { int a = f.tris[k]; if (f.w[a].boneIndex0 != f.head) continue; var uv = (f.uv[a] + f.uv[f.tris[k + 1]] + f.uv[f.tris[k + 2]]) / 3f; l.Add(t.GetPixelBilinear(uv.x, uv.y).grayscale); }
            if (Application.isPlaying) Destroy(t); else DestroyImmediate(t); l.Sort(); return l.Count == 0 ? -1f : l[l.Count * 6 / 10];
        }
    }
}
