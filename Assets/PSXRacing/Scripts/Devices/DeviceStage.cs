using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using PSXRacing.LifeSim;

namespace PSXRacing.Devices
{
    /// <summary>
    /// THE DEVICE STAGE (owner, 2026-12-15): a modelled device as a still life
    /// - on a plain desk top, against a dark quiet backdrop, no room - with one
    /// of the game's menus live on its screen. It knows nothing about the
    /// menu: it is handed an <see cref="IScreenDevice"/> and a canvas.
    ///
    ///  - THE FRAME. The camera stands at the device's own use pose and the
    ///    field of view is chosen for the window's shape, so the screen's
    ///    whole face plus <see cref="IScreenDevice.BezelMargin"/> of housing
    ///    just fits: the picture is as large as the window allows with the
    ///    bezel still showing all round. Framed again when the window changes.
    ///  - THE MOVE IN. From the device's rest pose, <see cref="MoveSeconds"/>
    ///    long, once, on the way in; any input ends it. Nothing else moves.
    ///  - THE WAY BACK that does not depend on the screen: one button in the
    ///    window's corner (a click or a tap), clear of the picture.
    ///  - ITS OWN LIGHT. The stage's meshes and lamps are on a rendering layer
    ///    of their own, so the showroom's lamp does not light the device and
    ///    the stage's lamps light nothing else. The scene's ambient, sun and
    ///    reflection are borrowed while the stage is up and put back after.
    ///
    /// Built on first use, kept (hidden) between uses. Works outside play mode
    /// too, where a tool renders it by hand (<see cref="RenderNow"/>).
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed partial class DeviceStage : MonoBehaviour
    {
        /// <summary>The stage's own layer (unnamed in the project: no other camera is asked to draw it).</summary>
        public const int Layer = 29;
        /// <summary>The stage's rendering layer for light ("Light Layer 7").</summary>
        public const uint LightLayer = 1u << 7;
        /// <summary>Where the stage stands: clear of the showroom's rig (y -2000) and the feed's camera (y -4096).</summary>
        public static readonly Vector3 Origin = new Vector3(0f, 64f, 0f);
        public const float MoveSeconds = 0.5f;
        /// <summary>The move in is over this long after its first frame, whatever the frame rate.</summary>
        public const float MoveLimit = 0.6f;
        static readonly Color Backdrop = new Color(0.028f, 0.031f, 0.040f, 1f);

        IScreenDevice device;
        Camera cam;
        Light key, fill;
        Canvas chrome;
        Button backButton;
        Action onBack;
        Cubemap studio;
        Material deskMat;
        Mesh deskMesh;
        GameObject deskTop;
        /// <summary>LAB "pcroom": the desk around the computer (PcRoom), in place of the plain desk top in the dark.</summary>
        PcRoom room;
        bool roomOn, roomTried, shop;
        bool up;
        float moveStart = -1f, moveClock;
        Vector3 usePos, restPos;
        Quaternion useRot, restRot;
        float useFov = 30f, restFov = 51f;
        Vector2Int framedFor;
        readonly List<Vector3> face = new List<Vector3>();

        // what the scene had before the stage borrowed it
        bool borrowed;
        AmbientMode ambientModeWas;
        Color ambientSkyWas, ambientEquatorWas, ambientGroundWas;
        Light sunWas;
        DefaultReflectionMode reflectionModeWas;
        Texture reflectionWas;
        float reflectionIntensityWas;

        public IScreenDevice Device => device;
        public Camera Camera => cam;
        public Canvas Chrome => chrome;
        public bool Up => up;
        public bool Moving => moveStart >= 0f;
        public float UseFov => useFov;
        /// <summary>Over a drive's own cameras; the last of them, OutputCamera, is at 50.</summary>
        public const float ShopDepth = 80f;

        /// <summary>Build the still life round a device. Null when the device is.</summary>
        /// <param name="shop">The machine on Tony's counter: the same device, another room round it, over the town's own HUD.</param>
        public static DeviceStage Build(Transform parent, string deviceId, bool shop = false)
        {
            var go = new GameObject("DeviceStage");
            go.transform.SetParent(parent, false);
            go.transform.position = Origin;
            go.transform.rotation = Quaternion.identity;
            var dev = ScreenDevices.Create(deviceId, go.transform);
            if (dev == null)
            {
                Kill(go);
                return null;
            }
            var stage = go.AddComponent<DeviceStage>();
            stage.device = dev;
            stage.shop = shop;
            stage.BuildSet();
            go.SetActive(false);
            return stage;
        }

        static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        // ------------------------------------------------------------------
        //  the set: a desk top, two lamps, a camera
        // ------------------------------------------------------------------
        void BuildSet()
        {
            device.Root.transform.localPosition = Vector3.zero;
            device.Root.transform.localRotation = Quaternion.identity;

            // The desk top: plain, dark, a little sheen. Its top face is the device's table plane (y = 0).
            var desk = deskTop = new GameObject("DeskTop");
            desk.transform.SetParent(transform, false);
            deskMesh = Slab(new Vector3(-0.78f, -0.036f, -0.50f), new Vector3(0.86f, 0f, 0.62f));
            desk.AddComponent<MeshFilter>().sharedMesh = deskMesh;
            var dr = desk.AddComponent<MeshRenderer>();
            var lit = device.PlainLit;
            if (lit != null)
            {
                deskMat = new Material(lit) { name = "DeviceDesk" };
                var wood = new Color(0.150f, 0.098f, 0.066f, 1f);
                if (deskMat.HasProperty("_BaseColor")) deskMat.SetColor("_BaseColor", wood);
                if (deskMat.HasProperty("_Color")) deskMat.SetColor("_Color", wood);
                if (deskMat.HasProperty("_Smoothness")) deskMat.SetFloat("_Smoothness", 0.34f);
                dr.sharedMaterial = deskMat;
            }
            dr.shadowCastingMode = ShadowCastingMode.Off;
            dr.receiveShadows = true;

            key = Lamp("StageKey", Quaternion.Euler(52f, 32f, 0f), new Color(1f, 0.955f, 0.89f), 0.90f, true);
            fill = Lamp("StageFill", Quaternion.Euler(18f, -58f, 0f), new Color(0.72f, 0.80f, 1f), 0.28f, false);

            var camGo = new GameObject("DeviceCamera");
            camGo.transform.SetParent(transform, false);
            cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Backdrop;
            cam.cullingMask = 1 << Layer;
            cam.nearClipPlane = 0.01f;
            cam.farClipPlane = 3f;
            // Tony's machine stands in the town, whose window is wiped black at depth 50 before the picture is laid on it (the builder's
            // OutputCamera): drawn before that, the machine was wiped away with it (owner 12-30: "Today's Orders is blank").
            cam.depth = shop ? ShopDepth : 5f;
            cam.allowHDR = false;
            cam.useOcclusionCulling = false;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false;
            data.renderShadows = true;
            data.requiresColorOption = CameraOverrideOption.Off;

            foreach (var t in GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
            foreach (var r in GetComponentsInChildren<Renderer>(true)) r.renderingLayerMask = LightLayer;

            studio = StudioCube();
        }

        /// <summary>The room as its LAB row says: built the first time it is wanted, hidden when it is not.</summary>
        void SetRoom()
        {
            bool want = PcRoom.On && device != null && device.Id == "pc";
            if (room != null && !shop && room.Set != DeskSet.On)   // LAB "deskset" flipped: another desk
            {
                room.Dispose();
                room = null;
                roomTried = roomOn = false;
                ClearSpots();
            }
            if (want && room == null && !roomTried) { roomTried = true; room = PcRoom.Build(transform, device.PlainLit, shop); }
            want &= room != null;
            if (want != roomOn)
            {
                roomOn = want;
                framedFor = Vector2Int.zero;
                room?.Show(want);
                if (deskTop != null) deskTop.SetActive(!want);
            }
            if (roomOn) room.Write();
        }

        /// <summary>What a page has changed (an order taken, a sheet printed) stands on the notes and in the printer too, while he sits there.</summary>
        public void Rewrite() { if (up && roomOn && room != null) room.Write(); }

        Light Lamp(string name, Quaternion rot, Color c, float intensity, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localRotation = rot;
            var l = go.AddComponent<Light>();
            l.type = LightType.Directional;
            l.color = c;
            l.intensity = intensity;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            l.shadowStrength = 0.72f;
            l.cullingMask = 1 << Layer;
            var data = l.GetUniversalAdditionalLightData();
            data.renderingLayers = LightLayer;
            return l;
        }

        /// <summary>A box between two corners, flat shaded.</summary>
        static Mesh Slab(Vector3 a, Vector3 b)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var tri = new List<int>();
            void Quad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 normal)
            {
                int i = v.Count;
                v.Add(p0); v.Add(p1); v.Add(p2); v.Add(p3);
                for (int k = 0; k < 4; k++) n.Add(normal);
                tri.Add(i); tri.Add(i + 1); tri.Add(i + 2); tri.Add(i); tri.Add(i + 2); tri.Add(i + 3);
            }
            Vector3 P(float x, float y, float z) => new Vector3(x, y, z);
            Quad(P(a.x, b.y, a.z), P(a.x, b.y, b.z), P(b.x, b.y, b.z), P(b.x, b.y, a.z), Vector3.up);
            Quad(P(a.x, a.y, a.z), P(b.x, a.y, a.z), P(b.x, a.y, b.z), P(a.x, a.y, b.z), Vector3.down);
            Quad(P(a.x, a.y, a.z), P(a.x, b.y, a.z), P(b.x, b.y, a.z), P(b.x, a.y, a.z), Vector3.back);
            Quad(P(b.x, a.y, b.z), P(b.x, b.y, b.z), P(a.x, b.y, b.z), P(a.x, a.y, b.z), Vector3.forward);
            Quad(P(a.x, a.y, b.z), P(a.x, b.y, b.z), P(a.x, b.y, a.z), P(a.x, a.y, a.z), Vector3.left);
            Quad(P(b.x, a.y, a.z), P(b.x, b.y, a.z), P(b.x, b.y, b.z), P(b.x, a.y, b.z), Vector3.right);
            var m = new Mesh { name = "DeviceDeskTop", hideFlags = HideFlags.DontSave };
            m.SetVertices(v);
            m.SetNormals(n);
            m.SetTriangles(tri, 0);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>What the glossy parts reflect: a dark studio with one soft box overhead. 16 texels a face.</summary>
        static Cubemap StudioCube()
        {
            const int N = 16;
            var cube = new Cubemap(N, TextureFormat.RGBA32, false) { name = "DeviceStudio", hideFlags = HideFlags.DontSave };
            var px = new Color[N * N];
            foreach (CubemapFace f in new[] { CubemapFace.PositiveX, CubemapFace.NegativeX, CubemapFace.PositiveY,
                                              CubemapFace.NegativeY, CubemapFace.PositiveZ, CubemapFace.NegativeZ })
            {
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        float u = (x + 0.5f) / N * 2f - 1f, w = (y + 0.5f) / N * 2f - 1f;
                        float g;
                        if (f == CubemapFace.PositiveY) g = 0.10f + 0.62f * Mathf.Clamp01(1f - (u * u + w * w) * 0.9f);
                        else if (f == CubemapFace.NegativeY) g = 0.035f;
                        else g = Mathf.Lerp(0.10f, 0.045f, y / (float)(N - 1));   // a side wall: lighter toward the top (row 0)
                        px[y * N + x] = new Color(g, g * 1.02f, g * 1.07f, 1f);
                    }
                cube.SetPixels(px, f);
            }
            cube.Apply(false, false);
            return cube;
        }

