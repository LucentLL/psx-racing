using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using PSXRacing;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE BEACH PROOF STRETCH (beach-proof, 2026-12-04). The owner on 12-03: "the beach sand looks nothing like the
    /// assets preview ... Does it need to be done by hand to look more professional and realistic?" The preview is the
    /// Coast &amp; Dunes pack's own hand-built demo scene (a 0.49 m terrain, eight sands blended by a splat at 2-5 m
    /// tiles, ~5 grass tufts a square metre in patches, dunes 30-37 m apart and 2-4 m high, placed fences and wood).
    /// ONE 300 m stretch of Emerald Isle, 80 m each side of the road, built that way, PC content only:
    ///  - THE GROUND: the venue's 12 m triangles over the stretch are cut out of their chunks into an OLD set, and
    ///    the same triangles cut into 1 m ones (barycentric, welded) are the NEW ground: the same surface at the edge
    ///    (lift 0 within 2 m of the cut, the venue's own normals there, a skirt under the cut against T-junction
    ///    sparkle), dunes by rule inside it (three crossed waves 33 m apart, 2.1-3.9 m crest to trough, none within
    ///    15 m of the centreline, full past 30 m, down again by 72 m), its own collider.
    ///  - ITS SURFACE: PSX/Lit with PSX_SANDSPLAT - the venue's floor at the cut (splat r), inside the demo's base
    ///    Sand_01 (2 m) with Sand_08 (2 m) in broad patches (g) and the rippled Sand_03 (5 m) on the slopes and in the
    ///    hollows (b); Sand_01's normal and AO maps on the HD path.
    ///  - THE COVER (BeachProofPlants, a MeshForest): dune grass in patches at the demo's density, sea holly among
    ///    it, beach rose and buckthorn in belts on the back slopes, a few crooked pines; lit as the ground they stand
    ///    on (_LeafVivid.z -1: no canopy over a dune grass).
    ///  - PLACED: the pack's rope fence along the dune foot each side, driftwood in the hollows.
    /// The two sets live under one BeachProofStretch; the LAB row "beachproof" (BeachProof.On) shows one.
    /// env: PSX_BEACHPROOF_BUILD=0 builds none of it; PSX_BEACHPROOF_FROM = the stretch's start (m along the run).
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        const float BPHalfW = 80f, BPLen = 300f, BPCell = 1f;
        /// <summary>The road's shoulder and its recovery strip stay flat to BPFlatM from the centreline; the dunes stand full from BPFullM.</summary>
        const float BPFlatM = 11f, BPFullM = 24f;
        /// <summary>The band (m in from the cut line) over which the pack's sands give way to the venue's floor.</summary>
        const float BPEdgeBandM = 45f;
        /// <summary>The inner sands' mean linear luminance as built (the plants' albedo is set against it).</summary>
        internal static float BPInnerLum = 0.29f;
        /// <summary>The stretch's start, m along the run (HANDOFF BEACH PROOF 12-04 says why here).</summary>
        static float BPFrom => float.TryParse(System.Environment.GetEnvironmentVariable("PSX_BEACHPROOF_FROM"),
                                              System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : 1450f;
        static bool BeachProofWanted => System.Environment.GetEnvironmentVariable("PSX_BEACHPROOF_BUILD") != "0";
        const string BPGround = CoastDir + "/Ground", BPFence = CoastDir + "/Fence";
        /// <summary>What the last build did (the shots read it).</summary>
        internal static string BeachProofBuilt = "";

        struct BPSite { public float s, d, side; public bool ok; }

        static BPSite BPAt(float x, float z)
        {
            var r = new BPSite();
            if (!StageCorridor(x, z, BPHalfW + 40f, out RoadFoot f)) return r;
            r.s = f.station * Spacing; r.d = f.d; r.side = f.side; r.ok = true;
            return r;
        }

        static bool BPInside(BPSite p, float from, float to) => p.ok && p.d <= BPHalfW && p.s >= from && p.s <= to;

        /// <summary>The dune's height over the venue's surface by rule (m), before the fades.</summary>
        static float BPDune(float x, float z)
        {
            const float k = 2f * Mathf.PI / 33f;
            float wx = x + 6f * Mathf.Sin(z * 0.05f + 1.3f), wz = z + 6f * Mathf.Sin(x * 0.043f + 0.7f);
            float n = (Mathf.Sin(k * (wx * 0.966f + wz * 0.259f))
                     + Mathf.Sin(k * (wx * 0.259f + wz * 0.966f) + 1.9f)
                     + Mathf.Sin(k * (wx * -0.707f + wz * 0.707f) + 4.1f)) / 3f;
            float m = Mathf.Clamp01(n * 0.85f + 0.5f);
            m = m * m * (3f - 2f * m);
            float h = 3.2f + 0.8f * Mathf.Sin(x * 0.011f + z * 0.007f + 0.4f);
            return h * m + 0.18f * Mathf.Sin(x * 0.29f + z * 0.23f) * m;
        }

        /// <summary>How much of the dune stands here: none near the road, the stretch's ends, the cut, a solid.</summary>
        static float BPFade(BPSite p, float from, float to, float distCut, List<Rect> keep)
        {
            if (!p.ok) return 0f;
            float lat = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(BPFlatM, BPFullM, p.d)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(62f, 74f, p.d)));
            float along = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 35f, p.s - from)) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 35f, to - p.s));
            float edge = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2f, 22f, distCut));
            return lat * along * edge;
        }

        static float BPKeep(float x, float z, List<Rect> keep)
        {
            float k = 1f;
            foreach (var r in keep)
            {
                float dx = Mathf.Max(0f, Mathf.Max(r.xMin - x, x - r.xMax)), dz = Mathf.Max(0f, Mathf.Max(r.yMin - z, z - r.yMax));
                k = Mathf.Min(k, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(4f, 12f, Mathf.Sqrt(dx * dx + dz * dz))));
            }
            return k;
        }

        static float SegDist(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
            return Vector2.Distance(p, a + ab * t);
        }

        /// <summary>From BuildTrack, after the beach plants and before the bake: Emerald Isle only.</summary>
        static void BuildBeachProof(List<Vector3> pts, Transform parent)
        {
            BeachProofBuilt = "";
            if (track == null || track.id != "EmeraldIsle") return;
            float from = BPFrom, to = from + BPLen;
            BeachProofSurvey(parent);
            if (!BeachProofWanted) { BeachProofBuilt = "OFF (PSX_BEACHPROOF_BUILD=0)"; Log("BEACH PROOF: not built (PSX_BEACHPROOF_BUILD=0)."); return; }
            if (!PCContent) { BeachProofBuilt = "NONE (phone)"; Log("BEACH PROOF: not a PC content build - the phone gets none of the stretch."); return; }
            if (!beachOn || AssetDatabase.LoadAssetAtPath<Texture2D>(BPGround + "/T_ground_sand_01_BC.png") == null)
            { BeachProofBuilt = "NONE (Coast kit not staged)"; Log("WARN: BEACH PROOF: the Coast kit (with Sand_01) is not staged - not built."); return; }
            var clock = System.Diagnostics.Stopwatch.StartNew();

            var root = new GameObject("BeachProof");
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);   // its meshes are in world metres
            var oldSet = new GameObject("BeachProof_OLD"); oldSet.transform.SetParent(root.transform, false);
            var newSet = new GameObject("BeachProof_NEW"); newSet.transform.SetParent(root.transform, false);

            // ---- things standing in the stretch that a dune must not bury (houses, poles, signs): their footprints
            var keep = new List<Rect>();
            foreach (var r in parent.GetComponentsInChildren<Renderer>())
            {
                string n = r.name;
                if (n.StartsWith("GroundN_") || n.StartsWith("GroundF_") || n.StartsWith("Horizon") || n.StartsWith("Sea") || n.StartsWith("Road") || n.StartsWith("Kerb")) continue;
                if (r.GetComponent<MeshForest>() != null) continue;
                var b = r.bounds;
                if (b.size.x > 60f || b.size.z > 60f) continue;
                var c = BPAt(b.center.x, b.center.z);
                if (!c.ok || c.d > BPHalfW + 10f || c.s < from - 10f || c.s > to + 10f) continue;
                keep.Add(new Rect(b.min.x, b.min.z, b.size.x, b.size.z));
            }

            // ---- CUT the venue's triangles over the stretch out of their chunks: the OLD set
            var ground = parent.Find("Ground");
            if (ground == null) { Log("WARN: BEACH PROOF: no Ground"); return; }
            var oldV = new List<Vector3>(); var oldN = new List<Vector3>(); var oldU = new List<Vector2>();
            var oldT = new List<int>[] { new List<int>(), new List<int>(), new List<int>() };
            Material[] oldMats = null;
            var cutTris = new List<(Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc)>();
            int chunksCut = 0;
            foreach (Transform ch in ground)
            {
                if (!ch.name.StartsWith("GroundN_")) continue;
                var mf = ch.GetComponent<MeshFilter>(); var mr = ch.GetComponent<MeshRenderer>();
                if (mf == null || mf.sharedMesh == null) continue;
                var mesh = mf.sharedMesh;
                var M = ch.localToWorldMatrix;
                var v = mesh.vertices; var nn = mesh.normals; var uu = mesh.uv;
                bool any = false;
                var keepSubs = new List<int>[mesh.subMeshCount];
                var inside = new Dictionary<int, bool>();
                bool In(int i)
                {
                    if (inside.TryGetValue(i, out bool b)) return b;
                    var w = M.MultiplyPoint3x4(v[i]);
                    b = BPInside(BPAt(w.x, w.z), from, to);
                    inside[i] = b; return b;
                }
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    var t = mesh.GetTriangles(s);
                    keepSubs[s] = new List<int>(t.Length);
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        int a = t[i], b = t[i + 1], c = t[i + 2];
                        if (In(a) && In(b) && In(c))
                        {
                            any = true;
                            if (oldMats == null || oldMats.Length < mr.sharedMaterials.Length) oldMats = mr.sharedMaterials;
                            foreach (int q in new[] { a, b, c })
                            {
                                oldT[Mathf.Min(s, 2)].Add(oldV.Count);
                                oldV.Add(M.MultiplyPoint3x4(v[q])); oldN.Add(M.MultiplyVector(nn[q]).normalized); oldU.Add(uu[q]);
                            }
                            cutTris.Add((M.MultiplyPoint3x4(v[a]), M.MultiplyPoint3x4(v[b]), M.MultiplyPoint3x4(v[c]),
                                         M.MultiplyVector(nn[a]).normalized, M.MultiplyVector(nn[b]).normalized, M.MultiplyVector(nn[c]).normalized));
                        }
                        else { keepSubs[s].Add(a); keepSubs[s].Add(b); keepSubs[s].Add(c); }
                    }
                }
                if (!any) continue;
                for (int s = 0; s < mesh.subMeshCount; s++) mesh.SetTriangles(keepSubs[s], s);
                // exact positions on a cut chunk: the OLD set and the NEW ground meet it vertex for vertex (a chunk
                // quantised on its own height range would stand millimetres off them: single-pixel holes)
                MeshUtility.SetMeshCompression(mesh, ModelImporterMeshCompression.Off);
                EditorUtility.SetDirty(mesh);
                var col = ch.GetComponent<MeshCollider>();
                if (col != null) { col.sharedMesh = null; col.sharedMesh = mesh; }
                chunksCut++;
            }
            if (cutTris.Count == 0) { Log("WARN: BEACH PROOF: no venue triangles inside the stretch"); Object.DestroyImmediate(root); return; }
            {
                var om = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                om.SetVertices(oldV); om.SetNormals(oldN); om.SetUVs(0, oldU);
                om.subMeshCount = 3;
                for (int s = 0; s < 3; s++) om.SetTriangles(oldT[s], s);
                om.RecalculateBounds();
                SaveMesh(om, "BeachProofOld");
                var go = new GameObject("GroundN_BPold");
                go.transform.SetParent(oldSet.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = om;
                go.AddComponent<MeshRenderer>().sharedMaterials = oldMats;
                var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = om; mc.sharedMaterial = SlidePhys();
                go.isStatic = true;
            }

            // ---- the cut's outline (edges used by one cut triangle), for the edge fades
            var edgeUse = new Dictionary<(long, long), int>();
            long Key(Vector3 p) => ((long)Mathf.RoundToInt(p.x * 100f) << 32) ^ (uint)Mathf.RoundToInt(p.z * 100f);
            (long, long) EKey(Vector3 a, Vector3 b) { long ka = Key(a), kb = Key(b); return ka < kb ? (ka, kb) : (kb, ka); }
            var edgePts = new Dictionary<(long, long), (Vector2, Vector2)>();
            foreach (var t in cutTris)
                foreach (var (a, b) in new[] { (t.a, t.b), (t.b, t.c), (t.c, t.a) })
                {
                    var k = EKey(a, b);
                    edgeUse[k] = edgeUse.TryGetValue(k, out int c) ? c + 1 : 1;
                    edgePts[k] = (new Vector2(a.x, a.z), new Vector2(b.x, b.z));
                }
            var outline = new List<(Vector2, Vector2)>();
            foreach (var kv in edgeUse) if (kv.Value == 1) outline.Add(edgePts[kv.Key]);
            float DistCut(float x, float z)
            {
                var p = new Vector2(x, z); float best = 1e9f;
                foreach (var (a, b) in outline) best = Mathf.Min(best, SegDist(p, a, b));
                return best;
            }
            float LiftAt(float x, float z, out BPSite site, out float dc)
            {
                site = BPAt(x, z); dc = DistCut(x, z);
                return BPDune(x, z) * BPFade(site, from, to, dc, keep) * BPKeep(x, z, keep);
            }

            // ---- THE FINE GROUND: every cut triangle in 1 m ones, welded
            var vIndex = new Dictionary<long, int>();
            var nV = new List<Vector3>(); var nN = new List<Vector3>(); var nU = new List<Vector2>(); var nC = new List<Color32>();
            var nT = new List<int>();
            var lift = new List<float>();
            float tile = theme.groundTile > 0f ? theme.groundTile : 12f;
            float maxLift = 0f; int duneVerts = 0;
            // the splat's broad patches (Sand_08 ~20 %, as the demo's splat)
            float Patch(float x, float z)
            {
                float a = Mathf.PerlinNoise(x / 38f + 311.7f, z / 38f + 97.3f) * 0.65f + Mathf.PerlinNoise(x / 14f + 51.1f, z / 14f + 7.9f) * 0.35f;
                return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.56f, 0.70f, a));
            }
            int VertexAt(Vector3 basePos, Vector3 baseNrm)
            {
                long k = Key(basePos);
                if (vIndex.TryGetValue(k, out int idx)) return idx;
                float x = basePos.x, z = basePos.z;
                float L = LiftAt(x, z, out var site, out float dc);
                // the normal: the venue's own (Gouraud) normal, turned by the dune's slope (central differences)
                const float e = 0.5f;
                float lx = LiftAt(x + e, z, out _, out _) - LiftAt(x - e, z, out _, out _);
                float lz = LiftAt(x, z + e, out _, out _) - LiftAt(x, z - e, out _, out _);
                var bn = baseNrm.normalized;
                float dhx = -bn.x / Mathf.Max(bn.y, 0.2f) + lx / (2f * e), dhz = -bn.z / Mathf.Max(bn.y, 0.2f) + lz / (2f * e);
                var n = (Mathf.Abs(lx) + Mathf.Abs(lz) < 1e-5f) ? bn : new Vector3(-dhx, 1f, -dhz).normalized;
                idx = nV.Count;
                nV.Add(new Vector3(x, basePos.y + L, z)); nN.Add(n); nU.Add(new Vector2(x / tile, z / tile));
                lift.Add(L);
                if (L > 0.5f) duneVerts++;
                maxLift = Mathf.Max(maxLift, L);
                // the splat: r the venue's floor at the cut, g the second sand in patches, b the rippled sand on the
                // dunes' slopes and in their hollows
                // (12-04 resume, the coordinator: the pack's own sand brightness inside, faded to the venue's floor over a WIDE band)
                float r = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(4f, BPEdgeBandM, dc));
                float slope = Mathf.Sqrt(lx * lx + lz * lz) / (2f * e);
                float duneHere = BPFade(site, from, to, dc, keep);
                float hollow = duneHere > 0.4f ? Mathf.Clamp01(1f - L / 0.9f) : 0f;
                float b = Mathf.Clamp01(Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.12f, 0.32f, slope)) * 0.85f + hollow * 0.55f);
                float g = Patch(x, z) * (1f - b);
                nC.Add(new Color32((byte)Mathf.RoundToInt(r * 255f), (byte)Mathf.RoundToInt(g * 255f), (byte)Mathf.RoundToInt(b * 255f), 255));
                vIndex[k] = idx;
                return idx;
            }
            foreach (var t in cutTris)
            {
                float longest = Mathf.Max(Vector3.Distance(t.a, t.b), Mathf.Max(Vector3.Distance(t.b, t.c), Vector3.Distance(t.c, t.a)));
                // the same count of steps on every triangle (the 12 m cells' legs in 1 m): shared edges meet vertex for vertex
                int N = Mathf.Max(1, Mathf.RoundToInt(tile / BPCell));
                var idx = new int[N + 1, N + 1];
                for (int i = 0; i <= N; i++)
                    for (int j = 0; j <= N - i; j++)
                    {
                        float u = (float)i / N, w = (float)j / N, vv = 1f - u - w;
                        var p = t.a * vv + t.b * u + t.c * w;
                        var nb = t.na * vv + t.nb * u + t.nc * w;
                        idx[i, j] = VertexAt(p, nb);
                    }
                for (int i = 0; i < N; i++)
                    for (int j = 0; j < N - i; j++)
                    {
                        nT.Add(idx[i, j]); nT.Add(idx[i + 1, j]); nT.Add(idx[i, j + 1]);
                        if (j < N - i - 1) { nT.Add(idx[i + 1, j]); nT.Add(idx[i + 1, j + 1]); nT.Add(idx[i, j + 1]); }
                    }
            }
            // keep every triangle facing up (the cut triangles' winding is the venue's)
            for (int i = 0; i < nT.Count; i += 3)
            {
                var a = nV[nT[i]]; var b = nV[nT[i + 1]]; var c = nV[nT[i + 2]];
                if (Vector3.Cross(b - a, c - a).y < 0f) { int s = nT[i + 1]; nT[i + 1] = nT[i + 2]; nT[i + 2] = s; }
            }
            int groundTris = nT.Count / 3;
            // THE SKIRT: under the cut's outline, 0.5 m down, drawn only (no collider) - the 1 m vertices along a 12 m
            // venue edge are T-junctions, and a sub-pixel crack there would show the sky through the island
            var fineEdge = new Dictionary<(int, int), int>();
            for (int i = 0; i < nT.Count; i += 3)
                for (int e = 0; e < 3; e++)
                {
                    int a = nT[i + e], b = nT[i + (e + 1) % 3];
                    var k = a < b ? (a, b) : (b, a);
                    fineEdge[k] = fineEdge.TryGetValue(k, out int c) ? c + 1 : 1;
                }
            var skirtT = new List<int>();
            int skirtQuads = 0;
            foreach (var kv in fineEdge)
            {
                if (kv.Value != 1) continue;
                int a = kv.Key.Item1, b = kv.Key.Item2;
                int a2 = nV.Count; nV.Add(nV[a] + Vector3.down * 0.5f); nN.Add(nN[a]); nU.Add(nU[a]); nC.Add(nC[a]); lift.Add(0f);
                int b2 = nV.Count; nV.Add(nV[b] + Vector3.down * 0.5f); nN.Add(nN[b]); nU.Add(nU[b]); nC.Add(nC[b]); lift.Add(0f);
                skirtT.AddRange(new[] { a, b, b2, a, b2, a2, a, b2, b, a, a2, b2 });   // both faces
                skirtQuads++;
            }
            var gm = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            gm.SetVertices(nV); gm.SetNormals(nN); gm.SetUVs(0, nU); gm.SetColors(nC);
            gm.subMeshCount = 1;
            var allT = new List<int>(nT); allT.AddRange(skirtT);
            gm.SetTriangles(allT, 0);
            gm.RecalculateBounds();
            SaveMesh(gm, "BeachProofGround");
            var colMesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            colMesh.SetVertices(nV); colMesh.SetTriangles(nT, 0); colMesh.RecalculateBounds();
            SaveMesh(colMesh, "BeachProofGroundCollider");
            var gMat = BeachProofGroundMat(nC, nT);
            var ng = new GameObject("GroundN_BPnew");
            ng.transform.SetParent(newSet.transform, false);
            ng.AddComponent<MeshFilter>().sharedMesh = gm;
            ng.AddComponent<MeshRenderer>().sharedMaterial = gMat;
            var nmc = ng.AddComponent<MeshCollider>(); nmc.sharedMesh = colMesh; nmc.sharedMaterial = SlidePhys();
            ng.isStatic = true;

            // the plants and pieces stand on the NEW ground only
            oldSet.SetActive(false); newSet.SetActive(true);
            Physics.SyncTransforms();
            string cover = BuildBeachProofCover(newSet.transform, from, to, keep);
            string placed = BuildBeachProofPieces(newSet.transform, from, to, keep);

            var st = root.AddComponent<BeachProofStretch>();
            st.oldSet = oldSet; st.newSet = newSet; st.fromM = from; st.toM = to;
            st.Apply();   // as BeachProof.On says (the default, or PSX_BEACHPROOF at the build)
            BeachProofBuilt = $"BUILT {from:0}-{to:0} m, shown {(BeachProof.On ? "NEW" : "OLD")}";
            Log($"BEACH PROOF ({track.id}, {from:0}-{to:0} m along the run, {BPHalfW:0} m each side): cut {cutTris.Count} venue triangles out of {chunksCut} chunks (OLD set); " +
                $"NEW ground {nV.Count} vertices, {groundTris} triangles of {BPCell:0.0} m + a skirt of {skirtQuads} quads; dunes on {duneVerts} vertices (max {maxLift:0.0} m), " +
                $"{keep.Count} footprints kept flat; {cover}; {placed}; shown: {(BeachProof.On ? "NEW" : "OLD")}; {clock.ElapsedMilliseconds} ms.");
        }

        /// <summary>The stretch's ground material: the venue's floor (its tint, its sand_07 patches) carried over for
        /// the edge, the pack's sands inside (PSX_SANDSPLAT), Sand_01's normal and AO maps (PSX_HD).</summary>
        static Material BeachProofGroundMat(List<Color32> splat, List<int> tris)
        {
            var venue = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/" + MeshPrefix + "Ground.mat");
            string path = MatDir + "/" + MeshPrefix + "BeachProofGround.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(venue); AssetDatabase.CreateAsset(mat, path); }
            else { mat.shader = venue.shader; mat.CopyPropertiesFromMaterial(venue); mat.shaderKeywords = venue.shaderKeywords; }
            var A = AssetDatabase.LoadAssetAtPath<Texture2D>(BPGround + "/T_ground_sand_01_BC.png");
            var B = AssetDatabase.LoadAssetAtPath<Texture2D>(BPGround + "/T_ground_sand_08_BC.png");
            var C = AssetDatabase.LoadAssetAtPath<Texture2D>(BPGround + "/T_ground_sand_03_BC.png");
            if (AssetImporter.GetAtPath(BPGround + "/T_ground_sand_01_AO_H_SM.png") is TextureImporter ai && ai.sRGBTexture)
            { ai.sRGBTexture = false; ai.SaveAndReimport(); }
            var AO = AssetDatabase.LoadAssetAtPath<Texture2D>(BPGround + "/T_ground_sand_01_AO_H_SM.png");
            mat.SetFloat("_SandSplat", 1f);
            mat.SetTexture("_SplatA", A); mat.SetTexture("_SplatB", B != null ? B : A); mat.SetTexture("_SplatC", C != null ? C : A);
            // the demo's own tile sizes: Sand_01 and Sand_08 2 m, Sand_03 5 m
            mat.SetVector("_SplatTiles", new Vector4(1f / 2f, 1f / 2f, 1f / 5f, 0f));
            // THE INNER TINT: the inner sands' mean (as the splat mixes them) brought to the venue floor's mean
            // (as its tint and patches mix it), so the stretch's edge holds the venue's light (measured in the shots)
            var vm = TexMeanLinear(venue.mainTexture) * (0.64f) + TexMeanLinear(venue.GetTexture("_BlendTex")) * 0.36f;
            vm *= venue.color.linear;
            double sg = 0, sb = 0; int n = 0;
            for (int i = 0; i < splat.Count; i++) { if (splat[i].r > 128) continue; sg += splat[i].g / 255.0; sb += splat[i].b / 255.0; n++; }
            float gm = n > 0 ? (float)(sg / n) : 0.2f, bm = n > 0 ? (float)(sb / n) : 0.2f;
            Color ma = TexMeanLinear(A), mb = TexMeanLinear(B != null ? B : A), mc = TexMeanLinear(C != null ? C : A);
            Color im = (ma * (1f - gm) + mb * gm) * (1f - bm) + mc * bm;
            float Lum(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
            // THE PACK'S OWN BRIGHTNESS inside (x1; the venue floor is darker: it was matched to the old grass on 12-03).
            // PSX_BEACHPROOF_SANDMATCH=1 = the 12-04 morning's x0.50 (inner mean = the venue floor's mean).
            float k = System.Environment.GetEnvironmentVariable("PSX_BEACHPROOF_SANDMATCH") == "1" ? Lum(vm) / Mathf.Max(Lum(im), 1e-4f) : 1f;
            k *= EnvFloat("PSX_BEACHPROOF_SANDGAIN", 1f);
            BPInnerLum = Lum(im) * k;
            // as a colour in the material's space (sRGB-entered: SetColor takes gamma)
            mat.SetColor("_SplatTint", new Color(k, k, k, 1f).gamma);
            mat.EnableKeyword("PSX_SANDSPLAT");
            SetHDNormal(mat, System.Environment.GetEnvironmentVariable("PSX_BEACHPROOF_NORMAL") == "0" ? null : BPGround + "/T_ground_sand_01_N.png");
            mat.SetTexture("_HDAO", System.Environment.GetEnvironmentVariable("PSX_BEACHPROOF_AO") == "0" ? null : AO);
            EditorUtility.SetDirty(mat);
            Log($"BEACH PROOF ground: venue floor mean (linear) {Lum(vm):0.000}, inner sands {Lum(im):0.000} (Sand_01 {Lum(ma):0.000}, Sand_08 {Lum(mb):0.000}, Sand_03 {Lum(mc):0.000}; splat g {gm:0.00} b {bm:0.00}) -> inner tint x{k:0.000}");
            return mat;
        }

        static float EnvFloat(string key, float d) =>
            float.TryParse(System.Environment.GetEnvironmentVariable(key), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : d;

        /// <summary>A texture's mean colour, linear (a 256 x 256 blit read back).</summary>
        static Color TexMeanLinear(Texture t)
        {
            if (t == null) return Color.gray;
            var rt = RenderTexture.GetTemporary(256, 256, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            Graphics.Blit(t, rt);
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(256, 256, TextureFormat.RGBAFloat, false, true);
            tex.ReadPixels(new Rect(0, 0, 256, 256), 0, 0); tex.Apply();
            RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
            var px = tex.GetPixels(); Object.DestroyImmediate(tex);
            double r = 0, g = 0, b = 0;
            foreach (var c in px) { r += c.r; g += c.g; b += c.b; }
            return new Color((float)(r / px.Length), (float)(g / px.Length), (float)(b / px.Length), 1f);
        }

        /// <summary>Where along the run both sides are open land (logged every 50 m): the ocean and the sound each side
        /// at 80 m, and the solids within 80 m.</summary>
        static void BeachProofSurvey(Transform parent)
        {
            var rows = new List<string>();
            var solids = new List<Bounds>();
            foreach (var r in parent.GetComponentsInChildren<Renderer>())
            {
                string n = r.name;
                if (n.StartsWith("GroundN_") || n.StartsWith("GroundF_") || n.StartsWith("Horizon") || n.StartsWith("Sea") || n.StartsWith("Road") || n.StartsWith("Kerb")) continue;
                if (r.GetComponent<MeshForest>() != null) continue;
                var b = r.bounds; if (b.size.x > 60f || b.size.z > 60f) continue;
                solids.Add(b);
            }
            int step = Mathf.Max(1, Mathf.RoundToInt(50f / Spacing));
            for (int i = 0; i < stageWp.Count; i += step)
            {
                var p = stageWp[i]; var rt = stageRight != null && i < stageRight.Length ? stageRight[i] : Vector3.right;
                string Side(float sgn)
                {
                    int water = 0;
                    for (float d = 10f; d <= BPHalfW; d += 10f)
                    {
                        var q = p + rt * (sgn * d);
                        var s = StageSurfAt(q.x, q.z);
                        if (s == Surf.Water || s == Surf.Marsh) water++;
                    }
                    return water == 0 ? "land" : $"water/marsh x{water}";
                }
                int near = 0;
                foreach (var b in solids) { float dx = b.center.x - p.x, dz = b.center.z - p.z; if (dx * dx + dz * dz < (BPHalfW + 20f) * (BPHalfW + 20f)) near++; }
                rows.Add($"{i * Spacing:0} m: L {Side(-1f)}, R {Side(1f)}, solids within 100 m {near}");
            }
            Log("BEACH PROOF survey (every 50 m): " + string.Join("; ", rows));
        }
    }
}
