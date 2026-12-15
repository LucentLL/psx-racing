using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using PSXRacing.Props;

namespace PSXRacing.Devices
{
    /// <summary>
    /// The owner's late-90s desktop PC (Props/RetroPC_v02, 2026-12-15) as a
    /// <see cref="IScreenDevice"/>. The prefab and its three scripts are the
    /// delivery's own, unchanged (Resources/Devices/RetroPC, Scripts/Props);
    /// this class only speaks to them: RetroPcDisplay.Connect puts a canvas on
    /// the CRT as a 1280 x 960 feed and RetroPcRaycaster maps a pointer on the
    /// glass into it.
    /// </summary>
    public sealed class RetroPcDevice : IScreenDevice
    {
        public const string ResourcePath = "Devices/RetroPC/RetroPC";
        public const int FeedW = 1280, FeedH = 960;

        readonly GameObject root;
        readonly RetroPcDisplay display;
        readonly RetroPcControls controls;
        readonly Transform deskView, menuView;

        public static RetroPcDevice Create(Transform parent)
        {
            // (the game's one door out of Resources for a prefab: PSXTexDecode.LoadPrefab; the self-test holds Scripts to it)
            var prefab = PSXTexDecode.LoadPrefab(ResourcePath);
            if (prefab == null) return null;
            var go = Object.Instantiate(prefab, parent, false);
            go.name = "RetroPC";
            var d = go.GetComponent<RetroPcDisplay>();
            if (d == null || d.glass == null || d.surface == null)
            {
                if (Application.isPlaying) Object.Destroy(go); else Object.DestroyImmediate(go);
                return null;
            }
            return new RetroPcDevice(go, d);
        }

        RetroPcDevice(GameObject go, RetroPcDisplay d)
        {
            root = go;
            display = d;
            controls = go.GetComponent<RetroPcControls>();
            deskView = go.transform.Find("DeskView");
            menuView = go.transform.Find("MenuView");
            if (controls != null) controls.powerChanged.AddListener(on => { if (!on) BackPressed?.Invoke(); });
        }

        public string Id => "pc";
        public GameObject Root => root;
        public Vector2Int FeedPixels => new Vector2Int(FeedW, FeedH);
        public float BezelMargin => 0.016f;
        public bool Connected => display != null && display.Viewer != null;
        public Camera FeedCamera => display != null ? display.FeedCamera : null;
        public Material PlainLit => display != null ? display.sleeping : null;
        public event System.Action BackPressed;

        public void RestPose(float aspect, out Vector3 position, out Quaternion rotation, out float verticalFov)
        {
            var t = deskView != null ? deskView : root.transform;
            position = t.position;
            rotation = t.rotation;
            // The delivery's own rule for the desk view (Demo/RetroPcDemo.cs): 51 degrees, wider on a narrow window.
            verticalFov = Mathf.Max(51f, 2f * Mathf.Atan(0.57f / Mathf.Max(0.1f, aspect)) * Mathf.Rad2Deg);
        }

        public void UsePose(out Vector3 position, out Quaternion rotation)
        {
            var t = menuView != null ? menuView : root.transform;
            position = t.position;
            rotation = t.rotation;
        }

        public void FacePoints(List<Vector3> into)
        {
            var mesh = display.surface != null ? display.surface.sharedMesh : null;
            var tr = display.surface != null ? display.surface.transform : root.transform;
            if (mesh != null && mesh.isReadable)
            {
                var v = mesh.vertices;
                for (int i = 0; i < v.Length; i++) into.Add(tr.TransformPoint(v[i]));
                return;
            }
            // (a mesh that cannot be read: the eight corners of its box)
            var b = mesh != null ? mesh.bounds : new Bounds(new Vector3(0f, 0.4f, 0.036f), new Vector3(0.336f, 0.287f, 0.078f));
            for (int i = 0; i < 8; i++)
                into.Add(tr.TransformPoint(b.center + Vector3.Scale(b.extents,
                    new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f))));
        }

        public void Connect(Canvas canvas, Camera viewer, float designHeight)
        {
            display.Connect(canvas, viewer, FeedH, designHeight);
            // The feed's camera draws a canvas and nothing else: no shadow maps, no copies of the frame for it.
            var feed = display.FeedCamera;
            if (feed != null)
            {
                var data = feed.GetUniversalAdditionalCameraData();
                data.renderShadows = false;
                data.renderPostProcessing = false;
                data.requiresColorOption = CameraOverrideOption.Off;
                data.requiresDepthOption = CameraOverrideOption.Off;
            }
        }

        public void Disconnect()
        {
            if (display != null) display.Disconnect();
        }

        public bool ScreenUV(Ray ray, out Vector2 uv)
        {
            uv = default;
            if (display == null || display.surface == null || !display.surface.Raycast(ray, out var hit, 100f)) return false;
            // RetroPcDisplay.TryUV's own mapping, without its inside-the-picture test.
            uv = (hit.textureCoord - Vector2.one * 0.5f) / RetroPcDisplay.Aperture + Vector2.one * 0.5f;
            return true;
        }

        public void Activity()
        {
            if (controls != null) controls.Activity();
        }

        public void SetControls(bool on)
        {
            if (controls != null) controls.acceptInput = on;
        }
    }
}
