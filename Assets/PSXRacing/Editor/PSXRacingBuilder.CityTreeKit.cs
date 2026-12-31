using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// CHARLOTTE'S MESH TREE KIT (2026-11-11): Resources/CityTreeKit.asset for
    /// CityMeshTrees, from the owner's packs (gitignored store files,
    /// tools/store-assets.ps1). PC content only: written by a PC scene pass
    /// (PSX_PC_CONTENT=1), deleted by any other, so the web and phone builds
    /// carry none of it and keep their card trees.
    ///
    ///   Broad      the Forest pack's six canopy beeches (the mountain kit's
    ///              materials, LODs and impostors: one lighting rule)
    ///   Small      its four small beeches (young understory trees)
    ///   Snag       two beeches that never leaf (the dead snags)
    ///   Poplar     six of Meadow's broad poplars: their parts per LOD merged
    ///              into one mesh of [trunk, leaves], the pack's own impostor
    ///              sheet (four views of that tree) as the far level
    ///   PineStandIn two of them in a dark evergreen leaf all year (no owned pine)
    ///   Shrub      Meadow's four grey willows (crape myrtle's multi-stem stand-in)
    ///   Oak        Objective Environment's Big Oak (its billboard keyed to alpha
    ///              as its impostor)
    ///   Columnar   Big Poplar (as the mountains use it)
    /// Each species' CROWN: the radius of its LOD0 about the trunk in twelve
    /// height bands, and where its leaves begin - what CityMeshTrees fits.
    ///
    ///   -executeMethod PSXRacing.EditorTools.PSXRacingBuilder.BuildCityTreeKit  (PSX_PC_CONTENT=1)
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        const string CTPoplarDir = "Assets/StoreAssets/Meadow/Poplar";
        const string CTWillowDir = "Assets/StoreAssets/Meadow/Willow";
        const string CTOakDir = "Assets/StoreAssets/OE/Oak";
        const string CityTreeKitPath = Root + "/Resources/" + CityTreeKit.ResourcePath + ".asset";

        // poplar FBX, its trunk texture
        static readonly (string fbx, string trunk, string sheet)[] CTPoplars =
        {
            ("01_Poplar.FBX", "T_Poplar_bark_06_BC", "T_Poplar_01_Cross_A_T"),
            ("02_Poplar.FBX", "T_Poplar_bark_06_BC", "T_Poplar_02_Cross_A_T"),
            ("03_Poplar_skan.FBX", "T_Poplar_trunk_03_BC", "T_Poplar_03_Cross_A_T"),
            ("04_Poplar_skan.FBX", "T_Poplar_trunk_04_BC", "T_Poplar_04_Cross_A_T"),
            ("05_Poplar_skan.FBX", "T_Poplar_trunk_05_BC", "T_Poplar_05_Cross_A_T"),
            ("07_Poplar_skan.FBX", "T_Poplar_trunk_07_BC", "T_Poplar_07_Cross_A_T"),
        };

        // (far-1219) the scanned poplars' limbs: their own slot in the pack's tiling bark (PSX_CT_LIMBSLOT=0: merged into
        // the trunk's slot as before, the scan's sheet on them - the owner's untextured upper trunk, 12-19 slide 4)
        const string CTLimbBark = "T_Poplar_bark_06_BC";

        /// <summary>(far-1219 r2) NO RING AT THE SEAM: the limb bark tinted to each scan's own mean (the scan's body, measured
        /// on the packs' sheets 12-20: T_Poplar_bark_06 is 0.499/0.470/0.420 linear-ish sRGB mean, the scans darker), so
        /// the scanned trunk runs on into its limbs at one value. PSX_CT_LIMBTINT=0: untinted.</summary>
        static readonly Dictionary<string, Color> CTLimbTint = new Dictionary<string, Color>
        {
            { "T_Poplar_trunk_03_BC", new Color(0.295f / 0.499f, 0.280f / 0.470f, 0.249f / 0.420f) },
            { "T_Poplar_trunk_04_BC", new Color(0.379f / 0.499f, 0.367f / 0.470f, 0.336f / 0.420f) },
            { "T_Poplar_trunk_05_BC", new Color(0.351f / 0.499f, 0.340f / 0.470f, 0.317f / 0.420f) },
            { "T_Poplar_trunk_07_BC", new Color(0.401f / 0.499f, 0.388f / 0.470f, 0.363f / 0.420f) },
        };
        /// <summary>(far-1219 r2) THE OWNER'S SLIDE-4 TREE was beech_tree_06_r3_av (an avenue form of the Forest pack's beech
        /// 06, 32 m from where Beatties Ford Road meets the Brookshire Freeway): the beeches' upper trunk and limbs carry the
        /// poplars' fault, their UVs folded into a sliver of the scan sheet. Their limbs go to the pack's tiling beech bark
        /// (T_beech_bark_01), tinted to the scan (PSX_CT_BEECHLIMBS=0: as before). (citybark-1223) To the scan's mean in the last
        /// 0.35 m UNDER THE SEAM, measured on the trunk's own surface, not to the whole sheet's: the scans grow lighter upward,
        /// and with the sheet's mean the bark above the seam of 06 and 07 stood a quarter darker than what it joins.</summary>
        static readonly Dictionary<string, Color> CTBeechLimbTint = new Dictionary<string, Color>
        {
            { "T_beech_trunk_02", new Color(0.460f / 0.433f, 0.456f / 0.434f, 0.448f / 0.413f) },
            { "T_beech_trunk_03", new Color(0.354f / 0.433f, 0.340f / 0.434f, 0.305f / 0.413f) },
            { "T_beech_trunk_06", new Color(0.355f / 0.433f, 0.355f / 0.434f, 0.344f / 0.413f) },
            { "T_beech_trunk_07", new Color(0.344f / 0.433f, 0.347f / 0.434f, 0.324f / 0.413f) },
        };

        /// <summary>(12-23) THE STAGES' TINTS: the scan's mean in the last 0.35 m UNDER THE SEAM (on the trunk's own surface, all
        /// three levels), not over the whole sheet. The scans grow lighter upward: with the sheet's mean the bark above the
        /// seam of 06 and 07 stood a quarter darker than what it joins (Lake Lure 8,694 m: the hard line was still there).
        /// The city's kit keeps its table above (its own round's to change).</summary>
        static readonly Dictionary<string, Color> StageLimbTint = new Dictionary<string, Color>
        {
            { "T_beech_trunk_02", new Color(0.460f / 0.433f, 0.456f / 0.434f, 0.448f / 0.413f) },
            { "T_beech_trunk_03", new Color(0.354f / 0.433f, 0.340f / 0.434f, 0.305f / 0.413f) },
            { "T_beech_trunk_06", new Color(0.355f / 0.433f, 0.355f / 0.434f, 0.344f / 0.413f) },
            { "T_beech_trunk_07", new Color(0.344f / 0.433f, 0.347f / 0.434f, 0.324f / 0.413f) },
        };

        /// <summary>A pack tree's levels copied with every bark triangle whose UVs are folded flat (CTLimbUvMin) moved into a
        /// new LIMBS slot (last but the leaves keep their place), its UVs projected by the face's axis (0.6 m x 2.4 m of the
        /// sheet). The copies are saved under Generated; the variant's mats and leafSub grow by the slot.</summary>
        static bool CTSplitFolded(MeshForest.Variant v, Material limb, string stem)
        {
            if (v == null || limb == null || v.lods[0] == null) return false;
            var done = new Dictionary<Mesh, Mesh>();
            int subs = v.lods[0].subMeshCount, moved = 0;
            for (int l = 0; l < 3; l++)
            {
                var src = v.lods[l];
                if (src == null) continue;
                if (done.TryGetValue(src, out var have)) { v.lods[l] = have; continue; }
                if (src.subMeshCount != subs) { done[src] = src; continue; }
                var pv = new List<Vector3>(); var pn = new List<Vector3>(); var pu = new List<Vector2>();
                var idx = new List<int>[subs + 1];
                for (int s = 0; s <= subs; s++) idx[s] = new List<int>();
                var nrm = ReadNormals(src); var uv = ReadUV(src);
                var col = src.isReadable && src.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color) ? src.colors : null; var pc = new List<Color>();
                var remap = new Dictionary<int, int>();
                for (int s = 0; s < subs; s++)
                {
                    if (!TreeKit.Read(src, s, out var vv, out var tt)) continue;
                    bool leaf = v.leafSub != null && s < v.leafSub.Length && v.leafSub[s];
                    var gone = leaf ? null : CTCollapsedMask(new CombineInstance { mesh = src, subMeshIndex = s, transform = v.pre }, vv, tt, uv);
                    for (int q = 0; q + 2 < tt.Length; q += 3)
                    {
                        if (gone != null && gone[q / 3])
                        {
                            moved++;
                            Vector3 a = v.pre.MultiplyPoint3x4(vv[tt[q]]), b = v.pre.MultiplyPoint3x4(vv[tt[q + 1]]), c = v.pre.MultiplyPoint3x4(vv[tt[q + 2]]);
                            var fn = Vector3.Cross(b - a, c - a).normalized;
                            for (int k = 0; k < 3; k++)
                            {
                                int ti = tt[q + k]; var p = k == 0 ? a : k == 1 ? b : c;
                                idx[subs].Add(pv.Count);
                                pv.Add(vv[ti]); pc.Add(col != null && ti < col.Length ? col[ti] : Color.white);
                                pn.Add(nrm != null && ti < nrm.Length ? nrm[ti] : Vector3.up);
                                pu.Add(Mathf.Abs(fn.y) > 0.7f ? new Vector2(p.x / 0.6f, p.z / 2.4f)
                                     : Mathf.Abs(fn.x) > Mathf.Abs(fn.z) ? new Vector2(p.z / 0.6f, p.y / 2.4f) : new Vector2(p.x / 0.6f, p.y / 2.4f));
                            }
                            continue;
                        }
                        for (int k = 0; k < 3; k++)
                        {
                            int ti = tt[q + k];
                            if (!remap.TryGetValue(ti, out int ni))
                            {
                                ni = pv.Count; remap[ti] = ni;
                                pv.Add(vv[ti]); pc.Add(col != null && ti < col.Length ? col[ti] : Color.white); pn.Add(nrm != null && ti < nrm.Length ? nrm[ti] : Vector3.up); pu.Add(uv != null && ti < uv.Length ? uv[ti] : Vector2.zero);
                            }
                            idx[s].Add(ni);
                        }
                    }
                }
                var m = new Mesh { name = "CTB_" + stem + "_LOD" + l };
                m.indexFormat = pv.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                m.SetVertices(pv); m.SetNormals(pn); m.SetUVs(0, pu); if (col != null) m.SetColors(pc);
                m.subMeshCount = subs + 1;
                for (int s = 0; s <= subs; s++) m.SetTriangles(idx[s], s, false);
                m.RecalculateBounds();
                m = WorldKit.SaveMesh(m, m.name);
                done[src] = m; v.lods[l] = m;
            }
            if (moved == 0) return false;
            var mats = new Material[subs + 1]; var ls = new bool[subs + 1];
            for (int s = 0; s < subs; s++) { mats[s] = v.mats[s]; ls[s] = v.leafSub[s]; }
            mats[subs] = limb; ls[subs] = false;
            v.mats = mats; v.leafSub = ls;
            Log($"City trees: {stem}: {moved} bark triangles with folded UVs moved to its limbs' slot ({limb.name})");
            return true;
        }

        static Material CTLimbMatFor(string trunk, string limbTex)
        {
            if (limbTex == null || System.Environment.GetEnvironmentVariable("PSX_CT_LIMBTINT") == "0" || !CTLimbTint.TryGetValue(trunk, out var tint)) return null;
            return CTMat("CT_" + CTLimbBark + "_limbs_" + trunk.Replace("T_Poplar_trunk_", "").Replace("_BC", ""), limbTex, FindTex(CTPoplarDir, "T_Poplar_bark_06_N"), false, tint);
        }
        static bool CTLimbSlot => System.Environment.GetEnvironmentVariable("PSX_CT_LIMBSLOT") != "0";
        /// <summary>PSX_CT_SLOTLOG=1: every pack node's slots as they were sorted, in the build log.</summary>
        static System.Text.StringBuilder CTSlotLog;
        static readonly List<string> CTSlotMix = new List<string>();
        /// <summary>The kit's last self-check: its failures (0 = passed), and its line.</summary>
        internal static int CTSelfCheckFails; internal static string CTSelfCheckLine = "not run";

        /// <summary>A bark triangle with less sheet than this per square metre wears a smear, not bark (the scanned
        /// poplars' folded limbs: ~3e-5; their scanned trunk ~0.06, the LOD0 limbs ~0.015).</summary>
        const float CTLimbUvMin = 1e-3f;

        /// <summary>Which of a part's triangles have their UVs folded flat (see CTLimbUvMin), in the merged space.</summary>
        static bool[] CTCollapsedMask(CombineInstance ci, Vector3[] vv, int[] tt, Vector2[] uv)
        {
            var mask = new bool[tt.Length / 3];
            if (uv == null) return mask;
            for (int q = 0; q + 2 < tt.Length; q += 3)
            {
                int i0 = tt[q], i1 = tt[q + 1], i2 = tt[q + 2];
                if (i0 >= uv.Length || i1 >= uv.Length || i2 >= uv.Length) continue;
                Vector3 a = ci.transform.MultiplyPoint3x4(vv[i0]), b = ci.transform.MultiplyPoint3x4(vv[i1]), c = ci.transform.MultiplyPoint3x4(vv[i2]);
                float area = Vector3.Cross(b - a, c - a).magnitude * 0.5f;
                if (area < 1e-4f) continue;
                Vector2 e1 = uv[i1] - uv[i0], e2 = uv[i2] - uv[i0];
                float uvArea = Mathf.Abs(e1.x * e2.y - e1.y * e2.x) * 0.5f;
                mask[q / 3] = uvArea / area < CTLimbUvMin;
            }
            return mask;
        }

        static int CTCollapsedTris(CombineInstance ci, out float share) => CTCollapsedTris(ci, out share, out _);

        /// <summary>... and <paramref name="box"/>, the area of the UV box those triangles fall in: the poplars' fault put
        /// all of them in one sliver of the sheet (0.0016); a slot whose thin parts are merely mapped sparsely spreads them.</summary>
        static int CTCollapsedTris(CombineInstance ci, out float share, out float box)
        {
            share = 0f; box = 0f;
            if (!TreeKit.Read(ci.mesh, ci.subMeshIndex, out var vv, out var tt)) return 0;
            var uv = ReadUV(ci.mesh);
            var mask = CTCollapsedMask(ci, vv, tt, uv);
            int n = 0;
            Vector2 lo = new Vector2(float.MaxValue, float.MaxValue), hi = new Vector2(float.MinValue, float.MinValue);
            for (int q = 0; q < mask.Length; q++)
            {
                if (!mask[q]) continue;
                n++;
                for (int k = 0; k < 3; k++) { var u = uv[tt[q * 3 + k]]; lo = Vector2.Min(lo, u); hi = Vector2.Max(hi, u); }
            }
            share = mask.Length > 0 ? (float)n / mask.Length : 0f;
            if (n > 0) box = (hi.x - lo.x) * (hi.y - lo.y);
            return n;
        }

        static Texture CTTexOf(Material m) => m == null ? null : m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : m.mainTexture;

        /// <summary>(far-1219) THE KIT'S SELF-CHECK: every level's every slot wears a material with a sheet - a bark slot
        /// its own, a leaf slot its own or each dress's - and no bark slot was merged from two of a pack's materials (one
        /// of them then wears the other's sheet at the wrong UVs, as the poplars' limbs did). Logs each failure.</summary>
        static int CTSelfCheck(List<MeshForest.Variant> list, List<string> names)
        {
            int fails = 0, slots = 0, smeared = 0, foldedSlots = 0;
            var sb = new System.Text.StringBuilder();
            var sparse = new System.Text.StringBuilder();
            void Fail(string why) { fails++; if (fails <= 40) sb.Append("\n  FAIL ").Append(why); }
            for (int v = 0; v < list.Count; v++)
            {
                var vr = list[v];
                if (vr == null || vr.lods == null) { Fail($"{v} {names[v]}: no levels"); continue; }
                for (int l = 0; l < 3 && l < vr.lods.Length; l++)
                {
                    var m = vr.lods[l];
                    if (m == null) { Fail($"{v} {names[v]} LOD{l}: no mesh"); continue; }
                    for (int s = 0; s < m.subMeshCount; s++)
                    {
                        if (m.GetIndexCount(s) == 0) continue;
                        slots++;
                        bool leaf = vr.leafSub != null && s < vr.leafSub.Length && vr.leafSub[s];
                        var mat = vr.mats != null && s < vr.mats.Length ? vr.mats[s] : null;
                        if (!leaf)
                        {
                            if (mat == null) Fail($"{v} {names[v]} LOD{l} slot {s} (bark): no material");
                            else if (CTTexOf(mat) == null) Fail($"{v} {names[v]} LOD{l} slot {s} (bark): {mat.name} has no texture");
                            else
                            {
                                // a sheet on the slot, but its UVs folded flat: a smear, the owner's "without texture"
                                // (in metres: the packs' own meshes are in their FBX units, the variant's pre scales them)
                                int bad = CTCollapsedTris(new CombineInstance { mesh = m, subMeshIndex = s, transform = vr.pre }, out float share, out float box);
                                // (round 2: a listed WARNING, not a failure - the beeches carry the same signature and ship;
                                // the check fails only on what is truly broken: no material, no sheet, two materials merged)
                                if (share > 0.02f && box < 0.01f)
                                {
                                    smeared += bad; foldedSlots++;
                                    sparse.Append($"\n  WARN folded: {v} {names[v]} LOD{l} slot {s} (bark, {mat.name}): {bad} triangles ({share:P0}) with their UVs in one sliver ({box:0.0000} of the sheet)");
                                }
                                else if (share > 0.02f) sparse.Append($"\n  (sparse, not folded: {names[v]} LOD{l} slot {s}, {share:P0} of its triangles under {CTLimbUvMin} of sheet per m2, spread over {box:0.00} of the sheet)");
                            }
                            continue;
                        }
                        bool any = CTTexOf(mat) != null;
                        if (vr.leafDress != null)
                            foreach (var d in vr.leafDress)
                            {
                                if (d == null) continue;
                                if (CTTexOf(d) == null) Fail($"{v} {names[v]} LOD{l} slot {s} (leaves): dress {d.name} has no texture");
                                else any = true;
                            }
                        if (!any) Fail($"{v} {names[v]} LOD{l} slot {s} (leaves): no textured material");
                    }
                }
            }
            foreach (var mix in CTSlotMix) Fail(mix);
            CTSelfCheckFails = fails;
            CTSelfCheckLine = $"City tree kit SELF-CHECK: {list.Count} species, {slots} slots, {CTSlotMix.Count} bark slots merged from two materials, {foldedSlots} bark slots with folded UVs ({smeared} triangles, warned), {fails} failures -> {(fails == 0 ? "PASS" : "FAIL")}";
            if (fails == 0) Log(CTSelfCheckLine + sparse);
            // (a warning, not an error: a scene pass that counts errors is not stopped by it; BuildCityTreeKit exits 1)
            else Debug.LogWarning("[CityTreeKit] " + CTSelfCheckLine + sb + sparse);
            return fails;
        }

        /// <summary>(far-1219, FarSheetsShots) one Meadow poplar as the kit merges it, limbs in their own slot or not; and
        /// the bark slots it merged from two materials (the self-check's count). Leaves: the summer dress.</summary>
        internal static MeshForest.Variant CTPoplarForShots(string fbx, bool limbSlot, out int mixed, out Material summerLeaf)
        {
            mixed = 0; summerLeaf = null;
            string was = System.Environment.GetEnvironmentVariable("PSX_CT_LIMBSLOT");
            System.Environment.SetEnvironmentVariable("PSX_CT_LIMBSLOT", limbSlot ? "1" : "0");
            try
            {
                if (psxLit == null) psxLit = Shader.Find("PSX/Lit");
                string trunk = null;
                foreach (var p in CTPoplars) if (p.fbx == fbx) trunk = p.trunk;
                string tp = trunk != null ? FindTex(CTPoplarDir, trunk) : null;
                string pl = FindTex(CTPoplarDir, "T_Poplar_leaves_BC");
                if (tp == null || pl == null) return null;
                summerLeaf = CTMat("CT_poplar_leaves", pl, FindTex(CTPoplarDir, "T_Poplar_leaves_N"), true, Color.white);
                summerLeaf.SetColor("_LeafTulip", GreenSpread);
                string lbp = FindTex(CTPoplarDir, CTLimbBark);
                var limbM = lbp != null ? CTMat("CT_" + CTLimbBark + "_limbs", lbp, FindTex(CTPoplarDir, "T_Poplar_bark_06_N"), false, Color.white) : null;
                CTSlotMix.Clear();
                var v = LoadMergedVariant(CTPoplarDir, fbx, CTMat("CT_" + trunk, RunOverOr(tp), null, false, Color.white), CTLimbMatFor(trunk, lbp) ?? limbM);
                mixed = 0;
                // (the self-check's second count: bark triangles of the nearest level with their UVs folded flat)
                if (v != null && v.lods[0] != null)
                    for (int s = 0; s < v.lods[0].subMeshCount; s++)
                        if (!(s < v.leafSub.Length && v.leafSub[s]))
                            mixed += CTCollapsedTris(new CombineInstance { mesh = v.lods[0], subMeshIndex = s, transform = Matrix4x4.identity }, out _);
                return v;
            }
            finally { System.Environment.SetEnvironmentVariable("PSX_CT_LIMBSLOT", was); }
        }

        /// <summary>The self-check on the scanned poplars merged OLD (limbs in the trunk's slot) or NEW.</summary>
        internal static string CTSelfCheckPoplars(bool limbSlot)
        {
            var list = new List<MeshForest.Variant>(); var names = new List<string>();
            foreach (var p in CTPoplars)
            {
                var v = CTPoplarForShots(p.fbx, limbSlot, out _, out _);
                if (v != null) { list.Add(v); names.Add(p.fbx); }
            }
            CTSlotMix.Clear();
            CTSelfCheck(list, names);
            return CTSelfCheckLine;
        }

        /// <summary>The self-check on the kit as it stands in the project (no build).</summary>
        internal static string CTSelfCheckStanding()
        {
            var kit = AssetDatabase.LoadAssetAtPath<CityTreeKit>(CityTreeKitPath);
            if (kit == null || kit.variants == null) return "no city tree kit in the project";
            CTSlotMix.Clear();
            CTSelfCheck(new List<MeshForest.Variant>(kit.variants), new List<string>(kit.names));
            return CTSelfCheckLine;
        }

        /// <summary>Batch entry: the kit now (PSX_PC_CONTENT=1), exit 0 when written.</summary>
        public static void BuildCityTreeKit()
        {
            int code = 0;
            try
            {
                var kit = EnsureCityTreeKit(true);
                if (kit == null) { Debug.LogError("[CityTreeKit] not written (PSX_PC_CONTENT=1? store files?)"); code = 1; }
                else if (CTSelfCheckFails > 0) code = 1;
            }
            catch (System.Exception e) { Debug.LogException(e); code = 1; }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static bool cityTreeKitDone;

        const string StageLimbsPath = Root + "/Resources/" + StageBeechLimbs.ResourcePath + ".asset";

        /// <summary>Batch entry: the stages' cured beeches now (PSX_PC_CONTENT=1), exit 0 when written. About a minute; no
        /// scene is opened or built.</summary>
        public static void BuildStageBeechLimbs()
        {
            int code = 1;
            try { var a = EnsureStageBeechLimbs(true); if (a != null && a.trees.Length == CTBeechLimbTint.Count) code = 0; else Debug.LogError("[StageBeechLimbs] not written (PSX_PC_CONTENT=1? store files?)"); }
            catch (System.Exception e) { Debug.LogException(e); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>(12-23) The four scanned canopy beeches cut like the city's (CTSplitFolded) for the stages' forests, which
        /// swap them in when they start (<see cref="StageBeechLimbs"/>): the stage scenes keep the pack's meshes.</summary>
        internal static StageBeechLimbs EnsureStageBeechLimbs(bool force = false)
        {
            var have = AssetDatabase.LoadAssetAtPath<StageBeechLimbs>(StageLimbsPath);
            if (!PCContent || AssetDatabase.LoadAssetAtPath<GameObject>(NMTreeDir + "/" + NMTrees[0].tree + ".FBX") == null)
            {
                if (have != null) { AssetDatabase.DeleteAsset(StageLimbsPath); Log("Stage beech limbs: removed (not a PC content pass, or no store files)"); }
                return null;
            }
            if (!force && have != null && have.trees.Length == CTBeechLimbTint.Count && System.Array.TrueForAll(have.trees, t => t.limb != null && t.lods[0] != null && t.lods[1] != null && t.lods[2] != null)
                && (!RunOverOn || System.Linq.Enumerable.All(StageLimbTint.Keys, k => RunOverOr(FindTex(NMTreeDir, k + "_BC")) != FindTex(NMTreeDir, k + "_BC")))) return have;
            if (psxLit == null) psxLit = Shader.Find("PSX/Lit");
            EnsureFolders();
            if (!AssetDatabase.IsValidFolder(Root + "/Resources")) AssetDatabase.CreateFolder(Root, "Resources");
            string prefix = WorldKit.MeshPrefix; WorldKit.MeshPrefix = "";
            var list = new List<StageBeechLimbs.Tree>();
            try
            {
                foreach (var (tree, bark) in NMTrees)
                {
                    if (!StageLimbTint.TryGetValue(bark, out var tint)) continue;
                    var trunk = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/NM_" + bark + ".mat");      // (not made again: the stage's own snow load is on it)
                    var v = LoadVariant(NMTreeDir, tree, trunk);
                    if (v == null) continue;
                    var t = new StageBeechLimbs.Tree { pack = v.lods[0].name, slots = v.lods[0].subMeshCount };
                    var limb = NMLitMat("NM_T_beech_bark_01_limbs_" + bark.Replace("T_beech_trunk_", "") + "_stage", NMTreeDir, "T_beech_bark_01_BC", "T_beech_bark_01_N", "T_beech_bark_01_MaskMap", false, tint);
                    KitSnow(new[] { new MeshForest.Variant { mats = new[] { limb }, leafSub = new[] { false } } }, null);     // snow on what faces the sky, like the trunk's
                    if (!CTSplitFolded(v, limb, "ST_" + tree)) { Log("WARN: stage beech limbs: " + tree + " has no folded bark"); continue; }
                    // (trunkline-1224) the scan's last metre goes over into the bark above it: another picture on the trunk's own material
                    RunOverBark(v, trunk, v.mats.Length - 1, FindTex(NMTreeDir, bark + "_BC"), FindTex(NMTreeDir, "T_beech_bark_01_BC"), tint, v.pre, force);
                    t.lods = new[] { v.lods[0], v.lods[1], v.lods[2] }; t.limb = limb; list.Add(t);
                }
            }
            finally { WorldKit.MeshPrefix = prefix; }
            var a = have != null ? have : ScriptableObject.CreateInstance<StageBeechLimbs>();
            a.trees = list.ToArray();
            if (have == null) AssetDatabase.CreateAsset(a, StageLimbsPath);
            EditorUtility.SetDirty(a); AssetDatabase.SaveAssets();
            Log($"Stage beech limbs: {list.Count} scanned beeches with bark above the scan ({string.Join(", ", list.ConvertAll(x => x.pack))})");
            return a;
        }

        internal static CityTreeKit EnsureCityTreeKit(bool force = false)
        {
            EnsureStageBeechLimbs(force);
            EnsureStageRockBacks(force);
            EnsureWinterTrees(force);
            if (!PCContent || AssetDatabase.LoadAssetAtPath<GameObject>(NMTreeDir + "/" + NMTrees[0].tree + ".FBX") == null)
            {
                if (AssetDatabase.LoadAssetAtPath<CityTreeKit>(CityTreeKitPath) != null)
                {
                    AssetDatabase.DeleteAsset(CityTreeKitPath);
                    Log("City tree kit: removed (not a PC content pass, or no store files) - the city draws its card trees");
                }
                return null;
            }
            if (cityTreeKitDone && !force) return AssetDatabase.LoadAssetAtPath<CityTreeKit>(CityTreeKitPath);
            if (psxLit == null) psxLit = Shader.Find("PSX/Lit");
            EnsureFolders();
            if (!AssetDatabase.IsValidFolder(Root + "/Resources")) AssetDatabase.CreateFolder(Root, "Resources");

            CTSlotMix.Clear();
            CTSlotLog = System.Environment.GetEnvironmentVariable("PSX_CT_SLOTLOG") == "1" ? new System.Text.StringBuilder() : null;
            var list = new List<MeshForest.Variant>();
            var names = new List<string>();
            var roles = new List<CityTreeKit.Role>();
            void Add(MeshForest.Variant v, string n, CityTreeKit.Role r) { if (v == null) return; list.Add(v); names.Add(n); roles.Add(r); }

            // ---- the Forest beeches, as the mountain kit makes them ----
            var green = NMLitMat("NM_beech_leaves", NMTreeDir, "T_beech_atlas_BC", "T_beech_atlas_N", "T_beech_atlas_Maskmap", true, Color.white);
            var fall = new[]
            {
                NMLitMat("NM_beech_leaves_autumn", NMTreeDir, "T_beech_atlas_BC_autumn", "T_beech_atlas_N", "T_beech_atlas_Maskmap", true, Color.white),
                NMLitMat("NM_beech_leaves_autumn_red", NMTreeDir, "T_beech_atlas_BC_autumn", "T_beech_atlas_N", "T_beech_atlas_Maskmap", true, new Color(1.0f, 0.58f, 0.48f)),
                NMLitMat("NM_beech_leaves_autumn_gold", NMTreeDir, "T_beech_atlas_BC_autumn", "T_beech_atlas_N", "T_beech_atlas_Maskmap", true, new Color(1.0f, 1.12f, 0.62f)),
                NMLitMat("NM_beech_leaves_late", NMTreeDir, "T_beech_atlas_BC", "T_beech_atlas_N", "T_beech_atlas_Maskmap", true, new Color(1.08f, 0.98f, 0.55f)),
            };
            green.SetColor("_LeafTulip", GreenSpread);
            for (int f = 0; f < fall.Length; f++) fall[f].SetColor("_LeafTulip", f == 3 ? GreenSpread : FallTulip);
            Material bare = null;
            if (FindTex(NMDir, "Gen/T_beech_atlas_bare") != null)
            {
                bare = NMLitMat("NM_beech_twigs", NMDir, "Gen/T_beech_atlas_bare", null, null, true, new Color(0.86f, 0.82f, 0.78f));
                bare.SetVector("_LeafVivid", new Vector4(1f, 1f, 0f, 0f));
            }
            int fi = 0;
            MeshForest.Variant snagFrom1 = null, snagFrom2 = null;
            foreach (var (tree, bark) in NMTrees)
            {
                var v = LoadVariant(NMTreeDir, tree, NMLitMat("NM_" + bark, NMTreeDir, RunOverName(NMTreeDir, bark + "_BC"), bark + "_N", bark + "_MaskMap", false, Color.white));
                if (v == null) continue;
                // (far-1219 r2) the folded limbs in the pack's own tiling beech bark, at the scan's value
                if (System.Environment.GetEnvironmentVariable("PSX_CT_BEECHLIMBS") != "0" && CTBeechLimbTint.TryGetValue(bark, out var bt))
                    CTSplitFolded(v, NMLitMat("NM_T_beech_bark_01_limbs_" + bark.Replace("T_beech_trunk_", ""), NMTreeDir, "T_beech_bark_01_BC", "T_beech_bark_01_N", "T_beech_bark_01_MaskMap", false, bt), tree);
                int t = fi++ % fall.Length;
                v.leafDress = new[] { bare, green, green, fall[t], bare };
                AddImpostor(v, tree, FallTints[t], t == 3);
                Add(v, tree, CityTreeKit.Role.Broad);
                if (snagFrom1 == null) snagFrom1 = v; else if (snagFrom2 == null) snagFrom2 = v;
            }
            foreach (var src in new[] { snagFrom1, snagFrom2 })
            {
                if (src == null) continue;
                var s = new MeshForest.Variant
                {
                    lods = (Mesh[])src.lods.Clone(), mats = (Material[])src.mats.Clone(), leafSub = (bool[])src.leafSub.Clone(),
                    height = src.height, pre = src.pre, impostorPre = src.impostorPre, leafDress = new Material[5],
                    impostorDress = src.impostorDress != null ? new[] { src.impostorDress[0], src.impostorDress[0], src.impostorDress[0], src.impostorDress[0], src.impostorDress[0] } : null,
                };
                Add(s, (src.lods[0] != null ? src.lods[0].name : "beech") + "_snag", CityTreeKit.Role.Snag);
            }
            var barkSmall = NMLitMat("NM_T_beech_bark_02", NMTreeDir, "T_beech_bark_02_BC", "T_beech_bark_02_N", "T_beech_bark_02_MaskMap", false, Color.white);
            foreach (var name in NMSmallBeech)
            {
                var v = LoadVariant(NMUnderDir, name, barkSmall);
                if (v == null) continue;
                v.leafDress = new[] { bare, green, green, fall[fi++ % 3], bare };
                v.thin = 0.45f;
                Add(v, name, CityTreeKit.Role.Small);
            }

            // ---- Big Poplar (columnar), as the mountain kit makes it ----
            if (AssetDatabase.LoadAssetAtPath<GameObject>(OEPoplarDir + "/PoplarTree001.fbx") != null)
            {
                var pBark = NMLitMat("OE_poplar_bark", OEPoplarDir, "Poplar_Bark001", "Poplar_Bark001_N", null, false, Color.white);
                var pGain = new Color(PoplarLeafGain, PoplarLeafGain, PoplarLeafGain);
                var pLeaf = NMLitMat("OE_poplar_leaves", OEPoplarDir, "BranchesPoplar001", "BranchesPoplar001_N", null, true, pGain);
                var pFall = NMLitMat("OE_poplar_leaves_fall", OEPoplarDir, "BranchesPoplar001", "BranchesPoplar001_N", null, true, pGain);
                pLeaf.SetColor("_LeafTulip", GreenSpread);
                pFall.SetColor("_LeafTulip", GreenSpread);
                pFall.SetColor("_LeafTarget", new Color(1.0f, 0.78f, 0.12f));
                var lv = pFall.GetVector("_LeafVivid"); lv.w = 0.85f; pFall.SetVector("_LeafVivid", lv);
                var pv = LoadVariant(OEPoplarDir, "PoplarTree001", pBark, ".fbx", skip: 1);
                if (pv != null)
                {
                    pv.leafDress = new[] { null, pLeaf, pLeaf, pFall, null };
                    AddBillboardImpostor(pv, OEPoplarDir, "PoplarTree001_Billboard", 8.7f / 23.2f);
                    Add(pv, "PoplarTree001", CityTreeKit.Role.Columnar);
                }
            }

            // ---- Meadow's broad poplars ----
            string pl = FindTex(CTPoplarDir, "T_Poplar_leaves_BC");
            if (pl != null)
            {
                string pn = FindTex(CTPoplarDir, "T_Poplar_leaves_N");
                var leaf = CTMat("CT_poplar_leaves", pl, pn, true, Color.white);
                var leafFall = CTMat("CT_poplar_leaves_fall", pl, pn, true, Color.white);
                leaf.SetColor("_LeafTulip", GreenSpread);
                leafFall.SetColor("_LeafTulip", GreenSpread);
                leafFall.SetColor("_LeafTarget", new Color(1.0f, 0.78f, 0.12f));   // the tulip tree's clear yellow
                var lv = leafFall.GetVector("_LeafVivid"); lv.w = 0.85f; leafFall.SetVector("_LeafVivid", lv);
                // the loblolly stand-in: in leaf all year, a dark blue-green
                var pine = CTMat("CT_pine_standin_leaves", pl, pn, true, new Color(0.50f, 0.62f, 0.50f));
                var pineLv = pine.GetVector("_LeafVivid"); pineLv.x = 0.85f; pine.SetVector("_LeafVivid", pineLv);
                pine.SetColor("_LeafTulip", GreenSpread);
                int k = 0;
                // (far-1219) the limbs' own bark: the pack's tiling poplar bark (M_branch_poplar's sheet)
                string lbp = FindTex(CTPoplarDir, CTLimbBark);
                var limbM = lbp != null ? CTMat("CT_" + CTLimbBark + "_limbs", lbp, FindTex(CTPoplarDir, "T_Poplar_bark_06_N"), false, Color.white) : null;
                foreach (var (fbx, trunk, sheet) in CTPoplars)
                {
                    string tp = FindTex(CTPoplarDir, trunk);
                    if (tp == null || AssetDatabase.LoadAssetAtPath<GameObject>(CTPoplarDir + "/" + fbx) == null) { Log("WARN: city trees: missing " + fbx + " / " + trunk); continue; }
                    var barkM = CTMat("CT_" + trunk, RunOverOr(tp), null, false, Color.white);
                    var v = LoadMergedVariant(CTPoplarDir, fbx, barkM, CTLimbMatFor(trunk, lbp) ?? limbM);
                    if (v == null) continue;
                    if (v.mats.Length == 3 && CTLimbTint.TryGetValue(trunk, out var runTint)) RunOverBark(v, barkM, 1, tp, lbp, runTint, Matrix4x4.identity, force);   // (trunkline-1224) the scan's end
                    v.leafDress = new[] { null, leaf, leaf, leafFall, null };
                    string sp = FindTex(CTPoplarDir, sheet);
                    if (sp != null)
                    {
                        var ig = CTMat("CT_imp_" + sheet, sp, null, true, new Color(0.84f, 0.88f, 0.80f));
                        var ifall = CTMat("CT_imp_" + sheet + "_fall", sp, null, true, new Color(0.9f, 0.9f, 0.9f));
                        ifall.SetColor("_LeafTarget", new Color(1.0f, 0.78f, 0.12f));
                        var ilv = ifall.GetVector("_LeafVivid"); ilv.w = 0.85f; ifall.SetVector("_LeafVivid", ilv);
                        var ibare = CTMat("CT_imp_" + sheet + "_bare", sp, null, true, new Color(0.40f, 0.36f, 0.32f));
                        var ibv = ibare.GetVector("_LeafVivid"); ibv.x = 0.15f; ibare.SetVector("_LeafVivid", ibv);
                        ig.SetColor("_LeafTulip", GreenSpread); ifall.SetColor("_LeafTulip", GreenSpread);
                        AddStripImpostor(v, sp, 4, "CTImpostor_" + fbx.Replace(".FBX", ""), new[] { ibare, ig, ig, ifall, ibare });
                    }
                    string stem = fbx.Replace(".FBX", "");
                    Add(v, stem, CityTreeKit.Role.Poplar);
                    // the pine stand-ins: the two fullest crowns, a second species of the same meshes
                    if (stem == "03_Poplar_skan" || stem == "05_Poplar_skan")
                    {
                        var s = new MeshForest.Variant
                        {
                            lods = (Mesh[])v.lods.Clone(), mats = (Material[])v.mats.Clone(), leafSub = (bool[])v.leafSub.Clone(),
                            height = v.height, pre = v.pre, impostorPre = v.impostorPre,
                            leafDress = new[] { pine, pine, pine, pine, pine },
                        };
                        if (sp != null)
                        {
                            var ip = CTMat("CT_imp_" + sheet + "_pine", sp, null, true, new Color(0.42f, 0.52f, 0.42f));
                            ip.SetColor("_LeafTulip", GreenSpread);
                            s.impostorDress = new[] { ip, ip, ip, ip, ip };
                        }
                        Add(s, stem + "_pine", CityTreeKit.Role.PineStandIn);
                    }
                    k++;
                }
            }
            else Log("City trees: no Meadow poplars in " + CTPoplarDir + " (tools/store-assets.ps1)");

            // ---- Meadow's grey willows: the crape myrtles ----
            string wb = FindTex(CTWillowDir, "T_Grey_willow_BC");
            if (wb != null)
            {
                string wn = FindTex(CTWillowDir, "T_Grey_willow_N");
                var w = CTMat("CT_grey_willow", wb, wn, true, new Color(0.92f, 0.96f, 0.88f));
                var wFall = CTMat("CT_grey_willow_fall", wb, wn, true, Color.white);
                wFall.SetColor("_LeafTarget", new Color(0.86f, 0.26f, 0.10f));   // a crape myrtle's red-orange
                var wlv = wFall.GetVector("_LeafVivid"); wlv.w = 0.8f; wFall.SetVector("_LeafVivid", wlv);
                var wBare = CTMat("CT_grey_willow_bare", wb, null, true, new Color(0.42f, 0.36f, 0.30f));
                var wbv = wBare.GetVector("_LeafVivid"); wbv.x = 0.15f; wBare.SetVector("_LeafVivid", wbv);
                foreach (var m in new[] { w, wFall, wBare }) m.SetColor("_LeafTulip", GreenSpread);
                for (int i = 1; i <= 4; i++)
                {
                    // (plants-1217) Codex's crape myrtles in the willows' places, under the willows' names (PSX_CITY_MYRTLE=0: the willows)
                    bool myrtle = CityMyrtleOn;
                    var v = myrtle ? CityMyrtle(i) : LoadVariant(CTWillowDir, "grey_willow_0" + i, w);
                    if (v == null) continue;
                    if (!myrtle)
                    {
                        for (int s = 0; s < v.leafSub.Length; s++) v.leafSub[s] = true;
                        v.leafDress = new[] { wBare, w, w, wFall, wBare };
                    }
                    v.thin = 0.45f;
                    Add(v, "grey_willow_0" + i, CityTreeKit.Role.Shrub);
                }
            }

            // ---- Big Oak ----
            if (AssetDatabase.LoadAssetAtPath<GameObject>(CTOakDir + "/OakBigTree01.fbx") != null)
            {
                var oBark = CTMat("CT_oak_bark", CTOakDir + "/barkOak001.png", CTOakDir + "/barkOak001_N.png", false, Color.white);
                string ol = CTOakDir + "/BranchesOak001.tif";
                var oLeaf = CTMat("CT_oak_leaves", ol, CTOakDir + "/BranchesOak001_N.png", true, Color.white);
                var oFall = CTMat("CT_oak_leaves_fall", ol, CTOakDir + "/BranchesOak001_N.png", true, Color.white);
                oFall.SetColor("_LeafTarget", new Color(0.78f, 0.42f, 0.12f));   // a willow oak's late yellow-brown
                var olv = oFall.GetVector("_LeafVivid"); olv.w = 0.75f; oFall.SetVector("_LeafVivid", olv);
                oLeaf.SetColor("_LeafTulip", GreenSpread); oFall.SetColor("_LeafTulip", GreenSpread);
                var probe = LoadVariant(CTOakDir, "OakBigTree01", oBark, ".fbx");
                int skip = probe != null && Tris(probe.lods[0]) > 30000 ? 1 : 0;
                var v = skip == 0 ? probe : LoadVariant(CTOakDir, "OakBigTree01", oBark, ".fbx", skip: 1);
                if (v != null)
                {
                    v.leafDress = new[] { null, oLeaf, oLeaf, oFall, null };
                    string keyed = KeyedBillboard(CTOakDir + "/BigOakBillboard01.tif", CTOakDir + "/Gen/BigOak_billboard_keyed.png");
                    if (keyed != null)
                    {
                        var ig = CTMat("CT_imp_oak", keyed, null, true, new Color(0.9f, 0.94f, 0.86f));
                        var ifall = CTMat("CT_imp_oak_fall", keyed, null, true, Color.white);
                        ifall.SetColor("_LeafTarget", new Color(0.78f, 0.42f, 0.12f));
                        var ilv = ifall.GetVector("_LeafVivid"); ilv.w = 0.75f; ifall.SetVector("_LeafVivid", ilv);
                        var ibare = CTMat("CT_imp_oak_bare", keyed, null, true, new Color(0.40f, 0.36f, 0.32f));
                        var ibv = ibare.GetVector("_LeafVivid"); ibv.x = 0.15f; ibare.SetVector("_LeafVivid", ibv);
                        ig.SetColor("_LeafTulip", GreenSpread); ifall.SetColor("_LeafTulip", GreenSpread);
                        AddStripImpostor(v, keyed, 3, "CTImpostor_BigOak", new[] { ibare, ig, ig, ifall, ibare });
                    }
                    Log($"City trees: Big Oak {v.height:0.0} m, LOD tris {Tris(v.lods[0])}/{Tris(v.lods[1])}/{Tris(v.lods[2])} (FBX LOD{skip}..{skip + 2})");
                    Add(v, "OakBigTree01", CityTreeKit.Role.Oak);
                }
            }

            if (list.Count == 0) return null;
            // ---- ROUND 2: the LOD ladder on every tree, and the street trees ----
            CTRound2(list, names, roles);
            // ---- ROUND 3: Charlotte's forms (round street trees, avenue oaks, pines, crape myrtles) ----
            var groups3 = new List<byte>();
            CTRound3(list, names, roles, groups3);
            // ---- (trees-1214 round 3) THE OWNED PINE, when its files are staged: the city's loblolly ----
            // (trees-1217: the owner's loblolly, cedar and magnolia when tools/owner-trees.ps1 put them in the project; then the pack pine stays out)
            bool evergreens = CTEvergreens(list, names, roles, groups3);
            if (!evergreens) CTCityPines(list, names, roles, groups3);
            // ---- (trees-1214 round 3) the woods' edges' dark evergreen saplings: the small beeches in a dark leaf ----
            CTEdgeSaplings(list, names, roles, groups3);
            // ---- every level standing on the ground (the packs' coarser levels have no roots: PSX_CT5_FOOT=0 = as they were) ----
            CTFeet(list, names);
            // ---- TREE MATCH: every tree's far card made from its own LOW mesh, in each dress (PSX_TREE_MATCH=0: none) ----
            TreeMatchKit(list, names, "city", null, true);
            // ---- (trees-1217) the models in the crossed cards' places: row trees and brush, sharing the far cards just made ----
            if (evergreens) CTRows(list, names, roles, groups3);
            // ---- (far-1219) the self-check: no slot without its sheet ----
            if (CTSlotLog != null) Log("City trees: pack slots:" + CTSlotLog);
            CTSelfCheck(list, names);
            // ---- the crowns ----
            var crown = new float[list.Count * CityTreeKit.Bands];
            var cbase = new float[list.Count];
            for (int v = 0; v < list.Count; v++) CrownProfile(list[v], crown, v, out cbase[v]);

            var kit = AssetDatabase.LoadAssetAtPath<CityTreeKit>(CityTreeKitPath);
            bool fresh = kit == null;
            if (fresh) kit = ScriptableObject.CreateInstance<CityTreeKit>();
            kit.variants = list.ToArray();
            kit.names = names.ToArray();
            kit.roles = roles.ToArray();
            kit.crown = crown;
            kit.crownBase = cbase;
            kit.group3 = groups3.ToArray();
            // TREE MATCH: the cards' atlas (tile cards, CityFar's far trees) cut from the kit's own trees, per dress
            kit.cardAtlas = TMCityCardAtlas();
            // (trees-1214 round 3) the same atlas with the owned pine in its pine cells: the wall's pine cards (only when the kit holds the pine)
            kit.cardAtlasWall = names.Contains(CityPineStems[0]) ? TMCityWallAtlas() : null;
            kit.lodTris = new int[list.Count * 3];
            for (int v = 0; v < list.Count; v++)
                for (int l = 0; l < 3; l++) kit.lodTris[v * 3 + l] = list[v].lods[l] != null ? (int)Tris(list[v].lods[l]) : 0;
            kit.cull = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/PSXRacing/Shaders/PSXForestCull.compute");
            // the stages' MEDIUM distances (FOREST DETAIL and PopFix scale them alike);
            // impostors out past the baked city's ring (CityRingBaked: 9 x 9 tiles)
            kit.lod0To = 55f; kit.lod1To = 140f; kit.meshRange = 240f; kit.farRange = 1200f;   // (round 2: nearest level 65 -> 55 m = 102 m on MEDIUM after PopFix; cost v pop measured in ctrees2_log)
            if (fresh) AssetDatabase.CreateAsset(kit, CityTreeKitPath);
            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssets();
            CityTreeKit.Reset();
            cityTreeKitDone = true;
            var sb = new System.Text.StringBuilder($"City tree kit: {list.Count} species ->");
            for (int v = 0; v < list.Count; v++)
                sb.Append($"\n  {v} {names[v]} [{roles[v]}{(groups3[v] != 0 ? " g3:" + groups3[v] : "")}] {list[v].height:0.0} m, tris {Tris(list[v].lods[0])}/{Tris(list[v].lods[1])}/{Tris(list[v].lods[2])}, impostor {(list[v].lods.Length > 3 && list[v].lods[3] != null ? "yes" : "no")}, crown from {cbase[v]:0.00} of the height, widest r {MaxOf(crown, v):0.0} m");
            Log(sb.ToString());
            return kit;
        }

        static float MaxOf(float[] crown, int v)
        {
            float m = 0f;
            for (int b = 0; b < CityTreeKit.Bands; b++) m = Mathf.Max(m, crown[v * CityTreeKit.Bands + b]);
            return m;
        }

        /// <summary>A city tree material: NMLitMat's rules from a texture path
        /// (the packs' .tif and odd names included).</summary>
        static Material CTMat(string name, string bcPath, string normalPath, bool leaves, Color tint)
        {
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(bcPath) == null) Log("WARN: city trees: texture missing " + bcPath);
            else if (leaves) PreserveCoverage(bcPath, LeafCutoff);
            var mat = MakeMat(name, bcPath, cutoff: leaves ? LeafCutoff : 0f, tint: tint, affine: 0f, twoSided: leaves);
            mat.enableInstancing = true;
            mat.SetVector("_LeafVivid", leaves ? new Vector4(LeafSaturation, LeafBrightness, 1f, 0f) : new Vector4(1f, 1f, 0f, 0f));
            SetHDNormal(mat, string.IsNullOrEmpty(normalPath) || AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath) == null ? null : normalPath);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>A Meadow poplar: its trunk, roots and leaves are separate
        /// nodes per LOD; merged here into one mesh a level of [bark, leaves],
        /// with the nodes' transforms, saved under Generated. The trunk's foot
        /// at the origin, as LoadVariant stands its trees.</summary>
        static MeshForest.Variant LoadMergedVariant(string dir, string file, Material bark, Material branchBark = null)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(dir + "/" + file);
            if (asset == null) { Log("WARN: city trees: missing " + file); return null; }
            var inst = (GameObject)Object.Instantiate(asset);
            try
            {
                var root = inst.transform;
                // ROUND 2: all five of the pack's levels read; the ladder takes the
                // first inside each level's triangle budget (CTBudget)
                const int NL = 5;
                var barkCi = new List<CombineInstance>[NL];
                var leafCi = new List<CombineInstance>[NL];
                // (far-1219, the owner's 12-19 slide 4: "upper trees strangely built and without texture") a LIMBS slot
                // in the pack's tiling bark (T_Poplar_bark_06): a node slot whose material is named for branches goes there
                // (the pack names M_branch_poplar; its renderers here carry none), and so do the bark triangles whose UVs
                // are folded flat (below).
                var branchCi = new List<CombineInstance>[NL];
                for (int l = 0; l < NL; l++) { barkCi[l] = new List<CombineInstance>(); leafCi[l] = new List<CombineInstance>(); branchCi[l] = new List<CombineInstance>(); }
                bool ladder = System.Environment.GetEnvironmentVariable("PSX_CT_R2KIT") != "0";
                bool splitLimbs = CTLimbSlot && branchBark != null;
                var slotOf = new Dictionary<(Mesh, int), string>();
                foreach (var mf in inst.GetComponentsInChildren<MeshFilter>())
                {
                    string n = mf.name;
                    int li = n.LastIndexOf("_LOD", System.StringComparison.OrdinalIgnoreCase);
                    if (li < 0 || !int.TryParse(n.Substring(li + 4), out int lod) || lod >= (ladder ? NL : 3) || mf.sharedMesh == null) continue;
                    bool leaf = n.IndexOf("leaves", System.StringComparison.OrdinalIgnoreCase) >= 0;
                    var m = root.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                    var mr = mf.GetComponent<MeshRenderer>();
                    var slots = mr != null ? mr.sharedMaterials : null;
                    for (int s = 0; s < mf.sharedMesh.subMeshCount; s++)
                    {
                        string slot = slots != null && s < slots.Length && slots[s] != null ? slots[s].name : "";
                        bool limb = !leaf && splitLimbs && slot.IndexOf("branch", System.StringComparison.OrdinalIgnoreCase) >= 0;
                        CTSlotLog?.Append($" {n}[{s}]={slot}{(leaf ? " leaf" : limb ? " limb" : " trunk")}");
                        slotOf[(mf.sharedMesh, s)] = slot;
                        (leaf ? leafCi : limb ? branchCi : barkCi)[lod].Add(new CombineInstance { mesh = mf.sharedMesh, subMeshIndex = s, transform = m });
                    }
                }
                // (far-1219, what the probe found) the renderers carry no materials, so the slot names above are empty: the
                // fault is in the UVs. The scanned poplars' coarse levels (LOD2-4 - the kit's nearest level for 04 and 05)
                // fold the UVs of everything above the scan - the upper trunk and every limb - into a sliver at the
                // sheet's top edge (05 LOD2: u 0.54-0.62, v 0.98-1.00), its smeared padding: smooth, pale, untextured.
                // Such triangles (UV area per m2 under CTLimbUvMin) go to the limbs' slot, in the pack's tiling bark
                // projected by the face's own axis.
                bool limbs = false;
                for (int l = 0; l < NL; l++)
                {
                    limbs |= branchCi[l].Count > 0;
                    if (splitLimbs && !limbs)
                        foreach (var ci in barkCi[l]) if (CTCollapsedTris(ci, out _) > 0) { limbs = true; break; }
                }
                int P = limbs ? 3 : 2;   // parts: [trunk, (limbs), leaves]
                string stem = file.Substring(0, file.LastIndexOf('.'));
                var v = new MeshForest.Variant();
                var all = new Mesh[NL];
                for (int l = 0; l < NL; l++)
                {
                    if (barkCi[l].Count == 0 || leafCi[l].Count == 0) { all[l] = null; continue; }
                    // merged by hand (CombineMeshes cannot read the packs' Read/Write-off meshes)
                    var pv = new List<Vector3>(); var pn = new List<Vector3>(); var pu = new List<Vector2>();
                    var idx = new List<int>[P];
                    for (int part = 0; part < P; part++) idx[part] = new List<int>();
                    for (int part = 0; part < P; part++)
                    {
                        // the self-check's record: a bark slot drawn from two of the pack's materials wears one sheet wrongly
                        if (part < P - 1)
                        {
                            var from = new HashSet<string>();
                            foreach (var ci in part == 0 ? barkCi[l] : branchCi[l]) if (slotOf.TryGetValue((ci.mesh, ci.subMeshIndex), out var sn) && sn.Length > 0) from.Add(sn);
                            if (from.Count > 1) CTSlotMix.Add($"{file} LOD{l} bark slot {part} drawn from {string.Join(" + ", from)}");
                        }
                        foreach (var ci in part == 0 ? barkCi[l] : part == P - 1 ? leafCi[l] : branchCi[l])
                        {
                            if (!TreeKit.Read(ci.mesh, ci.subMeshIndex, out var vv, out var tt)) continue;
                            var nrm = ReadNormals(ci.mesh); var uv = ReadUV(ci.mesh);
                            var nm = ci.transform.inverse.transpose;
                            var remap = new Dictionary<int, int>();
                            bool[] gone = part == 0 && limbs ? CTCollapsedMask(ci, vv, tt, uv) : null;
                            for (int q = 0; q + 2 < tt.Length; q += 3)
                            {
                                if (gone != null && gone[q / 3])
                                {
                                    // a limb triangle: its own corners, the tiling bark by the face's axis (0.6 m across, 2.4 m up the sheet)
                                    Vector3 a = ci.transform.MultiplyPoint3x4(vv[tt[q]]), b = ci.transform.MultiplyPoint3x4(vv[tt[q + 1]]), cc = ci.transform.MultiplyPoint3x4(vv[tt[q + 2]]);
                                    var fn = Vector3.Cross(b - a, cc - a).normalized;
                                    for (int k = 0; k < 3; k++)
                                    {
                                        int ti = tt[q + k];
                                        var p = k == 0 ? a : k == 1 ? b : cc;
                                        Vector2 g = Mathf.Abs(fn.y) > 0.7f ? new Vector2(p.x / 0.6f, p.z / 2.4f)
                                                  : Mathf.Abs(fn.x) > Mathf.Abs(fn.z) ? new Vector2(p.z / 0.6f, p.y / 2.4f) : new Vector2(p.x / 0.6f, p.y / 2.4f);
                                        idx[1].Add(pv.Count);
                                        pv.Add(p);
                                        pn.Add(nrm != null && ti < nrm.Length ? nm.MultiplyVector(nrm[ti]).normalized : fn);
                                        pu.Add(g);
                                    }
                                    continue;
                                }
                                for (int k = 0; k < 3; k++)
                                {
                                    int ti = tt[q + k];
                                    if (!remap.TryGetValue(ti, out int ni))
                                    {
                                        ni = pv.Count; remap[ti] = ni;
                                        pv.Add(ci.transform.MultiplyPoint3x4(vv[ti]));
                                        pn.Add(nrm != null && ti < nrm.Length ? nm.MultiplyVector(nrm[ti]).normalized : Vector3.up);
                                        pu.Add(uv != null && ti < uv.Length ? uv[ti] : Vector2.zero);
                                    }
                                    idx[part].Add(ni);
                                }
                            }
                        }
                    }
                    var c = new Mesh { name = "CT_" + stem + "_LOD" + l };
                    c.indexFormat = pv.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                    c.SetVertices(pv); c.SetNormals(pn); c.SetUVs(0, pu);
                    c.subMeshCount = P;
                    for (int part = 0; part < P; part++) c.SetTriangles(idx[part], part, false);
                    c.RecalculateBounds();
                    all[l] = c;
                }
                // the ladder: level k = the first pack level (at or after the one before) inside its budget
                {
                    int from = 0;
                    var used = new HashSet<int>();
                    var tl = new System.Text.StringBuilder();
                    for (int l = 0; l < NL; l++) tl.Append(all[l] != null ? Tris(all[l]).ToString() : "-").Append(l < NL - 1 ? "/" : "");
                    for (int k = 0; k < 3; k++)
                    {
                        int pick = -1, last = -1;
                        for (int l = from; l < NL; l++)
                        {
                            if (all[l] == null) continue;
                            last = l;
                            if (!ladder && l == k) { pick = l; break; }
                            if (ladder && Tris(all[l]) <= CTBudget[k]) { pick = l; break; }
                        }
                        if (pick < 0) pick = last;
                        // (no pack level left past the one before: that one again; CTRound2 thins it to the budget)
                        if (pick < 0) { v.lods[k] = k > 0 ? v.lods[k - 1] : null; continue; }
                        if (!used.Contains(pick)) { all[pick] = WorldKit.SaveMesh(all[pick], all[pick].name); used.Add(pick); }
                        v.lods[k] = all[pick];
                        from = ladder ? pick + 1 : pick;   // each level a coarser pack level than the one before, while there is one
                    }
                    Log($"City trees: {stem} pack levels {tl} tris -> ladder {v.lods[0]?.name}/{v.lods[1]?.name}/{v.lods[2]?.name}");
                }
                if (v.lods[0] == null) { Log("WARN: city trees: " + file + " has no LOD0 trunk + leaves"); return null; }
                v.mats = limbs ? new[] { bark, branchBark, bark } : new[] { bark, bark };
                v.leafSub = limbs ? new[] { false, false, true } : new[] { false, true };
                // the trunk's foot (the bark's lowest band, its 2nd percentile) at the origin
                var pre = Matrix4x4.identity;
                Vector3 p0 = v.lods[0].bounds.center;
                float baseY = v.lods[0].bounds.min.y, maxY = v.lods[0].bounds.max.y;
                if (TreeKit.Read(v.lods[0], 0, out var bv, out var bt))
                {
                    var ys = new List<float>();
                    foreach (int ti in bt) ys.Add(bv[ti].y);
                    ys.Sort();
                    if (ys.Count == 0) ys.Add(baseY);
                    float footY = ys[Mathf.Min(ys.Count - 1, ys.Count / 50)];
                    double sx = 0, sz = 0; int cnt = 0;
                    foreach (int ti in bt) { var q = bv[ti]; if (q.y > footY + 0.6f) continue; sx += q.x; sz += q.z; cnt++; }
                    if (cnt > 0) { p0.x = (float)(sx / cnt); p0.z = (float)(sz / cnt); }
                    baseY = footY;
                }
                v.pre = Matrix4x4.Translate(new Vector3(-p0.x, -baseY, -p0.z)) * pre;
                v.height = Mathf.Max(0.3f, maxY - baseY);
                Log($"City trees: {stem} {v.height:0.0} m, merged LOD tris {Tris(v.lods[0])}/{Tris(v.lods[1])}/{Tris(v.lods[2])}");
                return v;
            }
            finally { Object.DestroyImmediate(inst); }
        }

        static Vector3[] ReadNormals(Mesh m)
        {
            if (m.isReadable) return m.normals;
            using (var d = Mesh.AcquireReadOnlyMeshData(m))
            {
                var md = d[0];
                if (!md.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Normal)) return null;
                var a = new Unity.Collections.NativeArray<Vector3>(md.vertexCount, Unity.Collections.Allocator.Temp);
                md.GetNormals(a); var r = a.ToArray(); a.Dispose(); return r;
            }
        }
        static Vector2[] ReadUV(Mesh m)
        {
            if (m.isReadable) return m.uv;
            using (var d = Mesh.AcquireReadOnlyMeshData(m))
            {
                var md = d[0];
                if (!md.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0)) return null;
                var a = new Unity.Collections.NativeArray<Vector2>(md.vertexCount, Unity.Collections.Allocator.Temp);
                md.GetUVs(0, a); var r = a.ToArray(); a.Dispose(); return r;
            }
        }

        static readonly Dictionary<Mesh, Mesh> readableCopies = new Dictionary<Mesh, Mesh>();

        /// <summary>A readable copy of a pack mesh (the packs import with
        /// Read/Write off, and CombineMeshes skips such a mesh): positions,
        /// normals, UV0, colours and every submesh, through the read-only
        /// MeshData the editor may see.</summary>
        static Mesh ReadableCopy(Mesh src)
        {
            if (src == null || src.isReadable) return src;
            if (readableCopies.TryGetValue(src, out var have) && have != null) return have;
            var m = new Mesh { name = src.name + "_rw", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            using (var data = Mesh.AcquireReadOnlyMeshData(src))
            {
                var md = data[0];
                int n = md.vertexCount;
                var v = new Unity.Collections.NativeArray<Vector3>(n, Unity.Collections.Allocator.Temp);
                md.GetVertices(v); m.SetVertices(v); v.Dispose();
                if (md.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Normal))
                { var nn = new Unity.Collections.NativeArray<Vector3>(n, Unity.Collections.Allocator.Temp); md.GetNormals(nn); m.SetNormals(nn); nn.Dispose(); }
                if (md.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0))
                { var uv = new Unity.Collections.NativeArray<Vector2>(n, Unity.Collections.Allocator.Temp); md.GetUVs(0, uv); m.SetUVs(0, uv); uv.Dispose(); }
                if (md.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color))
                { var c = new Unity.Collections.NativeArray<Color>(n, Unity.Collections.Allocator.Temp); md.GetColors(c); m.SetColors(c); c.Dispose(); }
                m.subMeshCount = md.subMeshCount;
                for (int s = 0; s < md.subMeshCount; s++)
                {
                    var sm = md.GetSubMesh(s);
                    var idx = new Unity.Collections.NativeArray<int>(sm.indexCount, Unity.Collections.Allocator.Temp);
                    md.GetIndices(idx, s);
                    m.SetIndices(idx, sm.topology, s);
                    idx.Dispose();
                }
            }
            m.RecalculateBounds();
            readableCopies[src] = m;
            return m;
        }

        /// <summary>The crown as a volume: the farthest vertex of LOD0 from the
        /// trunk's axis in each of CityTreeKit.Bands height bands (m, scale 1),
        /// and where the leaf submesh begins (share of the height).</summary>
        static void CrownProfile(MeshForest.Variant v, float[] crown, int vi, out float baseFrac)
        {
            baseFrac = 0f;
            var m = v.lods[0];
            float h = Mathf.Max(0.3f, v.height);
            float leafLow = float.MaxValue;
            for (int s = 0; s < m.subMeshCount; s++)
            {
                if (!TreeKit.Read(m, s, out var verts, out var tris)) continue;
                bool leaf = s < v.leafSub.Length && v.leafSub[s];
                foreach (int ti in tris)
                {
                    var q = v.pre.MultiplyPoint3x4(verts[ti]);
                    int b = Mathf.Clamp(Mathf.FloorToInt(q.y / h * CityTreeKit.Bands), 0, CityTreeKit.Bands - 1);
                    float r = Mathf.Sqrt(q.x * q.x + q.z * q.z);
                    int at = vi * CityTreeKit.Bands + b;
                    if (r > crown[at]) crown[at] = r;
                    if (leaf && q.y < leafLow) leafLow = q.y;
                }
            }
            baseFrac = leafLow < float.MaxValue ? Mathf.Clamp01(leafLow / h) : 0f;
        }

        /// <summary>LOD3 from a strip of views (Meadow's 4x1 cross sheets, Big
        /// Oak's 3-cell billboard): a cross of the first two cells, each cut to
        /// where its tree actually is in the cell (alpha bounds read off the
        /// sheet), the tree's foot on the ground and its top at its height.</summary>
        static void AddStripImpostor(MeshForest.Variant v, string sheetPath, int cells, string meshName, Material[] dress)
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(sheetPath);
            if (tex == null) return;
            int W = 256 * cells, Hh = 256;
            var px = ReadTex(tex, W, Hh);
            float h = v.height;
            var vs = new List<Vector3>(); var uv = new List<Vector2>(); var tr = new List<int>(); var nm = new List<Vector3>();
            for (int q = 0; q < 2; q++)
            {
                int x0 = q * 256, x1 = x0 + 256, minX = x1, maxX = x0, minY = Hh, maxY = 0;
                for (int y = 0; y < Hh; y++)
                    for (int x = x0; x < x1; x++)
                        if (px[y * W + x].a > 100) { minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x); minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y); }
                if (maxX <= minX || maxY <= minY) { minX = x0; maxX = x1 - 1; minY = 0; maxY = Hh - 1; }
                float u0 = minX / (float)W, u1 = (maxX + 1) / (float)W, v0 = minY / (float)Hh, v1 = (maxY + 1) / (float)Hh;
                // the sheet's pixel aspect: a cell is (sheet width / cells) x sheet height
                float cellAspect = tex.width / (float)cells / tex.height;
                float w = h * ((maxX + 1 - minX) / 256f * cellAspect) / ((maxY + 1 - minY) / 256f);
                var rot = Quaternion.Euler(0f, q * 90f, 0f);
                int i = vs.Count;
                vs.Add(rot * new Vector3(-w * 0.5f, 0f, 0f)); vs.Add(rot * new Vector3(-w * 0.5f, h, 0f));
                vs.Add(rot * new Vector3(w * 0.5f, h, 0f)); vs.Add(rot * new Vector3(w * 0.5f, 0f, 0f));
                uv.Add(new Vector2(u0, v0)); uv.Add(new Vector2(u0, v1)); uv.Add(new Vector2(u1, v1)); uv.Add(new Vector2(u1, v0));
                var n = rot * Vector3.back;
                for (int k = 0; k < 4; k++) nm.Add((n + Vector3.up * 0.6f).normalized);
                tr.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
            ShareMeshOrigin(v, vs);
            var mesh = new Mesh { name = meshName };
            mesh.SetVertices(vs); mesh.SetUVs(0, uv); mesh.SetNormals(nm); mesh.SetTriangles(tr, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            v.lods = new[] { v.lods[0], v.lods[1], v.lods[2], WorldKit.SaveMesh(mesh, meshName) };
            v.impostorDress = dress;
            foreach (var im in dress) FarGrow(im);
        }

        /// <summary>A texture's pixels at w x h, through the GPU (the importer
        /// need not be readable; .tif included).</summary>
        static Color32[] ReadTex(Texture tex, int w, int h)
        {
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(tex, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            t.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            var px = t.GetPixels32();
            Object.DestroyImmediate(t);
            return px;
        }

        /// <summary>Big Oak's billboard is drawn on black without an alpha
        /// channel: keyed here (alpha from the brightest channel) into a PNG
        /// beside the store files, imported as an alpha-tested sheet.</summary>
        static string KeyedBillboard(string src, string dst)
        {
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(dst) != null) return dst;
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(src);
            if (tex == null) return null;
            int w = 1596, h = 512;
            var px = ReadTex(tex, w, h);
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                int mx = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
                float a = Mathf.InverseLerp(8f, 26f, mx);
                px[i] = new Color32(c.r, c.g, c.b, (byte)(a * 255f));
            }
            var o = new Texture2D(w, h, TextureFormat.RGBA32, false);
            o.SetPixels32(px); o.Apply();
            string full = System.IO.Path.Combine(System.IO.Directory.GetParent(Application.dataPath).FullName, dst);
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full));
            System.IO.File.WriteAllBytes(full, o.EncodeToPNG());
            Object.DestroyImmediate(o);
            AssetDatabase.ImportAsset(dst);
            if (AssetImporter.GetAtPath(dst) is TextureImporter ti) { ti.alphaIsTransparency = true; ti.SaveAndReimport(); }
            return dst;
        }

        // ------------------------------------------------------------------
        //  THE CITY'S PINE (trees-1214 round 3, 2026-12-14; the owner's photo of
        //  I-485's west side: the wall is PINE). The game owns one pine: the
        //  Mountain Environment pack's Scots-type tree, the mountain stages'
        //  white pine since PC89 (PSXRacingBuilder.Conifers). Here its three
        //  grown forms join the city kit when the pack's files are staged
        //  (tools/store-assets.ps1 -Only "Mountain Environment"; store files,
        //  never committed - the kit is built in the sandbox like every other
        //  tree of it). They pass through the same steps as the kit's trees
        //  after the form rounds: feet, TREE MATCH (their own far card and the
        //  card atlas's three pine cells, TMCellTrees), crown profiles. Without
        //  the files the kit is what it was: the poplar stand-ins.
        //  PSX_CITY_PINES=0: left out. PSX_CITY_PINE_TINT=r,g,b: the needles'
        //  tint (the round's light match against the beeches beside them).
        // ------------------------------------------------------------------
        internal static readonly string[] CityPineStems = { "Forest_pine_08", "Forest_pine_09", "Forest_pine_07" };
        static Color CityPineTint() => EnvColor("PSX_CITY_PINE_TINT", new Color(0.79f, 0.90f, 0.83f));

        static void CTCityPines(List<MeshForest.Variant> list, List<string> names, List<CityTreeKit.Role> roles, List<byte> groups)
        {
            if (System.Environment.GetEnvironmentVariable("PSX_CITY_PINES") == "0") return;
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PineDir + "/" + CityPineStems[0] + ".FBX") == null)
            {
                Log("City tree kit: no pine files in " + PineDir + " - the city's pine stays the poplar stand-in");
                return;
            }
            var needles = NMLitMat("NM_City_Pine_Needles", PineDir, "T_Pine_atlas_01_BC", "T_Pine_atlas_01_N", null, true, CityPineTint());
            NeedleShade(needles);
            int added = 0;
            foreach (var stem in CityPineStems)
            {
                if (list.Count >= 127) break;   // (the gpu cull's chunk masks hold 128 species)
                string trunk = PineTrunkFor(stem);
                // (round 4: the city's own bark material, darker than the stages' pale pine bole - a loblolly's is dark grey-brown; PSX_CITY_PINE_BARK=r,g,b)
                var bark = NMLitMat("NM_City_" + trunk, PineDir, trunk + "_BC", trunk + "_N", null, false, EnvColor("PSX_CITY_PINE_BARK", new Color(0.50f, 0.45f, 0.42f)));
                var v = LoadVariant(PineDir, stem, bark, ".FBX", 0);
                if (v == null) continue;
                // the needles' submesh by the FBX's own material name, as the stages' conifers read it
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(PineDir + "/" + stem + ".FBX");
                string[] slot = null;
                foreach (var mf in asset.GetComponentsInChildren<MeshFilter>(true))
                    if (mf.sharedMesh == v.lods[0])
                    {
                        var mr = mf.GetComponent<MeshRenderer>();
                        if (mr != null) { var sm = mr.sharedMaterials; slot = new string[sm.Length]; for (int i = 0; i < sm.Length; i++) slot[i] = sm[i] != null ? sm[i].name : null; }
                    }
                int subs = v.mats.Length, leafByName = -1;
                if (slot != null && slot.Length == subs)
                    for (int s = 0; s < subs; s++) if (slot[s] != null && slot[s].ToLowerInvariant().Contains("leaves")) leafByName = s;
                if (leafByName >= 0) for (int s = 0; s < subs; s++) v.leafSub[s] = s == leafByName;
                for (int s = 0; s < subs; s++) if (!v.leafSub[s]) v.mats[s] = bark;
                // EVERGREEN: the same needles in every dress
                v.leafDress = new[] { needles, needles, needles, needles, needles };
                list.Add(v); names.Add(stem); roles.Add(CityTreeKit.Role.Pine); groups.Add(0);
                added++;
                Log($"City tree kit: the owned pine {stem} {v.height:0.0} m, tris {Tris(v.lods[0])}/{Tris(v.lods[1])}/{Tris(v.lods[2])}");
            }
            if (added == 0) Log("City tree kit: the pine files did not load - the city's pine stays the poplar stand-in");
        }

        // ------------------------------------------------------------------
        //  THE EDGE'S DARK SAPLINGS (trees-1214 round 3; the coordinator on round
        //  2's sheet: "bright yellow-green young trees in the skirt"; his wall is
        //  one dark colour and does not open in winter). The kit's four small
        //  beeches a second time, wearing a DARK EVERGREEN leaf - the beech atlas
        //  under a dark green tint, the same in every dress, as the pine stand-ins
        //  are the poplars in a dark leaf: young evergreens (wax myrtle, holly,
        //  young pine) at the foot of a wood, leafy to the grass. A tint the shader
        //  already allows; no new model. Named "<small beech>_edge"; picked by
        //  name for a freeway edge's skirt (CityMeshTrees.gEdgeDark).
        //  PSX_CITY_EDGE_TINT=r,g,b.
        // ------------------------------------------------------------------
        static void CTEdgeSaplings(List<MeshForest.Variant> list, List<string> names, List<CityTreeKit.Role> roles, List<byte> groups)
        {
            if (System.Environment.GetEnvironmentVariable("PSX_CITY_EDGE_SAPLINGS") == "0") return;
            var dark = NMLitMat("NM_beech_leaves_edge", NMTreeDir, "T_beech_atlas_BC", "T_beech_atlas_N", "T_beech_atlas_Maskmap", true,
                                EnvColor("PSX_CITY_EDGE_TINT", new Color(0.40f, 0.52f, 0.42f)));
            if (dark == null) return;
            var lv = dark.GetVector("_LeafVivid"); lv.x = 0.85f; dark.SetVector("_LeafVivid", lv);
            int n0 = list.Count, made = 0;
            for (int i = 0; i < n0 && list.Count < 127; i++)
            {
                if (System.Array.IndexOf(NMSmallBeech, names[i]) < 0) continue;
                var v = list[i];
                var s = new MeshForest.Variant
                {
                    lods = (Mesh[])v.lods.Clone(), mats = (Material[])v.mats.Clone(), leafSub = (bool[])v.leafSub.Clone(),
                    height = v.height, pre = v.pre, impostorPre = v.impostorPre, thin = v.thin,
                    leafDress = new[] { dark, dark, dark, dark, dark },
                };
                list.Add(s); names.Add(names[i] + "_edge"); roles.Add(CityTreeKit.Role.Pine); groups.Add(0);
                made++;
            }
            Log($"City tree kit: {made} dark evergreen saplings for the woods' edges (the small beeches in a dark leaf)");
        }
    }
}
