using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE OCEAN BEACH AT ITS REAL SLOPE, AND THE SURF ON IT (water3-1221, 2026-12-21; the owner: "New water
    /// assets/physics not used in Charlotte or beach maps").
    ///
    /// The Bogue bakes hold every land cell 0.4 m over the sea and every sea cell 4 m under it, so that nothing z-fights:
    /// at the waterline the ground stepped down 4.4 m inside one 12 m cell. No wave can break on that, no sand can be wet
    /// by one, and a car driven at the sea fell off an edge. Here, on Emerald Isle's ocean side only:
    ///  - THE SHORE by rule from the mask's own waterline, its 12 m stairs smoothed out: the foreshore climbs 1:21 to
    ///    meet the bake's beach 20 to 48 m inland, the bed falls 1:29 to -1.4 m at 40 m and on to the bake's -4 m at 150 m;
    ///  - THE SURF STRIP: the ocean from 3 m inside the waterline to 124 m out in rows 1 to 2.5 m apart (the sea's grid is
    ///    15 m there), each vertex carrying its distance from the waterline and the way out (TEXCOORD2), so PSXSurf.cginc
    ///    can stand real waves on it; the sea's own cells under it are left out;
    ///  - the beach's sand (PSX/Lit _Shore 2) is wet by the same waves on the same clock.
    /// Only a scene build with PSX_BEACH_SHORE=1 has it (OFF until its pictures are approved); without it the bake's shore
    /// as before, no strip. The LAB row "beachshore" says which.
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        internal const string SurfObjectName = "SeaSurf";
        static bool BeachShoreWanted => System.Environment.GetEnvironmentVariable("PSX_BEACH_SHORE") == "1";
        static bool beachShoreOn;
        /// <summary>Per NEAR cell: metres inland of the ocean's still waterline (minus: out to sea), smoothed.</summary>
        static float[] beachShoreS;

        // PSXSurf.cginc's SURF_SAND and SURF_ACC / 9.81: the waves' speed and the wet band are worked out from these
        const float ShoreSlopeUp = 0.048f, ShoreSlopeDown = 0.034f;
        const float ShoreBlendA = 20f, ShoreBlendB = 48f, ShoreDeepA = 105f, ShoreDeepB = 150f;
        const float SurfInM = -3f, SurfOutM = 124f;

        static void BeachPrepareShore(bool[] ocean, int C, int R, float cell)
        {
            surfX0 = 1f; surfX1 = 0f;   // (no span yet: BeachSurfOwns works it out when the sea is laid)
            if (track.id == "EmeraldIsle") BeachShoreMark(false);
            if (track.id != "EmeraldIsle" || !BeachShoreWanted || !(track.stageWaterY > 0f)) return;
            int N = C * R, wet = 0;
            var land = new bool[N];
            for (int k = 0; k < N; k++) { land[k] = !ocean[k]; if (ocean[k]) wet++; }
            if (wet == 0) return;
            var toLand = Chamfer(land, C, R, cell);
            var s = new float[N];
            for (int k = 0; k < N; k++) s[k] = ocean[k] ? cell * 0.5f - toLand[k] : beachOceanD[k] - cell * 0.5f;
            // the mask's stairs out of it: near the water the distance is averaged over 5 x 5 cells, three times
            var t = new float[N];
            for (int pass = 0; pass < 3; pass++)
            {
                for (int r = 0; r < R; r++)
                    for (int c = 0; c < C; c++)
                    {
                        int k = r * C + c;
                        if (s[k] > 320f || s[k] < -320f) { t[k] = s[k]; continue; }
                        float sum = 0f; int n = 0;
                        for (int j = -2; j <= 2; j++)
                            for (int i = -2; i <= 2; i++)
                            {
                                int cc = c + i, rr = r + j;
                                if (cc < 0 || rr < 0 || cc >= C || rr >= R) continue;
                                sum += s[rr * C + cc]; n++;
                            }
                        t[k] = sum / n;
                    }
                var q = s; s = t; t = q;
            }
            beachShoreS = s;
            beachShoreOn = true;
            Log($"BEACH SHORE: the ocean beach at its real slope (1:{1f / ShoreSlopeUp:0} up the sand, 1:{1f / ShoreSlopeDown:0} under the water) from {wet} ocean cells, met with the bake {ShoreBlendA:0}-{ShoreBlendB:0} m inland and {ShoreDeepA:0}-{ShoreDeepB:0} m out.");
        }

        /// <summary>Metres inland of the ocean's still waterline (1e6 off the grid or with the shore off).</summary>
        static float BeachShoreAt(float x, float z) => beachShoreOn ? BeachFieldAt(beachShoreS, x, z) : 1e6f;

        /// <summary>The shore's height over the still sea, <paramref name="s"/> metres inland of it.</summary>
        static float ShoreProfile(float s)
        {
            if (s >= 0f) return s * ShoreSlopeUp;
            float o = -s;
            return o < 40f ? -o * ShoreSlopeDown : -40f * ShoreSlopeDown - (o - 40f) * 0.026f;
        }

        /// <summary>The ground at a point, <paramref name="h"/> with the ocean beach laid at its slope.</summary>
        static float BeachShoreY(float x, float z, float h)
        {
            if (!beachShoreOn) return h;
            float s = BeachFieldAt(beachShoreS, x, z);
            if (s >= ShoreBlendB || s <= -ShoreDeepB) return h;
            float k = s >= 0f ? 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ShoreBlendA, ShoreBlendB, s))
                              : 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ShoreDeepA, ShoreDeepB, -s));
            return Mathf.Lerp(h, track.stageWaterY + ShoreProfile(s), k);
        }

        /// <summary>The near ground's materials for one chunk: where it holds the ocean beach, that beach's own sand (PSX/Lit
        /// _Shore 2, wet by the surf). The sound's sand is the same height over the water and lies still: it keeps the
        /// old sand.</summary>
        static Material[] BeachChunkMats(Material[] mats, float ox, float oz, float size)
        {
            if (!beachShoreOn || mats.Length < 2) return mats;
            bool ocean = false;
            for (int j = 0; j <= 8 && !ocean; j++)
                for (int i = 0; i <= 8 && !ocean; i++)
                {
                    float s = BeachShoreAt(ox + size * i / 8f, oz + size * j / 8f);
                    ocean = s > -160f && s < BeachSandToM + 6f && BeachFieldAt(beachSoundD, ox + size * i / 8f, oz + size * j / 8f) > 60f;
                }
            if (!ocean) return mats;
            var m = MakeMat(MeshPrefix + "SandOcean", theme.sand, affine: 0f);
            m.SetFloat("_Shore", 2f);
            m.SetFloat("_ShoreY", track.stageWaterY);
            var a = (Material[])mats.Clone(); a[1] = m;
            return a;
        }

        /// <summary>The near ground's chunks laid in this scene (their numbers), and how many far squares the beach left out.</summary>
        static readonly HashSet<(int, int)> beachNearLaid = new HashSet<(int, int)>();
        static int beachFarCut;

        /// <summary>
        /// Is the far ground's 60 m square with this middle one the ocean beach must not have? The two grounds overlap by a
        /// ring from 280 m off the road, which hides the seam on a hillside; the ocean beach lies 240 to 280 m off it, and
        /// there a square runs straight from the 8 m dune to the sea's bed and hangs over the hollow beach between them: brown
        /// slabs over the sand, and with the new shore a black band across it, their shadow (pictures of 12-21 21:18). A near
        /// chunk is 4 x 4 far squares on the same lines, so a square under one is simply left out and its neighbour closes.
        /// </summary>
        static bool BeachFarOverNear(float x, float z)
        {
            if (!beachShoreOn) return false;
            float s = BeachShoreAt(x, z);
            if (s > 160f || s < -400f) return false;   // (the land behind the dune and the open sea keep their overlap)
            if (!beachNearLaid.Contains((Mathf.FloorToInt(x / NearChunk), Mathf.FloorToInt(z / NearChunk)))) return false;
            beachFarCut++;
            return true;
        }

        /// <summary>The mark the LAB row reads (Resources/beachshore.txt, not in git): this project's Emerald Isle has the surf.</summary>
        static void BeachShoreMark(bool has)
        {
            const string at = "Assets/PSXRacing/Resources/beachshore.txt";
            if (!has) { if (System.IO.File.Exists(ProjectRootPath(at))) UnityEditor.AssetDatabase.DeleteAsset(at); return; }
            System.IO.File.WriteAllText(ProjectRootPath(at), "PSX_BEACH_SHORE");
            UnityEditor.AssetDatabase.ImportAsset(at);
        }

        // ---- the strip ----
        static float surfX0, surfX1;

        /// <summary>The columns the strip runs over: every x whose waterline lies in the near ground's reach.</summary>
        static bool BeachSurfSpan()
        {
            surfX0 = 1f; surfX1 = 0f;
            if (!beachShoreOn) return false;
            var m = demNearMeta;
            for (float x = m.originX + 24f; x < m.originX + (m.cols - 3) * m.cell; x += 12f)
            {
                if (!BeachWaterline(x, out float z) || RouteDistanceCoarse(x, z) > NearCoverage - 30f) continue;
                if (surfX1 < surfX0) surfX0 = x;
                surfX1 = x;
            }
            return surfX1 > surfX0 + 60f;
        }

        /// <summary>The still waterline's z in a column: the first crossing coming in from the sea (the grid's south edge).</summary>
        static bool BeachWaterline(float x, out float z)
        {
            z = 0f;
            var m = demNearMeta;
            float prev = BeachShoreAt(x, m.originZ);
            if (prev >= 0f) return false;
            for (int r = 1; r < m.rows - 1; r++)
            {
                float zz = m.originZ + r * m.cell, s = BeachShoreAt(x, zz);
                if (s > 1e5f) return false;
                if (s >= 0f) { z = zz - m.cell * Mathf.Clamp01(s / Mathf.Max(s - prev, 1e-3f)); return true; }
                prev = s;
            }
            return false;
        }

        /// <summary>True for a square of the sea's fine grid the strip draws instead. A square across the waterline belongs to the
        /// strip whole, however far its landward corner reaches up the beach (15 m squares: 21 m at most): left to the sea it lay
        /// under the strip, and the HD sea's own run-up lifted it out of the wet sand as a blue wedge.</summary>
        static bool BeachSurfOwns(float x, float z, float size)
        {
            if (!beachShoreOn || size > SeaFineCell + 0.1f) return false;
            if (surfX1 < surfX0 && !BeachSurfSpan()) return false;
            if (x < surfX0 + 1f || x + size > surfX1 - 1f) return false;
            for (int j = 0; j < 2; j++)
                for (int i = 0; i < 2; i++)
                {
                    float off = -BeachShoreAt(x + i * size, z + j * size);
                    if (off < -45f || off > SurfOutM - 10f) return false;
                }
            return true;
        }

        static void BuildBeachSurf(float y, Material mat, Transform sea)
        {
            if (!BeachSurfSpan()) return;
            // rows: where the waves are small and near they need the most
            var rows = new List<float>();
            for (float o = SurfInM; o < SurfOutM;)
            {
                rows.Add(o);
                o += (PCContent ? 1f : 2f) * (o < 34f ? 1f : o < 66f ? 1.5f : 2.5f);
            }
            rows.Add(SurfOutM);
            float dx = PCContent ? 5f : 10f;
            int all = Mathf.Max(1, Mathf.RoundToInt((surfX1 - surfX0) / dx)), per = Mathf.RoundToInt(240f / dx);
            var root = new GameObject(SurfObjectName);
            root.transform.SetParent(sea.parent, false);
            int tris = 0, chunks = 0;
            for (int c0 = 0; c0 < all; c0 += per)
            {
                int n = Mathf.Min(per, all - c0), nr = rows.Count;
                var verts = new List<Vector3>(); var cols = new List<Color32>(); var uvs = new List<Vector2>(); var surf = new List<Vector4>();
                var idx = new List<int>();
                for (int c = 0; c <= n; c++)
                {
                    float x = surfX0 + (c0 + c) * dx;
                    if (!BeachWaterline(x, out float z0) && !BeachWaterline(x - dx, out z0) && !BeachWaterline(x + dx, out z0)) z0 = demNearMeta.originZ;
                    foreach (float o in rows)
                    {
                        float z = z0 - o;
                        float off = -BeachShoreAt(x, z);
                        if (off < -1e5f) off = o;
                        // the way out: down the distance's own slope
                        float gx = BeachShoreAt(x + 9f, z) - BeachShoreAt(x - 9f, z), gz = BeachShoreAt(x, z + 9f) - BeachShoreAt(x, z - 9f);
                        var way = new Vector2(-gx, -gz);
                        way = way.sqrMagnitude > 1e-4f && way.sqrMagnitude < 1e8f ? way.normalized : new Vector2(0f, -1f);
                        way.y = Mathf.Min(way.y, 0.99f);   // (1 there is what a mesh without this channel reads: PSXSurf.cginc, SurfStrip)
                        float d = off < ShoreDeepA ? -ShoreProfile(-off) : SeaDepthAt(x, z, y);
                        verts.Add(new Vector3(x, y, z));
                        cols.Add(new Color32((byte)Mathf.RoundToInt(Mathf.Clamp01(0.5f + d / (2f * SeaDepthRangeM)) * 255f), 255, 0, 255));
                        uvs.Add(new Vector2(x / theme.waterTile, z / theme.waterTile));
                        surf.Add(new Vector4(off, 1f, way.x, way.y));   // (small numbers: a player build squeezes this channel to half precision)
                    }
                }
                for (int c = 0; c < n; c++)
                    for (int r = 0; r < nr - 1; r++)
                    {
                        int a = c * nr + r, b = a + 1, e = a + nr, f = e + 1;   // a near the sand, b further out; e, f the next column (+x)
                        idx.Add(b); idx.Add(a); idx.Add(e);
                        idx.Add(b); idx.Add(e); idx.Add(f);
                    }
                var norms = new Vector3[verts.Count];
                for (int k = 0; k < norms.Length; k++) norms[k] = Vector3.up;
                var mesh = new Mesh { indexFormat = verts.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
                mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetColors(cols); mesh.SetUVs(0, uvs); mesh.SetUVs(1, seaLee.All(verts)); mesh.SetUVs(2, surf);   // (1: what the shore does to its waves, as the plate has it)
                mesh.SetTriangles(idx, 0);
                mesh.RecalculateBounds();
                var b0 = mesh.bounds; b0.Expand(new Vector3(6f, 5f, 6f)); mesh.bounds = b0;   // the waves stand over the plane
                SaveMesh(mesh, "StageSeaSurf_" + chunks);
                var go = new GameObject(SurfObjectName + "_" + chunks);
                go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                go.isStatic = true;
                tris += idx.Count / 3; chunks++;
            }
            BeachShoreMark(true);
            Log($"BEACH SURF: {surfX1 - surfX0:0} m of ocean front in {chunks} strips, {rows.Count} rows from {SurfInM:0} to {SurfOutM:0} m off the waterline, {tris} triangles.");
        }
    }
}
