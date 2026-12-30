using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// WHERE DO THE CAR POOLS LAND? (LAMPSTILL, 2026-12-30.) The owner's video of a paused replay shows a light that is there in some
    /// frames and gone in others, with the shape of the car pools (CarLights.Pools.cs). Their texture is drawn round the eye through
    /// a view matrix, and Unity turns that matrix over or not by what the renderer has bound at the moment. The game asks once a
    /// process which way up it lands (StreetLights.N3CheckOrientation) and draws from two places every frame. This draws one lamp
    /// north of the window's middle from each place and says where the light lies: "SOUTH" is mirrored, behind the camera.
    /// -executeMethod PSXRacing.EditorTools.PoolProbe.Run, output PSX_POOL_OUT.
    /// </summary>
    public static class PoolProbe
    {
        const int Res = 256; const float Texel = 2f;
        static readonly StringBuilder log = new StringBuilder();
        static RenderTexture tex; static Material mat; static Camera cam; static RenderTexture view;
        static Mesh[] ring; static CommandBuffer cmd; static Texture2D back;
        static int frame, slot;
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
            var p = new Vector3(100f, 0.65f, 100f); var f = Quaternion.Euler(1.5f, 0f, 0f) * Vector3.forward; var r = Vector3.right;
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
            cmd.DrawMesh(m, Matrix4x4.Translate(new Vector3(-100f + span * 0.5f, -50f + span * 0.5f, 0f)), mat, 0, 1);
            Graphics.ExecuteCommandBuffer(cmd);
        }

        static Matrix4x4 Proj(float span) => (Matrix4x4)typeof(StreetLights).GetMethod("SplatProj", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).Invoke(null, new object[] { span });

        /// <summary>Where the light lies: in front of the lamp (north, as it must) or mirrored to the other side of the window's middle.</summary>
        static string Read()
        {
            var was = RenderTexture.active; RenderTexture.active = tex;
            back.ReadPixels(new Rect(0, 0, Res, Res), 0, 0, false); RenderTexture.active = was;
            var px = back.GetRawTextureData<half4>(); double r = 0, zz = 0;
            for (int i = 0; i < px.Length; i++) { r += px[i].x; zz += px[i].x * (i / Res); }
            if (r <= 0) return "none";
            float row = (float)(zz / r);
            return row < Res * 0.5f ? $"SOUTH (row {row:0})" : $"north (row {row:0})";
        }

        // ---- the places the game pushes from, and what the renderer had last done there ----
        static string inCam; static bool camPush;
        static void OnCam(ScriptableRenderContext c, Camera k) { if (!camPush || k != cam) return; Push(false, false); inCam = Read(); }
        static readonly string[] places =
        {
            "update, no target bound", "update, a texture bound", "update, straight after a camera into a texture", "update, straight after a camera into the screen",
            "update, straight after a blit to the screen", "camera begins (into a texture)", "camera begins (into the screen)", "camera begins, a texture bound before", "camera begins, after a blit to the screen",
            "camera begins, by a render request into a texture"
        };
        static string Place(int k)
        {
            var other = view; string r;
            RenderTexture.active = null; cam.targetTexture = view; camPush = false; inCam = "not called";
            switch (k)
            {
                case 0: Push(false, false); return Read();
                case 1: RenderTexture.active = other; Push(false, false); r = Read(); RenderTexture.active = null; return r;
                case 2: cam.Render(); Push(false, false); return Read();
                case 3: cam.targetTexture = null; cam.Render(); Push(false, false); return Read();
                case 4: Graphics.Blit(view, (RenderTexture)null); Push(false, false); return Read();
                case 5: camPush = true; cam.Render(); break;
                case 6: cam.targetTexture = null; camPush = true; cam.Render(); break;
                case 7: RenderTexture.active = other; camPush = true; cam.Render(); break;
                case 8: Graphics.Blit(view, (RenderTexture)null); camPush = true; cam.Render(); break;
                case 9:
                    camPush = true; var q = new RenderPipeline.StandardRequest { destination = view };
                    if (RenderPipeline.SupportsRenderRequest(cam, q)) RenderPipeline.SubmitRenderRequest(cam, q);
                    break;
            }
            camPush = false; RenderTexture.active = null;
            return inCam;
        }

        struct half4 { public Unity.Mathematics.half x, y, z, w; }

        static void Tick()
        {
            try
            {
                if (frame == 0) RenderPipelineManager.beginCameraRendering += OnCam;
                for (int k = 0; k < places.Length; k++) seen.Add(k + "\t" + Place(k));
                if (++frame < 12) return;
                for (int k = 0; k < places.Length; k++)
                {
                    var kinds = new Dictionary<string, int>();
                    foreach (var s in seen) if (s.StartsWith(k + "\t")) { string v = s.Substring(s.IndexOf('\t') + 1); kinds[v] = kinds.TryGetValue(v, out int c) ? c + 1 : 1; }
                    log.Append(places[k]).Append(": "); foreach (var kv in kinds) log.Append(kv.Value).Append(" x ").Append(kv.Key).Append("; "); log.AppendLine();
                }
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
