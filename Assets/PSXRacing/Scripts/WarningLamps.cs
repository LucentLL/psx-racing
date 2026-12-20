using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing
{
    /// <summary>
    /// THE DASH WARNING LAMPS (owner, 2026-12-19, PC132 slide 11: "Warnings should not be displayed in text (like
    /// overheating temp here), but displayed as dash lights in areas I drew boxes below. Cockpit view, they should be
    /// on gauge cluster.").
    ///
    /// Seven 1999 tell-tales, each lit from the car's own state, never from a timer:
    ///   TEMP (red)          coolant past EngineTemp.RedMark, or the engine has let go
    ///   OIL (red)           no oil pressure: the engine has let go (a dead engine pumps no oil)
    ///   BATTERY (red)       no charge: the engine has let go (the alternator turns with it)
    ///   BRAKE (red)         the parking brake is on
    ///   FUEL (amber)        the tank is at its low mark (FuelTank.Low)
    ///   CHECK ENGINE (amber) a worn or heat-damaged engine (EngineTemp.engineHealth, EngineDamage)
    ///   ABS (amber)         its window is there for a car with ABS; the game models no ABS fault yet and no catalogue
    ///                       car carries ABS data (CarController.hasAbs), so it stays dark
    ///
    /// Drawn in three places from one painter (<see cref="CockpitGauges.Paint"/>): the HUD between and round the two
    /// dials in the boxes he drew (<see cref="GaugeCluster"/>), the 2D cockpit binnacle, and the 3D cabin's tach face
    /// (<see cref="CockpitGauges"/>). A lamp that is off is a dark, smoked window, as on a real cluster.
    ///
    /// COST: the mask is a handful of compares a frame; the HUD writes a colour only when a lamp changes; the cabin
    /// repaints its tach face (256 px) only when the mask changes. Seven 64 px icon textures, made once per session.
    /// LAB row "dashlamps" (WARNING LAMPS, NOT TEXT): OLD brings back the "! TEMP 112C" line and the overheating banner.
    /// </summary>
    public static class WarningLamps
    {
        /// <summary>LAB: lamps instead of warning text (NEW).</summary>
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_DASHLAMPS") != "0";

        public enum Lamp { Temp, Oil, Battery, Brake, Fuel, CheckEngine, Abs }
        public const int Count = 7;

        static readonly Color Red = new Color(1f, 0.16f, 0.10f, 1f);
        static readonly Color Amber = new Color(1f, 0.66f, 0.08f, 1f);
        /// <summary>An unlit lamp on the HUD: the smoked window with the symbol just readable in it.</summary>
        public static readonly Color Unlit = new Color(0.55f, 0.55f, 0.55f, 0.16f);

        public static bool IsAmber(Lamp l) => l == Lamp.Fuel || l == Lamp.CheckEngine || l == Lamp.Abs;
        public static Color Lit(Lamp l) => IsAmber(l) ? Amber : Red;
        public static Color32 Lit32(Lamp l) => (Color32)Lit(l);

        /// <summary>Which lamps are lit, one bit per <see cref="Lamp"/>.</summary>
        /// <summary>Tools only (the proof pictures): a fixed set of lit lamps, or -1.</summary>
        public static int ForceMask = -1;

        public static int Mask(CarController car, EngineTemp temp, FuelTank tank)
        {
            if (ForceMask >= 0) return ForceMask;
            if (car == null) return 0;
            int m = 0;
            bool dead = temp != null && temp.Seized;
            if (temp != null && (temp.Overheating || dead)) m |= 1 << (int)Lamp.Temp;
            if (dead) m |= (1 << (int)Lamp.Oil) | (1 << (int)Lamp.Battery);
            if (car.handbrakeInput) m |= 1 << (int)Lamp.Brake;
            if (tank != null && tank.Low) m |= 1 << (int)Lamp.Fuel;
            if (temp != null && (temp.engineHealth < 0.35f || temp.EngineDamage >= 8f)) m |= 1 << (int)Lamp.CheckEngine;
            return m;
        }

        public static bool LitIn(int mask, Lamp l) => (mask & (1 << (int)l)) != 0;

        // ------------------------------------------------------------------
        //  Icons: white symbols on clear, tinted by the UI
        // ------------------------------------------------------------------
        const int IconPx = 64;
        static Texture2D[] icons;

        public static Texture2D Icon(Lamp l)
        {
            if (icons == null) icons = new Texture2D[Count];
            int i = (int)l;
            if (icons[i] != null) return icons[i];
            var px = new Color32[IconPx * IconPx];
            var black = new Color32(0, 0, 0, 255);
            for (int k = 0; k < px.Length; k++) px[k] = black;
            var p = new CockpitGauges.Paint(px, IconPx);
            Draw(p, l, 0.5f, 0.5f, 0.86f, new Color32(255, 255, 255, 255));
            // painted white on black: the brightness becomes the alpha
            for (int k = 0; k < px.Length; k++) px[k] = new Color32(255, 255, 255, px[k].r);
            var t = new Texture2D(IconPx, IconPx, TextureFormat.RGBA32, true)
            {
                name = "WarningLamp_" + l, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear,
                hideFlags = HideFlags.HideAndDontSave,
            };
            t.SetPixels32(px);
            t.Apply(true, true);
            icons[i] = t;
            return t;
        }

        /// <summary>One symbol, centred at (cx, cy), about `s` across, in UV units of the canvas painted on.</summary>
        public static void Draw(CockpitGauges.Paint p, Lamp l, float cx, float cy, float s, Color32 c)
        {
            float w = s * 0.085f;
            switch (l)
            {
                case Lamp.Temp: p.Thermometer(cx, cy, s, c); break;
                case Lamp.Fuel: p.Pump(cx, cy, s * 0.95f, c); break;
                case Lamp.Battery:
                {
                    float l0 = cx - s * 0.40f, r0 = cx + s * 0.40f, b = cy - s * 0.26f, t = cy + s * 0.18f;
                    Box(p, l0, b, r0, t, w, c);
                    p.Rect(cx - s * 0.22f, t + s * 0.06f, s * 0.07f, s * 0.05f, c);
                    p.Rect(cx + s * 0.22f, t + s * 0.06f, s * 0.07f, s * 0.05f, c);
                    p.Line(new Vector2(cx - s * 0.30f, cy - s * 0.04f), new Vector2(cx - s * 0.14f, cy - s * 0.04f), w * 0.8f, c);
                    p.Line(new Vector2(cx + s * 0.14f, cy - s * 0.04f), new Vector2(cx + s * 0.30f, cy - s * 0.04f), w * 0.8f, c);
                    p.Line(new Vector2(cx + s * 0.22f, cy - s * 0.12f), new Vector2(cx + s * 0.22f, cy + s * 0.04f), w * 0.8f, c);
                    break;
                }
                case Lamp.Oil:
                {
                    // the oil can: body, lid, handle, spout and the drop
                    float l0 = cx - s * 0.30f, r0 = cx + s * 0.12f, b = cy - s * 0.20f, t = cy + s * 0.06f;
                    Box(p, l0, b, r0, t, w, c);
                    p.Line(new Vector2(cx - s * 0.12f, t), new Vector2(cx - s * 0.12f, t + s * 0.10f), w, c);
                    p.Line(new Vector2(cx - s * 0.20f, t + s * 0.10f), new Vector2(cx - s * 0.04f, t + s * 0.10f), w, c);
                    p.Line(new Vector2(l0, cy - s * 0.02f), new Vector2(cx - s * 0.46f, cy + s * 0.10f), w, c);
                    p.Line(new Vector2(cx - s * 0.46f, cy + s * 0.10f), new Vector2(cx - s * 0.46f, cy - s * 0.06f), w, c);
                    p.Line(new Vector2(r0, t), new Vector2(cx + s * 0.44f, cy + s * 0.16f), w, c);
                    p.Line(new Vector2(r0, b), new Vector2(cx + s * 0.44f, cy + s * 0.16f), w, c);
                    p.Disc2(cx + s * 0.44f, cy - s * 0.10f, s * 0.045f, c);
                    break;
                }
                case Lamp.Brake:
                {
                    // (!) - the ring, the mark, and the two brackets outside it
                    Arc(p, cx, cy, s * 0.26f, 0f, 360f, w, c);
                    p.Line(new Vector2(cx, cy - s * 0.02f), new Vector2(cx, cy + s * 0.15f), w * 1.1f, c);
                    p.Disc2(cx, cy - s * 0.11f, s * 0.035f, c);
                    Arc(p, cx, cy, s * 0.40f, 215f, 325f, w, c);
                    Arc(p, cx, cy, s * 0.40f, 35f, 145f, w, c);
                    break;
                }
                case Lamp.CheckEngine:
                {
                    // the engine outline: block, rocker cover, intake on the left, fan on the right
                    float l0 = cx - s * 0.26f, r0 = cx + s * 0.24f, b = cy - s * 0.22f, t = cy + s * 0.12f;
                    Box(p, l0, b, r0, t, w, c);
                    Box(p, cx - s * 0.14f, t, cx + s * 0.10f, t + s * 0.10f, w, c);
                    p.Line(new Vector2(cx - s * 0.06f, t + s * 0.10f), new Vector2(cx - s * 0.06f, t + s * 0.18f), w, c);
                    p.Line(new Vector2(cx - s * 0.16f, t + s * 0.18f), new Vector2(cx + s * 0.04f, t + s * 0.18f), w, c);
                    p.Line(new Vector2(l0, cy - s * 0.05f), new Vector2(cx - s * 0.40f, cy - s * 0.05f), w, c);
                    p.Line(new Vector2(cx - s * 0.40f, cy - s * 0.16f), new Vector2(cx - s * 0.40f, cy + s * 0.06f), w, c);
                    p.Line(new Vector2(r0, cy - s * 0.10f), new Vector2(cx + s * 0.36f, cy - s * 0.10f), w, c);
                    p.Line(new Vector2(cx + s * 0.36f, cy - s * 0.22f), new Vector2(cx + s * 0.36f, cy + s * 0.08f), w, c);
                    break;
                }
                default:   // ABS: the letters in a ring with the brackets
                    Arc(p, cx, cy, s * 0.30f, 0f, 360f, w * 0.9f, c);
                    Arc(p, cx, cy, s * 0.43f, 215f, 325f, w * 0.9f, c);
                    Arc(p, cx, cy, s * 0.43f, 35f, 145f, w * 0.9f, c);
                    p.TextAt("ABS", cx, cy, s * 0.20f, w * 0.75f, c);
                    break;
            }
        }

        static void Box(CockpitGauges.Paint p, float l, float b, float r, float t, float w, Color32 c)
        {
            p.Line(new Vector2(l, b), new Vector2(r, b), w, c);
            p.Line(new Vector2(r, b), new Vector2(r, t), w, c);
            p.Line(new Vector2(r, t), new Vector2(l, t), w, c);
            p.Line(new Vector2(l, t), new Vector2(l, b), w, c);
        }

        /// <summary>An arc, degrees clockwise from up (the dial convention), as short strokes.</summary>
        static void Arc(CockpitGauges.Paint p, float cx, float cy, float r, float d0, float d1, float w, Color32 c)
        {
            int n = Mathf.Max(6, Mathf.RoundToInt((d1 - d0) / 15f));
            Vector2 prev = Vector2.zero;
            for (int k = 0; k <= n; k++)
            {
                float a = (d0 + (d1 - d0) * k / n) * Mathf.Deg2Rad;
                var q = new Vector2(cx + Mathf.Sin(a) * r, cy + Mathf.Cos(a) * r);
                if (k > 0) p.Line(prev, q, w, c);
                prev = q;
            }
        }

        // ------------------------------------------------------------------
        //  The HUD's lamps: one RawImage per window
        // ------------------------------------------------------------------

        /// <summary>A set of lamps on a UI parent. Positions are given by the caller (the cluster knows its dials).</summary>
        public sealed class Row
        {
            public GameObject root;
            readonly RawImage[] img = new RawImage[Count];
            int shown = -1;
            readonly bool hideUnlit;

            public Row(Transform parent, Vector2 anchor, Vector2[] centres, float size, bool hideUnlit)
            {
                this.hideUnlit = hideUnlit;
                root = new GameObject("WarningLamps", typeof(RectTransform));
                root.transform.SetParent(parent, false);
                var rrt = (RectTransform)root.transform;
                rrt.anchorMin = Vector2.zero; rrt.anchorMax = Vector2.one;
                rrt.offsetMin = Vector2.zero; rrt.offsetMax = Vector2.zero;
                for (int i = 0; i < Count && i < centres.Length; i++)
                {
                    var go = new GameObject("Lamp_" + (Lamp)i, typeof(RectTransform));
                    go.transform.SetParent(root.transform, false);
                    var ri = go.AddComponent<RawImage>();
                    ri.texture = Icon((Lamp)i);
                    ri.raycastTarget = false;
                    var rt = ri.rectTransform;
                    rt.anchorMin = rt.anchorMax = anchor;
                    rt.pivot = new Vector2(0.5f, 0.5f);
                    rt.anchoredPosition = centres[i];
                    rt.sizeDelta = new Vector2(size, size);
                    img[i] = ri;
                }
                Set(0, true);
            }

            /// <summary>Light the lamps in `mask`. Cheap when nothing changed.</summary>
            public void Set(int mask, bool force = false)
            {
                if (!force && mask == shown) return;
                shown = mask;
                for (int i = 0; i < Count; i++)
                {
                    if (img[i] == null) continue;
                    bool lit = LitIn(mask, (Lamp)i);
                    img[i].color = lit ? Lit((Lamp)i) : Unlit;
                    bool vis = lit || !hideUnlit;
                    if (img[i].enabled != vis) img[i].enabled = vis;
                }
            }
        }
    }
}