        // ------------------------------------------------------------------
        //  in and out
        // ------------------------------------------------------------------

        /// <summary>
        /// Show the stage with this canvas on the device's screen.
        /// <paramref name="moveIn"/>: the short move from the rest pose (play mode only).
        /// <paramref name="backLabel"/> / <paramref name="back"/>: the corner button, the way back that is not on the screen.
        /// </summary>
        public void Enter(Canvas canvas, float designHeight, bool moveIn, string backLabel, Action back, bool leaned = false)
        {
            if (device == null || canvas == null) return;
            // The scene's light is read BEFORE the stage's lamps are lit: with no sun named, the scene's
            // "sun" is its brightest lamp, and once lit that would be the stage's own key.
            Borrow();
            gameObject.SetActive(true);
            cam.enabled = true;
            Physics.SyncTransforms();
            onBack = back;
            BuildChrome(backLabel);
            device.SetControls(false);
            if (!device.Connected) device.Connect(canvas, cam, designHeight);
            up = true;
            framedFor = Vector2Int.zero;
            SetRoom();
            desk = leaned && CanLean;
            Frame();
            if (moveIn && !desk && Application.isPlaying)
            {
                // The clock starts with the move's first frame (the model's first load is a long frame before it),
                // and a slow frame moves the camera a twentieth of a second at most.
                moveStart = 0f;
                moveClock = 0f;
                fromPos = CanLean ? deskPos : restPos;
                fromRot = CanLean ? deskRot : restRot;
                fromFov = CanLean ? deskFov : restFov;
                cam.transform.SetPositionAndRotation(fromPos, fromRot);
                cam.fieldOfView = fromFov;
                PlaceSpots();
            }
            else Snap();
        }

