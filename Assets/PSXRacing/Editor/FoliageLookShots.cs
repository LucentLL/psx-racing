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
                string open = null; FarForestShots.Scene s = null;
                foreach (var spec in Env("FL_SHOTS", "").Split(';'))
                {
                    var p = spec.Trim().Split(':');
                    if (p.Length < 8) continue;
                    if (p[1] != open) { s = FarForestShots.Open(p[1]); open = p[1]; }
                    if (s == null) continue;
                    Shot(s, p);
                    File.WriteAllText(Path.Combine(outDir, "log.txt"), log.ToString());
                }
            }
            catch (System.Exception e) { log.AppendLine("THREW " + e); }
            finally
            {
                FoliageLook.On = was; Seasons.Forced = null; SkyModePrefs.ToolSky = -1;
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
            var table = new SortedDictionary<string, float[]>();
            foreach (var mode in p[7].Split('+'))
            {
                FoliageLook.On = mode != "old";
                if (mode != "old") foreach (var name in new[] { "Tune", "Needle" }) { }
                Cond(s, p[3], F(p[4]), p[5], p[6], eye);
                var t = FarForestShots.Render(s, eye, rot, fov, shift);
                File.WriteAllBytes(Path.Combine(outDir, $"{p[0]}_{mode}.png"), t.EncodeToPNG());
                if (measure) Measure(s, eye, rot, fov, shift, t, mode, table);
                Object.DestroyImmediate(t);
            }
            log.AppendLine($"shot {p[0]}: {p[1]} {p[2]} m, {p[3]} phase {p[4]}, {p[5]}, {p[6]}; far crowns {FarCrowns.Last}");
            if (measure)
            {
                log.AppendLine("  leaf material @ level (near < 140 m, mid < 240, card)   OLD luma sat px | NEW luma sat px");
                foreach (var kv in table) log.AppendLine(string.Format(Ci, "  {0,-52} {1,6:0.0} {2,5:0.00} {3,7:0} | {4,6:0.0} {5,5:0.00} {6,7:0}", kv.Key,
                    kv.Value[0] / Mathf.Max(kv.Value[2], 1), kv.Value[1] / Mathf.Max(kv.Value[2], 1), kv.Value[2], kv.Value[3] / Mathf.Max(kv.Value[5], 1), kv.Value[4] / Mathf.Max(kv.Value[5], 1), kv.Value[5]));
            }
        }

        /// <summary>The frame's leaf pixels by species and level: the id pass (PSX/Lit _PSXIdMask 4) with every forest
        /// draw copy numbered.</summary>
        static void Measure(FarForestShots.Scene s, Vector3 eye, Quaternion rot, float fov, float shift, Texture2D shown, string mode, SortedDictionary<string, float[]> table)
        {
            var names = new List<string>();
            var dict = typeof(MeshForest).GetField("faded", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(s.forest) as System.Collections.IDictionary;
            if (dict == null) { log.AppendLine("no faded copies"); return; }
            var all = new List<Material>();
            foreach (Material c in dict.Values) if (c != null) all.Add(c);
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude)) foreach (var m in r.sharedMaterials) if (m != null && m.HasProperty("_Horizon") && m.GetFloat("_Horizon") > 0.5f && !all.Contains(m)) all.Add(m);
            foreach (var c in all)
            {
                string n; float lv;
                if (c.GetFloat("_Horizon") > 0.5f) { n = "FAR MOUNTAIN"; lv = 4f; }
                else
                {
                    if (c.GetVector("_LeafVivid").z < 0.5f) { c.SetColor("_PSXIdCol", Color.black); continue; }
                    n = c.name.Replace("_fade", "").Replace("TM_stage_", "").Replace("NM_", "");
                    lv = c.GetVector("_PSXCrownCard").z > 0.5f ? 3f : c.GetVector("_PSXLodFade").x >= 120f ? 2f : 1f;
                }
                int k = names.IndexOf(n); if (k < 0) { k = names.Count; names.Add(n); }
                c.SetColor("_PSXIdCol", new Color(Mathf.LinearToGammaSpace((k % 16 + 1) / 20f), Mathf.LinearToGammaSpace((k / 16 + 1) / 20f), Mathf.LinearToGammaSpace(lv / 8f), 1f));
            }
            Shader.SetGlobalFloat("_PSXIdMask", 4f);
            FarForestShots.RawRender = true;
            var id = FarForestShots.Render(s, eye, rot, fov, shift);
            FarForestShots.RawRender = false;
            Shader.SetGlobalFloat("_PSXIdMask", 0f);
            var a = id.GetPixels(); var b = shown.GetPixels32(); int w = id.width;
            int o = mode == "old" ? 0 : 3;
            for (int i = w + 1; i < a.Length - w - 1; i++)
            {
                if (a[i] != a[i - 1] || a[i] != a[i + 1]) continue;
                var q = a[i].linear;
                int kx = Mathf.RoundToInt(q.r * 20f) - 1, ky = Mathf.RoundToInt(q.g * 20f) - 1, lv = Mathf.RoundToInt(q.b * 8f);
                int k = ky * 16 + kx;
                if (kx < 0 || ky < 0 || kx > 15 || k >= names.Count || lv < 1 || lv > 4) continue;
                string key = names[k] + " @ " + (lv == 1 ? "near" : lv == 2 ? "mid" : lv == 3 ? "card" : "land");
                if (!table.TryGetValue(key, out var e)) table[key] = e = new float[6];
                var c = b[i];
                float mx = Mathf.Max(c.r, Mathf.Max(c.g, c.b)), mn = Mathf.Min(c.r, Mathf.Min(c.g, c.b));
                e[o] += 0.299f * c.r + 0.587f * c.g + 0.114f * c.b; e[o + 1] += mx > 0 ? (mx - mn) / mx : 0f; e[o + 2] += 1f;
            }
            Object.DestroyImmediate(id);
        }
    }
}
