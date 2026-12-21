using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing
{
    /// <summary>
    /// THE SIX VIEWS WITHOUT SIX CAMERAS (perf-1221, 2026-12-21; the owner's targets: 60 and 144 fps). Measured in
    /// the shipped PC135 in the threading mode the player runs (SplitJobs), Charlotte, race drive: one face of the
    /// panorama cost the main thread 1.1 ms, of which 0.75 ms with NOTHING drawn in it - URP's whole camera (its
    /// setup, volumes, light clusters, render graph, final blit, a submit) once a face. At his CAR REFLECT 60 FPS a
    /// steady 60 fps game draws three faces a frame, so the reflections cost the main thread as much as the view.
    ///
    /// Here the frame's faces are drawn together, by the pipeline's own primitives (cull, renderer lists, the
    /// sky), inside the watched camera's begin-rendering hook: the same renderers, the same passes
    /// (SRPDefaultUnlit, UniversalForward, UniversalForwardOnly; opaque, sky, transparent), the same 90-degree
    /// views from the same eye, the same float target URP drew them into before its blit. What changes is only who
    /// sets the camera up. The set, its eye and its schedule are CarReflections' own (ViewRatePrefs, ExtraViews).
    ///
    /// <see cref="FaceCull"/>: what a face cannot show is not sent to it. The far city (CityFar, CityProxies,
    /// CitySkyline: whole 360-degree meshes, about 0.57 M triangles in every view) stands beyond the streamed tiles,
    /// within a few degrees of the horizon, never 45 degrees up or down: the up and the down face skip it. The mesh
    /// forest sent every species' far cards to every face; a face takes the species that stand in its own frustum,
    /// the down face none (it sees the road within 1.6 m of the car's middle).
    ///
    /// LAB row "refldirect" (PSX_REFLDIRECT): live, both ways, in one drive. An exception in the hook puts the old
    /// path back for good and says so in the log.
    /// </summary>
    public partial class CarReflections
    {
        /// <summary>The faces drawn in the watched camera's own render (this file) instead of a camera request each.</summary>
        public static bool Direct = System.Environment.GetEnvironmentVariable("PSX_REFLDIRECT") == "1";
        /// <summary>With <see cref="Direct"/>: no far city in the up and down faces, the forest by what each face sees.</summary>
        public static bool FaceCull = System.Environment.GetEnvironmentVariable("PSX_REFLCULL") != "0";

        /// <summary>Checks: faces drawn this way since load, and the main-thread ms of the last frame that drew any.</summary>
        public static int DirectFaces { get; private set; }

        // a face's own forest cards ride on a layer nothing else uses (26..31, one a face of the frame), so the
        // frame's second face does not draw the first one's again
        const int FaceLayer0 = 26;
        const int FaceLayers = 0x3F << FaceLayer0;

        static readonly ShaderTagId TagUnlit = new ShaderTagId("SRPDefaultUnlit"), TagForward = new ShaderTagId("UniversalForward"),
                                    TagForwardOnly = new ShaderTagId("UniversalForwardOnly");
        static readonly int EmitWriteId = Shader.PropertyToID("_PSXEmitWrite");

        bool faceHdr;                       // the faces' format: float (Direct) or 8-bit
        RenderTexture faceDepth;            // the direct faces' one depth buffer
        readonly Material[] faceStitch = new Material[6];
        CommandBuffer directCmd;
        Transform directCar;
        Camera directView;
        int directN, directFrame = -1;
        bool directHooked;

        static bool DirectOk => Direct && Application.isPlaying && FacePath == 0;

        /// <summary>The float target URP gives an HDR camera (32 bits a pixel), where the machine has it.</summary>
        static bool WantHdrFaces => DirectOk && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB111110Float);

        void QueueDirect(Transform car, Camera view, int n)
        {
            if (!directHooked)
            {
                RenderPipelineManager.beginCameraRendering += OnBeginDirect;
                directHooked = true;
            }
            directCar = car; directView = view; directN = n; directFrame = Time.frameCount;
            PushEye(car);
        }

        void DirectRelease()
        {
            directN = 0;
            if (faceDepth != null) { faceDepth.Release(); Kill(faceDepth); faceDepth = null; }
            for (int i = 0; i < 6; i++) if (faceStitch[i] != null) { Kill(faceStitch[i]); faceStitch[i] = null; }
        }

        void DirectOff()
        {
            if (directHooked) { RenderPipelineManager.beginCameraRendering -= OnBeginDirect; directHooked = false; }
            directN = 0;
        }

        void OnBeginDirect(ScriptableRenderContext ctx, Camera cam)
        {
            if (directN <= 0 || cam != directView || directFrame != Time.frameCount) return;
            int n = directN;
            directN = 0;
            if (directCar == null || probe == null || pano == null || stitch == null) return;
            long pc = PerfClock.On ? PerfClock.Now() : 0;
            try { DrawDirect(ctx, directCar, cam, n); }
            catch (System.Exception e)
            {
                Direct = false;
                Debug.LogError("[CarReflections] the direct faces failed, the camera requests are back: " + e);
            }
            if (PerfClock.On) PerfClock.Add(PerfClock.Slot.CarReflect, pc);
        }

        void DrawDirect(ScriptableRenderContext ctx, Transform car, Camera view, int n)
        {
            if (next == 0)
            {
                setEye = car.position + car.up * EyeUp;
                Measure(car, setEye);
            }
            probe.transform.position = setEye;
            probe.clearFlags = view.clearFlags == CameraClearFlags.Depth || view.clearFlags == CameraClearFlags.Nothing
                ? CameraClearFlags.Skybox : view.clearFlags;
            probe.backgroundColor = view.backgroundColor;
            int mask = view.cullingMask & ~((1 << 5) | (1 << NoReflectLayer)) & ~MaskOut & ~FaceLayers;   // no UI, no weather (as RenderAround)
            probe.farClipPlane = FarOverride > 0f ? FarOverride : FarM;
            if (faceDepth == null)
            {
                faceDepth = new RenderTexture(faceRes, faceRes, 32, RenderTextureFormat.Depth) { name = "EnvFaceDepth", hideFlags = HideFlags.HideAndDontSave };
                faceDepth.Create();
            }
            directCmd ??= new CommandBuffer { name = "Car reflection faces" };

            // the watched car is not in its own reflection (as RenderAround: all of it as it is now)
            car.GetComponentsInChildren(false, hidden);
            hiddenWas.Clear();
            for (int i = 0; i < hidden.Count; i++) { hiddenWas.Add(hidden[i].forceRenderingOff); hidden[i].forceRenderingOff = true; }

            // the shader globals a camera of its own would have had: the cheap water (no scene copies), no emitter mask
            WaterLook.Push(probe);
            float emitWas = Shader.GetGlobalFloat(EmitWriteId);
            Shader.SetGlobalFloat(EmitWriteId, 0f);

            bool far = FaceCull && FindFarCity();
            bool sky = probe.clearFlags == CameraClearFlags.Skybox && RenderSettings.skybox != null;
            var cmd = directCmd;
            cmd.Clear();
            bool whole = false;
            for (int k = 0; k < n && !whole; k++)
            {
                int i = next; next = (next + 1) % 6;
                bool down = i == 3, polar = i == 2 || down;
                probe.transform.rotation = FaceRot[i];
                probe.targetTexture = faces[i];       // (its size and its way up go into the camera's matrices)
                int layer = FaceLayer0 + k;
                probe.cullingMask = mask | (1 << layer);
                if (!(FaceCull && down)) MeshForest.EmitFace(probe, layer, k == 0);
                if (probe.TryGetCullingParameters(false, out var cp))
                {
                    cp.cullingOptions = CullingOptions.DisablePerObjectCulling;   // as URP asks with clustered lights; no shadow casters
                    cp.shadowDistance = 0f;
                    if (far && polar) for (int r = 0; r < farCity.Count; r++) if (farCity[r] != null) farCity[r].forceRenderingOff = true;
                    var cull = ctx.Cull(ref cp);
                    if (far && polar) for (int r = 0; r < farCity.Count; r++) if (farCity[r] != null) farCity[r].forceRenderingOff = false;

                    ctx.SetupCameraProperties(probe);
                    cmd.SetRenderTarget(faces[i].colorBuffer, faceDepth.depthBuffer);
                    cmd.ClearRenderTarget(true, true, sky ? Color.clear : CoreUtils.ConvertSRGBToActiveColorSpace(probe.backgroundColor));
                    DrawList(ctx, cmd, cull, true);
                    if (sky) cmd.DrawRendererList(ctx.CreateSkyboxRendererList(probe));
                    DrawList(ctx, cmd, cull, false);
                    ctx.ExecuteCommandBuffer(cmd);
                    cmd.Clear();
                }
                drawn++;
                DirectFaces++;
                whole = next == 0;
            }
            probe.targetTexture = null;
            probe.cullingMask = mask;

            for (int i = 0; i < hidden.Count; i++)
                if (hidden[i] != null) hidden[i].forceRenderingOff = hiddenWas[i];

            if (whole)
            {
                for (int i = 0; i < 6; i++)
                {
                    var m = faceStitch[i];
                    if (m == null)
                    {
                        m = faceStitch[i] = new Material(stitch.shader) { hideFlags = HideFlags.HideAndDontSave };
                        m.SetVector(FaceFId, FaceRot[i] * Vector3.forward);
                        m.SetVector(FaceRId, FaceRot[i] * Vector3.right);
                        m.SetVector(FaceUId, FaceRot[i] * Vector3.up);
                    }
                    m.SetTexture(FaceTexId, faces[i]);
                    cmd.Blit((Texture)null, new RenderTargetIdentifier(pano), m);
                }
                cmd.GenerateMips(pano);
                ctx.ExecuteCommandBuffer(cmd);
                cmd.Clear();
            }
            // drawn now, under the globals set above; the watched view's own follow
            ctx.Submit();
            Shader.SetGlobalFloat(EmitWriteId, emitWas);
            WaterLook.Push(view);
            if (!whole) return;
            Shader.SetGlobalTexture(EnvPanoId, pano);
            Shader.SetGlobalFloat(EnvLodBiasId, Mathf.Log(pano.width / 512f, 2f));
            Shader.SetGlobalVector(EnvRad0Id, new Vector4(radius[0], radius[1], radius[2], radius[3]));
            Shader.SetGlobalVector(EnvRad1Id, new Vector4(radius[4], radius[5], radius[6], radius[7]));
            Shader.SetGlobalFloat(EnvOnId, 1f);
            PushEye(car);
        }

        void DrawList(ScriptableRenderContext ctx, CommandBuffer cmd, CullingResults cull, bool opaque)
        {
            var ds = new DrawingSettings(TagUnlit, new SortingSettings(probe) { criteria = opaque ? SortingCriteria.CommonOpaque : SortingCriteria.CommonTransparent })
            {
                perObjectData = PerObjectData.Lightmaps | PerObjectData.LightProbe | PerObjectData.OcclusionProbe | PerObjectData.ShadowMask,
                enableInstancing = true, enableDynamicBatching = false, mainLightIndex = -1,
            };
            ds.SetShaderPassName(1, TagForward);
            ds.SetShaderPassName(2, TagForwardOnly);
            var p = new RendererListParams(cull, ds, new FilteringSettings(opaque ? RenderQueueRange.opaque : RenderQueueRange.transparent));
            cmd.DrawRendererList(ctx.CreateRendererList(ref p));
        }

        // ---- the far city: beyond the streamed tiles, so never in the up or the down face ----
        static readonly List<MeshRenderer> farCity = new List<MeshRenderer>(), farFound = new List<MeshRenderer>();
        static City.CityWorld farOf;
        static float farNext;

        /// <summary>The far city's renderers (asked again once a second); false where there is none, or while so
        /// few tiles stand that a far copy may be near.</summary>
        static bool FindFarCity()
        {
            var w = City.CityWorld.Active;
            if (w == null) { farCity.Clear(); farOf = null; return false; }
            if (w != farOf || Time.unscaledTime >= farNext)
            {
                farOf = w;
                farNext = Time.unscaledTime + 1f;
                farCity.Clear();
                AddFar(w.Far);
                AddFar(w.Proxies);
                AddFar(w.Skyline);
            }
            return farCity.Count > 0 && w.LiveTiles >= 25;
        }

        static void AddFar(Component c)
        {
            if (c == null) return;
            c.GetComponentsInChildren(true, farFound);
            farCity.AddRange(farFound);
        }
    }
}
