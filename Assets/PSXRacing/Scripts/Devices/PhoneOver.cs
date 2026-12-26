using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using PSXRacing.LifeSim;

namespace PSXRacing.Devices
{
    /// <summary>
    /// THE PHONE OVER THE SCREEN (owner, 2026-12-25: "dialogue prompts from phone menu should overlay computer ... (or any other
    /// screen"). A canvas of its own over whatever is up, which stays where it is, a little darker: the handset at the right, as
    /// it is held, and an empty layer (<see cref="Body"/>) where the menu writes the talk. It knows nothing about calls: who holds
    /// it (LifeHomeScreen.PhoneOver.cs) says what the small screen shows, which key goes down and when it rings.
    ///
    /// The handset is a model in front of a camera of its own, drawn into a picture only when something on it has changed.
    /// </summary>
    public sealed class PhoneOver : MonoBehaviour
    {
        /// <summary>Over every menu (10) and the screens on foot (90 to 150), under the pause menu (200).</summary>
        public const int Order = 160;
        const int Layer = DeviceStage.Layer;
        /// <summary>Far under the computer's stage and under any street: no camera sees the set of another.</summary>
        static readonly Vector3 Set = new Vector3(0f, -400f, 0f);
        const float Fov = 17f, SlideSeconds = 0.26f;
        /// <summary>The picture's height by the handset's, and its shape: room to turn it a little.</summary>
        const float Room = 1.13f, Shape = 0.60f;

        public Canvas Canvas { get; private set; }
        /// <summary>Where the words go: the whole window, its top middle is 0, 0.</summary>
        public RectTransform Body { get; private set; }
        public PhoneHandset Handset { get; private set; }
        public bool Up { get; private set; }
        /// <summary>A key of the handset was pressed with the pointer ('0'..'9', '*', '#', 'T' talk, 'E' end), or ' ' beside the panel.</summary>
        public Action<char> Tapped;

        Image dim;
        RawImage behind;
        static Texture2D fall;
        RawImage picture;
        PhoneLcd lcd;
        GameObject set;
        Transform hand;
        Camera cam;
        RenderTexture rt;
        float slide, lift, dimTo;
        bool leaving, ringing, inBase;
        int fresh;

        /// <summary>Whether that place of the window is on the phone in its base.</summary>
        public Func<Vector2, bool> OnDesk;

        // ONE PHONE (owner, 2026-12-25: "one phone, nokia that has a charging base"): it is in its base or here, never in both.
        static PhoneOver last;
        /// <summary>The handset is not in its base: it is held, or still on its way back. Whatever has a base asks this.</summary>
        public static bool Out => PhoneLine.InHand || last != null && last.set != null && last.set.activeInHierarchy;

        public static PhoneOver Make(Transform parent)
        {
            var go = new GameObject("PhoneOver");
            go.transform.SetParent(parent, false);
            var o = go.AddComponent<PhoneOver>();
            o.Build();
            return o;
        }

        void Build()
        {
            Canvas = MenuKit.Canvas(transform, "PhoneOverCanvas", Order);
            var d = MenuKit.Stretch(Canvas.transform, "PhoneDim", Vector2.zero, Vector2.one, 0f, 0f, 0f, 0f, Color.clear);
            dim = d.GetComponent<Image>();
            dim.raycastTarget = true;   // the page under it hears nothing
            d.gameObject.AddComponent<PhoneTap>().act = e => Tapped?.Invoke(ringing && inBase && OnDesk != null && OnDesk(e.position) ? 'T' : ' ');   // (the phone that rings on the desk is picked up there)
            // (while the phone rings in its base the whole picture cannot be dark: the page behind the panel is, up to the phone)
            behind = new GameObject("PageDim", typeof(RectTransform)).AddComponent<RawImage>();
            behind.transform.SetParent(d, false);
            behind.raycastTarget = false;
            behind.enabled = false;
            var pic = new GameObject("PhonePicture", typeof(RectTransform));
            pic.transform.SetParent(Canvas.transform, false);
            picture = pic.AddComponent<RawImage>();
            picture.rectTransform.anchorMin = picture.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            picture.rectTransform.pivot = new Vector2(0.5f, 1f);
            pic.AddComponent<PhoneTap>().act = TapPicture;
            NewBody();

            set = new GameObject("PhoneSet");
            set.transform.SetParent(transform, false);
            set.transform.position = Set;
            set.transform.rotation = Quaternion.identity;
            hand = new GameObject("Hand").transform;
            hand.SetParent(set.transform, false);
            Handset = PhoneHandset.Make(hand);
            Handset.transform.localPosition = new Vector3(0f, -Handset.Height * 0.5f, 0f);
            // as it is held: turned a little toward the words, its head leaning away
            hand.localRotation = Quaternion.Euler(9f, 11f, -5f);
            lcd = new PhoneLcd();
            Handset.SetScreen(lcd.Picture);

            var c = new GameObject("PhoneCamera");
            c.transform.SetParent(set.transform, false);
            cam = c.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.028f, 0.031f, 0.038f, 0f);   // (the plastic's own dark: no pale edge where the picture ends)
            cam.cullingMask = 1 << Layer;
            cam.fieldOfView = Fov;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 2f;
            cam.allowHDR = false;
            cam.allowMSAA = false;
            cam.useOcclusionCulling = false;
            cam.enabled = false;
            c.transform.localPosition = new Vector3(0f, 0f, -Handset.Height * Room * 0.5f / Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad));
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false;
            data.renderShadows = false;
            data.requiresColorOption = CameraOverrideOption.Off;
            data.requiresDepthOption = CameraOverrideOption.Off;
            foreach (var t in set.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;

            Canvas.gameObject.SetActive(false);
            set.SetActive(false);
        }

