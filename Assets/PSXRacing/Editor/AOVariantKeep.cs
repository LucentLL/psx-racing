using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE AMBIENT OCCLUSION THE GAME ASKS FOR IS IN THE EXE (dots-1225; the dots in shade, see PerfSwitches.AOTrue).
    /// URP keeps only the occlusion variants the renderer asset asks for as SAVED (Source: depth normals); the player asks for
    /// DEPTH (PlatformProfile.ApplyAO), which was therefore left out, and drew the depth-normals variant without any normals.
    /// This runs after URP has written its own flags (its callback is 0) and before a shader is compiled, and keeps the depth
    /// variant as well: 2 more variants of one small full-screen pass. Windows only; a phone has no occlusion.
    /// In the build log: "[AOVariantKeep]", and "SSAO_Occlusion (fp) ... After settings filtering: 4" (it was 2).
    /// </summary>
    class AOVariantKeep : IPreprocessBuildWithReport
    {
        const string DepthFlag = "m_PrefilterSSAOSourceDepthMedium", NormalsFlag = "m_PrefilterSSAODepthNormals";

        public int callbackOrder => 1000;

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report == null || !ForestGpuBuild.Windows(report.summary.platform)) return;
            var assets = new List<UniversalRenderPipelineAsset>();
            if (!report.summary.platform.TryGetRenderPipelineAssets(assets)) return;
            int kept = 0;
            foreach (var a in assets)
            {
                if (a == null) continue;
                var so = new SerializedObject(a);
                var depth = so.FindProperty(DepthFlag);
                var normals = so.FindProperty(NormalsFlag);
                if (depth == null || normals == null)
                {
                    Debug.LogWarning($"[AOVariantKeep] {a.name}: URP no longer has {DepthFlag}; the occlusion's depth variant may be missing from this build");
                    continue;
                }
                // (true = left out. A pipeline that leaves the normals variant out too has no occlusion: not ours.)
                if (normals.boolValue) continue;
                kept++;
                if (!depth.boolValue) continue;
                depth.boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(a);
                AssetDatabase.SaveAssetIfDirty(a);
            }
            Debug.Log($"[AOVariantKeep] the occlusion's depth variant ({PerfSwitches.AODepthKeyword}) stays in the build: {kept} pipeline asset(s)");
        }
    }
}
