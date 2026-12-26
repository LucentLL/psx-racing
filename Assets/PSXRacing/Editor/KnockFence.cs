using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (knock-1226) THE WOOD FENCES, MEASURED: for every fence span of a built stage the ground across the road there, read off the
    /// scene's own colliders from the tarmac's edge to 20 m out, and the barrier rule (RoadsideRules.WorstCriticalFall: more than
    /// 1.5 m down, steeper than 1:3, within 5 m) asked of it - would a place be left open at a drop without them?
    ///   -executeMethod PSXRacing.EditorTools.KnockFence.Measure   (KNOCK_OUT = folder, KNOCK_CSV = folder of PSXRacing_roadside_*.csv,
    ///   KNOCK_STAGES = names)
    /// </summary>
    public static class KnockFence
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static void CountClasses()
        {
            int all = 0, with = 0;
            foreach (var g in AssetDatabase.FindAssets("t:MonoScript", new[] { "Assets/PSXRacing/Scripts" }))
            {
                all++;
                var m = AssetDatabase.LoadAssetAtPath<MonoScript>(AssetDatabase.GUIDToAssetPath(g));
                if (m != null && m.GetClass() != null) with++;
            }
            Debug.Log($"[KNOCK] scripts {all}, with a class {with}");
            if (with == 0) AssetDatabase.ImportAsset("Assets/PSXRacing/Scripts", ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
        }

        public static void Measure()
        {
            CountClasses();
            string outDir = System.Environment.GetEnvironmentVariable("KNOCK_OUT") ?? "C:/Users/mcgee/PSXWork/knock145";
            string csvDir = System.Environment.GetEnvironmentVariable("KNOCK_CSV") ?? "C:/Users/mcgee/PSXLab";
            string stages = System.Environment.GetEnvironmentVariable("KNOCK_STAGES") ?? "BlowingRock,BeechGap,GillespieGap,LakeLure,LittleSwitzerland,BlueRidge,SwissNC226A,MtMitchell,ChimneyRock";
            var sum = new StringBuilder();
            foreach (var s in stages.Split(','))
            {
                try { sum.Append(One(s, outDir, csvDir)).Append('\n'); }
                catch (System.Exception e) { sum.Append(s).Append(": ").Append(e).Append('\n'); }
                File.WriteAllText(outDir + "/fence_drop_summary.txt", sum.ToString());
            }
            Debug.Log("[KNOCK] fences\n" + sum);
        }

        static string One(string stage, string outDir, string csvDir)
        {
            EditorSceneManager.OpenScene("Assets/PSXRacing/Scenes/" + stage + ".unity", OpenSceneMode.Single);
            Physics.SyncTransforms();
            var pts = new List<Vector3>(); var kind = new[] { new List<string>(), new List<string>() };
            var lines = File.ReadAllLines(csvDir + "/PSXRacing_roadside_" + stage + ".csv");
            for (int i = 1; i < lines.Length; i++)
            {
                var c = lines[i].Split(',');
                pts.Add(new Vector3(float.Parse(c[2], Inv), float.Parse(c[3], Inv), float.Parse(c[4], Inv))); kind[0].Add(c[5]); kind[1].Add(c[8]);
            }
            int spans = 0, missing = 0, crit5 = 0, crit15 = 0, steep = 0, noGround = 0;
            var names = new Dictionary<string, int>();
            var rows = new StringBuilder("stage,m,side,kind,x,y,z,lat,halfW,critFall5,critFall15,below5,below10,below20\n");
            float worst10 = 0f; string worstAt = "-";
            foreach (var f in Object.FindObjectsByType<MeshForest>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (f.variants == null || f.inst == null) continue;
                foreach (var v in f.variants) if (v == null || v.lods == null || v.lods.Length == 0 || v.lods[0] == null) missing++;
                for (int i = 0; i < f.inst.Length; i++)
                {
                    if (!MeshForest.IsFence(f.variants[(int)f.instScaleVar[i].y])) continue;
                    spans++;
                    Vector3 w = f.transform.TransformPoint(f.inst[i]);
                    int st = 0; float bd = float.MaxValue;
                    for (int k = 0; k < pts.Count; k++) { float d = (pts[k].x - w.x) * (pts[k].x - w.x) + (pts[k].z - w.z) * (pts[k].z - w.z); if (d < bd) { bd = d; st = k; } }
                    Vector3 fw = pts[Mathf.Min(st + 1, pts.Count - 1)] - pts[Mathf.Max(st - 1, 0)]; fw.y = 0f; fw.Normalize();
                    Vector3 rt = new Vector3(fw.z, 0f, -fw.x);
                    float lat = Vector3.Dot(w - pts[st], rt), side = Mathf.Sign(lat); lat = Mathf.Abs(lat);
                    // the foot of the span's own line on the road, then outward
                    Vector3 foot = pts[st] + fw * Vector3.Dot(w - pts[st], fw); Vector3 o = rt * side;
                    const float P = 0.5f; int N = Mathf.CeilToInt((lat + 20f) / P) + 1;
                    var y = new float[N]; float half = 0f;
                    for (int k = 0; k < N; k++)
                    {
                        y[k] = Ground(foot + o * (k * P), pts[st].y, out bool road, names);
                        if (road) half = k * P;
                    }
                    int e0 = Mathf.RoundToInt(half / P), at = Mathf.RoundToInt(lat / P);
                    float c5 = RoadsideRules.WorstCriticalFall(y, e0, Mathf.Min(N - 1, e0 + Mathf.RoundToInt((1.2f + RoadsideRules.WarrantReachM) / P)), P, 0f, out _);
                    float c15 = RoadsideRules.WorstCriticalFall(y, e0, Mathf.Min(N - 1, e0 + Mathf.RoundToInt(15f / P)), P, 0f, out _);
                    float edge = y[e0];
                    float Below(float m) { float b = 0f; for (int k = e0; k <= Mathf.Min(N - 1, e0 + Mathf.RoundToInt(m / P)); k++) if (!float.IsNaN(y[k])) b = Mathf.Max(b, edge - y[k]); return b; }
                    if (float.IsNaN(y[at])) noGround++;
                    float b10 = Below(10f), b20 = Below(20f);
                    if (c5 > 0f) crit5++; if (c15 > 0f) crit15++; if (b20 > 3f) steep++;
                    if (b10 > worst10) { worst10 = b10; worstAt = $"{st * 4} m {(side < 0 ? "L" : "R")}"; }
                    rows.Append(string.Format(Inv, "{0},{1},{2},{3},{4:0.0},{5:0.0},{6:0.0},{7:0.0},{8:0.0},{9:0.00},{10:0.00},{11:0.00},{12:0.00},{13:0.00}\n",
                        stage, st * 4, side < 0 ? "L" : "R", kind[side < 0 ? 0 : 1][st], w.x, w.y, w.z, lat, half, c5, c15, Below(5f), b10, b20));
                }
            }
            File.WriteAllText(outDir + "/fence_drop_" + stage + ".csv", rows.ToString());
            var nm = new List<KeyValuePair<string, int>>(names); nm.Sort((a, b) => b.Value.CompareTo(a.Value));
            var ns = new StringBuilder(); for (int i = 0; i < nm.Count && i < 7; i++) ns.Append(nm[i].Key).Append(' ').Append(nm[i].Value).Append("; ");
            if (noGround > spans / 20) return $"{stage}: VOID, no ground found under {noGround} of {spans} spans (the scene's collider meshes are not in this project)";
            return $"{stage}: {spans} spans; rail rule met within 5 m of the shoulder {crit5}; within 15 m {crit15}; land more than 3 m down within 20 m {steep}; most below the road edge within 10 m {worst10:0.0} m at {worstAt}; no ground under {noGround}; variants without a mesh {missing}; ground read off {ns}";
        }

        static readonly RaycastHit[] hits = new RaycastHit[64];
        /// <summary>The ground there: the highest upward face of a mesh or terrain collider that is road or land.</summary>
        static float Ground(Vector3 at, float roadY, out bool road, Dictionary<string, int> names)
        {
            road = false;
            int n = Physics.RaycastNonAlloc(new Vector3(at.x, roadY + 40f, at.z), Vector3.down, hits, 160f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.NaN; RaycastHit bh = default;
            for (int i = 0; i < n; i++)
            {
                var c = hits[i].collider;
                if (!(c is MeshCollider || c is TerrainCollider) || hits[i].normal.y < 0.1f) continue;
                string nm = c.name;
                if (nm.Contains("Wall") || nm.Contains("Rail") || nm.Contains("Tree") || nm.Contains("Barrier") || nm.Contains("Build") || nm.Contains("Roof")) continue;
                if (hits[i].point.y > roadY + 12f && c.gameObject.layer != 8) { }
                if (float.IsNaN(best) || hits[i].point.y > best) { best = hits[i].point.y; bh = hits[i]; }
            }
            if (float.IsNaN(best)) return best;
            road = bh.collider.gameObject.layer == 8;
            string key = bh.collider.name + " (layer " + bh.collider.gameObject.layer + ")";
            names[key] = names.TryGetValue(key, out int q) ? q + 1 : 1;
            return best;
        }

        /// <summary>
        /// The same place with the fences and without them, from the hood (a card; PSX_HD=1). KNOCK_SHOTS = "name:stage:metre:way:right:dress:hour;..."
        /// way +1 the stage's own direction, -1 reversed; right = metres right of the middle, in the way driven. -> KNOCK_OUT\fence_(name)_(before|after).png
        /// </summary>
        public static void Shots()
        {
            string outDir = FarForestShots.outDir = System.Environment.GetEnvironmentVariable("KNOCK_OUT"); Directory.CreateDirectory(outDir);
            FarForestShots.H = 900; FarForestShots.Aspect = 1766f / 900f; FarForestShots.log.Clear(); SkyModePrefs.ToolSky = 1;
            bool was = MeshForest.FencesGone; string open = null; FarForestShots.Scene s = null;
            try
            {
                foreach (var spec in (System.Environment.GetEnvironmentVariable("KNOCK_SHOTS") ?? "").Split(';'))
                {
                    var a = spec.Trim().Split(':'); if (a.Length < 7) continue;
                    if (a[1] != open)
                    {
                        s = FarForestShots.Open(a[1]); open = a[1];
                        if (s != null) foreach (var c in Object.FindObjectsByType<CarController>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) c.gameObject.SetActive(false);
                    }
                    if (s == null || s.forest == null) continue;
                    float m = float.Parse(a[2], Inv), way = float.Parse(a[3], Inv), right = float.Parse(a[4], Inv);
                    int k = Mathf.Clamp(Mathf.RoundToInt(m / s.path.spacing), 2, s.path.Count - 3);
                    Vector3 fw = s.path.GetTangent(k) * way; fw.y = 0f; fw.Normalize();
                    Vector3 at = s.path.GetPoint(k) + Vector3.Cross(Vector3.up, fw) * right;
                    if (Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out var h, 9f, 1 << 8)) at = h.point;
                    // the slope of the road ahead
                    Vector3 on = s.path.GetPoint(Mathf.Clamp(k + (int)way * 3, 0, s.path.Count - 1)) - s.path.GetPoint(k); 
                    var rot = Quaternion.LookRotation(on.normalized) * Quaternion.Euler(2f, 0f, 0f); Vector3 eye = at + Vector3.up * 1.18f + fw * 0.4f;
                    float fov = ChaseCamera.HoldWide(58f, FarForestShots.Aspect);
                    for (int gone = 0; gone < 2; gone++)
                    {
                        MeshForest.FencesGone = gone == 1; 
                        FarForestShots.Condition(s, a[5], a[6], eye);
                        s.cam.transform.SetPositionAndRotation(eye, rot); s.forest.DrawNow(s.cam); s.forest.ApplyFences();
                        var t = FarForestShots.Render(s, eye, rot, fov, 0f);
                        if (t == null) continue;
                        File.WriteAllBytes(Path.Combine(outDir, "fence_" + a[0] + (gone == 1 ? "_after" : "_before") + ".png"), t.EncodeToPNG());
                        Object.DestroyImmediate(t);
                    }
                    Debug.Log("[KNOCK] shot " + a[0]);
                }
            }
            finally { MeshForest.FencesGone = was; Seasons.Forced = null; SkyModePrefs.ToolSky = -1; File.WriteAllText(outDir + "/shots_log.txt", FarForestShots.log.ToString()); }
        }
    }
}
