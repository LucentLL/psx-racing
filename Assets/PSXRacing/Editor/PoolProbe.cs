using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// DO THE CAR POOLS' NUMBERS ARRIVE? (LAMPSTILL, 2026-12-30.) The owner's video of a paused replay shows a light that is there in some
    /// frames and gone in others, and it has the shape of the car pools (CarLights.Pools.cs): light on whatever stands within a metre
    /// and a half of the ground in front of the cars. This draws one pool as the game does, two times a frame out of eight meshes, with
    /// a camera drawing in between, and reads the texture back each time. One light, the same in every frame: every line has to be the
    /// same. Modes: "material" (the numbers set on the material, as PC150), "global" (set in the command buffer).
    /// -executeMethod PSXRacing.EditorTools.PoolProbe.Run, output PSX_POOL_OUT.
    /// </summary>
    public static class PoolProbe
    {
        const int Res = 256; const float Texel = 2f;
        static readonly StringBuilder log = new StringBuilder();
        static RenderTexture tex; static Material mat; static Camera cam; static RenderTexture view;
        static Mesh[] ring; static CommandBuffer cmd; static Texture2D back;
        static int frame, mode, slot;
        static readonly string[] modes = { "material, eight meshes", "material, one mesh", "global, eight meshes", "global, one mesh" };
        static readonly List<string> seen = new List<string>();

        public static void Run()
        {
            log.AppendLine($"POOL PROBE {SystemInfo.graphicsDeviceType} {SystemInfo.graphicsDeviceName}; batcher {GraphicsSettings.useScriptableRenderPipelineBatching}; pipeline {GraphicsSettings.currentRenderPipeline}");
            var sh = Resources.Load<Shader>("NightSplat/PSXLampSplat");
            mat = new Material(sh);
            tex = new RenderTexture(Res, Res, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear); tex.Create();
            back = new Texture2D(Res, Res, TextureFormat.RGBAHalf, false, true);
            view = new RenderTexture(320, 180, 24); view.Create();
            var go = new GameObject("probe cam"); cam = go.AddComponent<Camera>(); cam.targetTexture = view; cam.transform.position = new Vector3(0f, 3f, -8f);
            var lit = Shader.Find("PSX/Lit");
            for (int i = 0; i < 6; i++)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.transform.position = new Vector3(i * 1.5f - 4f, 0f, 0f);
                if (lit != null) g.GetComponent<Renderer>().sharedMaterial = new Material(lit) { color = Color.HSVToRGB(i / 6f, 0.5f, 0.8f) };
            }
            ring = new Mesh[8]; for (int i = 0; i < 8; i++) ring[i] = new Mesh();
            cmd = new CommandBuffer { name = "probe pools" };
            EditorApplication.update += Tick;
        }

        static void Push(bool global, bool one)
        {
            float span = Res * Texel, tanO = Mathf.Tan(34f * Mathf.Deg2Rad), side = 75f * tanO + 4f;
            var m = ring[one ? 0 : slot++ & 7];
            var p = new Vector3(100f, 0.65f, 50f); var f = Quaternion.Euler(1.5f, 0f, 0f) * Vector3.forward; var r = Vector3.right;
            var v = new List<Vector3>(); var u0 = new List<Vector4>(); var u1 = new List<Vector4>(); var u2 = new List<Vector4>(); var u3 = new List<Vector4>();
            v.Add(new Vector3(p.x - side, p.z - 4f)); v.Add(new Vector3(p.x + side, p.z - 4f)); v.Add(new Vector3(p.x + side, p.z + 77f)); v.Add(new Vector3(p.x - side, p.z + 77f));
            for (int k = 0; k < 4; k++) { u0.Add(new Vector4(p.x, p.y, p.z, p.x)); u1.Add(new Vector4(f.x, f.y, f.z, 0f)); u2.Add(new Vector4(r.x, r.y, r.z, 0f)); u3.Add(new Vector4(1f, 0f, -1f, p.z)); }
            m.Clear(); m.SetVertices(v); m.SetUVs(0, u0); m.SetUVs(1, u1); m.SetUVs(2, u2); m.SetUVs(3, u3); m.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0, false);
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f);
            cmd.Clear();
            cmd.SetRenderTarget(tex); cmd.ClearRenderTarget(false, true, Color.clear);
            cmd.SetViewProjectionMatrices(Matrix4x4.identity, Proj(span));
            var cos = new Vector4(Mathf.Cos(34f * Mathf.Deg2Rad), Mathf.Cos(11f * Mathf.Deg2Rad), 75f, 0f);
            if (global) { cmd.SetGlobalFloat("_SplatBaseY", -16f); cmd.SetGlobalVector("_SplatCos", cos); }
            else { mat.SetFloat("_SplatBaseY", -16f); mat.SetVector("_SplatCos", cos); }
            cmd.DrawMesh(m, Matrix4x4.Translate(new Vector3(-100f + span * 0.5f, -50f + span * 0.25f, 0f)), mat, 0, 1);
            Graphics.ExecuteCommandBuffer(cmd);
        }

        static Matrix4x4 Proj(float span) => (Matrix4x4)typeof(StreetLights).GetMethod("SplatProj", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).Invoke(null, new object[] { span });

        static string Read()
        {
            var was = RenderTexture.active; RenderTexture.active = tex;
            back.ReadPixels(new Rect(0, 0, Res, Res), 0, 0, false); RenderTexture.active = was;
            var px = back.GetRawTextureData<half4>(); double r = 0, g = 0; float most = 0f; int n = 0;
            for (int i = 0; i < px.Length; i++) { r += px[i].x; g += px[i].y; most = Mathf.Max(most, px[i].x); if (px[i].x > 0.01f) n++; }
            return $"light {r:0.0} over {n} texels, most {most:0.000}, height {(r > 0 ? g / r : 0):0.00}";
        }
        struct half4 { public Unity.Mathematics.half x, y, z, w; }

        static void Tick()
        {
            try
            {
                if (frame == 0) { seen.Clear(); }
                bool global = mode >= 2, one = (mode & 1) == 1;
                if (global && frame == 0) mat = new Material(mat.shader);
                Push(global, one); string a = Read();
                cam.Render();
                Push(global, one); cam.Render(); string b = Read();
                seen.Add(a); seen.Add(b);
                if (++frame < 40) return;
                var kinds = new Dictionary<string, int>(); foreach (var s in seen) kinds[s] = kinds.TryGetValue(s, out int c) ? c + 1 : 1;
                log.AppendLine($"{modes[mode]}: {kinds.Count} different answers in {seen.Count}");
                foreach (var k in kinds) log.AppendLine($"   {k.Value,3} x {k.Key}");
                var row = new StringBuilder("   in order: "); foreach (var s in seen) row.Append((char)('A' + new List<string>(kinds.Keys).IndexOf(s))); log.AppendLine(row.ToString());
                frame = 0; if (++mode < modes.Length) return;
                End(0);
            }
            catch (System.Exception e) { log.AppendLine(e.ToString()); End(1); }
        }

        static void End(int code)
        {
            EditorApplication.update -= Tick;
            string at = System.Environment.GetEnvironmentVariable("PSX_POOL_OUT");
            if (!string.IsNullOrEmpty(at)) { Directory.CreateDirectory(Path.GetDirectoryName(at)); File.WriteAllText(at, log.ToString()); }
            Debug.Log("[PoolProbe]\n" + log);
            EditorApplication.Exit(code);
        }
    }
}
