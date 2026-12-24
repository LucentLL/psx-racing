using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// (weatherlayers-1223) THE GROUND LAYER'S PATCHY SNOW: the season's own grass, litter or sand with snow left on it in
    /// patches, as a verge looks two or three days after a fall. No bake and no new shader: a copy of each ground material
    /// with the snow as its second layer, laid by PSX/Lit's own world-space patches (PSX_GROUNDBLEND, two octaves).
    ///
    /// ONE COPY A GROUND MATERIAL, never one a tile or a renderer: the city has two (its grass and its creek banks), a stage
    /// three to six (<see cref="Count"/>, logged). They are plain materials of the same shader, so the SRP batcher takes
    /// them as it takes the ones they stand for. They are dropped with the scene.
    /// The tyres read the same patches (<see cref="Cover"/>, a line for line port): white is slippery, the grass between it
    /// is only wet.
    /// </summary>
    public static class PatchySnow
    {
        /// <summary>The patches' size (m) and their share of the ground.</summary>
        public const float PatchM = 7.5f, Share = 0.47f;
        /// <summary>The builder's snow ground tint (PSXRacingBuilder.SnowGroundTint).</summary>
        static readonly Color SnowTint = new Color(0.85f, 0.85f, 0.867f);
        static readonly int BlendTex = Shader.PropertyToID("_BlendTex"), BlendParams = Shader.PropertyToID("_BlendParams"),
                            BlendTint = Shader.PropertyToID("_BlendTint"), LawnEven = Shader.PropertyToID("_LawnEven"),
                            LawnGraze = Shader.PropertyToID("_LawnGraze"), RawId = Shader.PropertyToID("_MainTexRaw");

        static readonly Dictionary<Material, Material> made = new Dictionary<Material, Material>();
        static readonly Dictionary<Material, Material> back = new Dictionary<Material, Material>();
        public static int Count => made.Count;

        /// <summary>The material to draw in place of a ground's <paramref name="m"/>; <paramref name="snow"/> is that ground's
        /// own snow variant (its texture is the snow where the pack's is not staged).</summary>
        public static Material For(Material m, Material snow)
        {
            if (m == null || back.ContainsKey(m) || !m.HasProperty(BlendTex) || !m.HasProperty(BlendParams)) return m;
            if (made.TryGetValue(m, out var c) && c != null) return c;
            Texture white = SnowHD.Colour != null ? SnowHD.Colour : snow != null ? TextureTier.OriginalOf(snow.mainTexture) ?? snow.mainTexture : null;
            if (white == null) return m;
            c = new Material(m) { name = m.name + "_PatchySnow", hideFlags = HideFlags.DontSave };
            Lay(c, m, white);
            made[m] = c; back[c] = m;
            Debug.Log("[PatchySnow] " + c.name + " (" + made.Count + " in this scene)");
            return c;
        }

        /// <summary>The snow as the second layer of a copy of <paramref name="m"/>.</summary>
        static void Lay(Material c, Material m, Texture white)
        {
            // THE SHADER DECODES BOTH LAYERS BY THE FIRST ONE'S FLAG (_MainTexRaw). A mean snow texel is 0.75 linear: read
            // through a decode it did not need it would be 0.53, and undecoded where it needed one 0.88. The tint puts it back.
            bool raw = m.HasProperty(RawId) && m.GetFloat(RawId) > 0.5f, whiteRaw = PSXTexDecode.IsRaw(white);
            float k = raw == whiteRaw ? 1f : raw ? 0.75f / 0.53f : 0.75f / 0.88f;
            Color own = m.HasProperty("_Color") ? m.color.linear : Color.white, want = SnowTint.linear;
            var tint = new Color(k * want.r / Mathf.Max(own.r, 0.05f), k * want.g / Mathf.Max(own.g, 0.05f), k * want.b / Mathf.Max(own.b, 0.05f), 1f);
            c.SetTexture(BlendTex, white);
            c.SetVector(BlendParams, new Vector4(SnowHD.MainRepeat, PatchM, Share, 2f));   // (w 2: PSXLitNoise, the one Cover ports)
            if (c.HasProperty(BlendTint)) c.SetColor(BlendTint, tint.gamma);
            c.EnableKeyword("PSX_GROUNDBLEND");
            // (the evened lawn and its tips at a low angle are drawn over both layers: the snow would go under them)
            if (c.HasProperty(LawnEven)) c.SetVector(LawnEven, Vector4.zero);
            if (c.HasProperty(LawnGraze)) c.SetVector(LawnGraze, Vector4.zero);
        }

        /// <summary>The copies as their grounds are now (a row may have changed those since): in place, so no renderer is
        /// touched. Called when the wardrobe is put on.</summary>
        public static void Refresh()
        {
            foreach (var kv in made)
            {
                if (kv.Key == null || kv.Value == null) continue;
                var white = kv.Value.GetTexture(BlendTex);
                string name = kv.Value.name;
                kv.Value.CopyPropertiesFromMaterial(kv.Key);
                kv.Value.name = name;
                Lay(kv.Value, kv.Key, SnowHD.Colour != null ? SnowHD.Colour : white);
            }
        }

        /// <summary>The ground a copy stands in for; <paramref name="m"/> itself otherwise.</summary>
        public static Material Original(Material m) => m != null && back.TryGetValue(m, out var o) && o != null ? o : m;

        /// <summary>A new scene's wardrobe is up: the last one's copies go.</summary>
        public static void Drop()
        {
            foreach (var c in made.Values) if (c != null) { if (Application.isPlaying) Object.Destroy(c); else Object.DestroyImmediate(c); }
            made.Clear(); back.Clear();
        }

        // ---- the same patches for the tyres: PSX/Lit's PSX_GROUNDBLEND, line for line ----
        /// <summary>0..1: how much snow lies at a world point of patchy ground.</summary>
        public static float Cover(float x, float z)
        {
            float px = x / PatchM, py = z / PatchM;
            float n = RoadSurface.Noise(px, py) * 0.65f + RoadSurface.Noise(px * 2.7f + 17.3f, py * 2.7f + 17.3f) * 0.35f;
            return RoadSurface.SmoothStep01(1f - Share - 0.12f, 1f - Share + 0.12f, n);
        }
    }
}
