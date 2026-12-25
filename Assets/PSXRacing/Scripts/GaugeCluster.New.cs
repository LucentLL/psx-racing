using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing
{
    /// <summary>
    /// THE NEW DIALS OVER THE PICTURE (owner, 2026-12-24; <see cref="GaugeLook"/>, LAB row "gauges"). GaugeCluster.cs
    /// still decides everything about WHERE and WHAT: the places, the sizes, the scales, the redline, the sweep, which
    /// layout is up, when to build again. This file only draws: one quad and one material a dial (PSX/HudGauge), its
    /// print made at the dial's own size on the screen, and one panel between the two dials that holds the warning lamps
    /// and the gear, so they belong to the cluster. A needle moved is a number on a material: the canvas is not rebuilt.
    /// </summary>
    public partial class GaugeCluster
    {
        /// <summary>What the cluster asks of a dial, old or new.</summary>
        interface IDial
        {
            bool HasSub { get; }
            float SubFraction { get; }
            void SetValue(float v);
            void SetSub(float f);
            void SetSubAlarm(bool on);
            void Destroy();
        }

        /// <summary>The panel between the dials (or the touch layout's row of lamps), or null: the old look.</summary>
        HudPanel panel;

        Canvas rootCanvas;

        /// <summary>How many of the screen's pixels one unit of the cluster's canvas is.</summary>
        float PixelsPerUnit
        {
            get
            {
                if (rootCanvas == null) { var c = GetComponentInParent<Canvas>(); if (c != null) rootCanvas = c.rootCanvas; }
                float k = rootCanvas != null ? rootCanvas.scaleFactor : 1f;
                return k > 0.05f ? k : 1f;
            }
        }

        static readonly int HudNeedle = Shader.PropertyToID("_Needle"), HudSub = Shader.PropertyToID("_Sub"),
                            HudSubColor = Shader.PropertyToID("_SubColor"), HudGear = Shader.PropertyToID("_Gear");

        static Material HudMaterial(string name)
        {
            var sh = Shader.Find("PSX/HudGauge");
            if (sh == null) return null;
            bool lit = ClusterBulbs.Backlit;
            var m = new Material(sh) { name = "HudGauge " + name };
            // printed white by day, the player's bulb once the lights are on; the redline and the needles are red in both
            m.SetColor("_InkColor", lit ? ClusterBulbs.Lit : new Color(0.955f, 0.955f, 0.935f));
            m.SetColor("_SecondColor", lit ? ClusterBulbs.Dim : new Color(0.66f, 0.66f, 0.65f));
            m.SetColor("_RedColor", ClusterBulbs.Red);
            m.SetColor("_FaceColor", ClusterBulbs.Face);
            m.SetColor("_NeedleColor", ClusterBulbs.Needle);
            m.SetColor(HudSubColor, ClusterBulbs.Needle);
            m.SetFloat("_Lit", lit ? 1f : 0f);
            m.SetVector("_Glass", lit ? new Vector4(HudFaceAlpha, HudFaceRimAlpha, 0f, 0f) : new Vector4(HudFaceAlphaDay, HudFaceRimAlphaDay, 0f, 0f));
            return m;
        }

        /// <summary>One quad, its middle on whole pixels of the screen so a printed texel lands on a pixel.</summary>
        static RawImage Quad(Transform parent, string name, Vector2 anchor, Vector2 centre, float half, float k, Material m)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<RawImage>();
            img.material = m;
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(Mathf.Round(centre.x * k) / k, Mathf.Round(centre.y * k) / k);
            rt.sizeDelta = new Vector2(half * 2f, half * 2f);
            return img;
        }

        /// <summary>The dial that <see cref="GaugeLook.On"/> asks for, at the same place and with the same scale.</summary>
        IDial MakeDial(Font font, string name, Vector2 anchor, Vector2 centre, int radius, float max, float tickStep, float labelStep,
                       float labelScale, string unit, float redlineFrac, string subLow, string subHigh, bool subHighIsDanger = false)
        {
            if (GaugeLook.On)
            {
                var m = HudMaterial(name);
                if (m != null) return new HudDial(transform, m, name, anchor, centre, radius, PixelsPerUnit,
                                                  Dial.NewScale(radius, max, tickStep, labelStep, labelScale, unit, redlineFrac, subLow, subHigh, subHighIsDanger));
            }
            return new Dial(transform, font, name, anchor, centre, radius, max, tickStep, labelStep, labelScale, unit, redlineFrac,
                            subLow, subHigh, subHighIsDanger, translucent: true);
        }

        /// <summary>The new rev counter's print, as <see cref="BakeTachFaceForCheck"/> gives the old one's: red where the red
        /// ink is. The caller owns the texture.</summary>
        public static Texture2D NewTachFaceForCheck(int radius, float redlineFrac)
        {
            var ink = new GaugeLook.FaceInk(radius * 2);
            GaugeLook.HudDial(ink, Dial.NewScale(radius, 9000f, 1000f, 1000f, 0.001f, "x1000", redlineFrac, "C", "H", true));
            var px = ink.Pixels;
            for (int i = 0; i < px.Length; i++) px[i] = px[i].g > 128 ? new Color32(216, 34, 24, 255) : new Color32(px[i].r, px[i].r, px[i].r, 255);
            var t = new Texture2D(radius * 2, radius * 2, TextureFormat.RGBA32, false);
            t.SetPixels32(px); t.Apply();
            return t;
        }

        sealed class HudDial : IDial
        {
            const float Span = 1.08f;        // the dial and its soft shadow on the road
            readonly GameObject root;
            readonly Material mat;
            readonly float max;
            float deg = float.NaN, sub = float.NaN;
            bool alarm;
            GaugeLook.LaunchMark launch;

            public bool HasSub { get; }

            public HudDial(Transform parent, Material m, string name, Vector2 anchor, Vector2 centre, float radius, float k, GaugeLook.HudDialScale s)
            {
                mat = m; max = Mathf.Max(s.max, 1f); HasSub = s.sub;
                int n = Mathf.Clamp(Mathf.RoundToInt(radius * k) * 2, 32, 1400);
                m.SetTexture("_FaceTex", GaugeLook.Cached(s.Key, n, f => GaugeLook.HudDial(f, s)));
                m.SetFloat("_Mode", 0f);
                m.SetFloat("_Span", Span);
                m.SetVector("_SubPin", new Vector4(s.sub ? s.subHubY : -1f, 0.078f, 0.098f, 0.22f));
                root = Quad(parent, name, anchor, centre, n * 0.5f / k * Span, k, m).gameObject;
                SetValue(0f);
                SetSub(0.5f);
            }

            /// <summary>The rev counter only: the start's own mark on the scale (<see cref="GaugeLook.LaunchBand"/>).</summary>
            public void StepLaunch(float dt) => launch.Step(mat, max, dt);

            public void SetValue(float v)
            {
                float d = Mathf.Lerp(GaugeLook.From, GaugeLook.To, Mathf.Clamp01(v / max));
                if (Mathf.Abs(d - deg) < 0.04f) return;
                deg = d;
                mat.SetVector(HudNeedle, new Vector4(d * Mathf.Deg2Rad, 0.90f, 0.19f, 0.047f));
            }

            public void SetSub(float f)
            {
                if (!HasSub) return;
                float d = Mathf.Lerp(-Dial.SubSweep, Dial.SubSweep, Mathf.Clamp01(f));
                if (Mathf.Abs(d - sub) < 0.1f) return;
                sub = d;
                mat.SetVector(HudSub, new Vector4((180f - d) * Mathf.Deg2Rad, Dial.SubLength, 0.13f, 0.034f));
            }

            public void SetSubAlarm(bool on)
            {
                if (alarm == on) return;
                alarm = on;
                mat.SetColor(HudSubColor, on ? ClusterBulbs.Red : ClusterBulbs.Needle);
            }

            /// <summary>Read back off the material, for the check that asks whether the needle moved.</summary>
            public float SubFraction => HasSub ? Mathf.InverseLerp(-Dial.SubSweep, Dial.SubSweep, 180f - mat.GetVector(HudSub).x * Mathf.Rad2Deg) : -1f;

            public void Destroy() { Kill(root); Kill(mat); }
        }

        /// <summary>The smoked panel between the dials with the warning lamps and the gear, or (touch) the lamps' row.</summary>
        sealed class HudPanel
        {
            public readonly GameObject root;
            readonly Material mat;
            readonly bool row, lamps;
            readonly RawImage img;
            readonly float[] now = new float[WarningLamps.Count];
            int gear = int.MinValue;

            public HudPanel(Transform parent, Material m, Vector2 anchor, Vector2 tachPos, float radius, float k, bool touch, bool lampsOn, string mode)
            {
                mat = m; row = touch; lamps = lampsOn;
                const float Span = GaugeLook.PlateSpan;
                int n = Mathf.Clamp(Mathf.RoundToInt(radius * Span * k) * 2, 32, 1400);
                m.SetFloat("_Span", Span);
                m.SetFloat("_Mode", touch ? 2f : 1f);
                m.SetFloat("_LampHalf", (touch ? GaugeLook.RowLampSize : GaugeLook.PlateLampSize) * 0.5f + 0.01f);
                m.SetVector("_GearAt", GaugeLook.PlateGear);
                m.SetFloat(HudGear, touch ? -1f : 0f);
                m.SetTexture("_FaceTex", touch ? GaugeLook.Cached("row", n, GaugeLook.Row)
                                               : GaugeLook.Cached("panel " + mode + (lampsOn ? " lamps" : ""), n, f => GaugeLook.Plate(f, mode, lampsOn)));
                // the other gearbox's plate too: he changes between them while he drives
                string other = mode == "MT" ? "AT" : "MT";
                if (!touch) GaugeLook.Cached("panel " + other + (lampsOn ? " lamps" : ""), n, f => GaugeLook.Plate(f, other, lampsOn));
                var at = touch ? new Vector2(tachPos.x, tachPos.y + radius * 1.20f) : new Vector2(tachPos.x + radius * 1.40f, tachPos.y);
                img = Quad(parent, touch ? "WarningLamps" : "Panel", anchor, at, n * 0.5f / k, k, m);
                root = img.gameObject;
                if (touch)
                {
                    // only the strip the lamps stand in
                    const float H = 0.18f / Span;
                    img.uvRect = new Rect(0f, 0.5f - H * 0.5f, 1f, H);
                    img.rectTransform.sizeDelta = new Vector2(n / k, n / k * H);
                }
                else
                {
                    // where the gear's window is, for whoever lays something out beside it
                    var g = new GameObject("Gear", typeof(RectTransform));
                    g.transform.SetParent(root.transform, false);
                    var rt = (RectTransform)g.transform;
                    rt.anchoredPosition = new Vector2(GaugeLook.PlateGear.x, GaugeLook.PlateGear.y) * radius;
                    rt.sizeDelta = new Vector2(GaugeLook.PlateGear.z, GaugeLook.PlateGear.w) * (radius * 2f);
                }
                for (int i = 0; i < now.Length; i++) Put(i);
                img.enabled = !row;
            }

            void Put(int i)
            {
                Vector2 at = !lamps ? new Vector2(50f, 50f) : row ? GaugeLook.RowLamp(i) : GaugeLook.PlateLamp[i];
                mat.SetVector(CockpitGauges.LampId[i], new Vector4(at.x, at.y, WarningLamps.IsAmber((WarningLamps.Lamp)i) ? 1f : 0f, lamps ? now[i] : 0f));
            }

            public void Set(int mask, int currentGear, float dt)
            {
                if (lamps)
                {
                    bool any = false;
                    for (int i = 0; i < now.Length; i++)
                    {
                        float want = WarningLamps.LitIn(mask, (WarningLamps.Lamp)i) ? 1f : 0f;
                        if (now[i] != want) { now[i] = CockpitGauges.BulbStep(now[i], want, dt); Put(i); }
                        any |= now[i] > 0f;
                    }
                    if (row && img.enabled != any) img.enabled = any;       // nothing lit: nothing drawn
                }
                if (row || currentGear == gear) return;
                gear = currentGear;
                mat.SetFloat(HudGear, GaugeLook.GearBits(gear));
            }

            public void Destroy() { Kill(root); Kill(mat); }
        }

        /// <summary>Per frame, with the new look up: the panel's lamps and gear, and the start's mark on the rev counter.</summary>
        void TickNew()
        {
            float dt = Time.deltaTime;
            if (panel != null) panel.Set(hideGauges ? 0 : WarningLamps.Mask(car, Temp, Tank), hideGauges ? 99 : car.currentGear, dt);
            if (tach is HudDial t) t.StepLaunch(dt);
        }

        /// <summary>Tools: fixed lamps and gear, old look or new, and the start's mark as it stands.</summary>
        public void PosePanel(int mask, int gear)
        {
            if (panel != null) panel.Set(mask, gear, 0f);
            if (lamps != null) lamps.Set(mask);
            if (gearText != null) gearText.text = GearNames[Mathf.Clamp(gear + 1, 0, GearNames.Length - 1)];
            if (tach is HudDial t) t.StepLaunch(0f);
        }

        void MakeHudPanel(Vector2 anchor, Vector2 tachPos, int radius, bool touch)
        {
            if (touch && !WarningLamps.On) return;
            var m = HudMaterial("panel");
            if (m == null) return;
            panel = new HudPanel(transform, m, anchor, tachPos, radius, PixelsPerUnit, touch, WarningLamps.On, car != null && car.manualMode ? "MT" : "AT");
        }
    }
}
