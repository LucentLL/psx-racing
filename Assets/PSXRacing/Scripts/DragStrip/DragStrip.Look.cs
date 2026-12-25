using System;
using System.Collections.Generic;
using PSXRacing.City;
using UnityEngine;
using Mat = PSXRacing.DragSite.Mat;

namespace PSXRacing
{
    /// <summary>What the drag strip wears. The asphalt and the concrete are the city's own materials (the parking lots' and the
    /// concrete junctions'), laid the way the lots lie, so the site and the city meet in one picture; the pits, the racing lanes and
    /// the cast walls wear the strip's three sheets (Resources/DragStrip; their HD maps come with the HD tier, tools/drag-kit.ps1); the rest is plain colour over a small made pattern.</summary>
    public sealed partial class DragStrip
    {
        static readonly Material[] mats = new Material[(int)Mat.COUNT];
        static readonly Material[] own = new Material[(int)Mat.COUNT];
        static readonly Dictionary<string, Texture2D> made = new Dictionary<string, Texture2D>();

        static Material City(CityMeshes.Slot slot)
        {
            var kit = CityKit.Get(); int i = (int)slot;
            return kit != null && kit.slots != null && i < kit.slots.Length ? kit.slots[i] : null;
        }

        /// <summary>The materials for the season worn now.</summary>
        static void Dress()
        {
            var lot = City(CityMeshes.SlotOf(CityMeshes.JunctionProfile, CityMeshes.Surface.AsphaltOld));
            var slab = City(CityMeshes.SlotOf(CityMeshes.JunctionProfile, CityMeshes.Surface.ConcreteOld));
            var plain = City(CityMeshes.Slot.Concrete);
            mats[(int)Mat.Asphalt] = SeasonDress.Substitute(lot);
            mats[(int)Mat.Launch] = SeasonDress.Substitute(slab);
            mats[(int)Mat.Apron] = KitPits ? Own(Mat.Apron, lot, Sheet("drag_apron"), Color.white) : mats[(int)Mat.Asphalt];
            mats[(int)Mat.Rubber] = RubberOn();
            mats[(int)Mat.Grip] = Own(Mat.Grip, lot, Sheet("drag_grip"), Color.white);
            mats[(int)Mat.Cast] = Own(Mat.Cast, plain, Sheet("drag_cast"), Color.white);
            mats[(int)Mat.Sand] = Own(Mat.Sand, plain, Pattern("sand"), new Color(0.78f, 0.68f, 0.50f));
            mats[(int)Mat.Metal] = Own(Mat.Metal, plain, Pattern("dull"), new Color(0.55f, 0.57f, 0.58f));
            mats[(int)Mat.Seat] = Own(Mat.Seat, plain, Pattern("plank"), new Color(0.72f, 0.74f, 0.75f));
            mats[(int)Mat.Siding] = Own(Mat.Siding, plain, Pattern("rib"), new Color(0.80f, 0.78f, 0.70f));
            mats[(int)Mat.Roof] = Own(Mat.Roof, plain, Pattern("seam"), new Color(0.40f, 0.42f, 0.44f));
            mats[(int)Mat.Glass] = Own(Mat.Glass, plain, Pattern("pane"), new Color(0.20f, 0.26f, 0.30f));
            mats[(int)Mat.Black] = Own(Mat.Black, plain, Pattern("dull"), new Color(0.09f, 0.09f, 0.10f));
            mats[(int)Mat.White] = Own(Mat.White, lot, Pattern("paint"), new Color(0.82f, 0.82f, 0.79f));
            mats[(int)Mat.Yellow] = Own(Mat.Yellow, lot, Pattern("paint"), new Color(0.80f, 0.62f, 0.12f));
            mats[(int)Mat.Lens] = Own(Mat.Lens, plain, Pattern("dull"), new Color(1f, 0.95f, 0.84f));
            mats[(int)Mat.Orange] = Own(Mat.Orange, plain, Pattern("dull"), new Color(0.85f, 0.34f, 0.08f));
            if (own[(int)Mat.Lens] != null) own[(int)Mat.Lens].SetFloat("_Emission", 1f);   // (the shader lights it by the hour)
            if (own[(int)Mat.Apron] != null) own[(int)Mat.Apron].mainTextureScale = new Vector2(3f, 3f);   // (laid like the lots, 12 m a unit; the sheet is 4 m)
            foreach (var m in new[] { Mat.Apron, Mat.Grip, Mat.Cast }) if (own[(int)m] != null) TextureHD.Apply(own[(int)m]);
            foreach (var m in new[] { Mat.White, Mat.Yellow }) if (own[(int)m] != null) { own[(int)m].SetFloat("_ZOffF", -1f); own[(int)m].SetFloat("_ZOffU", -1f); }
        }

        static Material Own(Mat what, Material like, Texture2D sheet, Color tint)
        {
            ref var m = ref own[(int)what];
            if (m == null)
            {
                if (like == null) return null;
                // (a copy of a material the city draws with: its variants are warm. None of its HD maps: they belong to its own picture.)
                m = new Material(like) { name = "DragStrip " + what, hideFlags = HideFlags.DontSave };
                m.DisableKeyword("PSX_HD"); m.SetFloat("_RoadBaseOn", 0f); m.SetVector("_RoadLane", Vector4.zero); m.SetVector("_RoadGutter", Vector4.zero); m.SetFloat("_MainTexRaw", 0f);
                m.mainTexture = sheet; m.mainTextureScale = Vector2.one; m.mainTextureOffset = Vector2.zero; m.SetColor("_Color", tint);
            }
            return m;
        }

