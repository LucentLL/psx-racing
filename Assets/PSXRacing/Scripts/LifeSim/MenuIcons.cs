using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// MENUS-1222: the house menu's own icons, drawn in code as line art (white on nothing, tinted by the Image that
    /// shows them): a house, a shield, a car, a bank... Our own drawings on a 24 x 24 grid, y down; polylines split by
    /// '|', "oX,Y,R" a circle, a trailing '!' fills nothing (lines only, one weight, so the set reads as one hand).
    /// </summary>
    public static class MenuIcons
    {
        const int Px = 96;
        const float Grid = 24f, Weight = 1.05f;
        static readonly Dictionary<string, Sprite> made = new Dictionary<string, Sprite>();

        static readonly Dictionary<string, string> src = new Dictionary<string, string>
        {
            { "house", "3,11.5 12,4 21,11.5|5.5,9.8 5.5,20 18.5,20 18.5,9.8|10,20 10,14 14,14 14,20" },
            { "shield", "12,3 19.5,5.6 19.5,11.5 17,16.5 12,20.8 7,16.5 4.5,11.5 4.5,5.6 12,3|8.6,11.8 11.2,14.4 15.6,9.2" },
            { "car", "4.6,16.5 2.8,16.5 2.8,12.6 5.4,11.4 8.2,7.4 15.6,7.4 18.8,11.2 21.2,12.4 21.2,16.5 19.4,16.5|9.2,16.5 14.8,16.5|o6.9,16.6,2.2|o17.1,16.6,2.2|7.2,11.2 17.2,11.2" },
            { "bank", "3,9 12,4 21,9 3,9|5.6,11 5.6,17|9.9,11 9.9,17|14.1,11 14.1,17|18.4,11 18.4,17|3,19.8 21,19.8" },
            { "health", "9.3,4 14.7,4 14.7,9.3 20,9.3 20,14.7 14.7,14.7 14.7,20 9.3,20 9.3,14.7 4,14.7 4,9.3 9.3,9.3 9.3,4" },
            { "loan", "6,3.5 15,3.5 19,7.5 19,20.5 6,20.5 6,3.5|9.2,16.8 15.8,16.8|9.2,13.6 15.8,13.6|12.5,6.4 12.5,11|14.2,7.4 11.4,7.2 11,8.4 14,9 13.8,10.2 10.8,10.2" },
            { "cash", "2.5,6.8 21.5,6.8 21.5,17.2 2.5,17.2 2.5,6.8|o12,12,2.7|5.6,12 6.4,12|17.6,12 18.4,12" },
            { "clock", "o12,12,8.6|12,7 12,12 15.6,14" },
            { "calendar", "4,6 20,6 20,20 4,20 4,6|4,10.4 20,10.4|8,3.6 8,7.6|16,3.6 16,7.6|8,14 9,14|12,14 13,14|16,14 17,14" },
            { "pizza", "12,21 3.4,6.8 7.8,4.8 12,4.2 16.2,4.8 20.6,6.8 12,21|5,9.2 9,7.6 12,7.2 15,7.6 19,9.2|o10,11.6,1.1|o14.2,11.8,1.1|o12,15.6,1.1" },
            { "flag", "5,21.5 5,3|5,4 19.4,4 16,8.4 19.4,12.8 5,12.8" },
            { "road", "8.4,3.5 3.5,20.5|15.6,3.5 20.5,20.5|12,4 12,6.8|12,10 12,13.2|12,16.6 12,20.4" },
            { "star", "12,3.2 14.7,9 21,9.7 16.3,13.9 17.6,20.2 12,17 6.4,20.2 7.7,13.9 3,9.7 9.3,9 12,3.2" },
            { "rules", "6,3.5 15,3.5 19,7.5 19,20.5 6,20.5 6,3.5|9,10 16,10|9,13.4 16,13.4|9,16.8 13.6,16.8" },
            { "people", "o9,8,3.2|2.8,20 3.4,16 6.2,13.8 11.8,13.8 14.6,16 15.2,20|o16.8,9,2.5|16.6,13.8 19.6,15 21.2,19" },
            { "pin", "12,21.4 6.4,13 5.4,9.4 7,5.4 12,3.2 17,5.4 18.6,9.4 17.6,13 12,21.4|o12,9.4,2.4" },
            { "plate", "2.6,6.5 21.4,6.5 21.4,17.5 2.6,17.5 2.6,6.5|6,14.6 7.4,9.6 8.8,14.6|11,9.6 11,14.6|13.8,9.6 13.8,14.6|16.6,9.6 18.2,9.6 16.8,14.6" },
            { "food", "7,3.4 7,20.6|4.4,3.4 4.4,8.4 5.6,10.4 8.4,10.4 9.6,8.4 9.6,3.4|17,20.6 17,3.4 14.4,5.4 13.6,9.4 14.2,13 17,13" },
            { "wrench", "20.4,6.2 17.4,9.2 14.8,6.6 17.8,3.6 14.4,3.2 11.4,6 11.6,9.6 3.6,17.6 6.4,20.4 14.4,12.4 18,12.6 20.8,9.6 20.4,6.2" },
            { "warning", "12,3.6 21.4,20 2.6,20 12,3.6|12,9.4 12,14.4|12,17 12,17.4" },
            { "check", "4.4,12.6 9.6,18 19.8,6.4" },
            { "eye", "2.2,12 5.2,8.4 8.4,6.3 12,5.6 15.6,6.3 18.8,8.4 21.8,12 18.8,15.6 15.6,17.7 12,18.4 8.4,17.7 5.2,15.6 2.2,12|o12,12,3.4|o12,12,1.4" },
            { "wheel", "o12,12,8.8|o12,12,5.6|o12,12,1.5|12,10.4 12,6.6|13.5,11.4 17.1,10.4|12.9,13.3 15.2,16.4|11.1,13.3 8.8,16.4|10.5,11.4 6.9,10.4" },
            { "tape", "2.6,6 21.4,6 21.4,18.4 2.6,18.4 2.6,6|o8.4,11.4,2.2|o15.6,11.4,2.2|8.4,13.6 15.6,13.6|7,18.4 8,16.2 16,16.2 17,18.4" },
            { "sun", "o12,12,4.2|12,3 12,5.4|12,18.6 12,21|3,12 5.4,12|18.6,12 21,12|5.6,5.6 7.3,7.3|16.7,16.7 18.4,18.4|5.6,18.4 7.3,16.7|16.7,7.3 18.4,5.6" },
            { "partly", "5.2,11.2 5,9 6,6.8 8,5.6 10.2,5.8 11.8,7.2|8.2,2.4 8.2,3.6|2.4,8.6 3.6,8.6|3.8,4.2 4.7,5.1|12.8,4 11.9,4.9|8.6,20 18.2,20 20.4,18.8 21,16.8 20.2,14.8 18.4,14 17.8,11.9 15.8,10.4 13.4,10.4 11.4,11.8 10.6,13.6 8.2,14 6.8,15.6 6.6,17.6 7.4,19.2 8.6,20" },
            { "cloud", "6.6,17.6 17.6,17.6 20,16.4 20.8,14.2 20,12 17.8,11 17.2,11 16.6,8.6 14.4,6.8 11.6,6.6 9.2,8 8.2,10.2 5.4,10.6 3.6,12.4 3.4,14.8 4.6,16.8 6.6,17.6" },
            { "rain", "6.6,14.6 17.6,14.6 20,13.4 20.8,11.2 20,9 17.8,8 17.2,8 16.6,5.6 14.4,3.8 11.6,3.6 9.2,5 8.2,7.2 5.4,7.6 3.6,9.4 3.4,11.8 4.6,13.8 6.6,14.6|8.4,17.2 7.2,20.8|12.4,17.2 11.2,20.8|16.4,17.2 15.2,20.8" },
            { "storm", "6.6,14.6 17.6,14.6 20,13.4 20.8,11.2 20,9 17.8,8 17.2,8 16.6,5.6 14.4,3.8 11.6,3.6 9.2,5 8.2,7.2 5.4,7.6 3.6,9.4 3.4,11.8 4.6,13.8 6.6,14.6|12.8,14.6 10.4,18.2 13.4,18.2 11.2,21.6" },
            { "snow", "6.6,14.6 17.6,14.6 20,13.4 20.8,11.2 20,9 17.8,8 17.2,8 16.6,5.6 14.4,3.8 11.6,3.6 9.2,5 8.2,7.2 5.4,7.6 3.6,9.4 3.4,11.8 4.6,13.8 6.6,14.6|o8,18,0.8|o12,20.4,0.8|o16,18,0.8" },
            { "fog", "4,7.4 20,7.4|6.4,11.4 17.6,11.4|4,15.4 20,15.4|8,19.4 16,19.4" },
            { "bridge", "2.6,12 21.4,12|2.6,15 21.4,15|6,15 6,20.4|18,15 18,20.4|6,12 8.4,7.6 12,6 15.6,7.6 18,12|12,6 12,12|9,7.2 9,12|15,7.2 15,12" },
            { "fuel", "5,20.5 5,4 14,4 14,20.5|3.6,20.5 15.4,20.5|7.4,6.6 11.6,6.6 11.6,10.4 7.4,10.4 7.4,6.6|14,11.6 16.6,11.6 16.6,17 18,18.2 19.6,17 19.6,8.4 16.8,5.6" },
        };

        /// <summary>The icon as a white sprite; an unknown name gives the "rules" sheet.</summary>
        public static Sprite Get(string name)
        {
            if (string.IsNullOrEmpty(name) || !src.ContainsKey(name)) name = "rules";
            if (made.TryGetValue(name, out var s) && s != null) return s;
            var lines = new List<Vector2[]>();
            var inv = CultureInfo.InvariantCulture;
            foreach (var part in src[name].Split('|'))
            {
                if (part[0] == 'o')
                {
                    var n = part.Substring(1).Split(',');
                    float cx = float.Parse(n[0], inv), cy = float.Parse(n[1], inv), r = float.Parse(n[2], inv);
                    const int Seg = 28;
                    var ring = new Vector2[Seg + 1];
                    for (int i = 0; i <= Seg; i++) { float a = i * Mathf.PI * 2f / Seg; ring[i] = new Vector2(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r); }
                    lines.Add(ring);
                    continue;
                }
                var pts = part.Split(' ');
                var l = new Vector2[pts.Length];
                for (int i = 0; i < pts.Length; i++) { var xy = pts[i].Split(','); l[i] = new Vector2(float.Parse(xy[0], inv), float.Parse(xy[1], inv)); }
                lines.Add(l);
            }
            var px = new Color32[Px * Px];
            float k = Grid / Px;
            for (int y = 0; y < Px; y++)
                for (int x = 0; x < Px; x++)
                {
                    float gx = (x + 0.5f) * k, gy = (y + 0.5f) * k, d = float.MaxValue;
                    foreach (var l in lines)
                        for (int i = 0; i + 1 < l.Length; i++)
                        {
                            Vector2 a = l[i], ab = l[i + 1] - a, ap = new Vector2(gx - a.x, gy - a.y);
                            float t = Mathf.Clamp01(Vector2.Dot(ap, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                            d = Mathf.Min(d, (ap - ab * t).magnitude);
                        }
                    float c = Mathf.Clamp01((Weight - d) / k + 0.5f);
                    px[(Px - 1 - y) * Px + x] = new Color32(255, 255, 255, (byte)(c * 255f));
                }
            var tex = new Texture2D(Px, Px, TextureFormat.RGBA32, true)
            { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, name = "Icon_" + name, hideFlags = HideFlags.HideAndDontSave };
            tex.SetPixels32(px);
            tex.Apply(true, true);
            s = Sprite.Create(tex, new Rect(0, 0, Px, Px), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            s.hideFlags = HideFlags.HideAndDontSave;
            made[name] = s;
            return s;
        }
    }
}
