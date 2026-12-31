using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// EVERY LINE OF A STAGE AS IT IS DRAWN, for tools/roads/mtnroad/kinks.py (where does a line change its direction too sharply?): the lap's
    /// waypoints with its lanes, the race road's strip with its texture coordinates, and every painted triangle of the laid pieces and side roads.
    /// Batch entry Run: PSX_MTN_STAGES, one lines_&lt;stage&gt;.txt each in PSX_MTN_WORK/kink. PSX_MTN_EASED=1: with the mends applied.
    /// </summary>
    public static class MtnLineDump
    {
        public static void Run()
        {
            string w = System.Environment.GetEnvironmentVariable("PSX_MTN_WORK") + "/kink/"; int code = 0; bool eased = System.Environment.GetEnvironmentVariable("PSX_MTN_EASED") == "1";
            foreach (var id in (System.Environment.GetEnvironmentVariable("PSX_MTN_STAGES") ?? StageRockFitBaker.All).Split(','))
                try
                {
                    var s = EditorSceneManager.OpenScene("Assets/PSXRacing/Scenes/" + id + ".unity", OpenSceneMode.Single); if (eased) StageMends.Apply(s);
                    var sb = new StringBuilder(); var ci = System.Globalization.CultureInfo.InvariantCulture; var path = Object.FindFirstObjectByType<TrackPath>();
                    string F(float x) => x.ToString("0.###", ci); string V(Vector3 p) => F(p.x) + " " + F(p.y) + " " + F(p.z);
                    sb.AppendLine($"path {path.Count} {F(path.spacing)} {F(path.roadWidth)}");
                    bool lanes = path.wideFlag != null && path.wideFlag.Length == path.Count;
                    for (int i = 0; i < path.Count; i++) sb.AppendLine("w " + V(path.GetPoint(i)) + " " + V(path.GetTangent(i)) + (lanes ? $" {path.wideFlag[i]} {F(path.wideL[i])} {F(path.wideR[i])} {F(path.laneF[i])} {F(path.laneB[i])} {F(path.ownMid[i])}" : ""));
                    foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                    {
                        var m = r.GetComponent<MeshFilter>()?.sharedMesh; if (m == null || !r.enabled || !m.isReadable) continue; string n = r.name; bool road = n == "Road" || n == "Road_Drawn", side = n.StartsWith("SideRoad_") || n.EndsWith("_Mend"); if (!road && !side && !n.Contains("Line") && !n.Contains("Paint") && !n.Contains("Mark")) { if (n.Contains("Road") || n.StartsWith("Kerb")) sb.AppendLine($"other {n} {m.vertexCount}"); continue; }
                        var P = m.vertices; var U = m.uv; var C = m.colors32; var tf = r.transform; var mats = r.sharedMaterials;
                        for (int k = 0; k < m.subMeshCount; k++)
                        {
                            string mat = k < mats.Length && mats[k] != null ? mats[k].name : "-"; var T = m.GetTriangles(k); string low = mat.ToLowerInvariant(); bool paint = low.Contains("yellow") || low.Contains("white") || low.Contains("line") || low.Contains("paint") || low.Contains("mark");
                            sb.AppendLine($"mesh {n.Replace(' ', '_')} {k} {mat.Replace(' ', '_')} {T.Length / 3} {(road || paint ? 1 : 0)}"); if (!road && !paint) continue;
                            foreach (int t in T) sb.Append(V(tf.TransformPoint(P[t]))).Append(' ').Append(U.Length > t ? F(U[t].x) + " " + F(U[t].y) : "0 0").Append('\n');
                        }
                    }
                    File.WriteAllText(w + "lines_" + id + (eased ? "_eased" : "") + ".txt", sb.ToString()); Debug.Log("[LineDump] " + id + " " + sb.Length / 1000 + " kB");
                }
                catch (System.Exception e) { Debug.Log("[LineDump] " + id + " THREW " + e); code = 2; }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
