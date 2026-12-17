using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// FOLIAGE LOOK's pictures and numbers (foliage-look-1217), EDIT MODE, silent: FarForestShots' stage, car and chase
    /// pose, the LAB row OLD and NEW.
    ///   -executeMethod PSXRacing.EditorTools.FoliageLookShots.Run
    ///   FL_OUT     folder
    ///   FL_SCAN    "Venue:from:to:step:dress;..." a 480-line jpg per station (NEW), to find a slide's place
    ///   FL_SHOTS   "name:Venue:metre:dress:phase:hour:sky:modes;..."  phase = the fall's 0..1, sky clear|partly|overcast, modes old+new
    ///   FL_YAW     (per shot, ninth field) degrees the view is turned
    ///   FL_MEASURE names of shots whose species table is written (luma and saturation per leaf material and level)
    ///   FL_H       frame height
    /// </summary>
    public static class FoliageLookShots
    {
        static readonly CultureInfo Ci = CultureInfo.InvariantCulture;
        static string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
        static float F(string s) => float.Parse(s, Ci);
        static StringBuilder log => FarForestShots.log;
        static string outDir;

        public static void Run()
        {
            outDir = FarForestShots.outDir = Env("FL_OUT", "Screenshots/foliage");
            Directory.CreateDirectory(outDir);
            FarForestShots.H = int.Parse(Env("FL_H", "1440"), Ci);
            FarForestShots.Aspect = 3840f / 2096f;
            log.Clear();
            bool was = FoliageLook.On;
            SkyModePrefs.ToolSky = 1;
            try
            {
                foreach (var spec in Env("FL_SCAN", "").Split(';')) if (spec.Trim().Length > 0) Scan(spec.Trim().Split(':'));
                Shots(Env("FL_SHOTS", ""));
                // FL_WATCH = minutes: more shots without a new editor. cmd.txt in FL_OUT: "ENV=value" lines (FL_SHOTS the
                // list, FL_V_* variants, FL_PRE a file name prefix), "shader" = re-import PSX/Lit first, "quit" = end
                var until = System.DateTime.Now.AddMinutes(F(Env("FL_WATCH", "0")));
                string cmd = Path.Combine(outDir, "cmd.txt");
                while (System.DateTime.Now < until)
                {
                    if (!File.Exists(cmd)) { System.Threading.Thread.Sleep(500); continue; }
                    System.Threading.Thread.Sleep(200);
                    var lines = File.ReadAllLines(cmd); File.Delete(cmd);
                    bool quit = false;
                    System.Environment.SetEnvironmentVariable("FL_SHOTS", "");
                    foreach (var l in lines)
                    {
                        if (l.Trim() == "quit") { quit = true; break; }
                        if (l.Trim() == "shader") { UnityEditor.AssetDatabase.ImportAsset("Assets/PSXRacing/Shaders/PSXLit.shader", UnityEditor.ImportAssetOptions.ForceUpdate); continue; }
                        int eq = l.IndexOf('='); if (eq > 0) System.Environment.SetEnvironmentVariable(l.Substring(0, eq).Trim(), l.Substring(eq + 1).Trim());
                    }
                    if (quit) break;
                    Shots(Env("FL_SHOTS", ""));
                    File.WriteAllText(Path.Combine(outDir, "done.txt"), System.DateTime.Now.ToString("HH:mm:ss"));
                }
            }
            catch (System.Exception e) { log.AppendLine("THREW " + e); }
            finally
            {
                FoliageLook.On = was; Seasons.Forced = null; SkyModePrefs.ToolSky = -1;
                File.WriteAllText(Path.Combine(outDir, "log.txt"), log.ToString());
            }
        }

        static string open; static FarForestShots.Scene scene;
        static void Shots(string list)
        {
            foreach (var spec in list.Split(';'))
            {
                var p = spec.Trim().Split(':');
                if (p.Length < 8) continue;
                if (p[1] != open) { scene = FarForestShots.Open(p[1]); open = p[1]; if (scene != null) Ready(scene); }
                if (scene == null) continue;
                Shot(scene, p);
                File.WriteAllText(Path.Combine(outDir, "log.txt"), log.ToString());
            }
        }

        static void Cond(FarForestShots.Scene s, string dress, float phase, string hour, string sky, Vector3 eye)
        {
            FarForestShots.Condition(s, dress, hour, eye);
            if (sky != "clear")
            {
                var w = Seasons.Now;
                w.sky = sky == "overcast" ? SkyKind.Overcast : SkyKind.PartlyCloudy;
                Seasons.Forced = w;
                int h = 0;
                for (int i = 0; i < TimeOfDay.Count; i++) if (TimeOfDay.At(i).name.ToLower() == hour) h = i;
                TimeOfDay.Apply(h, s.sun);
                s.globals.Apply();
                DynamicSky.PrimeClouds(eye);
            }
            Shader.SetGlobalVector("_PSXFallPhase", new Vector4(dress == "fall" ? 1f : 0f, phase, 0f, 0f));
        }

        /// <summary>The rivals off the grid, and where the poplars stand beside the road (slides 9 and 10 are of them).</summary>
        static void Ready(FarForestShots.Scene s)
        {
            foreach (var c in Object.FindObjectsByType<CarController>(FindObjectsInactive.Exclude)) if (c.gameObject != s.player) c.gameObject.SetActive(false);
            if (s.forest == null || Env("FL_POPLARS", "0") != "1") return;
            var sb = new StringBuilder("  poplars by the road (metre, side, off):");
            for (int i = 0; i < s.forest.inst.Length; i++)
            {
                var v = s.forest.variants[(int)s.forest.instScaleVar[i].y];
                if (v == null || v.lods == null || v.lods[0] == null || !v.lods[0].name.ToLower().Contains("poplar")) continue;
                var q = s.forest.transform.TransformPoint(s.forest.inst[i]);
                float best = 1e9f; int at = 0;
                for (int k = 0; k < s.path.Count; k++) { var d = s.path.GetPoint(k) - q; d.y = 0f; if (d.sqrMagnitude < best) { best = d.sqrMagnitude; at = k; } }
                best = Mathf.Sqrt(best);
                if (best > 16f) continue;
                var tg = s.path.GetTangent(at); float side = Vector3.Dot(Vector3.Cross(Vector3.up, tg), q - s.path.GetPoint(at));
                sb.Append($" {at * s.path.spacing:0}{(side > 0 ? "R" : "L")}{best:0}");
            }
            log.AppendLine(sb.ToString());
        }

        static void Scan(string[] p)
        {
            var s = FarForestShots.Open(p[0]);
            if (s == null) return;
            int h0 = FarForestShots.H; FarForestShots.H = 360;
            FoliageLook.On = true;
            bool first = true;
            for (float m = F(p[1]); m <= F(p[2]); m += F(p[3]))
            {
                FarForestShots.Pose(s, m, out var eye, out var rot, out var fov, out var shift);
                if (first) { Cond(s, p[4], 0.25f, "noon", "clear", eye); first = false; }
                var t = FarForestShots.Render(s, eye, rot, fov, shift);
                File.WriteAllBytes(Path.Combine(outDir, $"scan_{p[0]}_{m:00000}.jpg"), t.EncodeToJPG(80));
                Object.DestroyImmediate(t);
            }
            FarForestShots.H = h0;
        }

        static void Shot(FarForestShots.Scene s, string[] p)
        {
            FarForestShots.Pose(s, F(p[2]), out var eye, out var rot, out var fov, out var shift);
            if (p.Length > 8 && p[8].Length > 0) rot = Quaternion.Euler(0f, F(p[8]), 0f) * rot;
            bool measure = System.Array.IndexOf(Env("FL_MEASURE", "").Split(','), p[0]) >= 0;
            var table = new SortedDictionary<string, Dictionary<string, float[]>>();
            foreach (var mode in p[7].Split('+'))
            {
                FoliageLook.On = mode != "old";
                // a variant: FL_V_<mode> = "Light=x,y,z,w|Tune=x,y,z,w|Needle=...|Green=..." (Green: this dress's)
                var keep = (FoliageLook.Light, FoliageLook.Tune, FoliageLook.Needle, FoliageLook.Shade, FoliageLook.Card, FoliageLook.Wrap);
                int di = p[3] == "summer" ? 2 : p[3] == "spring" ? 1 : p[3] == "fall" ? 3 : 0;
                var keepG = FoliageLook.Greens[di];
                foreach (var kv in Env("FL_V_" + mode, "").Split('|'))
                {
                    var e = kv.Split('='); if (e.Length != 2) continue;
                    var q = e[1].Split(','); var v = new Vector4(F(q[0]), F(q[1]), F(q[2]), F(q[3]));
                    if (e[0] == "Light") FoliageLook.Light = v; else if (e[0] == "Tune") FoliageLook.Tune = v; else if (e[0] == "Needle") FoliageLook.Needle = v; else if (e[0] == "Green") FoliageLook.Greens[di] = v; else if (e[0] == "Shade") FoliageLook.Shade = v; else if (e[0] == "Card") FoliageLook.Card = v.x; else if (e[0] == "Wrap") FoliageLook.Wrap = v.x;
                }
                Cond(s, p[3], F(p[4]), p[5], p[6], eye);
                var t = FarForestShots.Render(s, eye, rot, fov, shift);
                File.WriteAllBytes(Path.Combine(outDir, Env("FL_PRE", "") + $"{p[0]}_{mode}.png"), t.EncodeToPNG());
                if (measure) Measure(s, eye, rot, fov, shift, t, mode, table);
                Object.DestroyImmediate(t);
                (FoliageLook.Light, FoliageLook.Tune, FoliageLook.Needle, FoliageLook.Shade, FoliageLook.Card, FoliageLook.Wrap) = keep; FoliageLook.Greens[di] = keepG;
            }
            // FL_PERF = names of shots timed: the same pose drawn OLD, NEW and NEW without the far crowns in turn, the
            // buffer read back each time (the GPU has finished), medians of 24
            if (System.Array.IndexOf(Env("FL_PERF", "").Split(','), p[0]) >= 0)
            {
                var ms = new[] { new List<double>(), new List<double>(), new List<double>() };
                var shells = new List<MeshRenderer>();
                for (int k = 0; k < 25; k++)
                    for (int w = 0; w < 3; w++)
                    {
                        FoliageLook.On = w > 0;
                        Cond(s, p[3], F(p[4]), p[5], p[6], eye);
                        if (shells.Count == 0 && w > 0) foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include)) if (r.name.EndsWith("_FarCrowns")) shells.Add(r);
                        foreach (var r in shells) if (r != null) r.enabled = w == 1;
                        var sw = System.Diagnostics.Stopwatch.StartNew();
                        Object.DestroyImmediate(FarForestShots.Render(s, eye, rot, fov, shift));
                        if (k > 0) ms[w].Add(sw.Elapsed.TotalMilliseconds);
                    }
                foreach (var l in ms) l.Sort();
                log.AppendLine(string.Format(Ci, "  time of a whole {0}-line frame, read back (ms, median): OLD {1:0.0}, NEW {2:0.0}, NEW without the far crowns {3:0.0}", FarForestShots.H, ms[0][12], ms[1][12], ms[2][12]));
            }
            log.AppendLine($"shot {p[0]}: {p[1]} {p[2]} m, {p[3]} phase {p[4]}, {p[5]}, {p[6]}; far crowns {FarCrowns.Last}");
            if (measure)
            {
                log.AppendLine("  leaf material @ level (near < 140 m, mid < 240, far card): per look luma mean / its sunlit quarter's floor (p75) / saturation");
                foreach (var kv in table)
                {
                    var l = new StringBuilder("  " + kv.Key.PadRight(62)); float n = 0f;
                    foreach (var mode in p[7].Split('+'))
                        if (kv.Value.TryGetValue(mode, out var e))
                        {
                            float c = 0f; int q = 0; for (; q < 255; q++) { c += e[3 + q]; if (c >= e[2] * 0.75f) break; }
                            l.Append(string.Format(Ci, " {0} {1:0}/{2}/{3:0.00}", mode, e[0] / e[2], q, e[1] / e[2])); n = Mathf.Max(n, e[2]);
                        }
                    if (n > 600f) log.AppendLine(l + "  px " + n);
                }
            }
        }

        /// <summary>The frame's leaf pixels by species and level: the id pass (PSX/Lit _PSXIdMask 4) with every forest
        /// draw copy numbered.</summary>
        static void Measure(FarForestShots.Scene s, Vector3 eye, Quaternion rot, float fov, float shift, Texture2D shown, string mode, SortedDictionary<string, Dictionary<string, float[]>> table)
        {
            var names = new List<string>();
            var dict = typeof(MeshForest).GetField("faded", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(s.forest) as System.Collections.IDictionary;
            if (dict == null) { log.AppendLine("no faded copies"); return; }
            var all = new List<Material>();
            foreach (Material c in dict.Values) if (c != null) all.Add(c);
            // (and the depth pre-pass's twins of them, which are what is drawn)
            foreach (var c in Resources.FindObjectsOfTypeAll<Material>()) if (c != null && c.HasProperty("_LeafVivid") && c.name.Contains("_fade") && !all.Contains(c)) all.Add(c);
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude)) foreach (var m in r.sharedMaterials) if (m != null && m.HasProperty("_Horizon") && m.GetFloat("_Horizon") > 0.5f && !all.Contains(m)) all.Add(m);
            // one pass a species (the leaves' edges are blended: an id in the colour itself would be read wrong): its near
            // levels red, its third level green, its far card blue; a pixel counts where it is nothing else
            var of = new List<string>(); var lv = new List<int>();
            foreach (var c in all)
            {
                string n = null; int l = 0;
                if (c.GetFloat("_Horizon") > 0.5f) { n = "FAR MOUNTAIN"; l = 2; }
                else if (c.GetVector("_LeafVivid").z > 0.5f)
                {
                    n = System.Text.RegularExpressions.Regex.Replace(c.name, "_fade.*", "").Replace("TM_stage_", "").Replace("TM_stageconifer_", "").Replace("NM_", "").Replace("beech_leaves_", "");
                    l = c.GetVector("_PSXCrownCard").z > 0.5f ? 2 : c.GetVector("_PSXLodFade").x >= 120f ? 1 : 0;
                    if (l == 2) { int at = n.IndexOf("_LOD0_"); if (at > 0) n = n.Substring(at + 6); }
                }
                of.Add(n); lv.Add(l);
                if (n != null && !names.Contains(n)) names.Add(n);
            }
            var px = shown.GetPixels32();
            string[] ln = { "near", "mid", "far" };
            Shader.SetGlobalFloat("_PSXIdMask", 4f);
            FarForestShots.RawRender = true;
            foreach (var n in names)
            {
                for (int k = 0; k < all.Count; k++) all[k].SetVector("_PSXIdCol", of[k] == n ? new Vector4(lv[k] == 0 ? 1 : 0, lv[k] == 1 ? 1 : 0, lv[k] == 2 ? 1 : 0, 1f) : Vector4.zero);
                var id = FarForestShots.Render(s, eye, rot, fov, shift);
                var a = id.GetPixels32();
                for (int i = 0; i < a.Length; i++)
                {
                    int l = a[i].r > 215 ? 0 : a[i].g > 215 ? 1 : a[i].b > 215 ? 2 : -1;
                    if (l < 0 || a[i].r + a[i].g + a[i].b > 330) continue;
                    string key = n + " @ " + ln[l];
                    if (!table.TryGetValue(key, out var per)) table[key] = per = new Dictionary<string, float[]>();
                    if (!per.TryGetValue(mode, out var e)) per[mode] = e = new float[259];   // sum, saturation, count, the histogram
                    var c = px[i];
                    float mx = Mathf.Max(c.r, Mathf.Max(c.g, c.b)), mn = Mathf.Min(c.r, Mathf.Min(c.g, c.b));
                    float lu = 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;
                    e[0] += lu; e[1] += mx > 0 ? (mx - mn) / mx : 0f; e[2] += 1f; e[3 + Mathf.Clamp((int)lu, 0, 255)] += 1f;
                }
                Object.DestroyImmediate(id);
            }
            FarForestShots.RawRender = false;
            Shader.SetGlobalFloat("_PSXIdMask", 0f);
        }
    }
}
