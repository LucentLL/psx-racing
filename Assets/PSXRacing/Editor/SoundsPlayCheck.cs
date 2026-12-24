using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>The packs' sounds in the running game (batch, play mode, muted): Scripts/Dev/SoundsRun.cs does it.
    /// -executeMethod PSXRacing.EditorTools.SoundsPlayCheck.Run -psx-mute ; PSX_SC_VENUE = the stage, PSX_SC_OUT = the report's folder.</summary>
    public static class SoundsPlayCheck
    {
        public static void Run()
        {
            string to = Environment.GetEnvironmentVariable("PSX_SC_OUT"), venue = Environment.GetEnvironmentVariable("PSX_SC_VENUE");
            SoundsRun.Out = string.IsNullOrEmpty(to) ? Path.GetFullPath("Screenshots/SoundsCheck") : to;
            if (!MasterOut.Muted || !TrackCatalog.TryIndexOf(string.IsNullOrEmpty(venue) ? "LangstonBridge" : venue, out SoundsRun.Venue)) { EditorApplication.Exit(2); return; }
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
            SoundsRun.Begin();
        }
    }
}