        void NewBody()
        {
            if (Body != null) { if (Application.isPlaying) { Body.gameObject.SetActive(false); Destroy(Body.gameObject); } else DestroyImmediate(Body.gameObject); }
            Body = new GameObject("PhoneWords", typeof(RectTransform)).GetComponent<RectTransform>();
            Body.SetParent(Canvas.transform, false);
            Body.anchorMin = Vector2.zero; Body.anchorMax = Vector2.one;
            Body.offsetMin = Body.offsetMax = Vector2.zero;
            Body.SetSiblingIndex(1);   // between the dark and the handset
        }

        /// <summary>The words of a moment ago go.</summary>
        public void Clear() => NewBody();

        // ------------------------------------------------------------------
        //  where things stand
        // ------------------------------------------------------------------

        /// <summary>
        /// For the window as it is, in the menu's own units (x from the middle, y down from the top, a y below 0): the room for the
        /// words and the handset's picture. The two stand together in the middle of a very wide window.
        /// </summary>
        public static void Frame(out Rect words, out Rect phone)
        {
            float H = MenuKit.DesignHeight, W = MenuKit.HalfWidth * 2f;
            bool low = H < 640f;
            float m = low ? 12f : 24f;
            float ph = Mathf.Min(H * (low ? 0.72f : 0.70f), W * 0.235f / Shape), pw = ph * Shape;
            float ww = Mathf.Min(W - pw - 2f * m, 1120f), left = -(ww + pw) * 0.5f;
            words = new Rect(left, -H + m, ww, H - 2f * m);   // (y: its lower edge)
            phone = new Rect(left + ww, -H + ph + m * 0.5f, pw, ph);   // (y: its upper edge)
        }

        // ------------------------------------------------------------------
        //  up and away
        // ------------------------------------------------------------------

        public void Show()
        {
            Up = true; leaving = false;
            if (!Canvas.gameObject.activeSelf) slide = lift = 0f;
            Canvas.gameObject.SetActive(true);
            last = this;
            Hold(true);
            Handset.Lamp(false);
            Handset.Backlight(true);
            ringing = false;
            dimTo = 0.46f;
            Place();
            if (!Application.isPlaying) { slide = lift = 1f; Pose(); }
        }

        /// <summary>The handset is here; or it is not, and rings in its base in sight on the desk.</summary>
        void Hold(bool here)
        {
            inBase = !here;
            if (set.activeSelf == here) return;
            set.SetActive(here);
            picture.enabled = here;
            lift = here && !Application.isPlaying ? 1f : 0f;
        }

        /// <summary>The words go at once and the page has the player's hands again; the handset sinks out of the picture.</summary>
        public void Hide()
        {
            Up = false; leaving = true; ringing = false;
            Clear();
            dim.raycastTarget = false;
            picture.raycastTarget = false;
            if (!Application.isPlaying) Gone();
        }

        void Gone()
        {
            leaving = false; slide = lift = 0f;
            if (cam != null) cam.enabled = false;
            Canvas.gameObject.SetActive(false);
            set.SetActive(false);
            DropPicture();
        }

        void DropPicture()
        {
            if (rt == null) return;
            if (picture != null) picture.texture = null;
            if (cam != null) cam.targetTexture = null;
            rt.Release();
            if (Application.isPlaying) Destroy(rt); else DestroyImmediate(rt);
            rt = null;
        }

        /// <summary>The picture at its place and size for this window.</summary>
        public void Place()
        {
            dim.raycastTarget = picture.raycastTarget = true;
            picture.enabled = !inBase;
            Frame(out _, out var p);
            picture.rectTransform.sizeDelta = new Vector2(p.width, p.height);
            // Twice as fine as it is shown, and shown through its half-size copy: edges without steps.
            float scale = (MenuKit.ScreenSizeOverride.y > 0f ? MenuKit.ScreenSizeOverride.y : UnityEngine.Screen.height) / MenuKit.DesignHeight;
            int h = Mathf.Clamp(Mathf.RoundToInt(p.height * scale * 2f), 256, 3200), w = Mathf.RoundToInt(h * Shape);
            if (rt == null || rt.width != w || rt.height != h)
            {
                DropPicture();
                rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { name = "PhonePicture", useMipMap = true, autoGenerateMips = true, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp };
                cam.targetTexture = rt;
                cam.aspect = Shape;
                picture.texture = rt;
            }
            Pose();
            Touch();
        }

