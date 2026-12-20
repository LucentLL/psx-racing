using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// BLACK-1220 round 2: THE STATIC BATCH CENSUS, in play mode (Unity batches a scene's static renderers as the
    /// player does only there). For each venue of PSX_B20_CENSUS ("BlueRidge,MtMitchell,..."): in edit mode every
    /// renderer flagged BatchingStatic, its mesh, vertex count and index width, written beside the project; then play,
    /// and every combined batch: vertices, index width, renderers, and the 16-bit builder meshes inside one over
    /// 65,535 vertices (THE FAULT). Optional PSX_B20_STATS_M (route metres): one chase frame there, with the editor's
    /// draw counters. Writes PSXRacing_black1220_census.txt. Silent; run WITHOUT -quit.
    ///   -executeMethod PSXRacing.EditorTools.Black1220Census.Run
    /// </summary>
    [InitializeOnLoad]
    public static class Black1220Census
    {
        const string KList = "b20c.list", KIdx = "b20c.idx";
        static int frames;
        static string Root => Path.GetDirectoryName(Application.dataPath);
        static string Rep => Path.Combine(Root, "PSXRacing_black1220_census.txt");
        static void Say(string s) { File.AppendAllText(Rep, s + "\n"); Debug.Log("[B20Census] " + s); }

        static Black1220Census()
        {
            if (SessionState.GetString(KList, "") == "") return;
            EditorApplication.update += Tick;
        }

        public static void Run()
        {
            File.WriteAllText(Rep, $"BLACK-1220 static batch census {DateTime.Now:yyyy-MM-dd HH:mm}\n");
            SessionState.SetString(KList, Environment.GetEnvironmentVariable("PSX_B20_CENSUS") ?? "LakeLure");
            SessionState.SetInt(KIdx, 0);
            EditorApplication.update += Tick;
        }

        static string[] List => SessionState.GetString(KList, "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
        static string MapFile(string id) => Path.Combine(Root, "PSXRacing_b20c_edit_" + id + ".txt");

        static void Tick()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isPlaying) return;
            var list = List; int idx = SessionState.GetInt(KIdx, 0);
            if (!EditorApplication.isPlaying)
            {
                frames = 0;
                if (idx >= list.Length) { SessionState.SetString(KList, ""); Say("DONE " + DateTime.Now.ToString("HH:mm:ss")); EditorApplication.update -= Tick; EditorApplication.Exit(0); return; }
                string id = list[idx].Trim();
                TrackCatalog.TrackDef def = null;
                foreach (var d in TrackCatalog.Scened) if (d.id == id) def = d;
                if (def == null || !PSXScreenshotTool.Open(def, out _, out _)) { Say($"{id}: no scene"); SessionState.SetInt(KIdx, idx + 1); return; }
                // edit mode: what each static renderer brings
                var sb = new StringBuilder(); int n = 0;
                foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (!r.gameObject.isStatic || (GameObjectUtility.GetStaticEditorFlags(r.gameObject) & StaticEditorFlags.BatchingStatic) == 0) continue;
                    var m = r.GetComponent<MeshFilter>()?.sharedMesh; if (m == null) continue;
                    sb.Append(PathOf(r.transform)).Append('\t').Append(m.name).Append('\t').Append(m.vertexCount).Append('\t').Append(m.indexFormat == UnityEngine.Rendering.IndexFormat.UInt16 ? "16" : "32").Append('\n');
                    n++;
                }
                File.WriteAllText(MapFile(id), sb.ToString());
                Say($"== {id} ({DateTime.Now:HH:mm:ss}): {n} renderers flagged BatchingStatic");
                EditorApplication.EnterPlaymode();
                return;
            }
            if (++frames < 30) return;
            try { Census(list[idx].Trim()); } catch (Exception e) { Say("THREW " + e); }
            SessionState.SetInt(KIdx, idx + 1);
            EditorApplication.ExitPlaymode();
        }

        static string PathOf(Transform t) { string p = t.name; for (var q = t.parent; q != null; q = q.parent) p = q.name + "/" + p; return p; }

        static void Census(string id)
        {
            var src = new Dictionary<string, string[]>();
            if (File.Exists(MapFile(id)))
                foreach (var l in File.ReadAllLines(MapFile(id))) { var f = l.Split('\t'); if (f.Length == 4) src[f[0]] = f; }
            var by = new Dictionary<Mesh, List<MeshRenderer>>();
            int inB = 0;
            foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!r.isPartOfStaticBatch) continue;
                var m = r.GetComponent<MeshFilter>()?.sharedMesh; if (m == null) continue;
                if (!by.TryGetValue(m, out var l)) by[m] = l = new List<MeshRenderer>();
                l.Add(r); inB++;
            }
            int over = 0, faults = 0, maxV = 0;
            var lines = new List<string>();
            foreach (var kv in by)
            {
                maxV = Mathf.Max(maxV, kv.Key.vertexCount);
                if (kv.Key.vertexCount <= 65535) continue;
                over++;
                var bad = new List<string>(); long sum16 = 0;
                foreach (var r in kv.Value)
                    if (src.TryGetValue(PathOf(r.transform), out var f) && f[3] == "16") { bad.Add($"{r.name} ({f[1]}, {f[2]} v)"); sum16 += long.Parse(f[2]); }
                faults += bad.Count;
                lines.Add($"   OVER: {kv.Key.name}: {kv.Key.vertexCount} v, {kv.Key.indexFormat}, {kv.Value.Count} renderers; 16-bit builder meshes in it: {bad.Count}" +
                          (bad.Count > 0 ? " -> " + string.Join(", ", bad.GetRange(0, Mathf.Min(6, bad.Count))) + (bad.Count > 6 ? ", ..." : "") : ""));
            }
            Say($"{id}: {by.Count} combined batches from {inB} renderers, largest {maxV} v; {over} over 65,535; 16-bit builder meshes inside them: {faults}");
            foreach (var l in lines) Say(l);
            Stats(id);
        }

        static void Stats(string id)
        {
            if (!float.TryParse(Environment.GetEnvironmentVariable("PSX_B20_STATS_M") ?? "", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float m)) return;
            if ((Environment.GetEnvironmentVariable("PSX_B20_STATS_ID") ?? "LakeLure") != id) return;
            var cam = Camera.main; var car = UnityEngine.Object.FindAnyObjectByType<CarController>();
            var s = new FarForestShots.Scene
            {
                id = id, cam = cam, path = UnityEngine.Object.FindAnyObjectByType<TrackPath>(), player = car != null ? car.gameObject : null,
                sun = GameObject.Find("Sun")?.GetComponent<Light>(), globals = UnityEngine.Object.FindAnyObjectByType<PSXGlobals>(),
                dressing = UnityEngine.Object.FindAnyObjectByType<SeasonDress>(), forest = UnityEngine.Object.FindAnyObjectByType<MeshForest>(),
                sc = cam != null ? cam.GetComponent<StageCulling>() : null,
            };
            if (cam == null || s.path == null || s.player == null) { Say("  stats: parts missing"); return; }
            foreach (var cm in cam.GetComponents<MonoBehaviour>()) if (cm is ChaseCamera) cm.enabled = false;
            FarForestShots.H = 720;
            FarForestShots.Pose(s, m, out var eye, out var rot, out var fov, out var shift);
            var tex = FarForestShots.Render(s, eye, rot, fov, shift);
            // the draws of THIS stage's static world in that view: each batched renderer in the frustum, by material
            var planes = GeometryUtility.CalculateFrustumPlanes(cam);
            int vis = 0, visBatched = 0; var mats = new HashSet<Material>();
            foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || !GeometryUtility.TestPlanesAABB(planes, r.bounds)) continue;
                if ((eye - r.bounds.ClosestPoint(eye)).magnitude > cam.farClipPlane) continue;
                var mf = r.GetComponent<MeshFilter>(); int subs = mf != null && mf.sharedMesh != null ? Mathf.Min(mf.sharedMesh.subMeshCount, r.sharedMaterials.Length) : r.sharedMaterials.Length;
                vis += subs; if (r.isPartOfStaticBatch) visBatched += subs;
                foreach (var mt in r.sharedMaterials) if (mt != null) mats.Add(mt);
            }
            Say($"  stats at {m:0} m: UnityStats SetPass {UnityStats.setPassCalls}, draw calls {UnityStats.drawCalls}; " +
                $"renderer-submeshes in view {vis} ({visBatched} from static batches), distinct materials {mats.Count}");
            if (tex != null)
            {
                File.WriteAllBytes(Path.Combine(Root, "Screenshots", $"psx_b20c_{id}_{m:00000}_{Environment.GetEnvironmentVariable("PSX_B20_TAG") ?? ""}.jpg"), tex.EncodeToJPG(88));
                UnityEngine.Object.DestroyImmediate(tex);
            }
        }
    }
}
