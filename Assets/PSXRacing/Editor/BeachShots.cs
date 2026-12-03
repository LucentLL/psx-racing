using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE BOGUE BANKS DUNES (beach-dunes, 2026-12-03): the tools for the beach dress
    /// (PSXRacingBuilder.Beach.cs). Probe: what the staged Coast &amp; Dunes files are made of (LOD nodes, submeshes,
    /// materials, heights, triangles). The shots and the light measure: tools/beach-shots.ps1.
    /// Out: BS_OUT (default &lt;project&gt;/Screenshots/beach).
    /// </summary>
    public static partial class BeachShots
    {
        internal static string Env(string n, string d) { var v = System.Environment.GetEnvironmentVariable(n); return string.IsNullOrEmpty(v) ? d : v; }
        internal static string OutDir => Env("BS_OUT", Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "beach"));

        /// <summary>Every staged Coast FBX: its mesh nodes (name, submeshes, triangles, height), its materials.</summary>
        public static void Probe()
        {
            Directory.CreateDirectory(OutDir);
            var sb = new StringBuilder();
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { "Assets/StoreAssets/Coast" }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                if (go == null) continue;
                sb.AppendLine(p);
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                {
                    var m = mf.sharedMesh;
                    if (m == null) continue;
                    long tris = 0;
                    for (int s = 0; s < m.subMeshCount; s++) tris += m.GetIndexCount(s) / 3;
                    var mr = mf.GetComponent<MeshRenderer>();
                    var mats = new List<string>();
                    if (mr != null) foreach (var mm in mr.sharedMaterials) mats.Add(mm != null ? mm.name : "null");
                    var b = m.bounds;
                    var l2w = mf.transform.localToWorldMatrix;
                    float y0 = float.MaxValue, y1 = float.MinValue;
                    for (int c = 0; c < 8; c++)
                    {
                        var corner = b.center + Vector3.Scale(b.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                        float y = l2w.MultiplyPoint3x4(corner).y;
                        y0 = Mathf.Min(y0, y); y1 = Mathf.Max(y1, y);
                    }
                    sb.AppendLine($"  {mf.name}: subs {m.subMeshCount}, tris {tris}, h {y1 - y0:0.00} m, mats [{string.Join(", ", mats)}]");
                }
            }
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/StoreAssets/Coast" }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
                var imp = AssetImporter.GetAtPath(p) as TextureImporter;
                sb.AppendLine($"TEX {p}: {t.width}x{t.height}, max {(imp != null ? imp.maxTextureSize : 0)}, alpha {(imp != null && imp.DoesSourceTextureHaveAlpha())}");
            }
            File.WriteAllText(Path.Combine(OutDir, "probe.txt"), sb.ToString());
            Debug.Log("[BeachShots] probe written");
        }
    }
}
