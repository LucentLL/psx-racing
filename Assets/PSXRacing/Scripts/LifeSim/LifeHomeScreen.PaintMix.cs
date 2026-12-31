using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// PAINT SLIDERS (paint-1224, the owner's slide 4; LAB row "paintmix"): COLOURWORKS' page with hue,
    /// saturation and brightness under the ready-made colours. The car beside the page is repainted while a slider moves:
    /// two numbers of one material (CarViewer.Repaint), no page built again. The bars show what each would give.
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>What the sliders stand at, and the car they were set from.</summary>
        float mixH, mixS, mixB;
        string mixCar;
        /// <summary>The turntable shows the car as the shop hands it back (another colour than today's is in the gun).</summary>
        bool mixDone;
        Text mixWord;
        Image mixSwatch, mixTile;
        readonly Text[] mixValue = new Text[3];
        static readonly Texture2D[] mixBar = new Texture2D[3];
        static readonly string[] MixNames = { "HUE", "SATURATION", "BRIGHTNESS" };

        void BuildPaintMix(OwnedCar car, CarModelDef def, int worn, int show)
        {
            const float G = 8f;
            var spec = CarCatalog.Get(car);
            StripName(colorCall != "" ? "ON THE PHONE: " + (Places.ById(colorCall)?.name ?? "") : CarWhere.PaintShopName(S, car).ToUpperInvariant());
            StripExit();
            var booth = Paint.InBooth(S, car);
            string elsewhere = CarWhere.RefuseWork(S, car, CarWhere.VenuePaint);
            int price = Clubs.PaintPrice(S, car, Paint.Cost(car));
            float y = CdTop, bh = CdTight ? 60f : 72f;
            if (colorCall == "") CounterPanel(ref y, car, CarWhere.VenuePaint);
            if (mixCar != car.id || paintPick < 0) { PaintMix.ToSliders(PaintMix.PaintOf(def, show), out mixH, out mixS, out mixB); mixCar = car.id; }
            mixDone = show != worn;

            // the one button, at the foot
            bool can = S.money >= price && booth == null && elsewhere == null;
            bool dents = BodyShop.Dented(S, car);   // life148: told before it is painted over
            string label = booth != null ? "IN THE BOOTH  ·  " + CarWhere.ReadyLabel(S, car).ToUpperInvariant() : "SPRAY IT  ·  " + MenuKit.Money(price);
            string under = booth != null ? "IT COMES BACK " + Paint.LabelOf(def, Paint.IndexOf(def, booth.paintSkin) >= 0 ? Paint.IndexOf(def, booth.paintSkin) : worn) + ", WASHED, PANELS LIKE NEW"
                : elsewhere != null ? (elsewhere.StartsWith("car is") ? "THE " : "") + elsewhere.ToUpperInvariant()
                : S.money < price ? "YOU HAVE " + MenuKit.Money(S.money)
                : dents ? "THE DENTS STAY IN IT  ·  SEE THE BODY WORK FIRST"
                : "THEY KEEP IT OVERNIGHT  ·  BACK WASHED, PANELS LIKE NEW";
            if (!ColorCallFoot(car, price, CdFloor + bh, bh)) CdAction("Btn_SPRAY", label, under, ColL, CdFloor + bh, BodyDoor(car, CdFloor + bh, bh), bh, MenuKit.Accent, can && dents ? () => OpenBody(car, true) : can ? BookIt(car, () =>
            {
                int pick = paintPick >= 0 ? paintPick : worn;
                string err = Paint.Respray(S, car, pick);
                if (err == null) { paintPick = -1; mixCar = null; }
                Booked(err, "BOOKED IN — " + Paint.LabelOf(def, pick));
            }) : null, null, 26);

            // what is on the car, and what is in the gun
            float half = ColW * 0.5f;
            CdName("ON THE CAR: " + Paint.LabelOf(def, worn), ColL, y - 3f, half - 8f);
            var sw = EvRound(body, "MixSwatch", ColL + half, y, 54f, 30f, Paint.SwatchOf(def, show), 6f);
            mixSwatch = sw.GetComponent<Image>();
            mixWord = EvLine("LIGHT PURPLE", 24, ColL + half + 64f, y, half - 64f, 30f, Color.white, TextAnchor.MiddleLeft, true, null, 0.9f);
            mixWord.text = "IN THE GUN: " + Paint.LabelOf(def, show);
            MixFit(mixWord, half - 64f);
            y -= 30f + G;

            // the colours that came with the car, in one row, and before them the mixed one it wears today (the way back to it);
            // left out where a phone at home has no height for them
            float foot = CdFloor + bh + G, room = y - foot;
            float tileH = room > 3f * 44f + 3f * G + 40f ? Mathf.Clamp(room - 3f * 62f - 3f * G, 40f, 56f) : 0f;
            mixTile = null;
            if (tileH > 0f)
            {
                int own = PaintMix.IsMix(worn) ? 1 : 0, n = def.SkinCount + own;
                float w = Mathf.Min((ColW - (n - 1) * G) / n, 260f), sh = tileH - 16f;
                for (int i = 0; i < n; i++)
                {
                    int idx = i < own ? worn : i - own;
                    bool picked = idx == show, words = w >= 128f;
                    var b = CdButton(i < own ? "Btn_COLOUR_WORN" : "Btn_COLOUR_" + idx, ColL + i * (w + G), y, w, tileH, picked ? CdAmberBg : CdPressBg, () =>
                    {
                        paintPick = idx;
                        PaintMix.ToSliders(PaintMix.PaintOf(def, idx), out mixH, out mixS, out mixB);
                        Rebuild();
                    });
                    if (picked) mixTile = b.GetComponent<Image>();
                    float l = -w * 0.5f, sw2 = words ? sh * 1.3f : w - 20f;
                    EvRound(b.transform, "Swatch", l + 10f, -8f, sw2, sh, Paint.SwatchOf(def, idx), 6f);
                    if (words) EvLine(Paint.LabelOf(def, idx), 22, l + 18f + sw2, 0f, w - 26f - sw2, tileH, Color.white, TextAnchor.MiddleLeft, true, b.transform);
                }
                y -= tileH + G;
            }

            // the three sliders
            float rh = Mathf.Clamp((y - foot - 2f * G) / 3f, 34f, 74f);
            for (int i = 0; i < 3; i++) { MixRow(i, y, rh, car, spec, worn); y -= rh + G; }
            MixPaintBars();
        }

        /// <summary>A line whose words change on the page: one size, drawn narrower where they need it.</summary>
        static void MixFit(Text t, float w)
        {
            float k = Mathf.Min(0.9f, w / Mathf.Max(1f, EvTextW(t.text, t.fontSize, true)) * 0.98f);
            t.rectTransform.sizeDelta = new Vector2(w / k, t.rectTransform.sizeDelta.y);
            t.rectTransform.localScale = new Vector3(k, 1f, 1f);
        }

        void MixRow(int i, float y, float h, OwnedCar car, CarSpec spec, int worn)
        {
            float nameW = CdTight ? 150f : 170f, valW = 62f, barH = Mathf.Min(h - 14f, 38f);
            var row = EvRound(body, "Slider_" + MixNames[i], ColL, y, ColW, h, CdPressBg, 12f);
            float l = -ColW * 0.5f;   // (a child of the row is placed from the row's top centre)
            EvLine(MixNames[i], 22, l + 14f, 0f, nameW - 20f, h, Color.white, TextAnchor.MiddleLeft, true, row);
            mixValue[i] = EvLine("360", 22, l + ColW - valW - 6f, 0f, valW - 8f, h, MenuKit.Accent, TextAnchor.MiddleRight, true, row, 1f);

            // the bar catches the pointer over the row's whole height; a tap on the name changes nothing
            var track = PcRect(row, "Track", l + nameW, 0f, ColW - nameW - valW - 14f, h, new Color(0f, 0f, 0f, 0f));
            track.GetComponent<Image>().raycastTarget = true;
            RectTransform Fill(string name, Transform parent, float inset, float high)
            {
                var rt = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
                rt.SetParent(parent, false);
                rt.anchorMin = new Vector2(0f, 0.5f); rt.anchorMax = new Vector2(1f, 0.5f);
                rt.offsetMin = new Vector2(inset, -high * 0.5f); rt.offsetMax = new Vector2(-inset, high * 0.5f);
                return rt;
            }
            var edge = Fill("BarEdge", track, 0f, barH).gameObject.AddComponent<Image>();
            edge.color = new Color(0f, 0f, 0f, 0.75f); edge.raycastTarget = false;
            var bar = Fill("Bar", track, 3f, barH - 6f).gameObject.AddComponent<RawImage>();
            if (mixBar[i] == null)
                mixBar[i] = new Texture2D(i == 0 ? 128 : 48, 1, TextureFormat.RGBA32, false) { name = "Mix_" + MixNames[i], wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            bar.texture = mixBar[i]; bar.raycastTarget = false;
            var area = Fill("HandleArea", track, 9f, h - 6f);
            var knob = new GameObject("Handle", typeof(RectTransform)).AddComponent<Image>();
            knob.transform.SetParent(area, false);
            EvRounded(knob, 6f);
            knob.color = Color.white; knob.raycastTarget = false;
            knob.rectTransform.sizeDelta = new Vector2(18f, 0f);
            var hole = new GameObject("Core", typeof(RectTransform)).AddComponent<Image>();
            hole.transform.SetParent(knob.transform, false);
            hole.rectTransform.anchorMin = Vector2.zero; hole.rectTransform.anchorMax = Vector2.one;
            hole.rectTransform.offsetMin = new Vector2(7f, 5f); hole.rectTransform.offsetMax = new Vector2(-7f, -5f);
            hole.color = new Color(0f, 0f, 0f, 0.8f); hole.raycastTarget = false;

            var s = row.gameObject.AddComponent<PaintSlider>();
            s.targetGraphic = row.GetComponent<Image>();
            s.handleRect = knob.rectTransform;
            s.direction = Slider.Direction.LeftToRight;
            s.wholeNumbers = true;
            s.minValue = 0f; s.maxValue = i == 0 ? 359f : 100f;
            var c = s.colors;   // MenuKit's button tints: the picked row reads as a picked button
            c.normalColor = Color.white; c.highlightedColor = new Color(1.35f, 1.35f, 1.45f);
            c.pressedColor = c.selectedColor = new Color(1.60f, 1.30f, 0.60f);
            s.colors = c;
            s.SetValueWithoutNotify(i == 0 ? mixH : i == 1 ? mixS : mixB);
            float stood = s.value;
            s.onValueChanged.AddListener(v =>
            {
                if (v == stood) return;   // (the editor's Slider also sends its first layout as a change: the page would open on a mixed twin of today's paint)
                stood = v;
                if (i == 0) mixH = v; else if (i == 1) mixS = v; else mixB = v;
                paintPick = PaintMix.FromSliders(mixH, mixS, mixB);
                // the first step off today's colour dresses the car once: from then on it is shown as it will come back
                bool done = paintPick != worn;
                if (done != mixDone || !Viewer.Repaint(paintPick)) Viewer.ShowOwned(done ? Paint.AsDelivered(car) : car, spec, paintPick);
                mixDone = done;
                if (mixTile != null) { mixTile.color = CdPressBg; mixTile = null; }
                if (mixSwatch != null) mixSwatch.color = PaintMix.ColorOf(paintPick);
                if (mixWord != null) { mixWord.text = "IN THE GUN: " + PaintMix.NameOf(paintPick); MixFit(mixWord, ColW * 0.5f - 64f); }
                MixPaintBars();
            });
        }

        /// <summary>Each bar in the colours its slider would give, the other two where they stand.</summary>
        void MixPaintBars()
        {
            for (int i = 0; i < 3; i++)
            {
                var t = mixBar[i];
                if (mixValue[i] != null) mixValue[i].text = Mathf.RoundToInt(i == 0 ? mixH : i == 1 ? mixS : mixB).ToString();
                if (t == null) continue;
                var px = new Color32[t.width];
                for (int x = 0; x < px.Length; x++)
                {
                    float k = x / (px.Length - 1f);
                    // the hue bar is always a rainbow: on a grey car all of its colours would be the same grey
                    px[x] = PaintMix.ColorOf(i == 0 ? PaintMix.FromSliders(k * 359f, Mathf.Max(mixS, 70f), Mathf.Max(mixB, 70f))
                        : i == 1 ? PaintMix.FromSliders(mixH, k * 100f, Mathf.Max(mixB, 35f)) : PaintMix.FromSliders(mixH, mixS, k * 100f));
                }
                t.SetPixels32(px);
                t.Apply(false);
            }
        }
    }

    /// <summary>
    /// A slider whose left and right ALWAYS change it (the menu's cursor graph gives a wide row neighbours to the side), one
    /// fine step a press and faster while the key or the stick is held: a held key crosses the hues in about four seconds.
    /// </summary>
    public class PaintSlider : Slider
    {
        float last = -1f;
        int run;

        public override void OnMove(AxisEventData e)
        {
            if (!IsActive() || !IsInteractable() || e.moveDir != MoveDirection.Left && e.moveDir != MoveDirection.Right) { base.OnMove(e); return; }
            float now = Time.unscaledTime;
            run = now - last < 0.25f ? run + 1 : 0;
            last = now;
            float step = (maxValue - minValue) * (run < 4 ? 0.01f : run < 10 ? 0.025f : 0.05f);
            value += (e.moveDir == MoveDirection.Left ? -1f : 1f) * Mathf.Max(1f, Mathf.Round(step));
            e.Use();
        }
    }
}
