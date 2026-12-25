using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using PSXRacing.Props;

namespace PSXRacing.Devices
{
    /// <summary>
    /// The owner's late-90s desktop PC (Props/RetroPC_v02, 2026-12-15; its monitor v03 from 2026-12-25) as a
    /// <see cref="IScreenDevice"/>. The prefab and its three scripts are the
    /// delivery's own, unchanged (Resources/Devices/RetroPC, Scripts/Props);
    /// this class only speaks to them: RetroPcDisplay.Connect puts a canvas on
    /// the CRT as a 1280 x 960 feed and RetroPcRaycaster maps a pointer on the
    /// glass into it.
    /// </summary>
    public sealed class RetroPcDevice : IScreenDevice
    {
        public const string ResourcePath = "Devices/RetroPC/RetroPC";
        /// <summary>
        /// The picture. With the desk of several windows (LAB "pcdesk") it fills the glass to three millimetres
        /// of its edge and is laid out 960 x 723 (v03's glass: 330 x 250 mm); without it, the delivery's own 4:3 picture, 960 x 720, with
        /// the dark band above and below (the coordinator, 12-24: "The desktop does not fill the glass").
        /// </summary>
        public static bool Fill => LifeSim.PcWindows.On;
        public const float FillUnitsW = 960f, FillUnitsH = 723f;
        /// <summary>Rows of the filled picture's feed; 0 = by the window: 1152, and 1728 on a window over 1200 lines high.</summary>
        public static int FillRows;
        public static Vector2Int Feed
        {
            get
            {
                if (!Fill) return new Vector2Int(1280, 960);
                int rows = FillRows > 0 ? FillRows : Screen.height > 1200 ? 1728 : 1152;
                return new Vector2Int(Mathf.RoundToInt(rows * FillUnitsW / FillUnitsH), rows);
            }
        }
        /// <summary>The canvas's height in units on this picture; 0 = the menu's own for the feed's shape.</summary>
        public static float DesignHeight => Fill ? FillUnitsH : 0f;
        static readonly Vector2 FillAperture = new Vector2(324f / 336f, 244f / 290f);   // (the glass keeps v02's texture places: a full glass would be 330 / 336, 250 / 290)
        Vector2Int fed;
        bool filled;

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
            // The note stuck to the monitor's left side is seen edge-on from every pose the game has: a yellow
            // sliver in the dark, which reads as a fault. Not drawn.
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) if (r.name == "Reminder") r.enabled = false;
            if (controls != null) controls.powerChanged.AddListener(on => { if (!on) BackPressed?.Invoke(); });
        }

        public string Id => "pc";
        public GameObject Root => root;
        public Vector2Int FeedPixels => Connected ? fed : Feed;
        /// <summary>The filled picture takes the window's whole height: a hair of housing stays, and the bezel may be cut.</summary>
        public float BezelMargin => Fill ? 0.0015f : 0.016f;
        public bool Stale => Connected && filled != Fill;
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
            fed = Feed;
            filled = Fill;
            RetroPcDisplay.Aperture = filled ? FillAperture : RetroPcDisplay.DefaultAperture;
            display.Connect(canvas, viewer, fed.y, designHeight, fed.x);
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
