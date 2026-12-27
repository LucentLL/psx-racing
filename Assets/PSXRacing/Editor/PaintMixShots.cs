using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.UI;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// PAINT MIX (paint-1224): pictures and numbers for the owner's question, can the sliders replace a texture a colour?
    /// EDITOR, batch, with a graphics card. PM_PARTS (comma list): test (the rules and the save), cost (the shader's size
    /// against Hidden/PSXCarPaintPM0, the shader before this round, when it is in the project), road (cars in six colours, baked
    /// beside mixed, day and night, in the town), all (every player car in white and yellow), page (the paint shop's page),
    /// masks (the cars with a finer paint mask, or PM_MASKS, in a light and a black mix, front and rear, in the street), wear and
    /// wearday (a dirty, a rusty and a tired car in a mixed colour beside the same car in the ready-made one, on the turntable and
    /// in the street at noon. The game DRAWS no dirt and no rust: they take the shine off, and that shows in daylight only).
    /// PM_BAKED: a folder of baked HD sheets, &lt;shell&gt;__&lt;colour&gt;.png, for a car that ships none.
    /// Writes Screenshots/paintmix/*.png + paintmix.txt.
    /// </summary>
    public static partial class PaintMixShots
    {
        static string outDir;
        static readonly StringBuilder log = new StringBuilder();
        static string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
        static void Line(string s) { log.AppendLine(s); Debug.Log("[PaintMix] " + s); File.WriteAllText(Path.Combine(outDir, "paintmix.txt"), log.ToString()); }

        /// <summary>PM_END (HH:mm), or the file PM_STOP: no new picture after it, the run ends by itself (the card has another user then).</summary>
        static bool Late => File.Exists(Env("PM_STOP", "?")) || System.TimeSpan.TryParse(Env("PM_END", ""), out var end) && System.DateTime.Now.TimeOfDay > end;

        public static void Run()
        {
            outDir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "paintmix");
            Directory.CreateDirectory(outDir);
            log.Clear();
            bool was = PaintMix.On;
            int keepW = CarDotsShots.W, keepH = CarDotsShots.H;
            var t0 = System.DateTime.Now;
            foreach (var part in Env("PM_PARTS", "road,test,page,road2,wreck,all").Split(',').Select(s => s.Trim()))
                try
                {
                    if (Late) { Line($"-- {part} NOT DONE: PM_END"); continue; }
                    PaintMix.On = true;
                    if (part == "test") { LifeSimSelfTest.RunPaintMix(out string text); Line(text); }
                    else if (part == "cost") Cost();
                    else if (part == "warm") Warm();
                    else if (part == "road") Road(false, Env("PM_CARS", "coupe_97:red"), TimeOfDay.Noon, TimeOfDay.Dusk, TimeOfDay.Night);
                    else if (part == "road2") Road(false, Env("PM_CARS2", "midship_coupe:yellow,flatsix_coupe_87:yellow,rotary_coupe_87:bronze,longnose_71:brown"), TimeOfDay.Noon);
                    else if (part == "all") Road(true, null);
                    else if (part == "page") Page();
                    else if (part == "wreck") Wreck();
                    else if (part == "masks" || part.StartsWith("mask:")) { only = part.StartsWith("mask:") ? part.Substring(5) : null; Road(false, null); }   // mask:<shell> = that one car
                    else if (part == "wear") Wear();
                    else if (part == "tailtest") { LifeSimSelfTest.RunTailLamps(out string text); Line(text); }
                    else if (part == "tailbar") TailBars();
                    else if (part == "tails" || part == "tailcost") Road(false, part);
                    else if (part == "wearday") Road(false, "wearday");
                    Line($"-- {part} done at {(System.DateTime.Now - t0).TotalSeconds:0} s");
                }
                catch (System.Exception e) { Line("EXCEPTION in " + part + ": " + e); }
                finally { PaintMix.On = was; PaintMix.ForceBase = null; Shader.SetGlobalFloat("_PSXPaintDebug", 0f); LeaveAssets(part); }
            CarDotsShots.W = keepW; CarDotsShots.H = keepH;
            Line("PAINTMIX DONE");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>The pictures set values on the cars' own material files (HD sheets, the shader swap of Same): none of it may be saved
        /// (12-25: 109 files of the sandbox were).</summary>
        static void LeaveAssets(string part)
        {
            int n = 0;
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>()) if (EditorUtility.IsPersistent(m) && EditorUtility.IsDirty(m)) { EditorUtility.ClearDirty(m); n++; }
            if (n > 0) Line($"   {part}: {n} material files left unsaved");
        }

        // ---- what it costs --------------------------------------------------------------------------------------
        static void Cost()
        {
            foreach (var name in new[] { "Hidden/PSXCarPaintPM0", "PSX/CarPaint" })
            {
                var sh = Shader.Find(name);
                if (sh == null) { Line("cost: no shader " + name); continue; }
                foreach (var m in ShaderUtil.GetShaderMessages(sh)) Line($"cost {name} {m.severity}: {m.message} (line {m.line})");
                var pass = ShaderUtil.GetShaderData(sh).GetSubshader(0).GetPass(0);
                foreach (var kw in new[] { new string[0], new[] { "PSX_CAR_HD" } })
                    foreach (var plat in new[] { ShaderCompilerPlatform.D3D, ShaderCompilerPlatform.Vulkan, ShaderCompilerPlatform.GLES3x })
                    {
                        var info = pass.CompileVariant(plat == ShaderCompilerPlatform.D3D ? ShaderType.Fragment : ShaderType.Vertex /* the phone programs hold both stages here */, kw, plat, plat == ShaderCompilerPlatform.D3D ? BuildTarget.StandaloneWindows64 : BuildTarget.Android);
                        Line($"cost {name} [{string.Join(" ", kw)}] {plat}: {(info.Success ? "OK" : "FAILED " + string.Join(" | ", info.Messages.Select(m => m.message + " line " + m.line)))}, " +
                             $"{info.ShaderData?.Length ?? 0} bytes{(plat == ShaderCompilerPlatform.D3D ? ", " + Ops(info.ShaderData) : "")}");
                    }
            }
        }

        /// <summary>Instructions and texture reads in a D3D11 program (the reads: every sample opcode).</summary>
        static string Ops(byte[] b)
        {
            if (b == null) return "n/a";
            int at = -1;
            for (int i = 0; i + 4 <= b.Length; i++) if (b[i] == 'D' && b[i + 1] == 'X' && b[i + 2] == 'B' && b[i + 3] == 'C') { at = i; break; }
            if (at < 0) return "no DXBC";
            int ops = 0, reads = 0;
            for (int c = 0, n = System.BitConverter.ToInt32(b, at + 28); c < n; c++)
            {
                int off = at + System.BitConverter.ToInt32(b, at + 32 + 4 * c);
                string id = Encoding.ASCII.GetString(b, off, 4);
                if (id != "SHEX" && id != "SHDR") continue;
                int data = off + 8, len = System.BitConverter.ToInt32(b, data + 4);
                for (int p = 2; p < len;)
                {
                    uint tok = System.BitConverter.ToUInt32(b, data + 4 * p);
                    int op = (int)(tok & 0x7FF), l = op == 35 ? System.BitConverter.ToInt32(b, data + 4 * (p + 1)) : (int)((tok >> 24) & 0x7F);
                    if (l <= 0) break;
                    if (!(op >= 88 && op <= 106 || op >= 143 && op <= 173 || op == 35)) ops++;
                    if (op >= 69 && op <= 74) reads++;
                    p += l;
                }
            }
            return ops + " instructions, " + reads + " texture reads";
        }

        /// <summary>Compile the paint shader's programs of these pictures ahead (the editor keeps them): a run on the software driver
        /// can do it, so that the turn on the card is for pictures.</summary>
        static void Warm()
        {
            foreach (var (name, kws) in new[] { ("PSX/CarPaint", new[] { "PSX_CAR_HD" }), ("PSX/CarPaint", new[] { "PSX_CAR_HD", PaintMix.Keyword }), ("Hidden/PSXCarPaintPM0", new[] { "PSX_CAR_HD" }) })
            {
                var sh = Shader.Find(name); if (sh == null) { Line("warm: no shader " + name); continue; }
                var m = new Material(sh); foreach (var k in kws) m.EnableKeyword(k);
                var t = System.DateTime.Now;
                for (int p = 0; p < m.passCount; p++) ShaderUtil.CompilePass(m, p, true);
                Line($"warm: {name} [{string.Join(" ", kws)}] {m.passCount} passes in {(System.DateTime.Now - t).TotalSeconds:0} s on {SystemInfo.graphicsDeviceName}");
                Object.DestroyImmediate(m);
            }
        }

        // ---- the cars -------------------------------------------------------------------------------------------
        static readonly (string name, Color32 c)[] Six =
        {
            ("red", new Color32(176, 16, 24, 255)), ("blue", new Color32(24, 50, 124, 255)), ("black", new Color32(17, 18, 20, 255)),
            ("white", new Color32(226, 227, 223, 255)), ("silver", new Color32(163, 167, 173, 255)), ("yellow", new Color32(228, 176, 20, 255)),
            ("green", new Color32(16, 62, 36, 255)),
        };

        static string only;
        static Camera cam; static PSXCameraOutput output; static Light sun; static PSXGlobals globals;

        static void Road(bool every, string cars, params int[] hours)
        {
            EditorSceneManager.OpenScene(Env("PM_SCENE", PSXRacingBuilder.TownScenePath), OpenSceneMode.Single);     // (PM_SCENE: another road, in a box without the town)
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None)) c.enabled = false;
            output = Object.FindFirstObjectByType<PSXCameraOutput>();
            cam = output != null ? output.GetComponent<Camera>() : Camera.main;
            sun = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l => l.type == LightType.Directional);
            globals = Object.FindFirstObjectByType<PSXGlobals>();
            var player = Object.FindObjectsByType<CarController>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).FirstOrDefault(c => c.GetComponent<CarBody>() != null);
            if (cam == null || sun == null || player == null) { Line($"road: camera {cam != null} sun {sun != null} player {player != null}"); return; }
            var body = player.GetComponent<CarBody>();
            var main = GameObject.Find("TownMain");
            Physics.SyncTransforms();
            // the middle of the town's main street, beside its nearest lamp
            Hour(TimeOfDay.Night);
            Vector3 at = player.transform.position, fwd = player.transform.forward;
            if (main != null)
            {
                var b = main.GetComponent<Renderer>().bounds;
                fwd = b.size.x > b.size.z ? Vector3.right : Vector3.forward;
                float len = Mathf.Max(b.size.x, b.size.z), best = -1f;
                for (float s = -len * 0.4f; s <= len * 0.4f; s += 4f)
                {
                    var p = b.center + fwd * s;
                    float n = StreetLights.CountWithin(p, 14f, StreetLights.Kind.Street) * 10f + StreetLights.CountWithin(p, 9f, StreetLights.Kind.Street) - Mathf.Abs(s) / len;
                    if (n > best) { best = n; at = p; }
                }
                Line($"road: street {b.size.x:0}x{b.size.z:0} m, lamps within 14 m of the car {StreetLights.CountWithin(at, 14f, StreetLights.Kind.Street)}");
            }
            if (Physics.Raycast(at + Vector3.up * 8f, Vector3.down, out var hit, 60f)) at = hit.point;
            player.transform.SetPositionAndRotation(at, Quaternion.LookRotation(fwd));
            Physics.SyncTransforms();
            cam.ResetProjectionMatrix(); cam.nearClipPlane = 0.05f; cam.farClipPlane = 3000f;

            if (every) { Every(body, player); return; }
            if (cars == null) { Masks(body, player); return; }
            if (cars == "wearday") { WearDay(body, player); return; }
            if (cars == "tails") { Tails(body, player); return; }
            if (cars == "tailcost") { TailCost(body, player); return; }
            if (cars == "rim") { Rims(body, player); return; }
            foreach (var spec in cars.Split(','))
            {
                var lights = player.GetComponent<CarLights>();
                foreach (int hour in hours)
                {
                    Hour(hour);
                    string when = hour == TimeOfDay.Night ? "night" : hour == TimeOfDay.Dusk ? "dusk" : "day";
                    string key = spec.Split(':')[0], from = spec.Split(':')[1];
                    var def = CarModelLibrary.Load(key);
                    PaintMix.ForceBase = from;     // the sheet the artist delivered, not the white one made from it
                    PaintMix.Forget();
                    int own = System.Array.FindIndex(def.skinNames, s => s.Contains(from));
                    body.Apply(def, own); PSXTexDecode.StampTree(player.gameObject);
                    if (lights != null) lights.PreviewBuild(hour == TimeOfDay.Night || hour == TimeOfDay.Dusk, false);
                    Frame(player.transform, 1920, 1080);
                    var rend = body.bodyFilter.GetComponent<Renderer>();
                    Line($"{key} {when}: from {def.skinNames[own]}, mask on {rend.sharedMaterial.GetFloat(CarMatMask.OnId)}, HD sheet {rend.sharedMaterial.IsKeywordEnabled("PSX_CAR_HD")}, wheels on their own material {def.wheelMaterial != null}");
                    // what is paint in this picture (the mix itself says so: white against black, everything else is equal)
                    Texture2D Pic() { PSXTexDecode.StampTree(player.gameObject); CarReflections.CaptureNow(player.transform, cam); return CarDotsShots.Render(cam, output, true); }
                    var origPic = Pic();
                    Save(origPic, $"{key}_{when}_own", true);
                    PaintMix.On = false; body.Apply(def, own);
                    Same($"{key} {when}", () => Pic());
                    PaintMix.On = true;
                    Texture2D light = null, dark = null;
                    foreach (var (cn, target) in Six)
                    {
                        int baked = System.Array.FindIndex(def.skinNames, n => n.Contains("_" + cn + "_"));
                        // the ready-made colour of the same name, measured off the car; the sliders at the nearest whole step, as a player leaves them
                        PaintMix.ToSliders(baked >= 0 ? PaintMix.PaintOf(def, baked) : (Color)target, out float h, out float s, out float bri);
                        int mix = PaintMix.FromSliders(h, s, bri);
                        body.Apply(def, mix);
                        var a = Pic(); Save(a, $"{key}_{when}_{cn}_MIX", true);
                        if (cn == "white") light = a; if (cn == "black") dark = a;
                        Texture2D b = null;
                        string file = Path.Combine(Env("PM_BAKED", ""), key + "__" + cn + ".png");
                        if (baked >= 0) { body.Apply(def, baked); b = Pic(); }
                        else if (File.Exists(file))
                        {
                            body.Apply(def, own);
                            var src = rend.sharedMaterial;
                            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = cn, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 16 };
                            tex.LoadImage(File.ReadAllBytes(file));
                            var m = new Material(src); m.SetTexture("_MainTex", tex);
                            rend.sharedMaterial = m;
                            CarReflections.CaptureNow(player.transform, cam);
                            b = CarDotsShots.Render(cam, output, true);
                            rend.sharedMaterial = src;
                        }
                        if (b != null) Save(b, $"{key}_{when}_{cn}_BAKED", true);
                        Line($"  {cn}: sliders {h:0} / {s:0} / {bri:0} = {PaintMix.SaveName(mix)} {PaintMix.NameOf(mix)}, against the baked sheet: {(b != null ? Diff(a, b, null) : "none ships")}");
                        if (b != null) Object.DestroyImmediate(b);
                        if (a != light && a != dark) Object.DestroyImmediate(a);
                    }
                    // the ends of the sliders: the strongest, brightest colour there is and the darkest
                    foreach (var (cn, code) in new[] { ("brightest", PaintMix.FromSliders(100f, 100f, 100f)), ("darkest", PaintMix.FromSliders(0f, 0f, 0f)) })
                    { body.Apply(def, code); Save(Pic(), $"{key}_{when}_{cn}_MIX", false); }
                    if (light != null && dark != null) Still(light, dark, key, when);
                    foreach (var t in new[] { origPic, light, dark }) if (t != null) Object.DestroyImmediate(t);
                }
            }
            CarReflections.Off();
        }

        /// <summary>Glass, lamps, tyres, plate, road: a white car and a black car must be the same picture there. The parts
        /// are read off the mask pictures (debug 19 glass / metal / trim, 20 paint) with every reflection the two share.</summary>
        static void Still(Texture2D light, Texture2D dark, string key, string when)
        {
            Shader.SetGlobalFloat("_PSXPaintDebug", 20f); var paint = CarDotsShots.Render(cam, output, false).GetPixels32();
            Shader.SetGlobalFloat("_PSXPaintDebug", 0f);
            var a = light.GetPixels32(); var b = dark.GetPixels32();
            int n = 0, moved = 0, big = 0;
            var mark = new Color32[a.Length];
            for (int i = 0; i < a.Length; i++)
            {
                int d = Mathf.Max(Mathf.Abs(a[i].r - b[i].r), Mathf.Max(Mathf.Abs(a[i].g - b[i].g), Mathf.Abs(a[i].b - b[i].b)));
                byte v = (byte)Mathf.Min(255, d * 4);
                mark[i] = new Color32(v, v, v, 255);
                n++; if (d > 3) moved++; if (d > 24) big++;
            }
            var t = new Texture2D(light.width, light.height, TextureFormat.RGB24, false); t.SetPixels32(mark); t.Apply();
            Save(t, $"{key}_{when}_CHANGED", false);
            Line($"  {key} {when}: pixels that differ between the white and the black mix by more than 3 of 255: {moved} of {n}, by more than 24: {big} (picture _CHANGED)");
        }

        /// <summary>The LAB row off: the picture by the shader of this round against the one before it (Hidden/PSXCarPaintPM0, put into
        /// the project for the run only). Bit for bit the same is the claim; the same shader twice is the test of the test.</summary>
        static void Same(string what, System.Func<Texture2D> pic)
        {
            var old = Shader.Find("Hidden/PSXCarPaintPM0"); var now = Shader.Find("PSX/CarPaint");
            if (old == null || now == null) { Line($"  row off, {what}: no shader to compare with"); return; }
            var all = Resources.FindObjectsOfTypeAll<Material>().Where(m => m.shader == now).ToArray();
            int mixed = all.Count(m => m.GetVector("_PSXTint").w > 0f && !m.name.EndsWith("_mix"));
            var a = pic(); var b = pic();
            foreach (var m in all) { int q = m.renderQueue; m.shader = old; m.renderQueue = q; }
            Texture2D c; int swapped;
            try { c = pic(); swapped = Resources.FindObjectsOfTypeAll<Material>().Count(m => m.shader == old); }
            finally { foreach (var m in Resources.FindObjectsOfTypeAll<Material>()) if (m.shader == old) { int q = m.renderQueue; m.shader = now; m.renderQueue = q; } }
            var d = pic();
            Line($"  row off, {what}: this round's shader against the one before it: {Diff(a, c, null)}. ({swapped} materials swapped, {mixed} liveries tinted. The same shader twice: {Diff(a, b, null)}; after swapping back: {Diff(a, d, null)})");
            foreach (var t in new[] { a, b, c, d }) Object.DestroyImmediate(t);
        }

        static string Diff(Texture2D x, Texture2D y, bool[] on)
        {
            var a = x.GetPixels32(); var b = y.GetPixels32();
            long sum = 0; int n = 0, over = 0, max = 0;
            for (int i = 0; i < a.Length; i++)
            {
                int d = Mathf.Max(Mathf.Abs(a[i].r - b[i].r), Mathf.Max(Mathf.Abs(a[i].g - b[i].g), Mathf.Abs(a[i].b - b[i].b)));
                if (d == 0) continue;
                n++; sum += d; if (d > 8) over++; if (d > max) max = d;
            }
            return $"{n} pixels differ, by {(n > 0 ? sum / (float)n : 0f):0.0} of 255 on average, {over} by more than 8, at most {max}";
        }

        static void Every(CarBody body, CarController player)
        {
            Hour(TimeOfDay.Noon);
            foreach (var key in CarModelLibrary.RacerKeys.Concat(CarModelLibrary.KeptKeys))
            {
                var def = CarModelLibrary.Load(key);
                if (def == null || def.key != key) { Line("every: no shell " + key); continue; }
                Line($"every: {key} skins {def.SkinCount} mask {CarMatMask.For(key) != null} paint-only mask {CarMatMask.PaintOnly(key) != null} sliders {(PaintMix.Can(def) ? "WORK" : "do not work")}");
                foreach (var (cn, target) in Six.Where(s => s.name == "white" || s.name == "yellow" || s.name == "blue"))
                {
                    body.Apply(def, PaintMix.Code(target)); PSXTexDecode.StampTree(player.gameObject);
                    Frame(player.transform, 960, 540);
                    CarReflections.CaptureNow(player.transform, cam);
                    Save(CarDotsShots.Render(cam, output, true), $"every_{key}_{cn}", false);
                }
            }
            CarReflections.Off();
        }

        /// <summary>The cars whose mixes go through a finer mask (paintmask.py): the sheet as it is, a light mix and a black one, front and
        /// rear. A line of the old colour shows in the black one, a lamp or a chrome strip that was painted over in the light one.</summary>
        static void Masks(CarBody body, CarController player)
        {
            Hour(TimeOfDay.Noon);
            var first = Resources.Load<TextAsset>("CarPaintRef").text.Split('\n').Select(l => l.Trim().Split(' ')).Where(p => p.Length == 6 && p[0] != "#").GroupBy(p => p[0]).ToDictionary(g => g.Key, g => g.First());
            PaintMix.ForceBase = null; PaintMix.Forget();
            foreach (var key in (only ?? Env("PM_MASKS", "midship_coupe,flatsix_coupe,flatsix_coupe_87,rotary_coupe_87,rally_coupe_98,coupe_99,pony_coupe_67,civic_eg,coupe_88,hatch_83_popup,hatch_76,sedan_98,fastback_96")).Split(','))
            {
                var def = CarModelLibrary.Load(key);
                if (def == null || def.key != key || !first.TryGetValue(key, out var row) || !PaintMix.Can(def)) { Line($"masks: {key} NOT DRAWN (shell {def != null && def.key == key}, reference line {first.ContainsKey(key)})"); continue; }
                int own = System.Array.IndexOf(def.skinNames, row[1]);
                bool pale = float.Parse(row[3], System.Globalization.CultureInfo.InvariantCulture) > 0.3f;   // a white or pale sheet: yellow is its light mix
                if (Late) { Line($"masks: {key} NOT DRAWN: PM_END"); continue; }
                foreach (bool rear in new[] { false, true })
                    foreach (var (name, skin) in new[] { ("own", own), ("light", PaintMix.Code(pale ? new Color32(228, 176, 20, 255) : new Color32(226, 227, 223, 255))), ("black", PaintMix.Code(new Color32(17, 18, 20, 255))), ("yellow", PaintMix.Code(new Color32(228, 176, 20, 255))), ("red", PaintMix.Code(new Color32(176, 16, 14, 255))) })
                    {
                        if ((name == "yellow" || name == "red") && !Env("PM_STRONG", "").Split(',').Contains(key)) continue;   // a black panel shows a strong colour best
                        body.Apply(def, skin); PSXTexDecode.StampTree(player.gameObject);
                        Frame(player.transform, 1280, 720, rear);
                        CarReflections.CaptureNow(player.transform, cam);
                        Save(CarDotsShots.Render(cam, output, true), $"mask_{key}_{(rear ? "rear" : "front")}_{name}", false);
                        if (name == "black" && CarMatMask.PaintOnly(key) != null) BeforeMask(player.transform, body, key, $"mask_{key}_{(rear ? "rear" : "front")}_blackold");
                        if (rear || name == "own") continue;
                        var m = body.bodyFilter.GetComponent<Renderer>().sharedMaterial; var t = m.GetTexture("_CarMatMask");
                        Line($"masks: {key} {name}: from {row[1]}, mask {(t != null ? t.name + " " + t.width + "x" + t.height : "NONE")}, HD sheet {m.IsKeywordEnabled("PSX_CAR_HD")}, mix {m.IsKeywordEnabled(PaintMix.Keyword)}");
                    }
            }
            CarReflections.Off();
        }

        /// <summary>The same view and colour through the mask the car had before this round: the shipped one, or PM_OLD/&lt;shell&gt;.png.</summary>
        static void BeforeMask(Transform car, CarBody body, string key, string file)
        {
            var now = body.bodyFilter.GetComponent<Renderer>().sharedMaterial;
            Texture2D old = CarMatMask.For(key), mine = null;
            string f = Path.Combine(Env("PM_OLD", ""), key + ".png");
            if (File.Exists(f)) { old = mine = new Texture2D(2, 2, TextureFormat.RGBA32, true, true) { name = key + "_before", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8 }; mine.LoadImage(File.ReadAllBytes(f)); }
            if (old == null) { Line($"masks: {key} has no older mask"); return; }
            var m = new Material(now); m.SetTexture(CarMatMask.MaskId, old);
            var on = car.GetComponentsInChildren<Renderer>(true).Where(r => r.sharedMaterial == now).ToArray();
            foreach (var r in on) r.sharedMaterial = m;
            CarReflections.CaptureNow(car, cam);
            Save(CarDotsShots.Render(cam, output, true), file, false);
            foreach (var r in on) r.sharedMaterial = now;
            Object.DestroyImmediate(m); if (mine != null) Object.DestroyImmediate(mine);
        }

        static readonly (string state, float paint, float dirt, bool rust)[] WearStates = { ("clean", 95f, 0f, false), ("dirty", 95f, 1f, false), ("rust", 95f, 0f, true), ("worn", 30f, 0.8f, true) };

        static void SetWear(OwnedCar car, float paint, float dirt, bool rust)
        {
            car.paint = paint; car.dirt = dirt; car.faults.Clear();
            if (rust) foreach (var id in new[] { "minor_rust", "panel_rust" }) car.faults.Add(new CarFault { id = id, label = "Rust", hidden = false, diagnosed = true });
        }

        /// <summary>The same in the street at noon, where a lost shine shows: the sky is gone from the hood and the doors. The last number
        /// is the test of the test: a clean car against a worn one must NOT come out alike.</summary>
        static void WearDay(CarBody body, CarController player)
        {
            Hour(TimeOfDay.Noon);
            LifeSimManager.UseScratchSave("paintmixwear");
            var keep = new Dictionary<string, Texture2D>();
            try
            {
                LifeSimManager.StartNewGame("VINCE", 25, LifeRules.DefaultJobIndex);
                var s = LifeSimManager.State;
                var spec = CarCatalog.All.First(c => c != null && CarModelLibrary.KeyFor(c) == "coupe_97");
                var car = CarMarket.MakeOwnedCar(s, spec, 90, 60000f, spec.price);
                car.id = "pm_s"; s.cars.Add(car);
                var def = Paint.DefFor(spec);
                PaintMix.ForceBase = "red"; PaintMix.Forget();
                int blue = System.Array.FindIndex(def.skinNames, n => n.Contains("_blue_"));
                PaintMix.ToSliders(PaintMix.PaintOf(def, blue), out float h, out float sat, out float bri);
                int mix = PaintMix.FromSliders(h, sat, bri);
                foreach (var (state, paint, dirt, rust) in WearStates)
                {
                    SetWear(car, paint, dirt, rust);
                    float shine = PaintGloss.Of(car);
                    foreach (var (skin, name) in new[] { (blue, "BAKED"), (mix, "MIX") })
                    {
                        body.Apply(def, skin); PSXTexDecode.StampTree(player.gameObject);
                        Frame(player.transform, 1280, 720);
                        PaintGloss.WriteAll(player.transform, shine);
                        CarReflections.CaptureNow(player.transform, cam);
                        var t = CarDotsShots.Render(cam, output, true); Save(t, $"wearday_{state}_{name}", true); keep[state + name] = t;
                    }
                    Line($"wearday {state}: shine {shine:0.00}; mix against the ready-made blue: {Diff(keep[state + "MIX"], keep[state + "BAKED"], null)}" + (state == "clean" ? "" : $". Against its clean self: ready-made {Diff(keep[state + "BAKED"], keep["cleanBAKED"], null)}; mix {Diff(keep[state + "MIX"], keep["cleanMIX"], null)}"));
                }
                Line($"wearday, the test of the test: a CLEAN mix against the WORN ready-made car: {Diff(keep["cleanMIX"], keep["wornBAKED"], null)}");
            }
            finally { foreach (var t in keep.Values) Object.DestroyImmediate(t); LifeSimManager.DeleteSave(); LifeSimManager.UseCareerSave(); CarReflections.Off(); }
        }

        /// <summary>A dirty, a rusty and a tired car in a mixed colour, on the turntable: the mix beside the ready-made sheet of the same
        /// colour in the same state. What these do to a car's look here is its shine (PaintGloss.Of; no dirt and no rust is drawn), so
        /// each has to move both alike.</summary>
        static void Wear()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var canvasGo = new GameObject("PM_Canvas"); canvasGo.AddComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var panel = (RectTransform)new GameObject("PM_Panel", typeof(RectTransform)).transform;
            panel.SetParent(canvasGo.transform, false);
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f); panel.sizeDelta = new Vector2(1280f, 720f);
            var v = new GameObject("PM_Viewer").AddComponent<CarViewer>();
            LifeSimManager.UseScratchSave("paintmixwear");
            try
            {
                LifeSimManager.StartNewGame("VINCE", 25, LifeRules.DefaultJobIndex);
                var s = LifeSimManager.State;
                var spec = CarCatalog.All.First(c => c != null && CarModelLibrary.KeyFor(c) == "coupe_97");
                var car = CarMarket.MakeOwnedCar(s, spec, 90, 60000f, spec.price);
                car.id = "pm_d"; s.cars.Add(car); s.activeCar = car.id;
                var def = Paint.DefFor(spec);
                PaintMix.ForceBase = "red"; PaintMix.Forget();
                int blue = System.Array.FindIndex(def.skinNames, n => n.Contains("_blue_"));
                PaintMix.ToSliders(PaintMix.PaintOf(def, blue), out float h, out float sat, out float bri);
                int mix = PaintMix.FromSliders(h, sat, bri);
                Texture2D Pic(int skin, string name)
                {
                    v.ShowOwned(car, spec, skin); v.AttachStudio(panel); v.ResetStudioAngle(); v.TurnBy(215f - v.Yaw); v.Tick(0f, 0f); v.RenderNow();
                    var t = CarDotsShots.Read(v.StudioTexture); Save(t, name, true); return t;
                }
                Texture2D cleanBaked = null, cleanMix = null;
                foreach (var (state, paint, dirt, rust) in WearStates)
                {
                    SetWear(car, paint, dirt, rust);
                    var a = Pic(blue, $"wear_{state}_BAKED"); var b = Pic(mix, $"wear_{state}_MIX");
                    Line($"wear {state}: shine {PaintGloss.Of(car):0.00}; mix against the ready-made blue: {Diff(b, a, null)}" + (cleanBaked == null ? "" : $". Against its clean self: ready-made {Diff(a, cleanBaked, null)}; mix {Diff(b, cleanMix, null)}"));
                    if (cleanBaked == null) { cleanBaked = a; cleanMix = b; } else { Object.DestroyImmediate(a); Object.DestroyImmediate(b); }
                }
                Object.DestroyImmediate(cleanBaked); Object.DestroyImmediate(cleanMix);
            }
            finally { LifeSimManager.DeleteSave(); LifeSimManager.UseCareerSave(); }
        }

        /// <summary>A crashed, worn car on the turntable: bare metal and scratches lie over the mixed paint in their own colours.</summary>
        static void Wreck()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var canvasGo = new GameObject("PM_Canvas"); canvasGo.AddComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var panel = (RectTransform)new GameObject("PM_Panel", typeof(RectTransform)).transform;
            panel.SetParent(canvasGo.transform, false);
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f); panel.sizeDelta = new Vector2(1920f, 1080f);
            var v = new GameObject("PM_Viewer").AddComponent<CarViewer>();
            LifeSimManager.UseScratchSave("paintmixwreck");
            try
            {
                LifeSimManager.StartNewGame("VINCE", 25, LifeRules.DefaultJobIndex);
                var s = LifeSimManager.State;
                var spec = CarCatalog.All.First(c => c != null && CarModelLibrary.KeyFor(c) == "coupe_97");
                var car = CarMarket.MakeOwnedCar(s, spec, 90, 140000f, spec.price);
                car.id = "pm_w"; car.faults.Clear(); car.paint = 18f; s.cars.Add(car); s.activeCar = car.id;
                bool hit = LifeSimSelfTest.DvCrash(s, car, 77101, DamageModel.ZFront, -1, 8.6f, (DamageModel.PanelId, 3, DamageModel.ZFront, -1), (DamageModel.LampId, 1, DamageModel.ZFront, -1))
                         & LifeSimSelfTest.DvCrash(s, car, 77102, DamageModel.ZSide, -1, 5.4f, (DamageModel.PanelId, 3, DamageModel.ZSide, -1));
                var def = Paint.DefFor(spec);
                PaintMix.ForceBase = "red"; PaintMix.Forget();
                int blue = System.Array.FindIndex(def.skinNames, n => n.Contains("_blue_")), red = System.Array.FindIndex(def.skinNames, n => n.Contains("_red_"));
                Texture2D Pic(int skin, string name)
                {
                    v.ShowOwned(car, spec, skin); v.AttachStudio(panel); v.ResetStudioAngle(); v.TurnBy(215f - v.Yaw); v.Tick(0f, 0f); v.RenderNow();
                    var t = CarDotsShots.Read(v.StudioTexture); Save(t, name, true); return t;
                }
                Pic(red, "wreck_red_own");
                PaintMix.On = false;
                Same("the wreck on the turntable", () => { v.RenderNow(); return CarDotsShots.Read(v.StudioTexture); });
                PaintMix.On = true;
                var b = Pic(blue, "wreck_blue_BAKED");
                var a = Pic(PaintMix.Code(new Color32(34, 66, 132, 255)), "wreck_blue_MIX");
                Line($"wreck: crash rows on the car {hit}; blue mix against the baked blue sheet: {Diff(a, b, null)}");
                Pic(PaintMix.Code(new Color32(226, 227, 223, 255)), "wreck_white_MIX");
            }
            finally { LifeSimManager.DeleteSave(); LifeSimManager.UseCareerSave(); }
        }

        static void Hour(int hour)
        {
            RaceHandoff.WeatherOverride = (int)Weather.Clear;
            RaceHandoff.CalendarDay = 0;
            Seasons.Invalidate(); TimeOfDay.Apply(hour, sun); Seasons.Invalidate(); TimeOfDay.Apply(hour, sun);
            NightGlow.PreviewAll(TimeOfDay.At(hour).lightsOn);
            if (globals != null) globals.Apply();
            Shader.SetGlobalFloat(PaintGloss.CarWetId, 0f);
            Shader.SetGlobalVector(PaintGloss.CarDropsId, Vector4.zero);
        }

        /// <summary>The front three-quarter, the car filling the frame.</summary>
        static void Frame(Transform car, int w, int h, bool rear = false)
        {
            CarDotsShots.W = w; CarDotsShots.H = h;
            var bs = car.GetComponentsInChildren<Renderer>(false).Where(r => r.enabled && !(r is ParticleSystemRenderer) && r.name == "Body" || r.GetComponent<MeshFilter>() == car.GetComponent<CarBody>().bodyFilter).ToArray();
            var b = bs.Length > 0 ? bs[0].bounds : new Bounds(car.position + Vector3.up * 0.6f, new Vector3(2f, 1.3f, 4.5f));
            foreach (var r in bs) b.Encapsulate(r.bounds);
            float len = Mathf.Max(b.size.x, b.size.z);
            var ahead = rear ? -car.forward : car.forward;
            var eye = b.center + ahead * len * 0.98f - car.right * len * 0.80f + Vector3.up * 0.95f;
            cam.fieldOfView = 34f; cam.aspect = w / (float)h;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(b.center + ahead * 0.1f - eye));
            PaintGloss.WriteAll(car, 1f);
            StreetLights.Push(eye, cam.transform.forward);
        }

        static void Save(Texture2D t, string name, bool keep)
        {
            File.WriteAllBytes(Path.Combine(outDir, name + ".png"), t.EncodeToPNG());
            if (!keep) Object.DestroyImmediate(t);
        }

        // ---- the page -------------------------------------------------------------------------------------------
        static void Page()
        {
            var sizes = new[] { ("4k", 3840, 2160), ("1080", 1920, 1080), ("phone", 2400, 1080) };
            CarSpec Of(string shell) => CarCatalog.All.FirstOrDefault(c => c != null && CarModelLibrary.KeyFor(c) == shell);
            LifeSimManager.UseScratchSave("paintmix");
            int visit = HomeCalls.TaxiVisitOrd; string place = HomeCalls.TaxiPlaceId;
            LifeHomePreview.clipCount = 0;
            Application.logMessageReceived += Hear;
            try
            {
                LifeSimManager.StartNewGame("VINCE", 25, LifeRules.DefaultJobIndex);
                var s = LifeSimManager.State;
                s.money = 9400;
                OwnedCar Give(string shell, string id)
                {
                    var spec = Of(shell);
                    if (spec == null) { Line("page: no car on the shell " + shell); return null; }
                    var c = CarMarket.MakeOwnedCar(s, spec, 90, 61000f, spec.price);
                    c.id = id; c.faults.Clear(); s.cars.Add(c); return c;
                }
                var red = Give("coupe_97", "pm_a"); var one = Give("coupe_03", "pm_b");
                s.activeCar = red.id;
                int mix = PaintMix.FromSliders(268f, 62f, 38f);
                (string, object)[] F(int pick) => new[] { ("paintPick", (object)pick) };
                PaintMix.On = false;
                LifeHomePreview.Shoot(outDir, "paint_OFF", "paint", garageCar: red.id, sizes: sizes);
                PaintMix.On = true;
                LifeHomePreview.Shoot(outDir, "paint_ON_opened", "paint", garageCar: red.id, sizes: sizes, probe: Opened);
                LifeHomePreview.Shoot(outDir, "paint_ON_purple", "paint", garageCar: red.id, sizes: sizes, fields: F(mix), probe: Drag);
                // a dirty car on the live page: today's state, the first slider step, and back by the tile of its own paint
                float keepDirt = red.dirt; red.dirt = 1f;
                LifeHomePreview.Shoot(outDir, "paint_ON_dirty_today", "paint", garageCar: red.id, sizes: new[] { sizes[1] }, probe: Opened);
                LifeHomePreview.Shoot(outDir, "paint_ON_dirty_picked", "paint", garageCar: red.id, sizes: new[] { sizes[1] }, probe: Picked);
                string keepSkin = red.paintSkin; red.paintSkin = PaintMix.SaveName(mix);
                LifeHomePreview.Shoot(outDir, "paint_ON_dirty_mixworn", "paint", garageCar: red.id, sizes: sizes, probe: Picked);
                red.dirt = keepDirt; red.paintSkin = keepSkin;
                LifeHomePreview.Shoot(outDir, "paint_ON_onecolour", "paint", garageCar: one.id, sizes: sizes, fields: F(PaintMix.FromSliders(28f, 90f, 86f)));
                // the car standing at the shop: the button takes the money
                HomeCalls.TaxiVisitOrd = Duty.NowOrd(s);
                foreach (var p in Places.Listed(s)) if (CarWhere.VenueOfKind(p.kind) == CarWhere.VenuePaint) { HomeCalls.TaxiPlaceId = p.id; red.standAt = p.id; break; }
                LifeHomePreview.Shoot(outDir, "paint_ON_shop", "paint", garageCar: red.id, sizes: sizes, fields: F(mix), probe: Hands);
                // sprayed: the menu's own car wears it
                red.paintSkin = PaintMix.SaveName(mix);
                LifeHomePreview.Shoot(outDir, "garage_mixed", "garage", sizes: new[] { sizes[1] }, fields: new[] { ("garageShowId", (object)red.id) });
            }
            finally
            {
                Application.logMessageReceived -= Hear;
                HomeCalls.TaxiVisitOrd = visit; HomeCalls.TaxiPlaceId = place;
                LifeSimManager.DeleteSave();   // the scratch one
                LifeSimManager.UseCareerSave();
                MenuKit.ScreenSizeOverride = Vector2.zero;
                RaceHandoff.ClearAll();
            }
            Line("page: clipped texts " + LifeHomePreview.clipCount);
        }

        static void Hear(string text, string stack, LogType type)
        {
            if (text.StartsWith("[HomePreview]") && (text.Contains("SCROLLS") || text.Contains("fits") || text.Contains("nav") || text.Contains("CLIP") || type == LogType.Error)
                || type == LogType.Exception) Line("  " + text.Replace("[HomePreview] ", ""));
        }

        /// <summary>The page as it opens: the car's own paint is in the gun (its tile is the one marked), and nothing was mixed.</summary>
        static void Opened(LifeHomeScreen screen, string where)
        {
            var pick = (int)typeof(LifeHomeScreen).GetField("paintPick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(screen);
            var marked = Object.FindObjectsByType<Button>(FindObjectsSortMode.None).Where(b => b.name.StartsWith("Btn_COLOUR_") && b.GetComponent<Image>() is Image im && im.color.r > im.color.b * 1.5f).Select(b => b.name).ToArray();
            Line($"  opened {where}: picked {pick}, marked {(marked.Length > 0 ? string.Join(" ", marked) : "none")}: {(pick < 0 && marked.Length == 1 ? "OK" : "FAILED")}");
        }

        /// <summary>The page of a dirty car: dull as it stands, shining from the first slider step on, dull again on its own paint's tile
        /// (its press builds the page anew, so the car is asked, not the picture); left with the slider's colour.</summary>
        static void Picked(LifeHomeScreen screen, string where)
        {
            var v = Object.FindFirstObjectByType<CarViewer>();
            var sl = Object.FindObjectsByType<PaintSlider>(FindObjectsSortMode.None).OrderByDescending(x => x.transform.position.y).ToArray();
            if (v == null || sl.Length != 3) { Line($"  picked {where}: FAILED, {sl.Length} sliders"); return; }
            float Shine() { var b = new MaterialPropertyBlock(); v.BodyRenderer.GetPropertyBlock(b); return b.HasFloat(PaintGloss.GlossId) ? b.GetFloat(PaintGloss.GlossId) : 1f; }
            float h0 = sl[0].value, today = Shine();
            sl[0].value = h0 > 180f ? h0 - 120f : h0 + 120f; float picked = Shine();
            sl[0].value = h0; float same = Shine();   // the slider back where it stood: today's paint only if that was a mixed one
            sl[0].value = h0 > 180f ? h0 - 120f : h0 + 120f; float again = Shine();
            var tiles = Object.FindObjectsByType<Button>(FindObjectsSortMode.None).Where(b => b.name.StartsWith("Btn_COLOUR_")).Select(b => b.name).OrderBy(n => n).ToArray();
            bool ok = today < 0.2f && picked > 0.99f && again > 0.99f;
            Line($"  picked {where}: shine {today:0.00} as it stands, {picked:0.00} after a slider step, {same:0.00} with the slider back, {again:0.00} moved again; tiles {string.Join(" ", tiles)}: {(ok ? "OK" : "FAILED")}");
        }

        /// <summary>What a mouse button, a finger, a key and a stick send to this page (the input module turns the first two into pointer
        /// events at a point of the screen and the others into moves of the selected control): the same events, through the page's own
        /// raycaster, at the shop, where SPRAY IT is live.</summary>
        static void Hands(LifeHomeScreen screen, string where)
        {
            var sl = Object.FindObjectsByType<PaintSlider>(FindObjectsSortMode.None).OrderByDescending(x => x.transform.position.y).ToArray();
            var canvas = sl.Length > 0 ? sl[0].GetComponentInParent<Canvas>().rootCanvas : null; var c = canvas != null ? canvas.worldCamera : null;
            if (sl.Length != 3 || c == null) { Line($"  hands {where}: {sl.Length} sliders, camera {c != null}: FAILED"); return; }
            c.Render();   // a graphic takes a press once it was drawn
            var es = EventSystem.current != null ? EventSystem.current : new GameObject("PM_ES").AddComponent<EventSystem>();
            RaycastResult At(Vector2 px, out PointerEventData p)
            {
                p = new PointerEventData(es) { position = px, button = PointerEventData.InputButton.Left, pointerId = 0 };
                var all = new List<RaycastResult>();
                foreach (var rc in Object.FindObjectsByType<GraphicRaycaster>(FindObjectsSortMode.None)) { var one = new List<RaycastResult>(); rc.Raycast(p, one); if (one.Count > 0) all.Add(one[0]); }
                return all.OrderByDescending(x => x.sortingOrder).FirstOrDefault();
            }
            Vector2 On(RectTransform rt, float k) { var q = new Vector3[4]; rt.GetWorldCorners(q); return RectTransformUtility.WorldToScreenPoint(c, Vector3.Lerp((q[0] + q[1]) * 0.5f, (q[3] + q[2]) * 0.5f, k)); }
            float High(RectTransform rt) { var q = new Vector3[4]; rt.GetWorldCorners(q); return RectTransformUtility.WorldToScreenPoint(c, q[1]).y - RectTransformUtility.WorldToScreenPoint(c, q[0]).y; }
            bool ok = true; var said = new List<string>();
            foreach (var x in sl)
            {
                float keep = x.value, span = x.maxValue - x.minValue; var area = (RectTransform)x.handleRect.parent;
                x.value = x.minValue;
                var hit = At(On(area, 0.7f), out var p);
                var got = hit.gameObject != null ? ExecuteEvents.GetEventHandler<IPointerDownHandler>(hit.gameObject) : null;
                if (got != x.gameObject) { ok = false; said.Add($"{x.name}: the press lands on {(got != null ? got.name : "nothing")}"); x.value = keep; continue; }
                p.pointerCurrentRaycast = p.pointerPressRaycast = hit; p.pointerPress = p.pointerDrag = got; p.eligibleForClick = true;
                ExecuteEvents.Execute(got, p, ExecuteEvents.initializePotentialDrag); ExecuteEvents.Execute(got, p, ExecuteEvents.pointerDownHandler);
                float v1 = (x.value - x.minValue) / span;
                p.position = On(area, 0.25f); p.dragging = true;
                ExecuteEvents.Execute(got, p, ExecuteEvents.dragHandler); ExecuteEvents.Execute(got, p, ExecuteEvents.pointerUpHandler);
                float v2 = (x.value - x.minValue) / span;
                bool fine = Mathf.Abs(v1 - 0.7f) < 0.02f && Mathf.Abs(v2 - 0.25f) < 0.02f; ok &= fine;
                // the key or the stick held: how many repeats from one end to the other; then down leaves the row
                x.value = x.minValue; int n = 0;
                while (x.value < x.maxValue && n < 200) { ExecuteEvents.Execute(x.gameObject, new AxisEventData(es) { moveDir = MoveDirection.Right, moveVector = Vector2.right }, ExecuteEvents.moveHandler); n++; }
                es.SetSelectedGameObject(x.gameObject);
                float before = x.value; ExecuteEvents.Execute(x.gameObject, new AxisEventData(es) { moveDir = MoveDirection.Down, moveVector = Vector2.down }, ExecuteEvents.moveHandler);
                var next = es.currentSelectedGameObject; bool left = next != null && next != x.gameObject && x.value == before; ok &= left && n < 60;
                said.Add($"{x.name}: press at 70 % > {v1 * 100f:0} %, dragged to 25 % > {v2 * 100f:0} %, held key end to end in {n} repeats, down goes to {(next != null ? next.name : "nothing")}, {High((RectTransform)x.transform) / c.pixelHeight * 100f:0.0} % of the screen high");
                x.value = keep;
            }
            var spray = Object.FindObjectsByType<Button>(FindObjectsSortMode.None).FirstOrDefault(b => b.name == "Btn_SPRAY");
            var on = spray != null ? At(On((RectTransform)spray.transform, 0.5f), out _).gameObject : null;
            bool live = spray != null && spray.IsInteractable() && on != null && ExecuteEvents.GetEventHandler<IPointerClickHandler>(on) == spray.gameObject; ok &= live;
            Line($"  hands {where}: {string.Join("; ", said)}; SPRAY IT takes a press {live}: {(ok ? "OK" : "FAILED")}");
        }

        /// <summary>A pointer drags one slider and a pad steps another on the live page: the car follows, with one material.</summary>
        static void Drag(LifeHomeScreen screen, string where)
        {
            var sl = screen.GetComponentsInChildren<PaintSlider>(true);
            if (sl.Length == 0) sl = Object.FindObjectsByType<PaintSlider>(FindObjectsSortMode.None);
            sl = sl.OrderByDescending(x => x.transform.position.y).ToArray();
            var v = Object.FindFirstObjectByType<CarViewer>();
            if (sl.Length != 3 || v == null) { Line($"  drag {where}: {sl.Length} sliders, viewer {v != null}: FAILED"); return; }
            Material M() => v.BodyRenderer.sharedMaterial;
            var m0 = M(); var c0 = m0.GetVector("_PSXTint");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i <= 100; i++) sl[0].value = 200f + i * 0.5f;
            double ms = sw.Elapsed.TotalMilliseconds / 101.0;
            var c1 = M().GetVector("_PSXTint");
            float s0 = sl[1].value;
            var es = EventSystem.current != null ? EventSystem.current : new GameObject("PM_ES").AddComponent<EventSystem>();
            sl[1].OnMove(new AxisEventData(es) { moveDir = MoveDirection.Right, moveVector = Vector2.right });
            float s1 = sl[1].value;
            sl[1].OnMove(new AxisEventData(es) { moveDir = MoveDirection.Left, moveVector = Vector2.left });
            bool ok = M() == m0 && c0 != c1 && s1 == s0 + 1f && sl[1].value == s0;
            sl[0].value = 268f;
            Line($"  drag {where}: 101 steps of the hue, {ms:0.00} ms a step, the same material {M() == m0}, the car's colour followed {c0 != c1}, a pad's right / left {s0} > {s1} > {sl[1].value}: {(ok ? "OK" : "FAILED")}");
        }
    }
}