        /// <summary>The pits in the strip's own sheet (false: in the city's lot asphalt). For the first pictures, side by side.</summary>
        public static bool KitPits = Environment.GetEnvironmentVariable("PSX_DRAGPITS") != "0";
        /// <summary>For a tool that changed a switch in here: the materials again, on every piece.</summary>
        public static void Redress() { if (root != null) worn = int.MinValue; }

        /// <summary>Rubber over the lanes, blended: the wheel tracks darker, and past the lane's edge a layer that thins out over the
        /// concrete, so that no edge is ruled with a pencil. u across 8 m, the lane's middle at a half; v along.</summary>
        static Material RubberOn()
        {
            ref var m = ref own[(int)Mat.Rubber]; if (m != null) return m;
            var s = Shader.Find("PSX/Decal"); if (s == null) return own[(int)Mat.Black];
            const int W = 256, H = 256; var px = new Color32[W * H]; var rnd = new System.Random(402);
            // streaks along the lane: one row of noise per column, bent slowly down the strip so that it repeats after H
            var a = new float[W]; var p = new float[W]; for (int x = 0; x < W; x++) { a[x] = (float)rnd.NextDouble(); p[x] = (float)rnd.NextDouble(); }
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float c = ((x + 0.5f) / W - 0.5f) * 8f, d = Mathf.Abs(c), n = 0.6f * a[x] + 0.4f * a[(x + 1) % W], w = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * (y / (float)H + p[x]));
                    float track = Mathf.Exp(-Mathf.Pow((d - 0.78f) / 0.24f, 2f)), al, v;
                    if (d < 3.1f) { al = track * (0.42f + 0.22f * n * w); v = 0.045f; }
                    else { float q = Mathf.Clamp01((d - 3.1f) / 0.85f); al = 0.92f * Mathf.Pow(1f - q, 1.4f) * Mathf.Lerp(1f, 0.25f + 0.9f * n * (0.6f + 0.4f * w), Mathf.Clamp01(q * 4f)); v = 0.16f; }
                    byte g = (byte)Mathf.RoundToInt(v * 255f); px[y * W + x] = new Color32(g, g, g, (byte)Mathf.Clamp(Mathf.RoundToInt(al * 255f), 0, 255));
                }
            for (int y = 0; y < H; y++) { px[y * W].a = 0; px[y * W + W - 1].a = 0; }
            var t = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = "DragStrip rubber", wrapModeU = TextureWrapMode.Clamp, wrapModeV = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8, hideFlags = HideFlags.DontSave };
            t.SetPixels32(px); t.Apply(true, true); made["rubber"] = t;
            m = new Material(s) { name = "DragStrip Rubber", hideFlags = HideFlags.DontSave, mainTexture = t, renderQueue = 2790 };   // (under the tire marks, 2800)
            m.SetFloat("_Lit", 1f); m.SetFloat("_MainTexRaw", 0f);
            return m;
        }

        static Texture2D Sheet(string name) => Resources.Load<Texture2D>("DragStrip/" + name) ?? Pattern("dull");

        /// <summary>A small seamless pattern, made once: every one repeats on both axes.</summary>
        static Texture2D Pattern(string kind)
        {
            if (made.TryGetValue(kind, out var t) && t != null) return t;
            const int N = 128; var px = new Color32[N * N]; var rnd = new System.Random(1225);
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float v = 0.94f + 0.06f * (float)rnd.NextDouble(), u = x / (float)N, w = y / (float)N;
                    switch (kind)
                    {
                        case "sand": v = 0.80f + 0.20f * (float)rnd.NextDouble(); break;
                        case "rib": { float k = Mathf.Abs(Mathf.Sin(Mathf.PI * u * 16f)); v *= 0.70f + 0.30f * k; } break;                  // (a rib every 19 cm)
                        case "seam": { float k = u * 8f % 1f; v *= k < 0.08f ? 1.15f : k < 0.16f ? 0.70f : 0.95f; } break;                   // (a standing seam every half metre)
                        case "plank": { float k = w * 8f % 1f; v *= k < 0.10f ? 0.62f : 0.98f; } break;
                        case "pane": v = u * 2f % 1f < 0.05f || w < 0.03f ? 1.9f : 0.96f + 0.04f * w; break;                                 // (a mullion every metre and a half)
                        case "paint": v = 0.90f + 0.10f * (float)rnd.NextDouble(); break;
                    }
                    byte c = (byte)Mathf.Clamp(Mathf.RoundToInt(v * 220f), 0, 255); px[y * N + x] = new Color32(c, c, c, 255);
                }
            t = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "DragStrip " + kind, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8, hideFlags = HideFlags.DontSave };
            t.SetPixels32(px); t.Apply(true, true);
            return made[kind] = t;
        }

        static Material[] MaterialsOf(DragSite.Piece p)
        {
            var a = new Material[p.subs.Length];
            for (int i = 0; i < a.Length; i++) a[i] = mats[(int)p.subs[i].mat];
            return a;
        }

        /// <summary>The floodlights: 1999, metal halide, 65 ft up. Lit with the street lamps, in the city's lamp field.</summary>
        static void StandLamps()
        {
            var L = site.Lamps; if (L == null || L.Length == 0) return;
            var heads = new Vector3[L.Length]; var gains = new float[L.Length]; var white = new bool[L.Length];
            for (int i = 0; i < L.Length; i++) { heads[i] = site.World(L[i].s, L[i].t, L[i].y); gains[i] = FloodGain; white[i] = true; }
            var go = new GameObject("Drag lamps"); go.transform.SetParent(root.transform, false);
            var glow = go.AddComponent<NightGlow>(); glow.cityField = true; glow.Init(heads, gains, white);
        }
        /// <summary>A floodlight's light on the ground, in street lamps.</summary>
        public static float FloodGain = 1.6f;
    }
}
