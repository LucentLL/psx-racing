using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// taillamps-1225: a car ahead at night in the hood's paint, its two tail lamps where they are (LAB "twotaillamps").
    /// Parts: tailbar (which shells' lamp maps are lit right across the tail), tails (pictures, the row off and on),
    /// tailcost (the paint shader with the code against the same shader without it: size, and time on this machine's driver).
    /// </summary>
    public static partial class PaintMixShots
    {
        /// <summary>Rays from behind at the lamps' height, every centimetre: where the shell's own lamp map burns.</summary>
        static void TailBars()
        {
            foreach (var m in CarModelLibrary.Models)
            {
                var def = CarModelLibrary.Load(m.key);
                if (def == null) continue;
                var px = PlateLampProbe.LoadMap(def.key, out int w, out int h);
                if (px == null) { Line($"tailbar {def.key}: no lamp map; lamps {def.tailLamp.x:0.00} m from the middle, {def.tailLampSize.x:0.00} wide"); continue; }
                var tris = CarLampFinder.RigTris(def, def.bodyMesh, null);
                bool At(float x, float y)
                {
                    if (!PlateLampProbe.RayUV(tris, new Vector3(x, y, -10f), Vector3.forward, out _, out _, out var uv)) return false;
                    var p = px[Mathf.Clamp((int)(Mathf.Repeat(uv.y, 1f) * h), 0, h - 1) * w + Mathf.Clamp((int)(Mathf.Repeat(uv.x, 1f) * w), 0, w - 1)];
                    return p.r > 40 || p.g > 40;
                }
                var lit = new bool[101]; int mid = 0, all = 0;
                for (int i = 0; i <= 100; i++)
                    for (float dy = -0.06f; dy <= 0.061f && !lit[i]; dy += 0.03f) lit[i] = At(i * 0.01f, def.tailLamp.y + dy) || At(-i * 0.01f, def.tailLamp.y + dy);
                var runs = new List<string>(); int a = -1;
                for (int i = 0; i <= 101; i++)
                {
                    bool on = i <= 100 && lit[i];
                    if (on) { all++; if (i <= 30) mid++; }
                    if (on && a < 0) a = i;
                    if (!on && a >= 0) { runs.Add($"{a * 0.01f:0.00}..{(i - 1) * 0.01f:0.00}"); a = -1; }
                }
                Line($"tailbar {def.key}: measured {def.tailLamp.x - def.tailLampSize.x * 0.5f:0.00}..{def.tailLamp.x + def.tailLampSize.x * 0.5f:0.00}, map lit {(runs.Count > 0 ? string.Join(" ", runs) : "nowhere at that height")}{(mid > 20 ? "  <== RIGHT ACROSS" : "")}");
            }
        }

        static Texture2D TailPic(CarController player, CarController rival, bool two, Vector3 eye, Vector3 look, float own = 1f, float wet = 0f, bool lit = true)
        {
            StreetLights.TwoTailLamps = two;
            foreach (var c in new[] { player, rival })
            {
                PSXTexDecode.StampTree(c.gameObject);
                PaintGloss.WriteAll(c.transform, c == player ? own : 1f);
                var l = c.GetComponent<CarLights>();
                if (l != null) l.PreviewBuild(lit, c == rival);
            }
            Shader.SetGlobalFloat(PaintGloss.CarWetId, wet);
            Shader.SetGlobalVector(PaintGloss.CarDropsId, new Vector4(wet, 0f, 0f, 0f));
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look));
            cam.fieldOfView = 62f; cam.aspect = CarDotsShots.W / (float)CarDotsShots.H;
            Physics.SyncTransforms();
            CarReflections.CaptureNow(player.transform, cam);
            StreetLights.Push(eye, cam.transform.forward);
            return CarDotsShots.Render(cam, output, true);
        }

        static void Tails(CarBody body, CarController player)
        {
            CarDotsShots.W = 1600; CarDotsShots.H = 900;
            Hour(TimeOfDay.Night);
            bool was = StreetLights.TwoTailLamps;
            var mine = CarModelLibrary.Load(Env("PM_TAIL_OWN", "coupe_97"));
            body.Apply(mine, Mathf.Max(0, System.Array.FindIndex(mine.skinNames, s => s.Contains("black"))));
            foreach (var ci in player.GetComponentsInChildren<CockpitInterior>(true)) ci.gameObject.SetActive(false);
            var ahead = Object.Instantiate(player);
            ahead.name = "TailsAhead";
            foreach (var ci in ahead.GetComponentsInChildren<CockpitInterior>(true)) Object.DestroyImmediate(ci.gameObject);
            var t = player.transform; var aBody = ahead.GetComponent<CarBody>(); var aLights = ahead.GetComponent<CarLights>();
            Vector3 eye = t.TransformPoint(new Vector3(0f, 1.32f, 0.15f)), look = t.TransformDirection(new Vector3(0f, -0.30f, 1f));
            void Two(string name, float own = 1f, float wet = 0f, bool lit = true)
            {
                if (Late) { Line("tails " + name + " NOT DONE: PM_END"); return; }
                var one = TailPic(player, ahead, false, eye, look, own, wet, lit); var two = TailPic(player, ahead, true, eye, look, own, wet, lit);
                // the row may change the hood and nothing else: what lies above it is road, car and street
                int hood = 0, other = 0, most = 0; var p = one.GetPixels32(); var q = two.GetPixels32();
                for (int i = 0; i < p.Length; i++)
                {
                    int d = Mathf.Max(Mathf.Abs(p[i].r - q[i].r), Mathf.Max(Mathf.Abs(p[i].g - q[i].g), Mathf.Abs(p[i].b - q[i].b)));
                    if (d <= 3) continue;
                    if (i / one.width < one.height * 0.52f) hood++; else other++;
                    most = Mathf.Max(most, d);
                }
                Save(one, "tails_" + name + "_one", false); Save(two, "tails_" + name + "_two", false);
                var wide = Shader.GetGlobalVectorArray("_PSXLampWide"); var kind = Shader.GetGlobalVectorArray("_PSXLampColor");
                int k = System.Array.FindIndex(kind, c => c.w > 0.5f && (Vector3)c != Vector3.zero);
                Line($"tails {name}: {hood} pixels differ in the lower half, {other} in the upper, by at most {most}; the first tail lamp's strip {(k >= 0 ? wide[k].ToString("F2") : "none")}");
            }
            void Put(float gap, float yaw, float x = 0f) { ahead.transform.SetPositionAndRotation(t.TransformPoint(new Vector3(x, 0f, gap)), t.rotation * Quaternion.Euler(0f, yaw, 0f)); }
            try
            {
                // braking by day (lights off) and at dusk (lights on); each hour's first picture has not settled: thrown away
                string hours = Env("PM_TAIL_HOURS", "");
                if (hours.Length > 0)
                {
                    aBody.Apply(CarModelLibrary.Load("euro_hatch"), 0); Put(8.5f, 0f);
                    foreach (var h in hours.Split(','))
                    {
                        int hour = h == "dusk" ? TimeOfDay.Dusk : h == "night" ? TimeOfDay.Night : TimeOfDay.Noon; bool lit = TimeOfDay.At(hour).lightsOn;
                        Hour(hour); Object.DestroyImmediate(TailPic(player, ahead, false, eye, look, 1f, 0f, lit)); Two(h + "_braking", 1f, 0f, lit);
                    }
                    return;
                }
                foreach (var key in Env("PM_TAIL_CARS", "euro_hatch,fullsize_police,rx7_fd,charger_70,flatsix_turbo_96,coupe_97").Split(','))
                {
                    var def = CarModelLibrary.Load(key); if (def == null) { Line("tails: no shell " + key); continue; }
                    aBody.Apply(def, 0); Put(8.5f, 0f); Two(key);
                }
                aBody.Apply(CarModelLibrary.Load("euro_hatch"), 0);
                Put(14f, 0f); Two("far");
                Put(8.5f, 35f, 0.8f); Two("turning");
                Put(8.5f, 90f); Two("side");
                Put(8.5f, 180f); Two("oncoming");
                Put(8.5f, 0f);
                if (aLights != null) { aLights.SetLampOut(4); Two("left_out"); aLights.SetLampOut(8); Two("right_out"); aLights.SetLampOut(12); Two("both_out"); aLights.SetLampOut(0); }
                Two("dull", 0.15f);
                RaceHandoff.WeatherOverride = (int)Weather.Rain;
                TimeOfDay.Apply(TimeOfDay.Night, sun); NightGlow.PreviewAll(true); if (globals != null) globals.Apply();
                Two("rain", 1f, 1f);
            }
            finally { StreetLights.TwoTailLamps = was; Object.DestroyImmediate(ahead.gameObject); CarReflections.Off(); Hour(TimeOfDay.Night); }
        }

        /// <summary>The car paint as it ships, or without the line that turns the two lamps on: made from the text, no file.</summary>
        static Shader PaintShader(bool two)
        {
            string dir = "Assets/PSXRacing/Shaders/", src = File.ReadAllText(dir + "PSXCarPaint.shader");
            src = src.Replace("Shader \"PSX/CarPaint\"", "Shader \"Hidden/PSXCarPaint" + (two ? "Two" : "One") + "\"");
            src = Regex.Replace(src, "#include \"([^\"]+)\"", x => File.Exists(dir + x.Groups[1].Value) ? "#include \"" + dir + x.Groups[1].Value + "\"" : x.Value);
            if (!two) src = Regex.Replace(src, @"#define PSX_LAMP_WIDE[^\n]*", "");
            if (src.Contains("PSX_LAMP_WIDE") != two) throw new System.Exception("the line is not where it was");
            return ShaderUtil.CreateShaderAsset(src, true);
        }

        static void TailCost(CarBody body, CarController player)
        {
            Hour(TimeOfDay.Night);
            var rend = body.bodyFilter.GetComponent<Renderer>();
            var mine = CarModelLibrary.Load("coupe_97");
            body.Apply(mine, 0); PSXTexDecode.StampTree(player.gameObject);
            var mats = new Material[2];
            for (int k = 0; k < 2; k++)
            {
                var sh = PaintShader(k == 1);
                foreach (var m in ShaderUtil.GetShaderMessages(sh)) if (m.severity == ShaderCompilerMessageSeverity.Error) Line($"tailcost {sh.name}: {m.message} (line {m.line})");
                mats[k] = new Material(rend.sharedMaterial) { shader = sh };
                var info = ShaderUtil.GetShaderData(sh).GetSubshader(0).GetPass(0).CompileVariant(ShaderType.Fragment, new[] { "PSX_CAR_HD" }, ShaderCompilerPlatform.D3D, BuildTarget.StandaloneWindows64);
                Line($"tailcost {(k == 1 ? "with" : "without")} the code: {(info.Success ? Ops(info.ShaderData) : "FAILED")}");
            }
            // a full table: sixteen street lamps, four cars' tail lamps in reach of every pixel of the hood
            var t = player.transform;
            var pos = new Vector4[StreetLights.MaxLamps]; var col = new Vector4[StreetLights.MaxLamps]; var wide = new Vector4[StreetLights.MaxLamps];
            for (int i = 0; i < pos.Length; i++)
            {
                bool tail = i < 4;
                Vector3 p = tail ? t.TransformPoint(new Vector3((i % 2) * 3f - 1.5f, 0.8f, 6f + i * 1.5f)) : t.TransformPoint(new Vector3((i % 2) * 14f - 7f, 8.5f, (i - 10) * 12f));
                pos[i] = new Vector4(p.x, p.y, p.z, tail ? CarLights.TailLampRadius : 22f);
                col[i] = tail ? new Vector4(0.3f, 0.003f, 0.001f, 1f) : new Vector4(0.8f, 0.5f, 0.2f, 0f);
                if (tail) { Vector3 r = t.right * 0.66f; wide[i] = new Vector4(r.x, r.y, r.z, 0.8f); }
            }
            const int W = 3840, H = 2160, Layers = 12;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGBHalf); rt.Create();
            Vector3 eye = t.TransformPoint(new Vector3(0f, 1.5f, 1.2f));
            var view = Matrix4x4.Scale(new Vector3(1f, 1f, -1f)) * Matrix4x4.TRS(eye, Quaternion.LookRotation(t.TransformDirection(new Vector3(0f, -1f, 0.35f))), Vector3.one).inverse;
            var proj = Matrix4x4.Perspective(70f, W / (float)H, 0.02f, 100f);
            // 0: the shader without the code, 1: with it and the row OFF (no lens places sent), 2: with it and the row ON
            var none = new Vector4[StreetLights.MaxLamps]; string[] called = { "without the code", "row OFF", "row ON" };
            double Time(int v, int layers)
            {
                var cmd = new CommandBuffer();
                cmd.SetRenderTarget(rt); cmd.ClearRenderTarget(true, true, Color.clear);
                cmd.SetViewProjectionMatrices(view, proj);
                cmd.SetGlobalVector("_WorldSpaceCameraPos", eye);
                cmd.SetGlobalFloat("_PSXLampCount", pos.Length); cmd.SetGlobalFloat("_PSXLampPoints", 4f);
                cmd.SetGlobalVectorArray("_PSXLampPos", pos); cmd.SetGlobalVectorArray("_PSXLampColor", col); cmd.SetGlobalVectorArray("_PSXLampWide", v == 2 ? wide : none);
                for (int i = 0; i < layers; i++) cmd.DrawRenderer(rend, mats[Mathf.Min(v, 1)], 0, 0);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                Graphics.ExecuteCommandBuffer(cmd);
                AsyncGPUReadback.Request(rt, 0, 0, 1, 0, 1, 0, 1).WaitForCompletion();
                double ms = clock.Elapsed.TotalMilliseconds; cmd.Release(); return ms;
            }
            foreach (var m in mats) for (int p = 0; p < m.passCount; p++) ShaderUtil.CompilePass(m, p, true);
            for (int i = 0; i < 4; i++) for (int v = 0; v < 3; v++) Time(v, Layers);
            // how much of the picture is paint, and that the row does change it (the code really ran) while the shaders with the row OFF do not
            Color[] Shot(int v) { Time(v, 1); var keep = RenderTexture.active; RenderTexture.active = rt; var tex = new Texture2D(W, H, TextureFormat.RGBAFloat, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); RenderTexture.active = keep; var px = tex.GetPixels(); Object.DestroyImmediate(tex); return px; }
            int Differ(Color[] x, Color[] y) { int d = 0; for (int i = 0; i < x.Length; i++) if (Mathf.Abs(x[i].r - y[i].r) > 0.01f) d++; return d; }
            var a = Shot(0); var b = Shot(1); int paint = a.Count(c => c.a > 0f || c.maxColorComponent > 0f), offDiff = Differ(a, b); a = Shot(2); int onDiff = Differ(a, b);
            Line($"tailcost on {SystemInfo.graphicsDeviceName}: {W}x{H}, car paint on {100f * paint / a.Length:0} % of it, 16 street lamps and 4 tail lamps in the table; pixels changed: row OFF against no code {offDiff}, row ON {onDiff}");
            int rounds = SystemInfo.graphicsDeviceName.Contains("Basic Render") ? 3 : 80;
            for (int turn = 1; turn <= 2; turn++)
            {
                var ms = new[] { new List<double>(), new List<double>(), new List<double>() };
                var more = new[] { new List<double>(), new List<double>() };   // round by round: OFF - none, ON - OFF
                for (int i = 0; i < rounds; i++)
                {
                    var one = new double[3];
                    for (int k = 0; k < 3; k++) { int v = (i + k) % 3; one[v] = (Time(v, Layers) - Time(v, 0)) / Layers; }
                    for (int v = 0; v < 3; v++) ms[v].Add(one[v]);
                    more[0].Add(one[1] - one[0]); more[1].Add(one[2] - one[1]);
                }
                string Say(List<double> l) { l.Sort(); return $"{l[l.Count / 2]:0.0000} ({l[l.Count / 4]:0.0000} to {l[l.Count * 3 / 4]:0.0000})"; }
                Line($"tailcost turn {turn}, ms a whole picture, middle of {rounds} rounds (quarter to three quarters): " + string.Join(", ", Enumerable.Range(0, 3).Select(v => called[v] + " " + Say(ms[v]))) +
                     $"; round by round: the code with the row OFF {Say(more[0])} more, the row ON {Say(more[1])} more");
            }
            foreach (var o in new Object[] { rt, mats[0], mats[1] }) Object.DestroyImmediate(o);
        }
    }
}
