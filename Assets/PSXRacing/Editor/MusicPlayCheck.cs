using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// The soundtrack in the running game, in the editor (batch, play mode): Scripts/Dev/MusicRun.cs does it, and does
    /// the same in the built game (-psx-music-check).
    ///
    /// -executeMethod PSXRacing.EditorTools.MusicPlayCheck.Run -psx-mute ; PSX_MC_VENUE = the race's venue (several with ; between: one race after the other),
    /// PSX_MC_OUT = the folder for the recording, PSX_MC_FOLDER = a folder of tracks to try after the races.
    /// </summary>
    public static class MusicPlayCheck
    {
        public static void Run()
        {
            string to = Environment.GetEnvironmentVariable("PSX_MC_OUT");
            if (string.IsNullOrEmpty(to)) to = Path.GetFullPath("Screenshots/MusicCheck");
            if (!MusicRun.Prepare(to, Environment.GetEnvironmentVariable("PSX_MC_VENUE"), Environment.GetEnvironmentVariable("PSX_MC_FOLDER"))) { EditorApplication.Exit(1); return; }
            TitleScreen.Skip = true;
            LifeSimManager.UseScratchSave("musiccheck");
            MusicRun.Career();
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
            // (the player made itself with the scene; its sources come with the first track, a few frames from now)
            MusicRun.Begin(false);
        }
    }
}
