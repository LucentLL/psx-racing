using System.Collections.Generic;
using System.Text;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// AN EDITOR PICTURE THAT LOOKS LIKE THE PC GAME (EYES, 2026-12-21). Every review sheet of 12-20 and 12-21 except the
    /// snow's was drawn without the PC tier: the HD textures need PSX_HD=1 and the sets in the sandbox, the HD car
    /// PSX_CAR_HD=1, the Enhanced sheets PSX_TEX=enhanced, the mesh trees a DrawNow before each render, the ambient
    /// occlusion a call (PlatformProfile.ApplyAO stops in the editor), and <see cref="PSXScreenshotTool.Dithered"/> writes
    /// six bits a channel and smooths no edge outside play mode. The owner was shown point-sampled 19 cm road texels and
    /// crossed tree cards, and answered "They look like N64 buildings" - on a picture the game never draws.
    ///
    ///   PCLook.On(log);                    // once, after the scene is open and the first tiles stand
    ///   PCLook.Trees(cam, world, pos);     // before every picture (world null on a mountain stage)
    ///   var tex = PCLook.Shot(cam, 1916, 1027);
    ///
    /// The file stands alone: it can be copied into any branch of 12-21.
    /// </summary>
    public static class PCLook
    {
        static CityMeshTrees trees;
        static CityWorld treesWorld;
        static readonly List<MeshForest> drawn = new List<MeshForest>();
        /// <summary>Other draws a tool queues by hand for each request of a picture (BLDGCLT: the instanced building pieces).</summary>
        public static System.Action<Camera> Also;

        /// <summary>The next picture has no trees (a staged close-up: the caller has hidden their renderers).</summary>
        public static void NoTrees() => drawn.Clear();

        /// <summary>Hook the mesh forest to this city. A tile that stood up before the hook has its trees as cards for good, so the
        /// tiles are built again (BLDGCLT, 12-21: the second scene of a run kept the first one's forest - cards everywhere).
        /// Call it with the first eye, before the first picture of every opened scene; it is free after that.</summary>
        public static bool HookTrees(CityWorld world, Vector3 eye, int ring = 2)
        {
            if (world == null || treesWorld == world && trees != null) return trees != null;
            MeshForest.MeshTreesOn = true;
            trees = CityMeshTrees.EnsureFor(world); treesWorld = world;
            if (trees == null) return false;
            world.DropAll(); world.EnsureRing(eye, ring);
            return true;
        }

        /// <summary>Turn the tier on for this editor process, stamp every material in memory, and say in one line what is
        /// really on. False (and a warning) when this project cannot show the PC picture.</summary>
        public static bool On(StringBuilder log = null)
        {
            System.Environment.SetEnvironmentVariable("PSX_HD", "1");
            System.Environment.SetEnvironmentVariable("PSX_CAR_HD", "1");
            System.Environment.SetEnvironmentVariable("PSX_TEX", "enhanced");
            TexturePrefs.Enhanced = true;
            TextureHD.ResetMap();
            int changed = PSXTexDecode.StampAll();
            bool pc = PlatformProfile.PC, hd = TextureHD.SetCount > 0 && TextureHD.RoadCount > 0;
            string s = $"[PCLook] {(pc && hd ? "OK" : "NOT THE PC PICTURE")}: profile {(pc ? "PC" : "WEB (set PSX_PROFILE=PC before Unity starts)")}, " +
                       $"HD {TextureHD.SetCount} sets + {TextureHD.RoadCount} roads, live on {TextureHD.Applied} materials{(hd ? "" : " (no sets here: SP/fleet56/hd_into_sandbox.ps1)")}, " +
                       $"enhanced {TextureTier.WantEnhanced}, HD car {CarHD.Want}, city mesh trees {(CityMeshTrees.On ? "ready" : "OFF")}, {changed} materials stamped, " +
                       $"target {UnityEditor.EditorUserBuildSettings.activeBuildTarget}";
            if (pc && hd) Debug.Log(s); else Debug.LogWarning(s);
            log?.AppendLine(s);
            return pc && hd;
        }

        /// <summary>The trees as models for the next render, and the new tiles' materials stamped. In the city the ring round
        /// <paramref name="pos"/> is stood up with the mesh forest listening; on a stage every forest of the scene is drawn.
        /// Call it after moving the camera, before each picture.</summary>
        public static int Trees(Camera cam, CityWorld world = null, Vector3? pos = null, int ring = 2)
        {
            int n = 0;
            MeshForest.MeshTreesOn = true;
            drawn.Clear();
            if (world != null)
            {
                if (trees == null || treesWorld != world) { trees = CityMeshTrees.EnsureFor(world); treesWorld = world; }
                if (pos.HasValue) world.EnsureRing(pos.Value, ring);
                if (trees != null) { trees.Flush(); trees.Forest.DrawNow(cam); drawn.Add(trees.Forest); n++; }
                PSXTexDecode.StampAll();
            }
            else
                foreach (var f in Object.FindObjectsByType<MeshForest>(FindObjectsSortMode.None)) { f.DrawNow(cam); drawn.Add(f); n++; }
            return n;
        }

        /// <summary>The picture as the PC player's window shows it: full size, the player's occlusion, all eight bits, FXAA,
        /// the film grade and the halation. The caller destroys the texture.</summary>
        public static Texture2D Shot(Camera cam, int w = 1916, int h = 1027, bool occlusion = true)
        {
            var output = Object.FindFirstObjectByType<PSXCameraOutput>();
            int wasW = CarDotsShots.W, wasH = CarDotsShots.H;
            float wasAspect = cam.aspect;
            CarDotsShots.W = w; CarDotsShots.H = h;
            try
            {
                cam.aspect = w / (float)h;
                if (occlusion) CarDotsShots.PlayerAO.Set(true);
                // (a picture is two requests; the first spends the draws queued by hand)
                CarDotsShots.BeforeRequest = c => { foreach (var f in drawn) if (f != null) f.DrawNow(c); Also?.Invoke(c); };
                return CarDotsShots.Render(cam, output, true);
            }
            finally
            {
                CarDotsShots.BeforeRequest = null;
                if (occlusion) CarDotsShots.PlayerAO.Restore();
                CarDotsShots.W = wasW; CarDotsShots.H = wasH;
                cam.aspect = wasAspect;
            }
        }
    }
}
