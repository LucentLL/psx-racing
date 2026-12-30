using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// Code-generated UGUI primitives for the LifeSim menus, following the
    /// pattern PauseMenu/TouchControls established: an overlay canvas at
    /// device resolution (ScaleWithScreenSize 1280x720) so text stays readable
    /// and targets stay finger-sized on phones, with PSX-era styling carried
    /// by palette and type rather than by the 320x240 render target.
    ///
    /// Lists paginate instead of scrolling — both simpler in code-built UGUI
    /// and what PS1-era menus actually did.
    /// </summary>
    public static class MenuKit
    {
        // ---- palette ----------------------------------------------------
        // GRAN TURISMO 2's amber-on-charcoal, lifted straight from the owner's
        // own HTML game (Racing-Game-2, src/ui/gt2Chrome.ts GT2_COLORS): the
        // menus were asked to read as THAT game — charcoal #1c1c1c ground,
        // #262626 panels, amber #f7a623 accents, #ff7a18 for the thing that is
        // live right now. The old blue-violet night palette is gone; what
        // stays is every hard-won legibility rule these constants carry.
        public static readonly Color Bg = new Color(0.110f, 0.110f, 0.110f, 1f);        // #1c1c1c
        // Slightly translucent so the blueprint grid beneath ghosts through
        // the body panel the way GT2's does — the buttons stay opaque, so
        // nothing a player reads sits on the pattern.
        public static readonly Color PanelBg = new Color(0.149f, 0.149f, 0.149f, 0.90f); // #262626
        public static readonly Color BtnBg = new Color(0.196f, 0.196f, 0.196f, 1f);      // #323232
        public static readonly Color BtnBgDisabled = new Color(0.125f, 0.125f, 0.125f, 1f);
        public static readonly Color Accent = new Color(0.969f, 0.651f, 0.137f);   // GT2 amber #f7a623
        /// <summary>The brighter orange GT2 reserves for the ACTIVE thing —
        /// the selected tab's rule, the row the cursor is on.</summary>
        public static readonly Color Active = new Color(1f, 0.478f, 0.094f);       // #ff7a18
        public static readonly Color Good = new Color(0.45f, 1f, 0.55f);
        public static readonly Color Bad = new Color(1f, 0.40f, 0.36f);
        /// <summary>"Dim" is secondary, not faint. It was 55% white on a dark
        /// ground, which on a phone in daylight is simply not readable — the
        /// whole menu was reported as illegible. Secondary text earns lower
        /// CONTRAST by being neutral and slightly darker, not by fading out.
        /// GT2's own textMute is #9a9a9a; this sits a shade above it for the
        /// phone-in-daylight case that got the first version reported.</summary>
        public static readonly Color Dim = new Color(0.68f, 0.68f, 0.68f, 1f);
        public static readonly Color Line = new Color(0.969f, 0.651f, 0.137f, 0.55f);
        /// <summary>
        /// The panel behind the tab you are ON. An amber-TINTED dark panel,
        /// not an amber FILL, and the difference is the whole reason this
        /// constant exists — see <see cref="MarkTab"/>.
        /// </summary>
        public static readonly Color TabOnBg = new Color(0.30f, 0.23f, 0.09f, 1f);

        // ---- type scale -------------------------------------------------
        // PS1-era menus used few sizes, all generous. These are the only sizes
        // the LifeSim should use; picking arbitrary numbers per call site is how
        // a UI ends up with eleven sizes and no hierarchy.
        //
        // Raised ~20% after a second "unreadable on mobile" report. Type size is
        // only half that fix — see DesignHeight, which is what actually decides
        // how many device pixels one of these units becomes.
        public const int Title = 44;
        public const int Head = 32;
        public const int Body = 26;
        public const int Small = 22;
        public const int Tiny = 19;
        /// <summary>Nothing renders smaller than this, whatever a call site asks.</summary>
        public const int MinLabelSize = 20;

        // ---- design height ------------------------------------------------
        /// <summary>Canvas height the menus are laid out against, in UI units.
        /// The scaler matches height, so this number IS the magnification: a
        /// 891-pixel-tall phone divides by it to get the scale factor.</summary>
        public const float DesignHeightDesktop = 720f;
        /// <summary>
        /// Handhelds get a much shorter design column, which magnifies
        /// everything by the ratio.
        ///
        /// At 720 a 17-unit label came out around 21 device pixels on the
        /// reporter's phone — under 5 points physical, roughly half readable
        /// size, which is what "extremely unreadable" meant. Going to 460 plus
        /// the type bump above lands the same label near 10 points, which is
        /// ordinary phone body text.
        ///
        /// The cost is vertical room: a 460-unit column cannot show what a
        /// 720-unit one did. That is why the body scrolls now — on a phone in
        /// landscape you genuinely cannot have both a full screen of content and
        /// type you can read, so the content moves rather than the type
        /// shrinking.
        /// </summary>
        public const float DesignHeightHandheld = 560f;

        /// <summary>
        /// Which column this device gets. isMobilePlatform is the real signal
        /// (Unity sets it from the user agent on WebGL); the aspect test is a
        /// backstop for a phone that reports as desktop, since a landscape
        /// window past 1.85:1 is a handheld far more often than it is a monitor.
        /// </summary>
        /// <summary>With <see cref="ScreenSizeOverride"/>: a device's screen with a column of its own (the home PC's glass). 0 = none.</summary>
        public static float DesignHeightOverride;

        public static float DesignHeight
        {
            get
            {
                if (DesignHeightOverride > 0f && ScreenSizeOverride.y > 0f) return DesignHeightOverride;
                // Under an override the caller is explicitly describing a device,
                // so the platform flag must not out-vote it — the editor is never
                // a mobile platform, and that is exactly the case the preview
                // tool exists to inspect.
                if (ScreenSizeOverride.y <= 0f && Application.isMobilePlatform)
                    return DesignHeightHandheld;
                if (!DesktopColumn) return ScreenAspect >= 1.85f ? DesignHeightHandheld : DesignHeightDesktop;
                // MENUS-1222: the owner's window is 3840 x 2054 (a 16:9 monitor less its title bar and the task
                // bar: 1.87:1), so his PC game ran the PHONE's column: type 29 per cent bigger, a fifth less room
                // on every page, and pages cut in two that a desktop shows whole. A PC is a monitor whatever its
                // window's shape; only a browser (or the preview tools) still has to guess from the shape, and
                // phones start at 2:1.
                if (ScreenSizeOverride.y <= 0f && IsPcPlayer) return DesignHeightDesktop;
                return ScreenAspect >= PhoneAspect ? DesignHeightHandheld : DesignHeightDesktop;
            }
        }

        /// <summary>LAB row "deskmenus" (PSX_DESKMENUS=0 = as before: any window wider than 1.85:1 is a phone).</summary>
        public static bool DesktopColumn = System.Environment.GetEnvironmentVariable("PSX_DESKMENUS") != "0";
        /// <summary>The narrowest screen taken for a phone's when nothing better is known (a 16:9 monitor's
        /// window with a title bar and a task bar is 1.87, phones held sideways are 2.0 and up).</summary>
        public const float PhoneAspect = 1.95f;
        static bool IsPcPlayer =>
            Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.OSXPlayer ||
            Application.platform == RuntimePlatform.LinuxPlayer;

        /// <summary>
        /// Editor-preview override: pretend the screen is this size. Zero means
        /// use the real one.
        ///
        /// Layout now depends on screen metrics, and the preview tool renders
        /// into a RenderTexture whose size Screen knows nothing about — so
        /// without this it silently validated the desktop layout at a phone's
        /// aspect and reported it as the phone. A verification instrument that
        /// can be wrong without saying so is worse than none.
        /// </summary>
        public static Vector2 ScreenSizeOverride;

        static float ScreenW => ScreenSizeOverride.x > 0f ? ScreenSizeOverride.x : Screen.width;
        static float ScreenH => ScreenSizeOverride.y > 0f ? ScreenSizeOverride.y : Screen.height;
        static float ScreenAspect => ScreenH > 0f ? ScreenW / ScreenH : 16f / 9f;

        /// <summary>
        /// Half the canvas width in UI units, for THIS screen.
        ///
        /// Changing the design height changes how many units wide the canvas is,
        /// so any layout written as absolute offsets from the centre silently
        /// walks off the edge when that height moves. Columns that ask for their
        /// budget here instead survive both the design-height switch and every
        /// aspect ratio — which is the same lesson as "anchor, never measure",
        /// applied to the horizontal axis.
        /// </summary>
        public static float HalfWidth => DesignHeight * ScreenAspect * 0.5f;

        // BUTTONS are positioned by their CENTRE. These convert an edge to that
        // centre. (Labels no longer need them — see PivotXFor below.)

        /// <summary>Button x for a box whose LEFT edge should sit at <paramref name="left"/>.</summary>
        public static float ColLeft(float left, float width) => left + width * 0.5f;
        /// <summary>Button x for a box whose RIGHT edge should sit at <paramref name="right"/>.</summary>
        public static float ColRight(float right, float width) => right - width * 0.5f;

        /// <summary>
        /// A label's rect is pivoted to match its TEXT ALIGNMENT, so the x it is
        /// given is the edge the text actually starts from: the left edge for
        /// left-aligned text, the right edge for right-aligned, the centre for
        /// centred.
        ///
        /// It used to pivot on the anchor regardless of alignment, which meant
        /// every left-aligned label was CENTRED on its x and hung half its width
        /// further left than the author wrote. With the wide labels this menu
        /// uses (500-800 units) that put whole columns off the left of the
        /// screen — the garage tab's car name and repair options among them. The
        /// call sites were all written as if x meant the left edge; now it does.
        /// </summary>
        static float PivotXFor(TextAnchor align)
        {
            switch (align)
            {
                case TextAnchor.UpperLeft:
                case TextAnchor.MiddleLeft:
                case TextAnchor.LowerLeft:
                    return 0f;
                case TextAnchor.UpperRight:
                case TextAnchor.MiddleRight:
                case TextAnchor.LowerRight:
                    return 1f;
                default:
                    return 0.5f;
            }
        }

        static Font font;
        public static Font Font
        {
            get
            {
                if (font != null) return font;
                font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (Application.isPlaying) LettersRoom(font);
                return font;
            }
        }

        /// <summary>How often the letters' sheet was laid out anew since the game started. It should stay 0.</summary>
        public static int LettersAnew { get; private set; }

        /// <summary>The sheet is made here: before the first scene, once. No scene change makes it again.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void LettersAtStart()
        {
            UnityEngine.Font.textureRebuilt -= LettersMoved;
            LettersAnew = 0;
            _ = Font;
            UnityEngine.Font.textureRebuilt += LettersMoved;
        }

        static void LettersMoved(Font f)
        {
            if (f != font || ++LettersAnew > 40) return;
            var sheet = f.material.mainTexture;
            Debug.Log("LETTERS laid out anew, no. " + LettersAnew + ": sheet " + sheet.width + "x" + sheet.height + ", scene " + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name +
                      ", " + Time.realtimeSinceStartup.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s after the start");
        }

        /// <summary>
        /// Every size of every letter on the screen lies on ONE sheet (512 x 512 at a window of 720 lines). When it is full the engine lays
        /// it out anew, throws away what is not on the screen that moment and draws the rest again, letter by letter: with a website, a
        /// call over it and the desk's notes that happened 5 times in two calls (12-26, 13 steps), and what it threw away was drawn
        /// again on the pages between. A sheet of
        /// 2048 (4 MB) holds them all. It only grows when the letters asked for in one frame need it, so large ones are asked for, once.
        /// </summary>
        static void LettersRoom(Font f)
        {
            if (System.Environment.GetEnvironmentVariable("PSX_LETTERS") == "0") return;   // (to measure what it brings)
            float t0 = Time.realtimeSinceStartup;
            const string Large = "ABCDEFGHIJKLMNOPQRSTUVWXYZ&@%0123456789abdeghkmnopquwy";
            for (int size = 150; size <= 270; size += 30)
            {
                f.RequestCharactersInTexture(Large, size, FontStyle.Bold);
                var sheet = f.material != null ? f.material.mainTexture : null;
                if (sheet != null && (long)sheet.width * sheet.height < 2048L * 2048L) continue;
                Debug.Log("LETTERS: one sheet " + (sheet != null ? sheet.width + "x" + sheet.height : "-") + ", made in " +
                          ((Time.realtimeSinceStartup - t0) * 1000f).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " ms");
                return;
            }
        }

        public static void EnsureEventSystem()
        {
            if (Object.FindAnyObjectByType<EventSystem>() != null) return;
            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
            go.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
        }

        public static Canvas Canvas(Transform parent, string name, int sortOrder)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortOrder;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            float h = DesignHeight;
            scaler.referenceResolution = new Vector2(h * 16f / 9f, h);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            // Match HEIGHT, not a 50/50 blend. This menu is laid out top-to-bottom
            // against a 720-unit column, and a blend makes that column shrink on a
            // wide screen: a 2.24:1 phone resolved to 641 logical units tall, so
            // the body panel rode up over the tab bar and covered it. Matching
            // height keeps the vertical layout exactly as designed and spends the
            // extra aspect ratio on width, where there is room for it.
            scaler.matchWidthOrHeight = 1f;
            go.AddComponent<GraphicRaycaster>();
            // The design height is chosen off the screen's ASPECT, and the
            // screen can change after the canvas is made (see ScreenWatch):
            // keep this scaler on the column the screen has now.
            go.AddComponent<DesignHeightKeeper>();
            return canvas;
        }

        // ---- the screen changing size under a menu ----
        /// <summary>
        /// Point a MenuKit canvas's scaler at the design height for the screen
        /// as it is NOW. A canvas the preview has pinned (ConstantPixelSize) is
        /// left alone.
        /// </summary>
        public static void Rescale(Canvas canvas)
        {
            var sc = canvas != null ? canvas.GetComponent<CanvasScaler>() : null;
            if (sc == null || sc.uiScaleMode != CanvasScaler.ScaleMode.ScaleWithScreenSize) return;
            float h = DesignHeight;
            var want = new Vector2(h * 16f / 9f, h);
            if (sc.referenceResolution != want) sc.referenceResolution = want;
        }

        /// <summary>Keeps every MenuKit canvas - the pause menu, the settings
        /// pages, the bench - on the right design column when the screen flips
        /// between a handheld's and a monitor's (a fullscreen toggle, a window
        /// dragged narrower). Anchored layouts need nothing more.</summary>
        sealed class DesignHeightKeeper : MonoBehaviour
        {
            Canvas c;
            float drawnAt;
            void LateUpdate()
            {
                if (c == null) c = GetComponent<Canvas>();
                Rescale(c);
                // Letters are cut for the scale they are first drawn at; a window made bigger only stretches them. Cut again.
                if (c != null && !Mathf.Approximately(drawnAt, c.scaleFactor))
                {
                    if (drawnAt > 0f) Resharpen(c);
                    drawnAt = c.scaleFactor;
                }
            }
        }

        /// <summary>Every text of this canvas drawn afresh, at the scale the canvas has now.</summary>
        public static void Resharpen(Canvas canvas)
        {
            if (canvas == null) return;
            foreach (var t in canvas.GetComponentsInChildren<Text>()) t.SetVerticesDirty();
        }

        /// <summary>
        /// Watches the screen's size and safe area and says - ONCE - when it has
        /// settled on a new value (unchanged for two frames, so a window being
        /// dragged is laid out once, at the end).
        ///
        /// The owner, 2026-10-04: "Whenever I restart in web browser, a lot of
        /// the menu is off the screen. I have to start a race, then exit race,
        /// returning to menu for it to be properly sized." A WebGL canvas
        /// settles its size AFTER the first frame (the page's CSS, the device
        /// pixel ratio, fullscreen), and the front end's columns are computed
        /// from the screen's aspect (HalfWidth, DesignHeight) when a page is
        /// built - so the first build was laid out for a screen that stopped
        /// existing a frame later, and nothing built it again until a scene
        /// change. The front ends ask this every frame and re-lay out on true.
        /// </summary>
        public sealed class ScreenWatch
        {
            Vector2 size;
            Rect safe;
            int quiet = -1;

            public ScreenWatch()
            {
                size = new Vector2(ScreenW, ScreenH);
                safe = Screen.safeArea;
            }

            public bool Settled()
            {
                var now = new Vector2(ScreenW, ScreenH);
                var sa = Screen.safeArea;
                if (now != size || sa != safe) { size = now; safe = sa; quiet = 2; return false; }
                if (quiet > 0 && --quiet == 0) return true;
                return false;
            }
        }

        public static RectTransform Panel(Transform parent, string name, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = color;
            var rt = img.rectTransform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            return rt;
        }

        public static RectTransform Rect(Transform parent, string name,
            Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, Color? bg = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt;
            if (bg.HasValue)
            {
                var img = go.AddComponent<Image>();
                img.color = bg.Value;
                rt = img.rectTransform;
            }
            else rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchor; rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        /// <summary>
        /// A rect defined by its EDGES rather than by a fixed size — the only way
        /// to lay out chrome that has to survive an unknown canvas height.
        /// Offsets are in canvas units: left/right from their anchors, bottom
        /// from the bottom anchor, top from the top anchor (negative = inward).
        /// </summary>
        public static RectTransform Stretch(Transform parent, string name,
            Vector2 anchorMin, Vector2 anchorMax,
            float left, float right, float bottom, float top, Color? bg = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt;
            if (bg.HasValue)
            {
                var img = go.AddComponent<Image>();
                img.color = bg.Value;
                rt = img.rectTransform;
            }
            else rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, top);
            return rt;
        }

        /// <summary>
        /// Turn a rect into a vertical scroll viewport and return the CONTENT
        /// rect that children should be parented to.
        ///
        /// The header comment above used to say lists paginate rather than
        /// scroll, "what PS1-era menus actually did". That held while the design
        /// column was 720 units tall. On a handheld column of 460 it stopped
        /// holding: the blacklist board alone is ten rows, and paginating a
        /// ten-row list into three pages is worse than a flick.
        /// </summary>
        public static RectTransform ScrollBody(RectTransform viewport)
        {
            // The viewport needs a raycastable graphic or the scroll is dead.
            //
            // A ScrollRect is dragged via events the EventSystem routes from
            // whatever Graphic was under the finger. Labels here are all
            // raycastTarget = false (they must be, or they would swallow clicks
            // meant for the buttons behind them), and a bare RectTransform is
            // not hit-testable at all — so a drag on a label or on empty space
            // hit NOTHING and scrolled NOTHING. Only a drag that happened to
            // start on a button worked, which is a coin-toss the player loses:
            // the garage's repair buttons sat below the fold and could not be
            // reached, reported as "options are off screen".
            //
            // A fully transparent Image is still raycastable, and being on the
            // viewport it sits behind the content, so it only catches what the
            // content did not.
            var catcher = viewport.gameObject.AddComponent<Image>();
            catcher.color = new Color(0f, 0f, 0f, 0f);
            catcher.raycastTarget = true;

            viewport.gameObject.AddComponent<RectMask2D>();
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();

            var go = new GameObject("Content");
            go.transform.SetParent(viewport, false);
            var content = go.AddComponent<RectTransform>();
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            // Height is meaningless until FitScrollContent runs; deliberately
            // NOT read off viewport.rect, which has not resolved this frame.
            content.sizeDelta = Vector2.zero;

            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            // Clamped, not elastic: a menu that bounces reads as a web page.
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40f;
            scroll.decelerationRate = 0.12f;
            return content;
        }

        /// <summary>
        /// Size a scroll content rect to whatever was just built into it.
        ///
        /// Measures from the children's ASSIGNED anchoredPosition and sizeDelta,
        /// never from rect.height — those are values we set ourselves this frame,
        /// while rect is whatever the layout system last resolved, which for a
        /// rect created this frame is nothing. Reading rect here would be the
        /// same stale-rect trap that produced the bunched tab bar and the
        /// overlapping wizard rows.
        /// </summary>
        /// <summary>
        /// Slack left under the last row of a scroll page.
        ///
        /// Named because a page that has to KNOW whether it fits must subtract
        /// it: content is sized to (lowest row + this), so a column filled
        /// exactly to the bottom edge of its viewport still comes out one
        /// padding taller than the viewport and scrolls. The usable budget is
        /// viewport MINUS this, not viewport.
        /// </summary>
        public const float ScrollPad = 28f;

        public static void FitScrollContent(RectTransform content, float viewportHeight,
                                            float padding = ScrollPad)
        {
            float lowest = 0f;
            for (int i = 0; i < content.childCount; i++)
            {
                if (!(content.GetChild(i) is RectTransform rt)) continue;
                // Only top-anchored children describe a top-down flow; anything
                // else is anchored to an edge and does not extend the column.
                if (rt.anchorMin.y < 0.999f || rt.anchorMax.y < 0.999f) continue;
                float bottom = rt.anchoredPosition.y - rt.sizeDelta.y * rt.pivot.y;
                if (bottom < lowest) lowest = bottom;
            }
            // Never shorter than the viewport: a content rect smaller than what
            // shows it lets ScrollRect drift the whole page around.
            content.sizeDelta = new Vector2(0f, Mathf.Max(-lowest + padding, viewportHeight));
        }

        static readonly Unity.Profiling.ProfilerMarker LabelMade = new Unity.Profiling.ProfilerMarker("Kit.Label");

        public static Text Label(Transform parent, string text, int size,
            Vector2 anchor, Vector2 pos, TextAnchor align = TextAnchor.MiddleLeft,
            Color? color = null, float width = 560f, float height = 40f, bool bold = false)
        {
            using var _ = LabelMade.Auto();
            var go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<SafeText>();
            t.font = Font;
            // Hard floor on type size. This menu is played on a phone held at
            // arm's length, and a number of call sites were asking for 13-15,
            // which is fine on a monitor and unreadable on a handset. Enforcing
            // it here fixes every screen at once rather than trusting each call.
            t.fontSize = Mathf.Max(size, MinLabelSize);
            t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            t.alignment = align;
            t.color = color ?? Color.white;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            t.text = text;
            // A hard outline on all four sides rather than a drop shadow: PS1
            // menus outlined their type because it holds up against any
            // background, and it reads as crisper than a soft offset shadow at
            // the small sizes a phone actually renders.
            var ol = go.AddComponent<Outline>();
            ol.effectColor = new Color(0f, 0f, 0f, 0.95f);
            ol.effectDistance = new Vector2(1.6f, -1.6f);
            var rt = t.rectTransform;
            rt.anchorMin = anchor; rt.anchorMax = anchor;
            // Pivot X follows the ALIGNMENT so x means the text's own edge;
            // pivot Y still follows the anchor, because the tabs stack downward
            // from the top and rely on that.
            rt.pivot = new Vector2(PivotXFor(align), anchor.y);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(width, height);
            return t;
        }

        /// <summary>
        /// A label that WRAPS inside <paramref name="width"/> and reports the
        /// height it took, so the caller moves down by what was drawn. For any
        /// sentence that can outgrow a column: every Label is one line that
        /// ignores its width, and with the type floor lifting 14-19 pt requests
        /// to 20 a sentence written for a desktop column ran off a tablet's
        /// (owner, 2026-09-26: "no text should clip in the game").
        /// </summary>
        public static Text Para(Transform parent, string text, int size, Vector2 anchor, Vector2 pos,
            out float usedHeight, TextAnchor align = TextAnchor.UpperLeft, Color? color = null,
            float width = 560f, bool bold = false)
        {
            var t = Label(parent, text, size, anchor, pos, align, color, width, 40f, bold);
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            var rt = t.rectTransform;
            // Top edge at pos whatever the anchor: the text grows DOWN the
            // column, the way the callers stack.
            rt.pivot = new Vector2(rt.pivot.x, 1f);
            usedHeight = Mathf.Ceil(t.preferredHeight) + 2f;
            rt.sizeDelta = new Vector2(width, usedHeight);
            return t;
        }

        /// <summary>
        /// Keep a ONE-LINE label inside <paramref name="width"/>: when it is
        /// wider, cut it at a word and end it with an ellipsis. For list rows
        /// and headlines, where a second line would collide with the next row
        /// and the full text is available elsewhere (the log, the car page).
        /// </summary>
        public static void FitOneLine(Text t, float width)
        {
            if (t == null || string.IsNullOrEmpty(t.text) || t.preferredWidth <= width) return;
            string full = t.text;
            int lo = 0, hi = full.Length;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                t.text = full.Substring(0, mid).TrimEnd() + "…";
                if (t.preferredWidth <= width) lo = mid; else hi = mid - 1;
            }
            string cut = full.Substring(0, lo);
            int space = cut.LastIndexOf(' ');
            if (space > lo / 2) cut = cut.Substring(0, space);
            t.text = cut.TrimEnd(' ', ',', ';', ':', '·', '—', '-') + "…";
        }

        /// <summary>
        /// A tab or page-door button's caption in a narrow cell (five pages on
        /// a 4:3 column leave ~125 units a cell): down to the type floor, never
        /// below it - the only shrink an eight-letter tab name ever needs.
        /// </summary>
        public static void FitTabLabel(Button b, float width)
        {
            var t = b != null ? b.GetComponentInChildren<Text>() : null;
            if (t == null || t.fontSize <= MinLabelSize) return;
            if (t.preferredWidth > width - 8f) t.fontSize = MinLabelSize;
        }

        /// <summary>How wide a tab's name stands at the type floor, the smallest it is ever drawn.</summary>
        public static float TabLabelWidth(string s)
        {
            Font.RequestCharactersInTexture(s, MinLabelSize, FontStyle.Bold);
            float w = 0f;
            foreach (char c in s) if (Font.GetCharacterInfo(c, out var ci, MinLabelSize, FontStyle.Bold)) w += ci.advance;
            return w;
        }

        public static Button Button(Transform parent, string label, Vector2 anchor,
            Vector2 pos, Vector2 size, UnityEngine.Events.UnityAction onClick,
            int fontSize = Body, Color? bg = null)
        {
            var go = new GameObject("Btn_" + label);
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = bg ?? BtnBg;
            var rt = img.rectTransform;
            rt.anchorMin = anchor; rt.anchorMax = anchor;
            rt.pivot = new Vector2(anchor.x, anchor.y);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            // A hairline top edge. PS1 interfaces leaned on hard 1px rules to
            // separate blocks — no gradients, no soft shadows, no rounded
            // corners — and it is what makes a flat colour field read as a
            // deliberate panel rather than as an untextured rectangle.
            bool enabled = onClick != null;
            var edge = new GameObject("Edge");
            edge.transform.SetParent(go.transform, false);
            var ei = edge.AddComponent<Image>();
            ei.color = enabled ? Line : new Color(1f, 1f, 1f, 0.10f);
            ei.raycastTarget = false;
            var ert = ei.rectTransform;
            ert.anchorMin = new Vector2(0f, 1f); ert.anchorMax = new Vector2(1f, 1f);
            ert.pivot = new Vector2(0.5f, 1f);
            ert.offsetMin = new Vector2(0f, -2f); ert.offsetMax = Vector2.zero;

            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.35f, 1.35f, 1.45f);
            colors.pressedColor = new Color(1f, 0.80f, 0.30f);
            // The pad cursor. UGUI's default selectedColor is 0.96 grey, which
            // against a white normalColor is invisible — so once these menus
            // grew keyboard/pad navigation there was a cursor moving around
            // that nobody could see. Gold, and brighter than the mouse hover,
            // because selection is where the pad is and hover is only where the
            // mouse happens to rest.
            colors.selectedColor = new Color(1.60f, 1.30f, 0.60f);
            colors.disabledColor = new Color(0.7f, 0.7f, 0.7f);
            btn.colors = colors;
            if (enabled) btn.onClick.AddListener(onClick);
            btn.interactable = enabled;

            var t = Label(go.transform, label, fontSize, new Vector2(0.5f, 0.5f),
                Vector2.zero, TextAnchor.MiddleCenter,
                enabled ? Color.white : new Color(0.60f, 0.60f, 0.68f),
                size.x, size.y, bold: true);
            // Stretch the caption to the button rather than freezing it at the
            // size passed in. Callers legitimately re-anchor a button after
            // creation (the tab bar divides itself by fraction), and a label
            // pinned to the original size silently collapsed to nothing.
            var lrt = t.rectTransform;
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.pivot = new Vector2(0.5f, 0.5f);
            lrt.offsetMin = new Vector2(6f, 0f);
            lrt.offsetMax = new Vector2(-6f, 0f);
            return btn;
        }

        /// <summary>
        /// Mark a tab button as the one the player is looking at.
        ///
        /// The first version of this was `bg = Accent` plus `text = black`, and
        /// it was reported as unreadable. Three separate things were fighting:
        ///
        ///   * Every <see cref="Label"/> carries a hard black Outline on all
        ///     four sides. Black type wearing a black outline is drawn four
        ///     times around glyphs the same colour as the outline, so the
        ///     strokes thicken and the counters fill in — the "smudged" look.
        ///   * A Button MULTIPLIES its image by the ColorBlock, and the pad
        ///     cursor's tint is (1.60, 1.30, 0.60). Against a gold fill that
        ///     clips to pure saturated yellow, so the selected tab lost its
        ///     shading the moment the cursor touched it.
        ///   * A solid gold block next to seven dark ones is the loudest thing
        ///     on a screen whose accent colour also means "this is the value
        ///     that changed".
        ///
        /// So the selection is carried by a DARK gold-tinted panel, gold bold
        /// type, and a hard rule along the bottom edge. The rule is the part
        /// that cannot be washed out by any colour multiplier, which is what
        /// makes it the signal rather than the decoration.
        /// </summary>
        public static void MarkTab(Button b, bool on)
        {
            if (b == null) return;

            if (b.targetGraphic is Image img) img.color = on ? TabOnBg : BtnBg;

            var c = b.colors;
            // Gentler tints on the selected tab: it starts brighter, so the
            // same multipliers that read as "the cursor is here" on a dark cell
            // read as "this cell is on fire" on this one.
            c.highlightedColor = on ? new Color(1.20f, 1.18f, 1.12f)
                                    : new Color(1.35f, 1.35f, 1.45f);
            c.selectedColor = on ? new Color(1.34f, 1.24f, 1.00f)
                                 : new Color(1.60f, 1.30f, 0.60f);
            b.colors = c;

            var t = b.GetComponentInChildren<Text>();
            if (t != null)
            {
                t.color = on ? Accent : Color.white;
                var ol = t.GetComponent<Outline>();
                if (ol != null)
                    ol.effectColor = new Color(0f, 0f, 0f, on ? 0.75f : 0.95f);
            }

            // Found by name rather than kept in a field: these buttons are
            // rebuilt by the page that owns them and a cached reference would
            // outlive the object it points at.
            var mark = b.transform.Find("TabMark");
            if (!on)
            {
                if (mark != null) mark.gameObject.SetActive(false);
                return;
            }
            if (mark == null)
            {
                var go = new GameObject("TabMark");
                go.transform.SetParent(b.transform, false);
                var mi = go.AddComponent<Image>();
                mi.color = Accent;
                mi.raycastTarget = false;
                var mrt = mi.rectTransform;
                mrt.anchorMin = new Vector2(0f, 0f);
                mrt.anchorMax = new Vector2(1f, 0f);
                mrt.pivot = new Vector2(0.5f, 0f);
                mrt.offsetMin = Vector2.zero;
                mrt.offsetMax = new Vector2(0f, 4f);
                mark = go.transform;
            }
            mark.gameObject.SetActive(true);
            // Under the caption, which is stretched over the whole button: a
            // 4-unit rule drawn first would be hidden by the label's own
            // (transparent) rect only if the label came later, so pin the order.
            mark.SetAsLastSibling();
        }

        /// <summary>
        /// The GT2 blueprint grid: faint steel-blue lines over the charcoal,
        /// exactly the backdrop the HTML game draws behind its Parts Lineup
        /// and pause screens (gt2Chrome.drawGt2Backdrop — line colour
        /// rgba(120,140,170,0.07) on a 16 px cell). "Especially the racing
        /// grid background" is the owner's own words for what these menus
        /// were missing. Non-interactive, tiled from a 32 px texture, and
        /// pitched against CANVAS units so the cells stay square at any
        /// resolution — the same lesson the scanlines learned.
        /// </summary>
        /// <summary>Default alpha is DOUBLE the HTML game's 0.07: at GT2's own
        /// strength the lines measured under 4% luminance delta here and
        /// vanished beneath the scanline overlay — the first preview render
        /// showed charcoal and no grid at all. The owner asked for this
        /// pattern by name; it has to be visible to be an answer.</summary>
        public static void GridBackdrop(Transform parent, float alpha = 0.17f)
        {
            var go = new GameObject("GridBackdrop");
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<RawImage>();
            img.raycastTarget = false;
            // Texture assigned by GridTiler, which is the only thing that
            // knows the device-pixel pitch it has to be sized to.
            img.color = new Color(0.47f, 0.55f, 0.67f, alpha);
            var rt = img.rectTransform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            go.AddComponent<GridTiler>();
        }

        /// <summary>
        /// THE GRID HAS TO LAND ON WHOLE DEVICE PIXELS, and until this pass it
        /// did not.
        ///
        /// Reported from a phone as "the grid for menus on mobile is not
        /// symmetrical and looks like plaid", which is exactly what it was. The
        /// old version tiled a 32-texel texture whose line was ONE texel and
        /// asked for `size / 26` copies of it: so one copy covered 26 canvas
        /// units, the line inside it covered 26/32 of a unit, and after the
        /// canvas scaler that landed on some fraction of a device pixel. A line
        /// that falls between two pixels either vanishes or lights both — so
        /// the spacing wandered, the weight alternated, and a square grid came
        /// out woven.
        ///
        /// Two things fix it and both are necessary:
        ///
        ///   * THE PITCH IS ROUNDED TO WHOLE DEVICE PIXELS. Every line then
        ///     starts on a pixel boundary and they are all the same distance
        ///     apart. Rounding the CELL rather than nudging the uvRect is what
        ///     makes it exact rather than nearly right.
        ///   * THE TEXTURE IS REBUILT AT THAT PITCH, one line texel in
        ///     `pitch` texels. One texel is then one device pixel, so the line
        ///     is exactly one pixel wide everywhere instead of a fraction of
        ///     one somewhere.
        ///
        /// The texture is shared and rebuilt only when the pitch actually
        /// changes, which is on a resize or an orientation flip and never on a
        /// frame.
        /// </summary>
        [ExecuteAlways]
        class GridTiler : MonoBehaviour
        {
            /// <summary>Target cell, in canvas units. The nearest whole number
            /// of device pixels to this is what gets drawn.</summary>
            const float Cell = 26f;

            void OnEnable() => Apply();
            void OnRectTransformDimensionsChange() => Apply();
            void LateUpdate() => Apply();

            void Apply()
            {
                var img = GetComponent<RawImage>();
                var rt = transform as RectTransform;
                if (img == null || rt == null) return;
                var size = rt.rect.size;
                if (size.x <= 0f || size.y <= 0f) return;

                // Canvas units to device pixels. A canvas with no scaler
                // reports 1, which is the identity this wants anyway.
                var canvas = img.canvas;
                float scale = canvas != null && canvas.scaleFactor > 0.01f
                            ? canvas.scaleFactor : 1f;
                // At least four pixels, or the "grid" is a solid wash.
                int pitch = Mathf.Max(4, Mathf.RoundToInt(Cell * scale));

                img.texture = GridTex(pitch);
                // Copies across = device pixels across / pixels per cell. The
                // uvRect is in copies, so this is the whole conversion.
                var want = new Rect(0f, 0f, size.x * scale / pitch, size.y * scale / pitch);
                if (img.uvRect != want) img.uvRect = want;
            }
        }

        static Texture2D gridTex;
        static int gridTexPitch = -1;

        /// <summary>A grid cell exactly <paramref name="pitch"/> texels square
        /// with a one-texel line down two of its edges. Sized to the pitch
        /// rather than to a round number so that one texel is one device pixel
        /// — see <see cref="GridTiler"/> for why that matters.</summary>
        static Texture2D GridTex(int pitch)
        {
            if (gridTex != null && gridTexPitch == pitch) return gridTex;
            if (gridTex != null) Object.DestroyImmediate(gridTex);
            gridTexPitch = pitch;
            gridTex = new Texture2D(pitch, pitch, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Repeat,
                hideFlags = HideFlags.DontSave,
            };
            var clear = new Color(0f, 0f, 0f, 0f);
            var line = Color.white;   // tinted by the RawImage colour
            var px = new Color[pitch * pitch];
            for (int y = 0; y < pitch; y++)
                for (int x = 0; x < pitch; x++)
                    px[y * pitch + x] = (x == 0 || y == 0) ? line : clear;
            gridTex.SetPixels(px);
            gridTex.Apply();
            return gridTex;
        }

        /// <summary>
        /// Scanline overlay. Cheap, non-interactive, and the single strongest
        /// signal that a crisp modern UI belongs to a PS1-era game — the menus
        /// otherwise read as a different product from the 320x240 race view.
        /// </summary>
        public static void Scanlines(Transform parent, float alpha = 0.16f)
        {
            var go = new GameObject("Scanlines");
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<RawImage>();
            img.raycastTarget = false;
            img.texture = ScanTex();
            img.color = new Color(1f, 1f, 1f, alpha);
            var rt = img.rectTransform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            // Tile against the CANVAS height, not Screen.height: the two differ
            // whenever the scaler is active, and using the screen made the line
            // pitch drift with resolution until it washed out to flat grey.
            go.AddComponent<ScanlineTiler>();
        }

        /// <summary>Keeps the scanline pitch at one line per 3 canvas units as
        /// the rect resolves and on any later resize.</summary>
        class ScanlineTiler : MonoBehaviour
        {
            RawImage img;
            RectTransform rt;
            float lastHeight = -1f;

            void Awake() { img = GetComponent<RawImage>(); rt = GetComponent<RectTransform>(); }

            void LateUpdate()
            {
                float h = rt.rect.height;
                if (h <= 0f || Mathf.Approximately(h, lastHeight)) return;
                lastHeight = h;
                img.uvRect = new Rect(0f, 0f, 1f, h / 3f);
            }
        }

        static Texture2D scanTex;
        static Texture2D ScanTex()
        {
            if (scanTex != null) return scanTex;
            scanTex = new Texture2D(1, 2, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Repeat,
            };
            scanTex.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.85f));
            scanTex.SetPixel(0, 1, new Color(0f, 0f, 0f, 0f));
            scanTex.Apply();
            return scanTex;
        }

        /// <summary>Money with RG2's sign convention: green when the delta is
        /// income, red when it is a cost.</summary>
        public static string Money(int amount) => "$" + amount.ToString("N0");
    }
}
