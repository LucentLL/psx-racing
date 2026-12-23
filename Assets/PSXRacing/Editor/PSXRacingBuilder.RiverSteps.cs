using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (water3-1222) THE ROCKY BROAD IN STEPS. The owner, 12-22: "the white rapids didn't make much sense on a flat water
    /// surface without rocks." The river between Bat Cave and Chimney Rock is a boulder river: it stands in pools and drops
    /// over rows of rock. Built here: the water's surface with its lips (RiverShape.WithSteps), a row of the owned pack's
    /// boulders in every lip with a gap or two the water runs through, more of them strewn where it is steep and along both
    /// banks, each half sunk and dark and wet at the waterline; a bed of stones under it that comes up to the banks, so the
    /// water's edge lies on something; and the water's edge where the ground meets it instead of a fixed width (42 in 100
    /// of the old edges hung over lower ground). Flat reaches get none of it: no rock in the water, no lip, no foam.
    /// PSX_RIVER_STEPS=1 builds it; without it the river is as it was (until its pictures are looked at).
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        static void BuildSteppedRiver(Transform parent, WorldRiver R, int last, Material mat)
        {
            int n0 = last + 1;
            var old = new RiverLine { xz = new float[2 * n0], y = new float[n0], w = new float[n0], speed = new float[n0], white = new float[n0] };
            Array.Copy(R.xz, old.xz, 2 * n0); Array.Copy(R.y, old.y, n0); Array.Copy(R.w, old.w, n0); Array.Copy(R.speed, old.speed, n0); Array.Copy(R.white, old.white, n0);
            var rng = new System.Random(64);
            float F() => (float)rng.NextDouble();
            var r = RiverShape.WithSteps(old, rng);
            var along = RiverShape.Along(r);
            int n = r.y.Length, across = r.across, row = across + 1;

            // ---- the water's edge: where the ground stands out of the water, or a little past the mapped width ----
            r.hl = new float[n]; r.hr = new float[n];
            int open = 0;
            for (int side = 0; side < 2; side++)
            {
                var e = new float[n];
                for (int i = 0; i < n; i++)
                {
                    Vector2 way = RiverShape.Way(r, i, out _, out _);
                    float half = r.w[i] * 0.5f, far = half + 7f, s = side == 0 ? 1f : -1f, hit = -1f;
                    for (float d = half * 0.35f; d <= far; d += 0.5f)
                    {
                        float x = r.xz[2 * i] - way.y * d * s, z = r.xz[2 * i + 1] + way.x * d * s;
                        if (StageKeepOutRoad(x, z, -3f)) { hit = d; break; }   // (never under the road's own shoulder)
                        if (WorldGroundY(x, z) > r.y[i] + 0.05f) { hit = d + 0.7f; break; }
                    }
                    if (hit < 0f) { hit = half + RiverShape.BankM; open++; }
                    e[i] = Mathf.Min(hit, RiverShape.FoamHalfM - 0.5f);
                }
                // the widest of three, then the mean of five: a bank, not a saw
                var m = new float[n]; var o = side == 0 ? r.hl : r.hr;
                for (int i = 0; i < n; i++) m[i] = Mathf.Max(e[i], Mathf.Max(e[Mathf.Max(0, i - 1)], e[Mathf.Min(n - 1, i + 1)]));
                for (int i = 0; i < n; i++) { float t = 0f; for (int k = -2; k <= 2; k++) t += m[Mathf.Clamp(i + k, 0, n - 1)]; o[i] = t / 5f; }
            }
            // ---- the bed: a trough of stones 0.7 to 1 m under the surface, up to the banks ----
            float BedDepth(int i, float u) => Mathf.Lerp(-0.22f, Mathf.Clamp(r.w[i] / 22f, 0.65f, 1.0f), 1f - Mathf.Pow(Mathf.Abs(u), 2.6f))
                                              + 0.22f * (Mathf.PerlinNoise(along[i] / 3.1f, u * 5f + 7f) - 0.5f) * (1f - Mathf.Abs(u));
            r.deep = new byte[n * row];
            for (int i = 0; i < n; i++)
                for (int c = 0; c < row; c++) { float u = -1f + 2f * c / across; r.deep[i * row + c] = WaterBodies.Depth(BedDepth(i, u)); }

            // ---- the boulders ----
            var meshes = WorldRockMeshes(out _);
            Material rockMat = null;
            var placed = new List<(float a, float c, float half, float top, float size, int mesh, Quaternion turn, bool bank)>();
            if (meshes.Count > 0)
            {
                rockMat = NMLitMat("NM_riverboulder", "Assets/StoreAssets/NMForest/Rocks", "T_beech_forest_stones_01_BC_SM", "T_beech_forest_stones_01_N", null, false,
                                   new Color(0.92f, 0.90f, 0.86f), maskIsHdrp: false);
                rockMat.SetVector("_LeafVivid", new Vector4(0.45f, 1.35f, 0f, 0f));   // (grey granite washed by the river, not the forest's moss)
                if (rockMat.HasProperty("_HouseTint")) rockMat.SetFloat("_HouseTint", 1f);   // (its corners' colour: dark where it is wet)
                EditorUtility.SetDirty(rockMat);
                var full = new List<int>(); var small = new List<int>();
                for (int k = 0; k < meshes.Count; k++) (meshes[k].vertexCount > 300 ? full : small).Add(k);
                if (full.Count == 0) full = small; if (small.Count == 0) small = full;
                bool Free(float a, float c, float size)
                {
                    for (int k = placed.Count - 1; k >= 0 && k > placed.Count - 40; k--)
                        if (Mathf.Abs(placed[k].a - a) < 6f && new Vector2(placed[k].a - a, placed[k].c - c).magnitude < 0.36f * (placed[k].size + size)) return false;
                    return true;
                }
                void Rock(float a, float c, float size, float share, bool bank)
                {
                    Vector3 p = RiverShape.At(r, along, a, c, out _);
                    if (StageKeepOutRoad(p.x, p.z, size) || !Free(a, c, size)) return;
                    var set = size > 1.15f ? full : small; int k = set[rng.Next(set.Count)];
                    Vector3 b = meshes[k].bounds.size; float s = size / Mathf.Max(0.01f, Mathf.Max(b.x, b.z)), h = b.y * s;
                    float y = p.y;
                    if (bank) y = Mathf.Clamp(WorldGroundY(p.x, p.z), p.y - 0.4f, p.y + 1.2f);
                    placed.Add((a, c, 0.25f * (b.x + b.z) * s * 0.94f, y - p.y + share * h, size, k, Quaternion.Euler(F() * 20f - 10f, F() * 360f, F() * 20f - 10f), bank));
                }
                // a row in every lip, with a gap or two
                for (int k = 0; k + 3 < r.lips.Length; k += 4)
                {
                    float a = r.lips[k], drop = r.lips[k + 1], len = r.lips[k + 2], number = r.lips[k + 3];
                    int i = Mathf.Clamp(~Mathf.Min(-1, Array.BinarySearch(along, a)), 0, n - 1);
                    float left = r.hl[i], right = r.hr[i], gapA = Mathf.Lerp(-right, left, 0.2f + 0.6f * F()), gapB = F() < 0.5f ? Mathf.Lerp(-right, left, 0.1f + 0.8f * F()) : 1e6f;
                    for (float c = -right + 0.3f * F(); c < left;)
                    {
                        float size = (0.8f + 1.8f * F() * F()) * (0.8f + 0.6f * drop) + (F() < 0.12f ? 1.0f : 0f);
                        c += 0.5f * size;
                        if (Mathf.Abs(c - gapA) > 1.5f + 0.3f * size && Mathf.Abs(c - gapB) > 1.0f + 0.3f * size)
                            Rock(a + RiverShape.LipRag(number, c) + len * (0.2f + 0.5f * F()), c, size, F() < 0.2f ? 0.18f : 0.34f + 0.24f * F(), false);
                        c += 0.5f * size + 0.9f * F() * F();
                    }
                }
                // strewn where it is steep; stones on the banks all the way, few where it is flat
                for (float a = 6f; a < along[n - 1] - 8f; a += 5f)
                {
                    float fall = RiverShape.Fall(RiverShape.Grade(along, r.y, a));
                    int i = Mathf.Clamp(~Mathf.Min(-1, Array.BinarySearch(along, a)), 0, n - 1);
                    for (float want = fall * 1.1f; want > 0f; want -= 1f)
                        if (F() < want)
                            Rock(a + 5f * F(), Mathf.Lerp(-r.hr[i], r.hl[i], 0.06f + 0.88f * F()), F() < 0.14f ? 2.3f + 1.7f * F() : 0.6f + 1.3f * F(), F() < 0.25f ? 0.12f : 0.32f + 0.28f * F(), false);
                    for (int side = -1; side <= 1; side += 2)
                        if (F() < 0.10f + 0.45f * fall)
                            Rock(a + 5f * F(), side > 0 ? r.hl[i] + 0.4f * F() : -r.hr[i] - 0.4f * F(), 0.9f + 1.9f * F() * (0.35f + 0.65f * fall), 0.55f, true);
                }
                placed.Sort((p, q) => p.a.CompareTo(q.a));
                var rocks = new List<float>();
                foreach (var k in placed) if (!k.bank || k.top < 1f) { rocks.Add(k.a); rocks.Add(k.c); rocks.Add(k.half); rocks.Add(k.top); }
                r.rocks = rocks.ToArray();
            }
            else r.rocks = new float[0];

            // ---- the pieces, 300 m each ----
            Material bedMat = null;
            const string ground = "Assets/StoreAssets/NMForest/Ground";
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(ground + "/T_ground_beech_forest_stones_01_BC_SM.tga") != null)
            {
                bedMat = NMLitMat("NM_riverbed", ground, "T_ground_beech_forest_stones_01_BC_SM", "T_ground_beech_forest_stones_01_N", null, false, new Color(0.80f, 0.74f, 0.64f), maskIsHdrp: false);
                bedMat.SetVector("_LeafVivid", new Vector4(0.7f, 1.15f, 0f, 0f)); EditorUtility.SetDirty(bedMat);
            }
            int built = 0, at = 0, tris = 0;
            for (int i0 = 0; i0 < n - 1;)
            {
                int i1 = i0 + 1;
                while (i1 < n - 1 && along[i1] - along[i0] < 300f) i1++;
                var mesh = RiverShape.Ribbon(r, along, i0, i1 - i0);
                SaveMesh(mesh, "LureRiver_" + built);
                WorldWaterGO(parent, "River_" + built, mesh, mat);
                if (bedMat != null)
                {
                    var bm = RiverBed(r, along, i0, i1 - i0, BedDepth);
                    SaveMesh(bm, "LureRiverBed_" + built);
                    var bo = new GameObject("RiverBed_" + built);
                    bo.transform.SetParent(parent, false);
                    bo.AddComponent<MeshFilter>().sharedMesh = bm;
                    bo.AddComponent<MeshRenderer>().sharedMaterial = bedMat;
                    bo.isStatic = true;
                }
                var combine = new List<CombineInstance>(); var waterline = new List<float>();
                GameObject go = null;
                while (at < placed.Count && placed[at].a < along[i1])
                {
                    var k = placed[at++]; var m = meshes[k.mesh];
                    float s = k.size / Mathf.Max(0.01f, Mathf.Max(m.bounds.size.x, m.bounds.size.z));
                    Vector3 p = RiverShape.At(r, along, k.a, k.c, out _);
                    // its middle: the top of the turned stone stands k.top over the water
                    var pos = new Vector3(p.x, p.y + k.top, p.z) - k.turn * (new Vector3(m.bounds.center.x, m.bounds.max.y, m.bounds.center.z) * s);
                    combine.Add(new CombineInstance { mesh = m, transform = Matrix4x4.TRS(pos, k.turn, Vector3.one * s) });
                    waterline.Add(p.y);
                    // a car in the river strikes the big ones
                    if (k.size > 1.5f && !k.bank)
                    {
                        var ball = new GameObject("RiverBoulder"); ball.transform.SetParent(parent, false);
                        ball.transform.position = new Vector3(p.x, p.y + k.top - k.half * 0.95f, p.z);
                        ball.AddComponent<SphereCollider>().radius = k.half * 0.9f; ball.isStatic = true;
                    }
                }
                if (combine.Count > 0)
                {
                    var rm = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                    rm.CombineMeshes(combine.ToArray(), true, true, false);
                    var v = rm.vertices; var col = new Color32[v.Length]; int q = 0;
                    for (int k = 0; k < combine.Count; k++)
                        for (int e = q + combine[k].mesh.vertexCount; q < e; q++)
                        {
                            float dry = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.06f, 0.34f, v[q].y - waterline[k] + 0.10f * Mathf.Sin(v[q].x * 5.1f + v[q].z * 3.7f)));
                            byte b = (byte)Mathf.RoundToInt(Mathf.Lerp(0.36f, 1f, dry) * 127f);
                            col[q] = new Color32(b, b, b, 255);
                        }
                    rm.colors32 = col;
                    SaveMesh(rm, "LureRiverRocks_" + built);
                    go = new GameObject("RiverRocks_" + built);
                    go.transform.SetParent(parent, false);
                    go.AddComponent<MeshFilter>().sharedMesh = rm;
                    go.AddComponent<MeshRenderer>().sharedMaterial = rockMat;
                    go.isStatic = true;
                    tris += (int)(rm.GetIndexCount(0) / 3);
                }
                built++; i0 = i1;
            }
            var keep = new GameObject("StageRiver"); keep.transform.SetParent(parent, false);
            keep.AddComponent<StageRiver>().line = r;
            float worst = 0f; var a0 = RiverShape.Along(old);
            for (int i = 0; i < n; i++) worst = Mathf.Max(worst, Mathf.Abs(r.y[i] - RiverShape.Lookup(a0, old.y, along[i])));
            float drops = 0f; for (int k = 1; k < r.lips.Length; k += 4) drops += r.lips[k];
            Log($"Stage world river IN STEPS: {built} pieces, {along[n - 1] / 1000f:0.00} km from {r.y[0] + world.baseM:0.0} m to {r.y[n - 1] + world.baseM:0.0} m; {r.lips.Length / 4} lips take {drops:0.0} m of its {r.y[0] - r.y[n - 1]:0.0} m " +
                $"(the surface at most {worst:0.00} m off the old one); {placed.Count} boulders ({(meshes.Count > 0 ? "the owned forest pack's stones, " + tris + " triangles" : "NO stone meshes: store packs missing")}); " +
                $"edges on the ground, {open} of {2 * n} on neither bank's ground; bed {(bedMat != null ? "of stones" : "NONE: store packs missing")}.");
        }

        /// <summary>The bed under a piece of the river: the trough, out past both edges and down into the bank.</summary>
        static Mesh RiverBed(RiverLine r, float[] along, int i0, int m, Func<int, float, float> depth)
        {
            int across = r.across, row = across + 5;   // two more corners on each side: over the edge, and down behind it
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            const float tile = 3.2f;
            for (int k = 0; k <= m; k++)
            {
                int i = i0 + k;
                Vector2 way = RiverShape.Way(r, i, out float left, out float right);
                for (int c = 0; c < row; c++)
                {
                    float u = -1f + 2f * (c - 2) / across, x, down;
                    if (c < 2) { x = -right - (c == 1 ? 0.9f : 1.7f); down = c == 1 ? -0.10f : 1.5f; }
                    else if (c >= row - 2) { x = left + (c == row - 2 ? 0.9f : 1.7f); down = c == row - 2 ? -0.10f : 1.5f; }
                    else { x = u < 0f ? u * right : u * left; down = depth(i, u) + (c == 2 || c == row - 3 ? 0.16f : 0f); }
                    float rag = RiverShape.Rag(r, i, x);
                    v.Add(new Vector3(r.xz[2 * i] - way.y * x + way.x * rag, r.y[i] - down, r.xz[2 * i + 1] + way.x * x + way.y * rag));
                    uv.Add(new Vector2(x / tile, (along[i] + rag - along[i0]) / tile));
                    if (k == 0 || c == 0) continue;
                    int q = v.Count - 1, p = q - row;
                    tri.Add(p - 1); tri.Add(q); tri.Add(q - 1); tri.Add(p - 1); tri.Add(p); tri.Add(q);
                }
            }
            var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0); mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            return mesh;
        }
    }
}
