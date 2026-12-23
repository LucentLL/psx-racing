using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing
{
    /// <summary>
    /// SHOW FPS: frames per second, the average frame time, and the WORST frame
    /// in the last half second, in one small line up the left edge of the screen.
    ///
    /// ITS OWN PLACE (12-23): at the foot of the screen it was drawn through the
    /// inspection page's "THE CAR IS ON STANDS". Every page, the race and the
    /// walk-ins leave a margin at the sides (2.5 % on a page, 18 units beside the
    /// touch wheel and pedals, 24 beside the race's MENU button), so the line
    /// stands in it, turned a quarter, from under a phone's race map down
    /// (<see cref="PlaceOn"/>; the page pictures and the click-through check it).
    ///
    /// For the owner's "60fps minimum, preferably 120" on the phone they test
    /// on. The worst frame is the number that matters: an average of 60 made of
    /// fifty-five 14 ms frames and five 50 ms hitches is a game that stutters,
    /// and only the worst frame says so. It is the one line a playtest report
    /// needs ("Harbor Point, 72 fps, worst 31 ms").
    ///
    /// One object for the whole session, made before the first scene rather
    /// than by a scene, because the menus and the walk-in scenes have no
    /// PSXBootstrap and a readout that only exists in a race cannot compare a
    /// race to a menu. It also applies the FRAME RATE setting once for those
    /// same scenes.
    /// </summary>
    public class FpsOverlay : MonoBehaviour
    {
        const float Window = 0.5f;

        // The place, in this canvas's units (1280 x 720, half width half height).
        const int FontSize = 14;
        const float FromEdge = 3f, Thick = 14f;

        /// <summary>The FPS line up the left edge; the same under a phone's camera hole on that side (it is at half
        /// the height, and no page moves in for one); the city's line down the right edge, only while the city is there:
        /// the car's panel of the shop pages reaches that far.</summary>
        public enum Spot { Fps, FpsUnderHole, City }

        /// <summary>How far down the screen a line begins, and its length: the FPS line under a phone's race map
        /// and above a computer page's taskbar (93.5 %); the city's under a page's header and tab strip (21.9 %).</summary>
        static (float top, float len) At(Spot spot) =>
            spot == Spot.City ? (0.225f, 490f)
            : spot == Spot.Fps ? (RaceHUD.TouchMapTopFrac + RaceHUD.TouchMapFrac + 0.005f, 285f) : (0.555f, 215f);

        bool underHole;

        /// <summary>Where a line stands on a screen of this shape, from its lower left corner, in the units
        /// <paramref name="w"/> and <paramref name="h"/> are given in. The checks measure every page against it.</summary>
        public static Rect PlaceOn(float w, float h, Spot spot)
        {
            float s = Mathf.Sqrt(w / 1280f * (h / 720f));   // (CanvasScaler, match 0.5)
            var (top, len) = At(spot);
            return new Rect(spot == Spot.City ? w - (FromEdge + Thick) * s : FromEdge * s, h * (1f - top) - len * s, Thick * s, len * s);
        }

        void Place()
        {
            var safe = Screen.safeArea;
            underHole = safe.xMin > 1f && safe.xMin > Screen.width - safe.xMax;
            Lay(text, underHole ? Spot.FpsUnderHole : Spot.Fps);
            Lay(cityText, Spot.City);
        }

        /// <summary>Read upward on the left edge, downward on the right; a line grows down from its place's top.</summary>
        static void Lay(Text t, Spot spot)
        {
            bool right = spot == Spot.City;
            var (top, len) = At(spot);
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(right ? 1f : 0f, 1f - top);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(len, Thick);
            rt.anchoredPosition = new Vector2((right ? -1f : 1f) * (FromEdge + Thick * 0.5f), -len * 0.5f);
            rt.localRotation = Quaternion.Euler(0f, 0f, right ? -90f : 90f);
            t.alignment = right ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight;
        }

        static FpsOverlay instance;

        Canvas canvas;
        Text text, cityText;
        float acc, worst;
        int frames;
        // Draw and SetPass counts, where the player exposes them (release
        // players report some render counters and not others; a recorder
        // that is not Valid, or reads 0, is left off the line).
        Unity.Profiling.ProfilerRecorder drawRec, setPassRec;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            FrameRatePrefs.Apply();
            if (instance != null) return;
            var go = new GameObject("FpsOverlay");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<FpsOverlay>();
            instance.Build();
        }

        void Build()
        {
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // Over everything, menus included: it measures them too.
            canvas.sortingOrder = 400;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;

            var go = new GameObject("Line", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            text = go.AddComponent<SafeText>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = FontSize;
            text.fontStyle = FontStyle.Bold;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            text.color = new Color(0.85f, 1f, 0.85f);
            HudOnTop.AddOutline(go, 1f, 1);   // a dark edge on every side: it stands on teal, on sky and on road as well as on black

            // THE CITY LINE (Charlotte refinement WP-01), up the other edge: live
            // tiles and colliders, the slowest tile build of the last ten
            // seconds (a tile builds in one frame, so that is the worst hitch
            // streaming caused), and the draw / SetPass counts. Only while a
            // CityWorld is streaming; blank everywhere else.
            var cgo = new GameObject("CityLine", typeof(RectTransform));
            cgo.transform.SetParent(transform, false);
            cityText = cgo.AddComponent<Text>();
            cityText.font = text.font;
            cityText.fontSize = FontSize;
            cityText.horizontalOverflow = HorizontalWrapMode.Overflow;
            cityText.verticalOverflow = VerticalWrapMode.Overflow;
            cityText.raycastTarget = false;
            cityText.color = new Color(0.85f, 0.95f, 1f);
            HudOnTop.AddOutline(cgo, 1f, 1);
            Place();

            canvas.enabled = FpsOverlayPrefs.Enabled;
        }

        void OnEnable()
        {
            drawRec = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Draw Calls Count");
            setPassRec = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "SetPass Calls Count");
        }

        void OnDisable()
        {
            drawRec.Dispose();
            setPassRec.Dispose();
        }

        /// <summary>The CITY line: blank unless a CityWorld is streaming.</summary>
        string CityLine()
        {
            var w = City.CityWorld.Active;
            if (w == null) return "";
            var sb = new System.Text.StringBuilder("CITY ");
            sb.Append(w.LiveTiles).Append(" tiles  ").Append(w.LiveColliders).Append(" colliders  build max ")
              .Append(City.CityWorld.RecentMaxBuildMs(10f).ToString("0.0")).Append(" ms");
            if (drawRec.Valid && drawRec.LastValue > 0) sb.Append("  ").Append(drawRec.LastValue).Append(" draws");
            if (setPassRec.Valid && setPassRec.LastValue > 0) sb.Append("  ").Append(setPassRec.LastValue).Append(" SetPass");
            return sb.ToString();
        }

        void Update()
        {
            bool on = FpsOverlayPrefs.Enabled;
            if (canvas.enabled != on) canvas.enabled = on;
            if (!on) { acc = 0f; frames = 0; worst = 0f; return; }

            float dt = Time.unscaledDeltaTime;
            acc += dt; frames++;
            if (dt > worst) worst = dt;
            if (acc < Window) return;

            Place();   // (the window's shape, the phone turned round)
            float fps = frames / acc;
            text.text = Mathf.RoundToInt(fps) + " FPS  " +
                        (acc / frames * 1000f).ToString("0.0") + " ms  worst " +
                        (worst * 1000f).ToString("0") + " ms" +
                        (underHole ? "" : FrameRatePrefs.Max ? "  MAX" : "  60 CAP");   // (no room for it there)
            // Green when the worst frame met 60, amber when only the average
            // did, red when neither.
            text.color = worst <= 1f / 58f ? new Color(0.55f, 1f, 0.55f)
                       : fps >= 58f ? new Color(1f, 0.8f, 0.3f)
                       : new Color(1f, 0.4f, 0.35f);
            cityText.text = CityLine();
            acc = 0f; frames = 0; worst = 0f;
        }
    }
}
