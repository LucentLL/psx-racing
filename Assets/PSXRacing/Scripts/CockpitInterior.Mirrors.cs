using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing
{
    /// <summary>
    /// THE MIRRORS WITHOUT A CAMERA EACH (perf-1221, 2026-12-21; CarReflections.Direct has the measured reason: 0.75 ms
    /// of main thread a camera with nothing drawn in it). At the owner's settings - rear-view, driver's and passenger's
    /// mirror at 60 FPS - the cockpit drew up to three more whole URP cameras a frame, on top of the paint's faces.
    /// Here a mirror that is due is drawn by FaceDrawer at the head of the driver's own render, into the same texture
    /// and depth, from the same camera pose, lens, mask and layer distances. What its own render did round it is done
    /// round it here, by the same code: the cabin hidden, the shell cut whole for the rear-view and whole for the door
    /// mirrors (OnBeginCamera / OnEndCamera), a wreck's cabin by distance (DamageCabin.ForCamera), the forest's far
    /// cards (MeshForest), the cheap water (WaterLook). Each mirror is submitted before the next: those are globals.
    ///
    /// LAB row "mirrorsfast" (PSX_MIRRORDIRECT): live. Off, nothing here runs.
    /// </summary>
    public partial class CockpitInterior
    {
        public static bool MirrorsDirect = System.Environment.GetEnvironmentVariable("PSX_MIRRORDIRECT") == "1";
        /// <summary>Checks: mirrors drawn this way since load.</summary>
        public static int MirrorsDrawn { get; private set; }

        static readonly int EmitWriteId = Shader.PropertyToID("_PSXEmitWrite");
        bool rearDue;
        CommandBuffer mirrorCmd;
        System.Action<Camera, RenderTexture> drawDoor;
        ScriptableRenderContext mirrorCtx;

        /// <summary>The mirrors due this frame, at the head of the driver's render.</summary>
        void DrawMirrors(ScriptableRenderContext ctx, Camera driverCam)
        {
            bool any = rearDue || (doors != null && doors.AnyDue);
            if (!any) return;
            float emitWas = Shader.GetGlobalFloat(EmitWriteId);
            try
            {
                Shader.SetGlobalFloat(EmitWriteId, 0f);
                if (rearDue && mirrorCam != null && mirrorRT != null) DrawMirror(ctx, mirrorCam, mirrorRT);
                if (doors != null)
                {
                    mirrorCtx = ctx;
                    drawDoor ??= (c, rt) => DrawMirror(mirrorCtx, c, rt);
                    doors.DrawDue(drawDoor);
                }
            }
            catch (System.Exception e)
            {
                MirrorsDirect = false;
                if (shellHidden) HideShell(false);
                Debug.LogError("[CockpitInterior] the direct mirrors failed, their cameras are back: " + e);
            }
            rearDue = false;
            Shader.SetGlobalFloat(EmitWriteId, emitWas);
            DamageCabin.ForCamera(driverCam);
            WaterLook.Push(driverCam);
        }

        void DrawMirror(ScriptableRenderContext ctx, Camera cam, RenderTexture rt)
        {
            mirrorCmd ??= new CommandBuffer { name = "Mirror" };
            mirrorCmd.Clear();
            OnBeginCamera(ctx, cam);
            DamageCabin.ForCamera(cam);
            WaterLook.Push(cam);
            MeshForest.EmitMirror(cam);
            City.CityPropKit.EmitView(cam, 0);
            if (FaceDrawer.Cull(ctx, cam, out var cull))
            {
                FaceDrawer.Draw(ctx, mirrorCmd, cam, cull, rt, rt);
                ctx.Submit();
                MirrorsDrawn++;
            }
            OnEndCamera(ctx, cam);
        }
    }
}
