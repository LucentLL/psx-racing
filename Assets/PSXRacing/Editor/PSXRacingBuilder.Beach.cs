using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE BOGUE BANKS DUNES (beach-dunes, 2026-12-03). The owner raced Emerald Isle on 12-01 and saw "a flat plain
    /// of one yellow-green grass from the road to the sea": the three Bogue venues wore one PSX grass sheet
    /// (grass_pt_3, x1.8) on every land cell, a pale scalloped strip of sand at the water, and a shoulder ribbon in
    /// the same grass UNTINTED - the hard dark band along the shoulder (x1.8 darker than the ground beside it).
    ///
    /// PSX_BEACH_DUNES (default ON when the Coast &amp; Dunes kit is staged; "0" = the old island exactly; a scene
    /// build): on EmeraldIsle, LangstonBridge and AtlanticBeachBridge only
    ///  - THE GROUND: the pack's sand sets - the island's floor T_ground_sand_06 (sand with sparse dune plants, a
    ///    12 m tile) with the mossy T_ground_sand_07 in world-space patches (PSX_GROUNDBLEND), the beach
    ///    T_ground_sand_14 (10 m) with the rippled T_ground_sand_03 in patches, the old swash (PSX/Lit _Shore)
    ///    darkening the wet band; the shoulder ribbon, the far ring and the horizon wear the same floor and tint as
    ///    the near ground (no band). No pack normal map (the old ground had none; PSX_HD halved the near ground's
    ///    light against the far's). Tints measured against the old ground at noon, overcast and dusk
    ///    (tools/beach-shots.ps1 + the scratch measure; numbers in HANDOFF BEACH 12-03).
    ///  - THE BEACH BAND, by rule from the ocean's waterline (the bake's mask is 12 m cells and draws the beach as
    ///    scallops): sand to the dune crest, scrub floor behind it; the sound side keeps the mask's marsh, and its
    ///    sand only within 36 m of the water.
    ///  - THE DUNE RIDGE (Emerald Isle: the ocean is the water at the grid's south edge; the bridge venues have no
    ///    ocean in their grids): the 12 m DEM is too coarse to hold a foredune, so the ridge is a rule - toe 30 m
    ///    from the waterline, crest at 52 m, back toe at 88 m, crest 2.4-4.6 m over the bake (two long sines along
    ///    the shore), none within 32-56 m of the road and none within 60 m of the sound.
    ///  - THE PLANTS (PSX_BEACH_PLANTS=1 only - OFF by default, they fail the light match at dusk and far; PC content
    ///    only; a MeshForest of its own, PSXRacingBuilder.BeachPlants.cs): dune grass and sea holly on the dune, beach rose and
    ///    sea buckthorn as the scrub behind it and in thickets inland, the lighter beach pines in clumps inland,
    ///    the wrack line (seaweed, shells, driftwood) at the high-water line. Nothing in the road's clear zone, on a
    ///    deck, or in a house's lot; every plant stands on the built ground (a ray onto the near ground's collider).
    /// The LAB row "beachdunes" says what the build has.
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        internal const string CoastDir = "Assets/StoreAssets/Coast";
        // the base is the even sand_06 (sparse dune plants); the mossy sand_07 only in patches: on its own its motif
        // repeats as a lattice (8x8 reduced, and from above at 7 and 12 m a tile; tile check 12-03)
        const string BeachScrubTex = CoastDir + "/Ground/T_ground_sand_06_BC.png";
        const string BeachScrubBlend = CoastDir + "/Ground/T_ground_sand_07_BC.png";
        const string BeachSandTex = CoastDir + "/Ground/T_ground_sand_14_BC.png";
        const string BeachSandBlend = CoastDir + "/Ground/T_ground_sand_03_BC.png";

        /// <summary>What the last beach build did (the LAB row and the shots read the scene, not this).</summary>
        internal static string BeachBuilt = "";
        static bool beachOn;
        /// <summary>Per NEAR cell: metres to the ocean's water, to the sound's water (or marsh), to the route; the
        /// dune lift (m).</summary>
        static float[] beachOceanD, beachSoundD, beachRoadD, beachLift;

        static bool BeachVenue => track != null && BeachVenueId(track.id);
        internal static bool BeachVenueId(string id) => id == "EmeraldIsle" || id == "LangstonBridge" || id == "AtlanticBeachBridge";
        /// <summary>The sand a beach built with the pack wears, by asset name (the self-test).</summary>
        internal static string BeachSandName => System.IO.Path.GetFileNameWithoutExtension(BeachSandTex);
        static bool BeachDunesWanted => System.Environment.GetEnvironmentVariable("PSX_BEACH_DUNES") != "0";

        // The band, metres from the ocean's waterline.
        const float DuneToeM = 30f, DuneCrestM = 52f, DuneBackM = 88f, BeachSandToM = 56f;
        const float DuneMinH = 2.4f, DuneMaxH = 4.6f;
        /// <summary>No lift within this of the centreline; full lift past the second.</summary>
        const float DuneRoadFadeA = 32f, DuneRoadFadeB = 56f;
        /// <summary>The ground's tile (m a repeat) and the blend layer's.</summary>
        const float BeachGroundTile = 12f, BeachSandTile = 10f;   // (7 m drew sand_07's motif as a lattice from above: the plan, 12-03)

        /// <summary>The material tints that match the old ground's light (measured: tools/beach-shots.ps1, the light
        /// round). env PSX_BEACH_GROUNDTINT / PSX_BEACH_SANDTINT = r,g,b for a trial.</summary>
        static Color BeachGroundTint => EnvColor("PSX_BEACH_GROUNDTINT", new Color(0.885f, 0.885f, 0.857f));
        static Color BeachSandTint => EnvColor("PSX_BEACH_SANDTINT", new Color(1.165f, 1.155f, 1.12f));

        static readonly Dictionary<Theme, (string ground, string sand, Color? tint, float gt, float st)> beachThemeOrig =
            new Dictionary<Theme, (string, string, Color?, float, float)>();

        /// <summary>From StageLoadDem, after the mask: decide, retheme, and work the band out.</summary>
        static void BeachPrepare()
        {
            beachOn = false;
            beachOceanD = beachSoundD = beachRoadD = beachLift = null;
            beachShoreOn = false; beachShoreS = null;
            if (!BeachVenue || surfNear == null) return;
            bool staged = AssetDatabase.LoadAssetAtPath<Texture2D>(BeachScrubTex) != null
                       && AssetDatabase.LoadAssetAtPath<Texture2D>(BeachSandTex) != null;
            bool want = BeachDunesWanted && staged;
            // the theme as it was, kept once; put back whenever this build is the old island
            if (!beachThemeOrig.ContainsKey(theme))
                beachThemeOrig[theme] = (theme.ground, theme.sand, theme.coastGroundTint, theme.groundTile, theme.sandTile);
            var o = beachThemeOrig[theme];
            theme.ground = o.ground; theme.sand = o.sand; theme.coastGroundTint = o.tint; theme.groundTile = o.gt; theme.sandTile = o.st;
            if (!want)
            {
                BeachBuilt = BeachDunesWanted ? "OLD (Coast & Dunes not staged)" : "OLD (PSX_BEACH_DUNES=0)";
                Log("BEACH DUNES: off - " + BeachBuilt + "; the island as before.");
                return;
            }
            beachOn = true;
            theme.ground = BeachScrubTex;
            theme.sand = BeachSandTex;
            theme.coastGroundTint = BeachGroundTint;
            theme.groundTile = BeachGroundTile;
            theme.sandTile = BeachSandTile;

            var m = demNearMeta;
            int C = m.cols, R = m.rows, N = C * R;
            float cell = m.cell;
            // THE OCEAN: Emerald Isle's grid has the Atlantic along its south edge (row 0); the bridge venues' grids
            // are Bogue Sound and the island's sound side - no ocean in them.
            var ocean = new bool[N];
            if (track.id == "EmeraldIsle")
            {
                var q = new Queue<int>();
                for (int c = 0; c < C; c++) if (surfNear[c] == (byte)Surf.Water) { ocean[c] = true; q.Enqueue(c); }
                while (q.Count > 0)
                {
                    int k = q.Dequeue(); int r = k / C, c = k % C;
                    void Try(int rr, int cc)
                    {
                        if (rr < 0 || cc < 0 || rr >= R || cc >= C) return;
                        int kk = rr * C + cc;
                        if (ocean[kk] || surfNear[kk] != (byte)Surf.Water) return;
                        ocean[kk] = true; q.Enqueue(kk);
                    }
                    Try(r - 1, c); Try(r + 1, c); Try(r, c - 1); Try(r, c + 1);
                }
            }
            var sound = new bool[N];
            for (int k = 0; k < N; k++)
                sound[k] = !ocean[k] && (surfNear[k] == (byte)Surf.Water || surfNear[k] == (byte)Surf.Marsh);
            beachOceanD = Chamfer(ocean, C, R, cell);
            beachSoundD = Chamfer(sound, C, R, cell);
            beachRoadD = new float[N];
            beachLift = new float[N];
            int duneCells = 0; float maxLift = 0f;
            for (int r = 0; r < R; r++)
                for (int c = 0; c < C; c++)
                {
                    int k = r * C + c;
                    float x = m.originX + c * cell, z = m.originZ + r * cell;
                    beachRoadD[k] = StageCorridor(x, z, 240f, out RoadFoot f) ? f.d : 1e6f;
                    var s = (Surf)surfNear[k];
                    if (s == Surf.Water || s == Surf.Marsh) continue;
                    float d = beachOceanD[k];
                    if (d < DuneToeM || d > DuneBackM) continue;
                    float prof = d < DuneCrestM ? Mathf.SmoothStep(0f, 1f, (d - DuneToeM) / (DuneCrestM - DuneToeM))
                                                : Mathf.SmoothStep(1f, 0f, (d - DuneCrestM) / (DuneBackM - DuneCrestM));
                    // along the shore: two long sines (blowouts and higher knobs), x is the shore's direction here
                    float n = 0.5f + 0.5f * (0.62f * Mathf.Sin(x * 0.0117f + 1.7f) + 0.38f * Mathf.Sin(x * 0.0413f + z * 0.006f + 0.3f));
                    float h = Mathf.Lerp(DuneMinH, DuneMaxH, Mathf.Clamp01(n));
                    float fr = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(DuneRoadFadeA, DuneRoadFadeB, beachRoadD[k]));
                    float fs = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(60f, 96f, beachSoundD[k]));
                    float lift = h * prof * fr * fs;
                    beachLift[k] = lift;
                    if (lift > 0.5f) duneCells++;
                    maxLift = Mathf.Max(maxLift, lift);
                }
            BeachPrepareShore(ocean, C, R, cell);
            // How wide the land is beside the road: along the route, the ocean's and the sound's water each side.
            var widths = new List<string>();
            int nst = stageWp.Count;
            float oMin = 1e9f, oMax = 0f, sMin = 1e9f, sMax = 0f; int seen = 0;
            for (int i = 0; i < nst; i += Mathf.Max(1, nst / 12))
            {
                var p = stageWp[i];
                float od = BeachFieldAt(beachOceanD, p.x, p.z), sd = BeachFieldAt(beachSoundD, p.x, p.z);
                if (od > 1e5f && sd > 1e5f) continue;
                seen++;
                if (od < 1e5f) { oMin = Mathf.Min(oMin, od); oMax = Mathf.Max(oMax, od); }
                if (sd < 1e5f) { sMin = Mathf.Min(sMin, sd); sMax = Mathf.Max(sMax, sd); }
                widths.Add($"st {i}: ocean {(od < 1e5f ? od.ToString("0") : "-")} m, sound {(sd < 1e5f ? sd.ToString("0") : "-")} m");
            }
            BeachBuilt = track.id == "EmeraldIsle" ? "NEW: DUNES + COAST GROUND" : "NEW: COAST GROUND (NO OCEAN)";
            Log($"BEACH DUNES ({track.id}): the pack's sand floors (scrub {System.IO.Path.GetFileName(BeachScrubTex)} x{BeachGroundTint}, beach {System.IO.Path.GetFileName(BeachSandTex)} x{BeachSandTint}); " +
                $"dune ridge on {duneCells} near cells (crest up to {maxLift:0.0} m over the bake, toe {DuneToeM:0} / crest {DuneCrestM:0} / back {DuneBackM:0} m from the ocean's waterline); " +
                $"from the road: ocean {(oMin < 1e8f ? oMin.ToString("0") + "-" + oMax.ToString("0") + " m" : "none in the grid")}, sound {(sMin < 1e8f ? sMin.ToString("0") + "-" + sMax.ToString("0") + " m" : "none")}.");
            Log("BEACH DUNES widths: " + string.Join("; ", widths));
        }

        /// <summary>Two-pass chamfer distance (m) from the seed cells; 1e6 where there are none.</summary>
        static float[] Chamfer(bool[] seed, int C, int R, float cell)
        {
            var d = new float[C * R];
            for (int k = 0; k < d.Length; k++) d[k] = seed[k] ? 0f : 1e6f;
            float a = cell, b = cell * 1.41421f;
            for (int r = 0; r < R; r++)
                for (int c = 0; c < C; c++)
                {
                    int k = r * C + c; float v = d[k];
                    if (c > 0) v = Mathf.Min(v, d[k - 1] + a);
                    if (r > 0)
                    {
                        v = Mathf.Min(v, d[k - C] + a);
                        if (c > 0) v = Mathf.Min(v, d[k - C - 1] + b);
                        if (c < C - 1) v = Mathf.Min(v, d[k - C + 1] + b);
                    }
                    d[k] = v;
                }
            for (int r = R - 1; r >= 0; r--)
                for (int c = C - 1; c >= 0; c--)
                {
                    int k = r * C + c; float v = d[k];
                    if (c < C - 1) v = Mathf.Min(v, d[k + 1] + a);
                    if (r < R - 1)
                    {
                        v = Mathf.Min(v, d[k + C] + a);
                        if (c < C - 1) v = Mathf.Min(v, d[k + C + 1] + b);
                        if (c > 0) v = Mathf.Min(v, d[k + C - 1] + b);
                    }
                    d[k] = v;
                }
            return d;
        }

        /// <summary>A per-cell field, bilinear, at a world point; 1e6 off the grid.</summary>
        static float BeachFieldAt(float[] f, float x, float z)
        {
            var m = demNearMeta;
            float fx = (x - m.originX) / m.cell, fz = (z - m.originZ) / m.cell;
            if (fx < 0f || fz < 0f || fx > m.cols - 1 || fz > m.rows - 1) return 1e6f;
            int c0 = Mathf.Min(Mathf.FloorToInt(fx), m.cols - 2), r0 = Mathf.Min(Mathf.FloorToInt(fz), m.rows - 2);
            float tx = fx - c0, tz = fz - r0;
            int k = r0 * m.cols + c0;
            return Mathf.Lerp(Mathf.Lerp(f[k], f[k + 1], tx), Mathf.Lerp(f[k + m.cols], f[k + m.cols + 1], tx), tz);
        }

        /// <summary>The dune's lift at a world point (0 off the beach venues, with the switch off, off the grid).</summary>
        static float BeachDuneLift(float x, float z)
        {
            if (!beachOn || beachLift == null) return 0f;
            float v = BeachFieldAt(beachLift, x, z);
            return v > 1e5f ? 0f : v;
        }

        /// <summary>The beach band's surface at a world point, or false where the mask's own answer stands.</summary>
        static bool BeachSurfAt(float x, float z, out Surf s)
        {
            s = Surf.Land;
            if (!beachOn || beachOceanD == null) return false;
            var m = demNearMeta;
            int c = Mathf.RoundToInt((x - m.originX) / m.cell), r = Mathf.RoundToInt((z - m.originZ) / m.cell);
            if (c < 0 || r < 0 || c >= m.cols || r >= m.rows) return false;
            int k = r * m.cols + c;
            var raw = (Surf)surfNear[k];
            if (beachShoreOn && beachShoreS[k] > -160f && beachShoreS[k] <= BeachSandToM && beachSoundD[k] > 60f) { s = Surf.Sand; return true; }
            if (raw == Surf.Water || raw == Surf.Marsh) { s = raw; return true; }
            if (beachOceanD[k] <= BeachSandToM) { s = Surf.Sand; return true; }
            s = raw == Surf.Sand && beachSoundD[k] <= 36f ? Surf.Sand : Surf.Land;
            return true;
        }

        /// <summary>After the ground: the second layer in patches (no visible repeat), the pack normals, the shoulder
        /// ribbon and the far ring in the near ground's tint.</summary>
        static void BeachDressGroundMats()
        {
            if (!beachOn)
            {
                // THE OLD ISLAND EXACTLY: MakeMat reloads the venue's material assets and resets their texture and
                // tint but not the blend layer or the tile scale, so a build with the switch off after one with it on
                // kept the pack's patches over the old grass (found 12-03: every OLD frame after the first had them)
                if (!BeachVenue) return;
                foreach (var key in new[] { "Ground", "RoadEdge", "GroundFar", "Sand" })
                {
                    var om = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/" + MeshPrefix + key + ".mat");
                    if (om == null) continue;
                    om.DisableKeyword("PSX_GROUNDBLEND");
                    om.mainTextureScale = Vector2.one;
                    EditorUtility.SetDirty(om);
                }
                return;
            }
            var gt = BeachGroundTint;
            foreach (var key in new[] { "Ground", "RoadEdge", "GroundFar" })
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/" + MeshPrefix + key + ".mat");
                if (mat == null) continue;
                mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(BeachScrubTex);
                // the far ring (past 340 m from the route) in the near ground's own tint: lifting it (x1.10, x1.18, x1.30)
                // moved nothing on the road views (their far layer is the near band along the road) and put the
                // dune view's ground at 1.3-1.7 of the old (12-03); no seam at 340 m
                mat.color = gt;
                // the far ring's UVs are a 300 m tile (GridChunkMesh): the same 7 m texel as the near ground
                float sc = key == "GroundFar" ? 300f / BeachGroundTile : 1f;
                mat.mainTextureScale = new Vector2(sc, sc);
                BeachBlend(mat, BeachScrubBlend, 1f / 9.1f, 17f, 0.36f);   // (21 m patches at 0.45 put one view's near ground at 1.06, another's at 1.49 of the old: measured 12-03)
                // no pack normal map (PSX_HD): the old ground had none, and its per-pixel sun put the near ground at half the far's ratio to the old (measured)
                SetHDNormal(mat, null);
                EditorUtility.SetDirty(mat);
            }
            foreach (var sandKey in new[] { "Sand", "SandOcean" })
            {
                var sand = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/" + MeshPrefix + sandKey + ".mat");
                if (sand == null) continue;
                sand.color = BeachSandTint;
                BeachBlend(sand, BeachSandBlend, 1f / 7.3f, 23f, 0.34f);
                SetHDNormal(sand, null);
                EditorUtility.SetDirty(sand);
            }
            Log("BEACH DUNES: ground blend layers on (scrub sand_06 12 m + sand_07 at 9.1 m in 17 m patches, beach 10 m + sand_03 ripples in 23 m patches), the shoulder ribbon and far ring in the ground's tint.");
        }

        static void BeachBlend(Material m, string tex, float perMetre, float patchM, float cover)
        {
            var bt = AssetDatabase.LoadAssetAtPath<Texture2D>(tex);
            if (bt == null) { m.DisableKeyword("PSX_GROUNDBLEND"); return; }
            m.SetTexture("_BlendTex", bt);
            m.SetVector("_BlendParams", new Vector4(perMetre, patchM, cover, 0f));
            if (m.HasProperty("_BlendTint")) m.SetColor("_BlendTint", Color.white);
            m.EnableKeyword("PSX_GROUNDBLEND");
        }
    }
}
