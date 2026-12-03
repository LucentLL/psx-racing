using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing;

namespace PSXRacing.EditorTools
{
    public static partial class BeachShots
    {
        /// <summary>Why the beach plants draw black: each plant mesh's normals and vertex colours logged against the
        /// mountain's NM cover grass; the dune view with the Coast grass as plain renderers - as imported, with its
        /// normals recalculated, with its vertex colours removed - beside the NM forest grass.</summary>
        public static void Diag()
        {
            Directory.CreateDirectory(OutDir);
            var sb = new StringBuilder();
            void Stats(string path)
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (go == null) { sb.AppendLine("missing " + path); return; }
                var mf = go.GetComponentInChildren<MeshFilter>();
                var m = mf.sharedMesh;
                var n = m.normals; var c = m.colors; var uv2 = new System.Collections.Generic.List<Vector4>(); m.GetUVs(1, uv2);
                Vector3 sum = Vector3.zero; float minL = 9f, maxL = 0f;
                foreach (var v in n) { sum += v; minL = Mathf.Min(minL, v.magnitude); maxL = Mathf.Max(maxL, v.magnitude); }
                Color cs = Color.clear; foreach (var col in c) cs += col;
                sb.AppendLine($"{path} [{mf.name}]: verts {m.vertexCount}, normals {n.Length} (mean {(n.Length > 0 ? sum / n.Length : Vector3.zero):F2}, len {minL:0.00}-{maxL:0.00}), colours {c.Length} (mean {(c.Length > 0 ? cs / c.Length : Color.clear)}), uv2 {uv2.Count}, node rot {mf.transform.rotation.eulerAngles}, scale {mf.transform.lossyScale}");
            }
            Stats("Assets/StoreAssets/Coast/Grass/beach_grass_01_1.fbx");
            Stats("Assets/StoreAssets/Coast/Grass/beach_grass_03_1.fbx");
            Stats("Assets/StoreAssets/Coast/Bushes/beach_rose_01.fbx");
            Stats("Assets/StoreAssets/Coast/Pines/Pine_beach_small_01.fbx");
            Stats("Assets/StoreAssets/NMForest/Cover/grass_beech_forest_01_1.fbx");

            TrackCatalog.TrackDef def = null;
            foreach (var d in TrackCatalog.Scened) if (d.id == "EmeraldIsle") def = d;
            PSXScreenshotTool.HeightOverride = 540;
            try
            {
                if (!PSXScreenshotTool.Open(def, out var cam, out var player)) { sb.AppendLine("open failed"); return; }
                var sun = GameObject.Find("Sun")?.GetComponent<Light>();
                Seasons.Forced = null; Seasons.Invalidate();
                var w = Seasons.Now; w.sky = SkyKind.Clear; w.fog = false; w.precip = PrecipKind.None; Seasons.Forced = w;
                TimeOfDay.Apply(TimeOfDay.Noon, sun);
                RainLook.LeafLight = false;
                var globals = Object.FindFirstObjectByType<PSXGlobals>();
                if (globals != null) globals.SendMessage("Apply", SendMessageOptions.DontRequireReceiver);
                var plants = GameObject.Find("BeachPlants");
                var forest = plants.GetComponent<MeshForest>();
                plants.SetActive(false);
                var carP = player.transform.position;
                var eye = carP + Vector3.up * 1.6f; var fwd = player.transform.right; fwd.y = 0f; fwd.Normalize();
                var rot = Quaternion.LookRotation(fwd) * Quaternion.Euler(14f, 0f, 0f);
                var gv = forest.variants[0];
                Mesh recalc = Object.Instantiate(gv.lods[0]); recalc.RecalculateNormals();
                Mesh nocol = Object.Instantiate(gv.lods[0]); nocol.colors = null;
                var nmGo = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/StoreAssets/NMForest/Cover/grass_beech_forest_01_1.fbx");
                Mesh nmMesh = nmGo != null ? nmGo.GetComponentInChildren<MeshFilter>().sharedMesh : null;
                Material nmMat = null;
                foreach (var g in AssetDatabase.FindAssets("NM_T_grass_beech_forest_01 t:Material")) { nmMat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g)); break; }
                var cases = new (Mesh mesh, Material mat, string tag)[] { (gv.lods[0], gv.leafDress[2], "asis"), (recalc, gv.leafDress[2], "recalc"), (nocol, gv.leafDress[2], "nocolour"), (nmMesh, nmMat ?? gv.leafDress[2], "nmgrass") };
                for (int k = 0; k < cases.Length; k++)
                {
                    if (cases[k].mesh == null) { sb.AppendLine("no mesh for " + cases[k].tag); continue; }
                    for (int i = 0; i < 5; i++)
                    {
                        var go = new GameObject("diag_" + cases[k].tag + i);
                        go.AddComponent<MeshFilter>().sharedMesh = cases[k].mesh;
                        go.AddComponent<MeshRenderer>().sharedMaterial = cases[k].mat;
                        var p = eye + fwd * (6f + i * 0.9f) + Vector3.Cross(Vector3.up, fwd) * (-4.5f + k * 3f);
                        if (Physics.Raycast(p + Vector3.up * 30f, Vector3.down, out var hh, 80f)) p = hh.point;
                        var m = Matrix4x4.TRS(p, Quaternion.Euler(0f, i * 70f, 0f), Vector3.one) * (k == 3 ? Matrix4x4.identity : gv.pre);
                        go.transform.SetPositionAndRotation(m.GetColumn(3), m.rotation);
                        go.transform.localScale = m.lossyScale;
                    }
                }
                sb.AppendLine("left to right: as imported, normals recalculated, no vertex colours, the NM forest grass (" + (nmMat != null ? nmMat.name : "with the coast material") + ")");
                PSXScreenshotTool.ShotAs(cam, "bsdiag_cases", eye, rot);
            }
            catch (System.Exception e) { sb.AppendLine("EXC " + e); }
            finally { Seasons.Forced = null; Seasons.Invalidate(); PSXScreenshotTool.HeightOverride = 0; }
            string shots = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots");
            foreach (var f in Directory.GetFiles(shots, "bsdiag_*"))
            {
                string dst = Path.Combine(OutDir, Path.GetFileName(f));
                if (File.Exists(dst)) File.Delete(dst);
                File.Move(f, dst);
            }
            File.WriteAllText(Path.Combine(OutDir, "diag.txt"), sb.ToString());
        }
    }
}
