using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// DOT-3 (2026-12-21): every gate in ONE Unity run (the D: sandboxes are slow: one launch).
    ///   PSX_DOT3_GATE  phases, any of "identity,linegate,cost,places,play" (default all)
    ///   1 IDENTITY  TruthTileIdentity with every DOT-3 switch off (PSX_TI_OUT) - compared outside Unity with mountain-nm's;
    ///   2 LINEGATE  CityAudit.RunLineGate on each box of PSX_DOT3_LGBOXES ("x0,z0,x1,z1|...") OFF then ON: the
    ///               project's city_linegate.txt copied to PSX_DOT3_DIR as linegate_box&lt;i&gt;_OFF/ON.txt;
    ///   3 COST      at each "x,z,yaw" of PSX_DOT3_COST: the tile ring built OFF and ON - triangles, meshes, build ms and
    ///               the mean of 40 camera renders from the driver's eye (frame_cost.txt);
    ///   4 PLACES    CityRefSpots.RunDot3 (PSX_DOT3_DIR / PSX_DOT3_PHASES / PSX_DOT3_PLACES): OLD | NEW frames;
    ///   5 PLAY      DotPlayCheck with all four switches on (PSX_DOT_SPOTS, PSX_DOT_SECONDS; PSX_DOT_SHOTS = a folder for
    ///               a frame of cars waiting at each spot), silent (-psx-mute); it exits the editor.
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
            string phases = System.Environment.GetEnvironmentVariable("PSX_DOT3_GATE") ?? "identity,linegate,cost,places,play";
            string dir = System.Environment.GetEnvironmentVariable("PSX_DOT3_DIR") ?? "dot3";
            Directory.CreateDirectory(dir);
            Debug.Log($"[DOT3GATE] start; switches as the environment set them: MAPCTL {CitySignals.MapCtlOn}, TURNLANES {CityMeshes.TurnLanesOn}, DOTNOSE {CityMeshes.DotNoseOn}, TURNGUIDE {CitySignals.TurnGuideOn}");
            if (phases.Contains("identity"))
            {
                // the environment forces every switch "0" for this phase (the defaults in code are ON)
                Switches(false);
                TruthTileIdentity.NoExit = true;
                try { TruthTileIdentity.Run(); } finally { TruthTileIdentity.NoExit = false; }
            }
            if (phases.Contains("linegate"))
            {
                string boxes = System.Environment.GetEnvironmentVariable("PSX_DOT3_LGBOXES") ?? "-2700,3100,-2200,3600|-2300,4300,-1800,4800";
                string root = Directory.GetParent(Application.dataPath).FullName;
                int bi = 0;
                foreach (var box in boxes.Split('|'))
                {
                    foreach (bool on in new[] { false, true })
                    {
                        Switches(on);
                        System.Environment.SetEnvironmentVariable("PSX_LG_BOX", box);
                        System.Environment.SetEnvironmentVariable("PSX_LG_TAG", $"dot3_box{bi}_{(on ? "ON" : "OFF")}");
                        string outName = Path.Combine(dir, $"linegate_box{bi}_{(on ? "ON" : "OFF")}.txt");
                        try { CityAudit.RunLineGate(); }
                        catch (System.Exception ex) { Debug.LogException(ex); File.WriteAllText(outName, "FAILED " + ex); continue; }
                        var src = Path.Combine(root, "city_linegate.txt");
                        if (File.Exists(src)) File.Copy(src, outName, true);
                    }
                    bi++;
                }
                System.Environment.SetEnvironmentVariable("PSX_LG_BOX", null);
            }
            if (phases.Contains("cost")) Cost(dir);
            if (phases.Contains("places"))
            {
                Switches(false);
                CityRefSpots.Dot3NoExit = true;
                try { CityRefSpots.RunDot3(); } finally { CityRefSpots.Dot3NoExit = false; }
            }
            if (phases.Contains("play"))
            {
                Switches(true);
                Debug.Log("[DOT3GATE] play with PSX_CITY_MAPCTL, TURNLANES, DOTNOSE, TURNGUIDE on");
                DotPlayCheck.Run();
                return;
            }
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>The tile ring at each spot OFF and ON: geometry and the camera's render time from the driver's eye.</summary>
        static void Cost(string dir)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string spots = System.Environment.GetEnvironmentVariable("PSX_DOT3_COST") ?? "-2470,3225,40|-2080,4470,135";
            var sb = new StringBuilder("spot\tstate\ttriangles\tmeshes\tbuild ms\trender ms (mean of 40)\n");
            var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures();
            foreach (var sp in spots.Split('|'))
            {
                var f = sp.Split(',');
                float x = float.Parse(f[0], inv), z = float.Parse(f[1], inv), yaw = float.Parse(f[2], inv);
                foreach (bool on in new[] { false, true })
                {
                    Switches(on);
                    var go = new GameObject("~dot3cost");
                    try
                    {
                        var world = go.AddComponent<CityWorld>();
                        float y = map.NearestRoadPoint(new Vector2(x, z), 60f, false, out int ei, out float es, out _) ? map.edges[ei].YAt(es) : 0f;
                        var eye = new Vector3(x, y + 1.15f, z);
                        var clock = System.Diagnostics.Stopwatch.StartNew();
                        world.EnsureRing(eye, 1);
                        float buildMs = (float)clock.Elapsed.TotalMilliseconds;
                        long tris = 0; int meshes = 0;
                        foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                        {
                            if (mf.sharedMesh == null) continue;
                            meshes++;
                            for (int k = 0; k < mf.sharedMesh.subMeshCount; k++) tris += mf.sharedMesh.GetIndexCount(k) / 3;
                        }
                        var camGO = new GameObject("~dot3cam"); var cam = camGO.AddComponent<Camera>();
                        cam.transform.SetPositionAndRotation(eye, Quaternion.Euler(2f, yaw, 0f));
                        cam.fieldOfView = 60f; cam.farClipPlane = 1500f;
                        var rt = new RenderTexture(1280, 720, 24); cam.targetTexture = rt;
                        for (int i = 0; i < 5; i++) cam.Render();
                        clock.Restart();
                        for (int i = 0; i < 40; i++) cam.Render();
                        float renderMs = (float)clock.Elapsed.TotalMilliseconds / 40f;
                        cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(camGO);
                        sb.Append(string.Format(inv, "{0}\t{1}\t{2}\t{3}\t{4:0}\t{5:0.00}\n", sp, on ? "ON" : "OFF", tris, meshes, buildMs, renderMs));
                        world.DropAll();
                    }
                    finally { Object.DestroyImmediate(go); }
                }
            }
            File.WriteAllText(Path.Combine(dir, "frame_cost.txt"), sb.ToString());
            Debug.Log("[DOT3GATE] cost\n" + sb);
        }
    }
}
