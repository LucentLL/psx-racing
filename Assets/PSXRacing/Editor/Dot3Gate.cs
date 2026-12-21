using UnityEditor;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// DOT-3 (2026-12-21): every gate in ONE Unity run (the D: sandboxes are slow: one launch, not three).
    ///   1 IDENTITY  TruthTileIdentity with every DOT-3 switch off (PSX_TI_OUT) - compared with the same tool's output on
    ///               mountain-nm 7e6275c2 outside Unity;
    ///   2 PLACES    CityRefSpots.RunDot3 (PSX_DOT3_DIR / PSX_DOT3_PHASES / PSX_DOT3_PLACES): OLD | NEW frames;
    ///   3 PLAY      DotPlayCheck with PSX_CITY_MAPCTL, TURNLANES, DOTNOSE and TURNGUIDE on (PSX_DOT_SPOTS, PSX_DOT_SECONDS),
    ///               silent (-psx-mute); it exits the editor.
    ///   Unity -batchmode -psx-mute -executeMethod PSXRacing.EditorTools.Dot3Gate.Run   (PSX_TILECACHE=0)
    /// </summary>
    public static class Dot3Gate
    {
        static void Switches(bool on)
        {
            CitySignals.MapCtlOn = on; CityMeshes.TurnLanesOn = on; CityMeshes.DotNoseOn = on; CitySignals.TurnGuideOn = on;
            CitySignals.DotReset(); CityMeshes.ResetMarks();
        }

        public static void Run()
        {
            string phases = System.Environment.GetEnvironmentVariable("PSX_DOT3_GATE") ?? "identity,places,play";
            if (phases.Contains("identity"))
            {
                Switches(false);
                TruthTileIdentity.NoExit = true;
                try { TruthTileIdentity.Run(); } finally { TruthTileIdentity.NoExit = false; }
            }
            if (phases.Contains("places"))
            {
                Switches(false);
                CityRefSpots.Dot3NoExit = true;
                try { CityRefSpots.RunDot3(); } finally { CityRefSpots.Dot3NoExit = false; }
            }
            if (phases.Contains("play"))
            {
                Switches(true);
                UnityEngine.Debug.Log("[DOT3GATE] play with PSX_CITY_MAPCTL, TURNLANES, DOTNOSE, TURNGUIDE on");
                DotPlayCheck.Run();
                return;
            }
            if (UnityEngine.Application.isBatchMode) EditorApplication.Exit(0);
        }
    }
}
