using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using MenuKit = PSXRacing.LifeSim.MenuKit;

namespace PSXRacing
{
    /// <summary>
    /// NOW PLAYING: a small card, the title and the artist, for five seconds when the track changes and never
    /// otherwise. It never covers anything: before it shows, the texts and buttons that are on screen are looked
    /// at and it takes the first free one of a few places along the edges; with none free it stays away (OPTIONS,
    /// AUDIO, TRACK always says what plays).
    /// </summary>
    public sealed class MusicCard : MonoBehaviour
    {
        public const float Seconds = 5f, FadeSeconds = 0.35f;
        const float H = 44f, PadX = 16f, MaxW = 520f;
        const int SortOrder = 215;      // over the pages (210), under the frame-rate line and the notices

        static MusicCard inst;
        Canvas canvas;
        CanvasGroup group;
        RectTransform box;
        Text line;
        float t, look;
        int wait;
        string want;

        /// <summary>Tools and test runs take pictures of other people's pages: no card in them unless asked.</summary>
        public static bool? ForTools;
        static bool Allowed => ForTools ?? !MasterOut.Muted;

        public static void Show(MusicTrack track)
        {
            if (track == null || !Allowed || !Application.isPlaying) return;
            string s = track.ShownTitle.ToUpperInvariant();
            if (!string.IsNullOrEmpty(track.artist)) s += "   " + track.artist.ToUpperInvariant();
            if (inst == null)
            {
                var go = new GameObject("~MusicCard");
                DontDestroyOnLoad(go);
                inst = go.AddComponent<MusicCard>();
            }
            inst.want = s;
            inst.wait = 90;     // up to a second and a half for a free place (a page being built)
        }

        void Build(string s)
        {
            if (canvas == null)
            {
                canvas = MenuKit.Canvas(transform, "MusicCardCanvas", SortOrder);
                group = canvas.gameObject.AddComponent<CanvasGroup>();
                group.interactable = group.blocksRaycasts = false;      // it takes no press from what is under it
                box = MenuKit.Rect(canvas.transform, "Card", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero,
                                   new Vector2(200f, H), new Color(0.07f, 0.07f, 0.07f, 0.88f));
                MenuKit.Rect(box, "Rule", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(4f, H), MenuKit.Accent);
                line = MenuKit.Label(box, "", MenuKit.MinLabelSize, new Vector2(0f, 0.5f), new Vector2(PadX + 4f, 0f),
                                     TextAnchor.MiddleLeft, Color.white, MaxW, H, bold: true);
                line.name = "Line";
            }
            line.fontSize = MenuKit.MinLabelSize;
            line.text = s;
            MenuKit.FitOneLine(line, MaxW);
            float w = Mathf.Min(MaxW, line.preferredWidth + 4f);
            line.rectTransform.sizeDelta = new Vector2(w, H);
            box.sizeDelta = new Vector2(w + PadX * 2f + 4f, H);
        }

        // the places, best first: the anchor (0..1 of the screen) and the offset inward from it
        static readonly Vector2[] Anchors =
        {
            new Vector2(0.5f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 1f),
            new Vector2(0.5f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f),
        };
        static readonly Vector2[] Offsets =
        {
            new Vector2(0f, -10f), new Vector2(-24f, -84f), new Vector2(0f, -84f), new Vector2(24f, -132f),
            new Vector2(0f, 12f), new Vector2(-24f, 12f), new Vector2(24f, 12f),
        };

        readonly List<Rect> taken = new List<Rect>();

        /// <summary>The first place where nothing is written and no button stands.</summary>
        bool Place()
        {
            Taken();
            float s = Screen.height / MenuKit.DesignHeight;
            var size = box.sizeDelta * s;
            for (int i = 0; i < Anchors.Length; i++)
            {
                var a = Anchors[i];
                var at = new Vector2(a.x * Screen.width, a.y * Screen.height) + Offsets[i] * s;
                var r = new Rect(at.x - a.x * size.x, at.y - a.y * size.y, size.x, size.y);
                bool free = true;
                foreach (var o in taken) if (o.Overlaps(r)) { free = false; break; }
                if (!free) continue;
                box.anchorMin = box.anchorMax = box.pivot = a;
                box.anchoredPosition = Offsets[i];
                return true;
            }
            return false;
        }

