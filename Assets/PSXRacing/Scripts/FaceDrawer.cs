using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing
{
    /// <summary>
    /// A SMALL VIEW DRAWN INSIDE ANOTHER CAMERA'S RENDER (perf-1221; CarReflections.Direct has the measured reason):
    /// cull, the opaque list, the sky, the transparent list, into a target of the caller's - with URP's own shader
    /// tags, sorting and per-object data (DrawObjectsPass), without URP's camera setup, volumes, light clusters,
    /// render graph and final blit. No shadows, no renderer features, no post: a view that had those off anyway.
    /// It names nothing of the game's, so a test project can draw the same faces both ways and compare them.
    /// </summary>
    public static class FaceDrawer
    {
        static readonly ShaderTagId TagUnlit = new ShaderTagId("SRPDefaultUnlit"), TagForward = new ShaderTagId("UniversalForward"),
                                    TagForwardOnly = new ShaderTagId("UniversalForwardOnly");

        /// <summary>What the camera sees, as it stands now (its position, lens, mask); false when it sees nothing it could draw.</summary>
        public static bool Cull(ScriptableRenderContext ctx, Camera cam, out CullingResults cull)
        {
            if (!cam.TryGetCullingParameters(false, out var cp)) { cull = default; return false; }
            cp.cullingOptions = CullingOptions.DisablePerObjectCulling;   // as URP asks with clustered lights; no shadow casters
            cp.shadowDistance = 0f;
            cull = ctx.Cull(ref cp);
            return true;
        }

        /// <summary>Queue the culled view into <paramref name="color"/> (the camera's targetTexture must be it: the size and the
        /// way up of the camera's matrices follow it). The caller submits.</summary>
        public static void Draw(ScriptableRenderContext ctx, CommandBuffer cmd, Camera cam, in CullingResults cull, RenderTexture color, RenderTexture depth)
        {
            bool sky = cam.clearFlags == CameraClearFlags.Skybox && RenderSettings.skybox != null;
            ctx.SetupCameraProperties(cam);
            cmd.SetRenderTarget(color.colorBuffer, depth.depthBuffer);
            cmd.ClearRenderTarget(true, true, sky ? Color.clear : CoreUtils.ConvertSRGBToActiveColorSpace(cam.backgroundColor));
            List(ctx, cmd, cam, cull, true);
            if (sky) cmd.DrawRendererList(ctx.CreateSkyboxRendererList(cam));
            RimBlur.Draw(cmd, cam);
            List(ctx, cmd, cam, cull, false);
            ctx.ExecuteCommandBuffer(cmd);
            cmd.Clear();
        }

        static void List(ScriptableRenderContext ctx, CommandBuffer cmd, Camera cam, in CullingResults cull, bool opaque)
        {
            var ds = new DrawingSettings(TagUnlit, new SortingSettings(cam) { criteria = opaque ? SortingCriteria.CommonOpaque : SortingCriteria.CommonTransparent })
            {
                perObjectData = PerObjectData.Lightmaps | PerObjectData.LightProbe | PerObjectData.OcclusionProbe | PerObjectData.ShadowMask,
                enableInstancing = true, enableDynamicBatching = false, mainLightIndex = -1,
            };
            ds.SetShaderPassName(1, TagForward);
            ds.SetShaderPassName(2, TagForwardOnly);
            var p = new RendererListParams(cull, ds, new FilteringSettings(opaque ? RenderQueueRange.opaque : RenderQueueRange.transparent));
            cmd.DrawRendererList(ctx.CreateRendererList(ref p));
        }
    }
}
