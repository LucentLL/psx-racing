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
    /// WebGL player build tuned for phone browsers on a LAN: no compression (so a
    /// plain static file server works with no special Content-Encoding headers),
    /// WASM linker, size-optimized IL2CPP.
    ///
    /// Run headless:
    ///   Unity.exe -quit -batchmode -nographics -projectPath &lt;path&gt;
    ///             -executeMethod PSXRacing.EditorTools.PSXBuildWebGL.BuildFromCommandLine
    ///             -logFile &lt;log&gt;
    /// </summary>
    public static class PSXBuildWebGL
    {
        /// <summary>Every scene the player can reach, in build-index order:
        /// LifeHome at 0 then one per circuit, matching TrackCatalog.SceneIndex.
        /// Built from the catalog rather than listed, so adding a track is one
        /// edit and not three.</summary>
        /// <summary>
        /// The shipped scene list — deferred to PSXRacingBuilder so there is
        /// exactly one of them.
        ///
        /// This used to build its OWN copy, and the copy was missing the pizza
        /// shop: the editor's build settings had 14 scenes and the PLAYER had
        /// 13, so GO TO WORK called LoadScene(13) on a build whose highest
        /// index was 12 and nothing happened at all. Nothing threw, the
        /// self-test passed (it reads EditorBuildSettings, which was right),
        /// and the only symptom was a button that did nothing.
        ///
        /// Same shape of bug as CityPreview's private material table earlier the
        /// same day. Two lists that must agree will not.
        /// </summary>
        static string[] ScenePaths(EditionKind edition) => PSXRacingBuilder.SceneOrder(edition);

        /// <summary>The editor menu builds ALL — the whole game, parking
        /// nothing. The editions are built by the tools (-psxEdition).</summary>
        [MenuItem("PSX Racing/Build WebGL")]
        public static void BuildMenu() => Run(DefaultOutput(), EditionKind.All);

        static string DefaultOutput() =>
            Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Build", "WebGL");

        public static void BuildFromCommandLine()
        {
            string outDir = DefaultOutput();
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-psxOutput") outDir = args[i + 1];
            // -psxDevelopment: a DEVELOPMENT player (the colour harness,
            // Scripts\Dev\ShotLink.cs, wakes only in one), uncompressed so it
            // builds faster and any static server serves it. Never published:
            // build-and-publish.ps1 does not pass it.
            development = Array.IndexOf(args, "-psxDevelopment") >= 0;

            // THE EDITION: -psxEdition MAIN|CITY|ALL (tools\build-and-publish.ps1
            // passes it; a root publish is MAIN, a -PagesDir city publish CITY).
            int code = Run(outDir, EditionTarget.Current) ? 0 : 1;
            EditorApplication.Exit(code);
        }

        static bool development;

        static bool Run(string outDir, EditionKind edition)
        {
            // A previous edition build killed mid-flight left Resources parked.
            EditionParking.RecoverIfNeeded();
            string ed = Edition.Name(edition);
            try
            {
                // The scene builder normally produces every scene, but a fresh
                // sandbox copy may not have run it yet — and a MISSING scene is
                // a venue whose door loads nothing.
                var scenePaths = ScenePaths(edition);
                foreach (var p in scenePaths)
                {
                    if (File.Exists(p)) continue;
                    Debug.LogError("[PSXBuildWebGL] Scene missing (" + p +
                                   "), running scene builder first.");
                    PSXRacingBuilder.Build();
                    scenePaths = ScenePaths(edition);
                    break;
                }
                Debug.Log("[PSXBuildWebGL] Edition " + ed + ": " + scenePaths.Length + " scenes - " +
                          string.Join(", ", scenePaths.Select(Path.GetFileNameWithoutExtension)));
                if (!File.Exists(LifeHomeSceneBuilder.ScenePath))
                    LifeHomeSceneBuilder.Build();

                // THE SNOW DRESS SHIPS WITH EVERY BUILD (the colour pass, C8
                // review, 2026-09-29). A snowy ground is the snow turf now
                // (PSXRacingBuilder.RegisterSeasonalGround), but a sandbox whose
                // scenes were baked before that still holds the old generated
                // *_Snow materials - grass or dirt x(1.8, 1.8, 1.9), a lime field
                // once decoded - and a -SkipScenes publish, the usual one, builds
                // the sandbox exactly as it stands. So every build brings them to
                // the current rule first: same assets, same GUIDs, idempotent
                // (nothing to do on a fresh bake).
                int redressed = PSXRacingBuilder.RedressSnowGrounds();
                Debug.Log("[PSXBuildWebGL] snow grounds brought to the snow turf: " + redressed);

                // EVERY SHADER THE RUNTIME NAMES SHIPS IN EVERY EDITION: each
                // must be in GraphicsSettings' Always Included Shaders, checked
                // here in a second rather than found missing on the live page
                // (2026-09-29: CITY stripped PSX/Glow and every car lost its
                // lamps). See RuntimeShaders.
                var shaders = RuntimeShaders.Scan();
                var gaps = RuntimeShaders.Gaps(shaders);
                if (gaps.Count > 0)
                {
                    foreach (var g in gaps) Debug.LogError("[PSXBuildWebGL] RUNTIME SHADER MISSING: " + g);
                    return false;
                }
                Debug.Log("[PSXBuildWebGL] Runtime shaders: " + shaders.Needs.Count + " named, every one always included - " +
                          string.Join(", ", shaders.Needs.Select(n => n.Name)) + "; city kit shaders: " +
                          (shaders.KitNote ?? string.Join(", ", shaders.Kit.Select(n => n.Name))));

                PlayerSettings.companyName = "PSX Racing";
                PlayerSettings.productName = "PSX Racing";
                PlayerSettings.runInBackground = true;
                PlayerSettings.defaultWebScreenWidth = 960;
                PlayerSettings.defaultWebScreenHeight = 720;

                // BROTLI, WITH THE JAVASCRIPT FALLBACK.
                //
                // This was Disabled, for a good reason — "a dumb static server
                // (python http.server) can serve it as-is" — and the reason
                // survives, because decompressionFallback is what makes it
                // survive: the loader unpacks the stream itself instead of
                // relying on the server to send Content-Encoding. A dumb static
                // server still works, and so does GitHub Pages, which serves a
                // .br file as opaque bytes and would otherwise hand the browser
                // something it cannot read.
                //
                // What forced it: two mountain roads took WebGL.data to 103.8 MB
                // and GITHUB REFUSES ANY FILE OVER 100 MB. The push was rejected
                // after a successful forty-minute build. Uncompressed was never
                // really free either — Pages was gzipping the whole 48 MB on
                // every single request before this.
                PlayerSettings.WebGL.compressionFormat = development ? WebGLCompressionFormat.Disabled : WebGLCompressionFormat.Brotli;
                PlayerSettings.WebGL.decompressionFallback = !development;
                PlayerSettings.WebGL.dataCaching = true;
                PlayerSettings.WebGL.linkerTarget = WebGLLinkerTarget.Wasm;
                PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.None;
                // Custom mobile-first template: full-viewport canvas, gesture blocking,
                // and a tap-to-start that unlocks fullscreen + audio on phones.
                PlayerSettings.WebGL.template =
                    Directory.Exists("Assets/WebGLTemplates/PSXMobile")
                        ? "PROJECT:PSXMobile" : "APPLICATION:Default";
                PlayerSettings.WebGL.powerPreference = WebGLPowerPreference.HighPerformance;
                PlayerSettings.SetIl2CppCompilerConfiguration(
                    NamedBuildTarget.WebGL, Il2CppCompilerConfiguration.Release);
                // Medium, not High: the Input System resolves some layouts by
                // reflection and High has been known to strip them.
                PlayerSettings.SetManagedStrippingLevel(
                    NamedBuildTarget.WebGL, ManagedStrippingLevel.Medium);

                // What the player carries: 16-bit textures, prop models without
                // tangents, no URP post data, no splash, LTO wasm.
                ReleaseBudget.Apply();

                // THE ENHANCED TEXTURES, BESIDE THE BUILD (2026-10-11). In
                // Resources they took MAIN's WebGL.data to 106.6 MB; as one
                // AssetBundle in StreamingAssets they ship as their own file
                // (Build/../StreamingAssets/texenhanced.bundle, published
                // with the page) that a player fetches only on ENHANCED. Built
                // here, after ReleaseBudget, so the twins carry the release
                // imports their originals do, and every edition gets a bundle
                // that matches its own map. See TextureTierTool.BuildBundle.
                string texErr = TextureTierTool.BuildBundle(BuildTarget.WebGL, out long texBytes);
                if (texErr != null)
                {
                    Debug.LogError("[PSXBuildWebGL] TEX BUNDLE FAILED: " + texErr);
                    return false;
                }
                Debug.Log($"[PSXBuildWebGL] Enhanced texture bundle: StreamingAssets/{TextureTier.BundleFile} {texBytes / 1048576f:F2} MB");
                // The owner's v08 cockpit: its own on-demand bundle, fetched
                // the first time the cockpit view is entered (CockpitBundle).
                string ckErr = CockpitBundle.Build(BuildTarget.WebGL, out long ckBytes);
                if (ckErr != null)
                {
                    Debug.LogError("[PSXBuildWebGL] COCKPIT BUNDLE FAILED: " + ckErr);
                    return false;
                }
                Debug.Log($"[PSXBuildWebGL] Cockpit bundle: StreamingAssets/{CockpitModel.BundleFile} {ckBytes / 1048576f:F2} MB");
                // Charlotte's five big files: their own on-demand bundle in any
                // build that carries the city (CharlotteBundle; EditionParking
                // parks them out of WebGL.data for the BuildPlayer call).
                if (edition != EditionKind.Main)
                {
                    string chErr = CharlotteBundle.Build(BuildTarget.WebGL, out long chBytes);
                    if (chErr != null)
                    {
                        Debug.LogError("[PSXBuildWebGL] CHARLOTTE BUNDLE FAILED: " + chErr);
                        return false;
                    }
                    Debug.Log($"[PSXBuildWebGL] Charlotte bundle: StreamingAssets/{PSXRacing.City.CharlotteData.BundleFile} {chBytes / 1048576f:F2} MB");
                }
                else CharlotteBundle.Remove();
                // The engine families: one bundle per family and set, fetched
                // when a car needs it (EngineBundleBuilder). Every family but
                // the default left Resources for these (~23 MB of WebGL.data).
                string enErr = EngineBundleBuilder.Build(BuildTarget.WebGL, out long enBytes, out var enLines);
                if (enErr != null)
                {
                    Debug.LogError("[PSXBuildWebGL] ENGINE BUNDLES FAILED: " + enErr);
                    return false;
                }
                Debug.Log($"[PSXBuildWebGL] Engine bundles: StreamingAssets/{EngineVoiceLibrary.BundleFolder}/ {enBytes / 1048576f:F2} MB - " +
                          enLines[enLines.Count - 1]);

                Directory.CreateDirectory(outDir);

                var options = new BuildPlayerOptions
                {
                    // LifeHome first: it is scene index 0, the boot scene, in
                    // every edition. Nothing else depends on the order any
                    // more: the runtime finds each scene by path.
                    scenes = scenePaths,
                    locationPathName = outDir,
                    target = BuildTarget.WebGL,
                    targetGroup = BuildTargetGroup.WebGL,
                    options = development ? BuildOptions.Development : BuildOptions.None,
                };
                if (development) Debug.Log("[PSXBuildWebGL] DEVELOPMENT build (uncompressed) - never published");
                // THE SWITCH. No scripting define any more (2026-10-24): a
                // define made the two editions' scripts differ, so each one
                // paid a full IL2CPP + wasm compile. The edition rides in the
                // DATA instead - a one-word marker under Resources that
                // Edition.Baked reads in the player - written for this one
                // call and deleted in the finally, like the parking below.
                // The scripts are identical in both, so the second build
                // reuses the first one's compile.

                // Resources ship whole, so the other edition's are moved out
                // of Resources for exactly this one call — see EditionParking.
                string notPublic = PhoneModelImport.PublicRefusal ?? WindoorsKitCheck.PublicRefusal;
                if (notPublic != null)   // (a web build is a public one)
                {
                    Debug.LogError("[PSXBuildWebGL] NOT FOR THE PUBLIC: " + notPublic);
                    return false;
                }
                Debug.Log("[PSXBuildWebGL] Building " + ed + " to " + outDir);
                BuildReport report;
                List<string> parked = new List<string>();
                try
                {
                    WriteEditionMarker(edition);
                    parked = EditionParking.Park(edition);
                    report = BuildPipeline.BuildPlayer(options);
                }
                finally
                {
                    EditionParking.Restore();
                    WriteEditionMarker(EditionKind.All);
                }
                var s = report.summary;
                var shaderLines = RuntimeShaders.ReportLines(shaders, report, parked, out var unpacked);
                WriteReport(report, outDir, edition, scenePaths, parked, shaderLines);
                Debug.Log($"[PSXBuildWebGL] Result={s.result} size={s.totalSize / (1024 * 1024)}MB " +
                          $"errors={s.totalErrors} time={s.totalTime}");

                if (s.result != BuildResult.Succeeded)
                {
                    foreach (var step in report.steps)
                        foreach (var msg in step.messages)
                            if (msg.type == LogType.Error || msg.type == LogType.Exception)
                                Debug.LogError($"[PSXBuildWebGL] {step.name}: {msg.content}");
                    return false;
                }
                // The player exists, but not as a success: no build_ok.txt, so
                // build-and-publish refuses it.
                if (unpacked.Count > 0)
                {
                    foreach (var u in unpacked) Debug.LogError("[PSXBuildWebGL] RUNTIME SHADER MISSING: " + u);
                    return false;
                }

                PickLicenses(outDir, edition);
                SplashLine(outDir, edition);
                File.WriteAllText(Path.Combine(outDir, "psx-edition.txt"), ed + "\n");
                File.WriteAllText(Path.Combine(outDir, "build_ok.txt"),
                    $"WebGL build succeeded {s.totalSize / (1024 * 1024)} MB edition {ed}" + (development ? " DEVELOPMENT" : ""));
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError("[PSXBuildWebGL] FAILED: " + e);
                return false;
            }
        }

        /// <summary>
        /// WHAT THE BUILD WAS ASKED TO CARRY, written down: the edition, its
        /// scenes, what was parked, the shaders the runtime names
        /// (RuntimeShaders), and every source asset the build report
        /// says was packed, largest first (none after an incremental reuse).
        /// The proof of what
        /// SHIPPED ("MAIN has no charlotte_*", "CITY has no stage scene") is
        /// tools\webgl-contents.mjs, which reads WebGL.data itself and checks
        /// it against the scene and parked lines here — asserting the request
        /// says nothing about what shipped (the pizzeria lesson).
        /// Written to the project root as PSXRacing_webgl_report_EDITION.txt
        /// and beside the build as psx-build-report.txt (not published: the
        /// deploy copies index.html, Build/, StreamingAssets/, LICENSES.txt).
        /// </summary>
        /// <summary>Writes the edition marker Edition.Baked reads in a player
        /// (Resources/PSXEdition.txt: "MAIN" / "CITY"), or deletes it for ALL.
        /// Also run on ALL before a build so a marker a killed build left
        /// behind never ships in the wrong edition.</summary>
        static void WriteEditionMarker(EditionKind edition)
        {
            const string path = "Assets/PSXRacing/Resources/" + Edition.MarkerResource + ".txt";
            if (edition == EditionKind.All)
            {
                if (File.Exists(path)) AssetDatabase.DeleteAsset(path);
                return;
            }
            File.WriteAllText(path, Edition.Name(edition));
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            Debug.Log("[PSXBuildWebGL] edition marker " + path + " = " + Edition.Name(edition));
        }

        static void WriteReport(BuildReport report, string outDir, EditionKind edition,
                                string[] scenes, List<string> parked, List<string> shaderLines)
        {
            try
            {
                var sb = new System.Text.StringBuilder();
                var sum = report.summary;
                sb.AppendLine("edition " + Edition.Name(edition));
                sb.AppendLine("result " + sum.result + "  total " + (sum.totalSize / (1024.0 * 1024.0)).ToString("0.00") +
                              " MiB  errors " + sum.totalErrors + "  time " + sum.totalTime);
                sb.AppendLine("marker " + Edition.Name(edition));
                sb.AppendLine("scenes " + scenes.Length);
                foreach (var p in scenes) sb.AppendLine("  scene " + p);
                sb.AppendLine("parked " + parked.Count);
                foreach (var p in parked) sb.AppendLine("  parked " + p);
                // "runtime-shader" lines: RuntimeShaders' list, which
                // webgl-contents.mjs compares with its own scan of the source.
                foreach (var l in shaderLines) sb.AppendLine(l);

                var sizes = new Dictionary<string, ulong>(StringComparer.Ordinal);
                foreach (var pa in report.packedAssets)
                    foreach (var info in pa.contents)
                    {
                        string src = string.IsNullOrEmpty(info.sourceAssetPath) ? "(built-in)" : info.sourceAssetPath;
                        sizes.TryGetValue(src, out ulong have);
                        sizes[src] = have + info.packedSize;
                    }
                // Not always there: an incremental build that reuses its packed
                // content reports NONE (2026-09-29: the MAIN rebuild after a
                // killed first attempt said 0; the CITY build 3640). So this
                // list is a size breakdown, never the proof - that is
                // tools\webgl-contents.mjs, which unpacks WebGL.data itself and
                // checks it against the scene and parked lists above.
                sb.AppendLine(sizes.Count > 0 ? "packed sources " + sizes.Count
                    : "packed sources: none reported for this target - run node tools/webgl-contents.mjs <build dir>");
                foreach (var kv in sizes.OrderByDescending(k => k.Value))
                    sb.AppendLine("  packed " + (kv.Value / 1024.0).ToString("0.0").PadLeft(10) + " KiB  " + kv.Key);
                foreach (var f in report.GetFiles())
                    sb.AppendLine("  file " + f.role + "  " + (f.size / 1024.0).ToString("0.0") + " KiB  " + f.path);

                string text = sb.ToString();
                File.WriteAllText(Path.Combine(Directory.GetParent(Application.dataPath).FullName,
                                  "PSXRacing_webgl_report_" + Edition.Name(edition) + ".txt"), text);
                if (Directory.Exists(outDir)) File.WriteAllText(Path.Combine(outDir, "psx-build-report.txt"), text);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PSXBuildWebGL] could not write the build report: " + e.Message);
            }
        }

        /// <summary>
        /// The loading screen's second line. The PSXMobile template prints
        /// NORTH CAROLINA under the title (it was SUNSET CITY GP, the circuit
        /// the game began as, until the fictional circuits went on
        /// 2026-10-25). CITY says CHARLOTTE instead; MAIN and ALL keep the
        /// template's line. (The -PagesDir deploy adds its own CHARLOTTE TEST
        /// tag beside it.)
        /// </summary>
        static void SplashLine(string outDir, EditionKind edition)
        {
            if (edition != EditionKind.City) return;
            string idx = Path.Combine(outDir, "index.html");
            if (!File.Exists(idx)) return;
            string html = File.ReadAllText(idx);
            const string from = "<h2>NORTH CAROLINA</h2>";
            if (!html.Contains(from))
            {
                Debug.LogWarning("[PSXBuildWebGL] the template's splash line changed - CITY keeps it as written");
                return;
            }
            File.WriteAllText(idx, html.Replace(from, "<h2>CHARLOTTE</h2>"));
        }

        /// <summary>
        /// Credits PER EDITION. The WebGL template copies every file beside
        /// its index.html into the build, and tools/city/credits.mjs writes
        /// three there from tools/city/SOURCES.md: LICENSES.txt (ALL's: every
        /// credit, so a build that picks nothing - Unity's own Build dialog -
        /// still owes nobody), LICENSES-MAIN.txt (OpenStreetMap for the stage
        /// roads, the stages' terrain) and LICENSES-CITY.txt (OpenStreetMap
        /// for Charlotte, USGS 3DEP ground, the county and USGS water). The
        /// edition's own is published as LICENSES.txt and every LICENSES-*.txt
        /// is dropped; ALL keeps the template's LICENSES.txt.
        /// `credits.mjs --build` checks the result before a deploy.
        /// </summary>
        static void PickLicenses(string outDir, EditionKind edition)
        {
            if (!Directory.Exists(outDir)) return;
            var perEdition = Directory.GetFiles(outDir, "LICENSES-*.txt");
            if (perEdition.Length == 0) return;
            string mine = Path.Combine(outDir, "LICENSES-" + Edition.Name(edition) + ".txt");
            if (File.Exists(mine)) File.Copy(mine, Path.Combine(outDir, "LICENSES.txt"), true);
            else if (edition != EditionKind.All)
                Debug.LogWarning("[PSXBuildWebGL] the template has no LICENSES-" + Edition.Name(edition) +
                                 ".txt - this build keeps ALL's LICENSES.txt (node tools/city/credits.mjs --write)");
            foreach (var f in perEdition) File.Delete(f);
        }
    }
}
