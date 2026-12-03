using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using PSXRacing;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE BOGUE BANKS PLANTS (beach-dunes, 2026-12-03; PSXRacingBuilder.Beach.cs has the band and the switch). One
    /// MeshForest of the Coast &amp; Dunes pack's plants, PC content only, on the PSX/Lit foliage path the mountain's
    /// cover uses (NMLitMat: alpha cut, two-sided, foliage light), levels dithered and every plant thinned out
    /// toward its own limit (no pop):
    ///   dune grass (beach_grass 01 / 02 / 03) and sea holly on the foredune, the toe to the back;
    ///   beach rose and sea buckthorn as the thicket behind the dune and in clumps inland;
    ///   the lighter beach pines (crooked, medium 01 / 03, small 01 / 03 / 04, short) in clumps inland;
    ///   grass tufts in clumps on the island's floor, past the mown verge;
    ///   seaweed and shells along a wavy high-water line, driftwood scattered over the upper beach.
    /// Kept out of: the clear zone (grass 12 m from the centreline, scrub 14 m, pines 22 m), a house's lot (its
    /// bounds + 3 m), a deck, the road's own ribbons - a plant stands only where a ray from above first meets the
    /// near ground's collider (GroundN_), at that height.
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        /// <summary>Plant tints for the light match (env PSX_BEACH_PLANTTINT = r,g,b for a trial).</summary>
        static Color BeachPlantTint => EnvColor("PSX_BEACH_PLANTTINT", new Color(0.72f, 0.72f, 0.68f));
        /// <summary>THE PLANTS ARE OFF BY DEFAULT (12-03): measured against the old ground they replace, like for like,
        /// they hold 0.8-1.2 at noon and overcast but 1.2-2.7 at dusk (the light path's dusk excess was not found in
        /// this round), and a new asset outside 0.8-1.2 stays off. PSX_BEACH_PLANTS=1 at the scene build puts them in.</summary>
        static bool BeachPlantsWanted => System.Environment.GetEnvironmentVariable("PSX_BEACH_PLANTS") == "1";
        /// <summary>The plants' level distances (m, before FOREST DETAIL): the dune is 100-300 m off the road.</summary>
        const float BeachLod0 = 35f, BeachLod1 = 150f, BeachMeshRange = 420f;

        static void BuildBeachPlants(List<Vector3> pts, Transform parent)
        {
            if (!beachOn) return;
            // the marker the LAB row "beachdunes" reads (what this scene was built with)
            new GameObject("BeachDress").transform.SetParent(parent, false);
            if (!BeachPlantsWanted) { Log("BEACH PLANTS: off (PSX_BEACH_PLANTS=1 builds them; NOT MET on the dusk light match, 12-03)."); BeachBuilt += ", PLANTS OFF"; return; }
            if (!PCContent) { Log("BEACH PLANTS: not a PC content build - the phone gets the dunes and the coast ground only."); BeachBuilt += ", NO PLANTS (PHONE)"; return; }
            var kit = BeachKit(out var groups);
            if (kit == null) { Log("WARN: BEACH PLANTS: no Coast plants loaded"); return; }

            // the houses' lots
            var lots = new List<Bounds>();
            var town = parent.Find("BeachTown");
            if (town != null)
                foreach (var r in town.GetComponentsInChildren<Renderer>())
                {
                    var b = r.bounds; b.Expand(new Vector3(6f, 0f, 6f));
                    lots.Add(b);
                }
            Physics.SyncTransforms();

            var m = demNearMeta;
            float x0 = m.originX + m.cell, z0 = m.originZ + m.cell;
            float x1 = m.originX + (m.cols - 2) * m.cell, z1 = m.originZ + (m.rows - 2) * m.cell;
            var inst = new List<Vector4>(); var sv = new List<Vector2>(); var tilt = new Dictionary<int, Vector2>();
            int[] count = new int[groups.Length];
            int rejHouse = 0, rejSolid = 0, rejMiss = 0;
            uint seed = 0x9E3779B9u;
            float Rand(ref uint s) { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return (s & 0xFFFFFF) / 16777216f; }
            float Clump(float x, float z, float k) =>
                0.5f + 0.5f * (0.55f * Mathf.Sin(x * k + 0.9f) * Mathf.Cos(z * k * 1.21f + 0.4f) + 0.45f * Mathf.Sin((x * 0.71f - z) * k * 1.9f + 2.1f));

            void Plant(int g, float x, float z, float sink, float scale, bool flat)
            {
                var vs = groups[g];
                if (vs.Length == 0) return;
                foreach (var lb in lots)
                    if (x > lb.min.x && x < lb.max.x && z > lb.min.z && z < lb.max.z) { rejHouse++; return; }
                if (!Physics.Raycast(new Vector3(x, 400f, z), Vector3.down, out RaycastHit hit, 900f)) { rejMiss++; return; }
                if (!hit.collider.name.StartsWith("GroundN_")) { rejSolid++; return; }
                int v = vs[Mathf.Min(vs.Length - 1, (int)(Rand(ref seed) * vs.Length))];
                float yaw = Rand(ref seed) * 360f;
                int idx = inst.Count;
                inst.Add(new Vector4(x, hit.point.y - sink, z, yaw));
                sv.Add(new Vector2(scale, v));
                if (flat)
                {
                    // laid on the slope (litter and wood)
                    var n = hit.normal;
                    var q = Quaternion.Euler(0f, -yaw, 0f) * n;
                    tilt[idx] = new Vector2(Mathf.Atan2(q.z, q.y) * Mathf.Rad2Deg, -Mathf.Atan2(q.x, q.y) * Mathf.Rad2Deg);
                }
                count[g]++;
            }

            bool hasOcean = track.id == "EmeraldIsle";
            // A jittered grid per group over the near grid, only within 650 m of the road.
            void Sweep(float pitch, System.Func<float, float, float, float, float, float> prob, int g, float sink, Vector2 scaleRange, bool flat = false)
            {
                for (float z = z0; z < z1; z += pitch)
                    for (float x = x0; x < x1; x += pitch)
                    {
                        float jx = x + (Rand(ref seed) - 0.5f) * pitch * 0.9f, jz = z + (Rand(ref seed) - 0.5f) * pitch * 0.9f;
                        float rd = BeachFieldAt(beachRoadD, jx, jz);
                        if (rd > 650f) continue;
                        var s = StageSurfAt(jx, jz);
                        if (s == Surf.Water || s == Surf.Marsh) continue;
                        float od = hasOcean ? BeachFieldAt(beachOceanD, jx, jz) : 1e6f;
                        float p = prob(jx, jz, rd, od, s == Surf.Sand ? 1f : 0f);
                        if (p <= 0f || Rand(ref seed) > p) continue;
                        Plant(g, jx, jz, sink, Mathf.Lerp(scaleRange.x, scaleRange.y, Rand(ref seed)), flat);
                    }
            }
            // 0 GRASS on the foredune (and a few on the embryo dunes over the upper beach)
            Sweep(1.9f, (x, z, rd, od, sand) =>
            {
                if (rd < 12f) return 0f;
                if (od >= DuneToeM - 8f && od <= DuneBackM + 6f)
                {
                    float t = Mathf.InverseLerp(DuneToeM - 8f, DuneCrestM, od);
                    float u = Mathf.InverseLerp(DuneBackM + 6f, DuneCrestM, od);
                    return 0.88f * Mathf.Clamp01(Mathf.Min(t * 1.6f, u * 1.4f) + 0.15f);
                }
                if (od >= 18f && od < DuneToeM - 8f) return 0.10f * Clump(x, z, 0.09f);
                return 0f;
            }, 0, 0.04f, new Vector2(0.85f, 1.25f));
            // 1 GRASS TUFTS on the island's floor, in clumps, past the mown verge
            Sweep(2.6f, (x, z, rd, od, sand) =>
            {
                if (rd < 13f || sand > 0.5f || od <= DuneBackM + 6f) return 0f;
                float c = Clump(x, z, 0.045f);
                return c > 0.55f ? 0.30f * (c - 0.55f) / 0.45f + 0.03f : 0.015f;
            }, 0, 0.04f, new Vector2(0.75f, 1.1f));
            // 2 SEA HOLLY among the dune grass
            Sweep(4.5f, (x, z, rd, od, sand) => rd >= 12f && od >= DuneToeM && od <= DuneBackM ? 0.22f : 0f,
                  1, 0.03f, new Vector2(0.8f, 1.2f));
            // 3 THE THICKET behind the dune, and clumps of it inland
            Sweep(3.1f, (x, z, rd, od, sand) =>
            {
                if (rd < 14f || sand > 0.5f) return 0f;
                if (od > DuneBackM - 14f && od < DuneBackM + 45f) return 0.55f;
                float c = Clump(x * 1.3f + 40f, z * 1.3f, 0.032f);
                float p = c > 0.5f ? 0.55f * (c - 0.5f) / 0.5f : 0f;
                // the yards' and lots' thickets along the drive (yaupon and wax myrtle on Emerald Drive), past the
                // clear zone: the near view off the plain
                if (rd < 70f) p = Mathf.Max(p, 0.16f * Clump(x - 70f, z + 30f, 0.06f));
                return p;
            }, 2, 0.08f, new Vector2(0.8f, 1.35f));
            // 4 BEACH PINES in clumps inland (the maritime forest's stunted pines)
            Sweep(6.5f, (x, z, rd, od, sand) =>
            {
                if (rd < 22f || sand > 0.5f || od < DuneBackM + 18f) return 0f;
                float c = Clump(x + 230f, z - 90f, 0.021f);
                return c > 0.58f ? 0.55f * (c - 0.58f) / 0.42f + 0.04f : 0.012f;
            }, 3, 0.12f, new Vector2(0.85f, 1.45f));
            if (hasOcean)
            {
                // 5 THE WRACK LINE: seaweed and shells along a wavy high-water line
                Sweep(1.6f, (x, z, rd, od, sand) =>
                {
                    float line = 15f + 3.2f * Mathf.Sin(x * 0.047f + 0.6f) + 1.4f * Mathf.Sin(x * 0.19f);
                    float d = Mathf.Abs(od - line);
                    return d < 2.6f ? 0.42f * (1f - d / 2.6f) : 0f;
                }, 4, -0.01f, new Vector2(0.9f, 1.5f), true);
                // 6 DRIFTWOOD over the upper beach
                Sweep(11f, (x, z, rd, od, sand) => od > 9f && od < DuneToeM - 2f ? 0.16f : 0f,
                      5, 0.03f, new Vector2(0.8f, 1.3f), true);
            }

            if (inst.Count == 0) { Log("WARN: BEACH PLANTS: nothing planted"); return; }
            // chunks: 96 m squares, instances sorted by chunk
            const float Ch = 96f;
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
            var go = new GameObject("BeachPlants");
            go.transform.SetParent(parent, false);
            go.layer = FoliageLayer;
            var mf = go.AddComponent<MeshForest>();
            mf.variants = kit;
            var lead = kit[groups[0].Length > 0 ? groups[0][0] : 0];
            var leadLeaf = lead.leafDress != null && lead.leafDress.Length == 5 ? lead.leafDress[2] : lead.mats[0];
            mf.leafByDress = new[] { leadLeaf, leadLeaf, leadLeaf, leadLeaf, leadLeaf };
            mf.chunks = chunks.ToArray();
            mf.inst = oInst; mf.instScaleVar = oSv; mf.instTilt = oTilt;
            mf.lod0To = BeachLod0; mf.lod1To = BeachLod1; mf.meshRange = BeachMeshRange; mf.farRange = BeachMeshRange;
            mf.cullShader = ForestGpuBuild.Cull();
            string[] names = { "dune grass + tufts", "sea holly", "rose / buckthorn", "beach pines", "seaweed / shells", "driftwood" };
            var per = new List<string>();
            for (int g = 0; g < groups.Length; g++) per.Add($"{names[g]} {count[g]}");
            BeachBuilt += ", PLANTS " + inst.Count;
            Log($"BEACH PLANTS ({track.id}): {inst.Count} plants in {chunks.Count} chunks ({string.Join(", ", per)}); " +
                $"left out: {rejHouse} in a house's lot, {rejSolid} over a solid that is not the ground (deck, road, wall), {rejMiss} with no ground; " +
                $"levels {BeachLod0}/{BeachLod1}/{BeachMeshRange} m (x FOREST DETAIL), tint {BeachPlantTint}.");
        }

        /// <summary>The Coast &amp; Dunes plants as MeshForest variants, and per group (grass, holly, scrub, pines,
        /// litter, driftwood) the variant indices.</summary>
        static MeshForest.Variant[] BeachKit(out int[][] groups)
        {
            const string G = CoastDir + "/Grass", B = CoastDir + "/Bushes", P = CoastDir + "/Pines", W = CoastDir + "/Wrack";
            foreach (var t in new[] { G + "/T_beach_grass_01_BC_O.png", G + "/T_beach_grass_02_BC_O.png", G + "/T_dune_plants_misc_BC_O.png",
                                      B + "/T_beach_rose_BC_O.png", B + "/T_sea_buckthorn_BC_O.png", P + "/T_Pine_atlas_02_BC.tga",
                                      W + "/T_details_01_BC_O.png", W + "/T_beach_driftwood_01_BC.png" })
                CapImport(t, 2048);
            var tint = BeachPlantTint;
            var grass1 = NMLitMat("Coast_beach_grass_01", G, "T_beach_grass_01_BC_O", null, null, true, tint, maskIsHdrp: false);
            var grass2 = NMLitMat("Coast_beach_grass_02", G, "T_beach_grass_02_BC_O", null, null, true, tint, maskIsHdrp: false);
            var misc = NMLitMat("Coast_dune_plants_misc", G, "T_dune_plants_misc_BC_O", null, null, true, tint, maskIsHdrp: false);
            // the scrub and the pines' sheets are darker than the grasses' (sRGB Y 0.14-0.21 against 0.18-0.19, and
            // the pine atlas darker still): their own tint (measured against the old ground, 12-03)
            var scrubTint = EnvColor("PSX_BEACH_SCRUBTINT", new Color(1.02f, 1.02f, 0.97f));
            var rose = NMLitMat("Coast_beach_rose", B, "T_beach_rose_BC_O", null, null, true, scrubTint, maskIsHdrp: false);
            var buck = NMLitMat("Coast_sea_buckthorn", B, "T_sea_buckthorn_BC_O", null, null, true, scrubTint, maskIsHdrp: false);
            var needles = NMLitMat("Coast_pine_needles", P, "T_Pine_atlas_02_BC", null, null, true, scrubTint, maskIsHdrp: false);
            var bark = NMLitMat("Coast_pine_bark", P, "T_beach_pine_bark_01_BC", null, null, false, EnvColor("PSX_BEACH_BARKTINT", new Color(0.82f, 0.80f, 0.78f)), maskIsHdrp: false);
            var litter = NMLitMat("Coast_details", W, "T_details_01_BC_O", null, null, true, EnvColor("PSX_BEACH_WRACKTINT", new Color(0.92f, 0.90f, 0.86f)), maskIsHdrp: false);
            var drift = NMLitMat("Coast_driftwood", W, "T_beach_driftwood_01_BC", null, null, false, EnvColor("PSX_BEACH_WRACKTINT", new Color(0.92f, 0.90f, 0.86f)), maskIsHdrp: false);

            // THE LIGHT PATH: the ground's, not the tree crowns'. With the foliage light (_LeafVivid.z, wrap and
            // translucency) a dune grass took next to no noon sun (measured 0.11-0.14 of the old ground at noon,
            // 0.21-0.45 at dusk and overcast: no one tint fits the three hours); lit as a surface, with its normals
            // bent up (FoliageUp), it follows the hours as the ground beside it does.
            foreach (var lm in new[] { grass1, grass2, misc, rose, buck, needles, litter })
            {
                lm.SetVector("_LeafVivid", new Vector4(1f, 1f, 0f, 0f));
                EditorUtility.SetDirty(lm);
            }
            var list = new List<MeshForest.Variant>();
            var gs = new List<int>[6];
            for (int i = 0; i < 6; i++) gs[i] = new List<int>();
            void Add(int g, string dir, string stem, Material mat, bool foliage, float maxDist, float thin, bool shadows, Material leafOverride = null)
            {
                var v = BeachVariant(dir, stem, mat);
                if (v == null) return;
                if (foliage)
                {
                    var lm = leafOverride ?? mat;
                    if (leafOverride == null) for (int s = 0; s < v.leafSub.Length; s++) v.leafSub[s] = true;
                    v.leafDress = new[] { lm, lm, lm, lm, lm };
                }
                v.maxDist = maxDist; v.thin = thin; v.shadows = shadows;
                gs[g].Add(list.Count); list.Add(v);
            }
            for (int i = 1; i <= 4; i++) Add(0, G, "beach_grass_01_" + i, grass1, true, 230f, 0.35f, false);
            for (int i = 1; i <= 4; i++) Add(0, G, "beach_grass_02_" + i, grass2, true, 230f, 0.35f, false);
            for (int i = 1; i <= 3; i++) Add(0, G, "beach_grass_03_" + i, misc, true, 160f, 0.35f, false);
            for (int i = 1; i <= 3; i++) Add(1, G, "sea_holly_0" + i, misc, true, 160f, 0.35f, false);
            for (int i = 1; i <= 5; i++) Add(2, B, "beach_rose_0" + i, rose, true, 360f, 0.5f, false);
            for (int i = 1; i <= 4; i++) Add(2, B, "sea_buckthorn_0" + i, buck, true, 360f, 0.5f, false);
            foreach (var p in new[] { "crooked_01", "medium_01", "medium_03", "small_01", "small_03", "small_04", "short_01", "short_02" })
                Add(3, P, "Pine_beach_" + p, bark, true, 0f, 0f, false, needles);
            foreach (var s in new[] { "seaweed_01_A", "seaweed_01_B", "seaweed_01_C", "seaweed_01_D", "seaweed_01_E", "shells_01_A", "shells_01_B" })
                Add(4, W, s, litter, true, 120f, 0.35f, false);
            for (int i = 1; i <= 9; i++) Add(5, W, "beach_driftwood_0" + i, drift, false, 200f, 0.5f, true);
            groups = new int[6][];
            for (int i = 0; i < 6; i++) groups[i] = gs[i].ToArray();
            if (list.Count == 0) return null;
            // THE VERTEX COLOURS: the Coast pack paints its grass, seaweed and pines' vertices black (RGB 0; data for
            // its own shaders) where the forest pack's are white, and PSX/Lit drew them black (measured: plants 0.02-0.27
            // of the old ground's light). Each level gets a copy with white vertex colours (alpha kept) and no second
            // UV set, written beside the store files (Coast/Gen, never committed).
            var clean = new Dictionary<Mesh, Mesh>();
            System.IO.Directory.CreateDirectory(CoastDir + "/Gen");
            // ... and the foliage's normals bent up (FoliageUp), as the forest pack's cover grass has them: the Coast
            // grass cards carry true sideways normals and took next to no sun (measured: 0.07-0.24 of the ground
            // beside them at noon).
            for (int vi = 0; vi < list.Count; vi++)
            {
                var v = list[vi];
                bool foliage = gs[0].Contains(vi) || gs[1].Contains(vi) || gs[2].Contains(vi) || gs[3].Contains(vi);
                for (int l = 0; l < v.lods.Length; l++)
                {
                    var src = v.lods[l];
                    if (src == null) continue;
                    if (!clean.TryGetValue(src, out var dst)) { dst = BeachCleanMesh(src, foliage ? FoliageUp : 0f); clean[src] = dst; }
                    v.lods[l] = dst;
                }
            }
            Log($"BEACH PLANTS kit: {gs[0].Count} grasses, {gs[1].Count} sea holly, {gs[2].Count} rose / buckthorn, {gs[3].Count} beach pines, {gs[4].Count} seaweed / shells, {gs[5].Count} driftwood.");
            return list.ToArray();
        }

        /// <summary>A pack FBX as a variant: its LOD nodes through LoadVariant, or a single-mesh plant (the pack's
        /// small grasses, seaweed, shells have no levels) with its base at y = 0.</summary>
        static MeshForest.Variant BeachVariant(string dir, string stem, Material mat)
        {
            string path = dir + "/" + stem + ".fbx";
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (asset == null) { Log("WARN: beach plants: missing " + path); return null; }
            bool hasLod = false;
            foreach (var f in asset.GetComponentsInChildren<MeshFilter>(true)) if (f.name.EndsWith("_LOD0")) hasLod = true;
            if (hasLod) return LoadVariant(dir, stem, mat, ".fbx");
            var mfm = asset.GetComponentInChildren<MeshFilter>(true);
            if (mfm == null || mfm.sharedMesh == null) return null;
            var mesh = mfm.sharedMesh;
            var pre = mfm.transform.localToWorldMatrix;
            var bb = mesh.bounds;
            float minY = float.MaxValue, maxY = float.MinValue;
            for (int c = 0; c < 8; c++)
            {
                var corner = bb.center + Vector3.Scale(bb.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                float y = pre.MultiplyPoint3x4(corner).y;
                minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
            }
            var p0 = pre.MultiplyPoint3x4(bb.center);
            var v = new MeshForest.Variant();
            v.lods = new[] { mesh, mesh, mesh, null };
            v.mats = new Material[mesh.subMeshCount];
            v.leafSub = new bool[mesh.subMeshCount];
            for (int s = 0; s < v.mats.Length; s++) v.mats[s] = mat;
            v.pre = Matrix4x4.Translate(new Vector3(-p0.x, -minY, -p0.z)) * pre;
            v.height = Mathf.Max(0.05f, maxY - minY);
            Log($"Beach plants: {stem} {v.height:0.00} m, one level, {Tris(mesh)} tris");
            return v;
        }

        /// <summary>A plant level with white vertex colours (alpha kept) and no second UV set, as an asset in
        /// Coast/Gen (rewritten on every build).</summary>
        /// <summary>1 = the ground's own normal: any sideways share toward a grazing sun doubled a plant's sun at dusk
        /// against the ground beside it (measured 2.1-3.2x the old ground at dusk with 0.9, 0.8-1.0 at noon).</summary>
        const float FoliageUp = 1.0f;
        static Mesh BeachCleanMesh(Mesh src, float bendUp)
        {
            string path = CoastDir + "/Gen/" + src.name + ".asset";
            var m = Object.Instantiate(src);
            m.name = src.name;
            var cols = src.colors32;
            var white = new Color32[src.vertexCount];
            for (int i = 0; i < white.Length; i++) white[i] = new Color32(255, 255, 255, cols != null && cols.Length == white.Length ? cols[i].a : (byte)255);
            m.colors32 = white;
            m.uv2 = null; m.uv3 = null; m.uv4 = null;
            if (bendUp > 0f)
            {
                var nn = src.normals;
                for (int i = 0; i < nn.Length; i++) nn[i] = Vector3.Lerp(nn[i], Vector3.up, bendUp).normalized;
                m.normals = nn;
            }
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (old != null) { EditorUtility.CopySerialized(m, old); Object.DestroyImmediate(m); return old; }
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        /// <summary>A store texture imported no larger than this (the 4096 sheets: memory, not detail at these sizes).</summary>
        static void CapImport(string path, int max)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter imp)) return;
            if (imp.maxTextureSize <= max) return;
            imp.maxTextureSize = max;
            imp.SaveAndReimport();
        }
    }
}
