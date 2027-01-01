using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    public partial class LifeHomeScreen
    {
        /// <summary>The house's rounded panels and its letters for a page that stands somewhere else (the results over a race).</summary>
        internal static class SheetKit
        {
            public static RectTransform Round(Transform on, string name, float left, float top, float w, float h, Color c, float radius) => EvRound(on, name, left, top, w, h, c, radius);
            public static float Wide(string s, int size, bool bold) => EvTextW(s, size, bold) * EvSq;

            /// <summary>One line in its place: first a smaller size, then narrower letters; nothing is cut.</summary>
            public static Text Line(Transform on, string s, int size, float left, float top, float w, float h, Color ink, TextAnchor align = TextAnchor.MiddleLeft, bool bold = true)
            {
                int fs = Mathf.Max(size, MenuKit.MinLabelSize);
                float need = EvTextW(s, fs, bold);
                while (fs > MenuKit.MinLabelSize && need * EvSq > w) { fs -= 2; need = EvTextW(s, fs, bold); }
                float k = need * EvSq > w ? Mathf.Max(0.5f, w / Mathf.Max(1f, need) * 0.98f) : EvSq;
                var t = PcTextOn(on, s, fs, left, top, w, h, ink, align, bold);
                t.rectTransform.sizeDelta = new Vector2(w / k, h);
                t.rectTransform.localScale = new Vector3(k, 1f, 1f);
                return t;
            }
        }
    }
}
