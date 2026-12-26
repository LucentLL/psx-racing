using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// A WINDOWS STANDALONE player (city perf round 1, 2026-10-30; owner: "The
    /// goal is a forza/nfs quality open world in a full windows (and android)
    /// release. But I require web playtesting while away from PC"). The same
    /// scenes, edition ALL, the same on-demand bundles (built for this target)
    /// as PSXBuildWebGL - so the scripted free-roam tour (Scripts/Dev/PerfTour.cs,
    /// <c>-perftour</c>) times one game on two platforms and says which hitches
    /// are the web's and which are ours. MONO: this editor has no Windows
    /// IL2CPP module. Never published.
    ///
    ///   Unity.exe -quit -batchmode -nographics -projectPath &lt;sandbox&gt; -buildTarget StandaloneWindows64
    ///             -executeMethod PSXRacing.EditorTools.PSXBuildWin64.BuildFromCommandLine
    ///             [-psxOutput C:\Users\mcgee\PSXPerf\Builds\Win64] -logFile &lt;log&gt;
    /// Writes &lt;output&gt;\PSXRacing.exe and &lt;output&gt;\build_ok.txt.
    /// </summary>
    public static class PSXBuildWin64
    {
        public static void BuildFromCommandLine()
        {
            string outDir = @"C:\Users\mcgee\PSXPerf\Builds\Win64";
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-psxOutput") outDir = args[i + 1];
            EditorApplication.Exit(Run(outDir) ? 0 : 1);
        }

        static bool Run(string outDir)
        {
            EditionParking.RecoverIfNeeded();
            const BuildTarget target = BuildTarget.StandaloneWindows64;
            try
            {
                if (EditorUserBuildSettings.activeBuildTarget != target)
                {
                    Debug.Log("[PSXBuildWin64] switching the active target to " + target + " (a reimport)");
                    if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, target))
                    {
                        Debug.LogError("[PSXBuildWin64] could not switch to " + target);
                        return false;
                    }
                }
                var scenePaths = PSXRacingBuilder.SceneOrder(EditionKind.All);
                foreach (var p in scenePaths)
                    if (!File.Exists(p)) { Debug.LogError("[PSXBuildWin64] scene missing: " + p + " (run the scene build first)"); return false; }
                var shaders = RuntimeShaders.Scan();
                var gaps = RuntimeShaders.Gaps(shaders);
                if (gaps.Count > 0)
                {
                    foreach (var g in gaps) Debug.LogError("[PSXBuildWin64] RUNTIME SHADER MISSING: " + g);
                    return false;
                }
                PlayerSettings.companyName = "PSX Racing";
                PlayerSettings.productName = "PSX Racing";
                PlayerSettings.runInBackground = true;
                // THE PC PROFILE (PlatformProfile, owner 2026-11-02): full screen at
                // the desktop's own resolution, the way a release opens.
                // Alt+Enter or the OPTIONS row goes windowed.
                PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
                PlayerSettings.defaultIsNativeResolution = true;
                PlayerSettings.defaultScreenWidth = 1920;
                PlayerSettings.defaultScreenHeight = 1080;
                PlayerSettings.resizableWindow = true;
                PlayerSettings.allowFullscreenSwitch = true;
                PlayerSettings.visibleInBackground = false;
                PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);

                // the on-demand bundles, built for THIS target (a WebGL bundle does not load here)
                string err = TextureTierTool.BuildBundle(target, out long texBytes);
                if (err != null) { Debug.LogError("[PSXBuildWin64] TEX BUNDLE FAILED: " + err); return false; }
                err = CockpitBundle.Build(target, out long ckBytes);
                if (err != null) { Debug.LogError("[PSXBuildWin64] COCKPIT BUNDLE FAILED: " + err); return false; }
                err = CharlotteBundle.Build(target, out long chBytes);
                if (err != null) { Debug.LogError("[PSXBuildWin64] CHARLOTTE BUNDLE FAILED: " + err); return false; }
                err = EngineBundleBuilder.Build(target, out long enBytes, out var enLines);
                if (err != null) { Debug.LogError("[PSXBuildWin64] ENGINE BUNDLES FAILED: " + err); return false; }
                Debug.Log($"[PSXBuildWin64] bundles: tex {texBytes / 1048576f:F1} MB, cockpit {ckBytes / 1048576f:F1} MB, charlotte {chBytes / 1048576f:F1} MB, engines {enBytes / 1048576f:F1} MB");
                // THE HD TIER (TextureHD): the art workspace's HD sets imported and
                // mapped before the player; their bundle beside it after
                err = TextureHDTool.Import(out int hdSets);
                if (err != null) { Debug.LogError("[PSXBuildWin64] HD IMPORT FAILED: " + err); return false; }
                Debug.Log($"[PSXBuildWin64] HD tier: {hdSets} PBR sets");
                // THE HD CAR TIER (CarHD): the staged car sets (PSX_CAR_HD_SRC) the same way
                err = CarHDTool.Import(out int carSets);
                if (err != null) { Debug.LogError("[PSXBuildWin64] CAR HD IMPORT FAILED: " + err); return false; }
                Debug.Log($"[PSXBuildWin64] HD car tier: {carSets} livery sets");

                // THE BAKED CITY (CityTileCache, Editor/CityTileBake.cs): every
                // Charlotte tile baked again when the city data or the generator
                // changed, this player stamped with the fingerprint it may load,
                // the bake copied into its StreamingAssets after the build.
                // PSX_TILECACHE_BAKE=0: a player without one (every tile built live).
                string tileDir = PSXRacing.City.CityTileCache.DefaultDir(), tileStamp = null;
                if (Environment.GetEnvironmentVariable("PSX_TILECACHE_BAKE") != "0")
                {
                    var tc = System.Diagnostics.Stopwatch.StartNew();
                    if (!CityTileBake.EnsureFresh(tileDir, false, out tileStamp, out string tileReport))
                    {
                        Debug.LogError("[PSXBuildWin64] CITY TILE BAKE FAILED: " + tileReport);
                        return false;
                    }
                    Debug.Log($"[PSXBuildWin64] {tileReport} ({tc.Elapsed.TotalSeconds:0} s)");
                }

                // CHARLOTTE'S ROAD HEIGHTS (Scripts/CityHeights.cs, Editor/CityHeightsBake.cs): worked out once here, or by
                // CityHeightsBake.Run on its own before this build, instead of at every load. Shipped beside the tiles.
                // PSX_HEIGHTS_BAKE=0: a player without the file (40 s and more of its Charlotte load are the solve).
                string heightsNote = null;
                if (Environment.GetEnvironmentVariable("PSX_HEIGHTS_BAKE") != "0")
                {
                    if (!CityHeightsBake.EnsureFresh(false, out heightsNote))
                    {
                        Debug.LogError("[PSXBuildWin64] CITY HEIGHTS FILE MISSING: " + heightsNote + ". Run -executeMethod PSXRacing.EditorTools.CityHeightsBake.Run first (PSX_HEIGHTS_BAKE=0 ships without it)");
                        return false;
                    }
                    Debug.Log("[PSXBuildWin64] " + heightsNote);
                }

                // THE PLAYER'S PHONE: which handset this player has, said in the log; his placeholder never in a public one
                Debug.Log("[PSXBuildWin64] " + PhoneModelImport.Apply());
                Debug.Log("[PSXBuildWin64] " + WindoorsKitCheck.Line);   // (and which pictures the computer's desktop has)
                string notPublic = PhoneModelImport.PublicRefusal ?? WindoorsKitCheck.PublicRefusal;
                if (Environment.GetEnvironmentVariable("PSX_PUBLIC_BUILD") == "1" && notPublic != null)
                {
                    Debug.LogError("[PSXBuildWin64] NOT FOR THE PUBLIC: " + notPublic);
                    return false;
                }

                Directory.CreateDirectory(outDir);
                var options = new BuildPlayerOptions
                {
                    scenes = scenePaths,
                    locationPathName = Path.Combine(outDir, "PSXRacing.exe"),
                    target = target,
                    targetGroup = BuildTargetGroup.Standalone,
                    options = BuildOptions.None,
                };
                BuildReport report;
                // PSX_FRAME_TIMING=1 (the perf round's measuring player): Unity's Frame Timing Stats in this
                // player only - FrameTimingManager then reports the GPU's and the render thread's time a frame
                // (PerfTour's summary). The project's own setting is put back whatever happens.
                bool timingWas = PlayerSettings.enableFrameTimingStats;
                bool timingOn = Environment.GetEnvironmentVariable("PSX_FRAME_TIMING") == "1";
                try
                {
                    if (timingOn) PlayerSettings.enableFrameTimingStats = true;
                    if (tileStamp != null) CityTileBake.WriteStamp(tileStamp);
                    if (heightsNote != null) CityHeightsBake.WriteStamp();
                    EditionParking.Park(EditionKind.All);
                    report = BuildPipeline.BuildPlayer(options);
                }
                finally
                {
                    EditionParking.Restore(); CityTileBake.RemoveStamp(); CityHeightsBake.RemoveStamp();
                    if (timingOn) PlayerSettings.enableFrameTimingStats = timingWas;
                }
                var s = report.summary;
                Debug.Log($"[PSXBuildWin64] Result={s.result} size={s.totalSize / (1024 * 1024)}MB errors={s.totalErrors} time={s.totalTime}");
                if (s.result != BuildResult.Succeeded)
                {
                    foreach (var step in report.steps)
                        foreach (var msg in step.messages)
                            if (msg.type == LogType.Error || msg.type == LogType.Exception)
                                Debug.LogError($"[PSXBuildWin64] {step.name}: {msg.content}");
                    return false;
                }
                err = TextureHDTool.ShipBundle(target, Path.Combine(outDir, "PSXRacing_Data", "StreamingAssets"), out long hdBytes);
                if (err != null) { Debug.LogError("[PSXBuildWin64] HD BUNDLE FAILED: " + err); return false; }
                if (hdBytes > 0) Debug.Log($"[PSXBuildWin64] HD bundle: {hdBytes / 1048576f:F1} MB beside the player");
                err = CarHDTool.ShipBundle(target, Path.Combine(outDir, "PSXRacing_Data", "StreamingAssets"), out long carBytes);
                if (err != null) { Debug.LogError("[PSXBuildWin64] CAR HD BUNDLE FAILED: " + err); return false; }
                if (carBytes > 0) Debug.Log($"[PSXBuildWin64] HD car bundle: {carBytes / 1048576f:F1} MB beside the player");
                if (heightsNote != null) Debug.Log($"[PSXBuildWin64] city heights: {CityHeightsBake.CopyTo(Path.Combine(outDir, "PSXRacing_Data", "StreamingAssets")) / 1048576f:F1} MB beside the player");
                string tileNote = "no city tile bake";
                if (tileStamp != null)
                {
                    var tc = System.Diagnostics.Stopwatch.StartNew();
                    string dst = Path.Combine(outDir, "PSXRacing_Data", "StreamingAssets", PSXRacing.City.CityTileCache.FolderName);
                    long tileBytes = CityTileBake.CopyTo(tileDir, dst);
                    tileNote = $"city tiles {tileBytes / 1048576.0:0} MB baked ({tileStamp.Substring(0, 12)})";
                    Debug.Log($"[PSXBuildWin64] {tileNote} copied to {dst} ({tc.Elapsed.TotalSeconds:0} s)");
                }
                File.WriteAllText(Path.Combine(outDir, "build_ok.txt"), $"Win64 (Mono) build succeeded {s.totalSize / (1024 * 1024)} MB edition ALL {DateTime.Now:s}, {tileNote}, {(heightsNote != null ? "city heights in" : "NO city heights file")}\n");
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError("[PSXBuildWin64] FAILED: " + e);
                return false;
            }
        }
    }
}
