using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>The packs' sounds in the running game (batch, play mode, muted): Scripts/Dev/SoundsRun.cs does it.
    /// -executeMethod PSXRacing.EditorTools.SoundsPlayCheck.Run -psx-mute ; PSX_SC_VENUE = the stages, PSX_SC_OUT = the report's folder.</summary>
    public static class SoundsPlayCheck
    {
        public static void Run()
        {
            string to = Environment.GetEnvironmentVariable("PSX_SC_OUT"), venue = Environment.GetEnvironmentVariable("PSX_SC_VENUE");
            SoundsRun.Out = string.IsNullOrEmpty(to) ? Path.GetFullPath("Screenshots/SoundsCheck") : to;
            // (MasterOut decides as play begins: asked again there, before anything can sound)
            var args = Environment.GetCommandLineArgs();
            bool silent = Array.IndexOf(args, "-psx-mute") >= 0 && Array.IndexOf(args, "-psx-sound") < 0;
            // (a drag strip, LangstonBridge for one, has no traffic)
            if (string.IsNullOrEmpty(venue)) venue = "BlowingRock,TryonSprint,Charlotte";
            var at = new System.Collections.Generic.List<int>();
            bool known = true;
            foreach (var id in venue.Split(',')) if (TrackCatalog.TryIndexOf(id.Trim(), out int k)) at.Add(k); else known = false;
            SoundsRun.Venues = at.ToArray();
            if (!silent || !known)
            {
                UnityEngine.Debug.LogError("[SoundsCheck] not run: " + (silent ? "no stage " + venue : "start it with -psx-mute"));
                EditorApplication.Exit(2);
                return;
            }
            TitleScreen.Skip = true;
            LifeSimManager.UseScratchSave("soundscheck");
            LifeSimManager.StartNewGame("SOUNDS", 25, LifeRules.DefaultJobIndex);
            LifeRules.SeedFallbackCar(LifeSimManager.State);
            LifeSimManager.Save();
            EditorSceneManager.OpenScene(EditorBuildSettings.scenes[0].path);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange st)
        {
            if (st != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            if (!MasterOut.Muted) { UnityEngine.Debug.LogError("[SoundsCheck] not muted: ended"); EditorApplication.Exit(2); return; }
            SoundsRun.Begin();
        }
    }
}
