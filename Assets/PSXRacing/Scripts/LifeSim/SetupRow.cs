using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// The RPM-against-speed plot on the gearing page: one line per gear, from
    /// idle to redline, so the ratios can be read as a shape rather than as six
    /// numbers.
    ///
    /// The line and dot primitives are copied from CarXray rather than shared
    /// with it. That is deliberate: CarXray's are private helpers inside a
    /// car-specific draw, and making them public would couple the inspection
    /// X-ray — the more delicate of the two screens — to a tuning plot. Forty
    /// lines of duplication is the cheaper of the two prices.
    /// </summary>
    public static class SetupGraph
    {
        public static RectTransform Draw(RectTransform parent, float colL, float y,
                                float w, float h, in CarSetupBasis basis,
                                float[] ratios, float finalDrive)
        {
            var panel = MenuKit.Rect(parent, "GearGraph", new Vector2(0.5f, 1f),
                new Vector2(0f, 1f), new Vector2(colL, y), new Vector2(w, h),
                new Color(0f, 0f, 0f, 0.5f));
            if (ratios == null || ratios.Length == 0 || basis.wheelRadius < 0.01f) return panel;

            const float padL = 14f, padR = 14f, padT = 34f, padB = 30f;
            float plotW = w - padL - padR, plotH = h - padT - padB;
            if (plotW < 20f || plotH < 20f) return panel;

            float redline = Mathf.Max(1000f, basis.redlineRPM);
            // A little past the car's own top speed, so the top gear's line has
            // somewhere to go instead of stopping dead on the frame edge.
            float vMaxKmh = Mathf.Max(40f, basis.topSpeedMps * 3.6f * 1.15f);

            Vector2 At(float kmh, float rpm) => new Vector2(
                padL + Mathf.Clamp01(kmh / vMaxKmh) * plotW,
                -padT - (1f - Mathf.Clamp01(rpm / redline)) * plotH);

            // Redline rule and the spec'd top speed, so the lines have something
            // to be read against.
            Line(panel, At(0f, redline), At(vMaxKmh, redline), new Color(1f, 0.4f, 0.36f, 0.5f));
            Line(panel, At(basis.topSpeedMps * 3.6f, 0f), At(basis.topSpeedMps * 3.6f, redline),
                 new Color(1f, 1f, 1f, 0.22f));

            for (int g = 0; g < ratios.Length; g++)
            {
                float total = ratios[g] * finalDrive;
                if (total < 1e-3f) continue;
                // speed(rpm) = rpm / (ratio*FD) * circumference / 60
                float kmhAtRedline = redline / total * (2f * Mathf.PI * basis.wheelRadius)
                                     / 60f * 3.6f;
                var c = g == 0 ? MenuKit.Accent
                              : new Color(0.72f, 0.74f, 0.85f, 0.85f - g * 0.06f);
                Line(panel, At(0f, 0f), At(kmhAtRedline, redline), c);
                // Its number, where the line meets the redline.
                MenuKit.Label(panel, (g + 1).ToString(), 20, new Vector2(0f, 1f), At(kmhAtRedline, redline) + new Vector2(0f, 24f),
                    TextAnchor.MiddleCenter, c, 24f, 24f, bold: true);
            }

            MenuKit.Label(panel, "REDLINE " + Mathf.RoundToInt(redline) + " RPM", 20,
                new Vector2(0f, 0f), new Vector2(padL, 4f), TextAnchor.LowerLeft,
                MenuKit.Dim, 200f, 22f);
            // Under its line: what the car can reach, whatever the gears could.
            const float TopW = 150f;
            float tx = Mathf.Clamp(At(basis.topSpeedMps * 3.6f, 0f).x + TopW * 0.5f, 0f, w - padR);
            MenuKit.Label(panel, "TOP " + Mathf.RoundToInt(SpeedUnits.FromKmh(basis.topSpeedMps * 3.6f)) + SpeedUnits.Suffix, 20,
                new Vector2(0f, 0f), new Vector2(tx - TopW, 4f), TextAnchor.LowerRight,
                MenuKit.Dim, TopW, 22f);
            return panel;
        }

        /// <summary>A line as a rotated 1-px Image. UGUI has no line primitive
        /// and a Canvas full of them is still cheaper than a mesh.</summary>
        static void Line(RectTransform parent, Vector2 a, Vector2 b, Color c)
        {
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 0.5f) return;
            var go = new GameObject("Line");
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = c;
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = a;
            rt.sizeDelta = new Vector2(len, 2f);
            rt.localRotation = Quaternion.Euler(0f, 0f,
                Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        }
    }
}
