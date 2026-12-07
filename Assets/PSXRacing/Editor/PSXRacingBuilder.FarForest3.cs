using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// FAR FOREST 3 (lure-far3 12-07; Scripts/FarForest3.cs, LAB "farforest3"). The far canopy made of the stage's
    /// OWN trees seen from above, and a treeline on the ridges that make the skyline. Built at the scene build, PC
    /// scene pass only, after the far forest (its planted species and sizes are the mix):
    ///
    ///   1. STAMPS: every species the far forest planted, in every dress, its LOW mesh with that dress's own
    ///      materials drawn from straight above (orthographic) through PSX/Lit's own albedo (_PSXIdOn 2, the tree
    ///      match's bake), 4 x 4 times a part of a texel aside: the share of each texel the crown covers and its
    ///      colour there (bare twigs stay a fine part-cover in winter, not a solid dome).
    ///   2. SHEETS: per dress a seamless 384 m x 384 m sheet (1024 px, 0.375 m a texel): a closed canopy of those
    ///      trees on a torus, each picked from the far forest's own plantings (species and size in their shares,
    ///      in patches), scaled so the median crown is 10 m; the taller crowns over the lower, each crown lit as a
    ///      dome by the sky, the gaps and the low crowns in their neighbours' shade; the floor between them the
    ///      dress's (the dark gap in leaf, the litter's grey-brown in winter, snow). Written beside the store files
    ///      (pictures of store content: Assets/StoreAssets/Gen/FarForest3, never committed), mipped, trilinear.
    ///   3. THE FAR LAND's every dress carries its sheet (_FF3Crowns, _FF3On, _FF3Mean).
    ///   4. THE TREELINE: from eyes every 200 m along the route (both ways, the chase view's field), the far DEM's
    ///      skyline point on every bearing; where it stands past the far cards (2.05 km from the route) its grid
    ///      vertex carries an upright strip facing the eyes that saw it (world-anchored; a quad each way, lit with
    ///      the land's own normal), FarForest3.LineHeightM tall from FarForest3.LineSinkM under the land, its top
    ///      a row of crowns drawn by PSX/Lit (_HorizonFringe 2), coloured from the same sheet.
    /// PSX_FF3_BUILD=0: none of it (the materials carry no sheet: the row changes nothing on that scene).
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        const string FF3Dir = "Assets/StoreAssets/Gen/FarForest3";
        static bool FF3BuildOn => System.Environment.GetEnvironmentVariable("PSX_FF3_BUILD") != "0";
        /// <summary>The far forest's first instance (BuildStageForest sets it before the far planting).</summary>
        static int ff3FarStart = -1;
        /// <summary>The horizon's root (BuildStageHorizon).</summary>
        static Transform stageHorizonRoot;
        /// <summary>The median crown's reach across (its farthest twig each side), on the sheet (m): job 1's 10 m drew
        /// crowns whose leaf mass was 5-6 m; at 13 the mass is the 8-10 m a crown is. The crowns stand
        /// <see cref="FF3SpacingM"/> apart (a closed canopy: neighbours overlap).</summary>
        const float FF3CrownM = 13f, FF3SpacingM = 8f;
        /// <summary>The treeline: no strip nearer the route than this (the far cards stand to 2.1 km).</summary>
        const float FF3LineFromRouteM = 2050f;
        /// <summary>A strip's segments along its 1.3 cells (each column's foot on the land).</summary>
        const int FF3LineSegs = 4;

        static string FF3SheetPath(int d) => FF3Dir + "/" + MeshPrefix + "FarCrowns_" + DressSuffix[d] + ".png";

        sealed class FF3Stamp { public int n; public float texM, scale; public float[] r, g, b, cov; }

        static void BuildFarForest3(List<Vector3> pts, MeshTreeKit kit, List<Vector4> inst, List<Vector2> scaleVar)
        {
            int farStart = ff3FarStart;
            ff3FarStart = -1;
            if (!FF3BuildOn || !PCContent || !FarCanopyBuild || kit == null || kit.variants == null || inst == null || scaleVar == null) return;
            if (farStart < 0 || farStart >= inst.Count) { Log("Far forest 3: no far forest planted - nothing built."); return; }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var far = scaleVar.GetRange(farStart, scaleVar.Count - farStart);
            if (!FF3MakeSheets(kit.variants, kit.leafByDress, far, MeshPrefix, out var sheets, out var means, out string info)) { Log("Far forest 3: " + info); return; }
            // ---- 3. the far land's every dress carries its sheet ---------------------------------------------
            // (fix 12-07, D9: SAVED OFF - the material holds no sheet; FarForest3Scene binds it only while the row is on)
            ff3Dressed.Clear();
            int mats = 0;
            foreach (var e in seasonEntries)
            {
                if (e == null || e.baseMat == null) continue;
                for (int d = 0; d < Seasons.DressCount; d++)
                {
                    var set = new List<Material>();
                    var m = e.variants != null && d < e.variants.Length && e.variants[d] != null ? e.variants[d] : (d == (int)Season.Fall ? e.baseMat : null);
                    if (m != null) set.Add(m);
                    if (e.oldVariants != null && d < e.oldVariants.Length && e.oldVariants[d] != null) set.Add(e.oldVariants[d]);
                    foreach (var mm in set)
                    {
                        if (!mm.HasProperty("_FF3On") || !mm.HasProperty("_HorizonCrowns") || mm.GetFloat("_Horizon") < 0.5f || mm.GetFloat("_HorizonCrowns") < 0.5f) continue;
                        if (mm.HasProperty("_HorizonFringe") && mm.GetFloat("_HorizonFringe") > 1.5f) continue;   // (a strip: below)
                        FF3Dress(mm, d, means[d]);
                        mats++;
                    }
                }
            }
            // (a far-land material no dress list carries: the fall sheet)
            int hl = HorizonLayer;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (r.gameObject.layer != hl) continue;
                foreach (var mm in r.sharedMaterials)
                {
                    if (mm == null || !mm.HasProperty("_FF3On") || mm.GetFloat("_FF3On") > 0.5f || mm.GetFloat("_Horizon") < 0.5f || mm.GetFloat("_HorizonCrowns") < 0.5f) continue;
                    if (mm.HasProperty("_HorizonFringe") && mm.GetFloat("_HorizonFringe") > 1.5f) continue;
                    FF3Dress(mm, (int)Season.Fall, means[(int)Season.Fall]);
                    mats++;
                }
            }
            // ---- 4. the treeline ------------------------------------------------------------------------------
            int strips = FF3BuildTreeline(pts, means, out var lineRends, out var lineMat, out string lineNote);
            // ---- 5. (fix 12-07, D9) the scene's switch: everything above stays OFF until the row turns it on -----
            var holder = new GameObject("FarForest3");
            if (stageHorizonRoot != null) holder.transform.SetParent(stageHorizonRoot, false);
            var fs = holder.AddComponent<FarForest3Scene>();
            fs.lines = lineRends.ToArray();
            fs.lineMat = lineMat;
            fs.mats = new Material[ff3Dressed.Count];
            fs.matDress = new int[ff3Dressed.Count];
            for (int i = 0; i < ff3Dressed.Count; i++) { fs.mats[i] = ff3Dressed[i].m; fs.matDress[i] = ff3Dressed[i].d; }
            fs.sheets = sheets;
            fs.means = means;
            fs.Apply(false, (int)Season.Fall);   // saved OFF (OnEnable re-applies the row's state at load)
            foreach (var r in lineRends) if (r != null) { r.enabled = false; r.forceRenderingOff = false; }
            foreach (var (m, _) in ff3Dressed) if (m != null) { m.SetTexture("_FF3Crowns", null); EditorUtility.SetDirty(m); }
            if (lineMat != null) { lineMat.SetTexture("_FF3Crowns", null); EditorUtility.SetDirty(lineMat); }
            Log($"Far forest 3: {info}; {mats} far-land materials dressed; treeline {strips} strips ({lineNote}); saved OFF (FarForest3Scene: {fs.lines.Length} treeline renderers disabled, {fs.mats.Length + (lineMat != null ? 1 : 0)} materials with no sheet bound); {clock.Elapsed.TotalSeconds:0.0} s in all.");
        }

        /// <summary>The far-land materials this build dressed, and each one's dress (FarForest3Scene binds their sheets).</summary>
        static readonly List<(Material m, int d)> ff3Dressed = new List<(Material m, int d)>();

        /// <summary>(tools, lure-far3) THE SHEETS AGAIN, NO SCENE BUILD: the open stage scene's own far plantings (its
        /// MeshForest: the far forest's chunks are the ones whose cards are "FarTreesB_"), the sheets re-baked into the
        /// same assets (the materials hold them by GUID) and every dressed material's mean set again.</summary>
        internal static string RebakeFarForest3Sheets(string venueId)
        {
            var mf = Object.FindAnyObjectByType<MeshForest>();
            if (mf == null || mf.variants == null || mf.instScaleVar == null || mf.chunks == null) return "no MeshForest in the scene";
            int farStart = int.MaxValue;
            foreach (var c in mf.chunks)
                if (c != null && c.cards != null && c.cards.Length > 0 && c.cards[0] != null && c.cards[0].gameObject.name.StartsWith("FarTreesB_"))
                    farStart = Mathf.Min(farStart, c.start);
            if (farStart == int.MaxValue) return "no far forest chunks";
            var far = new List<Vector2>();
            for (int i = farStart; i < mf.instScaleVar.Length; i++) far.Add(mf.instScaleVar[i]);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            if (!FF3MakeSheets(mf.variants, mf.leafByDress, far, venueId + "_", out var sheets, out var means, out string info)) return info;
            int mats = 0;
            var dress = Object.FindAnyObjectByType<SeasonDress>();
            var seen = new HashSet<Material>();
            void Set(Material m, int d)
            {
                if (m == null || !seen.Add(m) || !m.HasProperty("_FF3On") || m.GetFloat("_FF3On") < 0.5f) return;
                m.SetVector("_FF3Mean", means[d]);
                EditorUtility.SetDirty(m);
                mats++;
            }
            if (dress != null && dress.entries != null)
                foreach (var e in dress.entries)
                {
                    if (e == null) continue;
                    for (int d = 0; d < Seasons.DressCount; d++)
                    {
                        Set(e.variants != null && d < e.variants.Length ? e.variants[d] : null, d);
                        Set(e.oldVariants != null && d < e.oldVariants.Length ? e.oldVariants[d] : null, d);
                    }
                    Set(e.baseMat, (int)Season.Fall);
                }
            // (fix 12-07) the scene's switch holds the sheets and the means (the treeline's material takes them from it)
            foreach (var fsc in Object.FindObjectsByType<FarForest3Scene>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                fsc.sheets = sheets; fsc.means = means;
                if (fsc.mats != null)
                    for (int i = 0; i < fsc.mats.Length; i++)
                        if (fsc.mats[i] != null && fsc.matDress != null && i < fsc.matDress.Length) { fsc.mats[i].SetVector("_FF3Mean", means[fsc.matDress[i]]); EditorUtility.SetDirty(fsc.mats[i]); }
                fsc.Apply(FarForest3.On, SeasonDress.AppliedDress);
                EditorUtility.SetDirty(fsc);
            }
            AssetDatabase.SaveAssets();
            return $"re-baked from the scene's {far.Count} far plantings (from instance {farStart}): {info}; {mats} materials' means set; {clock.Elapsed.TotalSeconds:0.0} s";
        }

        /// <summary>Steps 1 and 2: the stamps and the sheets of the far plantings <paramref name="far"/> ((scale,
        /// variant) each), written to FF3Dir/&lt;prefix&gt;FarCrowns_&lt;Dress&gt;.png and imported.</summary>
        static bool FF3MakeSheets(MeshForest.Variant[] variants, Material[] leafByDress, List<Vector2> far, string prefix,
                                  out Texture2D[] sheets, out Vector4[] means, out string info)
        {
            sheets = new Texture2D[Seasons.DressCount];
            means = new Vector4[Seasons.DressCount];
            var clock = System.Diagnostics.Stopwatch.StartNew();
            // ---- the mix: the far forest's own plantings ------------------------------------------------------
            var reach = new Dictionary<int, float>();
            var picks = new List<Vector2>();   // (scale, variant) of every far planting
            var diam = new List<float>();
            int conifers = 0;
            foreach (var sv in far)
            {
                int vi = Mathf.RoundToInt(sv.y);
                if (vi < 0 || vi >= variants.Length || variants[vi] == null || variants[vi].lods == null || variants[vi].lods[2] == null) continue;
                if (!reach.TryGetValue(vi, out float rr)) reach[vi] = rr = FF3Reach(variants[vi]);
                if (rr < 0.3f) continue;
                picks.Add(sv);
                diam.Add(2f * rr * sv.x);
                if (variants[vi].conifer) conifers++;
            }
            if (picks.Count == 0) { info = "the far forest has no mesh trees - nothing built"; return false; }
            diam.Sort();
            float norm = FF3CrownM / Mathf.Max(0.5f, diam[diam.Count / 2]);
            // each species' stamp scale: its median size on the sheet
            var scaleOf = new Dictionary<int, float>();
            {
                var by = new Dictionary<int, List<float>>();
                foreach (var p in picks) { int vi = Mathf.RoundToInt(p.y); if (!by.TryGetValue(vi, out var l)) by[vi] = l = new List<float>(); l.Add(p.x * norm); }
                foreach (var kv in by) { kv.Value.Sort(); scaleOf[kv.Key] = kv.Value[kv.Value.Count / 2]; }
            }
            float texM = FarForest3.TileM / FarForest3.SheetPx;
            // ---- 1. the stamps: every species, every dress, from straight above --------------------------------
            if (psxLit == null) psxLit = Shader.Find("PSX/Lit");
            Directory.CreateDirectory(FF3Dir);
            var stamps = new Dictionary<long, FF3Stamp>();
            var bareKeys = new HashSet<long>();
            var camGo = new GameObject("FarForest3BakeCam") { hideFlags = HideFlags.HideAndDontSave };
            var cam = camGo.AddComponent<Camera>();
            cam.enabled = false; cam.orthographic = true; cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f); cam.cullingMask = 1 << TMLayer;
            cam.allowHDR = false; cam.allowMSAA = false;
            int renders = 0;
            try
            {
                foreach (var kv in scaleOf)
                {
                    var v = variants[kv.Key];
                    bool anyLeafSub = false;
                    if (v.leafSub != null) foreach (bool b in v.leafSub) anyLeafSub |= b;
                    for (int d = 0; d < Seasons.DressCount; d++)
                    {
                        Material leaf = v.leafDress != null && v.leafDress.Length == 5 ? v.leafDress[d]
                                      : leafByDress != null && d < leafByDress.Length ? leafByDress[d] : null;
                        bool bare = anyLeafSub && leaf == null;
                        Shader.SetGlobalFloat("_PSXSnowCover", d == Seasons.DressSnow && ConiferSnow.x > 0f ? 2f : 0f);
                        var st = FF3BakeStamp(cam, v, anyLeafSub ? leaf : null, kv.Value, reach[kv.Key], texM, bare, ref renders);
                        Shader.SetGlobalFloat("_PSXSnowCover", 0f);
                        if (st != null) stamps[((long)kv.Key << 8) | (long)d] = st;
                        if (bare) bareKeys.Add(((long)kv.Key << 8) | (long)d);
                    }
                }
            }
            finally
            {
                Shader.SetGlobalFloat("_PSXIdOn", 0f);
                Object.DestroyImmediate(camGo);
            }
            // A LEAFLESS CROWN FROM AFAR (job 2's sheet: the LOW mesh's bare limbs from above were a few dots and squares
            // over the litter - at 2-9 km a flat brown): the crown is still there, a grey-brown mass of twigs - the
            // species' own crown outline (its fall leaf mass) at a little over half cover, in its own twigs' colour
            // (the bare stamp's mean), so the winter wood keeps the leafed seasons' crowns and gaps, the evergreens dark.
            int synth = 0;
            foreach (var key in bareKeys)
            {
                long fallKey = (key & ~0xffL) | (long)Season.Fall;
                if (!stamps.TryGetValue(fallKey, out var lf) || bareKeys.Contains(fallKey)) continue;
                stamps.TryGetValue(key, out var bs);
                double sr = 0, sg = 0, sb = 0, sw = 0;
                if (bs != null) for (int i = 0; i < bs.cov.Length; i++) { sr += bs.r[i] * bs.cov[i]; sg += bs.g[i] * bs.cov[i]; sb += bs.b[i] * bs.cov[i]; sw += bs.cov[i]; }
                float tr = sw > 1e-3 ? (float)(sr / sw) : 0.060f, tg = sw > 1e-3 ? (float)(sg / sw) : 0.050f, tb = sw > 1e-3 ? (float)(sb / sw) : 0.042f;
                // (fix 12-07, D6: job 4's leafless crown was the solid outline at 58 % in the bark's own dark colour, domed
                // and ringed by its neighbours' shade - from afar a dark cobble mosaic) A LEAFLESS CROWN FROM AFAR IS A
                // TWIG HAZE: grey-brown (the bark's hue half greyed, lighter than the bark: the fine twigs catch the sky),
                // about half cover at its middle thinning to nothing at its rim (no edge to read as a stone), uneven twig
                // by twig, so the litter shows through it and the evergreens stand out as the dark specks.
                float tl = 0.2126f * tr + 0.7152f * tg + 0.0722f * tb;
                float lift = Mathf.Clamp(0.085f / Mathf.Max(1e-3f, tl), 0.8f, 3f);
                float gr = Mathf.Lerp(tr, tl, 0.5f) * lift, gg = Mathf.Lerp(tg, tl, 0.5f) * lift, gb = Mathf.Lerp(tb, tl, 0.5f) * lift;
                var ns = new FF3Stamp { n = lf.n, texM = lf.texM, scale = lf.scale, r = new float[lf.cov.Length], g = new float[lf.cov.Length], b = new float[lf.cov.Length], cov = new float[lf.cov.Length] };
                float c0 = (lf.n - 1) * 0.5f, rmax = 1f;
                for (int i = 0; i < lf.cov.Length; i++)
                    if (lf.cov[i] > 0.05f) rmax = Mathf.Max(rmax, Mathf.Sqrt((i % lf.n - c0) * (i % lf.n - c0) + (i / lf.n - c0) * (i / lf.n - c0)));
                for (int i = 0; i < lf.cov.Length; i++)
                {
                    float ex = i % lf.n - c0, ez = i / lf.n - c0;
                    float rr = Mathf.Sqrt(ex * ex + ez * ez) / rmax;
                    float body = Mathf.Sqrt(Mathf.Clamp01(1f - rr * rr));
                    float grain = 0.55f + 0.9f * FF3Rand(i % lf.n, i / lf.n, 77 + (int)(key >> 8));
                    float j = 0.85f + 0.3f * TMNoise(i % lf.n, i / lf.n);
                    ns.r[i] = gr * j; ns.g[i] = gg * j; ns.b[i] = gb * j;
                    // (f1: 0.12 + 0.42 x body read as a featureless haze from afar - smooth share 79 %, fine texture 3.1
                    // against the real 7.8: denser twigs, each tree its own shade below)
                    ns.cov[i] = Mathf.Clamp01(Mathf.Min(1f, lf.cov[i] * 1.5f) * (0.22f + 0.50f * body) * grain);
                }
                stamps[key] = ns;
                synth++;
            }
            float tStamps = (float)clock.Elapsed.TotalSeconds;
            // ---- 2. the sheets --------------------------------------------------------------------------------
            var trees = FF3Plant(picks, scaleOf.Keys, norm, variants, reach);
            var lines = new System.Text.StringBuilder();
            // (fix 12-07, D12) each species' share on the sheet against its share of the far forest's plantings
            {
                var nP = new SortedDictionary<int, int>(); var nT = new SortedDictionary<int, int>();
                foreach (var p in picks) { int vi = Mathf.RoundToInt(p.y); nP.TryGetValue(vi, out int c); nP[vi] = c + 1; }
                foreach (var t in trees) { nT.TryGetValue(t.vi, out int c); nT[t.vi] = c + 1; }
                lines.Append("\n  species share, planted | on the sheet:");
                foreach (var kv in nP)
                {
                    nT.TryGetValue(kv.Key, out int ct);
                    lines.Append($" {(variants[kv.Key].conifer ? "c" : "b")}{kv.Key} {100f * kv.Value / picks.Count:0.0}|{100f * ct / Mathf.Max(1, trees.Count):0.0}");
                }
            }
            string Path0(int d) => FF3Dir + "/" + prefix + "FarCrowns_" + DressSuffix[d] + ".png";
            for (int d = 0; d < Seasons.DressCount; d++)
            {
                var px = FF3Compose(trees, stamps, d, variants, out Vector3 meanLin, out float cover);
                means[d] = new Vector4(meanLin.x, meanLin.y, meanLin.z, cover);
                var tex = new Texture2D(FarForest3.SheetPx, FarForest3.SheetPx, TextureFormat.RGBA32, false);
                tex.SetPixels32(px); tex.Apply();
                File.WriteAllBytes(Path.Combine(Directory.GetParent(Application.dataPath).FullName, Path0(d)), tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                lines.Append($"\n  {DressSuffix[d]}: crown cover {cover * 100f:0} %, mean albedo (linear) {meanLin.x * 2f:0.000} {meanLin.y * 2f:0.000} {meanLin.z * 2f:0.000}");
            }
            AssetDatabase.Refresh();
            for (int d = 0; d < Seasons.DressCount; d++)
            {
                string path = Path0(d);
                var imp = AssetImporter.GetAtPath(path) as TextureImporter;
                if (imp != null)
                {
                    imp.textureType = TextureImporterType.Default; imp.sRGBTexture = true; imp.mipmapEnabled = true;
                    imp.mipmapFilter = TextureImporterMipFilter.BoxFilter; imp.filterMode = FilterMode.Trilinear; imp.anisoLevel = 8;
                    imp.wrapMode = TextureWrapMode.Repeat; imp.maxTextureSize = FarForest3.SheetPx; imp.alphaSource = TextureImporterAlphaSource.None;
                    imp.textureCompression = TextureImporterCompression.Compressed; imp.mipMapBias = 0f; imp.isReadable = false;
                    imp.SaveAndReimport();
                }
                sheets[d] = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }
            info = $"{picks.Count} far plantings ({reach.Count} species, {conifers} conifers = {100f * conifers / picks.Count:0.0} %), crowns x{norm:0.00} " +
                   $"to a median {FF3CrownM:0} m across; {stamps.Count} stamps ({renders} draws) in {tStamps:0.0} s; {trees.Count} crowns a sheet, " +
                   $"{FarForest3.SheetPx} px over {FarForest3.TileM:0} m ({texM:0.000} m a texel); sheets in {clock.Elapsed.TotalSeconds:0.0} s{lines}";
            return true;
        }

        /// <summary>A far-land material takes dress <paramref name="d"/>'s sheet - bound by FarForest3Scene only while the
        /// row is on (fix 12-07, D9): saved with no texture in _FF3Crowns.</summary>
        static void FF3Dress(Material m, int d, Vector4 mean)
        {
            m.SetTexture("_FF3Crowns", null);
            m.SetFloat("_FF3On", 1f);
            m.SetVector("_FF3Mean", mean);
            ff3Dressed.Add((m, d));
            EditorUtility.SetDirty(m);
        }

        /// <summary>The farthest any vertex of the LOW mesh stands from the trunk's axis (m, at scale 1).</summary>
        static float FF3Reach(MeshForest.Variant v)
        {
            float reach = 0f;
            var m = v.lods[2];
            for (int s = 0; s < m.subMeshCount; s++)
            {
                if (!TreeKit.Read(m, s, out var verts, out var tris)) continue;
                foreach (int i in tris)
                {
                    var q = v.pre.MultiplyPoint3x4(verts[i]);
                    reach = Mathf.Max(reach, Mathf.Sqrt(q.x * q.x + q.z * q.z));
                }
            }
            return reach;
        }

        /// <summary>One species in one dress from straight above at <paramref name="scale"/>, a texel
        /// <paramref name="texM"/> metres: per texel the share the tree covers (4 x 4 draws a part of a texel aside)
        /// and its LINEAR albedo there (x 0.5, as PSX/Lit's _PSXIdOn 2 writes it).</summary>
        static FF3Stamp FF3BakeStamp(Camera cam, MeshForest.Variant v, Material leaf, float scale, float reach, float texM, bool bare, ref int renders)
        {
            float R = reach * scale * 1.04f + texM;
            int n = Mathf.Clamp(2 * Mathf.CeilToInt(R / texM), 8, 256);
            R = n * texM * 0.5f;
            var mesh = v.lods[2];
            var basePos = new Vector3(0f, 7000f, 0f);
            var matrix = Matrix4x4.Translate(basePos) * Matrix4x4.Scale(Vector3.one * scale) * v.pre;
            float top = v.height * scale + 5f;
            var rt = RenderTexture.GetTemporary(n, n, 24, RenderTextureFormat.ARGB32);
            var read = new Texture2D(n, n, TextureFormat.RGBA32, false);
            var st = new FF3Stamp { n = n, texM = texM, scale = scale, r = new float[n * n], g = new float[n * n], b = new float[n * n], cov = new float[n * n] };
            var cnt = new int[n * n];
            int subs = Mathf.Min(mesh.subMeshCount, v.mats != null ? v.mats.Length : 0);
            const int J = 4;
            try
            {
                cam.orthographicSize = R; cam.aspect = 1f;
                cam.nearClipPlane = 0.5f; cam.farClipPlane = top + 20f;
                for (int jy = 0; jy < J; jy++)
                    for (int jx = 0; jx < J; jx++)
                    {
                        var off = new Vector3(((jx + 0.5f) / J - 0.5f) * texM, 0f, ((jy + 0.5f) / J - 0.5f) * texM);
                        cam.transform.SetPositionAndRotation(basePos + new Vector3(0f, top + 10f, 0f) + off, Quaternion.Euler(90f, 0f, 0f));
                        for (int s = 0; s < subs; s++)
                        {
                            var mat = v.leafSub != null && s < v.leafSub.Length && v.leafSub[s] ? leaf : v.mats[s];
                            if (mat == null) continue;
                            var rp = new RenderParams(mat) { camera = cam, layer = TMLayer, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
                            Graphics.RenderMesh(rp, mesh, s, matrix);
                        }
                        Shader.SetGlobalFloat("_PSXIdOn", 2f);
                        var request = new RenderPipeline.StandardRequest { destination = rt };
                        if (!RenderPipeline.SupportsRenderRequest(cam, request)) { Log("WARN: far forest 3: no render request on this pipeline"); return null; }
                        RenderPipeline.SubmitRenderRequest(cam, request);
                        Shader.SetGlobalFloat("_PSXIdOn", 0f);
                        renders++;
                        var prev = RenderTexture.active;
                        RenderTexture.active = rt;
                        read.ReadPixels(new Rect(0, 0, n, n), 0, 0);
                        read.Apply();
                        RenderTexture.active = prev;
                        var got = read.GetPixels32();
                        for (int i = 0; i < got.Length; i++)
                        {
                            if (got[i].a < 128) continue;
                            st.r[i] += Mathf.GammaToLinearSpace(got[i].r / 255f);
                            st.g[i] += Mathf.GammaToLinearSpace(got[i].g / 255f);
                            st.b[i] += Mathf.GammaToLinearSpace(got[i].b / 255f);
                            cnt[i]++;
                        }
                    }
            }
            finally
            {
                Shader.SetGlobalFloat("_PSXIdOn", 0f);
                RenderTexture.ReleaseTemporary(rt);
                Object.DestroyImmediate(read);
            }
            int any = 0;
            for (int i = 0; i < n * n; i++)
            {
                if (cnt[i] == 0) continue;
                st.r[i] /= cnt[i]; st.g[i] /= cnt[i]; st.b[i] /= cnt[i];
                st.cov[i] = cnt[i] / (float)(J * J);
                any++;
            }
            if (any == 0) return null;
            // THE CROWN'S MASS (job 1: the LOW mesh's alpha-cut leaf cards from straight above covered 29-31 % of the
            // sheet in leaf and 3 % bare - a sparse speckle over the dark floor, where a crown from afar is many leaf
            // layers deep): the leaves' local density over ~0.8 m fills the crown's outline (in leaf whole where the
            // density passes a quarter, ragged where it thins; bare twigs to at most 70 %: a layered twig haze),
            // coloured by the leaves round each texel. The outline stays the tree's own.
            int rb = Mathf.Max(1, Mathf.RoundToInt(1.2f / texM));
            var dCov = FF3Box(st.cov, n, rb);
            var pr = new float[n * n]; var pg = new float[n * n]; var pb = new float[n * n];
            for (int i = 0; i < n * n; i++) { pr[i] = st.r[i] * st.cov[i]; pg[i] = st.g[i] * st.cov[i]; pb[i] = st.b[i] * st.cov[i]; }
            var br = FF3Box(pr, n, rb); var bg = FF3Box(pg, n, rb); var bb = FF3Box(pb, n, rb);
            for (int i = 0; i < n * n; i++)
            {
                float dd = dCov[i];
                if (dd <= 1e-4f) { st.cov[i] = 0f; continue; }
                float fill = bare ? Mathf.Min(0.7f, dd * 12f) : Mathf.Clamp01((dd - 0.02f) / 0.15f);
                float cr = br[i] / dd, cg = bg[i] / dd, cb = bb[i] / dd;
                // the leaf's own texel where it was hit (detail), the neighbourhood's where it was a hole
                float own = st.cov[i] > 0f ? 0.5f : 0f;
                st.r[i] = Mathf.Lerp(cr, st.r[i], own); st.g[i] = Mathf.Lerp(cg, st.g[i], own); st.b[i] = Mathf.Lerp(cb, st.b[i], own);
                st.cov[i] = Mathf.Max(st.cov[i], fill);
            }
            return st;
        }

        /// <summary>A separable box mean over a (2r+1)^2 window, clamped at the edges (a stamp: not a torus).</summary>
        static float[] FF3Box(float[] a, int n, int r)
        {
            var t = new float[n * n]; var o = new float[n * n];
            float k = 1f / (2 * r + 1);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float s = 0f;
                    for (int q = -r; q <= r; q++) s += a[y * n + Mathf.Clamp(x + q, 0, n - 1)];
                    t[y * n + x] = s * k;
                }
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float s = 0f;
                    for (int q = -r; q <= r; q++) s += t[Mathf.Clamp(y + q, 0, n - 1) * n + x];
                    o[y * n + x] = s * k;
                }
            return o;
        }

        struct FF3Tree { public float x, z, scale, top, yawC, yawS; public int vi; }

        static uint FF3Hash(int a, int b, int c)
        {
            uint h = (uint)(a * 73856093) ^ (uint)(b * 19349663) ^ (uint)(c * 83492791);
            h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;
            return h;
        }
        static float FF3Rand(int a, int b, int c) => (FF3Hash(a, b, c) & 0xffffffu) / 16777216f;

        /// <summary>Lattice value noise on the torus: a random value at each of p x p lattice points (indices wrapped:
        /// seamless), smooth between them, 0..1.</summary>
        static float FF3ValueNoise(float u, float v, int p, int seed)
        {
            float x = u * p, y = v * p;
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            int x0 = ((ix % p) + p) % p, y0 = ((iy % p) + p) % p, x1 = (x0 + 1) % p, y1 = (y0 + 1) % p;
            int s = seed * 7919 + p;
            float a = FF3Rand(x0, y0, s), b = FF3Rand(x1, y0, s), c = FF3Rand(x0, y1, s), d = FF3Rand(x1, y1, s);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        /// <summary>A smooth field over the sheet, seamless (fix 12-07, D4: job 1-4's sum of whole-period sinusoids drew
        /// straight diagonal bands ~60 m apart across the 8 x 8 repeat): three octaves of lattice noise on the torus,
        /// 48 / 32 / 16 m cells over the 384 m sheet, the second octave's lattice turned 45 degrees (u + v, u - v: still
        /// whole periods) so no octave's grid lines up with another's. 0..1, bell-shaped: callers rank it.</summary>
        static float FF3Field(float u, float v, int seed)
        {
            // (f3's 8 x 8: 96 m stands repeated as blotches tile by tile - the stands are 48 m and under on the sheet now;
            // the larger, non-repeating variation is the shader's world-anchored drift, _PSXFF3Grade.w)
            float r1 = Mathf.Repeat(u + v, 1f), r2 = Mathf.Repeat(u - v, 1f);
            return 0.5f * FF3ValueNoise(u, v, 8, seed) + 0.3f * FF3ValueNoise(r1, r2, 12, seed + 1) + 0.2f * FF3ValueNoise(u, v, 24, seed + 2);
        }

        /// <summary>A field's values over the sheet's cells turned into their ranks (0..1, uniform; the stands' shapes kept),
        /// so a share drawn from it is the share asked for.</summary>
        static float[] FF3Ranked(int cells, int seed, bool swap)
        {
            var val = new float[cells * cells];
            var idx = new int[cells * cells];
            for (int gz = 0; gz < cells; gz++)
                for (int gx = 0; gx < cells; gx++)
                {
                    float u = (gx + 0.5f) / cells, v = (gz + 0.5f) / cells;
                    val[gz * cells + gx] = swap ? FF3Field(v, u, seed) : FF3Field(u, v, seed);
                    idx[gz * cells + gx] = gz * cells + gx;
                }
            System.Array.Sort((float[])val.Clone(), idx);
            var rank = new float[cells * cells];
            for (int k = 0; k < idx.Length; k++) rank[idx[k]] = (k + 0.5f) / idx.Length;
            return rank;
        }

        /// <summary>The sheet's crowns: a jittered grid on the torus at 0.8 of the median crown, each cell kept in a
        /// closed canopy with openings (a periodic field), its tree one of the far forest's own plantings (in patches
        /// of a species: a stand of hemlock, a stand of oak).</summary>
        static List<FF3Tree> FF3Plant(List<Vector2> picks, IEnumerable<int> species, float norm, MeshForest.Variant[] variants, Dictionary<int, float> reach)
        {
            float T = FarForest3.TileM;
            int cells = Mathf.Max(8, Mathf.RoundToInt(T / FF3SpacingM));
            float sp = T / cells;
            var list = new List<FF3Tree>(cells * cells);
            // (fix 12-07, D12) THE SPECIES IN THEIR PLANTED SHARES: each species' own plantings (its sizes) and its share
            // of the far forest; a cell picks the species by a uniform value through those shares (job 4: a bell-shaped,
            // clamped field into one species-sorted list made clones of the list's two ends), then one of that species'
            // own plantings at random (its size). Half the cells take the value from the stands' field RANKED (uniform,
            // the stands' organic shapes kept), half at random: a stand of hemlock, a stand of oak, mixed between.
            var bySp = new SortedDictionary<int, List<float>>();
            foreach (var p0 in picks)
            {
                int v0 = Mathf.RoundToInt(p0.y);
                if (!bySp.TryGetValue(v0, out var l0)) bySp[v0] = l0 = new List<float>();
                l0.Add(p0.x);
            }
            var spIds = new List<int>(bySp.Keys);
            var spCdf = new float[spIds.Count];
            {
                float acc = 0f;
                for (int k = 0; k < spIds.Count; k++) { acc += bySp[spIds[k]].Count; spCdf[k] = acc / picks.Count; }
                spCdf[spIds.Count - 1] = 1f;
            }
            var standRank = FF3Ranked(cells, 23, false);
            var openRank = FF3Ranked(cells, 11, true);
            for (int gz = 0; gz < cells; gz++)
                for (int gx = 0; gx < cells; gx++)
                {
                    float open = openRank[gz * cells + gx];
                    // openings: about one cell in sixteen bare to the floor, in groups (the ranked field's top quarter).
                    // (a true smoothstep: Unity's Mathf.SmoothStep(a, b, t) interpolates a..b, so job 1-4's and f1's call
                    // left a third of the cells bare)
                    float so = Mathf.Clamp01((open - 0.75f) / 0.20f); so = so * so * (3f - 2f * so);
                    if (FF3Rand(gx, gz, 3) > Mathf.Lerp(1.0f, 0.6f, so)) continue;
                    float q = FF3Rand(gx, gz, 5) < 0.4f ? standRank[gz * cells + gx] : FF3Rand(gx, gz, 9);
                    int sk = 0;
                    while (sk < spCdf.Length - 1 && q > spCdf[sk]) sk++;
                    var sizes = bySp[spIds[sk]];
                    int vi = spIds[sk];
                    float s = sizes[Mathf.Clamp((int)(FF3Rand(gx, gz, 21) * sizes.Count), 0, sizes.Count - 1)] * norm;
                    float yaw = FF3Rand(gx, gz, 13) * Mathf.PI * 2f;
                    list.Add(new FF3Tree
                    {
                        x = (gx + 0.15f + 0.7f * FF3Rand(gx, gz, 17)) * sp, z = (gz + 0.15f + 0.7f * FF3Rand(gx, gz, 19)) * sp,
                        scale = s, top = variants[vi].height * s, yawC = Mathf.Cos(yaw), yawS = Mathf.Sin(yaw), vi = vi,
                    });
                }
            list.Sort((a, b) => a.top.CompareTo(b.top));
            return list;
        }

        /// <summary>One dress's sheet (sRGB bytes of the linear albedo x 0.5): the floor, then every crown lowest
        /// first over it (its own stamp, turned, at its size; the share it covers), each crown lit as a dome by the
        /// sky, then the shade the taller crowns round a texel throw into it (gaps, low crowns).</summary>
        static Color32[] FF3Compose(List<FF3Tree> trees, Dictionary<long, FF3Stamp> stamps, int d, MeshForest.Variant[] variants, out Vector3 meanLin, out float cover)
        {
            int N = FarForest3.SheetPx;
            float texM = FarForest3.TileM / N;
            var R = new float[N * N]; var G = new float[N * N]; var B = new float[N * N]; var H = new float[N * N]; var C = new float[N * N];
            // the floor (linear albedo, x 0.5 as the stamps): the shaded gap in leaf, the litter's grey-brown in winter, snow
            // (fix 12-07, D6) the winter floor: the litter under bare twigs, grey-brown and lit through them - near the
            // twig haze's own level (job 4's 0.100 / 0.082 / 0.066 under dark crowns drew the cobbles' mortar)
            Color floor = d == (int)Season.Winter ? new Color(0.150f, 0.128f, 0.106f)
                        : d == Seasons.DressSnow ? new Color(0.50f, 0.51f, 0.54f)
                        : d == (int)Season.Fall ? new Color(0.030f, 0.022f, 0.012f)
                        : new Color(0.016f, 0.020f, 0.010f);
            for (int i = 0; i < N * N; i++) { R[i] = floor.r * 0.5f; G[i] = floor.g * 0.5f; B[i] = floor.b * 0.5f; }
            foreach (var t in trees)
            {
                if (!stamps.TryGetValue(((long)t.vi << 8) | (long)d, out var st)) continue;
                // the stamp was drawn at its species' median size: this tree is ratio times it
                int sn = st.n;
                float sScale = st.texM;                     // metres a stamp texel at the median
                float ratio = t.scale / Mathf.Max(1e-3f, st.scale);
                float halfM = sn * st.texM * 0.5f * ratio;
                float bare = d == (int)Season.Winter && !variants[t.vi].conifer ? 1f : 0f;
                // (fix 12-07, D6) a leafless crown: flat (no dome), each tree its own shade of grey-brown
                // (f1's 0.78-1.22 was too even: the wood read as one flat haze) 0.55-1.45: lit and shaded crowns, the
                // grain a winter wood shows from afar, with no outline to read as a stone
                float own = bare > 0.5f ? 0.55f + 0.9f * FF3Rand(Mathf.RoundToInt(t.x * 8f), Mathf.RoundToInt(t.z * 8f), 31) : 1f;
                int r0 = Mathf.CeilToInt(halfM / texM) + 1;
                int cx = Mathf.FloorToInt(t.x / texM), cz = Mathf.FloorToInt(t.z / texM);
                for (int dz = -r0; dz <= r0; dz++)
                    for (int dx = -r0; dx <= r0; dx++)
                    {
                        // the texel centre against the tree's centre (m), turned back into the stamp
                        float wx = (cx + dx + 0.5f) * texM - t.x, wz = (cz + dz + 0.5f) * texM - t.z;
                        float lx = (wx * t.yawC + wz * t.yawS) / ratio, lz = (-wx * t.yawS + wz * t.yawC) / ratio;
                        float fx = lx / sScale + sn * 0.5f - 0.5f, fz = lz / sScale + sn * 0.5f - 0.5f;
                        if (fx < 0f || fz < 0f || fx > sn - 1.001f || fz > sn - 1.001f) continue;
                        int ix = (int)fx, iz = (int)fz; float ax = fx - ix, az = fz - iz;
                        int i00 = iz * sn + ix, i10 = i00 + 1, i01 = i00 + sn, i11 = i01 + 1;
                        float w00 = (1 - ax) * (1 - az) * st.cov[i00], w10 = ax * (1 - az) * st.cov[i10], w01 = (1 - ax) * az * st.cov[i01], w11 = ax * az * st.cov[i11];
                        float cov = (1 - ax) * (1 - az) * st.cov[i00] + ax * (1 - az) * st.cov[i10] + (1 - ax) * az * st.cov[i01] + ax * az * st.cov[i11];
                        if (cov <= 0.01f) continue;
                        float ws = w00 + w10 + w01 + w11;
                        float cr = (w00 * st.r[i00] + w10 * st.r[i10] + w01 * st.r[i01] + w11 * st.r[i11]) / ws;
                        float cg = (w00 * st.g[i00] + w10 * st.g[i10] + w01 * st.g[i01] + w11 * st.g[i11]) / ws;
                        float cb = (w00 * st.b[i00] + w10 * st.b[i10] + w01 * st.b[i01] + w11 * st.b[i11]) / ws;
                        // the dome: lighter at the crown's top, its rim in its own shade (a leafless crown: flat)
                        float rr = Mathf.Sqrt(wx * wx + wz * wz) / Mathf.Max(0.5f, halfM);
                        float dome = Mathf.Sqrt(Mathf.Clamp01(1f - rr * rr));
                        float shade = Mathf.Lerp(0.72f + 0.28f * dome, own, bare);
                        float h = t.top - (1f - dome) * 0.6f * halfM;
                        int tx = ((cx + dx) % N + N) % N, tz = ((cz + dz) % N + N) % N;
                        int ti = tz * N + tx;
                        R[ti] += (cr * shade - R[ti]) * cov; G[ti] += (cg * shade - G[ti]) * cov; B[ti] += (cb * shade - B[ti]) * cov;
                        H[ti] += (h - H[ti]) * cov;
                        C[ti] = Mathf.Max(C[ti], cov);
                    }
            }
            // the shade of the taller crowns round a texel (their mean height over ~3 m, smooth: job 2's square max
            // window drew square halos), up to half the light in a deep gap
            int ar = Mathf.Max(1, Mathf.RoundToInt(1.5f / texM));
            var M = FF3BoxWrap(FF3BoxWrap(H, N, ar), N, ar);
            var px = new Color32[N * N];
            double sr = 0, sg = 0, sb = 0, sc = 0;
            // (fix 12-07, D6) in winter the light falls through the bare crowns: a gap takes little of their shade
            float aoK = d == (int)Season.Winter ? 0.25f : 0.5f;
            for (int i = 0; i < N * N; i++)
            {
                float ao = 1f - aoK * Mathf.Clamp01((M[i] - H[i]) / 8f);
                float r = R[i] * ao, g = G[i] * ao, b = B[i] * ao;
                sr += r; sg += g; sb += b; sc += C[i];
                px[i] = new Color32((byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.LinearToGammaSpace(r) * 255f), 0, 255),
                                    (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.LinearToGammaSpace(g) * 255f), 0, 255),
                                    (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.LinearToGammaSpace(b) * 255f), 0, 255), 255);
            }
            meanLin = new Vector3((float)(sr / (N * N)), (float)(sg / (N * N)), (float)(sb / (N * N)));
            cover = (float)(sc / (N * N));
            return px;
        }

        /// <summary>A separable box mean over a (2r+1)^2 window on the torus (the sheet wraps).</summary>
        static float[] FF3BoxWrap(float[] a, int n, int r)
        {
            var t = new float[n * n]; var o = new float[n * n];
            float k = 1f / (2 * r + 1);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float s = 0f;
                    for (int q = -r; q <= r; q++) s += a[y * n + ((x + q) % n + n) % n];
                    t[y * n + x] = s * k;
                }
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float s = 0f;
                    for (int q = -r; q <= r; q++) s += t[(((y + q) % n + n) % n) * n + x];
                    o[y * n + x] = s * k;
                }
            return o;
        }

        /// <summary>A separable max over a (2r+1)^2 window on the torus.</summary>
        static float[] FF3MaxFilter(float[] a, int n, int r)
        {
            var t = new float[n * n]; var o = new float[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float m = 0f;
                    for (int k = -r; k <= r; k++) m = Mathf.Max(m, a[y * n + ((x + k) % n + n) % n]);
                    t[y * n + x] = m;
                }
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float m = 0f;
                    for (int k = -r; k <= r; k++) m = Mathf.Max(m, t[(((y + k) % n + n) % n) * n + x]);
                    o[y * n + x] = m;
                }
            return o;
        }

        // ---- THE TREELINE ---------------------------------------------------------------------------------------
        static int FF3BuildTreeline(List<Vector3> pts, Vector4[] means, out List<Renderer> rends, out Material lineMat, out string note)
        {
            note = "none";
            rends = new List<Renderer>();
            lineMat = null;
            // (fix 12-07, D2) THE PROFILE FITS THE STRIP: PSX/Lit's crown profile rises at most TopOverMeanM over the
            // canopy's mean top (Line.w); were that over the strip's own height, its crowns would be cut flat (job 1's
            // battlements). A build that breaks it stops here, loudly.
            float profMax = FarForest3.Line.w + FarForest3.TopOverMeanM;
            if (profMax > FarForest3.LineHeightM - 1f)
            {
                Debug.LogError($"[PSXBuild] Far forest 3: the treeline's crown profile reaches {profMax:0.0} m over the strip's foot, over its {FarForest3.LineHeightM:0} m height - no treeline built.");
                note = $"ASSERT FAILED: profile max {profMax:0.0} m >= strip {FarForest3.LineHeightM:0} m - none built";
                return 0;
            }
            if (stageHorizonRoot == null || demFar == null || demFarMeta == null || pts == null || pts.Count < 4) { note = "no horizon"; return 0; }
            HorizonDemRect(out float dx0, out float dx1, out float dz0, out float dz1);
            const float S = FarCell;
            int gx0 = Mathf.CeilToInt((dx0 + S) / S), gx1 = Mathf.FloorToInt((dx1 - S) / S);
            int gz0 = Mathf.CeilToInt((dz0 + S) / S), gz1 = Mathf.FloorToInt((dz1 - S) / S);
            int cols = gx1 - gx0 + 1, rows = gz1 - gz0 + 1;
            if (cols < 8 || rows < 8) { note = "DEM too small"; return 0; }
            var h = new float[cols * rows];
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    float x = (gx0 + c) * S, z = (gz0 + r) * S;
                    h[r * cols + c] = HorizonFieldY(x, z) - FarSink - HorizonDrop(x, z);
                }
            float Hb(float x, float z)
            {
                float fx = x / S - gx0, fz = z / S - gz0;
                int ix = Mathf.Clamp((int)Mathf.Floor(fx), 0, cols - 2), iz = Mathf.Clamp((int)Mathf.Floor(fz), 0, rows - 2);
                float ax = Mathf.Clamp01(fx - ix), az = Mathf.Clamp01(fz - iz);
                int i = iz * cols + ix;
                return Mathf.Lerp(Mathf.Lerp(h[i], h[i + 1], ax), Mathf.Lerp(h[i + cols], h[i + cols + 1], ax), az);
            }
            // the eyes: every 200 m of the route, 2.5 m over it (the chase eye), both ways
            var hits = new Dictionary<int, Vector3>();   // vertex -> sum of the bearings that saw it (xz) + count in y
            float routeLen = 0f;
            for (int i = 1; i < pts.Count; i++) routeLen += Vector3.Distance(pts[i - 1], pts[i]);
            float acc = 0f, next = 0f;
            int eyes = 0, rays = 0;
            float maxR = Mathf.Max(dx1 - dx0, dz1 - dz0);
            for (int i = 1; i < pts.Count - 1; i++)
            {
                acc += Vector3.Distance(pts[i - 1], pts[i]);
                if (acc < next) continue;
                next = acc + 200f;
                var eye = pts[i] + Vector3.up * 2.5f;
                var fwd = pts[i + 1] - pts[i - 1]; fwd.y = 0f;
                if (fwd.sqrMagnitude < 1e-4f) continue;
                fwd.Normalize();
                eyes++;
                float baseYaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
                for (int side = 0; side < 2; side++)
                    for (float a = -55f; a <= 55f; a += 0.25f)
                    {
                        float yaw = (baseYaw + a + side * 180f) * Mathf.Deg2Rad;
                        float sx = Mathf.Sin(yaw), sz = Mathf.Cos(yaw);
                        float best = -1e9f, bestT = -1f;
                        for (float t = 250f; t < maxR; t += 30f)
                        {
                            float x = eye.x + sx * t, z = eye.z + sz * t;
                            if (x < (gx0 + 1) * S || x > (gx1 - 1) * S || z < (gz0 + 1) * S || z > (gz1 - 1) * S) break;
                            float tan = (Hb(x, z) - eye.y) / t;
                            if (tan > best) { best = tan; bestT = t; }
                        }
                        rays++;
                        if (bestT < 0f) continue;
                        float bx = eye.x + sx * bestT, bz = eye.z + sz * bestT;
                        // the skyline's own point: not at the DEM's edge (the land goes on past it), past the far cards
                        if (bx < (gx0 + 3) * S || bx > (gx1 - 3) * S || bz < (gz0 + 3) * S || bz > (gz1 - 3) * S) continue;
                        if (RouteDistanceCoarse(bx, bz) < FF3LineFromRouteM) continue;
                        int c = Mathf.RoundToInt(bx / S) - gx0, r = Mathf.RoundToInt(bz / S) - gz0;
                        if (c < 1 || r < 1 || c >= cols - 1 || r >= rows - 1) continue;
                        int key = r * cols + c;
                        hits.TryGetValue(key, out var sum);
                        hits[key] = new Vector3(sum.x + sx, sum.y + 1f, sum.z + sz);
                    }
            }
            if (hits.Count == 0) { note = $"{eyes} eyes, {rays} rays: no skyline past the far cards"; return 0; }
            // one quad each way per vertex, along the line square to the eyes' bearing, 1.3 cells long
            var chunks = new Dictionary<long, (List<Vector3> v, List<Vector3> n, List<Vector2> u, List<int> t)>();
            int quads = 0;
            float L = S * 1.3f, sink = FarForest3.LineSinkM, tall = FarForest3.LineHeightM;
            foreach (var kv in hits)
            {
                int c = kv.Key % cols, r = kv.Key / cols;
                float x = (gx0 + c) * S, z = (gz0 + r) * S;
                var bear = new Vector3(kv.Value.x, 0f, kv.Value.z);
                if (bear.sqrMagnitude < 1e-6f) continue;
                bear.Normalize();
                var along = new Vector3(-bear.z, 0f, bear.x);
                int hx = Mathf.FloorToInt(x / HorizonChunk), hz = Mathf.FloorToInt(z / HorizonChunk);
                long key = ((long)hx << 32) ^ (uint)hz;
                if (!chunks.TryGetValue(key, out var m)) chunks[key] = m = (new List<Vector3>(), new List<Vector3>(), new List<Vector2>(), new List<int>());
                float ox = hx * HorizonChunk, oz = hz * HorizonChunk;
                // the land's own normal at the vertex: the strip is lit as the land under it
                float e = S;
                var nrm = new Vector3(-(Hb(x + e, z) - Hb(x - e, z)) / (2f * e), 1f, -(Hb(x, z + e) - Hb(x, z - e)) / (2f * e)).normalized;
                // FF3LineCols columns along the line, each foot on the land under it (a line across a crest bends
                // over it, not a chord buried under the crest); u: metres along the line from a world-fixed origin
                // (the crowns stay where they stand)
                int i0 = m.v.Count;
                for (int q = 0; q <= FF3LineSegs; q++)
                {
                    var p = new Vector3(x, 0f, z) + along * (L * ((float)q / FF3LineSegs - 0.5f));
                    float y = Hb(p.x, p.z) - sink;
                    float u = p.x * along.x + p.z * along.z;
                    m.v.Add(new Vector3(p.x - ox, y, p.z - oz)); m.v.Add(new Vector3(p.x - ox, y + tall, p.z - oz));
                    m.u.Add(new Vector2(u, 0f)); m.u.Add(new Vector2(u, tall));
                    m.n.Add(nrm); m.n.Add(nrm);
                }
                for (int q = 0; q < FF3LineSegs; q++)
                {
                    int a0 = i0 + 2 * q, a1 = a0 + 1, b0 = a0 + 2, b1 = a0 + 3;
                    // both windings (one-sided material: no back-face normal flip)
                    m.t.Add(a0); m.t.Add(a1); m.t.Add(b1); m.t.Add(a0); m.t.Add(b1); m.t.Add(b0);
                    m.t.Add(a0); m.t.Add(b1); m.t.Add(a1); m.t.Add(a0); m.t.Add(b0); m.t.Add(b1);
                }
                quads++;
            }
            var mat = FF3LineMat(means);
            lineMat = mat;
            var root = new GameObject("FarForest3Treeline");
            root.transform.SetParent(stageHorizonRoot, false);
            int made = 0;
            foreach (var kv in chunks)
            {
                int hx = (int)(kv.Key >> 32), hz = (int)(kv.Key & 0xffffffff);
                float ox = hx * HorizonChunk, oz = hz * HorizonChunk;
                var mm = kv.Value;
                var mesh = new Mesh { indexFormat = mm.v.Count < 65000 ? IndexFormat.UInt16 : IndexFormat.UInt32 };
                mesh.SetVertices(mm.v); mesh.SetNormals(mm.n); mesh.SetUVs(0, mm.u); mesh.SetTriangles(mm.t, 0);
                mesh.RecalculateBounds();
                var go = HorizonGO(root.transform, "Treeline_" + hx + "_" + hz, mesh, mat, ox, oz, "StageFF3Line_" + hx + "_" + hz);
                var r = go != null ? go.GetComponent<MeshRenderer>() : null;
                if (r != null) rends.Add(r);
                made++;
            }
            note = $"{eyes} eyes x {rays / Mathf.Max(1, eyes)} bearings, {hits.Count} skyline vertices past {FF3LineFromRouteM:0} m, {quads} strips ({quads * FF3LineSegs * 4} tris) in {made} meshes; crown profile max {profMax:0} m in a {FarForest3.LineHeightM:0} m strip";
            return quads;
        }

        /// <summary>The treeline's material: ONE for every dress, no texture of its own (its colour is the crown sheet,
        /// which FarForest3Scene binds per dress while the row is on: fix 12-07, D9 - the old per-dress materials held
        /// the sheets as their main texture, so they were bound with the row off); _HorizonFringe 2.</summary>
        static Material FF3LineMat(Vector4[] means)
        {
            string key = MeshPrefix + "FF3Treeline";
            var m = MakeMat(key, null, cutoff: 0f, affine: 0f, twoSided: false);
            m.SetTexture("_MainTex", null);
            m.mainTextureScale = Vector2.one; m.mainTextureOffset = Vector2.zero;
            m.SetFloat("_Horizon", 1f);
            m.SetFloat("_HorizonFringe", 2f);
            SetFarCanopy(m, (int)Season.Fall);
            m.SetTexture("_FF3Crowns", null);
            m.SetFloat("_FF3On", 1f);
            m.SetVector("_FF3Mean", means[(int)Season.Fall]);
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
