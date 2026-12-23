using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// MENUS-1222: what a car in a dealer's stock wears where its plate will go - the dealer's own insert (our
    /// drawing: a dark green card, the dealer's name in cream, a cream rule), 12 x 6 in like a plate. A car for sale
    /// by its owner still wears that owner's plate (<see cref="FaceTex"/>).
    /// </summary>
    public static partial class PlateLamps
    {
        static readonly Dictionary<string, Texture2D> inserts = new Dictionary<string, Texture2D>();

        public static Texture2D InsertTex(string dealer)
        {
            dealer = (dealer ?? "").ToUpperInvariant();
            if (inserts.TryGetValue(dealer, out var t) && t != null) return t;
            const int W = FaceW, H = FaceH;
            var field = new Color(0.07f, 0.20f, 0.15f);
            var cream = new Color(0.93f, 0.90f, 0.78f);
            var ink = new float[W * H];
            var words = dealer.Split(' ');
            string top = words.Length > 1 ? words[0] : dealer;
            string low = words.Length > 1 ? dealer.Substring(top.Length + 1) : "";
            void Line(string s, float y, float ux, float uy, float r, float gap, float room)
            {
                if (s.Length == 0) return;
                float w = Text(ink, W, H, s, 0, 0, ux, uy, r, gap, false);
                float k = w > room ? room / w : 1f;
                Text(ink, W, H, s, (W - w * k) * 0.5f, y, ux * k, uy, r * Mathf.Lerp(1f, k, 0.5f), gap * k);
            }
            Line(top, low.Length > 0 ? 34f : 60f, 6.4f, 8.2f, 4.2f, 8f, W - 56f);
            Line(low, 122f, 4.0f, 3.6f, 2.4f, 12f, W - 90f);
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int e = Mathf.Min(Mathf.Min(x, W - 1 - x), Mathf.Min(y, H - 1 - y));
                    Color c = e <= 1 ? field * 0.5f : e >= 9 && e <= 12 ? cream : field;
                    px[(H - 1 - y) * W + x] = Color.Lerp(c, cream, ink[y * W + x]);
                }
            foreach (int hx in new[] { 80, 304 }) Disc(px, W, H, hx, 22, 6f, new Color(0.55f, 0.56f, 0.57f), 1f);
            t = new Texture2D(W, H, TextureFormat.RGBA32, true)
            { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4, name = "Insert " + dealer };
            t.SetPixels32(px);
            t.Apply(true, false);
            inserts[dealer] = t;
            return t;
        }

        /// <summary>Put a dealer's insert on a car's plate renderer (no lamp: the turntable).</summary>
        public static void ApplyInsert(Renderer r, string dealer)
        {
            if (r == null) return;
            if (mpb == null) mpb = new MaterialPropertyBlock();
            r.GetPropertyBlock(mpb);
            mpb.SetTexture("_MainTex", InsertTex(dealer));
            mpb.SetFloat("_NightVtx", 0f);
            r.SetPropertyBlock(mpb);
        }
    }
}
