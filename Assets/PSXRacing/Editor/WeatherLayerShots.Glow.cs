using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (clouds-1224) More keys for a line of PSX_WLCLOUD_TUNE:
    ///   head=DEG   the sky that way from north (0 N, 90 E ...), as a race that starts here finds it (no wind yet), pitched up
    ///   day=N      the clouds of that calendar day       edge=0/1   CLOUDS: REAL EDGES      round=0/1   GLOW: NO SQUARE EDGES (wide=0..1)
    ///   aim=1 the moon, 2 the nearest street lamp near the picture's right edge, 3 a car's headlights coming (the player's own car), 4 the sun
    ///   date=N     the calendar day (the moon's)
    ///   tall=LINES the picture's height (his 3D view has 998, a full 4K window 2054)       glowcost=LINES the two blurs' own ms
    /// </summary>
    public partial class WeatherLayerShotsRunner
    {
        float head; int aim, day, date, glowCost;

        bool Look(string key, float v)
        {
            switch (key)
            {
                case null: head = -1f; aim = day = date = glowCost = 0; tall = 1080; VolumetricClouds.FineEdges = true; Halation.Round = Halation.RoundDefault; Halation.RoundWide = wide0; break;
                case "head": head = v; break;
                case "aim": aim = (int)v; break;
                case "day": day = (int)v; break;
                case "date": date = (int)v; break;
                case "tall": tall = (int)v; break;
                case "glowcost": glowCost = (int)v; break;
                case "edge": VolumetricClouds.FineEdges = v > 0f; break;
                case "wide": Halation.RoundWide = v; break;
                case "round": Halation.Round = v > 0f; break;
                default: return false;
            }
            if (key != null && key != "day") return true;
            Environment.SetEnvironmentVariable("PSX_CLOUD_DAY", key == null ? day0 : day.ToString());
            return true;
        }
        readonly float wide0 = Halation.RoundWide;
        readonly string day0 = Environment.GetEnvironmentVariable("PSX_CLOUD_DAY");

        /// <summary>For head=: the field as a race that starts here has it (SameSky moves it on, for pictures beside older ones).</summary>
        void LookSky()
        {
            if (head < 0f) return;
            typeof(VolumetricClouds).GetField("wind", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)?.SetValue(null, Vector2.zero);
        }

        IEnumerator LookAt(string name, Vector3 f)
        {
            Vector3 eye = car.transform.position + f * 6f + Vector3.up * 1.6f, to; float fov = 62f, u = 0.5f, v = 0.5f; string what;
            foreach (var c in car.GetComponentsInChildren<Renderer>(true)) c.forceRenderingOff = aim != 3;
            if (aim == 0) { float a = head * Mathf.Deg2Rad; to = new Vector3(Mathf.Sin(a), 0.36f, Mathf.Cos(a)); what = $"to {head:0} degrees"; }
            else if (aim == 1) { to = Shader.GetGlobalVector("_PSXMoonDir"); u = 0.37f; v = 0.21f; what = $"the moon {to}"; if (to.y < 0.02f) Say("     THE MOON IS NOT UP"); }
            else if (aim == 4) { to = Shader.GetGlobalVector("_PSXSunTrue"); u = 0.4f; v = 0.36f; what = $"the sun {to}"; }
            else if (aim == 2)
            {
                if (!NearLamp(ref eye, out Vector3 lamp)) { Say("     NO STREET LAMP near the road"); yield break; }
                to = lamp - eye; u = 0.95f; v = 0.3f; what = $"a street lamp {to.magnitude:0} m off";
            }
            else { eye = car.transform.position + f * 30f + Vector3.Cross(Vector3.up, f) * 3.5f + Vector3.up * 1.2f; to = car.transform.position + Vector3.up * 0.6f - eye; what = $"headlights {to.magnitude:0} m off"; }
            // the thing stands at (u, v) of the picture, from its top left corner
            float t = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad); var ray = new Vector3((2f * u - 1f) * t * 16f / 9f, (1f - 2f * v) * t, 1f);
            Quaternion q = Quaternion.LookRotation(to) * Quaternion.Inverse(Quaternion.LookRotation(ray));
            rig.pos = eye; rig.rot = q; rig.fov = fov; rig.on = true;
            for (int k = 0; k < 60; k++) yield return null;
            yield return At(eye, q, fov, true, () =>
            {
                Say($"     {what}: lens dirt {LensFx.Dirt:0.00} (drawn {LensFx.Active && LensFx.Camera == Camera.main}), round {Halation.Round} (wide {Halation.RoundWide:0.00}), edges {VolumetricClouds.FineEdges}, {tall} lines");
                Shot(name);
            }, 30);
            rig.on = false;
        }

        /// <summary>The street lamp nearest to the road's own places: the eye goes to the place on the road 35 m before it.</summary>
        static bool NearLamp(ref Vector3 eye, out Vector3 lamp)
        {
            const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic, G = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public;
            var all = (Array)typeof(StreetLights).GetField("entries", F).GetValue(null); lamp = default; float best = 1e9f; Vector3 at = eye;
            var path = RaceManager.Instance != null ? RaceManager.Instance.path : null; if (path == null) return false;
            foreach (var e in all)
            {
                var t = e.GetType(); if (!(bool)t.GetField("used", G).GetValue(e) || (StreetLights.Kind)t.GetField("kind", G).GetValue(e) != StreetLights.Kind.Street) continue;
                Vector3 p = (Vector3)t.GetField("pos", G).GetValue(e);
                for (int i = 0; i < path.Count; i++)
                {
                    float d = (path.GetPoint(i) - p).magnitude; if (d >= best) continue;
                    best = d; lamp = p; at = path.GetPoint(Mathf.Max(0, i - Mathf.RoundToInt(35f / Mathf.Max(0.5f, path.spacing)))) + Vector3.up * 1.6f;
                }
            }
            eye = at; return best < 40f;
        }

        /// <summary>The glow's own cost: the lens' dirt (prefilter and two blurs) and the halation, each built 300 times in one go on a night
        /// picture's size, the card drained before and after (wall ms: an upper bound), old and round by turns; the middle one of nine.</summary>
        IEnumerator GlowCost(string name, int lines)
        {
            const int N = 9, M = 300; int w = Mathf.RoundToInt(lines * 1914f / 998f);
            var src = new RenderTexture(w, lines, 0, RenderTextureFormat.ARGB32); src.Create(); var one = new Texture2D(1, 1, TextureFormat.RGBAFloat, false);
            var mat = new Material(Shader.Find(LensFx.ShaderName)); bool was = Halation.Round; var block = new MaterialPropertyBlock();
            var ms = new[] { new float[N], new float[N], new float[N], new float[N] };
            void Drain(RenderTexture rt) { var old = RenderTexture.active; RenderTexture.active = rt; one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); one.Apply(); RenderTexture.active = old; }
            for (int n = 0; n < N; n++)
                for (int h = 0; h < 2; h++)
                {
                    int look = (n & 1) == 0 ? h : 1 - h; Halation.Round = look == 1;
                    int f = Halation.Factor(lines), aw = (w + f - 1) / f, ah = (lines + f - 1) / f, bw = (aw + 1) / 2, bh = (ah + 1) / 2;
                    float s = 0.055f * Mathf.Sqrt(12f / 13f) * lines / Mathf.Sqrt(2f), taps = Mathf.Sqrt(Mathf.Max(s * s - f * f, 0.25f * f * f)) / (2f * f), gain = 0f; int reach = 6;
                    if (Halation.Round) Halation.RoundBlur(ref taps, out reach, out gain);
                    var fmt = Halation.Round ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32;
                    RenderTexture e = RenderTexture.GetTemporary(aw, ah, 0, fmt, RenderTextureReadWrite.Linear), a = RenderTexture.GetTemporary(bw, bh, 0, fmt, RenderTextureReadWrite.Linear), b = RenderTexture.GetTemporary(bw, bh, 0, fmt, RenderTextureReadWrite.Linear), glow = null;
                    var cmd = new CommandBuffer();
                    void Pass(RenderTexture from, RenderTexture to, int pass, Vector4 sv, Vector4 bv)
                    {
                        block.SetTexture("_BlitTexture", from); block.SetVector("_BlitScaleBias", new Vector4(1, 1, 0, 0)); block.SetVector("_PSXLensDirtSrc", sv); block.SetVector("_PSXLensDirtBlur", bv);
                        cmd.SetRenderTarget(to); cmd.DrawProcedural(Matrix4x4.identity, mat, pass, MeshTopology.Triangles, 3, 1, block);
                    }
                    for (int k = 0; k < M; k++)
                    {
                        Pass(src, e, 2, new Vector4(1f / w, 1f / lines, w, lines), new Vector4(0, 0, 0, f));
                        Pass(e, a, 3, Vector4.zero, new Vector4(1f / bw, 0, taps, reach));
                        Pass(a, b, 3, new Vector4(Halation.Round ? Halation.RoundToe : 0f, gain, 0, 0), new Vector4(0, 1f / bh, taps, reach));
                    }
                    Graphics.ExecuteCommandBuffer(cmd); Drain(b); var sw = System.Diagnostics.Stopwatch.StartNew(); Graphics.ExecuteCommandBuffer(cmd); Drain(b); ms[look][n] = (float)sw.Elapsed.TotalMilliseconds / M;
                    cmd.Clear(); Halation.Ensure(ref glow, w, lines); for (int k = 0; k < M; k++) Halation.Record(cmd, src, w, lines, glow);
                    Graphics.ExecuteCommandBuffer(cmd); Drain(glow); sw.Restart(); Graphics.ExecuteCommandBuffer(cmd); Drain(glow); ms[2 + look][n] = (float)sw.Elapsed.TotalMilliseconds / M;
                    cmd.Release(); Halation.Release(ref glow); RenderTexture.ReleaseTemporary(e); RenderTexture.ReleaseTemporary(a); RenderTexture.ReleaseTemporary(b);
                    yield return null;
                }
            Halation.Round = was; float Mid(float[] x) { var y = (float[])x.Clone(); Array.Sort(y); return y[N / 2]; }
            Say($"  GLOW COST {name}: {w}x{lines}, wide {Halation.RoundWide:0.00}, {N} rounds of {M}: the lens' dirt OLD {Mid(ms[0]):0.0000} | ROUND {Mid(ms[1]):0.0000} ms, the lamps' glow OLD {Mid(ms[2]):0.0000} | ROUND {Mid(ms[3]):0.0000} ms a frame; together {Mid(ms[1]) + Mid(ms[3]) - Mid(ms[0]) - Mid(ms[2]):+0.0000;-0.0000}");
            Destroy(mat); Destroy(one); src.Release();
        }
    }
}
