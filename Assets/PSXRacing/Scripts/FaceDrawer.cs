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
    ///
    /// THE POSE GOES IN AS VALUES (rearglass-1223; owner 12-23: "Reflections on rear windshield only seem to show on the
    /// center"). ScriptableRenderContext.SetupCameraProperties and CreateSkyboxRendererList(cam) are handed the camera,
    /// not its pose, and the context runs at the submit. CarReflections turns ONE camera six ways and submits a frame's
    /// faces together: each was drawn with the pose of the last, so the view up held the road of the view down, and the
    /// middle of a rear window, which mirrors the view up, showed asphalt. URP never leans on that call alone either:
    /// ScriptableRenderer.SetPerCameraShaderVariables writes every value into its command buffer after it, as here.
    /// </summary>
    public static class FaceDrawer
    {
        static readonly ShaderTagId TagUnlit = new ShaderTagId("SRPDefaultUnlit"), TagForward = new ShaderTagId("UniversalForward"),
                                    TagForwardOnly = new ShaderTagId("UniversalForwardOnly");

        /// <summary>Each view's own pose, lens and target size recorded with it (LAB row "facepose"). Off: read from the camera at the submit.</summary>
        public static bool OwnPose = System.Environment.GetEnvironmentVariable("PSX_FACEPOSE") != "0";

        static readonly int InvVId = Shader.PropertyToID("unity_MatrixInvV"), InvPId = Shader.PropertyToID("unity_MatrixInvP"), InvVPId = Shader.PropertyToID("unity_MatrixInvVP"),
                            W2CId = Shader.PropertyToID("unity_WorldToCamera"), C2WId = Shader.PropertyToID("unity_CameraToWorld"), EyeId = Shader.PropertyToID("_WorldSpaceCameraPos"),
                            ProjId = Shader.PropertyToID("_ProjectionParams"), ScreenId = Shader.PropertyToID("_ScreenParams"), ScaledId = Shader.PropertyToID("_ScaledScreenParams"),
                            SizeId = Shader.PropertyToID("_ScreenSize"), ZBufId = Shader.PropertyToID("_ZBufferParams"), OrthoId = Shader.PropertyToID("unity_OrthoParams");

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
            Matrix4x4 view = cam.worldToCameraMatrix, proj = cam.projectionMatrix;
            ctx.SetupCameraProperties(cam);
            cmd.SetRenderTarget(color.colorBuffer, depth.depthBuffer);
            if (OwnPose) Pose(cmd, cam, view, proj, color.width, color.height);
            cmd.ClearRenderTarget(true, true, sky ? Color.clear : CoreUtils.ConvertSRGBToActiveColorSpace(cam.backgroundColor));
            List(ctx, cmd, cam, cull, true);
            if (sky) cmd.DrawRendererList(OwnPose ? ctx.CreateSkyboxRendererList(cam, proj, view) : ctx.CreateSkyboxRendererList(cam));
            if (sky && OwnPose) cmd.SetViewProjectionMatrices(view, proj);   // (the sky's list brings its own)
            List(ctx, cmd, cam, cull, false);
            ctx.ExecuteCommandBuffer(cmd);
            cmd.Clear();
        }

        /// <summary>The camera's part of the shader globals, by value: what URP's SetPerCameraShaderVariables and SetCameraMatrices
        /// write for a camera drawing into a texture, and _ProjectionParams, which they leave to the context's call.</summary>
        static void Pose(CommandBuffer cmd, Camera cam, in Matrix4x4 view, in Matrix4x4 proj, int w, int h)
        {
            cmd.SetViewProjectionMatrices(view, proj);
            Matrix4x4 iv = view.inverse, ip = GL.GetGPUProjectionMatrix(proj, true).inverse;
            cmd.SetGlobalMatrix(InvVId, iv);
            cmd.SetGlobalMatrix(InvPId, ip);
            cmd.SetGlobalMatrix(InvVPId, iv * ip);
            var w2c = Matrix4x4.Scale(new Vector3(1f, 1f, -1f)) * view;   // (Unity's unity_WorldToCamera looks down +z)
            cmd.SetGlobalMatrix(W2CId, w2c);
            cmd.SetGlobalMatrix(C2WId, w2c.inverse);
            cmd.SetGlobalVector(EyeId, iv.GetColumn(3));
            float near = cam.nearClipPlane, far = cam.farClipPlane, z0 = 1f - far / near, z1 = far / near;
            cmd.SetGlobalVector(ProjId, new Vector4(SystemInfo.graphicsUVStartsAtTop ? -1f : 1f, near, far, 1f / far));
            var screen = new Vector4(w, h, 1f + 1f / w, 1f + 1f / h);
            cmd.SetGlobalVector(ScreenId, screen);
            cmd.SetGlobalVector(ScaledId, screen);
            cmd.SetGlobalVector(SizeId, new Vector4(w, h, 1f / w, 1f / h));
            cmd.SetGlobalVector(ZBufId, SystemInfo.usesReversedZBuffer ? new Vector4(-z0, z1 + z0, -z0 / far, (z1 + z0) / far) : new Vector4(z0, z1, z0 / far, z1 / far));
            cmd.SetGlobalVector(OrthoId, new Vector4(cam.orthographicSize * cam.aspect, cam.orthographicSize, 0f, cam.orthographic ? 1f : 0f));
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
