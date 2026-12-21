using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (black-1220, the owner's black sheets over Lake Lure on 12-19 and 12-20) NO MESH OVER 65,535 VERTICES IN A STATIC BATCH.
    /// Unity batches a static renderer whose own mesh has more than 65,535 vertices (32-bit indices) into a combined mesh of
    /// its own, with 16-bit indices. The indices wrap, and triangles are drawn to the wrong vertices. Lake Lure's town
    /// "Furniture" (120,798 vertices: the poles, pins, lanterns and signs) came out as flat dark sheets from the pole tops.
    /// A census in play mode over the twelve stage scenes found that batch, alone in its own combined mesh. No 16-bit mesh
    /// ever joined a batch over 65,535 (Unity splits those at 64k).
    /// The guard runs on every scene the player build takes, and on every scene loaded in play mode: such a renderer keeps
    /// every static flag but BatchingStatic. It was alone in its batch, so the draw count does not change. No scene needs a
    /// rebuild for it. PSX_BATCHGUARD=0 = as before. <see cref="Check"/> is the build log's line.
    /// </summary>
    public class StaticBatchGuard : IProcessSceneWithReport
    {
        public int callbackOrder => 0;
        public const int MaxBatchedVertices = 65535;
        public static bool On => System.Environment.GetEnvironmentVariable("PSX_BATCHGUARD") != "0";

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (!On) return;
            int n = Apply(scene, out string names);
            if (n > 0) Debug.Log($"[StaticBatchGuard] {scene.name}: {n} renderer(s) over {MaxBatchedVertices} vertices kept out of static batching: {names}");
        }

        /// <summary>Every renderer flagged BatchingStatic whose mesh is over 65,535 vertices.</summary>
        public static List<MeshRenderer> Offenders(Scene scene)
        {
            var list = new List<MeshRenderer>();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if ((GameObjectUtility.GetStaticEditorFlags(r.gameObject) & StaticEditorFlags.BatchingStatic) == 0) continue;
                    var m = r.GetComponent<MeshFilter>()?.sharedMesh;
                    if (m != null && m.vertexCount > MaxBatchedVertices) list.Add(r);
                }
            return list;
        }

        public static int Apply(Scene scene, out string names)
        {
            var off = Offenders(scene); var sb = new System.Text.StringBuilder();
            foreach (var r in off)
            {
                GameObjectUtility.SetStaticEditorFlags(r.gameObject, GameObjectUtility.GetStaticEditorFlags(r.gameObject) & ~StaticEditorFlags.BatchingStatic);
                if (sb.Length < 400) sb.Append(sb.Length > 0 ? ", " : "").Append(r.name).Append(" (").Append(r.GetComponent<MeshFilter>().sharedMesh.vertexCount).Append(" v)");
            }
            names = sb.ToString();
            return off.Count;
        }

        /// <summary>THE BUILD LOG'S CHECK: a line that says FAIL when a static-flagged mesh over 65,535 vertices would be
        /// static-batched (the guard off), else PASS with the count the guard keeps out.</summary>
        public static string Check(Scene scene)
        {
            var off = Offenders(scene);
            var sb = new System.Text.StringBuilder();
            foreach (var r in off) sb.Append(sb.Length > 0 ? ", " : "").Append(r.name).Append(" (").Append(r.GetComponent<MeshFilter>().sharedMesh.vertexCount).Append(" v)");
            if (off.Count == 0) return $"STATIC BATCH CHECK: PASS - no static-batched mesh over {MaxBatchedVertices} vertices.";
            return On
                ? $"STATIC BATCH CHECK: PASS - {off.Count} mesh(es) over {MaxBatchedVertices} vertices flagged static; StaticBatchGuard keeps them out of batching at build and play: {sb}"
                : $"STATIC BATCH CHECK: FAIL - {off.Count} mesh(es) over {MaxBatchedVertices} vertices WILL be static-batched into a 16-bit batch and mis-index (black sheets), PSX_BATCHGUARD=0: {sb}";
        }
    }
}