        /// <summary>Take the canvas off the screen and hide the stage. The scene gets its light back.</summary>
        public void Leave()
        {
            if (device != null) device.Disconnect();
            GiveBack();
            up = false;
            desk = false;
            moveStart = -1f;
            if (cam != null) cam.enabled = false;
            if (chrome != null) chrome.gameObject.SetActive(false);
            gameObject.SetActive(false);
        }

        void Borrow()
        {
            if (borrowed) return;
            borrowed = true;
            ambientModeWas = RenderSettings.ambientMode;
            ambientSkyWas = RenderSettings.ambientSkyColor;
            ambientEquatorWas = RenderSettings.ambientEquatorColor;
            ambientGroundWas = RenderSettings.ambientGroundColor;
            sunWas = RenderSettings.sun;
            reflectionModeWas = RenderSettings.defaultReflectionMode;
            reflectionWas = RenderSettings.customReflectionTexture;
            reflectionIntensityWas = RenderSettings.reflectionIntensity;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.220f, 0.228f, 0.255f);
            RenderSettings.ambientEquatorColor = new Color(0.130f, 0.132f, 0.148f);
            RenderSettings.ambientGroundColor = new Color(0.060f, 0.050f, 0.042f);
            RenderSettings.sun = key;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = studio;
            RenderSettings.reflectionIntensity = 1f;
        }

        void GiveBack()
        {
            if (!borrowed) return;
            borrowed = false;
            RenderSettings.ambientMode = ambientModeWas;
            RenderSettings.ambientSkyColor = ambientSkyWas;
            RenderSettings.ambientEquatorColor = ambientEquatorWas;
            RenderSettings.ambientGroundColor = ambientGroundWas;
            RenderSettings.sun = sunWas;
            // (the texture first: giving the scene a reflection texture can change the mode by itself)
            RenderSettings.customReflectionTexture = reflectionWas;
            RenderSettings.reflectionIntensity = reflectionIntensityWas;
            RenderSettings.defaultReflectionMode = reflectionModeWas;
        }

        void OnDisable()
        {
            // (a scene unloading under the stage: the canvas and the scene's light go back first)
            if (up && device != null) device.Disconnect();
            GiveBack();
            up = false;
        }

        void OnDestroy()
        {
            room?.Dispose();
            Kill(studio);
            Kill(deskMat);
            Kill(deskMesh);
        }

        void BuildChrome(string backLabel)
        {
            if (chrome == null)
            {
                // The house menu's own sorting order: whatever draws over the house menu draws over this too.
                chrome = MenuKit.Canvas(transform, "DeviceChrome", shop ? Town.ShopScreen.Order : 10);
                backButton = MenuKit.Button(chrome.transform, backLabel, new Vector2(0f, 1f), new Vector2(14f, -10f),
                    new Vector2(150f, 44f), () => onBack?.Invoke(), MenuKit.MinLabelSize);
                backButton.gameObject.name = "Btn_device_back";
                // Not a pad stop: a pad's way back is B, and the cursor stays on the screen.
                var nav = backButton.navigation;
                nav.mode = Navigation.Mode.None;
                backButton.navigation = nav;
            }
            else
            {
                var t = backButton.GetComponentInChildren<Text>();
                if (t != null) t.text = backLabel;
            }
            backWord = backLabel;
            chrome.gameObject.SetActive(true);
        }

        string backWord = "";

        /// <summary>The corner button with its word, or as an arrow alone.</summary>
        void SetBack(bool word)
        {
            var rt = (RectTransform)backButton.transform;
            float bw = word ? 150f : 48f;
            if (Mathf.Abs(rt.sizeDelta.x - bw) > 0.5f) rt.sizeDelta = new Vector2(bw, rt.sizeDelta.y);
            var t = backButton.GetComponentInChildren<Text>();
            if (t != null) t.text = word ? backWord : "<";
        }

        // ------------------------------------------------------------------
        //  the frame
        // ------------------------------------------------------------------

        /// <summary>
        /// Choose the use pose's field of view for the camera's shape now: the
        /// screen's whole face and the bezel margin round it just fit, whichever
        /// of height and width binds. The camera keeps the device's own
        /// position and is turned the little it takes to centre the face.
        /// </summary>
        public void Frame()
        {
            if (device == null || cam == null) return;
            int w = Mathf.Max(1, cam.pixelWidth), h = Mathf.Max(1, cam.pixelHeight);
            framedFor = new Vector2Int(w, h);
            float aspect = w / (float)h;
            device.RestPose(aspect, out restPos, out restRot, out restFov);
            device.UsePose(out usePos, out var rot);
            face.Clear();
            device.FacePoints(face);
            float tanH = 0.2f, tanV = 0.15f;
            for (int pass = 0; pass < 3; pass++)
            {
                var inv = Quaternion.Inverse(rot);
                float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue, zSum = 0f;
                int n = 0;
                for (int i = 0; i < face.Count; i++)
                {
                    var v = inv * (face[i] - usePos);
                    if (v.z < 0.02f) continue;
                    float tx = v.x / v.z, ty = v.y / v.z;
                    if (tx < minX) minX = tx;
                    if (tx > maxX) maxX = tx;
                    if (ty < minY) minY = ty;
                    if (ty > maxY) maxY = ty;
                    zSum += v.z;
                    n++;
                }
                if (n == 0) break;
                if (pass < 2)
                {
                    float cx = (minX + maxX) * 0.5f, cy = (minY + maxY) * 0.5f;
                    rot = rot * Quaternion.Euler(-Mathf.Atan(cy) * Mathf.Rad2Deg, Mathf.Atan(cx) * Mathf.Rad2Deg, 0f);
                }
                else
                {
                    float m = (roomOn ? PcRoom.MarginFor(h) : device.BezelMargin) / Mathf.Max(0.05f, zSum / n);
                    tanH = (maxX - minX) * 0.5f + m;
                    tanV = (maxY - minY) * 0.5f + m;
                }
            }
            useRot = rot;
            float need = Mathf.Max(tanV, tanH / aspect);
            // The corner button stands beside the screen's face: with its word where there is room, as an arrow on a
            // squarer window, and there the face gives way until the arrow is clear of it (or the button has the
            // strip above the face, on a window higher than wide).
            if (backButton != null)
            {
                // (pixels of the chrome per unit; the chrome is laid out for the window)
                float px = h / MenuKit.DesignHeight, side = (w - h * tanH / need) * 0.5f, above = (h - h * tanV / need) * 0.5f;
                bool word = side >= (14f + 150f + 6f) * px || above >= (10f + 44f + 6f) * px;
                SetBack(word);
                float bw = (14f + 48f + 6f) * px;
                if (!word && side < bw) need = Mathf.Max(need, tanH * h / Mathf.Max(1f, w - 2f * bw));
            }
            useFov = Mathf.Clamp(2f * Mathf.Atan(need) * Mathf.Rad2Deg, 6f, 80f);
            if (roomOn) room.Fit(usePos, useRot, need * aspect, need);
            FrameDesk(aspect);
            if (roomOn) room.Hang(deskPos, deskRot, Mathf.Tan(deskFov * 0.5f * Mathf.Deg2Rad));
            if (!Moving) Snap();
        }

        void Snap()
        {
            moveStart = -1f;
            cam.transform.SetPositionAndRotation(desk ? deskPos : usePos, desk ? deskRot : useRot);
            cam.fieldOfView = desk ? deskFov : useFov;
            PlaceSpots();
        }

        void Update()
        {
            if (!up || cam == null) return;
            if (PcRoom.On != roomOn || room != null && !shop && room.Set != DeskSet.On) SetRoom();
            if (roomOn) { room.Tick(); TickSpots(); }
            if (cam.pixelWidth != framedFor.x || cam.pixelHeight != framedFor.y) Frame();
            if (moveStart < 0f) return;
            if (moveStart == 0f) moveStart = Time.unscaledTime;
            else moveClock += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            float t = moveClock / MoveSeconds;
            if (t >= 1f || Time.unscaledTime - moveStart >= MoveLimit || (moveClock > 0.04f && AnyInput())) { Snap(); Arrived?.Invoke(); return; }
            float e = t * t * (3f - 2f * t);
            cam.transform.SetPositionAndRotation(Vector3.Lerp(fromPos, desk ? deskPos : usePos, e), Quaternion.Slerp(fromRot, desk ? deskRot : useRot, e));
            cam.fieldOfView = Mathf.Lerp(fromFov, desk ? deskFov : useFov, e);
        }

        static bool AnyInput()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.anyKey.wasPressedThisFrame) return true;
            var pad = Gamepad.current;
            if (pad != null)
            {
                if (pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame || pad.buttonWest.wasPressedThisFrame ||
                    pad.buttonNorth.wasPressedThisFrame || pad.startButton.wasPressedThisFrame ||
                    pad.leftShoulder.wasPressedThisFrame || pad.rightShoulder.wasPressedThisFrame) return true;
                if (pad.dpad.ReadValue().sqrMagnitude > 0.25f || pad.leftStick.ReadValue().sqrMagnitude > 0.25f) return true;
            }
            var mouse = Mouse.current;
            if (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame ||
                                  mouse.scroll.ReadValue().y != 0f)) return true;
            var ts = Touchscreen.current;
            return ts != null && ts.primaryTouch.press.wasPressedThisFrame;
        }

        // ------------------------------------------------------------------
        //  measuring: where the picture is on the window
        // ------------------------------------------------------------------

        /// <summary>The ray through a window pixel, by the camera's own field of view and shape (the same
        /// in and out of play mode, and for a camera that draws into a texture of any size).</summary>
        public Ray PixelRay(Vector2 px)
        {
            var r = cam.pixelRect;
            float w = Mathf.Max(1f, r.width), h = Mathf.Max(1f, r.height);
            float tanV = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), tanH = tanV * (w / h);
            var d = new Vector3(((px.x - r.xMin) / w * 2f - 1f) * tanH, ((px.y - r.yMin) / h * 2f - 1f) * tanV, 1f);
            return new Ray(cam.transform.position, cam.transform.rotation * d.normalized);
        }

        /// <summary>The window pixel a world point is drawn at (the inverse of <see cref="PixelRay"/>).</summary>
        public Vector2 WorldToPixel(Vector3 world)
        {
            var r = cam.pixelRect;
            float w = Mathf.Max(1f, r.width), h = Mathf.Max(1f, r.height);
            float tanV = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), tanH = tanV * (w / h);
            var v = Quaternion.Inverse(cam.transform.rotation) * (world - cam.transform.position);
            float z = Mathf.Max(1e-4f, v.z);
            return new Vector2(r.xMin + (v.x / z / tanH * 0.5f + 0.5f) * w, r.yMin + (v.y / z / tanV * 0.5f + 0.5f) * h);
        }

        /// <summary>The picture point under a window pixel. A ray that runs exactly along an edge between two of
        /// the glass's triangles can slip between them (the mesh's centre line is such an edge): a miss is asked
        /// again a third of a pixel away before it is believed.</summary>
        bool UvUnder(Vector2 px, out Vector2 uv)
        {
            if (device.ScreenUV(PixelRay(px), out uv)) return true;
            if (device.ScreenUV(PixelRay(px + new Vector2(0.31f, 0.17f)), out uv)) return true;
            return device.ScreenUV(PixelRay(px + new Vector2(-0.23f, 0.29f)), out uv);
        }

        /// <summary>The window pixel where a point of the picture is drawn (uv from the bottom left). False when the screen is not in view.</summary>
        public bool UvToScreen(Vector2 uv, out Vector2 px)
        {
            px = default;
            if (device == null || cam == null) return false;
            face.Clear();
            device.FacePoints(face);
            if (face.Count == 0) return false;
            var c = Vector3.zero;
            for (int i = 0; i < face.Count; i++) c += face[i];
            Vector2 p = WorldToPixel(c / face.Count);
            const float H = 2f;
            for (int it = 0; it < 24; it++)
            {
                if (!UvUnder(p, out var u0)) return false;
                var err = uv - u0;
                if (err.sqrMagnitude < 2.5e-8f) { px = p; return true; }
                if (!UvUnder(p + new Vector2(H, 0f), out var ux) || !UvUnder(p + new Vector2(0f, H), out var uy)) return false;
                Vector2 jx = (ux - u0) / H, jy = (uy - u0) / H;
                float det = jx.x * jy.y - jy.x * jx.y;
                if (Mathf.Abs(det) < 1e-12f) return false;
                var step = new Vector2((err.x * jy.y - jy.x * err.y) / det, (jx.x * err.y - err.x * jx.y) / det);
                // (a picture that fills the glass has its edge next to the glass's: a step past it is halved till it lands)
                for (int half = 0; half < 8 && (!UvUnder(p + step, out _) || !UvUnder(p + step + new Vector2(H, H), out _)); half++) step *= 0.5f;
                p += step;
            }
            px = p;
            return UvUnder(p, out var uf) && (uv - uf).sqrMagnitude < 4e-6f;
        }

        /// <summary>
        /// The picture on the window, in pixels: its width along its middle row,
        /// its height up its middle column, and the box round its four corners.
        /// </summary>
        public bool PictureOnWindow(out float width, out float height, out Rect box)
        {
            width = height = 0f;
            box = default;
            const float E = 0.0015f;   // (a hair inside: at the very edge the glass's own curve can hide the point asked for)
            if (!UvToScreen(new Vector2(E, 0.5f), out var l) || !UvToScreen(new Vector2(1f - E, 0.5f), out var r) ||
                !UvToScreen(new Vector2(0.5f, E), out var b) || !UvToScreen(new Vector2(0.5f, 1f - E), out var t)) return false;
            width = Vector2.Distance(l, r) / (1f - 2f * E);
            height = Vector2.Distance(b, t) / (1f - 2f * E);
            float x0 = Mathf.Min(l.x, r.x), x1 = Mathf.Max(l.x, r.x), y0 = Mathf.Min(b.y, t.y), y1 = Mathf.Max(b.y, t.y);
            foreach (var uv in new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) })
                if (UvToScreen(uv, out var p))
                {
                    x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x);
                    y0 = Mathf.Min(y0, p.y); y1 = Mathf.Max(y1, p.y);
                }
            box = Rect.MinMaxRect(x0, y0, x1, y1);
            return true;
        }

        /// <summary>The corner button's rectangle on the window, in pixels (it must stay clear of the picture).</summary>
        public Rect BackButtonOnWindow()
        {
            if (backButton == null) return default;
            Canvas.ForceUpdateCanvases();
            var c = new Vector3[4];
            ((RectTransform)backButton.transform).GetWorldCorners(c);
            var camFor = chrome != null && chrome.renderMode != RenderMode.ScreenSpaceOverlay ? chrome.worldCamera : null;
            Vector2 a = RectTransformUtility.WorldToScreenPoint(camFor, c[0]), b = RectTransformUtility.WorldToScreenPoint(camFor, c[2]);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        /// <summary>
        /// Outside play mode nothing draws itself: frame for the camera's target
        /// as it is now, then draw the device's feed and the stage, by hand.
        /// (A tool gives the camera its target texture first.)
        /// </summary>
        public void RenderNow()
        {
            if (cam == null || device == null) return;
            Frame();
            Snap();
            Physics.SyncTransforms();
            Canvas.ForceUpdateCanvases();
            var feed = device.FeedCamera;
            if (feed != null) feed.Render();
            cam.Render();
        }
    }
}
