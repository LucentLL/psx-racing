using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE MATERIAL MASK, EDITOR SIDE (paintrefl 12-05; CarMatMask.cs). Writes one
    /// Resources/CarMatMask/&lt;shell&gt;_matmask.png per shell under Resources/CarModels, at the shell's Classic sheet
    /// size, linear RGBA coverage: R glass, G bright metal, B unpainted trim (tyres too), A body paint.
    ///
    /// DELIVERED: when the stage folder (PSX_CAR_MATMASK_SRC, else the HD stage PSX_CAR_HD_SRC, else
    /// C:\Users\mcgee\PSXHDStage\carhd) holds &lt;shell&gt;_matmask_hd.png in the shell's sheet layout at a whole
    /// multiple of the sheet's size, the file is that mask box-filtered down (coverage averages).
    ///
    /// FALLBACK, a shell with an HD set (PSX_CAR_HD_SRC stage or HDSrc/CarHD): its packed ORM map, box-filtered to the
    /// sheet: bright metal = metal over 0.6 and smooth; glass = dark (the sheet rule) with no metal, smooth and little
    /// coat; paint = any metal flake or a coat; trim = rough with no coat; anything else paint.
    /// FALLBACK (every other older shell): derived from the shell itself.
    ///   * Every triangle of the body and the wheel mesh is drawn into the sheet's UV space, so each texel knows
    ///     what samples it: the body or a wheel, how high (relative to the body's own height) and which way it
    ///     faces.
    ///   * A texel is DARK when the sheet's rule (PSX/CarPaint: dark and colourless) calls it glass in EVERY
    ///     livery of the shell - a texel any livery paints a colour is paint.
    ///   * Lamps (the shell's lamp map) are "everything else" (0).
    ///   * A dark texel on a face ABOVE THE BELT (BeltShare of the body's height) that is NOT FLAT TO THE SKY
    ///     (up under FlatUp) is GLASS. Other dark body texels are TRIM on a coloured car and PAINT on a dark one
    ///     (the shell's doors - below the belt, facing sideways - mostly dark: a black car's paint, not rubber).
    ///   * Wheel texels: dark is trim (the tyre), light and colourless bright metal (the rim), else paint.
    ///   * Everything else drawn on the body is PAINT. Chrome on the body is not found (it is painted as paint).
    /// Also written: Screenshots/carmatmask.txt (per shell: source, dark car, shares of each class).
    /// Batch: -executeMethod PSXRacing.EditorTools.CarMatMaskBaker.BakeBatch
    /// </summary>
    public static class CarMatMaskBaker
    {
        public const string OutDir = "Assets/PSXRacing/Resources/CarMatMask/";
        /// <summary>Where a baked mask that is NOT trusted goes (outside Assets: never shipped), for review.</summary>
        public const string ReviewDir = "Temp/CarMatMaskReview/";

        /// <summary>TRUSTED fallbacks (paintrefl follow-up 12-05: checked OLD rule | NEW mask, three-quarter view, all
        /// windows kept): only these, and any shell with a DELIVERED mask, ship a mask. Every other shell keeps the old
        /// rule's glass / paint in the game and gets the clear coat on what that rule calls paint.</summary>
        public static readonly HashSet<string> Trusted = new HashSet<string>
        {
            "civic_eg", "rx7_fd_93", "rx7_fd_99", "rx7_fd_nowing", "flatsix_coupe", "flatsix_coupe_87",
            "roadster_na_popup", "liftback_95", "roadster_99", "coupe_03", "gtr_99", "charger_70",
            "gt_hardtop_73", "rotary_coupe_87", "lux_coupe_97", "pony_coupe_67", "pony_coupe_96",
            "hatch_83_popup",   // cars-1206: the AE86 v20 brings its own mask (a delivered mask is trusted anyway)
            // cars-1213: the eight 12-13 deliveries bring their own masks (hatch_76, gtr_89, gt_liftback_97 and
            // fixed_roof_99 leave the failed-fallback list below; charger_70 and roadster_na_popup were here already)
            "gt_liftback_97", "coupe_99", "fixed_roof_99", "hatch_76", "gtr_89", "longnose_71",
        };

        /// <summary>Current shells whose fallback FAILED review, and why (a delivered mask or a later rule takes them
        /// one by one). The other ~28 pack shells were never reviewed.</summary>
        public static readonly Dictionary<string, string> Untrusted = new Dictionary<string, string>
        {
            { "viper_gts", "windscreen top band drawn trim (ORM path), old rule glass" },
            { "midship_coupe", "windscreen blotches drawn trim / paint, old rule glass" },
            { "rally_sedan_99", "windscreen blotchy paint, side windows paint (old rule too)" },
            { "pony_fastback_69", "black bonnet stripe and lower body drawn trim" },
            { "coupe_88", "dark lower two-tone paint drawn trim; and any mask leaves false shards down the middle of its broken rear window (matmask.py)" },
            { "gt_liftback_88", "dark car: side windows drawn paint" },
        };
        /// <summary>MADE HERE (12-23): masks tools/carmodels/matmask.py writes straight into OutDir, each compared with the
        /// old rule on the whole car by day and under a lamp. The baker keeps the file as it is unless the stage delivers one.</summary>
        public static readonly HashSet<string> MadeHere = new HashSet<string> { "rally_coupe_98", "bmw_e30" };
        /// <summary>
        /// GLASS CARRIED ON PAST THE CAR'S CENTRE LINE (12-23). A rear window drawn as one mirrored half ends in the sheet at
        /// the centre line; the delivered mask stops a texel or two past it. A broken pane feels for its frame 9 cm round every
        /// pixel (PSXCarGlass.cginc), took that end for a frame and left a row of shards down the middle of the window.
        /// Columns from-to, rows from-to (counted from the sheet's top, 512x256), the row they are copied from; no face lies there.
        /// </summary>
        static readonly Dictionary<string, int[]> Carry = new Dictionary<string, int[]>
        {
            { "sedan_98", new[] { 184, 224, 73, 78, 80 } },
            { "gt_coupe_92", new[] { 0, 104, 167, 168, 169 } },
        };
        /// <summary>THE INSIDE OF AN OPENING CAR (12-24): the points of the sheet that only the hood's underside and the bay take their
        /// colour from (column, row from the top; 2 x 2 texels each) are trim as well, else the clear coat mirrors on them like glass.
        /// Found, measured against the closed car and written by tools/carmodels/innermatte.py; here so that a bake keeps them.</summary>
        static readonly Dictionary<string, int[]> InnerMatte = new Dictionary<string, int[]>
        {
            { "fastback_96", Block(18, 234, 14, 14) },   // the shell of 12-31: one white patch of the sheet is the painted inner faces' alone
        };
        /// <summary>A whole patch of the sheet as InnerMatte's points: column, row from the top, width, height (even numbers).</summary>
        static int[] Block(int x, int y, int w, int h)
        {
            var p = new List<int>();
            for (int j = 0; j < h; j += 2) for (int i = 0; i < w; i += 2) { p.Add(x + i); p.Add(y + j); }
            return p.ToArray();
        }
        const string ModelsDir = "Assets/PSXRacing/Resources/CarModels/";
        const string LampDir = "Assets/PSXRacing/Resources/CarLights/";
        const string DefaultStage = @"C:\Users\mcgee\PSXHDStage\carhd";
        public const string DeliveredSuffix = "_matmask_hd";
        const float BeltShare = 0.60f;    // the belt: this share of the body's height over its lowest point
        const float FlatUp = 0.93f;
        const float FloorBelt = 0.45f, FloorFlat = 0.97f;   // the window floor on a coloured car (a dark car keeps the belt)       // a face whose up component is over this is a roof, a bonnet, a lid
        const float DarkRule = 0.30f;     // the sheet's glass rule over this = dark (PSX/CarPaint's rule)
        const float DarkCarShare = 0.50f; // over this share of the door band dark = a dark car

        static string Stage
        {
            get
            {
                string e = System.Environment.GetEnvironmentVariable("PSX_CAR_MATMASK_SRC");
                if (string.IsNullOrEmpty(e)) e = System.Environment.GetEnvironmentVariable("PSX_CAR_HD_SRC");
                return string.IsNullOrEmpty(e) ? DefaultStage : e;
            }
        }

        [MenuItem("PSX Racing/Cars/Bake Material Masks")]
        static void Menu() => Debug.Log("[CarMatMask] " + BakeAll());

        public static void BakeBatch()
        {
            string r = BakeAll();
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "carmatmask.txt"), r);
        }

        public static string BakeAll()
        {
            var log = new StringBuilder();
            Directory.CreateDirectory(OutDir);
            var only = System.Environment.GetEnvironmentVariable("PSX_CAR_MATMASK_ONLY");
            foreach (var path in Directory.GetFiles(ModelsDir, "*.prefab"))
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path.Replace('\\', '/'));
                var def = go != null ? go.GetComponent<CarModelDef>() : null;
                if (def == null || string.IsNullOrEmpty(def.key)) continue;
                if (!string.IsNullOrEmpty(only) && System.Array.IndexOf(only.Split(','), def.key) < 0) continue;
                try { log.AppendLine(Bake(def)); }
                catch (System.Exception e) { log.AppendLine($"{def.key}: EXCEPTION {e.Message}"); }
            }
            AssetDatabase.Refresh();
            CarMatMask.Forget();
            return log.ToString();
        }

        static Texture2D ReadPng(string assetOrFile)
        {
            if (string.IsNullOrEmpty(assetOrFile) || !File.Exists(assetOrFile)) return null;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            if (!t.LoadImage(File.ReadAllBytes(assetOrFile), false)) { Object.DestroyImmediate(t); return null; }
            return t;
        }

        static float Lin(byte c) { float v = c / 255f; return v <= 0.04045f ? v / 12.92f : Mathf.Pow((v + 0.055f) / 1.055f, 2.4f); }

        /// <summary>PSX/CarPaint's sheet rule: how much glass a texel is by its colour alone.</summary>
        public static float GlassRule(Color32 c)
        {
            float r = Lin(c.r), g = Lin(c.g), b = Lin(c.b);
            float lum = 0.30f * r + 0.59f * g + 0.11f * b;
            float hi = Mathf.Max(r, Mathf.Max(g, b)), lo = Mathf.Min(r, Mathf.Min(g, b));
            float chroma = (hi - lo) / Mathf.Max(hi, 0.08f);
            return Mathf.Clamp01((0.22f - lum) / 0.22f) * (1f - Mathf.Clamp01(chroma * 2.5f - 0.75f));
        }

        static string Bake(CarModelDef def)
        {
            string key = def.key;
            var sheets = new List<Texture2D>();
            if (def.skinMaterials != null)
                foreach (var m in def.skinMaterials)
                {
                    var main = m != null && m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
                    var t = main != null ? ReadPng(AssetDatabase.GetAssetPath(main)) : null;
                    if (t != null) sheets.Add(t);
                }
            if (sheets.Count == 0) return $"{key}: no readable sheet - skipped";
            int W = sheets[0].width, H = sheets[0].height;
            var outPath = OutDir + key + CarMatMask.Suffix + ".png";
            bool trusted = Trusted.Contains(key);
            var px = new Color32[W * H];
            string source;

            string delivered = Path.Combine(Stage, key + DeliveredSuffix + ".png");
            var dm = File.Exists(delivered) ? ReadPng(delivered) : null;
            if (dm == null && MadeHere.Contains(key) && File.Exists(outPath))
            {
                foreach (var s in sheets) Object.DestroyImmediate(s);
                return $"{key}: kept (made by tools/carmodels/matmask.py)";
            }
            if (dm != null && dm.width % W == 0 && dm.height % H == 0 && dm.width / W == dm.height / H)
            {
                int f = dm.width / W;
                var src = dm.GetPixels32();
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        int r = 0, g = 0, b = 0, a = 0;
                        for (int j = 0; j < f; j++)
                            for (int i = 0; i < f; i++)
                            {
                                var c = src[(y * f + j) * dm.width + x * f + i];
                                r += c.r; g += c.g; b += c.b; a += c.a;
                            }
                        int n = f * f;
                        px[y * W + x] = new Color32((byte)(r / n), (byte)(g / n), (byte)(b / n), (byte)(a / n));
                    }
                trusted = true;
                source = "DELIVERED " + delivered + $" ({dm.width}x{dm.height} -> {W}x{H})";
            }
            else
            {
                if (dm != null) Debug.LogWarning($"[CarMatMask] {delivered}: {dm.width}x{dm.height} is not the sheet {W}x{H} at a whole multiple - fallback used");
                source = Fallback(def, sheets, W, H, px);
            }
            if (Carry.TryGetValue(key, out var cr) && W == 512 && H == 256)
                for (int row = cr[2]; row <= cr[3]; row++)
                    System.Array.Copy(px, (H - 1 - cr[4]) * W + cr[0], px, (H - 1 - row) * W + cr[0], cr[1] - cr[0] + 1);
            if (InnerMatte.TryGetValue(key, out var im) && W == 512 && H == 256)
                for (int k = 0; k + 1 < im.Length; k += 2)
                    for (int q = 0; q < 4; q++) px[(H - 1 - im[k + 1] - q / 2) * W + im[k] + q % 2].b = 255;
            if (dm != null) Object.DestroyImmediate(dm);
            foreach (var s in sheets) Object.DestroyImmediate(s);

            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false, true);
            tex.SetPixels32(px);
            tex.Apply(false);
            if (!trusted)
            {
                // NOT SHIPPED: the shell keeps the old rule's classes in the game (no mask bound = _CarMatMaskOn 0)
                Directory.CreateDirectory(ReviewDir);
                File.WriteAllBytes(ReviewDir + key + CarMatMask.Suffix + ".png", tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                if (File.Exists(outPath)) AssetDatabase.DeleteAsset(outPath);
                Untrusted.TryGetValue(key, out string why);
                return $"{key}: NOT SHIPPED (untrusted{(why != null ? ": " + why : ": not reviewed")}) -> {ReviewDir}; {source}";
            }
            File.WriteAllBytes(outPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceSynchronousImport);
            var imp = AssetImporter.GetAtPath(outPath) as TextureImporter;
            if (imp != null)
            {
                imp.textureType = TextureImporterType.Default;
                imp.sRGBTexture = false;
                imp.alphaSource = TextureImporterAlphaSource.FromInput;
                imp.alphaIsTransparency = false;
                imp.mipmapEnabled = false;
                imp.isReadable = false;
                imp.filterMode = FilterMode.Bilinear;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.npotScale = TextureImporterNPOTScale.None;
                imp.textureCompression = TextureImporterCompression.Uncompressed;
                imp.SaveAndReimport();
            }
            int ng = 0, nm = 0, nt = 0, np = 0, nAny = 0;
            foreach (var c in px)
            {
                if (c.r > 127) ng++; if (c.g > 127) nm++; if (c.b > 127) nt++; if (c.a > 127) np++;
                if (c.r + c.g + c.b + c.a > 127) nAny++;
            }
            float d = Mathf.Max(1, nAny) / 100f;
            return $"{key}: {W}x{H} {source}; of classed texels glass {ng / d:0.0}% metal {nm / d:0.0}% trim {nt / d:0.0}% paint {np / d:0.0}%";
        }

        static string windowNote = "";

        static void Chroma(Color32 c, out float chroma, out float lum)
        {
            float r = Lin(c.r), g = Lin(c.g), b = Lin(c.b);
            lum = 0.30f * r + 0.59f * g + 0.11f * b;
            float hi = Mathf.Max(r, Mathf.Max(g, b)), lo = Mathf.Min(r, Mathf.Min(g, b));
            chroma = (hi - lo) / Mathf.Max(hi, 0.08f);
        }

        /// <summary>The median chroma of the outer door skins (the body colour's).</summary>
        static float BodyChroma(Cell[] cells, Color32[] sheet, int W, int H)
        {
            if (sheet == null) return 0f;
            var l = new List<float>();
            for (int i = 0; i < W * H; i++) if (cells[i].door && !cells[i].wheel) { Chroma(sheet[i], out float ch, out _); l.Add(ch); }
            if (l.Count == 0) return 0f;
            l.Sort();
            return l[l.Count / 2];
        }

        /// <summary>PSX/CarPaint's OLD glass per sheet texel, on the sheet the game draws (the HD colour sheet,
        /// box-averaged, where the shell has one; else the most glass any livery gives), matte-flagged texels 0.</summary>
        static float[] OldGlass(CarModelDef def, List<Texture2D> sheets, int W, int H)
        {
            var o = new float[W * H];
            var main = def.skinMaterials != null && def.skinMaterials.Length > 0 && def.skinMaterials[0] != null ? def.skinMaterials[0].GetTexture("_MainTex") : null;
            Texture2D hd = null;
            if (main != null)
            {
                string name = def.key + "__" + Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(main)) + "_hd.png";
                foreach (var dir in new[] { CarHD.EditorSrcRoot, HDStage }) { hd = ReadPng(Path.Combine(dir, name)); if (hd != null) break; }
            }
            if (hd != null && hd.width % W == 0 && hd.width / W == hd.height / H)
            {
                int f = hd.width / W;
                var src = hd.GetPixels32();
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        float acc = 0f;
                        for (int j = 0; j < f; j++) for (int i = 0; i < f; i++) { var c = src[(y * f + j) * hd.width + x * f + i]; acc += GlassRule(c) * (Mathf.Abs(c.a / 255f - 0.5f) <= 0.1f ? 0f : 1f); }
                        o[y * W + x] = acc / (f * f);
                    }
                Object.DestroyImmediate(hd);
                return o;
            }
            if (hd != null) Object.DestroyImmediate(hd);
            foreach (var s in sheets)
            {
                if (s.width != W || s.height != H) continue;
                var px = s.GetPixels32();
                for (int i = 0; i < px.Length; i++) o[i] = Mathf.Max(o[i], GlassRule(px[i]) * (Mathf.Abs(px[i].a / 255f - 0.5f) <= 0.1f ? 0f : 1f));
            }
            return o;
        }

        struct Cell { public bool body, wheel, door; public int bodyN, paneN, lowPaneN; public bool Pane => paneN * 2 >= bodyN && paneN > 0; }

        static string Fallback(CarModelDef def, List<Texture2D> sheets, int W, int H, Color32[] px)
        {
            var cells = new Cell[W * H];
            float yLo = 0f, yHi = 1f;
            if (def.bodyMesh != null)
            {
                var b = def.bodyMesh.bounds;
                yLo = b.min.y; yHi = b.max.y;
                Draw(def.bodyMesh, cells, W, H, false, b);
            }
            if (def.wheelMesh != null) Draw(def.wheelMesh, cells, W, H, true, def.bodyMesh != null ? def.bodyMesh.bounds : def.wheelMesh.bounds);

            // dark in every livery
            var sheetPx = new List<Color32[]>();
            foreach (var s in sheets) sheetPx.Add(s.width == W && s.height == H ? s.GetPixels32() : null);
            var dark = new bool[W * H];
            for (int i = 0; i < W * H; i++)
            {
                float g = 1f;
                foreach (var sp in sheetPx) if (sp != null) g = Mathf.Min(g, GlassRule(sp[i]));
                dark[i] = g > DarkRule;
            }
            // lamps
            var lamp = ReadPng(LampDir + def.key + "_lightmask.png");
            Color32[] lpx = lamp != null ? lamp.GetPixels32() : null;
            int lw = lamp != null ? lamp.width : 0, lh = lamp != null ? lamp.height : 0;

            // a dark car: its door band mostly dark
            int doorN = 0, doorDark = 0;
            for (int i = 0; i < W * H; i++)
                if (cells[i].door && !cells[i].wheel) { doorN++; if (dark[i]) doorDark++; }
            bool darkCar = doorN > 0 && doorDark > DarkCarShare * doorN;

            var first = sheetPx[0];
            var keep = new bool[W * H];
            // an HD set's packed map (R ao, G rough, B metal, A coat), at the sheet's size: where a shell has one,
            // its roughness / metal / coat tell glass, paint and trim apart (checked against the one delivered
            // mask, civic_eg: glass 96%, trim 94%, paint 78% + 22% unclassed agree)
            string ormFrom;
            var orm = HDOrm(def, W, H, out ormFrom);
            string ormNote = "";
            if (orm != null)
            {
                // the convention holds only where it finds the windows: not every delivery's ORM marks glass
                // smooth and unmetallic (rally_sedan_99's dark texels are all rough with a little metal)
                int cov = 0, gl = 0;
                for (int i = 0; i < W * H; i++)
                {
                    if (!cells[i].body) continue;
                    cov++;
                    var o = orm[i];
                    if (dark[i] && o.b < 0.02f && o.g < 0.32f && o.a < 0.45f && !(o.b > 0.6f && o.g < 0.5f)) gl++;
                }
                if (gl < 0.01f * cov) { ormNote = $"; HD ORM {ormFrom} not used: it marks {gl}/{cov} body texels as glass"; orm = null; }
            }
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    var c = cells[i];
                    byte R = 0, G = 0, B = 0, A = 0;
                    bool isLamp = false;
                    if (lpx != null)
                    {
                        var l = lpx[Mathf.Min(lh - 1, y * lh / H) * lw + Mathf.Min(lw - 1, x * lw / W)];
                        isLamp = l.r > 25 || l.g > 25 || l.b > 25 || l.a > 25;
                    }
                    if (isLamp || !(c.body || c.wheel)) { px[i] = new Color32(0, 0, 0, 0); keep[i] = isLamp; continue; }
                    if (orm != null)
                    {
                        var o = orm[i];
                        float rough = o.g, metal = o.b, coat = o.a;
                        if (metal > 0.6f && rough < 0.5f) G = 255;
                        else if (!(c.wheel && !c.body) && dark[i] && metal < 0.02f && rough < 0.32f && coat < 0.45f) R = 255;
                        else if (metal >= 0.03f || coat >= 0.45f) A = 255;
                        else if (rough > 0.55f && coat < 0.1f) B = 255;
                        else A = 255;
                    }
                    else if (c.wheel && !c.body)
                    {
                        if (dark[i]) B = 255;
                        else
                        {
                            var s = first != null ? first[i] : new Color32(128, 128, 128, 255);
                            int hi = Mathf.Max(s.r, Mathf.Max(s.g, s.b)), lo = Mathf.Min(s.r, Mathf.Min(s.g, s.b));
                            if (hi > 110 && (hi - lo) < 0.25f * hi) G = 255; else A = 255;
                        }
                    }
                    else if (dark[i])
                    {
                        if (c.Pane) R = 255;
                        else if (darkCar) A = 255;
                        else B = 255;
                    }
                    else A = 255;
                    px[i] = new Color32(R, G, B, A);
                }
            if (lamp != null) Object.DestroyImmediate(lamp);
            // THE WINDOW FLOOR (coordinator 12-05): a texel the OLD rule drew as glass (the sheet the game draws -
            // the HD sheet where there is one - dark, colourless, not flagged matte) on a face above the belt that is
            // not flat to the sky stays glass, whatever the rules above said: no shell has less window than before
            var oldG = OldGlass(def, sheets, W, H);
            int floorN = 0, sideN = 0;
            for (int i = 0; i < W * H; i++)
            {
                if (keep[i] || !cells[i].body || (darkCar ? cells[i].paneN : cells[i].lowPaneN) == 0 || oldG[i] <= 0.5f) continue;
                if (px[i].r < 128) floorN++;
                px[i] = new Color32(255, 0, 0, 0);
            }
            // SIDE WINDOWS THE OLD RULE MISSED (rally_sedan_99: grey-green panes on a blue car): on a car whose door
            // skins carry a clear colour, a texel sampled ONLY by faces above the belt that are not flat to the sky,
            // colourless in every livery and not bright, is glass (a pillar or a mirror in the body colour is not)
            float bodyChroma = BodyChroma(cells, sheetPx[0], W, H);
            if (bodyChroma > 0.35f)
                for (int i = 0; i < W * H; i++)
                {
                    var c = cells[i];
                    if (keep[i] || !c.body || c.wheel || c.paneN == 0 || c.paneN < c.bodyN || px[i].r > 127) continue;
                    bool grey = true;
                    foreach (var sp in sheetPx)
                    {
                        if (sp == null) continue;
                        Chroma(sp[i], out float ch, out float lum);
                        if (ch > 0.2f || lum > 0.35f) { grey = false; break; }
                    }
                    if (!grey) continue;
                    px[i] = new Color32(255, 0, 0, 0);
                    sideN++;
                }
            windowNote = $"; window floor +{floorN} texels, grey panes +{sideN} (body chroma {bodyChroma:0.00})";
            Dilate(px, W, H, 3, keep);
            if (orm != null) return $"FALLBACK from the HD set's ORM ({ormFrom}; {sheets.Count} liveries; lamps {(lpx != null)}{windowNote})";
            return $"FALLBACK (dark car {darkCar}: door band {doorDark}/{doorN} dark; belt {BeltShare:0.00} of {yHi - yLo:0.00} m; {sheets.Count} liveries; lamps {(lpx != null)}{ormNote}{windowNote})";
        }

        /// <summary>The shell's HD ORM (first livery with one), box-filtered to the sheet's size, or null.</summary>
        static Color[] HDOrm(CarModelDef def, int W, int H, out string from)
        {
            from = null;
            if (def.skinMaterials == null) return null;
            foreach (var m in def.skinMaterials)
            {
                var main = m != null && m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
                if (main == null) continue;
                string name = def.key + "__" + Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(main)) + "_hd_orm.png";
                foreach (var dir in new[] { CarHD.EditorSrcRoot, HDStage })
                {
                    string p = Path.Combine(dir, name);
                    var t = ReadPng(p);
                    if (t == null) continue;
                    if (t.width % W != 0 || t.height % H != 0 || t.width / W != t.height / H) { Object.DestroyImmediate(t); continue; }
                    int f = t.width / W;
                    var src = t.GetPixels();
                    var o = new Color[W * H];
                    for (int y = 0; y < H; y++)
                        for (int x = 0; x < W; x++)
                        {
                            Color acc = default;
                            for (int j = 0; j < f; j++) for (int i = 0; i < f; i++) acc += src[(y * f + j) * t.width + x * f + i];
                            o[y * W + x] = acc / (f * f);
                        }
                    Object.DestroyImmediate(t);
                    from = p;
                    return o;
                }
            }
            return null;
        }

        static string HDStage
        {
            get
            {
                string e = System.Environment.GetEnvironmentVariable("PSX_CAR_HD_SRC");
                return string.IsNullOrEmpty(e) ? DefaultStage : e;
            }
        }

        static void Draw(Mesh mesh, Cell[] cells, int W, int H, bool wheel, Bounds bb)
        {
            var v = mesh.vertices;
            var uv = mesh.uv;
            if (uv == null || uv.Length != v.Length) return;
            float yLo = bb.min.y, yHi = bb.max.y;
            float belt = yLo + BeltShare * (yHi - yLo);
            for (int sm = 0; sm < mesh.subMeshCount; sm++)
            {
                var tri = mesh.GetTriangles(sm);
                for (int t = 0; t + 2 < tri.Length; t += 3)
                {
                    int a = tri[t], b = tri[t + 1], c = tri[t + 2];
                    Vector3 n = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
                    if (n.sqrMagnitude < 1e-12f) continue;
                    n.Normalize();
                    float hgt = (v[a].y + v[b].y + v[c].y) / 3f;
                    bool pane = !wheel && hgt >= belt && Mathf.Abs(n.y) < FlatUp;
                    // (the window floor's own, wider test: a windscreen's base below the belt, a raked screen's top)
                    bool lowPane = !wheel && hgt >= yLo + FloorBelt * (yHi - yLo) && Mathf.Abs(n.y) < FloorFlat;
                    // the door skin: below the belt, facing out sideways, on the body's outer side
                    float cx = (v[a].x + v[b].x + v[c].x) / 3f - bb.center.x;
                    bool door = !wheel && hgt < belt && hgt > yLo + 0.30f * (yHi - yLo) && Mathf.Abs(n.x) > 0.7f
                                && Mathf.Abs(cx) > 0.7f * bb.extents.x && Mathf.Sign(n.x) == Mathf.Sign(cx);
                    Vector2 p0 = new Vector2(uv[a].x * W, uv[a].y * H), p1 = new Vector2(uv[b].x * W, uv[b].y * H), p2 = new Vector2(uv[c].x * W, uv[c].y * H);
                    int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(p0.x, Mathf.Min(p1.x, p2.x)))), x1 = Mathf.Min(W - 1, Mathf.CeilToInt(Mathf.Max(p0.x, Mathf.Max(p1.x, p2.x))));
                    int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(p0.y, Mathf.Min(p1.y, p2.y)))), y1 = Mathf.Min(H - 1, Mathf.CeilToInt(Mathf.Max(p0.y, Mathf.Max(p1.y, p2.y))));
                    float area = (p1.x - p0.x) * (p2.y - p0.y) - (p2.x - p0.x) * (p1.y - p0.y);
                    if (Mathf.Abs(area) < 1e-6f)
                    {
                        // a sliver: mark the texels its corners land in
                        foreach (var p in new[] { p0, p1, p2 }) Mark(cells, W, H, Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y), wheel, pane, door, lowPane);
                        continue;
                    }
                    for (int y = y0; y <= y1; y++)
                        for (int x = x0; x <= x1; x++)
                        {
                            // the texel's square overlaps the triangle: test its centre with a half-texel margin
                            var q = new Vector2(x + 0.5f, y + 0.5f);
                            float w0 = Edge(p1, p2, q) / area, w1 = Edge(p2, p0, q) / area, w2 = Edge(p0, p1, q) / area;
                            const float m = -0.02f;
                            if (w0 >= m && w1 >= m && w2 >= m) Mark(cells, W, H, x, y, wheel, pane, door, lowPane);
                        }
                    foreach (var p in new[] { p0, p1, p2 }) Mark(cells, W, H, Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y), wheel, pane, door, lowPane);
                }
            }
        }

        static float Edge(Vector2 a, Vector2 b, Vector2 p) => (b.x - a.x) * (p.y - a.y) - (p.x - a.x) * (b.y - a.y);

        static void Mark(Cell[] cells, int W, int H, int x, int y, bool wheel, bool pane, bool door, bool lowPane = false)
        {
            if (x < 0 || y < 0 || x >= W || y >= H) return;
            ref var c = ref cells[y * W + x];
            if (wheel) c.wheel = true; else { c.body = true; c.bodyN++; if (pane) c.paneN++; if (lowPane) c.lowPaneN++; }
            c.door |= door;
        }

        /// <summary>Spread classified texels into the unclassed ones round them (filtering at UV seams).</summary>
        static void Dilate(Color32[] px, int W, int H, int steps, bool[] keep)
        {
            for (int s = 0; s < steps; s++)
            {
                var src = (Color32[])px.Clone();
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        int i = y * W + x;
                        var c = src[i];
                        if (c.r + c.g + c.b + c.a > 0 || keep[i]) continue;
                        for (int k = 0; k < 4; k++)
                        {
                            int xx = x + (k == 0 ? 1 : k == 1 ? -1 : 0), yy = y + (k == 2 ? 1 : k == 3 ? -1 : 0);
                            if (xx < 0 || yy < 0 || xx >= W || yy >= H) continue;
                            var n = src[yy * W + xx];
                            if (n.r + n.g + n.b + n.a > 0) { px[i] = n; break; }
                        }
                    }
            }
        }
    }
}
