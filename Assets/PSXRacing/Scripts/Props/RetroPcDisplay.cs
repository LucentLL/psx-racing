using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.Props
{
    // The viewer is the camera looking at the PC. The feed camera only draws the canvas.
    public sealed class RetroPcDisplay : MonoBehaviour
    {
        public Renderer glass;
        public MeshCollider surface;
        public Material powered, sleeping;
        public Camera Viewer { get; private set; }
        public Camera FeedCamera { get; private set; }
        public RenderTexture Target { get; private set; }
        // desktop-1224: the lit part of the glass is the caller's choice (set before Connect); the delivery's own is the default.
        public static readonly Vector2 DefaultAperture = new Vector2(320f / 336f, 240f / 290f);
        public static Vector2 Aperture = DefaultAperture;
        Canvas ui;
        GraphicRaycaster original;
        public GraphicRaycaster MenuRaycaster => original;
        public bool IsDisplaying {get; private set;}
        RetroPcRaycaster bridge;
        CanvasScaler scaler;
        Camera oldCamera;
        RenderMode oldMode;
        float oldPlane, oldScale;
        bool oldEnabled, oldScaler;
        MaterialPropertyBlock props;

        public bool TryUV(Ray ray, out Vector2 uv)
        {
            uv = default;
            if (!surface || !surface.Raycast(ray, out var hit, Mathf.Infinity)) return false;
            uv = (hit.textureCoord - Vector2.one * .5f) / Aperture + Vector2.one * .5f;
            return uv.x >= 0 && uv.x <= 1 && uv.y >= 0 && uv.y <= 1;
        }

        // Caller-owned Texture or RenderTexture. Null powers down the display.
        public void Show(Texture image)
        {
            IsDisplaying = image != null;
            glass.sharedMaterial = image ? powered : sleeping;
            if (props == null) props = new MaterialPropertyBlock();
            props.Clear();
            if (image)
            {
                props.SetTexture("_Desktop", image);
                props.SetVector("_Aperture", new Vector4(Aperture.x, Aperture.y, 0, 0));
            }
            glass.SetPropertyBlock(props);
        }

        public void Connect(Canvas source, Camera viewer, int height = 960, float designHeight = 720f, int width = 0)
        {
            if (!source || !source.isRootCanvas || !viewer || !source.GetComponent<GraphicRaycaster>())
                throw new System.ArgumentException("Use a root UI Canvas with GraphicRaycaster and a viewing camera.");
            Disconnect();
            ui = source;
            Viewer = viewer;
            oldCamera = ui.worldCamera;
            oldMode = ui.renderMode;
            oldPlane = ui.planeDistance;
            oldScale = ui.scaleFactor;
            original = ui.GetComponent<GraphicRaycaster>();
            oldEnabled = original.enabled;
            original.enabled = false;
            scaler = ui.GetComponent<CanvasScaler>();
            oldScaler = scaler && scaler.enabled;
            if (scaler) scaler.enabled = false;

            if (width <= 0)
            {
                height = Mathf.Clamp(height / 3, 80, 720) * 3;
                width = height / 3 * 4;
            }
            Target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            Target.name = "Home PC feed";
            Target.wrapMode = TextureWrapMode.Clamp;
            Target.filterMode = FilterMode.Bilinear;
            Target.Create();
            var go = new GameObject("CRT feed", typeof(Camera));
            FeedCamera = go.GetComponent<Camera>();
            FeedCamera.targetTexture = Target;
            FeedCamera.depth = viewer.depth - 10;
            FeedCamera.orthographic = true;
            FeedCamera.orthographicSize = 1;
            FeedCamera.nearClipPlane = .1f;
            FeedCamera.farClipPlane = 2f;
            FeedCamera.clearFlags = CameraClearFlags.SolidColor;
            FeedCamera.backgroundColor = new Color(.01f, .03f, .04f);
            FeedCamera.allowHDR = false;
            FeedCamera.allowMSAA = false;
            FeedCamera.useOcclusionCulling = false;
            // Isolate the two-metre camera volume from house geometry.
            go.transform.position = new Vector3(0,-4096,0);
            ui.renderMode = RenderMode.ScreenSpaceCamera;
            ui.worldCamera = FeedCamera;
            ui.planeDistance = 1f;
            ui.scaleFactor = height / Mathf.Max(1, designHeight);
            bridge = go.AddComponent<RetroPcRaycaster>();
            bridge.display = this;
            bridge.source = original;
            Show(Target);
            GetComponent<RetroPcControls>()?.Session(true);
            Canvas.ForceUpdateCanvases();
        }

        public void Disconnect()
        {
            if (bridge) bridge.enabled = false;
            if (ui)
            {
                ui.renderMode = oldMode;
                ui.worldCamera = oldCamera;
                ui.planeDistance = oldPlane;
                ui.scaleFactor = oldScale;
                if (original) original.enabled = oldEnabled;
                if (scaler) scaler.enabled = oldScaler;
            }
            if (glass) Show(null);
            GetComponent<RetroPcControls>()?.Session(false);
            if (FeedCamera)
            {
                FeedCamera.enabled = false;
                FeedCamera.targetTexture = null;
                Dispose(FeedCamera.gameObject);
            }
            if (Target) { Target.Release(); Dispose(Target); }
            ui = null;
            Viewer = FeedCamera = null;
            Target = null;
            bridge = null;
        }
        static void Dispose(Object item)
        {
            if (Application.isPlaying) Destroy(item);
            else DestroyImmediate(item);
        }
        void OnDisable() => Disconnect();
    }
}
