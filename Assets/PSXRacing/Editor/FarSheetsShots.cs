using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// FAR-1219's pictures, EDIT MODE, silent (the owner's 12-19 slides 1 and 4).
    ///   -executeMethod PSXRacing.EditorTools.FarSheetsShots.Run
    ///   FS_OUT    folder
    ///   FS_SHOTS  "name:Venue:eye:look:fov:dress:hour;..." eye/look "x,y,z", or eye "m=metre" (the chase pose; look = yaw
    ///             degrees). Each OLD (FarCrowns folded by the vertex) and NEW (folded whole), with the count of shell
    ///             triangles the OLD rule pulls to the mesh's origin from that eye.
    ///   FS_TREES  "Venue:metre:fbx,fbx" the Meadow poplars as the city kit merges them, OLD (limbs in the trunk's slot) and
    ///             NEW (their own), stood beside the road, from a walker's eye
    ///   FS_KIT    1 = build the whole city tree kit (PSX_PC_CONTENT=1) and log its self-check
    /// </summary>
    public static class FarSheetsShots
    {
        static readonly CultureInfo Ci = CultureInfo.InvariantCulture;
        static string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
        static float F(string s) => float.Parse(s, Ci);
        static Vector3 V(string s) { var p = s.Split(','); return new Vector3(F(p[0]), F(p[1]), F(p[2])); }
        static StringBuilder log => FarForestShots.log;
        static string outDir;

        public static void Run()
        {
            outDir = FarForestShots.outDir = Env("FS_OUT", "Screenshots/farsheets");
            Directory.CreateDirectory(outDir);
            FarForestShots.H = int.Parse(Env("FS_H", "1375"), Ci);
            FarForestShots.Aspect = 2560f / 1375f;
            log.Clear();
            log.AppendLine("FARSHEETS " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + $"  PC {PlatformProfile.PC}");
            bool was = FarCrowns.Whole;
            SkyModePrefs.ToolSky = 1;
            try
            {
                FarForestShots.Scene s = null; string open = null;
                foreach (var spec in Env("FS_SHOTS", "").Split(';'))
                {
                    var p = spec.Trim().Split(':');
                    if (p.Length < 7) continue;
                    if (p[1] != open) { s = FarForestShots.Open(p[1]); open = p[1]; if (s != null) Ready(s); }
                    if (s == null) continue;
                    Shot(s, p);
                    Flush();
                }
                foreach (var fp in Env("FS_PROBE", "").Split(',')) if (fp.Trim().Length > 0) Probe(fp.Trim());
                Flush();
                var tr = Env("FS_TREES", "").Split(':');
                if (tr.Length == 3)
                {
                    if (tr[0] != open) { s = FarForestShots.Open(tr[0]); open = tr[0]; if (s != null) Ready(s); }
                    if (s != null) Trees(s, F(tr[1]), tr[2].Split(','));
                    Flush();
                }
                if (Env("FS_CHECK", "0") == "1")
                {
                    log.AppendLine("standing kit: " + PSXRacingBuilder.CTSelfCheckStanding());
                    log.AppendLine("the six Meadow poplars merged OLD: " + PSXRacingBuilder.CTSelfCheckPoplars(false));
                    log.AppendLine("the six Meadow poplars merged NEW: " + PSXRacingBuilder.CTSelfCheckPoplars(true));
                }
                if (Env("FS_KIT", "0") == "1")
                {
                    var t0 = System.DateTime.Now;
                    var kit = PSXRacingBuilder.EnsureCityTreeKit(true);
                    log.AppendLine($"city tree kit: {(kit != null ? kit.variants.Length + " species" : "NOT WRITTEN")} in {(System.DateTime.Now - t0).TotalMinutes:0.0} min");
                    log.AppendLine("  " + PSXRacingBuilder.CTSelfCheckLine);
                }
            }
            catch (System.Exception e) { log.AppendLine("THREW " + e); }
            finally
            {
                FarCrowns.Whole = was; Seasons.Forced = null; SkyModePrefs.ToolSky = -1;
                Flush();
            }
        }

        static void Flush() { try { File.WriteAllText(Path.Combine(outDir, "log.txt"), log.ToString()); } catch { } }

        static void Ready(FarForestShots.Scene s)
        {
            foreach (var c in Object.FindObjectsByType<CarController>(FindObjectsInactive.Exclude)) if (c.gameObject != s.player) c.gameObject.SetActive(false);
        }

        static void Shot(FarForestShots.Scene s, string[] p)
        {
            Vector3 eye; Quaternion rot; float fov, shift = 0f;
            if (p[2].StartsWith("m="))
            {
                FarForestShots.Pose(s, F(p[2].Substring(2)), out eye, out rot, out fov, out shift);
                if (p[3].Length > 0) rot = Quaternion.Euler(0f, F(p[3]), 0f) * rot;
            }
            else
            {
                eye = V(p[2]); rot = Quaternion.LookRotation(V(p[3]) - eye, Vector3.up);
            }
            if (p[4].Length > 0 && p[4] != "-") fov = F(p[4]); else if (!p[2].StartsWith("m=")) fov = 42f; else fov = s.cam.fieldOfView;
            foreach (var mode in new[] { "old", "new" })
            {
                FarCrowns.Whole = mode == "new";
                FarForestShots.Condition(s, p[5], p[6], eye);
                FarCrowns.Sync();
                var t = FarForestShots.Render(s, eye, rot, fov, shift);
                if (t == null) continue;
                File.WriteAllBytes(Path.Combine(outDir, $"{p[0]}_{mode}.png"), t.EncodeToPNG());
                Object.DestroyImmediate(t);
                log.AppendLine($"shot {p[0]} {mode}: {p[1]} eye {eye} fov {fov:0}, {p[5]} {p[6]}; far crowns {FarCrowns.Last}");
                if (mode == "old") log.AppendLine($"  from this eye, shell triangles the OLD rule pulls to the origin: {Pulled(eye)} (NEW: chunks fold whole, none)");
            }
        }

        /// <summary>PSX/Lit's OLD rule on the CPU: a vertex folds when smoothstep(1400, 1900, d) x (1 - smoothstep(0.75 R,
        /// R, d)) is under 0.01; a triangle with some vertices folded and some not is a sheet to the origin.</summary>
        static int Pulled(Vector3 eye)
        {
            float R = FarCrowns.ReachM;
            float S(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }
            int n = 0;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
            {
                if (!r.name.EndsWith("_FarCrowns")) continue;
                var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue;
                var m = mf.sharedMesh; var v = m.vertices; var t = m.triangles; var l2w = r.transform.localToWorldMatrix;
                int K = 4, per = v.Length / K;   // the four shells share their land's vertices: one copy is enough
                var gone = new bool[per];
                for (int i = 0; i < per; i++) { float d = Vector3.Distance(l2w.MultiplyPoint3x4(v[i]), eye); gone[i] = S(1400f, 1900f, d) * (1f - S(0.75f * R, R, d)) < 0.01f; }
                int tri = t.Length / 3 / K;
                for (int i = 0; i < tri; i++)
                {
                    int a = t[i * 3] % per, b = t[i * 3 + 1] % per, c = t[i * 3 + 2] % per;
                    if (!(gone[a] == gone[b] && gone[b] == gone[c])) n++;
                }
            }
            return n * 4;
        }

        /// <summary>An FBX's nodes: slots, their materials and sheets, and per slot the UV0 box of its lower and upper
        /// halves (by height) and which other UV sets it carries.</summary>
        static void Probe(string assetPath)
        {
            var go = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (go == null) { log.AppendLine("probe: no " + assetPath); return; }
            log.AppendLine("probe " + assetPath);
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                var m = mf.sharedMesh; if (m == null) continue;
                var mr = mf.GetComponent<MeshRenderer>();
                var sm = mr != null ? mr.sharedMaterials : new Material[0];
                var sb = new StringBuilder($"  {mf.name}: {m.subMeshCount} slots, readable {m.isReadable}, uv sets");
                for (int c = 0; c < 8; c++) if (m.HasVertexAttribute((UnityEngine.Rendering.VertexAttribute)((int)UnityEngine.Rendering.VertexAttribute.TexCoord0 + c))) sb.Append(" " + c);
                if (m.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color)) sb.Append(", colours");
                bool ok = TreeKitReadAll(m, out var vv, out var uv);
                for (int s = 0; s < m.subMeshCount; s++)
                {
                    var mat = s < sm.Length ? sm[s] : null;
                    var tex = mat != null ? mat.mainTexture : null;
                    sb.Append($"\n    slot {s}: {(mat != null ? mat.name : "none")} [{(tex != null ? tex.name : "no sheet")}] {m.GetIndexCount(s) / 3} tris");
                    if (!ok || !PSXRacing.EditorTools.TreeKit.Read(m, s, out var sv, out var st)) continue;
                    float y0 = float.MaxValue, y1 = float.MinValue;
                    foreach (int i in st) { y0 = Mathf.Min(y0, sv[i].y); y1 = Mathf.Max(y1, sv[i].y); }
                    var lo = new Rect(); var hi = new Rect(); bool l0 = false, h0 = false;
                    foreach (int i in st)
                    {
                        if (uv == null || i >= uv.Length) break;
                        bool up = sv[i].y > (y0 + y1) * 0.5f;
                        ref Rect r = ref (up ? ref hi : ref lo);
                        ref bool f = ref (up ? ref h0 : ref l0);
                        if (!f) { r = new Rect(uv[i], Vector2.zero); f = true; }
                        else r = Rect.MinMaxRect(Mathf.Min(r.xMin, uv[i].x), Mathf.Min(r.yMin, uv[i].y), Mathf.Max(r.xMax, uv[i].x), Mathf.Max(r.yMax, uv[i].y));
                    }
                    sb.Append($", y {y0:0.0}..{y1:0.0}, uv0 lower half {Box(lo)} upper half {Box(hi)}");
                    // the UV tiles the slot's corners fall in, by height tenth: "tenth:u-tile,v-tile=count"
                    var tiles = new SortedDictionary<string, int>();
                    foreach (int i in st)
                    {
                        if (uv == null || i >= uv.Length) break;
                        int b = Mathf.Clamp((int)((sv[i].y - y0) / Mathf.Max(y1 - y0, 1e-3f) * 10f), 0, 9);
                        string k = $"{b}:{Mathf.FloorToInt(uv[i].x)},{Mathf.FloorToInt(uv[i].y)}";
                        tiles[k] = tiles.TryGetValue(k, out int c0) ? c0 + 1 : 1;
                    }
                    sb.Append("\n      tiles");
                    foreach (var kv in tiles) sb.Append($" {kv.Key}={kv.Value}");
                }
                log.AppendLine(sb.ToString());
            }
        }
        static string Box(Rect r) => string.Format(Ci, "({0:0.00},{1:0.00})-({2:0.00},{3:0.00})", r.xMin, r.yMin, r.xMax, r.yMax);
        static bool TreeKitReadAll(Mesh m, out Vector3[] v, out Vector2[] uv)
        {
            v = null; uv = null;
            if (!PSXRacing.EditorTools.TreeKit.Read(m, 0, out v, out _)) return false;
            var ru = typeof(PSXRacingBuilder).GetMethod("ReadUV", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            uv = ru != null ? ru.Invoke(null, new object[] { m }) as Vector2[] : null;
            return true;
        }

        static void Trees(FarForestShots.Scene s, float metre, string[] fbxs)
        {
            FarForestShots.Condition(s, "summer", "afternoon", s.cam.transform.position);
            int i = Mathf.Clamp(Mathf.RoundToInt(metre / s.path.spacing), 2, s.path.Count - 3);
            Vector3 p = s.path.GetPoint(i), fwd = s.path.GetTangent(i); fwd.y = 0f; fwd.Normalize();
            var right = Vector3.Cross(Vector3.up, fwd).normalized;
            var at = p + right * 9f;
            if (Physics.Raycast(at + Vector3.up * 50f, Vector3.down, out var hit, 200f)) at = hit.point;
            // a walker on the verge, 5 m off the trunk, looking up into the crown (the owner's slide 4 looks up 20-30 degrees)
            var eye = at - right * 5.5f + Vector3.up * 1.7f;
            var rot = Quaternion.LookRotation((at + Vector3.up * 7f) - eye, Vector3.up);
            foreach (var fbx in fbxs)
                foreach (var mode in new[] { "old", "new" })
                {
                    var v = PSXRacingBuilder.CTPoplarForShots(fbx.Trim(), mode == "new", out int mixed, out var leaf);
                    if (v == null || v.lods[0] == null) { log.AppendLine($"tree {fbx}: not loaded"); continue; }
                    var go = new GameObject("FS_tree") { hideFlags = HideFlags.DontSave };
                    var pre = v.pre;
                    go.transform.SetPositionAndRotation(at + (Vector3)pre.GetColumn(3), pre.rotation);
                    go.transform.localScale = pre.lossyScale;
                    go.AddComponent<MeshFilter>().sharedMesh = v.lods[0];
                    var mats = new Material[v.lods[0].subMeshCount];
                    var sb = new StringBuilder();
                    for (int k = 0; k < mats.Length; k++)
                    {
                        bool lf = v.leafSub != null && k < v.leafSub.Length && v.leafSub[k];
                        mats[k] = lf ? leaf : v.mats[k];
                        var tex = mats[k] != null && mats[k].HasProperty("_MainTex") ? mats[k].GetTexture("_MainTex") : null;
                        sb.Append($" slot {k} {(lf ? "leaves" : "bark")} {v.lods[0].GetIndexCount(k) / 3} tris {(mats[k] != null ? mats[k].name : "none")} [{(tex != null ? tex.name : "NO TEXTURE")}];");
                    }
                    go.AddComponent<MeshRenderer>().sharedMaterials = mats;
                    // the bark's own lit picture, and a crop up the stem
                    var t = FarForestShots.Render(s, eye, rot, 60f, 0f);
                    string stem = fbx.Replace(".FBX", "");
                    if (t != null) { File.WriteAllBytes(Path.Combine(outDir, $"tree_{stem}_{mode}.png"), t.EncodeToPNG()); Object.DestroyImmediate(t); }
                    Object.DestroyImmediate(go);
                    log.AppendLine($"tree {stem} {mode}: {v.height:0.0} m, bark triangles with their UVs folded flat {mixed} (the self-check fails a slot past 2%);{sb}");
                }
        }
    }
}
