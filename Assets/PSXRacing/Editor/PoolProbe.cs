using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// WHICH WAY UP DO THE CARS' POOLS LAND? (LAMPSTILL, 2026-12-30.) PC150 drew the map of the cars' light through a view and
    /// projection set in the command buffer (CarLights.Pools.cs, 3348514b). If Unity turned that projection over by whatever was drawn
    /// BEFORE - a mirror (a texture) or the picture's own last camera (the screen) - the map would lie mirrored in some pictures and
    /// not in others, also in a pause. This runs PC150's list and today's after each kind of drawing, from each place the game draws
    /// from, every map into a texture of its own, all read back at the end only (a read binds a texture itself).
    /// THE CONTROLS say what this editor can show at all: what projection does a list get under the target it inherits, and does the
    /// order matter (the projection set before the target). NO WINDOW, NO SCREEN: with Direct3D 12 a drawing to the screen brings the
    /// editor down (12-30, 20:56), so there the screen is only BOUND before the list, never drawn to; Direct3D 11 takes every case.
    /// -executeMethod PSXRacing.EditorTools.PoolProbe.Run (play mode); PSX_POOL_OUT the report, PSX_POOL_OLDSHADER PC150's PSXLampSplat.shader.
    /// </summary>
    public static class PoolProbe
    {
        public static void Run()
        {
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }
        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("PoolProbeRunner").AddComponent<PoolProbeRunner>();
        }
    }

    [DefaultExecutionOrder(32000)]
    public class PoolProbeRunner : MonoBehaviour
    {
        const int Res = 128, Reps = 4; const float Texel = 4f, Span = Res * Texel;
        static readonly string[] Before = { "a camera into a texture", "a camera into the screen", "a texture bound", "the screen bound", "a blit to the screen" };
        static readonly string[] Where = { "LateUpdate, at once", "LateUpdate of the next picture", "a texture camera begins", "a screen camera begins" };
        static readonly string[] Lists = { "PC150's list", "today's list", "control: projection BEFORE the target", "control: projection read back" };
        readonly StringBuilder log = new StringBuilder();
        Camera camT, camS; RenderTexture view; Material now, old, flag; Mesh mesh; CommandBuffer cmd; GraphicsBuffer said;
        readonly List<RenderTexture> maps = new List<RenderTexture>(); readonly List<(int b, int w, int l)> what = new List<(int, int, int)>();
        readonly List<(int b, int w, int l)> cases = new List<(int, int, int)>();
        int at, called; bool half, pushInCam; Camera wanted; int wantList;

        void Say(string s) { log.AppendLine(s); }

        void Start()
        {
            try
            {
                Say($"POOL PROBE 2, {SystemInfo.graphicsDeviceType}, {SystemInfo.graphicsDeviceName}, threads {SystemInfo.renderingThreadingMode}, batch {Application.isBatchMode}, screen {Screen.width}x{Screen.height}");
                view = new RenderTexture(320, 180, 24); view.Create();
                Camera Make(string n, RenderTexture t, float depth) { var c = new GameObject(n).AddComponent<Camera>(); c.enabled = false; c.targetTexture = t; c.depth = depth; c.transform.position = new Vector3(0f, 3f, -8f); return c; }
                camT = Make("into a texture", view, -1f); camS = Make("into the screen", null, 50f);
                var lit = Shader.Find("PSX/Lit"); var g = GameObject.CreatePrimitive(PrimitiveType.Cube); if (lit != null) g.GetComponent<Renderer>().sharedMaterial = new Material(lit);
                now = new Material(Resources.Load<Shader>("NightSplat/PSXLampSplat"));
                string src = File.ReadAllText(System.Environment.GetEnvironmentVariable("PSX_POOL_OLDSHADER")).Replace("Hidden/PSX/LampSplat", "Hidden/PSX/LampSplatPC150");
                old = new Material(ShaderUtil.CreateShaderAsset(src, false));
                Say("PC150's shader: " + old.shader.name + (src.Contains("mul(UNITY_MATRIX_VP") ? ", through the view matrix" : ", NOT THE OLD ONE") + (old.shader.isSupported ? "" : ", NOT SUPPORTED"));
                flag = new Material(ShaderUtil.CreateShaderAsset(FlagShader, false)); if (!flag.shader.isSupported) Say("the control's shader is not supported here");
                said = new GraphicsBuffer(GraphicsBuffer.Target.Structured, 2 * Before.Length * Where.Length * Lists.Length * Reps, 16); said.SetData(new Vector4[said.count]);
                cmd = new CommandBuffer { name = "probe pools" }; mesh = Beam();
                // only this probe hears a camera begin: the game's own maps, drawn from the same call, would bind their textures first
                var f = typeof(RenderPipelineManager).GetField("beginCameraRendering", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
                Say(f != null ? "the game's own listeners are off" : "THE GAME'S OWN LISTENERS ARE STILL ON"); f?.SetValue(null, null);
                RenderPipelineManager.beginCameraRendering += OnCam;
                bool twelve = SystemInfo.graphicsDeviceType == GraphicsDeviceType.Direct3D12;
                for (int n = 0; n < Reps; n++) for (int b = 0; b < Before.Length; b++) for (int w = 0; w < Where.Length; w++) for (int l = 0; l < Lists.Length; l++)
                    if (!twelve || (b == 0 || b == 2 || b == 3) && w != 3 && !(l == 3 && b == 3 && w < 2)) cases.Add((b, w, l));
                Say(cases.Count + " cases" + (twelve ? ", none that draws to the screen (Direct3D 12 without a window)" : ", every one"));
                Say("the screen's own buffer: " + (Display.main.colorBuffer.GetNativeRenderBufferPtr() != System.IntPtr.Zero ? "has one" : "HAS NONE"));
            }
            catch (System.Exception e) { Say(e.ToString()); End(1); }
        }

        const string FlagShader = @"Shader ""Hidden/PSX/PoolProbeFlag"" { SubShader { Cull Off ZWrite Off ZTest Always Pass { CGPROGRAM
            #pragma target 5.0
            #pragma vertex vert
            #pragma fragment frag
            #include ""UnityCG.cginc""
            RWStructuredBuffer<float4> _Said : register(u1); float _SaidAt;
            float4 vert(uint id : SV_VertexID) : SV_POSITION { return float4(id == 1 ? 3.0 : -1.0, id == 2 ? 3.0 : -1.0, 0.5, 1.0); }
            float4 frag(float4 p : SV_POSITION) : SV_Target { _Said[(uint)_SaidAt] = float4(UNITY_MATRIX_VP._m11, _ProjectionParams.x, p.x, 1.0); return float4(0.2, 0.4, 0.6, 1.0); }
            ENDCG } } }";

        /// <summary>One low beam, 50 m north of the window's middle, shining north (CarLights.Pools.cs' quad).</summary>
        static Mesh Beam()
        {
            float side = 75f * Mathf.Tan(34f * Mathf.Deg2Rad) + 4f; var p = new Vector3(100f, 0.65f, 100f); var f = Quaternion.Euler(1.5f, 0f, 0f) * Vector3.forward; var r = Vector3.right;
            var u0 = new List<Vector4>(); var u1 = new List<Vector4>(); var u2 = new List<Vector4>(); var u3 = new List<Vector4>();
            for (int k = 0; k < 4; k++) { u0.Add(new Vector4(p.x, p.y, p.z, p.x)); u1.Add(new Vector4(f.x, f.y, f.z, 0f)); u2.Add(new Vector4(r.x, r.y, r.z, 0f)); u3.Add(new Vector4(1f, 0f, -1f, p.z)); }
            var m = new Mesh(); m.SetVertices(new List<Vector3> { new Vector3(p.x - side, p.z - 4f), new Vector3(p.x + side, p.z - 4f), new Vector3(p.x + side, p.z + 77f), new Vector3(p.x - side, p.z + 77f) });
            m.SetUVs(0, u0); m.SetUVs(1, u1); m.SetUVs(2, u2); m.SetUVs(3, u3); m.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0, false); m.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f);
            return m;
        }

        void Push(int list)
        {
            called++;
            var tex = maps[at]; var origin = new Vector2(100f - Span * 0.5f, 50f - Span * 0.5f);
            foreach (var m in new[] { old, now }) { m.SetFloat("_SplatBaseY", -16f); m.SetVector("_SplatCos", new Vector4(Mathf.Cos(34f * Mathf.Deg2Rad), Mathf.Cos(11f * Mathf.Deg2Rad), 75f, 0f)); }
            var proj = Matrix4x4.Ortho(0f, Span, 0f, Span, -1f, 1f);   // (StreetLights.SplatProj of 3348514b, not turned over)
            cmd.Clear();
            if (list == 3)
            {
                int n = at * 2;
                cmd.SetRandomWriteTarget(1, said);
                cmd.SetViewProjectionMatrices(Matrix4x4.identity, proj); cmd.SetGlobalFloat("_SaidAt", n); cmd.DrawProcedural(Matrix4x4.identity, flag, 0, MeshTopology.Triangles, 3);
                cmd.SetRenderTarget(tex); cmd.ClearRenderTarget(false, true, Color.clear);
                cmd.SetViewProjectionMatrices(Matrix4x4.identity, proj); cmd.SetGlobalFloat("_SaidAt", n + 1); cmd.DrawProcedural(Matrix4x4.identity, flag, 0, MeshTopology.Triangles, 3);
                cmd.ClearRandomWriteTargets();
            }
            else
            {
                if (list == 2) cmd.SetViewProjectionMatrices(Matrix4x4.identity, proj);
                cmd.SetRenderTarget(tex);
                cmd.ClearRenderTarget(false, true, Color.clear);
                if (list == 0) cmd.SetViewProjectionMatrices(Matrix4x4.identity, proj);
                if (list == 1) cmd.DrawMesh(mesh, (Matrix4x4)typeof(StreetLights).GetMethod("SplatWindow", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).Invoke(null, new object[] { origin, Span }), now, 0, 1);
                else cmd.DrawMesh(mesh, Matrix4x4.Translate(new Vector3(-origin.x, -origin.y, 0f)), old, 0, 1);
            }
            Graphics.ExecuteCommandBuffer(cmd);
        }

        void OnCam(ScriptableRenderContext c, Camera k) { if (!pushInCam || k != wanted) return; pushInCam = false; Push(wantList); }

        void First(int b)
        {
            switch (b)
            {
                case 0: camT.Render(); break;
                case 1: camS.Render(); break;
                case 2: Graphics.SetRenderTarget(view); break;
                case 3: Graphics.SetRenderTarget((RenderTexture)null); break;
                case 4: Graphics.Blit(view, (RenderTexture)null); break;
            }
        }

        void LateUpdate()
        {
            if (cmd == null) return;
            try
            {
                if (at >= cases.Count) { Report(); return; }
                var (b, w, l) = cases[at];
                if (!half) { var t = new RenderTexture(Res, Res, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear); t.Create(); maps.Add(t); what.Add((b, w, l)); First(b); }
                if (w == 1 && !half) { half = true; return; }   // (nothing more is drawn in this picture; the push is the next one's first drawing)
                half = false;
                if (w < 2) Push(l);
                else { wanted = w == 2 ? camT : camS; wantList = l; pushInCam = true; wanted.Render(); if (pushInCam) { pushInCam = false; Say("NOT CALLED: " + Where[w]); } }
                at++;
            }
            catch (System.Exception e) { Say(e.ToString()); End(1); }
        }

        void Report()
        {
            RenderPipelineManager.beginCameraRendering -= OnCam;
            var back = new Texture2D(Res, Res, TextureFormat.RGBAHalf, false, true); var got = new Vector4[said.count]; said.GetData(got);
            var sum = new SortedDictionary<string, SortedDictionary<string, int>>(System.StringComparer.Ordinal);
            void Count(string k, string v) { if (!sum.TryGetValue(k, out var d)) sum[k] = d = new SortedDictionary<string, int>(System.StringComparer.Ordinal); d[v] = d.TryGetValue(v, out int c) ? c + 1 : 1; }
            var all = new int[3, 3];
            for (int i = 0; i < maps.Count; i++)
            {
                var (b, w, l) = what[i]; string key = $"{l} {Lists[l]} | {w} {Where[w]} | {b} after {Before[b]}";
                if (l == 3)
                {
                    int n = i * 2; string V(Vector4 v) => v.w < 0.5f ? "nothing drawn" : (v.x > 0f ? "+" : "-") + Mathf.Abs(v.x * Span * 0.5f).ToString("0.00");
                    Count(key, "under the target it inherits " + V(got[n]) + ", after its own target " + V(got[n + 1])); continue;
                }
                RenderTexture.active = maps[i]; back.ReadPixels(new Rect(0, 0, Res, Res), 0, 0, false); RenderTexture.active = null;
                var px = back.GetPixels(); double r = 0, zz = 0; for (int p = 0; p < px.Length; p++) { r += px[p].r; zz += px[p].r * (p / Res); }
                int kind = r <= 0 ? 2 : zz / r < Res * 0.5 ? 1 : 0; all[l, kind]++;
                Count(key, kind == 2 ? "NOTHING" : (kind == 1 ? "MIRRORED" : "right") + $" (row {zz / r:0.0}, light {r:0.0})");
            }
            Say($"{maps.Count} cases, {called} pushes");
            for (int l = 0; l < 3; l++) Say($"TOTAL {Lists[l]}: right {all[l, 0]}, MIRRORED {all[l, 1]}, nothing {all[l, 2]}");
            foreach (var k in sum) { var s = new StringBuilder("  " + k.Key + ": "); foreach (var v in k.Value) s.Append(v.Value).Append(" x ").Append(v.Key).Append("; "); Say(s.ToString()); }
            End(0);
        }

        void End(int code)
        {
            string to = System.Environment.GetEnvironmentVariable("PSX_POOL_OUT");
            if (!string.IsNullOrEmpty(to)) { Directory.CreateDirectory(Path.GetDirectoryName(to)); File.WriteAllText(to, log.ToString()); }
            Debug.Log("[PoolProbe]\n" + log); cmd = null;
            EditorApplication.Exit(code);
        }
    }
}
