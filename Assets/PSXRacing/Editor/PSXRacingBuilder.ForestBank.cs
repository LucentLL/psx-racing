using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// A CUT BANK IN THE WOODS (ALIGN-1217 round 2, Lake Lure; a scene build, PC). The low cuts beside US 64/74A stood as
    /// one flat plane of mown grass with a ruled edge against the leaf litter behind ("walls of grass", his slides 12-13).
    /// A bank there is the forest floor running down to the ditch: so the face and the land behind it are ONE surface in
    /// the hillside's own material (leaf litter, its grass patches, its seasons), its foot and its top edge rounded over
    /// about two metres, its slope uneven, with grass in patches, ferns, fallen branches, small stones, and rocks breaking
    /// out of it where it stands high. What is drawn is what is solid.
    /// The same slope (<see cref="BankSpots"/>, <see cref="SlopeNoise"/>) dresses the long slopes under a side road
    /// (PSXRacingBuilder.StageSideRoads). PSX_FORESTBANK=0: the grass plane as before.
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        static bool ForestBankOn => PCContent && GrassBank2 && Environment.GetEnvironmentVariable("PSX_FORESTBANK") != "0";

        struct BankSpot { public Vector3 p, n; public int kind; public float r; }
        /// <summary>Where the banks' plants and litter go (kind 0 grass or fern, 1 leaf litter, 2 branch, 3 stone).</summary>
        static readonly List<BankSpot> bankSpots = new List<BankSpot>();
        static readonly List<(Vector3 p, Vector3 n, Vector3 outw, float h)> bankRockSites = new List<(Vector3, Vector3, Vector3, float)>();
        static readonly List<(Vector3 p, float r)> bankRockAt = new List<(Vector3, float)>();
        static int forestBanks, forestBankTris, bankRocks; static float forestBankM;

        static void ForestBankReset() { bankSpots.Clear(); bankRockSites.Clear(); bankRockAt.Clear(); forestBanks = forestBankTris = bankRocks = 0; forestBankM = 0f; }

        /// <summary>The unevenness of a soil slope at a point, metres (-0.1 to 0.24): hollows metres long, and clods.</summary>
        static float SlopeNoise(Vector3 p) =>
            (Mathf.PerlinNoise(p.x * 0.31f + 41.3f, p.z * 0.31f + p.y * 0.23f + 17.9f) - 0.38f) * 0.34f
            + (Mathf.PerlinNoise(p.x * 1.13f + 7.7f, p.z * 1.13f + p.y * 0.9f + 63.1f) - 0.5f) * 0.10f;

        /// <summary>The rows of a bank: shares of the face, then of the way from the crest to the rock top's own samples.</summary>
        static readonly float[] FbFace = { 0f, 0.10f, 0.24f, 0.42f, 0.60f, 0.78f, 0.90f, 1f }, FbTop = { 0.10f, 0.25f, 0.5f, 1f };
        const int FbJoin = 4, FbSub = 3;
        const float FbRoundM = 1.0f;

        /// <summary>The bank of one grass cut as one mesh: the toe's skirt, the face, the rounded crest and the land behind.
        /// <paramref name="ring"/> holds each station's top section (world points, crest first, M a station).</summary>
        static void BuildForestBank(List<Vector3> pts, Transform parent, int no, float side, List<int> st, List<float> hh,
                                    Vector3[] toe, Vector3[] foot, Vector3[] crest, Vector3[] outwAt, bool[] faced, List<Vector3> ring, int M, Material mat)
        {
            int R = st.Count, rows = FbFace.Length + FbTop.Length + (M - 1 - FbJoin), s = SideIx(side);
            float half = RoadWidth * 0.5f;
            float E(int k, Vector3 p) => (p.x - pts[st[k]].x) * outwAt[k].x + (p.z - pts[st[k]].z) * outwAt[k].z - half;
            // each station's section, rounded
            var sec = new Vector3[R, rows]; var amp = new float[R, rows];
            for (int k = 0; k < R; k++)
            {
                var poly = new List<Vector2> { new Vector2(E(k, foot[k]), foot[k].y) };
                for (int j = 0; j < M; j++)
                {
                    var q = new Vector2(E(k, ring[k * M + j]), ring[k * M + j].y);
                    if (q.x > poly[poly.Count - 1].x + 1e-3f) poly.Add(q); else if (j == 0) poly[0] = new Vector2(poly[0].x, Mathf.Max(poly[0].y, q.y));
                }
                float At(float e)
                {
                    if (e <= poly[0].x) return poly[0].y;
                    for (int j = 1; j < poly.Count; j++)
                        if (e <= poly[j].x) return Mathf.Lerp(poly[j - 1].y, poly[j].y, (e - poly[j - 1].x) / (poly[j].x - poly[j - 1].x));
                    return poly[poly.Count - 1].y;
                }
                float eT = poly[0].x, eC = Mathf.Max(eT, E(k, crest[k])), eJ = Mathf.Max(eC, E(k, ring[k * M + FbJoin]));
                float bump = faced[k] ? Mathf.Clamp01(hh[k] / 1.4f) : 0f;
                for (int r = 0; r < rows; r++)
                {
                    float e, a = 0f;
                    if (r < FbFace.Length) { e = Mathf.Lerp(eT, eC, FbFace[r]); a = bump * Mathf.SmoothStep(0f, 1f, FbFace[r] * 2.2f); }
                    else if (r < FbFace.Length + FbTop.Length) { float u = FbTop[r - FbFace.Length]; e = Mathf.Lerp(eC, eJ, u); a = bump * (1f - u); }
                    else e = E(k, ring[k * M + FbJoin + 1 + r - FbFace.Length - FbTop.Length]);
                    float w = Mathf.Min(FbRoundM, Mathf.Min(e - eT, eJ - e)), y;
                    if (w > 0.05f) { y = 0f; for (int q = -6; q <= 6; q++) y += At(e + w * q / 6f); y /= 13f; }
                    else y = At(e);
                    Vector3 p = pts[st[k]] + outwAt[k] * (half + e);
                    p.y = y;
                    sec[k, r] = p; amp[k, r] = a;
                }
            }
            // the surface: FbSub columns a station
            int C = (R - 1) * FbSub + 1;
            var v = new List<Vector3>(C * rows); var uv = new List<Vector2>(); var t = new List<int>();
            for (int c = 0; c < C; c++)
            {
                int k = Mathf.Min(R - 2, c / FbSub); float f = (c - k * FbSub) / (float)FbSub;
                Vector3 outw = Vector3.Lerp(outwAt[k], outwAt[k + 1], f).normalized;
                for (int r = 0; r < rows; r++)
                {
                    Vector3 p = Vector3.Lerp(sec[k, r], sec[k + 1, r], f);
                    float a = Mathf.Lerp(amp[k, r], amp[k + 1, r], f);
                    if (a > 0f)
                    {
                        float nz = SlopeNoise(p) * a;
                        if (r >= FbFace.Length) nz = Mathf.Max(0f, nz);            // behind the crest never under the lattice
                        p += (Vector3.up * 0.75f - outw * 0.45f) * nz;
                    }
                    v.Add(p); uv.Add(new Vector2(p.x / theme.groundTile, p.z / theme.groundTile));
                }
                if (c == 0) continue;
                int b = c * rows, a0 = b - rows;
                for (int r = 0; r + 1 < rows; r++) QuadFacingSkipFlat(v, t, a0 + r, a0 + r + 1, b + r + 1, b + r, Vector3.up - outw * 0.6f);
            }
            // the skirt under the ditch's backslope, its own vertices (the slope's light must not bend into it)
            for (int k = 0; k + 1 < R; k++)
            {
                if (!faced[k] && !faced[k + 1]) continue;
                int b = v.Count;
                foreach (var p in new[] { toe[k], sec[k, 0], sec[k + 1, 0], toe[k + 1] }) { v.Add(p); uv.Add(new Vector2(p.x / theme.groundTile, p.z / theme.groundTile)); }
                QuadFacingSkipFlat(v, t, b, b + 1, b + 2, b + 3, -outwAt[k]);
            }
            if (t.Count == 0) return;

            // what the plants and the trees stand on (StageBankTopY): the same section
            for (int k = 0; k < R; k++)
            {
                if (hasTunnels && tunnelIn[st[k]]) continue;
                int key = s * RsStationKey + st[k];
                if (!faced[k] && rsBankTop.ContainsKey(key) && hh[k] <= 0f) continue;
                var o = new Vector2[rows];
                for (int r = 0; r < rows; r++) o[r] = new Vector2(E(k, sec[k, r]), sec[k, r].y);
                rsBankTop[key] = o;
            }

            for (int k = 1; k < R; k++)
            {
                if (!faced[k] || !faced[k - 1] || Mathf.Min(hh[k], hh[k - 1]) < 0.6f) continue;
                forestBankM += Spacing;
                int c0 = (k - 1) * FbSub;
                float wide = Vector3.Distance(sec[k, 0], sec[k, FbFace.Length + 1]);
                SlopeSpots(v, rows, c0, FbSub, FbFace.Length + 1, Spacing, wide, st[k] * 2 + s);
                // rocks breaking out of the high ones
                float h = Mathf.Min(hh[k], hh[k - 1]);
                if (h >= 1.7f && RHash(st[k], s, 611) < (h > 3.5f ? 0.55f : 0.34f))
                {
                    float u = Mathf.Lerp(0.2f, 0.75f, RHash(s, st[k], 613)) * (FbFace.Length - 1); int r = Mathf.FloorToInt(u);
                    int i0 = c0 * rows + r;
                    Vector3 p = Vector3.Lerp(v[i0], v[i0 + 1], u - r), nn = Vector3.Cross(v[i0 + rows] - v[i0], v[i0 + 1] - v[i0]).normalized;
                    bankRockSites.Add((p, nn.y < 0f ? -nn : nn, outwAt[k], h));
                }
            }

            var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
            SaveMesh(m, "BankTopMesh" + no);          // (drivable: out of CompressibleMesh's 16-bit quantisation)
            var go = new GameObject("BankTop" + no);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            var mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = m; mc.sharedMaterial = SlidePhys();
            go.isStatic = true;
            forestBanks++; forestBankTris += t.Count / 3;
        }

        /// <summary>Plants and litter over a stretch of slope laid as a grid (rows a column): grass close together in
        /// patches, ferns and leaves between them, a branch or a stone here and there.</summary>
        static void SlopeSpots(List<Vector3> v, int rows, int c0, int cols, int useRows, float alongM, float wideM, int seed)
        {
            int want = Mathf.FloorToInt(alongM * wideM * 2.0f + RHash(seed, 7, 619));
            for (int q = 0; q < want; q++)
            {
                float a = RHash(seed, q, 621) * cols * 0.999f, b = Mathf.Lerp(0.35f, useRows - 1.01f, RHash(q, seed, 623));
                int c = Mathf.FloorToInt(a), r = Mathf.FloorToInt(b), i = (c0 + c) * rows + r;
                if (i + rows + 1 >= v.Count) continue;
                Vector3 p0 = Vector3.Lerp(v[i], v[i + rows], a - c), p1 = Vector3.Lerp(v[i + 1], v[i + rows + 1], a - c), p = Vector3.Lerp(p0, p1, b - r);
                Vector3 n = Vector3.Cross(v[i + rows] - v[i], v[i + 1] - v[i]); if (n.y < 0f) n = -n;
                if (n.sqrMagnitude < 1e-8f) continue;
                n.Normalize();
                float patch = Mathf.PerlinNoise(p.x * 0.21f + 11.1f, p.z * 0.21f + 5.3f), roll = RHash(q, seed, 627);
                int kind;
                if (patch > 0.52f ? roll < 0.80f : roll < 0.26f) kind = 0;
                else if (roll > 0.955f) kind = 3;
                else if (roll > 0.91f) kind = 2;
                else if (roll > 0.80f) kind = 1;
                else continue;
                bankSpots.Add(new BankSpot { p = p, n = n, kind = kind, r = RHash(seed, q, 629) });
            }
        }

        /// <summary>One near chunk's share of the banks' plants and litter, laid on the slope itself.</summary>
        static void AddBankPlants(MeshTreeKit kit, float ox, float oz, float size, List<Vector4> inst, List<Vector2> scaleVar,
                                  Dictionary<int, Vector2> tilts, ref int added, ref float ySum)
        {
            if (bankRockAt.Count == 0 && bankSpots.Count > 0)
                foreach (var c in cliffPlaces) if (c.solid != null) bankRockAt.Add((c.pos, c.r));       // every stone that is solid as itself
            foreach (var sp in bankSpots)
            {
                Vector3 p = sp.p;
                if (p.x < ox || p.x >= ox + size || p.z < oz || p.z >= oz + size) continue;
                bool inRock = false;
                float reach = sp.kind == 1 ? 1.5f : sp.kind == 2 ? 1.2f : sp.kind == 3 ? 0.5f : 0.4f;      // a leaf patch or a branch is metres long
                foreach (var (c, r) in bankRockAt) if ((c.x - p.x) * (c.x - p.x) + (c.z - p.z) * (c.z - p.z) < (r + reach) * (r + reach)) { inRock = true; break; }
                if (inRock || !RockClearOfSolids(p + Vector3.up * 0.3f, reach + 0.6f, true)) continue;
                if (T3wOnWalk(p.x, p.z, reach + 0.15f)) { t3wPlantsOut++; continue; }   // (the town's walks and steps)
                if (StageCorridor(p.x, p.z, RoadWidth * 0.5f + 1.3f + Mathf.Max(0.9f, reach), out _)) continue;
                var pool = sp.kind == 0 ? kit.cover : kit.debris[sp.kind - 1];
                if (pool == null || pool.Length == 0) continue;
                int hsh = Mathf.FloorToInt(sp.r * 65535f), vi = pool[hsh % pool.Length];
                float u = (hsh % 251) / 250f, sc, sink;
                if (sp.kind == 0) { sc = Mathf.Lerp(1.1f, 2.1f, u); sink = 0.05f; }
                else if (sp.kind == 1) { sc = Mathf.Lerp(0.9f, 1.5f, u); sink = 0.01f; }
                else if (sp.kind == 2) { sc = Mathf.Lerp(0.8f, 1.2f, u); sink = 0.04f; }
                else { sc = Mathf.Lerp(0.45f, 1.1f, u * u); sink = 0.10f * sc; }
                if (sp.kind != 0) tilts[inst.Count] = new Vector2(Mathf.Atan2(sp.n.z, sp.n.y) * Mathf.Rad2Deg, -Mathf.Atan2(sp.n.x, sp.n.y) * Mathf.Rad2Deg);
                inst.Add(new Vector4(p.x, p.y - sink, p.z, hsh % 360));
                scaleVar.Add(new Vector2(sc, vi));
                ySum += p.y;
                added++;
            }
        }

        /// <summary>The rocks that break out of a high bank: the forest's lying stones, near half sunk, solid as drawn.</summary>
        static void PlaceBankRocks(Transform root)
        {
            var kit = bankRockSites.Count > 0 ? LoadMeshTreeKit() : null;
            if (kit == null || boulderVars.Count == 0) return;
            var pool = boulderLying.Count > 0 ? boulderLying : boulderVars;
            var holder = new GameObject("BankRocks");
            holder.transform.SetParent(root, false);
            float half = RoadWidth * 0.5f;
            foreach (var (p0, n, outw, h) in bankRockSites)
            {
                int a = Mathf.FloorToInt(p0.x * 9f), b = Mathf.FloorToInt(p0.z * 9f);
                float r1 = RHash(a, b, 631), r2 = RHash(b, a, 633);
                int vi = pool[(int)(r2 * 9973f) % pool.Count]; var vr = kit.variants[vi];
                float sc = Mathf.Lerp(0.8f, Mathf.Min(1.9f, h * 0.55f), r1) / Mathf.Max(vr.height, 0.1f), rad = BoulderRadius(vr) * sc;
                if (rad > 1.5f) { sc *= 1.5f / rad; rad = 1.5f; }
                Vector3 p = p0 - n * (vr.height * sc * 0.42f);
                if (!StageCorridor(p.x, p.z, half + 40f, out RoadFoot f)) continue;
                float e = f.d - half; if (e - rad < CutToeE - 0.25f) p += outw * (CutToeE - 0.25f - e + rad);
                if (StageKeepOut(p.x, p.z) || !RockClearOfSolids(p + Vector3.up * (vr.height * sc * 0.5f), rad, true)) continue;
                bool crowded = false; foreach (var q in boulderSpots) if ((q - p).sqrMagnitude < 12f) crowded = true;
                if (crowded) continue;
                boulderSpots.Add(p);
                var go = new GameObject("Boulder"); float yaw = r2 * 360f;
                cliffPlaces.Add(new CliffPlace { pos = p, yaw = yaw, scale = sc, v = vi, r = rad, solid = go, lift = vr.height * sc * 0.5f });
                go.transform.SetParent(holder.transform, false);
                go.transform.localPosition = p; go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f); go.transform.localScale = Vector3.one * sc;
                var hull = new GameObject("Boulder");
                hull.transform.SetParent(go.transform, false);
                hull.transform.localPosition = vr.pre.GetColumn(3); hull.transform.localRotation = vr.pre.rotation; hull.transform.localScale = vr.pre.lossyScale;
                var mc = hull.AddComponent<MeshCollider>();
                mc.sharedMesh = vr.lods[0]; mc.convex = !(BankSolid && !BankFit); mc.sharedMaterial = GetOrCreatePhysMat("WallPhys", 0.05f, 0.05f);
                hull.layer = SolidLayer; go.isStatic = hull.isStatic = true;
                bankRocks++;
            }
            Physics.SyncTransforms();
        }
    }
}