        void Taken()
        {
            taken.Clear();
            foreach (var g in FindObjectsByType<Graphic>(FindObjectsInactive.Exclude))
            {
                if (g == null || !g.isActiveAndEnabled || g.color.a < 0.05f) continue;
                var cv = g.canvas;
                if (cv == null || !cv.enabled || cv == canvas || cv.TryGetComponent<FpsOverlay>(out _)) continue;   // (the FPS line steps aside for the card)
                var root = cv.rootCanvas;
                if (root.renderMode == RenderMode.WorldSpace) continue;
                Rect r;
                if (g is Text tx)
                {
                    if (string.IsNullOrEmpty(tx.text)) continue;
                    r = TextRect(tx, root);
                }
                else
                {
                    r = ScreenRect(g.rectTransform.rect, g.rectTransform, root);
                    // the ground a page stands on is not in the way; a dial, a button, a picture is
                    if (r.width > Screen.width * 0.6f || r.height > Screen.height * 0.6f) continue;
                }
                if (r.width > 1f && r.height > 1f) taken.Add(r);
            }
        }

        /// <summary>What is written, not the box it is written in.</summary>
        static Rect TextRect(Text t, Canvas root)
        {
            var b = t.rectTransform.rect;
            float w = t.horizontalOverflow == HorizontalWrapMode.Overflow ? t.preferredWidth : Mathf.Min(b.width, t.preferredWidth);
            float h = t.verticalOverflow == VerticalWrapMode.Overflow ? t.preferredHeight : Mathf.Min(b.height, t.preferredHeight);
            int a = (int)t.alignment, col = a % 3, row = a / 3;
            float x = col == 0 ? b.xMin : col == 1 ? b.center.x - w * 0.5f : b.xMax - w;
            float y = row == 0 ? b.yMax - h : row == 1 ? b.center.y - h * 0.5f : b.yMin;
            return ScreenRect(new Rect(x, y, w, h), t.rectTransform, root);
        }

        static Rect ScreenRect(Rect r, RectTransform rt, Canvas root)
        {
            var cam = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
            var m = rt.localToWorldMatrix;
            Vector2 lo = new Vector2(float.MaxValue, float.MaxValue), hi = -lo;
            for (int i = 0; i < 4; i++)
            {
                var w = m.MultiplyPoint3x4(new Vector3(i == 0 || i == 3 ? r.xMin : r.xMax, i < 2 ? r.yMin : r.yMax, 0f));
                Vector2 s = w;
                if (cam != null)
                {
                    // the race HUD is drawn into the game's own picture, which fills the screen
                    var v = cam.WorldToViewportPoint(w);
                    s = new Vector2(v.x * Screen.width, v.y * Screen.height);
                }
                lo = Vector2.Min(lo, s); hi = Vector2.Max(hi, s);
            }
            return Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
        }

        void Update()
        {
            if (want != null)
            {
                if (--wait < 0) { want = null; return; }
                if (wait % 10 != 0 || Screen.width < 64) return;
                Build(want);
                if (!Place()) { group.alpha = 0f; return; }
                want = null;
                t = look = 0f;
                group.alpha = 0f;
                canvas.enabled = true;
            }
            if (canvas == null || !canvas.enabled) return;
            t += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            // a page opened or turned under the card: it makes way at once (the race's dials stay where they are)
            if ((look += Time.unscaledDeltaTime) > 0.2f && !MusicWhen.IsRace(MusicPlayer.Moment))
            {
                look = 0f;
                if (!Place()) { canvas.enabled = false; return; }
            }
            group.alpha = Mathf.Clamp01(Mathf.Min(t, Seconds - t) / FadeSeconds);
            if (t >= Seconds) canvas.enabled = false;
        }

        /// <summary>For the checks: the card up now, in screen pixels.</summary>
        public static bool Up(out Rect r)
        {
            r = default;
            if (inst == null || inst.canvas == null || !inst.canvas.enabled || inst.group.alpha <= 0f) return false;
            r = ScreenRect(inst.box.rect, inst.box, inst.canvas);
            return true;
        }
    }
}
