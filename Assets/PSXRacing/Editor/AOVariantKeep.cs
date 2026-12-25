using System.Collections.Generic;
using System.IO;
using System.Reflection;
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
            if (report != null) Keep(report.summary.platform);
        }

        /// <summary>The flag of every pipeline asset the target uses that has an occlusion; the number of them. Whatever goes wrong
        /// here is one line in the log and never stops a build (the row then does nothing: the picture stays as it was).</summary>
        public static int Keep(BuildTarget target)
        {
            int kept = 0;
            try
            {
                if (!ForestGpuBuild.Windows(target)) return 0;
                var assets = new List<UniversalRenderPipelineAsset>();
                if (!target.TryGetRenderPipelineAssets(assets))
                {
                    Debug.LogWarning($"[AOVariantKeep] no pipeline asset found for {target}: the occlusion's depth variant may be missing from this build");
                    return 0;
                }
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
            catch (System.Exception e) { Debug.LogWarning("[AOVariantKeep] not done, the build goes on: " + e.GetType().Name + ": " + e.Message); }
            return kept;
        }

        /// <summary>Batch proof without a build (-executeMethod PSXRacing.EditorTools.AOVariantKeep.Prove): URP's own gathering writes
        /// its flags as in a build, Keep follows, the flag is read back from the file, and every pipeline asset's file is put back byte for byte.
        /// Exit code 0 = the flag was on after URP and off after Keep.</summary>
        public static void Prove()
        {
            const BindingFlags SF = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static;
            var before = new Dictionary<string, byte[]>();
            bool ok = false;
            try
            {
                var assets = new List<UniversalRenderPipelineAsset>();
                bool found = BuildTarget.StandaloneWindows64.TryGetRenderPipelineAssets(assets);
                foreach (var a in assets)
                    if (a != null) { string f = AssetDatabase.GetAssetPath(a); before[f] = File.ReadAllBytes(f); }
                Debug.Log($"[AOVariantKeep] PROOF: found={found}, {before.Count} asset(s): {string.Join(", ", before.Keys)}");
                string Flags()
                {
                    var l = new List<string>();
                    foreach (var f in before.Keys)
                        foreach (var line in File.ReadAllLines(f))
                            if (line.Contains(DepthFlag + ":") || line.Contains(NormalsFlag + ":")) l.Add(Path.GetFileNameWithoutExtension(f) + " " + line.Trim());
                    return string.Join(" | ", l);
                }
                Debug.Log("[AOVariantKeep] PROOF as saved: " + Flags());
                // (URP's gatherer is internal; the build calls it from its own callback, order 0)
                System.Type urp = null;
                foreach (var t in TypeCache.GetTypesDerivedFrom<IPreprocessBuildWithReport>())
                    if (t.FullName == "UnityEditor.Rendering.Universal.ShaderBuildPreprocessor") urp = t;
                var gather = urp?.GetMethod("GatherShaderFeatures", SF);
                Debug.Log("[AOVariantKeep] PROOF URP's gatherer: " + (gather == null ? "NOT FOUND" : urp.FullName));
                gather?.Invoke(null, new object[] { false });
                string afterUrp = Flags();
                Debug.Log("[AOVariantKeep] PROOF after URP: " + afterUrp);
                int n = Keep(BuildTarget.StandaloneWindows64);
                string afterKeep = Flags();
                Debug.Log("[AOVariantKeep] PROOF after Keep: " + afterKeep);
                ok = gather != null && n == 1 && afterUrp != afterKeep && afterKeep.Contains(DepthFlag + ": 0") && afterKeep.Contains(NormalsFlag + ": 0");
            }
            catch (System.Exception e) { Debug.LogWarning("[AOVariantKeep] PROOF failed: " + e); }
            finally
            {
                foreach (var kv in before)
                {
                    File.WriteAllBytes(kv.Key, kv.Value);
                    AssetDatabase.ImportAsset(kv.Key, ImportAssetOptions.ForceUpdate);
                    if (!System.Linq.Enumerable.SequenceEqual(File.ReadAllBytes(kv.Key), kv.Value)) { ok = false; Debug.LogWarning("[AOVariantKeep] PROOF: not put back: " + kv.Key); }
                }
            }
            Debug.Log("[AOVariantKeep] PROOF " + (ok ? "PASS" : "FAIL"));
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}
