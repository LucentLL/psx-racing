using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE OWNER'S MOUNTAIN BUILDING KIT IN THE TOWNS (bldgmtn, 2026-12-21 evening; Codex's delivery of that day, made for these
    /// footprints: Carolina_Fidelity_R3.zip, Models/Mountain). Part of TOWN 3 (PSX_STAGETOWN3); PSX_TOWNKIT=0 leaves the kit out.
    /// tools/mtn-kit.ps1 stages it (StoreGen/MtnKit geometry, Assets/StoreAssets/Gen/MtnKit textures, StoreGen/MtnKitHD the HD sets):
    /// the art is his and is never committed, so a checkout or a build without it makes TOWN 3's generated buildings.
    ///
    ///   * SHOPFRONTS: gable (6 m), log (8 m, one storey), balcony (8 m), brick with a cornice (10 m) stand on the street fronts of the
    ///     village, the inlet and Bat Cave, butted along each front and stretched by at most 12 % (18 % for a lone one) to fill it.
    ///     Behind them the generator builds the shop's own mass at the same storeys (3.4 m), roof line and wall. The kit has four
    ///     fronts and four signs: colours, displays and signs change from shop to shop (the sign sheet the town already has).
    ///   * CABINS: log, board, A-frame and ranch replace the lake's, the gorge's and Bat Cave's houses up to 230 m2, on their map
    ///     footprint's place and heading; a stone foundation runs down to the ground on a slope, timber steps up to a raised porch.
    ///   * THE INN and THE CHURCHES on their footprints.
    ///   * WINDOWS AND DOORS: the kit's six real sashes and four doors in every opening the generator still makes; the shopfronts it
    ///     still makes are built from the kit's displays, bulkheads and transoms.
    ///
    /// NO POP: a building's detail is picked once by how far it stands from the road (the player never leaves it): the full model to
    /// 60 m, the medium to 170 m, the light one past that. Everything is merged by 400 m chunk like the rest of the town.
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        const string MkGen = "Assets/StoreAssets/Gen/MtnKit/";
        static string MkStage => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "StoreGen", "MtnKit");
        /// <summary>Where tools/mtn-kit.ps1 puts the kit's (and the town's own) HD sets: TextureHDTool.Import reads it.</summary>
        public static string MtnKitHdStage => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "StoreGen", "MtnKitHD");

        class MkPrim { public string mat; public Vector3[] p, n; public Vector2[] uv; public int[] idx; }
        class MkModel
        {
            public string name;
            public readonly Dictionary<string, List<MkPrim>> sec = new Dictionary<string, List<MkPrim>>();
            public readonly List<Bounds> boxes = new List<Bounds>();
            public Bounds b;
            public List<MkPrim> S(string s) => sec.TryGetValue(s, out var l) ? l : null;
        }
        [Serializable] class MkMatRec { public string name, tex, alpha; public float[] tint; public bool two, plain; }
        [Serializable] class MkMatFile { public MkMatRec[] mats; }

        static Dictionary<string, MkModel> mkModels;
        static Dictionary<string, MkMatRec> mkMats;
        static bool mkTried;
        static int mkFronts, mkBays, mkCabins, mkInns, mkChurches, mkSkirts, mkStepRuns, mkSashes, mkGenFronts, mkCut; static long mkTris;
        static readonly Dictionary<string, int> mkUse = new Dictionary<string, int>();

        static readonly string[] MkNames = { "batcave_church", "lure_inn", "mtn_cabin_kit_aframe", "mtn_cabin_kit_board", "mtn_cabin_kit_logs", "mtn_cabin_kit_ranch",
                                             "mtn_shopfront_kit_balcony_8", "mtn_shopfront_kit_cornice_10", "mtn_shopfront_kit_gable_6", "mtn_shopfront_kit_log_8" };
        /// <summary>The two-storey frame farmhouse with its porch round two sides (delivery R4); the town does without it when it is not staged.</summary>
        const string MkFarm = "mtn_cabin_kit_farmhouse";

        /// <summary>The kit is staged and wanted: TOWN 3 on, the PC's scene pass (PSX_PC_CONTENT=1, as the mesh trees) or PSX_TOWNKIT=1, and
        /// not PSX_TOWNKIT=0. The phone's scenes keep the generated buildings.</summary>
        internal static bool MtnKitOn
        {
            get
            {
                string e = Environment.GetEnvironmentVariable("PSX_TOWNKIT");
                return Town3On && e != "0" && (e == "1" || PCContent) && MkLoad();
            }
        }

        static bool MkLoad()
        {
            if (mkTried) return mkModels != null;
            mkTried = true;
            string geo = Path.Combine(MkStage, "geo"), mats = Path.Combine(MkStage, "mats.json");
            foreach (var n in MkNames) if (!File.Exists(Path.Combine(geo, n + ".mkb"))) { Log($"TOWN 3: the owner's building kit is not staged (no {n}; tools/mtn-kit.ps1) - generated buildings"); return false; }
            if (!File.Exists(mats) || !File.Exists(MkGen + "mk_lap.png")) { Log("TOWN 3: the building kit's textures are not staged (tools/mtn-kit.ps1) - generated buildings"); return false; }
            var recs = JsonUtility.FromJson<MkMatFile>(File.ReadAllText(mats));
            mkMats = new Dictionary<string, MkMatRec>(); foreach (var r in recs.mats) mkMats[r.name] = r;
            var all = new Dictionary<string, MkModel>();
            foreach (var n in MkNames) all[n] = MkRead(Path.Combine(geo, n + ".mkb"), n);
            if (File.Exists(Path.Combine(geo, MkFarm + ".mkb"))) all[MkFarm] = MkRead(Path.Combine(geo, MkFarm + ".mkb"), MkFarm);
            mkModels = all;
            Log($"TOWN 3: the owner's building kit is in ({all.Count} models, {mkMats.Count} materials).");
            MkLowModels();
            return true;
        }

        /// <summary>
        /// (12-23) THE KIT'S COLLIDER BOXES ARE ITS WALLS: a car drove through the board walk before a shop, its bays, the porch posts and the
        /// rails up to the wall. Those pieces of the model get boxes of their own, found by their shape.
        /// </summary>
        static void MkMoreSolids(MkModel m)
        {
            if (!m.sec.TryGetValue("LOD0", out var L) || m.boxes.Count == 0) return;
            var piece = new List<(string mat, Bounds b)>();
            foreach (var pr in L)
            {
                if (pr.mat == "COLLISION" || pr.mat == "GlassCover" || pr.mat == "Tin" || pr.mat.StartsWith("EMIT")) continue;
                var par = new int[pr.p.Length]; for (int i = 0; i < par.Length; i++) par[i] = i; int Fd(int i) { while (par[i] != i) i = par[i] = par[par[i]]; return i; }
                var by = new Dictionary<(int, int, int), int>();
                for (int i = 0; i < pr.p.Length; i++) { var k = (Mathf.RoundToInt(pr.p[i].x * 200f), Mathf.RoundToInt(pr.p[i].y * 200f), Mathf.RoundToInt(pr.p[i].z * 200f)); if (by.TryGetValue(k, out int o)) par[Fd(i)] = Fd(o); else by[k] = i; }
                for (int i = 0; i + 2 < pr.idx.Length; i += 3) { par[Fd(pr.idx[i])] = Fd(pr.idx[i + 1]); par[Fd(pr.idx[i + 1])] = Fd(pr.idx[i + 2]); }
                var box = new Dictionary<int, Bounds>(); for (int i = 0; i < pr.p.Length; i++) { int r = Fd(i); if (box.TryGetValue(r, out var b)) { b.Encapsulate(pr.p[i]); box[r] = b; } else box[r] = new Bounds(pr.p[i], Vector3.zero); }
                foreach (var b in box.Values) piece.Add((pr.mat, b));
            }
            void Add(Vector3 lo, Vector3 hi)
            {
                foreach (var b in m.boxes) if (lo.x > b.min.x - 0.07f && hi.x < b.max.x + 0.07f && lo.z > b.min.z - 0.07f && hi.z < b.max.z + 0.07f && hi.y < b.max.y + 0.07f) return;
                m.boxes.Add(new Bounds((lo + hi) * 0.5f, hi - lo));
            }
            // the floor a porch or a board walk stands on
            float F = 0f;
            foreach (var (mat, b) in piece)
                if ((mat == "Deck" || mat == "Stone" || mat == "Cast") && b.size.x > 1.2f && b.size.z > 1.2f && b.max.y < 0.75f && b.max.y > -0.15f) { F = Mathf.Max(F, b.max.y); Add(new Vector3(b.min.x, -0.8f, b.min.z), b.max); }
            foreach (var (mat, b) in piece)
            {
                Vector3 s = b.size; bool foot = b.min.y < F + 0.15f && b.max.y > F + 0.4f;
                if (foot && s.x < 0.55f && s.z < 0.55f && s.x > 0.07f && s.z > 0.07f && s.y > 0.6f) Add(new Vector3(b.min.x, F, b.min.z), new Vector3(b.max.x, F + 2f, b.max.z));                                   // a post
                else if (foot && s.x > 1f && s.z < 0.2f && s.y < 1.1f && b.min.z > 0f) Add(new Vector3(b.min.x, F, b.min.z - 0.3f), new Vector3(b.max.x, F + 2.4f, b.max.z));                                  // a shop's bay
                else if (s.y < 0.16f && b.min.y > F + 0.7f && b.min.y < F + 1.15f && (s.x > 0.5f && s.z < 0.2f || s.z > 0.5f && s.x < 0.2f)) Add(new Vector3(b.min.x, F, b.min.z), b.max);                       // a hand rail
            }
        }

        static MkModel MkRead(string file, string name)
        {
            var m = new MkModel { name = name };
            var b = File.ReadAllBytes(file); int at = 0;
            int I32() { int v = BitConverter.ToInt32(b, at); at += 4; return v; }
            string Str() { int n = I32(); var s = System.Text.Encoding.UTF8.GetString(b, at, n); at += n; return s; }
            float[] Fl(int n) { var f = new float[n]; Buffer.BlockCopy(b, at, f, 0, n * 4); at += n * 4; return f; }
            if (I32() != 0x31424b4d) throw new Exception("not a kit file: " + file);
            int parts = I32(); bool any = false;
            for (int s = 0; s < parts; s++)
            {
                string sec = Str(); int np = I32(); var l = new List<MkPrim>();
                for (int k = 0; k < np; k++)
                {
                    string mat = Str(); int nv = I32(), ni = I32();
                    var P = Fl(nv * 3); var N = Fl(nv * 3); var U = Fl(nv * 2); var idx = new int[ni]; Buffer.BlockCopy(b, at, idx, 0, ni * 4); at += ni * 4;
                    var pr = new MkPrim { mat = mat, p = new Vector3[nv], n = new Vector3[nv], uv = new Vector2[nv], idx = idx };
                    for (int i = 0; i < nv; i++) { pr.p[i] = new Vector3(P[i * 3], P[i * 3 + 1], P[i * 3 + 2]); pr.n[i] = new Vector3(N[i * 3], N[i * 3 + 1], N[i * 3 + 2]); pr.uv[i] = new Vector2(U[i * 2], U[i * 2 + 1]); }
                    l.Add(pr);
                    if (sec == "LOD0") foreach (var q in pr.p) { if (!any) { m.b = new Bounds(q, Vector3.zero); any = true; } else m.b.Encapsulate(q); }
                    if (sec == "COL")
                        for (int t = 0; t + 35 < ni; t += 36)
                        {
                            var bb = new Bounds(pr.p[idx[t]], Vector3.zero); for (int i = 1; i < 36; i++) bb.Encapsulate(pr.p[idx[t + i]]);
                            m.boxes.Add(bb);
                        }
                }
                m.sec[sec] = l;
            }
            MkMoreSolids(m);
            if (name.StartsWith("mtn_shopfront")) MkSplitFront(m);
            // (the farmhouse's own four steps end 0.7 m under its porch: on a slope they hung in the air - the builder's own go down to the ground)
            if (name == MkFarm)
                foreach (var l in m.sec.Values)
                    for (int k = 0; k < l.Count; k++)
                    {
                        if (l[k].mat == "COLLISION") continue;
                        var pr = l[k]; var keep = new List<int>();
                        for (int t = 0; t + 2 < pr.idx.Length; t += 3)
                        {
                            Vector3 a = pr.p[pr.idx[t]], c = pr.p[pr.idx[t + 1]], d = pr.p[pr.idx[t + 2]];
                            if (Mathf.Max(a.z, Mathf.Max(c.z, d.z)) > 8.42f && Mathf.Min(a.z, Mathf.Min(c.z, d.z)) > 8.2f && Mathf.Max(a.y, Mathf.Max(c.y, d.y)) < 1.9f) continue;
                            keep.Add(pr.idx[t]); keep.Add(pr.idx[t + 1]); keep.Add(pr.idx[t + 2]);
                        }
                        if (keep.Count < pr.idx.Length) l[k] = MkPick(pr, keep, pr.mat);
                    }
            return m;
        }

        /// <summary>A shopfront's parts told apart: its awning ("Awning", with a colour of its own: it shares the roof's material), and what
        /// it shows at the back - its rear wall, rear rakes and rear gable, 1.5 m behind the front, where the building's own walls and roof go
        /// on - left out (a white rake across the middle of a roof, the picture run's fault 9).</summary>
        static void MkSplitFront(MkModel m)
        {
            foreach (var l in m.sec.Values)
            {
                var o = new List<MkPrim>();
                foreach (var pr in l)
                {
                    if (pr.mat == "COLLISION") { o.Add(pr); continue; }
                    bool roof = pr.mat == "GreenRoof" || pr.mat == "RedRoof";
                    var keep = new List<int>(); var awn = new List<int>();
                    for (int t = 0; t + 2 < pr.idx.Length; t += 3)
                    {
                        float a = pr.p[pr.idx[t]].z, b = pr.p[pr.idx[t + 1]].z, c = pr.p[pr.idx[t + 2]].z;
                        if (Mathf.Max(a, Mathf.Max(b, c)) < -1.49f) continue;
                        var to = roof && Mathf.Max(a, Mathf.Max(b, c)) > 0.40f ? awn : keep;
                        to.Add(pr.idx[t]); to.Add(pr.idx[t + 1]); to.Add(pr.idx[t + 2]);
                    }
                    if (keep.Count > 0) o.Add(MkPick(pr, keep, pr.mat));
                    if (awn.Count > 0) o.Add(MkPick(pr, awn, "Awning"));
                }
                l.Clear(); l.AddRange(o);
            }
        }

        /// <summary>Some of a part's triangles as a part of their own, with only the corners they use.</summary>
        static MkPrim MkPick(MkPrim pr, List<int> idx, string mat)
        {
            var map = new Dictionary<int, int>(); var p = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var ix = new int[idx.Count];
            for (int i = 0; i < idx.Count; i++)
            {
                if (!map.TryGetValue(idx[i], out int k)) { map[idx[i]] = k = p.Count; p.Add(pr.p[idx[i]]); n.Add(pr.n[idx[i]]); uv.Add(pr.uv[idx[i]]); }
                ix[i] = k;
            }
            return new MkPrim { mat = mat, p = p.ToArray(), n = n.ToArray(), uv = uv.ToArray(), idx = ix };
        }

        // ------------------------------------------------------------ materials
        /// <summary>Paint and roof colours the kit's own pieces change into, building by building (sRGB, over its pale art).</summary>
        static readonly Dictionary<string, Color> MkTint = new Dictionary<string, Color>
        {
            { "white", new Color(1f, 1f, 0.97f) }, { "sage", new Color(0.72f, 0.79f, 0.68f) }, { "blue", new Color(0.66f, 0.75f, 0.83f) }, { "cream", new Color(0.99f, 0.93f, 0.80f) },
            { "barn", new Color(0.62f, 0.25f, 0.20f) }, { "grey", new Color(0.74f, 0.75f, 0.75f) }, { "green", new Color(0.44f, 0.54f, 0.44f) }, { "yellow", new Color(1f, 0.87f, 0.61f) },
            { "rgreen", new Color(0.26f, 0.50f, 0.40f) }, { "rred", new Color(0.70f, 0.32f, 0.24f) }, { "rgrey", new Color(0.72f, 0.74f, 0.75f) }, { "rbrown", new Color(0.44f, 0.34f, 0.27f) },
            { "slate", new Color(0.77f, 0.77f, 0.79f) }, { "sbrown", new Color(0.74f, 0.64f, 0.56f) }, { "dark", new Color(0.68f, 0.58f, 0.50f) }, { "silver", new Color(0.80f, 0.80f, 0.79f) },
            { "navy", new Color(0.14f, 0.21f, 0.34f) }, { "forest", new Color(0.16f, 0.31f, 0.21f) }, { "plum", new Color(0.38f, 0.17f, 0.21f) }, { "umber", new Color(0.80f, 0.74f, 0.72f) }, { "brown", new Color(0.46f, 0.33f, 0.23f) },
        };

        /// <summary>A night mask holds numbers, not colours: linear, uncompressed, unfiltered (staged without its .meta it came in as a picture).</summary>
        static void MkMaskImport(string path)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null || (!ti.sRGBTexture && ti.textureCompression == TextureImporterCompression.Uncompressed && ti.filterMode == FilterMode.Point)) return;
            ti.sRGBTexture = false; ti.textureCompression = TextureImporterCompression.Uncompressed; ti.filterMode = FilterMode.Point; ti.SaveAndReimport();
        }

        /// <summary>
        /// A kit material by its key: "mk:Name", "mk:Name@tint" (a colour above), UVs as the kit has them (metres
        /// over the map's own repeat); "mkw:Name.." the same for the generator's walls (their UVs run in 4 m tiles), "mkr:" for its roofs
        /// (2.5 m, 3 m for slate), "mkm:" for its boards and stone in plain metres.
        /// </summary>
        static Material MkMaterial(string key)
        {
            int c = key.IndexOf(':'); string pre = key.Substring(0, c), spec = key.Substring(c + 1), tint = null;
            int a = spec.IndexOf('@'); if (a >= 0) { tint = spec.Substring(a + 1); spec = spec.Substring(0, a); }
            if (spec[0] == '=') return MakeMat(MeshPrefix + "Town3K_all_" + spec.Substring(1), MkGen + spec.Substring(1) + ".png", tint: Color.white, twoSided: false);   // (its colour in the vertices, MkOneColour)
            if (!mkMats.TryGetValue(spec, out var r)) { Log("WARN: the kit has no material " + spec); return TownMat2("trim_white"); }
            Color col = MkColour(r, tint);
            var m = MakeMat(MeshPrefix + "Town3K_" + pre + "_" + spec + (tint != null ? "_" + tint : ""), MkGen + r.tex + ".png",
                            cutoff: r.alpha == "MASK" ? 0.5f : 0f, tint: col, twoSided: r.two);
            float rep = MkRep(r.tex);
            float s = pre == "mkw" ? 4f / rep : pre == "mkr" ? (r.tex == "mk_slate" || r.tex == "mk_pantile" ? 3f : 2.5f) / rep : pre == "mkm" ? 1f / rep : 1f;
            m.mainTextureScale = new Vector2(s, s);
            // after dark: a window behind its bars as the game lights every home's (its share by the hour), a shop's display lit in its own colours
            if (m.HasProperty("_NightWin"))
            {
                bool win = r.tex == "mk_sash", face = r.tex.StartsWith("mk_stock") || r.tex == "mk_display" || r.tex == "mk_lampglass";
                if (win || face) MkMaskImport(MkGen + (win ? "mk_sash_night.png" : "mk_face_night.png"));
                var mask = win ? AssetDatabase.LoadAssetAtPath<Texture2D>(MkGen + "mk_sash_night.png") : face ? AssetDatabase.LoadAssetAtPath<Texture2D>(MkGen + "mk_face_night.png") : null;
                m.SetTexture("_NightMask", mask); m.SetFloat("_NightWin", mask != null ? 1f : 0f);
                // (2: its own colours and nothing over them - PSX/Lit)
                if (m.HasProperty("_NightFace")) m.SetFloat("_NightFace", face && mask != null ? r.tex.StartsWith("mk_stock") || r.tex == "mk_display" ? 2f + TnDayShare : 2f : 0f);
                // a shop's own lights by day: its display stood in the recess's shade alone, near black at noon
                if (m.HasProperty("_Emission")) m.SetFloat("_Emission", r.tex.StartsWith("mk_stock") || r.tex == "mk_display" ? 0.22f : 0f);
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>A kit material's colour as a material takes it (the kit's factors are linear, a material colour is not).</summary>
        static Color MkColour(MkMatRec r, string tint)
        {
            if (tint != null && MkTint.TryGetValue(tint, out var tc)) return tc;
            Color col = new Color(r.tint[0], r.tint[1], r.tint[2], 1f).gamma; col.a = 1f; return col;
        }

        // ------------------------------------------------------------ one mesh a block, few materials
        static int mkOneFrom, mkOneTo;
        /// <summary>
        /// (12-23) ONE MATERIAL A TEXTURE. Eight colours of one clapboard were eight draws a block: the parts of a block that wear the same picture
        /// become one, and each corner carries its colour (seven bits a channel of the root of the linear colour, from 2 up in UV2.y, where a pane
        /// carries its number and a lawn its edge: both stay under 1; PSX/Lit reads it with _NightVtx 2, so only with the towns' night light).
        /// The very last step on a buffer: what cuts faces does not know of it.
        /// </summary>
        static void MkOneColour(TownBuf b)
        {
            if (!TnOn || mkMats == null || Environment.GetEnvironmentVariable("PSX_TOWNONE") == "0") return;
            mkOneFrom += b.sub.Count; var by = new Dictionary<string, List<string>>();
            foreach (var key in b.sub.Keys)
            {
                if (!key.StartsWith("b2:mk:")) continue; string spec = key.Substring(6); int a = spec.IndexOf('@'); if (a >= 0) spec = spec.Substring(0, a);
                if (!mkMats.TryGetValue(spec, out var r) || r.two || r.alpha != "OPAQUE" || r.tex == "mk_sash" || r.tex == "mk_lampglass" || TnShopTex(r.tex)) continue;
                if (!by.TryGetValue(r.tex, out var l)) by[r.tex] = l = new List<string>(); l.Add(key);
            }
            foreach (var kv in by)
            {
                if (kv.Value.Count < 2 && kv.Key != "mk_trim" && kv.Key != "mk_paint" && kv.Key != "mk_lap" && kv.Key != "mk_metal" && kv.Key != "mk_stucco" && kv.Key != "mk_logs") continue;
                b.cov ??= new List<Vector2>(); while (b.cov.Count < b.v.Count) b.cov.Add(Vector2.zero); var one = b.Sub("b2:mk:=" + kv.Key);
                foreach (var key in kv.Value)
                {
                    string spec = key.Substring(6), tint = null; int a = spec.IndexOf('@'); if (a >= 0) { tint = spec.Substring(a + 1); spec = spec.Substring(0, a); }
                    Color c = MkColour(mkMats[spec], tint).linear; int Q(float x) => Mathf.Clamp(Mathf.RoundToInt(Mathf.Sqrt(Mathf.Clamp01(x)) * 127f), 0, 127);
                    float pack = 2.5f + Q(c.r) * 16384f + Q(c.g) * 128f + Q(c.b); var l = b.sub[key]; foreach (int i in l) b.cov[i] = new Vector2(b.cov[i].x, pack); one.AddRange(l); b.sub.Remove(key);
                }
            }
            mkOneTo += b.sub.Count;
        }

        /// <summary>
        /// THE COST OF A TOWN IS ITS MATERIALS (a set-pass each, 2026-12-21: 130 of them, 880 draws). The generator's own paints, boards, brick
        /// and roofs become the kit's when the kit is there: its key -> the kit's material and how many metres one UV unit runs.
        /// </summary>
        static readonly Dictionary<string, (string spec, float m)> MkAlias = new Dictionary<string, (string, float)>
        {
            { "trim", ("Pearl", 1f) }, { "trim_white", ("Pearl", 1f) }, { "trim_cream", ("Pearl", 1f) }, { "trim_green", ("Teal@forest", 1f) }, { "trim_brown", ("Pearl@brown", 1f) }, { "t3skirt", ("Wood", 1f) },
            { "downspout", ("Tin", 1f) }, { "galv", ("Tin", 1f) }, { "awnarm", ("Charcoal", 1f) }, { "black", ("Charcoal", 1f) }, { "darkwood", ("Wood", 1f) }, { "planks", ("Deck", 2f) },
            { "metalgreen", ("GreenRoof@rgreen", 2.5f) }, { "metalred", ("GreenRoof@rred", 2.5f) }, { "metalgrey", ("GreenRoof@rgrey", 2.5f) }, { "shingle", ("Shingle", 3f) },
            { "siding", ("Clapboard@white", 4f) }, { "w_siding_white", ("Clapboard@white", 4f) }, { "w_siding_cream", ("Clapboard@cream", 4f) }, { "w_siding_sage", ("Clapboard@sage", 4f) },
            { "w_siding_yellow", ("Clapboard@yellow", 4f) }, { "w_siding_grey", ("Clapboard@grey", 4f) }, { "w_board_red", ("Clapboard@barn", 4f) }, { "w_logs", ("Logs", 4f) },
            { "stucco", ("Whitewash@cream", 4f) }, { "w_stucco_white", ("Whitewash@cream", 4f) }, { "w_stucco_tan", ("Whitewash@cream", 4f) },
            { "w_brick", ("Brick", 4f) }, { "t3brick", ("Brick", 4f) }, { "t3chimney", ("Brick", 1f) }, { "brick", ("Brick", 1f) },
        };
        /// <summary>The kit's own colours that nobody tells apart from the road, made one.</summary>
        static readonly Dictionary<string, string> MkSame = new Dictionary<string, string>
        {
            { "Paint", "Pearl" }, { "GreySeal", "Charcoal" }, { "Graphite", "Charcoal" }, { "Return", "Charcoal" }, { "Sage", "Teal@forest" }, { "Clapboard@green", "Clapboard@sage" },
            { "Pine@barn", "Pine" }, { "Pine@dark", "Pine" }, { "Pine@green", "Pine" }, { "Pine@silver", "Pine" }, { "Shingle@sbrown", "Shingle" }, { "Shingle@slate", "Shingle" }, { "Logs@silver", "Logs@dark" },
        };

        static float MkRep(string tex) => tex == "mk_stucco" ? 4f : tex == "mk_metal" ? 2.5f : tex == "mk_pantile" ? 2.75f : tex == "mk_trim" || tex == "mk_paint" || tex == "mk_cast" ? 1f : tex == "mk_wood" ? 1.25f : 2f;

        /// <summary>A key's one material in a merged block, and what its UVs are multiplied by for it.</summary>
        static string MkCanon(string key, out float scale)
        {
            scale = 1f; string k = key.StartsWith("b2:") ? key.Substring(3) : key, spec; float metres;
            if (MkAlias.TryGetValue(k, out var al)) { spec = al.spec; metres = al.m; }
            else if (k.StartsWith("mk") && k.IndexOf(':') > 0)
            {
                string pre = k.Substring(0, k.IndexOf(':')); spec = k.Substring(k.IndexOf(':') + 1);
                metres = pre == "mkw" ? 4f : pre == "mkr" ? (spec.StartsWith("Shingle") || spec.StartsWith("Clay") ? 3f : 2.5f) : pre == "mkm" ? 1f : 0f;
            }
            else return key;
            if (metres > 0f) { string nm = spec.IndexOf('@') >= 0 ? spec.Substring(0, spec.IndexOf('@')) : spec; if (!mkMats.TryGetValue(nm, out var r)) return key; scale = metres / MkRep(r.tex); }
            if (MkSame.TryGetValue(spec, out var one)) spec = one;
            return "b2:mk:" + spec;
        }

        /// <summary>Every block's generated walls and kit pieces in one mesh, one part a material (into <paramref name="bufs"/>).</summary>
        static string MkMerge(Dictionary<int, TownBuf> bufs, Dictionary<int, TownBuf> kbufs)
        {
            int before = 0, after = 0; var m0 = new HashSet<string>(); var m1 = new HashSet<string>();
            var chunks = new HashSet<int>(bufs.Keys); chunks.UnionWith(kbufs.Keys);
            foreach (int c in chunks)
            {
                var o = new TownBuf { n = new List<Vector3>() };
                foreach (var src in new[] { bufs.TryGetValue(c, out var g) ? g : null, kbufs.TryGetValue(c, out var kb) ? kb : null })
                {
                    if (src == null) continue;
                    foreach (var kv in src.sub)
                    {
                        if (kv.Value.Count == 0) continue; before++; m0.Add(kv.Key);
                        string key = MkCanon(kv.Key, out float s); m1.Add(key); var t = o.Sub(key); var map = new Dictionary<int, int>();
                        for (int i = 0; i + 2 < kv.Value.Count; i += 3)
                        {
                            Vector3 fn = Vector3.up;
                            if (src.n == null) { Vector3 p = src.v[kv.Value[i]], q = src.v[kv.Value[i + 1]], r = src.v[kv.Value[i + 2]]; fn = Vector3.Cross(q - p, r - p).normalized; }
                            for (int q = 0; q < 3; q++)
                            {
                                int ix = kv.Value[i + q];
                                if (!map.TryGetValue(ix, out int j)) { map[ix] = j = o.v.Count; o.v.Add(src.v[ix]); o.uv.Add(src.uv[ix] * s); o.n.Add(src.n != null ? src.n[ix] : fn); }
                                t.Add(j);
                            }
                        }
                    }
                }
                after += o.sub.Count; bufs[c] = Environment.GetEnvironmentVariable("PSX_TOWNHIDE") == "0" ? o : MkHide(o);
            }
            return $" Merged: {before} parts of {m0.Count} materials are {after} parts of {m1.Count}, one mesh a block ({chunks.Count}); {mkHid} faces nobody can see left out ({mkHideMs} ms).";
        }

        static int mkHid; static long mkHideMs;
        /// <summary>
        /// (12-23) THE FACES NOBODY CAN SEE: a board's back on its wall, a baluster's two ends in its rails, a post's foot in the floor. Half of a
        /// small box, and a town is made of small boxes. A face goes when every place on it (8 cm apart) is covered: another face looks at it from
        /// 12 mm or less; or it stands inside something (it meets the inner side of a face within 10 cm); or it is the back of a thing on a wall or let
        /// into it. (A roof and its soffit in one plane are two sides of a sheet: that is no cover.) Glass,
        /// shop windows, lamps and letters are never tried. What is left keeps only the corners it uses.
        /// </summary>
        static TownBuf MkHide(TownBuf b)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew(); const float Cell = 0.4f, Reach = 0.11f;
            var keys = new List<string>(b.sub.Keys); int nt = 0; foreach (var k in keys) nt += b.sub[k].Count / 3; if (nt == 0) return b;
            var P = new Vector3[nt * 3]; var N = new Vector3[nt]; var wall = new bool[nt]; var sheet = new bool[nt]; var may = new bool[nt]; int at = 0;
            foreach (var k in keys)
            {
                string s = k.StartsWith("b2:mk:") ? k.Substring(6) : ""; int a = s.IndexOf('@'); if (a >= 0) s = s.Substring(0, a); MkMatRec r = null; if (s.Length > 0) mkMats.TryGetValue(s, out r);
                bool isWall = s == "Clapboard" || s == "Logs" || s == "Pine" || s == "Brick" || s == "Whitewash" || s == "Stone" || k.Contains("w_") || k.Contains("stone"), isSheet = r != null ? r.alpha != "OPAQUE" : k.Contains("awn") || k.Contains("sign") || k.Contains("Awning");
                bool ok = !isSheet && !s.StartsWith("EMIT") && !s.StartsWith("Lettering") && !s.StartsWith("Display") && !k.Contains("sign");
                var l = b.sub[k];
                for (int i = 0; i + 2 < l.Count; i += 3, at++) { Vector3 p = P[at * 3] = b.v[l[i]], q = P[at * 3 + 1] = b.v[l[i + 1]], w = P[at * 3 + 2] = b.v[l[i + 2]]; Vector3 x = Vector3.Cross(q - p, w - p); float m = x.magnitude; N[at] = m > 1e-9f ? x / m : Vector3.zero; wall[at] = isWall; sheet[at] = isSheet; may[at] = ok && m > 1e-9f; }
            }
            // every face in the cells it passes within a hand of
            var cells = new Dictionary<(int, int, int), List<int>>(); int C(float x) => Mathf.FloorToInt(x / Cell); float half = Cell * 0.8661f + Reach;
            for (int t = 0; t < nt; t++)
            {
                if (N[t] == Vector3.zero) continue; Vector3 lo = Vector3.Min(P[t * 3], Vector3.Min(P[t * 3 + 1], P[t * 3 + 2])) - Vector3.one * Reach, hi = Vector3.Max(P[t * 3], Vector3.Max(P[t * 3 + 1], P[t * 3 + 2])) + Vector3.one * Reach; float d = Vector3.Dot(N[t], P[t * 3]);
                for (int x = C(lo.x); x <= C(hi.x); x++) for (int y = C(lo.y); y <= C(hi.y); y++) for (int z = C(lo.z); z <= C(hi.z); z++)
                {
                    if (Mathf.Abs(Vector3.Dot(N[t], new Vector3((x + 0.5f) * Cell, (y + 0.5f) * Cell, (z + 0.5f) * Cell)) - d) > half) continue;
                    if (!cells.TryGetValue((x, y, z), out var l)) cells[(x, y, z)] = l = new List<int>(); l.Add(t);
                }
            }
            bool Over(int t, Vector3 s, float tol)
            {
                Vector3 n = N[t]; for (int e = 0; e < 3; e++) { Vector3 p = P[t * 3 + e], q = P[t * 3 + (e + 1) % 3]; Vector3 d = q - p; float L = d.magnitude; if (L < 1e-6f) return false; if (Vector3.Dot(Vector3.Cross(d, s - p), n) < -tol * L) return false; } return true;
            }
            // (a box's two opposite faces, or a sheet's two sides: seen along their normal they stand on the same corners)
            bool Twin(int a, int t) { int same = 0; Vector3 n = N[a]; for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) { Vector3 d = P[a * 3 + i] - P[t * 3 + j]; d -= n * Vector3.Dot(d, n); if (d.sqrMagnitude < 4e-6f) { same++; break; } } return same >= 2; }
            bool Hidden(int a, Vector3 s)
            {
                if (!cells.TryGetValue((C(s.x), C(s.y), C(s.z)), out var l)) return false; Vector3 n = N[a]; float exit = 1f, entry = 1f, back = -1f, front = -1f;
                foreach (int t in l)
                {
                    if (t == a) continue; float dot = Vector3.Dot(n, N[t]); if (dot < 0.985f && dot > -0.985f) continue; float d = Vector3.Dot(P[t * 3] - s, n); if (d < -0.06f || d > 0.10f) continue;
                    if (dot < 0f)
                    {
                        if (!Over(t, s, 0.002f)) continue; bool twin = Twin(a, t);
                        if (twin) continue; if (d > 0.0005f && d <= 0.012f) return true;
                        if (d > 0f) entry = Mathf.Min(entry, d); else if (wall[t] && Mathf.Abs(n.y) < 0.3f) back = Mathf.Max(back, d);
                    }
                    else if (Over(t, s, 0f)) { if (d > 0.001f) { if (!sheet[t]) exit = Mathf.Min(exit, d); } else if (d < -0.001f) front = Mathf.Max(front, d); }
                }
                return exit < 0.9f && exit < entry || back > -0.9f && front < back;
            }
            var gone = new bool[nt]; int hid = 0;
            System.Threading.Tasks.Parallel.For(0, nt, t =>
            {
                if (!may[t]) return; Vector3 p = P[t * 3], q = P[t * 3 + 1], r = P[t * 3 + 2]; float e0 = (q - p).magnitude, e1 = (r - q).magnitude, e2 = (p - r).magnitude, lg = Mathf.Max(e0, Mathf.Max(e1, e2));
                if (e1 >= e0 && e1 >= e2) (p, q, r) = (q, r, p); else if (e2 >= e0 && e2 >= e1) (p, q, r) = (r, p, q);   // (p-q the long side)
                float ht = Vector3.Cross(q - p, r - p).magnitude / lg; if (ht > 1.2f && lg > 1.2f) return;   // (a wall)
                int nu = Mathf.Max(2, Mathf.CeilToInt(lg / 0.08f)), nv = Mathf.Max(2, Mathf.CeilToInt(ht / 0.08f)); float iu = Mathf.Min(0.2f, 0.006f / lg), iv = Mathf.Min(0.2f, 0.004f / ht);
                for (int j = 0; j < nv; j++)
                {
                    float v = Mathf.Lerp(iv, 1f - iv * 3f, j / (float)(nv - 1)); Vector3 a = Vector3.Lerp(p, r, v), c = Vector3.Lerp(q, r, v); int m = Mathf.Max(1, Mathf.CeilToInt(nu * (1f - v)));
                    for (int i = 0; i <= m; i++) if (!Hidden(t, Vector3.Lerp(a, c, Mathf.Lerp(iu, 1f - iu, i / (float)m)))) return;
                }
                gone[t] = true;
            });
            var o = new TownBuf { n = b.n != null ? new List<Vector3>() : null, keyPrefix = b.keyPrefix }; at = 0;
            foreach (var k in keys)
            {
                var l = b.sub[k]; List<int> to = null; var map = new Dictionary<int, int>();
                for (int i = 0; i + 2 < l.Count; i += 3, at++)
                {
                    if (gone[at]) { hid++; continue; } to ??= o.Sub(k);
                    for (int q = 0; q < 3; q++) { int ix = l[i + q]; if (!map.TryGetValue(ix, out int j)) { map[ix] = j = o.v.Count; o.v.Add(b.v[ix]); o.uv.Add(b.uv[ix]); if (b.n != null) o.n.Add(b.n[ix]); } to.Add(j); }
                }
            }
            mkHid += hid; mkHideMs += clock.ElapsedMilliseconds; return o;
        }

        // ------------------------------------------------------------ geometry
        /// <summary>A kit section into a buffer that carries normals; <paramref name="matOf"/> gives a material's key (null = left out).</summary>
        static void MkAdd(TownBuf buf, List<MkPrim> prims, Matrix4x4 M, Func<string, string> matOf, Func<string, Vector2, Vector2> uvOf = null)
        {
            if (prims == null) return;
            var N = M.inverse.transpose;
            foreach (var pr in prims)
            {
                string key = matOf(pr.mat); if (key == null) continue;
                int i0 = buf.v.Count;
                for (int i = 0; i < pr.p.Length; i++)
                {
                    buf.v.Add(M.MultiplyPoint3x4(pr.p[i])); buf.n.Add(N.MultiplyVector(pr.n[i]).normalized);
                    buf.uv.Add(uvOf != null ? uvOf(pr.mat, pr.uv[i]) : pr.uv[i]);
                }
                var t = buf.Sub(key); foreach (int ix in pr.idx) t.Add(i0 + ix);
                mkTris += pr.idx.Length / 3;
            }
        }

        /// <summary>The kit's art in the generator's own walls (set while a stage's buildings are made with the kit).</summary>
        static bool mkWalls;

        /// <summary>Is ring edge i one of the run from..to (a street wall of several collinear edges)?</summary>
        static bool MkInRun(int i, int from, int to, int n) { for (int k = 0; k < n; k++) { int e = (from + k) % n; if (e == i) return true; if (e == to) break; } return false; }
        /// <summary>The way out of the street wall from..to.</summary>
        static Vector3 MkOut(List<Vector3> ring, int from, int to) { Vector3 d = ring[(to + 1) % ring.Count] - ring[from]; d.y = 0f; d.Normalize(); return new Vector3(-d.z, 0, d.x); }
        /// <summary>The footprint for a hipped roof behind the kit's fronts: the street wall moved in by the roof's overhang, so its eave ends
        /// behind their tops and not in front of them.</summary>
        static List<Vector3> MkRoofRing(List<Vector3> ring, int from, int to)
        {
            var o = new List<Vector3>(ring); Vector3 n = MkOut(ring, from, to) * 0.5f; int c = ring.Count;
            for (int k = 0; k <= c; k++) { int e = (from + k) % c; o[e] = ring[e] - n; if (e == to) { int l = (e + 1) % c; o[l] = ring[l] - n; break; } }
            return o;
        }

        static int MkLod(float dist, bool landmark = false) => dist < (landmark ? 90f : 60f) ? 0 : dist < 170f ? 1 : 2;

        /// <summary>The kit's collider boxes, turned into place, into the town's one collider (their sides and tops).</summary>
        static void MkCollide(List<Vector3> cv, List<int> ct, MkModel m, Matrix4x4 M)
        {
            foreach (var b in m.boxes)
            {
                int i = cv.Count; Vector3 lo = b.min, hi = b.max;
                for (int k = 0; k < 8; k++) cv.Add(M.MultiplyPoint3x4(new Vector3((k & 1) != 0 ? hi.x : lo.x, (k & 2) != 0 ? hi.y : lo.y, (k & 4) != 0 ? hi.z : lo.z)));
                int[] f = { 0, 2, 3, 0, 3, 1, 4, 5, 7, 4, 7, 6, 0, 4, 6, 0, 6, 2, 1, 3, 7, 1, 7, 5, 2, 6, 7, 2, 7, 3 };
                foreach (int k in f) ct.Add(i + k);
            }
        }

        // ------------------------------------------------------------ the shopfronts
        class MkFront
        {
            public string model, wall, roof; public float w, eave, rise; public int floors; public bool gable;
        }
        static readonly MkFront MkGable = new MkFront { model = "mtn_shopfront_kit_gable_6", wall = "Clapboard", roof = "GreenRoof", w = 6f, eave = 6.8f, rise = 1.32f, floors = 2, gable = true };
        static readonly MkFront MkLog = new MkFront { model = "mtn_shopfront_kit_log_8", wall = "Logs", roof = "RedRoof", w = 8f, eave = 3.4f, rise = 1.32f, floors = 1, gable = true };
        static readonly MkFront MkBalcony = new MkFront { model = "mtn_shopfront_kit_balcony_8", wall = "Whitewash", roof = null, w = 8f, eave = 6.8f, rise = 0f, floors = 2 };
        static readonly MkFront MkCornice = new MkFront { model = "mtn_shopfront_kit_cornice_10", wall = "Brick", roof = null, w = 10f, eave = 6.8f, rise = 0f, floors = 2 };

        // ---- (mtnroads 12-29) ONE-STOREY FRONTS OUT OF THE TWO-STOREY ONES. The kit has one front for a shop of one storey, the log one: 22 of Main
        // Street's 28 shops wore it. A band of the upper floor is taken out of each of the others and what stood over it set down: the steep lap-board
        // gable, the brick parapet over its awning, the parapet over a porch on posts; and that porch alone, for a shop whose own roof runs along the
        // street behind it. Used in a town beside a laid street only (worldLaid).
        static readonly MkFront MkGable1 = new MkFront { model = "mtn_shopfront_low_gable_6", wall = "Clapboard", roof = "GreenRoof", w = 6f, eave = 4.25f, rise = 1.32f, floors = 1, gable = true };
        static readonly MkFront MkCornice1 = new MkFront { model = "mtn_shopfront_low_cornice_10", wall = "Brick", roof = null, w = 10f, eave = 4.15f, rise = 0f, floors = 1 };
        static readonly MkFront MkBalcony1 = new MkFront { model = "mtn_shopfront_low_balcony_8", wall = "Whitewash", roof = null, w = 8f, eave = 3.4f, rise = 0f, floors = 1 };
        static readonly MkFront MkPorch1 = new MkFront { model = "mtn_shopfront_low_porch_8", wall = "Whitewash", roof = null, w = 8f, eave = 3.4f, rise = 0f, floors = 1 };

        static void MkLowModels()
        {
            MkLow("mtn_shopfront_kit_gable_6", MkGable1.model, 3.95f, 6.50f);
            MkLow("mtn_shopfront_kit_cornice_10", MkCornice1.model, 3.95f, 6.60f);
            MkLow("mtn_shopfront_kit_balcony_8", MkBalcony1.model, 3.17f, 6.57f);
            MkLow("mtn_shopfront_kit_balcony_8", MkPorch1.model, 3.41f, 99f);
        }

        /// <summary>A kit model without what lies between two heights: the part over it comes down by the difference (99: nothing over it stays).</summary>
        static void MkLow(string from, string name, float y0, float y1)
        {
            if (!mkModels.TryGetValue(from, out var src) || mkModels.ContainsKey(name)) return;
            var m = new MkModel { name = name, b = src.b }; float drop = y1 - y0;
            foreach (var kv in src.sec)
            {
                if (kv.Key == "COL") { m.sec[kv.Key] = kv.Value; continue; }
                var l = new List<MkPrim>();
                foreach (var pr in kv.Value)
                {
                    var P = new List<Vector3>(); var N = new List<Vector3>(); var U = new List<Vector2>(); var I = new List<int>();
                    for (int t = 0; t + 2 < pr.idx.Length; t += 3)
                        for (int side = 0; side < 2; side++)
                        {
                            float lim = side == 0 ? y0 : y1; var q = new List<(Vector3 p, Vector3 n, Vector2 u)>();
                            for (int e = 0; e < 3; e++)
                            {
                                int i = pr.idx[t + e], j = pr.idx[t + (e + 1) % 3]; float hi = (pr.p[i].y - lim) * (side == 0 ? -1f : 1f), hj = (pr.p[j].y - lim) * (side == 0 ? -1f : 1f);
                                if (hi >= 0f) q.Add((pr.p[i], pr.n[i], pr.uv[i]));
                                if (hi >= 0f != hj >= 0f) { float f = hi / (hi - hj); q.Add((Vector3.Lerp(pr.p[i], pr.p[j], f), Vector3.Lerp(pr.n[i], pr.n[j], f).normalized, Vector2.Lerp(pr.uv[i], pr.uv[j], f))); }
                            }
                            if (q.Count < 3) continue; int b0 = P.Count;
                            foreach (var c in q) { P.Add(side == 0 ? c.p : c.p - Vector3.up * drop); N.Add(c.n); U.Add(c.u); }
                            for (int k = 1; k + 1 < q.Count; k++) { I.Add(b0); I.Add(b0 + k); I.Add(b0 + k + 1); }
                        }
                    if (I.Count > 0) l.Add(new MkPrim { mat = pr.mat, p = P.ToArray(), n = N.ToArray(), uv = U.ToArray(), idx = I.ToArray() });
                }
                m.sec[kv.Key] = l;
            }
            float Y(float y) => y <= y0 ? y : y >= y1 ? y - drop : y0;
            foreach (var b in src.boxes) { float lo = Y(b.min.y), hi = Y(b.max.y); if (hi - lo < 0.03f) continue; m.boxes.Add(new Bounds(new Vector3(b.center.x, (lo + hi) * 0.5f, b.center.z), new Vector3(b.size.x, hi - lo, b.size.z))); }
            mkModels[name] = m;
        }

        /// <summary>Every shop front of the town so far: where, which shape, which wall and awning.</summary>
        static readonly List<(Vector3 p, string model, string wall, string awn)> mkFrontAt = new List<(Vector3, string, string, string)>();
        static float MkNearest(Vector3 at, Func<(Vector3 p, string model, string wall, string awn), bool> same) { float d = 200f; foreach (var f in mkFrontAt) if (same(f)) d = Mathf.Min(d, Vector3.Distance(Flat3(f.p), Flat3(at))); return d; }

        /// <summary>The fronts of a shop in a laid town: of all shapes that fit its street wall the one that stands farthest from its like, one shape
        /// for one building (a long one may take a parapet and a porch by turns); one roof along the street only over the porch that has none of its own.</summary>
        static List<MkFront> MkTownFit(float L, int h, Vector3 mid, int floors, bool rect, bool deep, bool flat, out float scale)
        {
            var pools = new List<MkFront[]>(); bool lone = L < 11.4f;
            if (!lone)
            {
                // a row under one roof: never two alike side by side
                var row = MkRow(L, h, mid, floors == 1 ? (flat ? new[] { MkCornice1, MkBalcony1 } : new[] { MkLog, MkCornice1, MkGable1, MkBalcony1 }) : flat ? new[] { MkCornice, MkBalcony } : new[] { MkGable, MkBalcony, MkCornice }, out scale);
                if (row != null) return row;
            }
            if (floors == 1)
            {
                if (!flat) { pools.Add(new[] { MkLog }); pools.Add(new[] { MkGable1 }); }
                if (!flat && rect && !deep) { pools.Add(new[] { MkPorch1 }); pools.Add(new[] { MkPorch1 }); }
                pools.Add(new[] { MkCornice1 }); pools.Add(new[] { MkBalcony1 });
            }
            else { if (!flat) pools.Add(new[] { MkGable }); pools.Add(new[] { MkBalcony }); pools.Add(new[] { MkCornice }); }
            List<MkFront> best = null; float bad = float.MaxValue; scale = 1f; int n = 0;
            foreach (var pool in pools)
            {
                n++; var fits = MkFit(L, h, pool, out float sc); if (fits == null) continue; float tot = 0f; foreach (var f in fits) tot += f.w * sc;
                float e = 2.5f * Mathf.Abs(Mathf.Log(sc)) + 1.2f * Mathf.Max(0f, 1f - tot / L) + 0.02f * ((h / 41 + n * 5) % 11), near = 0f; var seen = new HashSet<string>();
                foreach (var f in fits) if (seen.Add(f.model)) near += Mathf.Clamp01(1f - MkNearest(mid, x => x.model == f.model) / 110f); e += 1.6f * near / seen.Count;
                if (e < bad) { bad = e; best = fits; scale = sc; }
            }
            return best;
        }

        /// <summary>The fronts of a long building: shapes by turns, no two alike side by side, as many as fill the wall with the least stretch (14 % at most); of
        /// equal ones the row that begins with the shape standing farthest from its like.</summary>
        static List<MkFront> MkRow(float L, int h, Vector3 mid, MkFront[] shapes, out float scale)
        {
            List<MkFront> best = null; float bad = float.MaxValue, bestS = 1f; var cur = new List<MkFront>();
            void Go(float sum)
            {
                if (cur.Count >= 2)
                {
                    float sc = L / sum, e = Mathf.Abs(Mathf.Log(sc));
                    if (e < 0.131f)
                    {
                        var use = new Dictionary<string, int>(); int most = 0; foreach (var f in cur) { use.TryGetValue(f.model, out int q); use[f.model] = q + 1; most = Mathf.Max(most, q + 1); }
                        float t = 2f * e + 0.12f * (most - Mathf.CeilToInt(cur.Count / (float)shapes.Length)) + 0.10f * Mathf.Clamp01(1f - MkNearest(mid, x => x.model == cur[0].model) / 110f) + 0.002f * (Hash(cur[0].w + h % 97, cur.Count + cur[cur.Count - 1].w) % 17);
                        if (t < bad) { bad = t; best = new List<MkFront>(cur); bestS = sc; }
                    }
                }
                if (cur.Count >= 9) return;
                foreach (var f in shapes)
                {
                    if (cur.Count > 0 && cur[cur.Count - 1].model == f.model || sum + f.w > L * 1.14f) continue;
                    if (cur.Count > 1 && shapes.Length > 2 && cur[cur.Count - 2].model == f.model) continue;      // and not every other one the same
                    cur.Add(f); Go(sum + f.w); cur.RemoveAt(cur.Count - 1);
                }
            }
            Go(0f); scale = bestS; return best;
        }

        static readonly string[] MkTownWall = { "Clapboard@white", "Brick", "Clapboard@sage", "Logs", "Whitewash@cream", "Clapboard@barn", "Clapboard@blue", "Brick@umber", "Clapboard@yellow", "Whitewash", "Logs@dark", "Clapboard@grey", "Clapboard@green", "Logs@silver", "Whitewash@sage" };
        static readonly string[] MkTownAwn = { "rgreen", "rred", "navy", "rgrey", "plum", "rbrown", "forest", "slate" };
        /// <summary>Walls, awning and paint of a laid town's shop: of the kit's walls the one worn farthest away, the same for all fronts of one building.</summary>
        static void MkTownColours(List<MkSlot> slots, Vector3 a, Vector3 dir, int h, string roofT)
        {
            string Kind(string w) { int i = w.IndexOf('@'); return i < 0 ? w : w.Substring(0, i); }
            string wall = null, awn = null; int k0 = 0;
            foreach (var s in slots)
            {
                // a building of one or two fronts has one wall, in a row every shop its own
                Vector3 at = a + dir * (s.s0 + s.w * 0.5f);
                if (wall == null || slots.Count > 2)
                {
                    bool noLog = s.f.floors == 1 && !s.f.gable || slots.Count == 2 && slots[1].f.floors == 1 && !slots[1].f.gable; float bv = float.MinValue; string was = wall;
                    for (int k = 0; k < MkTownWall.Length; k++)
                    {
                        string w = MkTownWall[k]; if (Kind(w) == "Logs" && noLog || was != null && Kind(w) == Kind(was)) continue;
                        float d = MkNearest(at, x => x.wall == w) + 0.6f * Mathf.Min(90f, MkNearest(at, x => Kind(x.wall) == Kind(w))) + (h / 17 + k * 7) % 15 * 2f; if (d > bv) { bv = d; wall = w; }
                    }
                }
                { float bv = float.MinValue; string was = awn; for (int k = 0; k < MkTownAwn.Length; k++) { string w = MkTownAwn[k]; if (w == was) continue; float d = MkNearest(at, x => x.awn == w) + (h / 29 + k * 7) % MkTownAwn.Length * 2.5f; if (d > bv) { bv = d; awn = w; } } }
                int i = wall.IndexOf('@'); s.wallM = Kind(wall); s.wallT = i < 0 ? null : wall.Substring(i + 1); s.awnT = awn; s.roofT = roofT; s.trimT = MkFrontT[(h / 31 + (slots.Count > 2 ? k0 : 0)) % MkFrontT.Length]; k0++;
                mkFrontAt.Add((at, s.f.model, wall, awn));
            }
        }
        /// <summary>A roof's colour from the town file ("shingle", "metalgrey", "metalgreen", "mkr:Shingle@slate" ...) as the kit's sheet roofs have it.</summary>
        static string MkRoofOf(string roof) => roof == "metalgreen" ? "rgreen" : roof == "metalred" ? "rred" : roof == "mkr:Shingle@sbrown" ? "rbrown" : roof == "mkr:Shingle@slate" ? "slate" : "rgrey";

        /// <summary>One front of a building's street wall: which kit front, its share of the wall, its stretch and its colours.</summary>
        class MkSlot
        {
            public MkFront f; public float s0, w; public int h; public string wallT, roofT, trimT, awnT;
            /// <summary>The front in another of the kit's walls than its own (a gable in logs, the cornice front in lap boards or painted render:
            /// ten brick fronts in one street read as one building).</summary>
            public string wallM;
            public string Wall => wallM ?? f.wall;
            /// <summary>The floor it stands on (a long front steps with the street).</summary>
            public float floorY;
        }

        /// <summary>
        /// Fronts for a street wall <paramref name="L"/> long: the row of modules whose widths fill it with the least stretch (12 % at most,
        /// 18 % for a lone one); what a lone front cannot fill is left as plain wall either side of it. Null when none fits (under 5.2 m).
        /// </summary>
        static List<MkFront> MkFit(float L, int h, MkFront[] pool, out float scale)
        {
            scale = 1f;
            if (L < 5.2f) return null;
            List<MkFront> best = null; float bestE = float.MaxValue;
            void Try(List<MkFront> cur, float sum)
            {
                if (cur.Count > 0)
                {
                    float s = L / sum, lim = cur.Count == 1 ? 1.18f : 1.12f, e = Mathf.Abs(Mathf.Log(s));
                    if (s <= lim && s >= 1f / lim)
                    {
                        // a row of one design twice running reads as a copy; a stable hash breaks ties
                        for (int k = 1; k < cur.Count; k++) if (cur[k] == cur[k - 1]) e += 0.05f;
                        e += ((Hash(cur.Count * 7.3f + sum, (h % 911) + cur[0].w) / 13) % 100) * 0.0004f;
                        if (e < bestE) { bestE = e; best = new List<MkFront>(cur); }
                    }
                }
                if (cur.Count >= 8 || sum > L * 1.13f) return;
                foreach (var f in pool) { cur.Add(f); Try(cur, sum + f.w); cur.RemoveAt(cur.Count - 1); }
            }
            Try(new List<MkFront>(), 0f);
            if (best != null) { float sum = 0; foreach (var f in best) sum += f.w; scale = L / sum; return best; }
            // no row fills it: as many of the narrowest as fit whole, centred, the rest plain wall
            MkFront one = pool[0]; foreach (var f in pool) if (f.w < one.w) one = f;
            int n = Mathf.FloorToInt(L / (one.w * 0.86f));
            if (n < 1) { if (L >= one.w * 0.72f) { scale = L / one.w; return new List<MkFront> { one }; } return null; }
            var o = new List<MkFront>(); for (int k = 0; k < n; k++) o.Add(one);
            scale = Mathf.Min(1.15f, L / (n * one.w));
            return o;
        }

        static readonly string[] MkLapT = { "yellow", "white", "sage", "blue", "cream", "barn", "grey", "green" };
        static readonly string[] MkRoofT = { "rgreen", "rred", "rgrey", "rbrown", "rgreen" };
        static readonly string[] MkFrontT = { null, "navy", "forest", "plum" };

        static readonly MkFront[] MkOne = { MkLog }, MkTwo = { MkGable, MkBalcony, MkCornice }, MkFlat = { MkBalcony, MkCornice }, MkVillage = { MkGable, MkBalcony }, MkGables = { MkGable };

        static readonly string[] MkCorniceW = { "Brick", "Clapboard@white", "Brick@umber", "Clapboard@sage", "Whitewash@cream", "Brick", "Clapboard@blue", "Clapboard@yellow" };
        static readonly string[] MkBalconyW = { "Whitewash", "Clapboard@cream", "Whitewash@sage", "Clapboard@white", "Whitewash@cream", "Clapboard@grey", "Whitewash@blue" };

        /// <summary>A front's walls, roof, paint and awning from its hash; <paramref name="vary"/> >= 0: its place in a row, so that two shops side
        /// by side never wear the same.</summary>
        static MkSlot MkColours(MkFront f, int h, float s0, float w, int vary = -1, int rowH = 0)
        {
            var s = new MkSlot { f = f, s0 = s0, w = w, h = h };
            int k = vary >= 0 ? rowH / 17 + vary * 3 : h / 17;
            string pick = f == MkCornice ? MkCorniceW[k % MkCorniceW.Length] : f == MkBalcony ? MkBalconyW[k % MkBalconyW.Length]
                        : f == MkGable ? (k % 9 == 8 ? "Logs" : "Clapboard@" + MkLapT[k % 9]) : "Logs" + new[] { "", "@dark", "@silver" }[k % 3];
            int at = pick.IndexOf('@'); s.wallM = at < 0 ? pick : pick.Substring(0, at); s.wallT = at < 0 ? null : pick.Substring(at + 1);
            s.roofT = MkRoofT[(h / 23) % MkRoofT.Length];
            s.awnT = MkRoofT[(h / 29) % MkRoofT.Length];
            s.trimT = MkFrontT[(h / 31) % MkFrontT.Length];
            return s;
        }

        /// <summary>The key a front's own material goes to, with the shop's colours.</summary>
        static string MkSlotMat(MkSlot s, string m)
        {
            switch (m)
            {
                case "COLLISION": case "GlassCover": return null;
                case "Clapboard": case "Logs": case "Brick": case "Whitewash": return "mk:" + (m == s.f.wall ? s.Wall : m) + (s.wallT != null ? "@" + s.wallT : "");
                case "GreenRoof": case "RedRoof": return "mk:GreenRoof@" + s.roofT;
                case "Awning": return "mk:GreenRoof@" + s.awnT;
                case "Stone": return "stone";
                case "Teal": case "Oxide": case "Graphite": return "mk:" + (s.trimT != null ? "Teal@" + s.trimT : m);
                case "GreySeal": case "Charcoal": return "mk:Charcoal";
            }
            return "mk:" + m;
        }

        /// <summary>The next shop's display pair: each of the kit's two sheets holds four shops (books, pottery, outfitters, antiques), each
        /// 3.8 to 4.2 m of shop wide and half that high (R3: goods at their real size); a front's own quads show a window's worth of one of
        /// the four, moved to another by whole quarters of the sheet.</summary>
        static Vector2 MkStock(string mat, Vector2 uv, int shift)
        {
            if (mat != "EMIT_display" && mat != "EMIT_display_R" || shift == 0) return uv;
            float qx = Mathf.Floor(Mathf.Clamp(uv.x, 0f, 0.9999f) * 2f), qy = Mathf.Floor(Mathf.Clamp(uv.y, 0f, 0.9999f) * 2f);
            float fx = uv.x * 2f - qx, fy = uv.y * 2f - qy;
            float nx = (qx + (shift & 1)) % 2f, ny = (qy + ((shift >> 1) & 1)) % 2f;
            return new Vector2((nx + fx) * 0.5f, (ny + fy) * 0.5f);
        }

        /// <summary>
        /// Stand the fronts of a street wall a-c (its outside toward <paramref name="outN"/>): each module's wall face 5 cm proud of the
        /// wall behind it, its board walk before it, its plinth in the ground (carried down in stone where the ground falls away).
        /// </summary>
        // back: how far a gabled front's own roof runs back over the building behind it (0: that building's roof takes over)
        static void MkStandFronts(TownBuf kb, TownBuf buf, List<Vector3> cv, List<int> ct, List<MkSlot> slots, Vector3 a, Vector3 dir, Vector3 outN, float dist, float back, float halfW)
        {
            int lod = MkLod(dist);
            foreach (var s in slots)
            {
                var m = mkModels[s.f.model];
                Vector3 at = a + dir * (s.s0 + s.w * 0.5f) + outN * (0.05f - 0.24f);
                float floorY = s.floorY; at.y = floorY;
                if (back > 0f && s.f.gable) MkCrossRoof(buf, s, a + dir * (s.s0 + s.w * 0.5f), dir, outN, back);
                var M = Matrix4x4.TRS(at, Quaternion.LookRotation(outN, Vector3.up), new Vector3(s.w / s.f.w, 1f, 1f));
                // (12-23) each shop another trade than its neighbours, its display moved to that trade's quarter of the sheets
                int trade0 = s.f == MkGable || s.f == MkGable1 ? 2 : s.f == MkLog ? 1 : s.f == MkBalcony || s.f == MkBalcony1 || s.f == MkPorch1 ? 3 : 0, now = slots.Count == 1 && mkGenTrade >= 0 ? mkGenTrade : MkNewTrade(at, s.h);
                int shift = (MkQx[trade0] ^ MkQx[now]) | (MkQy[trade0] ^ MkQy[now]) << 1; if (slots.Count != 1 || mkGenTrade < 0) mkShops.Add((at, now));
                MkAdd(kb, m.S("LOD" + lod), M, k => MkSlotMat(s, k), (k, uv) => MkStock(k, uv, shift));
                // the sign: the kit's own board and lettering the first time a design is used in a street, else a generic board of the town's sheet
                string word = MkWord(now, at, shift, s.h, out bool own);
                if (own) MkAdd(kb, m.S("LOD" + lod + "_Sign"), M, k => MkSlotMat(s, k));
                else if (word != null && signUv != null && signUv.ContainsKey(word))
                {
                    var sg = m.S("LOD0_Sign"); var bb = new Bounds(); bool any = false;
                    foreach (var pr in sg) if (pr.mat.StartsWith("Lettering")) foreach (var q in pr.p) { if (!any) { bb = new Bounds(q, Vector3.zero); any = true; } else bb.Encapsulate(q); }
                    Vector3 c = M.MultiplyPoint3x4(new Vector3(0f, bb.center.y, bb.max.z));
                    float sh = Mathf.Max(0.42f, bb.size.y), sw = Mathf.Min(sh * 4.4f, s.w * 0.62f);
                    buf.Box("mkm:Charcoal", c - outN * 0.03f, dir, Vector3.up, outN, sw * 0.5f + 0.05f, sh * 0.5f + 0.05f, 0.03f);
                    SignFace(buf, word, c + outN * 0.004f - Vector3.up * (sh * 0.5f), outN, sw, sh, back: false);
                }
                MkCollide(cv, ct, m, M);
                // the ground before it lower than the plinth's foot: stone down to it, three sides
                float hw = s.w * 0.5f; Vector3 f0 = at - dir * hw + outN * 1.5f, f1 = at + dir * hw + outN * 1.5f;
                MkSkirt(buf, f0, f1, dir, outN, 1.5f, floorY - 0.78f);
                foreach (float u in MkDoorsOf(m)) MkStoneSteps(buf, cv, ct, M.MultiplyPoint3x4(new Vector3(u, 0f, 1.5f)), dir, outN, floorY, 1.9f, halfW);
                MkCount(s.f.model);
            }
            mkFronts++; mkBays += slots.Count;
        }

        /// <summary>The floor each front of a street wall stands on: a long front on a climbing street steps shop by shop with the street
        /// (0.55 m at most from the building's own floor).</summary>
        static void MkFloors(List<MkSlot> slots, Vector3 a, Vector3 dir, float floorY0, float dist, float st)
        {
            Vector3 outN = new Vector3(-dir.z, 0f, dir.x);
            foreach (var s in slots)
            {
                s.floorY = slots.Count > 1 && world.stage == StagePrefix && WorldOnStreet(st) && dist < 32f
                         ? Mathf.Clamp(stageWp[Town3StationNear(a + dir * (s.s0 + s.w * 0.5f), st)].y + 0.15f, floorY0 - 0.55f, floorY0 + 0.55f) : floorY0;
                // (12-23) never lower than the ground before it, a metre at most: four shops in Bat Cave stood with their doors half in the bank, the
                // steps from the street climbing over their sills
                float gF = float.MinValue; foreach (float u in new[] { 0.2f, 0.5f, 0.8f }) foreach (float o in new[] { 1.5f, 2.2f }) { Vector3 q = a + dir * (s.s0 + s.w * u) + outN * o; gF = Mathf.Max(gF, DrapeY(q.x, q.z)); }
                if (gF + 0.08f > s.floorY + 0.05f) { s.floorY = Mathf.Min(gF + 0.08f, Mathf.Max(s.floorY, floorY0 + 1.1f)); mkRaised++; }
            }
        }

        /// <summary>How far behind the street wall's line a front's own walls end, and its roof (the building's go on from there).</summary>
        const float MkBackWall = 1.69f, MkBackRoof = 1.78f;

        /// <summary>A quad whose face looks toward <paramref name="want"/> (a, b, c, d in either order round).</summary>
        static void MkQuad(TownBuf buf, string k, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, Vector3 want)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), want) <= 0f) buf.Quad(k, a, b, c, d, ua, ub, uc, ud); else buf.QuadR(k, a, b, c, d, ua, ub, uc, ud);
        }

        /// <summary>A gabled front's roof carried back over the building behind it as a cross gable: two slopes from the front's own to
        /// <paramref name="back"/> m behind the street wall, where the main roof has risen over them (or the back wall, on a flat roof).</summary>
        static void MkCrossRoof(TownBuf buf, MkSlot s, Vector3 mid, Vector3 dir, Vector3 outN, float back)
        {
            float hw = s.w * 0.4967f, yE = s.floorY + s.f.eave - 0.045f, yR = s.floorY + s.f.eave + s.f.rise, L = back - MkBackRoof; if (L < 0.2f) return;
            Vector3 P(float u, float t, float y) => new Vector3(mid.x + dir.x * u - outN.x * t, y, mid.z + dir.z * u - outN.z * t);
            string k = "mkr:GreenRoof@" + s.roofT; float run = Mathf.Sqrt(hw * hw + (yR - yE) * (yR - yE)) / 2.5f, l = L / 2.5f;
            foreach (float sd in new[] { -1f, 1f })
                MkQuad(buf, k, P(sd * hw, MkBackRoof, yE), P(0f, MkBackRoof, yR), P(0f, back, yR), P(sd * hw, back, yE),
                       Vector2.zero, new Vector2(0, run), new Vector2(l, run), new Vector2(l, 0), Vector3.up);
            // its far end (over a flat roof it is seen from the side street)
            string wk = "mkw:" + s.Wall + (s.wallT != null ? "@" + s.wallT : "");
            Vector3 e0 = P(-hw, back, yE), e1 = P(hw, back, yE), e2 = P(0f, back, yR);
            if (Vector3.Dot(Vector3.Cross(e2 - e0, e1 - e0), -outN) <= 0f) buf.Tri(wk, e0, e2, e1, new Vector2(0, yE / 4f), new Vector2(hw / 4f, yR / 4f), new Vector2(hw / 2f, yE / 4f));
            else buf.Tri(wk, e0, e1, e2, new Vector2(0, yE / 4f), new Vector2(hw / 2f, yE / 4f), new Vector2(hw / 4f, yR / 4f));
        }

        static void MkCount(string k) => mkUse[k] = (mkUse.TryGetValue(k, out int n) ? n : 0) + 1;

        // ------------------------------------------------------------ who trades where (12-23)
        /// <summary>The kit's displays show four trades: books 0, pottery 1, outfitters 2, antiques 3; their quarters of the two sheets (v up).</summary>
        static readonly int[] MkQx = { 0, 1, 0, 1 }, MkQy = { 1, 1, 0, 0 };
        /// <summary>The boards that fit such a window. Plain trades: no real shop's name.</summary>
        static readonly string[][] MkBoards = { new[] { "BOOKS", "USED BOOKS", "MAPS", "GIFTS" }, new[] { "POTTERY", "CRAFTS", "STONEWARE", "KITCHENWARE", "COFFEE", "GIFTS", "CAFE" },
                                                new[] { "OUTFITTERS", "GENERAL STORE", "CAMPING", "WOOLENS", "TUBING", "BOAT RENTALS" }, new[] { "ANTIQUES", "CURIOS", "CLOCKS", "GALLERY", "GEMS" } };
        static readonly string[] MkNoGoods = { "TAVERN", "BBQ", "PIZZA", "BAKERY", "ICE CREAM", "FUDGE", "TACOS" };   // (a front without a display)
        static readonly List<(Vector3 p, int trade)> mkShops = new List<(Vector3, int)>();
        static readonly List<(Vector3 p, string word)> mkBoardAt = new List<(Vector3, string)>();
        /// <summary>The trade of the generated shop windows of the building at hand (-1: it has none yet).</summary>
        static int mkGenTrade = -1;

        /// <summary>The trade whose nearest shop is the farthest away (from 60 m on all count alike, and the place decides).</summary>
        static int MkNewTrade(Vector3 at, int h)
        {
            int best = 0; float bv = -1f;
            for (int t = 0; t < 4; t++)
            {
                float d = 60f; foreach (var s in mkShops) if (s.trade == t) d = Mathf.Min(d, Vector3.Distance(s.p, at)); d += (h / 37 + t * 5) % 7 * 1.5f; if (d > bv) { bv = d; best = t; }
            }
            return best;
        }
        /// <summary>A word of the list that hangs nowhere near: the one whose last board is the farthest away.</summary>
        static string MkFarWord(string[] w, Vector3 at, int h)
        {
            string best = w[0]; float bv = -1f;
            for (int k = 0; k < w.Length; k++)
            {
                if (MkFace(w[k]) == null) continue; float d = 4000f; foreach (var s in mkBoardAt) if (s.word == w[k]) d = Mathf.Min(d, Vector3.Distance(s.p, at)); d += (h / 61 + k * 3) % w.Length * 6f; if (d > bv) { bv = d; best = w[k]; }
            }
            mkBoardAt.Add((at, best)); return best;
        }
        /// <summary>A word's face on the sign sheet (null: not on it).</summary>
        static string MkFace(string word)
        {
            int i = signShops != null ? Array.IndexOf(signShops, word) : -1; if (i >= 0) return "shop" + i.ToString("00");
            i = signMore != null ? Array.IndexOf(signMore, word) : -1; return i >= 0 ? "more" + i.ToString("00") : null;
        }
        /// <summary>The board of a generated shop: by the trade in the window nearest to it.</summary>
        static string MkBoardFor(Vector3 at, int h)
        {
            int t = -1; float bd = 14f; foreach (var s in mkShops) { float d = Vector3.Distance(Flat3(s.p), Flat3(at)); if (d < bd) { bd = d; t = s.trade; } }
            return MkFace(MkFarWord(t >= 0 && mkGenTrade >= 0 ? MkBoards[t] : MkNoGoods, at, h));
        }
        /// <summary>The word on the board nearest to a place (null: none within reach): what stands on the sidewalk before it says the same.</summary>
        static string MkWordNear(Vector3 at, float reach)
        {
            string w = null; foreach (var s in mkBoardAt) { float d = Vector3.Distance(Flat3(s.p), Flat3(at)); if (d < reach) { reach = d; w = s.word; } }
            return w;
        }

        /// <summary>Which board a kit front carries: a word of its display's trade; the design's own lettering where its displays are unmoved, once in a town.</summary>
        static string MkWord(int trade, Vector3 at, int shift, int h, out bool own)
        {
            own = false;
            if (shift == 0) { string tag = "own" + trade; if (!mkUse.ContainsKey(tag)) { mkUse[tag] = 1; own = true; mkBoardAt.Add((at, MkBoards[trade][0])); return null; } }
            return MkFace(MkFarWord(MkBoards[trade], at, h));
        }

        /// <summary>Stone from <paramref name="top"/> down into the ground along a front f0-f1 and back <paramref name="back"/> m along its
        /// two ends, where the ground lies under it.</summary>
        static void MkSkirt(TownBuf buf, Vector3 f0, Vector3 f1, Vector3 dir, Vector3 outN, float back, float top)
        {
            Vector3 b0 = f0 - outN * back, b1 = f1 - outN * back;
            float G(Vector3 p) => WorldGroundY(p.x, p.z);
            float lo = Mathf.Min(Mathf.Min(G(f0), G(f1)), Mathf.Min(G(b0), G(b1)));
            if (lo > top - 0.02f) return;
            float foot = lo - 0.4f;
            void Side(Vector3 p, Vector3 q)
            {
                float L = Vector3.Distance(new Vector3(p.x, 0, p.z), new Vector3(q.x, 0, q.z));
                // (the town's own fieldstone, big and irregular, as every other footing: the kit's small even courses read as concrete block)
                buf.Quad("stone", new Vector3(p.x, foot, p.z), new Vector3(p.x, top, p.z), new Vector3(q.x, top, q.z), new Vector3(q.x, foot, q.z),
                         new Vector2(0, foot * 0.5f), new Vector2(0, top * 0.5f), new Vector2(L * 0.5f, top * 0.5f), new Vector2(L * 0.5f, foot * 0.5f));
            }
            Side(f0, f1); Side(b0, f0); Side(f1, b1);
            if (stepCv != null) { Vector3 c = (f0 + f1 + b0 + b1) * 0.25f; c.y = (foot + top) * 0.5f; MsBoxCollide(stepCv, stepCt, c, dir, outN, Vector3.Distance(Flat3(f0), Flat3(f1)) * 0.5f, (top - foot) * 0.5f, back * 0.5f); }
            mkSkirts++;
        }

        /// <summary>
        /// Open timber steps from a floor's edge down to the ground: two stringers, treads 4 cm thick with nothing under them, a hand rail
        /// each side of a run of four or more. False when they would reach the road.
        /// </summary>
        static bool MkSteps(TownBuf buf, Vector3 mid, Vector3 dir, Vector3 outN, float floorY, float width, float halfW, string wood, string rail, bool solid = false)
        {
            float g = WorldGroundY(mid.x + outN.x * 0.6f, mid.z + outN.z * 0.6f), lift = floorY - g;
            if (lift < 0.22f) return true;
            // a side door two or three steps up has cast ones (open treads that low read as a ladder lying there)
            if (solid && lift < 0.95f) return MkStoneSteps(buf, stepCv, stepCt, new Vector3(mid.x, floorY, mid.z), dir, outN, floorY, width + 0.2f, halfW);
            // tread by tread down the ground: a straight flight to the far ground ran into a rounded bank and only its rails came out below
            const float run = 0.28f; var tr = new List<Vector2>(); float y = floorY, s0 = 0f; bool foot = false;
            float Gd(float x, float z) => Mathf.Max(DrapeY(x, z), WorldGroundY(x, z));
            float Gs(float d) { Vector3 q = mid + outN * d; return Mathf.Max(Gd(q.x, q.z), Mathf.Max(Gd(q.x + dir.x * width * 0.45f, q.z + dir.z * width * 0.45f), Gd(q.x - dir.x * width * 0.45f, q.z - dir.z * width * 0.45f))); }
            for (int k = 0; k < 40; k++)
            {
                s0 = run * (k + 0.5f) + 0.02f; Vector3 q = mid + outN * (s0 + 0.2f); if (StageCorridor(q.x, q.z, halfW + 0.9f, out _)) break;
                float gk = Gs(s0); y = Mathf.Max(y - 0.185f, Mathf.Max(gk, Mathf.Min(Gs(s0 - 0.14f), gk + 0.12f)) + 0.04f); tr.Add(new Vector2(s0, y));
                if (y - gk < 0.24f && gk - Gs(s0 + 0.7f) < 0.24f) { foot = true; break; }
            }
            if (tr.Count == 0 || !foot && y - Gs(s0) > 0.3f) return false;
            Vector3 At(Vector2 t, float up) { Vector3 q = mid + outN * t.x; return new Vector3(q.x, t.y + up, q.z); }
            foreach (var t in tr) buf.Box(wood, At(t, -0.02f), dir, Vector3.up, outN, width * 0.5f, 0.02f, 0.15f);
            // the flight's line where it bends: stringers and rails run from bend to bend
            var ln = new List<Vector2> { new Vector2(0f, floorY + 0.02f) }; ln.AddRange(tr); var keep = new List<int> { 0 };
            void Split(int i0, int i1) { float worst = 0.07f; int at = -1; for (int k = i0 + 1; k < i1; k++) { float d = Mathf.Abs(Mathf.Lerp(ln[i0].y, ln[i1].y, (ln[k].x - ln[i0].x) / (ln[i1].x - ln[i0].x)) - ln[k].y); if (d > worst) { worst = d; at = k; } } if (at < 0) { keep.Add(i1); return; } Split(i0, at); Split(at, i1); }
            Split(0, ln.Count - 1);
            foreach (float sd in new[] { -1f, 1f })
            {
                Vector3 w = dir * (sd * width * 0.5f);
                for (int i = 0; i + 1 < keep.Count; i++)
                {
                    Vector3 p0 = At(ln[keep[i]], -0.14f) + w, p1 = At(ln[keep[i + 1]], -0.14f) + w; MkBeam(buf, wood, p0, p1, 0.025f, 0.12f);
                    if (tr.Count < 4) continue;
                    Vector3 up = Vector3.up * 1.04f, r0 = p0 + up, r1 = p1 + up; MkBeam(buf, rail, r0, r1, 0.03f, 0.045f);
                    int np = Mathf.Max(1, Mathf.RoundToInt((ln[keep[i + 1]].x - ln[keep[i]].x) / 1.4f));
                    for (int k = i == 0 ? 0 : 1; k <= np; k++) { Vector3 q = Vector3.Lerp(r0, r1, k / (float)np); buf.Box(rail, q - Vector3.up * 0.5f, dir, Vector3.up, outN, 0.035f, 0.5f, 0.035f); }
                }
            }
            t3wDoors.Add((At(tr[tr.Count - 1], 0f), dir, outN, width));
            if (stepCv != null) MkWedge(stepCv, stepCt, mid, dir, outN, width * 0.5f, floorY - 0.02f, y, tr[tr.Count - 1].x + 0.15f, Gs(s0) - 0.3f);
            if (stepCv != null && tr.Count >= 4) foreach (float sd in new[] { -1f, 1f }) MkWedge(stepCv, stepCt, mid + dir * (sd * width * 0.5f), dir, outN, 0.05f, floorY + 0.9f, y + 0.9f, tr[tr.Count - 1].x, Gs(s0) - 0.3f);   // (its hand rails)
            mkStepRuns++;
            return true;
        }

        /// <summary>Where a kit front's street doors are, across it (its door leaves; found once a model).</summary>
        static readonly Dictionary<string, List<float>> mkDoorU = new Dictionary<string, List<float>>();
        static List<float> MkDoorsOf(MkModel m)
        {
            if (mkDoorU.TryGetValue(m.name, out var l)) return l;
            l = new List<float>();
            foreach (var pr in m.S("LOD0"))
            {
                if (!pr.mat.StartsWith("Entry") && !pr.mat.StartsWith("Door")) continue;
                var bb = new Bounds(pr.p[0], Vector3.zero); foreach (var q in pr.p) bb.Encapsulate(q);
                if (bb.size.x < 2.4f && bb.min.y < 0.5f && !l.Exists(x => Mathf.Abs(x - bb.center.x) < 1.2f)) l.Add(bb.center.x);
            }
            return mkDoorU[m.name] = l;
        }

        /// <summary>A sloping solid for a flight of steps: from <paramref name="y0"/> at the wall to <paramref name="y1"/> at <paramref name="run"/> m out.</summary>
        static void MkWedge(List<Vector3> cv, List<int> ct, Vector3 mid, Vector3 dir, Vector3 outN, float hw, float y0, float y1, float run, float foot)
        {
            if (Vector3.Dot(Vector3.Cross(dir, Vector3.up), outN) < 0f) dir = -dir;   // (its faces look out whichever way round the axes are)
            int i0 = cv.Count;
            for (int k = 0; k < 8; k++) { Vector3 p = mid + dir * ((k & 1) != 0 ? hw : -hw) + outN * ((k & 4) != 0 ? run : 0f); cv.Add(new Vector3(p.x, (k & 2) == 0 ? foot : (k & 4) != 0 ? y1 : y0, p.z)); }
            foreach (int k in new[] { 0, 2, 3, 0, 3, 1, 4, 5, 7, 4, 7, 6, 0, 4, 6, 0, 6, 2, 1, 3, 7, 1, 7, 5, 2, 6, 7, 2, 7, 3 }) ct.Add(i0 + k);
        }

        /// <summary>Whether one can leave a door whose sill stands at (mid, floorY): 0 = a step at most, 1 = with steps that have room, -1 = not (the
        /// ground stands before it, lies too deep under it, or the steps would stand in a road): such a door is not made (12-23).</summary>
        static int MkDoorRoom(Vector3 mid, Vector3 outN, float floorY)
        {
            Vector3 q = mid + outN * 0.7f; if (DrapeY(q.x, q.z) > floorY + 0.12f || MkRailed(mid, outN)) return -1;
            return !MkFlight(mid, outN, floorY, out int n, out float g, out Vector3 far) ? floorY - g > 1.9f ? -1 : 0 : MkFlightClear(far, RoadWidth * 0.5f) ? 1 : -1;
        }
        /// <summary>Does the road's own rail or wall stand between a door at mid and the road (12-23: one shop of Bat Cave, 11256 m left)?</summary>
        static bool MkRailed(Vector3 mid, Vector3 outN)
        {
            if (!StageCorridor(mid.x, mid.z, RoadWidth * 0.5f + 8f, out RoadFoot f)) return false;
            Vector3 c = Vector3.Lerp(stageWp[f.s0], stageWp[f.s1], f.t); if (Vector3.Dot(Flat3(c - mid).normalized, outN) < 0.6f) return false;
            return WalledNear(Mathf.RoundToInt(f.station), f.side, 0);
        }
        static bool MkFlight(Vector3 mid, Vector3 outN, float floorY, out int n, out float g, out Vector3 far)
        {
            n = 0; g = 0f; far = mid;
            for (int it = 0; it < 3; it++)
            {
                far = mid + outN * (0.3f * Mathf.Max(1, n)); g = DrapeY(far.x, far.z) + 0.05f;
                int k = Mathf.CeilToInt((floorY - g) / 0.18f) - 1; if (k == n) break; n = Mathf.Clamp(k, 0, 9);
            }
            return !(n < 1 || floorY - g < 0.24f || floorY - g > 1.9f);
        }
        // (12-23: a private drive or lot along the wall is what these doors open on: steps may stand on its edge where 2.8 m of it stay free)
        static bool MkFlightClear(Vector3 far, float halfW) => !(StageCorridor(far.x, far.z, halfW + 1.2f, out _) || OnWorldRoad(far.x, far.z, 0.7f, true) && !WorldDriveEdge(far.x, far.z, 2.8f));

        static int mkNoSteps, mkRaised, mkNoDoor, mkBehindRail;
        /// <summary>The ground a house's street side stands in: the highest along it, at its wall and a porch's depth before it.</summary>
        static float MkFrontGround(List<Vector3> ring, Vector3 toRoad)
        {
            float g = float.MinValue;
            for (int i = 0; i < ring.Count; i++)
            {
                Vector3 a = ring[i], e = Flat3(ring[(i + 1) % ring.Count] - a); float L = e.magnitude; if (L < 2.4f) continue; Vector3 o = new Vector3(-e.z, 0f, e.x) / L; if (Vector3.Dot(o, toRoad) < 0.5f) continue;
                for (float s = 0.6f; s < L; s += 1.5f) foreach (float d in new[] { 0.2f, 1.8f }) { Vector3 q = a + e * (s / L) + o * d; g = Mathf.Max(g, DrapeY(q.x, q.z)); }
            }
            return g;
        }
        /// <summary>The wall at hand has the porch: its doors open on it.</summary>
        static bool mkOnPorch;
        static List<Vector3> stepCv; static List<int> stepCt;   // the collision mesh of the block at hand
        /// <summary>The doors of the shopfronts the generator made in the building at hand (their sills), for <see cref="MkGenSteps"/>.</summary>
        static readonly List<(Vector3 p, Vector3 dir, Vector3 outN)> mkGenDoors = new List<(Vector3, Vector3, Vector3)>();
        static void MkGenSteps(TownBuf buf, List<Vector3> cv, List<int> ct, Vector3[] porch, float halfW)
        {
            if (worldLaid) MkDoorRows(buf, cv, ct, porch, halfW);
            // (a door on the porch has the porch's steps; one beside it needs its own - a lodge's row of shops stood with its doors a metre up)
            foreach (var d in mkGenDoors) { Vector3 q = d.p + d.outN * 0.4f; if (porch == null || !MsInRing(porch, q.x, q.z)) MkStoneSteps(buf, cv, ct, d.p, d.dir, d.outN, d.p.y, 1.6f, halfW); }
            mkGenDoors.Clear(); mkGenTrade = -1;
        }

        static int mkRows;
        /// <summary>(mtnroads) A motel's row of doors in a town beside a laid street: one walk at the doors' height along the row, a flight every fourth door and
        /// a rail where it stands high. A flight at each of seventeen doors, seen along the wall, read as a chequer of lit treads and shaded sides.</summary>
        static void MkDoorRows(TownBuf buf, List<Vector3> cv, List<int> ct, Vector3[] porch, float halfW)
        {
            const float dp = 1.25f; var left = new List<(Vector3 p, Vector3 dir, Vector3 outN)>();
            foreach (var d in mkGenDoors) { Vector3 q = d.p + d.outN * 0.4f; if (porch == null || !MsInRing(porch, q.x, q.z)) left.Add(d); }
            while (left.Count > 0)
            {
                var o = left[0]; var row = left.FindAll(d => Vector3.Dot(d.outN, o.outN) > 0.99f && Mathf.Abs(Vector3.Dot(d.p - o.p, o.outN)) < 0.3f && Mathf.Abs(d.p.y - o.p.y) < 0.1f);
                left.RemoveAll(d => row.Contains(d)); row.Sort((x, y) => Vector3.Dot(x.p, o.dir).CompareTo(Vector3.Dot(y.p, o.dir)));
                for (int i0 = 0, i = 1; i <= row.Count; i++)
                {
                    if (i < row.Count && Vector3.Dot(row[i].p - row[i - 1].p, o.dir) < 8f) continue;
                    var run = row.GetRange(i0, i - i0); i0 = i; if (run.Count < 4) continue;
                    float y = run[0].p.y, lift = 0f; foreach (var d in run) { Vector3 q = d.p + d.outN * (dp + 0.3f); lift = Mathf.Max(lift, y - WorldGroundY(q.x, q.z)); }
                    if (lift < 0.3f) continue;
                    Vector3 P(float s, float u) => run[0].p + o.dir * s + o.outN * u; float S(int k) => Vector3.Dot(run[k].p - run[0].p, o.dir);
                    float len = S(run.Count - 1) + 1.8f; int n = Mathf.Max(1, Mathf.CeilToInt(len / 3f)); float sl = len / n;
                    for (int k = 0; k < n; k++)
                    {
                        float s = -0.9f + sl * (k + 0.5f), foot = y; foreach (float ds in new[] { -0.5f, 0f, 0.5f }) { Vector3 g = P(s + ds * sl, dp); foot = Mathf.Min(foot, WorldGroundY(g.x, g.z)); }
                        foot -= 0.35f; float top = y - 0.015f; Vector3 c = P(s, dp * 0.5f); c.y = (top + foot) * 0.5f; buf.Box("mkm:Cast", c, o.dir, Vector3.up, o.outN, sl * 0.5f, (top - foot) * 0.5f, dp * 0.5f);
                        int v0 = cv.Count; for (int e = 0; e < 8; e++) { Vector3 q = P(s + ((e & 1) != 0 ? 0.5f : -0.5f) * sl, (e & 4) != 0 ? dp : 0f); q.y = (e & 2) != 0 ? top : foot; cv.Add(q); }
                        foreach (int e in new[] { 0, 2, 3, 0, 3, 1, 4, 5, 7, 4, 7, 6, 0, 4, 6, 0, 6, 2, 1, 3, 7, 1, 7, 5, 2, 6, 7, 2, 7, 3 }) ct.Add(v0 + e);
                    }
                    var open = new List<float>(); for (int k = run.Count > 6 ? 1 : run.Count / 2; k < run.Count; k += 4) { Vector3 m = run[k].p + o.outN * dp; if (MkStoneSteps(buf, cv, ct, m, run[k].dir, o.outN, y, 1.6f, halfW)) open.Add(S(k)); }
                    foreach (var d in run) { t3wSteps.Add(d.p); t3wDoors.Add((d.p, d.dir, d.outN, 1.6f)); }
                    float at = -0.9f; open.Add(len - 0.9f + 0.85f);
                    foreach (float op in open)
                    {
                        float end = op - 0.85f; int m = Mathf.Max(1, Mathf.CeilToInt((end - at) / 2.4f));
                        for (int k = 0; k < m && end - at > 0.5f; k++)
                        {
                            float s0 = at + (end - at) * k / m, s1 = at + (end - at) * (k + 1) / m; Vector3 q = P((s0 + s1) * 0.5f, dp + 0.2f); if (y - WorldGroundY(q.x, q.z) < 0.6f) continue;
                            Vector3 r0 = P(s0, dp - 0.06f), r1 = P(s1, dp - 0.06f); foreach (float hh in new[] { 0.9f, 0.5f }) MkBeam(buf, "mkm:Charcoal", r0 + Vector3.up * hh, r1 + Vector3.up * hh, 0.02f, 0.02f);
                            foreach (var r in new[] { r0, r1 }) buf.Box("mkm:Charcoal", r + Vector3.up * 0.44f, o.dir, Vector3.up, o.outN, 0.018f, 0.46f, 0.018f);
                        }
                        at = op + 0.85f;
                    }
                    mkGenDoors.RemoveAll(d => run.Contains(d)); mkRows++;
                }
            }
        }

        /// <summary>
        /// Solid cast steps from a shop's floor edge (mid) down to the pavement or the grass: risers of 0.18 m at most, treads 0.3 m, an iron
        /// rail each side from three risers up. Nothing where the floor is one step up or less, or where they would stand in the walk's middle.
        /// </summary>
        static bool MkStoneSteps(TownBuf buf, List<Vector3> cv, List<int> ct, Vector3 mid, Vector3 dir, Vector3 outN, float floorY, float width, float halfW)
        {
            t3wSteps.Add(mid); t3wDoors.Add((mid, dir, outN, Mathf.Min(width, 1.8f))); const float run = 0.3f;
            if (!MkFlight(mid, outN, floorY, out int n, out float g, out Vector3 far)) return false;
            if (!MkFlightClear(far, halfW)) { mkNoSteps++; return false; }
            float rise = (floorY - g) / (n + 1), hw = width * 0.5f;
            for (int k = 0; k < n; k++)
            {
                Vector3 c = mid + outN * (run * (k + 0.5f)); float top = floorY - rise * (k + 1), foot = Mathf.Min(g, WorldGroundY(c.x, c.z)) - 0.35f;
                buf.Box("mkm:Cast", new Vector3(c.x, (top + foot) * 0.5f, c.z), dir, Vector3.up, outN, hw, (top - foot) * 0.5f, run * 0.5f + 0.012f);
            }
            if (n >= 2)
                foreach (float sd in new[] { -1f, 1f })
                {
                    Vector3 s0 = mid + dir * (sd * (hw - 0.06f)) + outN * 0.06f, s1 = s0 + outN * (run * n - 0.16f); s0.y = floorY; s1.y = g + rise;
                    Vector3 up = Vector3.up * 0.88f; MkBeam(buf, "mkm:Charcoal", s0 + up, s1 + up, 0.022f, 0.022f);
                    foreach (var q in new[] { s0, s1 }) buf.Box("mkm:Charcoal", q + up * 0.5f - Vector3.up * 0.04f, dir, Vector3.up, outN, 0.018f, 0.47f, 0.018f);
                    MkWedge(cv, ct, mid + dir * (sd * (hw - 0.06f)), dir, outN, 0.04f, floorY + 0.86f, g + rise + 0.86f, run * n - 0.08f, g - 0.3f);
                }
            // a ramp for the car's tyres and the player's feet
            var M = Matrix4x4.TRS(new Vector3(mid.x, floorY, mid.z), Quaternion.LookRotation(outN, Vector3.up), Vector3.one); int i0 = cv.Count;
            for (int k = 0; k < 8; k++) cv.Add(M.MultiplyPoint3x4(new Vector3((k & 1) != 0 ? hw : -hw, (k & 2) == 0 ? g - floorY - 0.3f : (k & 4) != 0 ? g - floorY + 0.02f : -0.02f, (k & 4) != 0 ? run * n + 0.15f : 0f)));
            foreach (int k in new[] { 0, 2, 3, 0, 3, 1, 4, 5, 7, 4, 7, 6, 0, 4, 6, 0, 6, 2, 1, 3, 7, 1, 7, 5, 2, 6, 7, 2, 7, 3 }) ct.Add(i0 + k);
            mkStepRuns++; return true;
        }

        /// <summary>A plank on edge from p to q: <paramref name="ht"/> its half depth (upright), <paramref name="hw"/> its half thickness.</summary>
        static void MkBeam(TownBuf buf, string k, Vector3 p, Vector3 q, float hw, float ht)
        {
            Vector3 d = q - p; float L = d.magnitude; if (L < 0.02f) return; d /= L;
            Vector3 side = Vector3.Cross(Vector3.up, d); if (side.sqrMagnitude < 1e-4f) side = Vector3.right; side.Normalize();
            Vector3 up = Vector3.Cross(d, side).normalized;
            buf.Box(k, (p + q) * 0.5f, d, up, side, L * 0.5f, ht, hw);
        }

        // ------------------------------------------------------------ cabins, the inn, the churches
        /// <summary>The ground under a rectangle (centre, its two axes and half sizes): lowest and highest of a 4 x 4 grid.</summary>
        static void MkGround(Vector3 c, Vector3 ax, Vector3 az, float hx, float hz, out float lo, out float hi)
        {
            lo = float.MaxValue; hi = float.MinValue;
            for (int i = 0; i < 4; i++)
                for (int j = 0; j < 4; j++)
                {
                    Vector3 p = c + ax * (hx * (i / 1.5f - 1f)) + az * (hz * (j / 1.5f - 1f));
                    float g = WorldGroundY(p.x, p.z); lo = Mathf.Min(lo, g); hi = Mathf.Max(hi, g);
                }
        }

        /// <summary>
        /// A house from the kit in place of the generated one: the model whose size is nearest its footprint's, turned so its porch faces
        /// the road along the footprint's own axes, stretched by at most 18 %. False (the generator builds it) when the footprint is too
        /// big, the ground falls more than 4.2 m across it, or it would stand in the road.
        /// </summary>
        /// <summary>(mtnroads 12-29) Roofs read off a photo: a kit house only where it stands within 0.9 m of the traced outline on every side (an L, or a
        /// size the kit has not, is built by the generator on the outline itself), and never the design and colour of a house within 60 m.</summary>
        static bool MkPhotoFit(Vector3 mid, float F, float D, float fill, ref int h, ref string name, ref bool farm, ref float W0, ref float D0, float lim)
        {
            if (fill < 0.85f) return false;
            (string n, float w, float d)[] kit = { ("mtn_cabin_kit_logs", 6f, 8f), ("mtn_cabin_kit_board", 8f, 10f), ("mtn_cabin_kit_aframe", 8f, 10f), ("mtn_cabin_kit_ranch", 10f, 12f), (MkFarm, 12.3f, 14.3f) };
            var fits = new List<int>();
            for (int k = 0; k < kit.Length; k++)
                if (mkModels.ContainsKey(kit[k].n) && Mathf.Abs(F - kit[k].w * Mathf.Clamp(F / kit[k].w, 1f / lim, lim)) <= 1.8f && Mathf.Abs(D - kit[k].d * Mathf.Clamp(D / kit[k].d, 1f / lim, lim)) <= 1.8f) fits.Add(k);
            if (fits.Count == 0) return false;
            for (int t = 0; t < 24; t++)
            {
                int q = unchecked(h + t * 7919) & 0x7fffffff, k = fits[(q / 19) % fits.Count]; string sign = kit[k].n + (q / 17) % 7;
                bool like = false; foreach (var (p, s) in mkPhotoHouses) if (s == sign && (p - mid).sqrMagnitude < 3600f) like = true;
                if (like && t < 23) continue;
                h = q; name = kit[k].n; W0 = kit[k].w; D0 = kit[k].d; farm = name == MkFarm; mkPhotoHouses.Add((mid, sign)); return true;
            }
            return false;
        }
        static readonly List<(Vector3, string)> mkPhotoHouses = new List<(Vector3, string)>();

        static bool MkCabin(TownBuf kb, TownBuf buf, List<Vector3> cv, List<int> ct, WorldBuilding b, Vector3 cen, Vector3 ax, Vector3 az,
                            float x0, float x1, float z0, float z1, Vector3 toRoad, int h, string zone, float halfW)
        {
            if (b.area > 230f || b.area < 34f) return false;
            // the footprint's middle and its axes: "front" = the axis that looks at the road most
            Vector3 mid = cen + ax * ((x0 + x1) * 0.5f) + az * ((z0 + z1) * 0.5f);
            bool xf = Mathf.Abs(Vector3.Dot(ax, toRoad)) >= Mathf.Abs(Vector3.Dot(az, toRoad));
            Vector3 fwd = xf ? ax : az; if (Vector3.Dot(fwd, toRoad) < 0f) fwd = -fwd;
            float F = xf ? z1 - z0 : x1 - x0, D = xf ? x1 - x0 : z1 - z0;   // across the front, and back from it
            // an L or a ragged ring: the box is bigger than the house
            float fill = Mathf.Clamp(b.area / Mathf.Max(1f, F * D), 0.4f, 1f); if (fill < 0.85f) { float k = Mathf.Sqrt(fill / 0.85f); F *= k; D *= k; }
            float A = F * D; int r = (h / 19) % 6;
            string name; float W0, D0;
            if (A < 66f) { name = "mtn_cabin_kit_logs"; W0 = 6f; D0 = 8f; }
            else if (A < 112f)
            {
                bool lakeSide = zone == "lake" || zone == "gorge";
                name = lakeSide && r == 0 ? "mtn_cabin_kit_aframe" : r <= 2 ? "mtn_cabin_kit_logs" : "mtn_cabin_kit_board";
                W0 = name == "mtn_cabin_kit_logs" ? 6f : 8f; D0 = name == "mtn_cabin_kit_logs" ? 8f : 10f;
            }
            else { name = r == 0 && A < 140f ? "mtn_cabin_kit_board" : "mtn_cabin_kit_ranch"; W0 = name == "mtn_cabin_kit_board" ? 8f : 10f; D0 = name == "mtn_cabin_kit_board" ? 10f : 12f; }
            // a big footprint: every other one the frame farmhouse, porch round its front and one side (its box with the porch: 12.3 by 14.3 m)
            bool farm = A >= 128f && (h / 29) % 2 == 0 && mkModels.ContainsKey(MkFarm); if (farm) { name = MkFarm; W0 = 12.3f; D0 = 14.3f; }
            float lim = 1.18f;
            if (worldLaid && !MkPhotoFit(mid, F, D, fill, ref h, ref name, ref farm, ref W0, ref D0, lim)) return false;
            float sx = Mathf.Clamp(F / W0, 1f / lim, lim), sz = Mathf.Clamp(D / D0, 1f / lim, lim);
            Vector3 rt = Vector3.Cross(Vector3.up, fwd);
            float hx = W0 * 0.5f * sx, hz = D0 * 0.5f * sz;
            MkGround(mid, rt, fwd, hx, hz, out float lo, out float hi);
            if (hi - lo > 6f) return false;
            foreach (float u in new[] { -hx, hx }) foreach (float w in new[] { -hz, hz })
            { Vector3 p = mid + rt * u + fwd * w; if (StageCorridor(p.x, p.z, halfW + 1.6f, out _)) return false; }
            float floorY = hi + 0.12f - Mathf.Clamp(hi - lo - 2.6f, 0f, 0.8f);   // (a steep lot: the back of the house cut into the hill)
            var m = mkModels[name];
            Vector3 at = farm ? mid + rt * (1.15f * sx) - fwd * (1.15f * sz) : mid;   // the farmhouse's origin is the middle of its walls, not of its porch
            var M = Matrix4x4.TRS(new Vector3(at.x, floorY, at.z), Quaternion.LookRotation(fwd, Vector3.up), new Vector3(sx, 1f, sz));
            string lapT = MkLapT[(h / 17) % MkLapT.Length], roofT = MkRoofT[(h / 23) % MkRoofT.Length], slateT = (h / 23) % 3 == 0 ? "sbrown" : null;
            string pineT = new[] { null, "silver", "barn", "dark", "green" }[(h / 17) % 5], logT = new[] { null, "dark", "silver" }[(h / 17) % 3];
            if (farm) lapT = new[] { "white", "white", "cream", "white", "yellow", "white", "sage" }[(h / 17) % 7];
            if (worldLaid && !string.IsNullOrEmpty(b.roof)) { roofT = MkRoofOf(b.roof); slateT = b.roof == "mkr:Shingle@sbrown" ? "sbrown" : b.roof == "mkr:Shingle@slate" ? "slate" : null; }
            string Mat(string k)
            {
                switch (k)
                {
                    case "COLLISION": case "GlassCover": return null;
                    case "Clapboard": return "mk:Clapboard@" + lapT;
                    case "Pine": return "mk:Pine" + (pineT != null ? "@" + pineT : "");
                    case "Logs": return "mk:Logs" + (logT != null ? "@" + logT : "");
                    case "GreenRoof": return "mk:GreenRoof@" + roofT;
                    case "Shingle": return "mk:Shingle" + (slateT != null ? "@" + slateT : "");
                    case "GreySeal": case "Charcoal": return "mk:Charcoal";
                    case "Stone": return "stone";
                }
                return "mk:" + k;
            }
            MkAdd(kb, m.S("LOD" + MkLod(b.dist)), M, Mat);
            MkCollide(cv, ct, m, M);
            if (TnOn && (farm || (h / 37) % 10 < 7)) TnPorchLamp(buf, m, M);   // (12-22) somebody is home: the lamp at the front door
            // stone down to the ground on the low sides, all round
            Vector3 c0 = mid - rt * hx + fwd * hz, c1 = mid + rt * hx + fwd * hz;
            if (lo < floorY - 0.76f)
            {
                // (seen from the front, left to right is -rt to +rt: the quad's outside is to the left of travel, as the town's walls)
                MkSkirtRing(buf, new[] { mid + rt * hx + fwd * hz, mid - rt * hx + fwd * hz, mid - rt * hx - fwd * hz, mid + rt * hx - fwd * hz }, floorY - 0.78f, lo - 0.4f);
                MkCellar(buf, new[] { mid + rt * hx + fwd * hz, mid - rt * hx + fwd * hz, mid - rt * hx - fwd * hz, mid + rt * hx - fwd * hz }, floorY - 0.78f, mid + fwd * hz + rt * (farm ? 1.15f * sx : 0f), h);
            }
            Vector3 front = Vector3.Lerp(c0, c1, 0.5f); front.y = floorY;
            if (farm) MkSteps(buf, front + rt * (1.15f * sx) + Vector3.up * 0.68f, rt, fwd, floorY + 0.68f, 1.9f, halfW, "mkm:Deck", "mkm:Pearl");
            else MkSteps(buf, front, rt, fwd, floorY, 1.5f, halfW, "mkm:Deck", "mkm:Wood");
            if (farm) Log($"  farmhouse at st {b.st:0}, {b.dist:0} m off on side {b.side}, floor {floorY + 0.68f:0.0}, ground {lo:0.0}-{hi:0.0}");
            MkCount(name); mkCabins++;
            return true;
        }

        /// <summary>Four stone sides between two levels round a ring given counter-clockwise from above.</summary>
        static void MkSkirtRing(TownBuf buf, Vector3[] r, float top, float foot)
        {
            for (int i = 0; i < r.Length; i++)
            {
                Vector3 p = r[i], q = r[(i + 1) % r.Length];
                Vector3 e = q - p; e.y = 0f; float L = e.magnitude; if (L < 0.05f) continue;
                Vector3 mid = (p + q) * 0.5f, cen = Vector3.zero; foreach (var x in r) cen += x; cen /= r.Length;
                Vector3 outW = mid - cen; outW.y = 0f; Vector3 left = new Vector3(-e.z, 0, e.x);
                if (Vector3.Dot(left, outW) < 0f) { var t = p; p = q; q = t; }   // the town's rule: a wall's outside is to the left of travel
                // (the town's own fieldstone, big and irregular, as every other footing: the kit's small even courses read as concrete block)
                buf.Quad("stone", new Vector3(p.x, foot, p.z), new Vector3(p.x, top, p.z), new Vector3(q.x, top, q.z), new Vector3(q.x, foot, q.z),
                         new Vector2(0, foot * 0.5f), new Vector2(0, top * 0.5f), new Vector2(L * 0.5f, top * 0.5f), new Vector2(L * 0.5f, foot * 0.5f));
            }
            mkSkirts++;
        }

        /// <summary>
        /// A house on a steep lot: where its stone stands 2.3 m or more out of the ground it is a cellar storey, with windows and one door in it
        /// (it was up to five metres of blank stone). None where the front steps come down (<paramref name="steps"/>).
        /// </summary>
        static void MkCellar(TownBuf buf, Vector3[] r, float top, Vector3 steps, int seed)
        {
            bool was = mkWalls, door = false; mkWalls = true; Vector3 cen = Vector3.zero; foreach (var x in r) cen += x; cen /= r.Length;
            for (int i = 0; i < r.Length; i++)
            {
                Vector3 p = r[i], q = r[(i + 1) % r.Length], e = q - p; e.y = 0f; float L = e.magnitude; if (L < 3f) continue;
                Vector3 outN = new Vector3(-e.z, 0, e.x) / L; if (Vector3.Dot(outN, (p + q) * 0.5f - cen) < 0f) { var t = p; p = q; q = t; e = -e; outN = -outN; }
                Vector3 dir = e / L; int nb = Mathf.Max(1, Mathf.FloorToInt((L - 0.8f) / 3.1f));
                for (int k = 0; k < nb; k++)
                {
                    float s = 0.4f + (L - 0.8f) * (k + 0.5f) / nb; Vector3 at = new Vector3(p.x, 0, p.z) + dir * s; Vector3 ds = at - steps; ds.y = 0f; if (ds.magnitude < 2.1f) continue;
                    float g = float.MinValue; foreach (float o in new[] { 0.3f, 1.2f }) foreach (float w in new[] { -0.6f, 0.6f }) { Vector3 x = at + outN * o + dir * w; g = Mathf.Max(g, DrapeY(x.x, x.z)); }
                    if (top - g < 2.3f) continue;
                    float yB = top - 2.6f;   // the cellar's own floor
                    if (!door && Mathf.Abs(g - yB) < 0.4f)
                    {
                        Vector3 b = new Vector3(at.x, g + 0.03f, at.z) + outN * 0.03f, w = dir * 0.47f, up = Vector3.up * 2.05f; MsDoor(buf, b - w, b - w + up, b + w + up, b + w, 0.94f, 2.05f, 2);
                        CasingBoard(buf, "mkm:Pearl", b - dir * 0.56f, b - w, 2.1f, outN, 0.03f); CasingBoard(buf, "mkm:Pearl", b + w, b + dir * 0.56f, 2.1f, outN, 0.03f);
                        TrimBox(buf, "mkm:Pearl", b - dir * 0.6f + Vector3.up * 2.08f, b + dir * 0.6f + Vector3.up * 2.08f, outN, 0.12f, 0.045f); door = true; continue;
                    }
                    if ((Hash(k * 2.3f + i, seed % 7919) / 11) % 4 == 0) continue;
                    Town3FlushWindow(buf, new Vector3(at.x, Mathf.Max(yB + 0.95f, g + 0.5f), at.z), outN, 0.9f, Mathf.Min(1.25f, top - 0.25f - Mathf.Max(yB + 0.95f, g + 0.5f)), "mkm:Pearl", (seed / 7) % 3);
                }
            }
            mkWalls = was; mkCellars++;
        }
        static int mkCellars;

        /// <summary>The inn or a church on its footprint: its front along the footprint's long side (the inn) or its gable end (a church),
        /// toward the road's nearer side.</summary>
        static bool MkLandmark(TownBuf kb, TownBuf buf, List<Vector3> cv, List<int> ct, string role, WorldBuilding b, Vector3 cen, Vector3 ax, Vector3 az,
                               float x0, float x1, float z0, float z1, Vector3 toRoad, float halfW)
        {
            bool inn = role == "inn";
            var m = mkModels[inn ? "lure_inn" : "batcave_church"];
            Vector3 mid = cen + ax * ((x0 + x1) * 0.5f) + az * ((z0 + z1) * 0.5f);
            bool xLong = x1 - x0 >= z1 - z0; Vector3 lng = xLong ? ax : az, sht = xLong ? az : ax;
            float L = Mathf.Max(x1 - x0, z1 - z0), S = Mathf.Min(x1 - x0, z1 - z0);
            Vector3 fwd = inn ? sht : lng;
            // which way: the end whose front stands nearer the race road, else the way the map says
            float Near(Vector3 d) { Vector3 p = mid + d * ((inn ? S : L) * 0.5f + 4f); float best = float.MaxValue; if (world.stage == StagePrefix) foreach (var w in stageWp) best = Mathf.Min(best, (new Vector2(w.x - p.x, w.z - p.z)).sqrMagnitude); else best = -Vector3.Dot(d, toRoad); return best; }
            if (Near(-fwd) < Near(fwd)) fwd = -fwd;
            Vector3 rt = Vector3.Cross(Vector3.up, fwd);
            float hx = m.b.size.x * 0.5f, hz = m.b.size.z * 0.5f;
            MkGround(mid, rt, fwd, hx * 0.96f, hz * 0.96f, out float lo, out float hi);
            if (hi - lo > 6f) return false;
            foreach (float u in new[] { -hx, hx }) foreach (float w in new[] { -hz, hz })
            { Vector3 p = mid + rt * u + fwd * w; if (StageCorridor(p.x, p.z, halfW + 2f, out _)) return false; }
            float floorY = hi + 0.15f;
            var M = Matrix4x4.TRS(new Vector3(mid.x, floorY, mid.z) - rt * 0f, Quaternion.LookRotation(fwd, Vector3.up), Vector3.one);
            string Mat(string k) => k == "COLLISION" || k == "GlassCover" ? null : k == "GreySeal" || k == "Charcoal" ? "mk:Charcoal" : k == "Stone" ? "stone" : "mk:" + k;
            MkAdd(kb, m.S("LOD" + MkLod(b.dist, true)), M, Mat);
            MkCollide(cv, ct, m, M);
            if (TnOn && !inn) TnPorchLamp(buf, m, M);
            // (12-22) the inn's arcade and its balcony have a lamp in every other bay (its ceilings are at 3.70 and 7.01 m)
            if (TnOn && inn) { for (int k = 0; k < 10; k++) TnHung(buf, M, new Vector3(-19.8f + 4.4f * k, 3.70f, 11.6f)); for (int k = 0; k < 4; k++) TnHung(buf, M, new Vector3(-9.6f + 6.4f * k, 7.01f, 11.6f)); }
            if (lo < floorY - 0.72f)
            {
                // the plan the stone stands on: the church is a box, the inn a front range with two wings behind it
                if (!inn) MkSkirtRing(buf, new[] { P(5.74f, 11.44f), P(-5.74f, 11.44f), P(-5.74f, -11.44f), P(5.74f, -11.44f) }, floorY - 0.78f, lo - 0.4f);
                else MkSkirtRing(buf, new[] { P(31.2f, 9.95f), P(-31.2f, 9.95f), P(-31.2f, -16.05f), P(31.2f, -16.05f) }, floorY - 0.78f, lo - 0.4f);
                Vector3 P(float u, float w) => mid + rt * u + fwd * w;
            }
            MkCount(m.name); if (inn) mkInns++; else mkChurches++;
            return true;
        }

        // ------------------------------------------------------------ openings in the generator's walls
        /// <summary>The kit's sash sheet (3 x 2 windows, 0.67 wide to high) or a door in an opening the generator cut; true when it drew it.
        /// A wide opening takes two sashes side by side. Which window of the six comes from its place; which are lit, from the hour (PSX/Lit).</summary>
        static bool MkOpening(TownBuf buf, char kind, Vector3 p00, Vector3 p01, Vector3 p11, Vector3 p10, float w, float hgt, int style)
        {
            if (kind != 'w' && kind != 'd') return false;
            int h = Hash(p00.x * 1.37f + p00.y * 5.1f, p00.z * 1.91f + style);
            if (kind == 'd')
            {
                string door = style == 0 ? "mk:Entry0" : style == 1 ? "mk:Door" : style == 2 ? "mk:Entry2" : (h / 3) % 2 == 0 ? "mk:Entry0" : "mk:Door";
                buf.Quad(door, p00, p01, p11, p10, new Vector2(0.004f, 0.002f), new Vector2(0.004f, 0.998f), new Vector2(0.996f, 0.998f), new Vector2(0.996f, 0.002f));
                return true;
            }
            int n = w / Mathf.Max(0.1f, hgt) > 1.0f ? 2 : 1;
            // a building's windows are one kind of sash (its column of the sheet: bars), the curtains and blinds change
            for (int k = 0; k < n; k++)
            {
                int hh = h / (7 + 4 * k), row = (hh / 5) % 2, col = style % 3; if ((hh / 11) % 4 == 0) col = (col + 1) % 3;
                float u0 = (col + 0.012f) / 3f, u1 = (col + 0.988f) / 3f, v0 = row * 0.5f + 0.006f, v1 = row * 0.5f + 0.494f;
                Vector3 a0 = Vector3.Lerp(p00, p10, k / (float)n), a1 = Vector3.Lerp(p01, p11, k / (float)n), b1 = Vector3.Lerp(p01, p11, (k + 1) / (float)n), b0 = Vector3.Lerp(p00, p10, (k + 1) / (float)n);
                buf.Quad("mk:EMIT_windows", a0, a1, b1, b0, new Vector2(u0, v0), new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, v0));
                mkSashes++;
            }
            return true;
        }

        /// <summary>
        /// A SHOPFRONT the generator still makes (offices, long mixed fronts), built from the kit's art in place of the one painted panel:
        /// a panelled bulkhead, displays set 0.3 m back behind real mullions, a transom row, a door in its own frame.
        /// a = the wall's start, along dir; the opening s0..s1 x y0..y1.
        /// </summary>
        static void MkShopfront(TownBuf buf, Vector3 a, Vector3 dir, Vector3 outN, float s0, float s1, float y0, float y1, string T, int h)
        {
            Vector3 P(float s, float y, float o) => new Vector3(a.x + dir.x * s + outN.x * o, y, a.z + dir.z * s + outN.z * o);
            string F = new[] { "mkm:Teal", "mkm:Oxide", "mkm:Graphite", "mkm:Teal@navy", "mkm:Teal@forest" }[(h / 29) % 5];
            void Bar(float a0, float a1, float b0, float b1, float d0, float d1) => buf.Box(F, P((a0 + a1) * 0.5f, (b0 + b1) * 0.5f, (d0 + d1) * 0.5f), dir, Vector3.up, outN, (a1 - a0) * 0.5f, (b1 - b0) * 0.5f, Mathf.Abs(d1 - d0) * 0.5f);
            float W = s1 - s0, top = y1 - 0.02f, trH = top - y0 > 2.5f ? 0.42f : 0f, head = top - trH, bulk = y0 + 0.58f;
            int doors = W >= 3.4f ? Mathf.Max(1, Mathf.RoundToInt(W / 7.5f)) : 0; const float dw = 1.0f;
            var cuts = new List<Vector2>();   // the display runs between the doors
            float prev = s0; var doorAt = new List<float>();
            for (int k = 0; k < doors; k++) { float c = s0 + W * (k + 0.5f) / doors; if (!mkOnPorch && MkDoorRoom(P(c, y0, 0f), outN, y0) < 0) { mkNoDoor++; continue; } doorAt.Add(c); cuts.Add(new Vector2(prev, c - dw * 0.5f - 0.06f)); prev = c + dw * 0.5f + 0.06f; }
            cuts.Add(new Vector2(prev, s1)); doors = doorAt.Count;
            // (12-23) one trade a shop: a door with the windows on both its sides; the next door another one. A building's side window shows what its front sells
            var trades = new int[Mathf.Max(1, doors)];
            for (int k = 0; k < trades.Length; k++)
            {
                Vector3 at = P(doors > 0 ? doorAt[k] : (s0 + s1) * 0.5f, y0, 0f); bool more = doors > 1 || mkGenTrade < 0; trades[k] = more ? MkNewTrade(at, h + 37 * k) : mkGenTrade; mkShops.Add((at, trades[k])); if (mkGenTrade < 0) mkGenTrade = trades[k];
            }
            int qi = (h / 37) % 2, cutNo = -1;
            foreach (var r in cuts)
            {
                cutNo++;
                float rw = r.y - r.x; if (rw < 0.35f) continue;
                int np = Mathf.Max(1, Mathf.RoundToInt(rw / 2.6f));
                // the bulkhead with its panel, the sill on it
                buf.Box("mkm:Wood", P((r.x + r.y) * 0.5f, (y0 + bulk) * 0.5f, -0.12f), dir, Vector3.up, outN, rw * 0.5f, (bulk - y0) * 0.5f, 0.03f);
                Bar(r.x, r.y, y0, y0 + 0.1f, -0.12f, -0.05f); Bar(r.x, r.y, bulk - 0.05f, bulk + 0.03f, -0.14f, -0.01f);
                Bar(r.x, r.y, head - 0.05f, head + 0.04f, -0.13f, -0.04f); Bar(r.x, r.y, top - 0.05f, top, -0.13f, -0.04f);
                for (int k = 0; k < np; k++)
                {
                    float p0 = Mathf.Lerp(r.x, r.y, k / (float)np), p1 = Mathf.Lerp(r.x, r.y, (k + 1) / (float)np), gw = p1 - p0, gh = head - bulk;
                    int shopK = Mathf.Clamp(cutNo - 1 + (k + 0.5f > np * 0.5f ? 1 : 0), 0, trades.Length - 1), tr = trades[cutNo == 0 ? 0 : shopK], q = MkQx[tr] + 2 * MkQy[tr] + 4 * (qi++ % 2); string sheet = q < 4 ? "mk:EMIT_display" : "mk:EMIT_display_R"; float qx = (q % 2) * 0.5f, qy = ((q / 2) % 2) * 0.5f;
                    // (R3) a cell is 3.9 m of shop wide and 1.95 m high: the window shows as much of it as it is wide and high, so the goods keep
                    // their real size; which part, from the window's own number
                    float uu = Mathf.Min(0.49f, 0.5f * gw / 3.9f), vu = Mathf.Min(0.49f, 0.5f * gh / 1.95f);
                    float u0 = qx + 0.004f + (0.492f - uu) * (((h / 53 + k * 7 + q * 3) % 11) / 10f), u1 = u0 + uu, v0 = qy + 0.004f + (0.492f - vu) * 0.35f, v1 = v0 + vu;
                    buf.Quad(sheet, P(p0, bulk, -0.30f), P(p0, head, -0.30f), P(p1, head, -0.30f), P(p1, bulk, -0.30f), new Vector2(u0, v0), new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, v0));
                    if (trH > 0f) buf.Quad("mk:Transom", P(p0, head, -0.11f), P(p0, top, -0.11f), P(p1, top, -0.11f), P(p1, head, -0.11f), new Vector2(0.01f, 0.01f), new Vector2(0.01f, 0.99f), new Vector2(0.99f, 0.99f), new Vector2(0.99f, 0.01f));
                    Bar(p0 - (k == 0 ? 0f : 0.03f), p0 + 0.05f, bulk, top, -0.13f, -0.03f); if (k == np - 1) Bar(p1 - 0.05f, p1, bulk, top, -0.13f, -0.03f);
                    if (gw > 1.9f) Bar((p0 + p1) * 0.5f - 0.02f, (p0 + p1) * 0.5f + 0.02f, bulk, head, -0.12f, -0.06f);
                }
                // the returns from the glass back to the display
                foreach (float s in new[] { r.x, r.y }) buf.Box("mkm:Return", P(s, (bulk + head) * 0.5f, -0.21f), dir, Vector3.up, outN, 0.015f, (head - bulk) * 0.5f, 0.09f);
                buf.Box("mkm:Return", P((r.x + r.y) * 0.5f, head, -0.21f), dir, Vector3.up, outN, rw * 0.5f, 0.015f, 0.09f);
            }
            foreach (float c in doorAt)
            {
                float d0 = c - dw * 0.5f, d1 = c + dw * 0.5f, dt = Mathf.Min(y0 + 2.12f, head);
                buf.Quad((h / 43) % 2 == 0 ? "mk:Entry3" : "mk:Entry2", P(d0, y0, -0.16f), P(d0, dt, -0.16f), P(d1, dt, -0.16f), P(d1, y0, -0.16f), new Vector2(0.004f, 0.002f), new Vector2(0.004f, 0.998f), new Vector2(0.996f, 0.998f), new Vector2(0.996f, 0.002f));
                mkGenDoors.Add((P(c, y0, 0f), dir, outN));
                if (TnOn) TnWall(buf, P(c, Mathf.Min(dt + 0.24f, Mathf.Max(top, dt) + 0.02f), 0.02f), dir, outN);   // (12-23: a lamp over the door; the kit's own fronts have theirs)
                Bar(d0 - 0.06f, d0, y0, top, -0.17f, -0.02f); Bar(d1, d1 + 0.06f, y0, top, -0.17f, -0.02f); Bar(d0, d1, dt, dt + 0.07f, -0.17f, -0.04f);
                if (top - dt > 0.12f) buf.Quad("mk:Transom", P(d0, dt + 0.07f, -0.11f), P(d0, top, -0.11f), P(d1, top, -0.11f), P(d1, dt + 0.07f, -0.11f), new Vector2(0.01f, 0.01f), new Vector2(0.01f, 0.99f), new Vector2(0.99f, 0.99f), new Vector2(0.99f, 0.01f));
            }
            mkGenFronts++;
        }

        static void MkCounters() { mkPhotoHouses.Clear(); mkFrontAt.Clear(); mkFronts = mkBays = mkCabins = mkInns = mkChurches = mkSkirts = mkStepRuns = mkSashes = mkGenFronts = mkOneFrom = mkOneTo = mkHid = mkRows = 0; mkHideMs = 0; mkCut = mkNoSteps = mkRaised = mkNoDoor = mkBehindRail = 0; mkTris = 0; mkUse.Clear(); mkShops.Clear(); mkBoardAt.Clear(); mkGenTrade = -1; }
        static string MkSummary()
        {
            var l = new List<string>(); foreach (var kv in mkUse) if (!kv.Key.StartsWith("own")) l.Add(kv.Key.Replace("mtn_", "").Replace("_kit", "") + " " + kv.Value);
            return $"THE KIT: {mkFronts} street fronts of {mkBays} shops, {mkCabins} cabins, {mkInns} inn, {mkChurches} churches ({string.Join(", ", l)}); {mkTris} kit triangles, {mkNoSteps} doors with no room for steps, {mkRows} rows of doors on one walk, {mkNoDoor} left out for that, {mkBehindRail} shops behind the road's rail without a street door, {mkRaised} floors raised to the ground before them; " +
                   $"{mkSkirts} stone foundations, {mkStepRuns} runs of steps, {mkSashes} sashes and {mkGenFronts} built shopfronts in generated walls, {mkCut} shops cut into the hill behind them.";
        }
    }
}
