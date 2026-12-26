using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// The free-roam perf tour (Scripts/Dev/PerfTour.cs) IN THE EDITOR (city perf
    /// round 1): the quick loop between player builds. Opens the boot scene and
    /// enters play mode; the tour seeds a career, enters free roam through the
    /// front end and drives its routes, writing its files to PSX_PERFOUT, then
    /// exits the editor. The request rides in PSX_PERFTOUR as the page's query
    /// ("routes=uptown,tryon&amp;secs=120&amp;tag=ed_before").
    ///
    ///   $env:PSX_PERFTOUR = "routes=uptown&amp;secs=120&amp;tag=ed"; $env:PSX_PERFOUT = "C:\...\out"
    ///   Unity.exe -batchmode -projectPath &lt;sandbox&gt; -executeMethod PSXRacing.EditorTools.PerfTourEditor.Run -logFile &lt;log&gt;
    /// </summary>
    public static class PerfTourEditor
    {
        public static void Run()
        {
            EditionParking.RecoverIfNeeded();
            ToolWatchdog.Arm("PerfTourEditor", 60f);
            if (System.Environment.GetEnvironmentVariable("PSX_PERFTOUR") == null)
            {
                Debug.LogError("[PerfTourEditor] set PSX_PERFTOUR (the tour's query) first");
                EditorApplication.Exit(1);
                return;
            }
            // (12-25) after a swap of code a box can come up with scripts that have no class: every car and prefab is empty then, and a run tells nothing
            int all = 0, live = 0; foreach (var id in AssetDatabase.FindAssets("t:MonoScript", new[] { "Assets/PSXRacing/Scripts" })) { all++; var s = AssetDatabase.LoadAssetAtPath<MonoScript>(AssetDatabase.GUIDToAssetPath(id)); if (s != null && s.GetClass() != null) live++; }
            Debug.Log($"[PerfTourEditor] scripts with a class: {live} of {all}");
            if (live < all / 2) { Debug.LogError("[PerfTourEditor] FAIL the scripts have no classes: import Assets/PSXRacing/Scripts again and start a second time"); EditorApplication.Exit(3); return; }
            string boot = EditorBuildSettings.scenes.Length > 0 ? EditorBuildSettings.scenes[0].path : LifeHomeSceneBuilder.ScenePath;
            if (!File.Exists(boot)) { Debug.LogError("[PerfTourEditor] no boot scene " + boot); EditorApplication.Exit(1); return; }
            EditorSceneManager.OpenScene(boot);
            // PSX_TOUR_AO=1: the PC game's ambient occlusion, which PlatformProfile sets in the player only (in memory; never saved)
            if (System.Environment.GetEnvironmentVariable("PSX_TOUR_AO") == "1") Debug.Log("[PerfTourEditor] occlusion as the player has it: " + CarDotsShots.PlayerAO.Set(true));
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            Debug.Log("[PerfTourEditor] entering play mode on " + boot + " with " + System.Environment.GetEnvironmentVariable("PSX_PERFTOUR"));
            EditorApplication.EnterPlaymode();
        }
    }
}
