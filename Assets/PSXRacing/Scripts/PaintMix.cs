using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// PAINT MIX (paint-1224; the owner, 2026-12-24, slide 4: "Is it possible to change paint color this way, or do I need
    /// to make a new texture layer for each paint color for each car?"): ANY colour out of one sheet a car.
    ///
    /// The paint shader draws mixed colour x (texel / the sheet's own paint) wherever the shell's material mask says paint
    /// (PSXCarPaint.shader, _PSXTint). It is the sum tools/carmodels/recolour.py does when it bakes a colour into a sheet of
    /// its own, done as the car is drawn. The mask is the one the car ships (<see cref="CarMatMask"/>), finer at its edges; the sheet's
    /// own paint is measured once a livery by tools/carmodels/paintref.py (Resources/CarPaintRef.txt). The colour is a
    /// number of the MATERIAL, never of a renderer (SRP batcher): one material for each car and colour in use.
    ///
    /// A mixed colour travels the game as a livery index, like every baked one: <see cref="Flag"/> | RRGGBB. In a save it is
    /// "#RRGGBB" in the same field a livery's name is in (OwnedCar.paintSkin). With the LAB row off, or on a shell that has
    /// no mask, it is the nearest baked livery; a build from before this round finds no such name and shows the factory colour.
    /// </summary>
    public static class PaintMix
    {
        static bool on = System.Environment.GetEnvironmentVariable("PSX_PAINTMIX") == "1";
        /// <summary>The row's default: off until the owner has judged it.</summary>
        public static bool Default => false;
        public static bool On { get => on; set => on = value; }

        const int Flag = 0x01000000;
        /// <summary>The paint shader's own program for a mixed car: no other car's program knows the mix.</summary>
        public const string Keyword = "PSX_PAINT_MIX";
        static readonly int TintId = Shader.PropertyToID("_PSXTint"), FromId = Shader.PropertyToID("_PSXTintFrom");

        // ---- the colour as an index and in a save ----
        public static bool IsMix(int skin) => skin >= Flag && skin < Flag * 2;
        public static int Code(Color32 c) => Flag | c.r << 16 | c.g << 8 | c.b;
        public static Color32 ColorOf(int skin) => new Color32((byte)(skin >> 16), (byte)(skin >> 8), (byte)skin, 255);
        public static string SaveName(int skin) => "#" + (skin & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture);
        public static bool TryParse(string s, out int skin)
        {
            skin = -1;
            if (string.IsNullOrEmpty(s) || s.Length != 7 || s[0] != '#' ||
                !int.TryParse(s.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int rgb)) return false;
            skin = Flag | rgb;
            return true;
        }

        // ---- the sliders ----
        /// <summary>Paint has no pure black, pure white or pure primary: the darkest is a black car's 18 of 255, the lightest a
        /// white car's 229, the strongest colour keeps 4 % of the others. Outside that a car reads as a hole or as a lamp.</summary>
        const float VMin = 0.07f, VMax = 0.90f, SMax = 0.96f;
        /// <param name="h">0..360</param><param name="s">0..100</param><param name="b">0..100</param>
        public static int FromSliders(float h, float s, float b) =>
            Code(Color.HSVToRGB(Mathf.Repeat(h, 360f) / 360f, Mathf.Clamp01(s / 100f) * SMax, Mathf.Lerp(VMin, VMax, b / 100f)));
        public static void ToSliders(Color c, out float h, out float s, out float b)
        {
            Color.RGBToHSV(c, out h, out s, out b);
            h = Mathf.Repeat(Mathf.Round(h * 360f), 360f);
            s = Mathf.Round(Mathf.Clamp01(s / SMax) * 100f);
            b = Mathf.Round(Mathf.InverseLerp(VMin, VMax, b) * 100f);
        }

        /// <summary>What a person would call it: "DARK BLUE", "SILVER".</summary>
        public static string NameOf(int skin)
        {
            Color.RGBToHSV(ColorOf(skin), out float h, out float s, out float v);
            h *= 360f;
            if (s < 0.13f || v < 0.145f) return v < 0.18f ? "BLACK" : v < 0.40f ? "DARK GRAY" : v < 0.60f ? "GRAY" : v < 0.80f ? "SILVER" : "WHITE";
            string n = h < 14f || h >= 345f ? "RED" : h < 42f ? (v < 0.62f ? "BROWN" : "ORANGE") : h < 66f ? "YELLOW" : h < 88f ? "LIME" : h < 160f ? "GREEN"
                     : h < 188f ? "TEAL" : h < 258f ? "BLUE" : h < 292f ? "PURPLE" : "PINK";
            return v < 0.55f && n != "BROWN" ? "DARK " + n : s < 0.45f && v > 0.6f ? "LIGHT " + n : n;
        }

        /// <summary>A ready-made paint whose sheet has no colour in its name ("gtr_99_512x256"), by its measured colour; null: not measured.</summary>
        public static string BakedName(CarModelDef def, int skin)
        {
            if (!RefFor(def, out _, out _) || def.skinNames == null || skin < 0 || skin >= def.skinNames.Length) return null;
            foreach (var r in refs[def.key]) if (r.livery == def.skinNames[skin]) return NameOf(Code(new Color(r.rgb.x, r.rgb.y, r.rgb.z).gamma));
            return null;
        }

        // ---- the sheet a mix starts from ----
        struct Ref { public string livery; public Vector3 rgb; public float power; }
        static Dictionary<string, List<Ref>> refs;
        /// <summary>TOOLS: start every mix from the livery with this word in its name (null: the shell's first line).</summary>
        public static string ForceBase;

        static bool RefFor(CarModelDef def, out int skin, out Ref r)
        {
            skin = -1; r = default;
            if (def == null || def.SkinCount == 0) return false;
            if (refs == null)
            {
                refs = new Dictionary<string, List<Ref>>();
                var t = Resources.Load<TextAsset>("CarPaintRef");
                if (t != null)
                    foreach (var line in t.text.Split('\n'))
                    {
                        var p = line.Trim().Split(' ');
                        if (p.Length != 6 || p[0] == "#") continue;
                        float F(int i) => float.Parse(p[i], CultureInfo.InvariantCulture);
                        if (!refs.TryGetValue(p[0], out var l)) refs[p[0]] = l = new List<Ref>();
                        l.Add(new Ref { livery = p[1], rgb = new Vector3(F(2), F(3), F(4)), power = F(5) });
                    }
            }
            if (!refs.TryGetValue(def.key, out var rows)) return false;
            for (int pass = ForceBase != null ? 0 : 1; pass < 2; pass++)
                foreach (var row in rows)
                {
                    if (pass == 0 && !row.livery.Contains(ForceBase)) continue;
                    for (int i = 0; i < def.SkinCount; i++)
                        if (def.skinNames != null && i < def.skinNames.Length && def.skinNames[i] == row.livery) { skin = i; r = row; return true; }
                }
            return false;
        }

        /// <summary>The mask a mix is drawn through (tools/carmodels/paintmask.py): glass, metal and trim as in the shell's shipped mask, the
        /// paint finer at its edges, where the shipped one leaves a line of the sheet's OLD colour round a window. Loaded for a car in a
        /// mixed colour only. coupe_88 has no trusted shipped mask (false panes in its broken rear window): its classes stay on the old
        /// rule, only the paint is read.</summary>
        static Texture2D PaintOnlyMask(string shell) => CarMatMask.PaintOnly(shell);

        /// <summary>Would the sliders work on this shell?</summary>
        public static bool Can(CarModelDef def) =>
            RefFor(def, out _, out _) && (CarMatMask.For(def.key) != null || PaintOnlyMask(def.key) != null);

        // ---- the materials ----
        static readonly Dictionary<(string, int, int), Material> made = new Dictionary<(string, int, int), Material>();

        /// <summary>The material of a body in this livery or mix: every place that dresses a car asks here.</summary>
        public static Material MaterialFor(CarModelDef def, int skin)
        {
            if (def == null || def.SkinCount == 0) return null;
            if (!IsMix(skin) || !Can(def)) return def.skinMaterials[IsMix(skin) ? NearestBaked(def, skin) : Mathf.Clamp(skin, 0, def.SkinCount - 1)];
            RefFor(def, out int from, out _);
            var key = (def.key, skin, from);
            if (made.TryGetValue(key, out var m) && m != null) return m;
            made[key] = m = Make(def, null, skin);
            return m;
        }

        /// <summary>The livery index a body really wears for one asked (a mix it cannot wear: the nearest baked).</summary>
        public static int Worn(CarModelDef def, int skin) =>
            def == null || def.SkinCount == 0 ? -1 : !IsMix(skin) ? Mathf.Clamp(skin, 0, def.SkinCount - 1) : Can(def) ? skin : NearestBaked(def, skin);

        public static int NearestBaked(CarModelDef def, int skin) => def == null ? 0 : Mathf.Max(0, def.SkinFor(SaveName(skin), 0));

        /// <summary>The turntable's: ONE material, repainted in place, however many colours a slider passes through.</summary>
        public static Material Live(CarModelDef def, int skin, ref Material live)
        {
            if (!IsMix(skin) || !Can(def)) return MaterialFor(def, skin);
            return live = Make(def, live, skin);
        }

        static Material Make(CarModelDef def, Material into, int skin)
        {
            RefFor(def, out int from, out var r);
            var src = def.skinMaterials[from];
            if (into == null) into = new Material(src) { hideFlags = HideFlags.HideAndDontSave };
            else if (into.mainTexture != src.mainTexture) { into.shader = src.shader; into.CopyPropertiesFromMaterial(src); }
            into.name = src.name + "_mix";
            PSXTexDecode.Stamp(into);
            var fine = PaintOnlyMask(def.key);
            if (fine != null) into.SetTexture(CarMatMask.MaskId, fine);
            var c = ((Color)ColorOf(skin)).linear;
            into.EnableKeyword(Keyword);
            into.SetVector(TintId, new Vector4(c.r, c.g, c.b, 1f));
            into.SetVector(FromId, new Vector4(r.rgb.x, r.rgb.y, r.rgb.z, r.power));
            return into;
        }

        /// <summary>A material COPIED from a car's and given a texture of its own (a brake disc, a jack stand) is no paint.</summary>
        public static void Clear(Material m) { if (m == null || !m.HasProperty(TintId)) return; m.DisableKeyword(Keyword); m.SetVector(TintId, Vector4.zero); }

        /// <summary>The paint of a livery as the sliders should start from it: measured off the car, not the menu's swatch.</summary>
        public static Color PaintOf(CarModelDef def, int skin)
        {
            if (IsMix(skin)) return ColorOf(skin);
            if (RefFor(def, out _, out _) && def.skinNames != null && skin >= 0 && skin < def.skinNames.Length)
                foreach (var r in refs[def.key])
                    if (r.livery == def.skinNames[skin]) return new Color(r.rgb.x, r.rgb.y, r.rgb.z).gamma;
            return LifeSim.Paint.SwatchOf(def, skin);
        }

        /// <summary>TOOLS: forget the made materials (after the shells were loaded again).</summary>
        public static void Forget()
        {
            foreach (var m in made.Values) if (m != null) { if (Application.isPlaying) Object.Destroy(m); else Object.DestroyImmediate(m); }
            made.Clear();
            refs = null;
        }
    }
}
