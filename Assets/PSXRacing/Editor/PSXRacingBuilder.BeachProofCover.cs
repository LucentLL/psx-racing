using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using PSXRacing;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE BEACH PROOF STRETCH's cover and placed pieces (PSXRacingBuilder.BeachProof.cs has the ground and the
    /// switch). The demo terrain's numbers (scratch demobench1203 coast_terrain_analysis.txt): in its dune fields a
    /// third of the 0.49 m cells hold grass, ~5 tufts a square metre where set, 1.6 a square metre overall - grass in
    /// PATCHES, bare sand between. Here: grass in patches (two octaves of noise, more on the crests and back slopes),
    /// sea holly among it, beach rose and buckthorn in belts on the back slopes, a few crooked pines far back,
    /// driftwood in the hollows, the rope fence along the dune foot. Everything lit as the ground it stands on
    /// (_LeafVivid.z -1), every level hand-over dithered, the whole stretch inside the draw range (no plant ends
    /// inside it).
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        static Color BPPlantTint => EnvColor("PSX_BEACHPROOF_PLANTTINT", new Color(0.86f, 0.86f, 0.82f));
        static Color BPScrubTint => EnvColor("PSX_BEACHPROOF_SCRUBTINT", new Color(1.0f, 1.0f, 0.95f));
        /// <summary>The level distances (m, x FOREST DETAIL): LOD0 past the stretch's width, the mesh range past its length.</summary>
        const float BPLod0 = 20f, BPLod1 = 90f, BPRange = 420f;

        static string BuildBeachProofCover(Transform parent, float from, float to, List<Rect> keep)
        {
            const string G = CoastDir + "/Grass", B = CoastDir + "/Bushes", P = CoastDir + "/Pines", W = CoastDir + "/Wrack";
            foreach (var t in new[] { G + "/T_beach_grass_01_BC_O.png", G + "/T_beach_grass_02_BC_O.png", G + "/T_dune_plants_misc_BC_O.png",
                                      B + "/T_beach_rose_BC_O.png", B + "/T_sea_buckthorn_BC_O.png", P + "/T_Pine_atlas_02_BC.tga",
                                      W + "/T_beach_driftwood_01_BC.png" })
                CapImport(t, 2048);
            var tint = BPPlantTint; var st = BPScrubTint;
            // THE PLANTS' ALBEDO against the sand they stand on (12-04 resume): each leaf sheet's opaque texels' mean
            // luminance brought to BPPlantRel of the inner sands' (BPInnerLum), so a tuft and the sand behind it differ
            // by albedo only by that share and the light path does the rest (PSX_BEACHPROOF_PLANTTINT overrides)
            float rel = EnvFloat("PSX_BEACHPROOF_PLANTREL", 0.85f);
            // the grass's density (1 = the demo's ~5 a m2 inside a patch); the cost setting
            float grassDens = EnvFloat("PSX_BEACHPROOF_GRASSDENS", 1f);
            // (12-04 light match, TRIED) the grass and holly set square to the slope they stand on, so their (upright) normals
            // are the ground's own and take the sun as the sand beside them does - a tuft on a dune face upright took
            // the flat ground's sun while the face behind it took the slope's (noon mid 0.6, dusk near 0.7)
            // MEASURED WORSE (run 7: noon 0.35-0.70 against 0.46-1.03 upright) - off; PSX_BEACHPROOF_TILT=1 for the test
            bool plantTilt = System.Environment.GetEnvironmentVariable("PSX_BEACHPROOF_TILT") == "1";
            bool fixedTint = !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("PSX_BEACHPROOF_PLANTTINT"));
            var tints = new List<string>();
            Material Mat(string name, string dir, string bc, bool leaves, Color c)
            {
                // THE FAR-DARK SHEETS: the pack's leaf sheets are black where they are transparent, and every mip past
                // the first averages that black into the blades (a tuft 60 m off read 0.5-0.6 of the sand behind it).
                // A copy with the opaque texels' mean colour under the transparent ones (alpha kept), in Coast/Gen.
                if (leaves && System.Environment.GetEnvironmentVariable("PSX_BEACHPROOF_SHEETFILL") != "0")
                {
                    string filled = BPFilledSheet(FindTex(dir, bc));
                    if (filled != null) { dir = System.IO.Path.GetDirectoryName(filled).Replace('\\', '/'); bc = System.IO.Path.GetFileNameWithoutExtension(filled); }
                }
                if (leaves && !fixedTint)
                {
                    var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(FindTex(dir, bc) ?? "");
                    float om = TexOpaqueLum(tex);
                    float k = Mathf.Clamp(BPInnerLum * rel / Mathf.Max(om, 1e-3f), 0.4f, 3f);
                    c = new Color(k, k, k, 1f).gamma;
                    tints.Add($"{bc} opaque {om:0.000} x{k:0.00}");
                }
                var m = NMLitMat(name, dir, bc, null, null, leaves, c, maskIsHdrp: false);
                // lit as the ground it stands on: no wrap / translucency (z 1), no canopy over it (z 0 = a trunk under
                // a crown: half the sky, a third of the sun past the leaf map - the 12-03 plants' "far dark")
                // (x: the pack's grass reads silver-grey in its demo, ours green: a little less saturation on the leaves)
                m.SetVector("_LeafVivid", new Vector4(leaves ? EnvFloat("PSX_BEACHPROOF_LEAFSAT", 0.8f) : 1f, 1f, -1f, 0f));
                EditorUtility.SetDirty(m);
                return m;
            }
            var grass1 = Mat("BP_beach_grass_01", G, "T_beach_grass_01_BC_O", true, tint);
            var grass2 = Mat("BP_beach_grass_02", G, "T_beach_grass_02_BC_O", true, tint);
            var misc = Mat("BP_dune_plants_misc", G, "T_dune_plants_misc_BC_O", true, tint);
            var rose = Mat("BP_beach_rose", B, "T_beach_rose_BC_O", true, st);
            var buck = Mat("BP_sea_buckthorn", B, "T_sea_buckthorn_BC_O", true, st);
            var needles = Mat("BP_pine_needles", P, "T_Pine_atlas_02_BC", true, st);
            var bark = Mat("BP_pine_bark", P, "T_beach_pine_bark_01_BC", false, EnvColor("PSX_BEACHPROOF_BARKTINT", new Color(0.82f, 0.80f, 0.78f)));
            var drift = Mat("BP_driftwood", W, "T_beach_driftwood_01_BC", false, EnvColor("PSX_BEACHPROOF_WOODTINT", new Color(0.92f, 0.90f, 0.86f)));

            var list = new List<MeshForest.Variant>();
            var gs = new List<int>[6];
            for (int i = 0; i < 6; i++) gs[i] = new List<int>();
            void Add(int g, string dir, string stem, Material mat, bool foliage, bool shadows, Material leaf = null)
            {
                var v = BeachVariant(dir, stem, mat);
                if (v == null) return;
                if (foliage)
                {
                    var lm = leaf ?? mat;
                    if (leaf == null) for (int s = 0; s < v.leafSub.Length; s++) v.leafSub[s] = true;
                    v.leafDress = new[] { lm, lm, lm, lm, lm };
                }
                // no draw limit of its own and no thinning: the whole stretch (300 m) sits inside the mesh range
                v.maxDist = 0f; v.thin = 0f; v.shadows = shadows;
                gs[g].Add(list.Count); list.Add(v);
            }
            // (12-04 cost) 13 species, not 36: the edit-mode draw costs by species x level, and two or three forms
            // of each read as the same variety from the road
            foreach (var i in new[] { 1, 2 }) Add(0, G, "beach_grass_01_" + i, grass1, true, false);
            foreach (var i in new[] { 1, 3 }) Add(0, G, "beach_grass_02_" + i, grass2, true, false);
            Add(0, G, "beach_grass_03_1", misc, true, false);
            Add(1, G, "sea_holly_01", misc, true, false);
            foreach (var i in new[] { 1, 3 }) Add(2, B, "beach_rose_0" + i, rose, true, false);
            foreach (var i in new[] { 1, 2 }) Add(2, B, "sea_buckthorn_0" + i, buck, true, false);
            foreach (var p in new[] { "crooked_01", "small_01" })
                Add(3, P, "Pine_beach_" + p, bark, true, true, needles);
            foreach (var i in new[] { 1, 3, 5 }) Add(4, W, "beach_driftwood_0" + i, drift, false, true);
            if (list.Count == 0) return "COVER: no Coast plants loaded";
            var kit = list.ToArray();
            System.IO.Directory.CreateDirectory(CoastDir + "/Gen");
            var clean = new Dictionary<Mesh, Mesh>();
            for (int vi = 0; vi < kit.Length; vi++)
            {
                bool foliage = !gs[4].Contains(vi);
                for (int l = 0; l < kit[vi].lods.Length; l++)
                {
                    var src = kit[vi].lods[l];
                    if (src == null) continue;
                    if (!clean.TryGetValue(src, out var dst)) { dst = BeachCleanMesh(src, foliage ? FoliageUp : 0f); clean[src] = dst; }
                    kit[vi].lods[l] = dst;
                }
            }

            var inst = new List<Vector4>(); var sv = new List<Vector2>(); var tilt = new Dictionary<int, Vector2>();
            int[] count = new int[6];
            int rejSolid = 0, rejMiss = 0;
            uint seed = 0x2545F491u;
            float Rand() { seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5; return (seed & 0xFFFFFF) / 16777216f; }
            float Noise(float x, float z, float scale, float ox, float oz) => Mathf.PerlinNoise(x / scale + ox, z / scale + oz);

            bool Plant(int g, float x, float z, float sink, float scale, bool flat)
            {
                var vs = gs[g];
                if (vs.Count == 0) return false;
                if (!Physics.Raycast(new Vector3(x, 400f, z), Vector3.down, out RaycastHit hit, 900f)) { rejMiss++; return false; }
                if (hit.collider.name != "GroundN_BPnew") { rejSolid++; return false; }
                int v = vs[Mathf.Min(vs.Count - 1, (int)(Rand() * vs.Count))];
                float yaw = Rand() * 360f;
                int idx = inst.Count;
                inst.Add(new Vector4(x, hit.point.y - sink, z, yaw));
                sv.Add(new Vector2(scale, v));
                if (flat)
                {
                    var q = Quaternion.Euler(0f, -yaw, 0f) * hit.normal;
                    tilt[idx] = new Vector2(Mathf.Atan2(q.z, q.y) * Mathf.Rad2Deg, -Mathf.Atan2(q.x, q.y) * Mathf.Rad2Deg);
                }
                count[g]++;
                return true;
            }
            // the sites: a jittered grid over the stretch's bounds, each tested against the stretch and its rule
            var bmin = new Vector2(float.MaxValue, float.MaxValue); var bmax = new Vector2(float.MinValue, float.MinValue);
            int st0 = Mathf.Clamp(Mathf.FloorToInt(from / Spacing), 0, stageWp.Count - 1), st1 = Mathf.Clamp(Mathf.CeilToInt(to / Spacing), 0, stageWp.Count - 1);
            for (int i = st0; i <= st1; i++) { var p = stageWp[i]; bmin = Vector2.Min(bmin, new Vector2(p.x, p.z)); bmax = Vector2.Max(bmax, new Vector2(p.x, p.z)); }
            bmin -= Vector2.one * (BPHalfW + 2f); bmax += Vector2.one * (BPHalfW + 2f);
            void Sweep(float pitch, System.Func<float, float, BPSite, float> prob, int g, float sink, Vector2 scaleRange, bool flat = false)
            {
                for (float z = bmin.y; z < bmax.y; z += pitch)
                    for (float x = bmin.x; x < bmax.x; x += pitch)
                    {
                        float jx = x + (Rand() - 0.5f) * pitch * 0.9f, jz = z + (Rand() - 0.5f) * pitch * 0.9f;
                        var site = BPAt(jx, jz);
                        if (!BPInside(site, from + 2f, to - 2f) || site.d > BPHalfW - 2f) continue;
                        float pr = prob(jx, jz, site);
                        if (pr <= 0f || Rand() > pr) continue;
                        Plant(g, jx, jz, sink, Mathf.Lerp(scaleRange.x, scaleRange.y, Rand()), flat);
                    }
            }
            // how much dune stands here (0 near the road, 1 in the dune band), and where on it (0 trough .. 1 crest)
            float DuneShare(BPSite s) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(BPFlatM, BPFullM, s.d)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(62f, 74f, s.d)))
                                        * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 35f, s.s - from)) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 35f, to - s.s));
            float CrestShare(float x, float z) => Mathf.Clamp01(BPDune(x, z) / 3.4f);
            // 0 DUNE GRASS in patches: ~5 a square metre where set (0.45 m pitch), patches on a third of the land,
            // more on the crests and the back slopes; a thin fringe on the verge past the clear zone
            Sweep(0.45f, (x, z, s) =>
            {
                if (s.d < BPFlatM) return 0f;
                float ds = DuneShare(s), cr = CrestShare(x, z);
                float n = Noise(x, z, 9f, 13.1f, 71.7f) * 0.6f + Noise(x, z, 3.1f, 5.3f, 2.9f) * 0.4f;
                float thr = Mathf.Lerp(0.58f, 0.43f, ds * (0.35f + 0.65f * cr));
                float inPatch = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(thr, thr + 0.06f, n));
                if (ds < 0.05f) return 0.30f * grassDens * inPatch;
                return Mathf.Min(1f, 0.95f * grassDens) * inPatch;
            }, 0, 0.04f, new Vector2(0.8f, 1.3f), plantTilt);
            // 1 SEA HOLLY among the grass's edges
            Sweep(2.2f, (x, z, s) => s.d >= BPFlatM ? 0.12f * DuneShare(s) : 0f, 1, 0.03f, new Vector2(0.8f, 1.2f), plantTilt);
            // 2 BEACH ROSE AND BUCKTHORN in belts on the back slopes (past 42 m), in clumps
            Sweep(1.7f, (x, z, s) =>
            {
                if (s.d < 42f) return 0f;
                float c = Noise(x, z, 22f, 41.3f, 9.1f);
                float back = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(42f, 60f, s.d));
                return c > 0.52f ? 0.55f * back * Mathf.Clamp01((c - 0.52f) / 0.2f) : 0f;
            }, 2, 0.08f, new Vector2(0.85f, 1.35f));
            // 3 A FEW CROOKED PINES far back
            Sweep(24f, (x, z, s) => s.d > 48f ? 0.28f : 0f, 3, 0.12f, new Vector2(0.9f, 1.4f));
            // 4 DRIFTWOOD in the hollows (no wrack line: the stretch stops 160 m short of the beach)
            Sweep(9f, (x, z, s) => DuneShare(s) > 0.5f && CrestShare(x, z) < 0.25f ? 0.22f : 0f, 4, 0.04f, new Vector2(0.8f, 1.2f), true);
            if (inst.Count == 0) return "COVER: nothing planted";

            // chunks of 48 m, instances sorted by chunk (MeshForest's own layout)
            const float Ch = 48f;
            var order = new List<int>(inst.Count);
            for (int i = 0; i < inst.Count; i++) order.Add(i);
            long Key(Vector4 p) => ((long)Mathf.FloorToInt(p.x / Ch) << 32) ^ (uint)Mathf.FloorToInt(p.z / Ch);
            order.Sort((a, b) => Key(inst[a]).CompareTo(Key(inst[b])));
            var oInst = new Vector4[inst.Count]; var oSv = new Vector2[inst.Count]; var oTilt = new Vector2[inst.Count];
            var chunks = new List<MeshForest.Chunk>();
            float maxH = 0f; foreach (var v in kit) maxH = Mathf.Max(maxH, v.height * 1.5f);
            for (int a = 0; a < order.Count;)
            {
                long k = Key(inst[order[a]]);
                int b = a;
                var c = new MeshForest.Chunk { start = a, cards = new Renderer[0] };
                float minY = float.MaxValue, maxY = float.MinValue;
                while (b < order.Count && Key(inst[order[b]]) == k)
                {
                    int i = order[b];
                    oInst[b] = inst[i]; oSv[b] = sv[i];
                    if (tilt.TryGetValue(i, out var t)) oTilt[b] = t;
                    minY = Mathf.Min(minY, inst[i].y); maxY = Mathf.Max(maxY, inst[i].y);
                    b++;
                }
                var p0 = inst[order[a]];
                float cx = (Mathf.Floor(p0.x / Ch) + 0.5f) * Ch, cz = (Mathf.Floor(p0.z / Ch) + 0.5f) * Ch;
                c.centre = new Vector3(cx, (minY + maxY + maxH) * 0.5f, cz);
                c.radius = Ch * 0.7072f + (maxY - minY + maxH) * 0.5f + 2f;
                c.count = b - a;
                chunks.Add(c);
                a = b;
            }
            var go = new GameObject("BeachProofPlants");
            go.transform.SetParent(parent, false);
            go.layer = FoliageLayer;
            var mf = go.AddComponent<MeshForest>();
            mf.variants = kit;
            mf.leafByDress = new[] { grass1, grass1, grass1, grass1, grass1 };
            mf.chunks = chunks.ToArray();
            mf.inst = oInst; mf.instScaleVar = oSv; mf.instTilt = oTilt;
            mf.lod0To = EnvFloat("PSX_BEACHPROOF_LOD0", BPLod0); mf.lod1To = Mathf.Max(mf.lod0To + 10f, EnvFloat("PSX_BEACHPROOF_LOD1", BPLod1)); mf.meshRange = BPRange; mf.farRange = BPRange;
            mf.cullShader = ForestGpuBuild.Cull();
            string[] names = { "dune grass", "sea holly", "rose / buckthorn", "crooked pines", "driftwood" };
            var per = new List<string>();
            for (int g = 0; g < 5; g++) per.Add($"{names[g]} {count[g]}");
            // the density the demo is judged by: grass in the dune band (15-72 m out)
            double bandArea = 2.0 * (to - from) * (74f - BPFlatM);
            Log("BEACH PROOF plant albedo (target " + (BPInnerLum * rel).ToString("0.000") + " linear): " + string.Join("; ", tints));
            return $"COVER {inst.Count} in {chunks.Count} chunks ({string.Join(", ", per)}; dune grass {count[0] / bandArea:0.00} a m2 over the dune band, tint {tint}), " +
                   $"left out {rejSolid} over a solid, {rejMiss} with no ground; levels {BPLod0}/{BPLod1}/{BPRange} m";
        }

        /// <summary>The rope fence along the dune foot, each side: the pack's posts and rope spans, one mesh a side.</summary>
        static string BuildBeachProofPieces(Transform parent, float from, float to, List<Rect> keep)
        {
            var poleA = AssetDatabase.LoadAssetAtPath<GameObject>(BPFence + "/wooden_fence_pole_A.fbx");
            var span = AssetDatabase.LoadAssetAtPath<GameObject>(BPFence + "/wooden_fence_rope_span_A.fbx");
            if (poleA == null || span == null) return "FENCE: not staged";
            CapImport(BPFence + "/T_wooden_fence_BC.png", 2048);
            CapImport(BPFence + "/T_wooden_fence_N.png", 2048);
            var mat = MakeMat("BP_wooden_fence", BPFence + "/T_wooden_fence_BC.png", tint: EnvColor("PSX_BEACHPROOF_FENCETINT", Color.white), affine: 0f);
            Mesh MeshOf(GameObject g, out Matrix4x4 pre)
            {
                var f = g.GetComponentInChildren<MeshFilter>(true);
                pre = f != null ? f.transform.localToWorldMatrix : Matrix4x4.identity;
                return f != null ? f.sharedMesh : null;
            }
            var pm = MeshOf(poleA, out var pPre); var sm = MeshOf(span, out var sPre);
            if (pm == null || sm == null) return "FENCE: no meshes";
            // the span's own frame: its long axis and length, its posts' spacing
            Bounds sb = TransformBounds(sm.bounds, sPre), pb = TransformBounds(pm.bounds, pPre);
            bool alongX = sb.size.x >= sb.size.z;
            float spanLen = alongX ? sb.size.x : sb.size.z;
            float pitch = Mathf.Max(1.5f, spanLen);
            var combine = new List<CombineInstance>();
            int posts = 0, spans = 0;
            foreach (float sideSign in new[] { -1f, 1f })
            {
                // the dune foot: 18 m out (the grass and dunes start past it; the clear zone ends at 12 m)
                const float footD = 14f;
                Vector3? last = null;
                for (float m = from + 20f; m <= to - 20f; m += pitch)
                {
                    int i = Mathf.Clamp(Mathf.RoundToInt(m / Spacing), 0, stageWp.Count - 1);
                    var rt = stageRight != null && i < stageRight.Length ? stageRight[i] : Vector3.right;
                    var p = stageWp[i] + rt * (sideSign * footD);
                    if (!Physics.Raycast(new Vector3(p.x, 400f, p.z), Vector3.down, out var hit, 900f) || hit.collider.name != "GroundN_BPnew") { last = null; continue; }
                    var top = hit.point;
                    combine.Add(new CombineInstance { mesh = pm, transform = Matrix4x4.TRS(top - Vector3.up * 0.25f, Quaternion.Euler(0f, m * 37f % 360f, 0f), Vector3.one) * Matrix4x4.Translate(new Vector3(0f, -pb.min.y, 0f)) * pPre });
                    posts++;
                    if (last.HasValue)
                    {
                        var a = last.Value; var d = top - a;
                        float len = new Vector2(d.x, d.z).magnitude;
                        var dirH = new Vector3(d.x, 0f, d.z).normalized;
                        var yaw = Quaternion.FromToRotation(alongX ? Vector3.right : Vector3.forward, dirH);
                        var pitchQ = Quaternion.FromToRotation(dirH, d.normalized);
                        var mid = (a + top) * 0.5f;
                        var scale = alongX ? new Vector3(len / spanLen, 1f, 1f) : new Vector3(1f, 1f, len / spanLen);
                        // the span's centre on the posts' mid-point, its rope at the posts' height (its own y kept)
                        var centre = sPre.MultiplyPoint3x4(sm.bounds.center);
                        combine.Add(new CombineInstance { mesh = sm, transform = Matrix4x4.TRS(mid - Vector3.up * 0.25f, pitchQ * yaw, scale) * Matrix4x4.Translate(new Vector3(-centre.x, -pb.min.y, -centre.z)) * sPre });
                        spans++;
                    }
                    last = top;
                }
            }
            if (combine.Count == 0) return "FENCE: no site on the new ground";
            var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.CombineMeshes(combine.ToArray(), true, true);
            mesh.RecalculateBounds();
            SaveMesh(mesh, "BeachProofFence");
            var go = new GameObject("BeachProofFence");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            go.isStatic = true;
            return $"FENCE {posts} posts, {spans} rope spans at the dune foot (14 m each side), span {spanLen:0.0} m, {mesh.triangles.Length / 3} tris";
        }

        /// <summary>A leaf sheet with its transparent texels filled with the opaque texels' mean colour (alpha kept),
        /// written once to Coast/Gen (never committed) with the source's import settings; null when it cannot be.</summary>
        static string BPFilledSheet(string src)
        {
            if (string.IsNullOrEmpty(src)) return null;
            string dst = CoastDir + "/Gen/" + System.IO.Path.GetFileNameWithoutExtension(src) + "_fill.png";
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(dst) != null) return dst;
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(src);
            if (t == null) return null;
            int w = Mathf.Min(2048, t.width), h = Mathf.Min(2048, t.height);
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(t, rt);
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
            var px = tex.GetPixels32();
            long r = 0, g = 0, b = 0, n = 0;
            foreach (var p in px) if (p.a >= 84) { r += p.r; g += p.g; b += p.b; n++; }
            if (n == 0) { Object.DestroyImmediate(tex); return null; }
            var mean = new Color32((byte)(r / n), (byte)(g / n), (byte)(b / n), 0);
            for (int i = 0; i < px.Length; i++) if (px[i].a < 84) px[i] = new Color32(mean.r, mean.g, mean.b, px[i].a);
            tex.SetPixels32(px); tex.Apply();
            System.IO.Directory.CreateDirectory(CoastDir + "/Gen");
            System.IO.File.WriteAllBytes(dst, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(dst);
            if (AssetImporter.GetAtPath(src) is TextureImporter si && AssetImporter.GetAtPath(dst) is TextureImporter di)
            {
                di.sRGBTexture = si.sRGBTexture; di.alphaIsTransparency = si.alphaIsTransparency; di.maxTextureSize = 2048;
                di.mipmapEnabled = true; di.wrapMode = si.wrapMode; di.anisoLevel = si.anisoLevel;
                di.SaveAndReimport();
            }
            return dst;
        }

        /// <summary>A sheet's opaque texels' mean linear luminance (alpha past 0.33 counts).</summary>
        static float TexOpaqueLum(Texture t)
        {
            if (t == null) return 0.2f;
            var rt = RenderTexture.GetTemporary(256, 256, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            Graphics.Blit(t, rt);
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(256, 256, TextureFormat.RGBAFloat, false, true);
            tex.ReadPixels(new Rect(0, 0, 256, 256), 0, 0); tex.Apply();
            RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
            var px = tex.GetPixels(); Object.DestroyImmediate(tex);
            double s = 0; int n = 0;
            foreach (var p in px) { if (p.a < 0.33f) continue; s += 0.2126f * p.r + 0.7152f * p.g + 0.0722f * p.b; n++; }
            return n > 0 ? (float)(s / n) : 0.2f;
        }

        static Bounds TransformBounds(Bounds b, Matrix4x4 m)
        {
            var r = new Bounds(m.MultiplyPoint3x4(b.center), Vector3.zero);
            for (int c = 0; c < 8; c++)
                r.Encapsulate(m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1))));
            return r;
        }
    }
}