        void Pose()
        {
            Frame(out _, out var p);
            float k = 1f - (1f - slide) * (1f - slide) * (1f - slide), up = 1f - (1f - lift) * (1f - lift) * (1f - lift);
            float shake = ringing && Time.unscaledTime % PhoneSounds.BellSeconds < 1.1f ? Mathf.Sin(Time.unscaledTime * 75f) * 2.2f : 0f;
            picture.rectTransform.anchoredPosition = new Vector2(p.center.x + shake, p.y - (1f - up) * (p.height + 40f));
            dim.color = new Color(0f, 0f, 0f, dimTo * k);
            if (behind.enabled) behind.color = new Color(0f, 0f, 0f, k);
        }

        /// <summary>From the window's left edge to a little past the panel, where the dark runs out.</summary>
        void PlaceBehind()
        {
            const int N = 64;
            if (fall == null)
            {
                fall = new Texture2D(N, 1, TextureFormat.RGBA32, false) { name = "PageDim", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                for (int i = 0; i < N; i++) fall.SetPixel(i, 0, new Color(1f, 1f, 1f, 0.40f * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.90f, 1f, i / (N - 1f)))));
                fall.Apply();
            }
            behind.texture = fall;
            Frame(out var words, out _);
            var t = behind.rectTransform;
            t.anchorMin = Vector2.zero; t.anchorMax = new Vector2(Mathf.Clamp01((words.xMax + 60f + MenuKit.HalfWidth) / (2f * MenuKit.HalfWidth)), 1f);
            t.offsetMin = t.offsetMax = Vector2.zero;
        }

        /// <summary>Made ready where nobody waits for it: its picture once, unseen.</summary>
        public void Warm()
        {
            if (Up || leaving || rt != null) return;
            set.SetActive(true);
            Place();
            cam.Render();
            Gone();
        }

        void Update()
        {
            if (!Up && !leaving) return;
            float step = Mathf.Min(Time.unscaledDeltaTime, 0.05f) / SlideSeconds;
            float s = Mathf.MoveTowards(slide, leaving ? 0f : 1f, step), l = Mathf.MoveTowards(lift, leaving || inBase ? 0f : 1f, step);
            if (s != slide || l != lift || ringing) { slide = s; lift = l; Pose(); }
            if (leaving && slide <= 0f && lift <= 0f) Gone();
        }

        void LateUpdate()
        {
            if (cam == null || !set.activeSelf) return;
            if (Handset.Moving) Touch();
            cam.enabled = fresh > 0 && rt != null;
            if (fresh > 0) fresh--;
        }

        /// <summary>Something on it has changed: draw it again (two frames, the second with every texture there).</summary>
        void Touch() { fresh = 2; if (!Application.isPlaying) cam.enabled = true; }

        /// <summary>For the picture tools, where no frame ever ends: the handset as it is now.</summary>
        public void RenderNow()
        {
            if (rt == null || !set.activeSelf) return;
            cam.Render();
            cam.enabled = false;
        }

        /// <summary>For the picture tools: the handset alone, as finely as it is drawn.</summary>
        public void SaveHandset(string path)
        {
            RenderNow();
            if (rt == null) return;
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            DestroyImmediate(tex);
        }

        // ------------------------------------------------------------------
        //  what is on it
        // ------------------------------------------------------------------

        public void Lcd(string top, string[] middle, string foot, bool bars = false, bool lit = true)
        {
            if (lcd.Show(top ?? "", middle, foot ?? "", bars, lit)) Touch();
        }

        public void Key(char c) { Handset.Press(c); Touch(); }

        /// <summary>It rings: the lamp, the shaking. <paramref name="onDesk"/>: it does so in its base, which is in sight; picked up it comes from there.</summary>
        public void Ring(bool on, bool onDesk = false)
        {
            ringing = on;
            Hold(!(on && onDesk));
            dimTo = on && onDesk ? 0.12f : 0.46f;
            behind.enabled = on && onDesk;
            if (behind.enabled) PlaceBehind();
            Handset.Lamp(on);
            Touch();
            Pose();
        }

        /// <summary>The lamp blinks with the bell.</summary>
        public void Blink(bool on) { if (Handset.LampOn != on) { Handset.Lamp(on); Touch(); } }

        void TapPicture(PointerEventData e)
        {
            var r = picture.rectTransform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(r, e.position, e.pressEventCamera, out var at)) return;
            float u = at.x / r.rect.width + r.pivot.x, v = at.y / r.rect.height + r.pivot.y;
            char k = Handset.KeyAt(cam.ViewportPointToRay(new Vector3(u, v, 0f)));
            Tapped?.Invoke(k == '\0' ? ' ' : k);
        }

        void OnDestroy()
        {
            DropPicture();
            lcd?.Free();
        }
    }

    /// <summary>A press with the pointer, told to whoever asks.</summary>
    public sealed class PhoneTap : MonoBehaviour, IPointerClickHandler
    {
        public Action<PointerEventData> act;
        public void OnPointerClick(PointerEventData e) => act?.Invoke(e);
    }
}
