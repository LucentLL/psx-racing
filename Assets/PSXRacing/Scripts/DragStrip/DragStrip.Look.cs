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
            mats[(int)Mat.Glass] = Own(Mat.Glass, plain, Pattern("pane"), new Color(0.17f, 0.25f, 0.32f));
            mats[(int)Mat.Black] = Own(Mat.Black, plain, Pattern("dull"), new Color(0.09f, 0.09f, 0.10f));
            mats[(int)Mat.White] = Own(Mat.White, lot, Pattern("paint"), new Color(0.82f, 0.82f, 0.79f));
            mats[(int)Mat.Yellow] = Own(Mat.Yellow, lot, Pattern("paint"), new Color(0.80f, 0.62f, 0.12f));
            mats[(int)Mat.Lens] = Own(Mat.Lens, plain, Pattern("dull"), new Color(1f, 0.95f, 0.84f));
            mats[(int)Mat.Orange] = Own(Mat.Orange, plain, Pattern("dull"), new Color(0.85f, 0.34f, 0.08f));
            mats[(int)Mat.Fascia] = Own(Mat.Fascia, plain, Pattern("dull"), new Color(0.60f, 0.24f, 0.13f));
            mats[(int)Mat.Wall] = Own(Mat.Wall, plain, Sheet("drag_cast"), new Color(1.24f, 1.24f, 1.20f));   // (the cast wall's own picture, painted white)
            mats[(int)Mat.Field] = Own(Mat.Field, plain, Pattern("fields"), Color.white);
            mats[(int)Mat.Worn] = WornOn();
            windows = -1; Windows();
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

        /// <summary>What years of cars leave on asphalt, blended over it: across, a wheel's path (0 to 1/4), a tar seam (to 5/16), a crack (to 3/8), a patch (to
        /// 1/2) and eight oil spots; the four strips repeat every 8 m along the way. tools/dragstrip/gen.py lays it.</summary>
        static Material WornOn()
        {
            ref var m = ref own[(int)Mat.Worn]; if (m != null) return m;
            var s = Shader.Find("PSX/Decal"); if (s == null) return own[(int)Mat.Black];
            const int W = 512, H = 512; var px = new Color32[W * H]; var rnd = new System.Random(77);
            // noise that repeats up the picture: a few turns of a circle through the plane
            float N(float x, float v, float scale, int turns) { float a = v * 2f * Mathf.PI; return Mathf.PerlinNoise(100f + x * scale + Mathf.Cos(a) * turns * 1.3f, 100f + Mathf.Sin(a) * turns * 1.3f); }
            for (int y = 0; y < H; y++)
            {
                float v = y / (float)H, w1 = (N(3f, v, 1f, 3) - 0.5f) * 0.05f, w2 = (N(9f, v, 1f, 7) - 0.5f) * 0.34f + (N(17f, v, 1f, 22) - 0.5f) * 0.10f, cw = 0.35f + N(23f, v, 1f, 9);
                for (int x = 0; x < W / 2; x++)
                {
                    float u = (x + 0.5f) / W, al = 0f, tone = 0.03f;
                    if (u < 0.25f) { float d = (u / 0.25f - 0.5f) * 1f; al = Mathf.Exp(-d * d / 0.030f) * (0.20f + 0.26f * N(u * 40f, v, 1f, 2)); if (Mathf.Abs(d) > 0.46f) al = 0f; }
                    else if (u < 0.3125f) { float d = ((u - 0.25f) / 0.0625f - 0.5f) * 0.30f - w1; al = Mathf.Clamp01((0.034f - Mathf.Abs(d)) / 0.010f) * 0.80f; }
                    else if (u < 0.375f) { float d = ((u - 0.3125f) / 0.0625f - 0.5f) * 0.50f - w2 * 0.5f; al = Mathf.Clamp01((0.016f * cw - Mathf.Abs(d)) / 0.012f + 0.35f) * (Mathf.Abs(d) < 0.03f ? 0.62f : 0f); }
                    else { al = u < 0.385f || u > 0.495f ? 0.26f : 0.21f + 0.10f * (float)rnd.NextDouble(); tone = 0.035f; }
                    byte g = (byte)(tone * 255f); px[y * W + x] = new Color32(g, g, g, (byte)(Mathf.Clamp01(al) * 255f));
                }
            }
            // oil: blobs of several sizes round a middle, soft at the rim, a few drops beside them
            for (int c = 0; c < 8; c++)
            {
                var b = new Vector4[14]; for (int i = 0; i < b.Length; i++) { float a = (float)rnd.NextDouble() * 6.283f, r = i < 6 ? 0.16f * (float)rnd.NextDouble() : 0.18f + 0.22f * (float)rnd.NextDouble(); b[i] = new Vector4(0.5f + Mathf.Cos(a) * r, 0.5f + Mathf.Sin(a) * r, i < 6 ? 0.07f + 0.11f * (float)rnd.NextDouble() : 0.012f + 0.03f * (float)rnd.NextDouble(), i < 6 ? 0.55f : 0.45f + 0.3f * (float)rnd.NextDouble()); }
                for (int y = 0; y < 128; y++)
                    for (int x = 0; x < 128; x++)
                    {
                        float fx = (x + 0.5f) / 128f, fy = (y + 0.5f) / 128f, keep = 1f, bend = (Mathf.PerlinNoise(c * 13f + fx * 9f, fy * 9f) - 0.5f) * 0.05f;
                        foreach (var q in b) { float d = Mathf.Sqrt((fx - q.x) * (fx - q.x) + (fy - q.y) * (fy - q.y)) + bend; keep *= 1f - q.w * Mathf.Clamp01((q.z - d) / (q.z * 0.45f)); }
                        float rim = Mathf.Clamp01(Mathf.Min(Mathf.Min(fx, 1f - fx), Mathf.Min(fy, 1f - fy)) * 16f - 0.3f);
                        px[(c / 2 * 128 + y) * W + 256 + c % 2 * 128 + x] = new Color32(9, 8, 7, (byte)(Mathf.Clamp01((1f - keep) * rim) * 0.78f * 255f));
                    }
            }
            var t = new Texture2D(W, H, TextureFormat.RGBA32, 5, false) { name = "DragStrip wear", wrapModeU = TextureWrapMode.Clamp, wrapModeV = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8, hideFlags = HideFlags.DontSave };
            t.SetPixels32(px); t.Apply(true, true); made["wear"] = t;
            m = new Material(s) { name = "DragStrip Wear", hideFlags = HideFlags.DontSave, mainTexture = t, renderQueue = 2785 };   // (under the rubber)
            m.SetFloat("_Lit", 1f); m.SetFloat("_MainTexRaw", 0f);
            return m;
        }

        static Texture2D Sheet(string name) => Resources.Load<Texture2D>("DragStrip/" + name) ?? Pattern("dull");

        /// <summary>A small seamless pattern, made once: every one repeats on both axes.</summary>
        static Texture2D Pattern(string kind)
        {
            if (made.TryGetValue(kind, out var t) && t != null) return t;
            if (kind == "rooms") return made[kind] = Rooms();
            if (kind == "fields") return made[kind] = Fields();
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

        /// <summary>The windows by night: 32 panes along, eight storeys up. An evening at the strip: half the rooms are dark, a few dim, the rest under
        /// fluorescent tubes or a warm bulb; a room is two to five panes wide.</summary>
        static Texture2D Rooms()
        {
            const int W = 512, H = 128, Pane = 16, Row = 16; var px = new Color32[W * H]; var rnd = new System.Random(90);
            for (int r = 0; r < H / Row; r++)
                for (int p = 0; p < W / Pane;)
                {
                    int wide = Mathf.Min(2 + rnd.Next(4), W / Pane - p); double k = rnd.NextDouble(); bool tube = rnd.NextDouble() < 0.7; float lit = k < 0.50 ? 0.05f : k < 0.68 ? 0.26f : 0.62f + 0.38f * (float)rnd.NextDouble();
                    var c = tube ? new Color(0.94f, 1f, 0.86f) : new Color(1f, 0.80f, 0.48f);
                    for (int q = 0; q < wide; q++, p++)
                    {
                        float blind = rnd.NextDouble() < 0.35 ? 0.25f + 0.5f * (float)rnd.NextDouble() : 0f;   // (a blind let down part of the way)
                        for (int y = 0; y < Row; y++)
                            for (int x = 0; x < Pane; x++)
                            {
                                float up = (y + 0.5f) / Row, g = x == 0 || y == 0 || y == Row - 1 ? 0.10f * Mathf.Max(lit, 0.3f) : lit * (up > 1f - blind ? 0.55f : 0.78f + 0.22f * up);
                                px[(r * Row + y) * W + p * Pane + x] = new Color(c.r * g, c.g * g, c.b * g, 1f);
                            }
                    }
                }
            var t = new Texture2D(W, H, TextureFormat.RGBA32, 4, false) { name = "DragStrip rooms", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8, hideFlags = HideFlags.DontSave };
            t.SetPixels32(px); t.Apply(true, true); return t;
        }

        /// <summary>Four painted fields for the walls, side by side: colors and shapes, no words.</summary>
        static Texture2D Fields()
        {
            const int W = 1024, H = 64, One = W / 4; var px = new Color32[W * H]; var rnd = new System.Random(4);
            Color navy = new Color(0.10f, 0.17f, 0.38f), red = new Color(0.62f, 0.12f, 0.10f), cream = new Color(0.86f, 0.83f, 0.72f), gold = new Color(0.82f, 0.60f, 0.12f), green = new Color(0.10f, 0.33f, 0.20f), dark = new Color(0.10f, 0.10f, 0.11f);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int k = x / One; float u = x % One / (float)H, v = (y + 0.5f) / H; Color c;   // (u in heights of the field: 0 to 4)
                    bool edge = u < 0.07f || u > 3.93f || v < 0.07f || v > 0.93f;
                    if (k == 0) c = edge ? cream : u - v * 0.6f > 2.9f && u - v * 0.6f < 3.15f || u - v * 0.6f > 0.35f && u - v * 0.6f < 0.6f ? cream : navy;
                    else if (k == 1) c = edge ? dark : Mathf.Abs(v - 0.5f) < 0.10f ? red : gold;
                    else if (k == 2) c = edge ? cream : (u < 0.9f || u > 3.1f) && ((int)(u * 5f) + (int)(v * 5f)) % 2 == 0 ? cream : red;
                    else c = edge ? cream : Mathf.Abs(u - 2f) + Mathf.Abs(v - 0.5f) * 1.6f < 0.62f ? gold : green;
                    float g = 0.92f + 0.08f * (float)rnd.NextDouble(); px[y * W + x] = new Color(c.r * g, c.g * g, c.b * g, 1f);
                }
            var t = new Texture2D(W, H, TextureFormat.RGBA32, 4, false) { name = "DragStrip fields", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 8, hideFlags = HideFlags.DontSave };
            t.SetPixels32(px); t.Apply(true, true); return t;
        }

        /// <summary>For the tools.</summary>
        internal static Material MaterialOf(DragSite.Mat m) => mats[(int)m];
        static Material[] MaterialsOf(DragSite.Piece p)
        {
            var a = new Material[p.subs.Length];
            for (int i = 0; i < a.Length; i++) a[i] = mats[(int)p.subs[i].mat];
            return a;
        }

        /// <summary>The floodlights: 1999, metal halide, 65 to 100 ft up. One sees them where they hang; what they light is where they are aimed
        /// (<see cref="DragFlood"/>), because the city's lamp field lights nothing that lies more than 16 m under a lamp.</summary>
        static void StandLamps()
        {
            var L = site.Lamps; if (L == null || L.Length == 0) return;
            var heads = new Vector3[L.Length]; var gains = new float[L.Length]; var white = new bool[L.Length];
            for (int i = 0; i < L.Length; i++) { heads[i] = site.World(L[i].s, L[i].t, L[i].y); gains[i] = GlareGain; white[i] = true; }
            var go = new GameObject("Drag lamps"); go.transform.SetParent(root.transform, false);
            var glow = go.AddComponent<NightGlow>(); glow.lampColour = (Halide.linear * StreetLights.MercuryGain).gamma; glow.Init(heads, gains, white, 0);   // (from the first on: halos only)
            var P = site.Pools; var at = new Vector4[P.Length];
            for (int i = 0; i < P.Length; i++) { var w = site.World(P[i].x, P[i].y, P[i].z); at[i] = new Vector4(w.x, w.y, w.z, P[i].w); }
            go = new GameObject("Drag light"); go.SetActive(false); go.transform.SetParent(root.transform, false); go.AddComponent<DragFlood>().at = at; go.SetActive(true);
        }
        /// <summary>A floodlight's glare, in street lamps'; and what all of them throw, x the plan's own numbers.</summary>
        public static float GlareGain = 1.6f, FloodGain = 0.3f;
        /// <summary>Metal halide, 1999: a cool white. The city's side streets have mercury heads, green-white; near the strip they pass over into this one,
        /// because the lamp field knows two colors and no more.</summary>
        public static readonly Color Halide = new Color(0.94f, 0.98f, 1.00f);
        static void Hue(Vector3 eye)
        {
            var q = site.Strip(eye.x, eye.z); float off = Mathf.Max(Mathf.Max(-560f - q.x, q.x - 1170f), Mathf.Abs(q.y) - 230f), k = Mathf.Clamp01(1f - off / 320f);
            StreetLights.FieldWhiteOverride = k <= 0f ? (Color?)null : Color.Lerp(StreetLights.Mercury, Halide, k);
        }

        /// <summary>Somebody is in the tower: the windows are lit with the street lamps.</summary>
        static int windows = -1;
        static void Windows()
        {
            int now = NightGlow.On ? 1 : 0; if (now == windows) return; windows = now;
            var m = own[(int)Mat.Glass]; if (m == null) return;
            m.mainTexture = Pattern(now == 1 ? "rooms" : "pane"); m.mainTextureScale = now == 1 ? new Vector2(1f / 16f, 1f / 8f) : Vector2.one;
            m.SetFloat("_Emission", now == 1 ? 0.5f : 0f); m.SetColor("_Color", now == 1 ? Color.white : new Color(0.17f, 0.25f, 0.32f));
        }
    }

    /// <summary>The floodlights' light where they are aimed, in the city's lamp field.</summary>
    sealed class DragFlood : MonoBehaviour
    {
        public Vector4[] at;
        /// <summary>For the tools: the light again, after its strength was changed.</summary>
        public void Again() => OnEnable();
        void OnEnable()
        {
            StreetLights.RemoveAll(this); if (at == null) return;
            foreach (var a in at) StreetLights.MarkField(StreetLights.Add(this, a, StreetLights.StreetRadius, StreetLights.MercuryLamp, StreetLights.StreetIntensity * a.w * DragStrip.FloodGain, StreetLights.Kind.Street), true, true);
        }
        void OnDisable() => StreetLights.RemoveAll(this);
    }
}
