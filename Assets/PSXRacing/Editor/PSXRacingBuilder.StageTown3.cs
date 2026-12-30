using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE TOWN, ROUND 3 (bldgmtn, 2026-12-21; owner: "Many buildings still need an overhaul ... all in Lake Lure/Bat
    /// Cave. They look like N64 buildings."). PSX_STAGETOWN3 (1 = NEW, 0 = OLD; unset = <see cref="Town3Default"/>),
    /// LAB row stagetown3 (a scene build). It builds on TOWN 2 (the facades, PSX_STAGETOWN2) and changes the FORMS:
    ///
    ///   * ROWS SPLIT INTO SHOPS: the map draws a row of village or downtown shops as one long footprint, and the
    ///     game built it as one long box under one roof (the 40-60 m slabs at 7,400-7,900 m). A shop row (a plain
    ///     rectangle, 15 m or more along its street) is split into bays of 6-11 m, each its own building: its own
    ///     storeys, wall, colour, trim, roof and sign. A bay deeper than it is wide turns its gable to the street,
    ///     as the village's shops do; one in two of those carries a square false front. The walls between bays are
    ///     plain (no windows), and no eave or gutter runs into the next bay.
    ///   * ROOFS WITH EDGES: a fascia board along every eave and up every rake, a gutter under each eave, a ridge
    ///     cap, a window or vent in the gable; hipped roofs get fascia and gutters round their whole edge; flat
    ///     roofs a parapet coping and a cornice; chimneys a cap.
    ///   * PORCHES: a railing with balusters and a top and bottom rail where the floor stands above the ground (a
    ///     gap for the steps), timber steps down to the ground, a fascia on the porch roof. Lake cabins and gorge
    ///     houses up to 160 m from the road take a porch two times in three (was one in three, none past 70 m).
    ///   * LONG WALLS: a pilaster board every third window bay on a wall over 12 m that is not a shop front.
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        /// <summary>The switch's default when PSX_STAGETOWN3 is unset (decided by the round's pictures).</summary>
        internal const bool Town3Default = true;
        internal static bool Town3On
        {
            get
            {
                if (!Town2On) return false;
                if (town3Force >= 0) return town3Force == 1;
                string e = Environment.GetEnvironmentVariable("PSX_STAGETOWN3");
                if (e == "1") return true;
                if (e == "0") return false;
                return Town3Default;
            }
        }
        /// <summary>(proof only) PSX_STAGETOWN3=both: the round-2 town (TownOLD) and this one (TownNEW) in one scene.</summary>
        internal static bool Town3Both => Environment.GetEnvironmentVariable("PSX_STAGETOWN3") == "both";
        static int town3Force = -1;

        /// <summary>A bay cut from a shop row: the row's frame and the cut lines either side of it.</summary>
        class Town3Bay
        {
            public Vector3 cen, splitAx;
            public float u0, u1;
            public bool cutLo, cutHi;
            public int index, count;
            /// <summary>Every bay's storeys in the row (the loop's own rule), so a wall standing over a lower neighbour
            /// takes windows on the storeys that show.</summary>
            public int[] rowFloors;
        }

        static int t3Split, t3Bays, t3FalseFronts, t3GableWins, t3Rails, t3Steps, t3Pilasters, t3Party, t3PartyWin, t3Awnings,
                   t3Piers, t3Dormers, t3StoneChim, t3Wings, t3PackWalls;

        // ------------------------------------------------------------ the owner's Country House pack (round 2)
        const string T3PackSrc = "Assets/StoreAssets/CountryHouse/OldHouseMapWood01.png";
        const string T3GenDir = "Assets/StoreAssets/Gen/LureTown3";
        const string T3Plank = T3GenDir + "/t3_weathered_plank_v2.png", T3Skirt = T3GenDir + "/t3_skirt_boards_v2.png";
        /// <summary>World size of one repeat: the plank panel 2.86 x 3.0 m (15 boards of 0.2 m), the skirt strip 4.1 x 0.8 m.</summary>
        const float T3PlankU = 2.86f, T3PlankV = 3.0f, T3SkirtU = 4.1f, T3SkirtV = 0.8f;
        static int t3PackState = -1;   // -1 not tried, 0 none, 1 made

        /// <summary>The weathered plank wall and the porch skirting cut from the owner's Country House FREE wood atlas
        /// (staged by tools/store-assets.ps1, never committed) into Assets/StoreAssets/Gen/LureTown3 at 512 px (Classic:
        /// 179 px/m on the plank, 125 px/m on the skirt). The plank panel is cut inside its posts with 100 px of the
        /// planks past its right edge cross-faded over its left (the wrap continues the boards); V runs from a board's
        /// top edge to the 15th board's bottom edge (the wrap is a board joint). False (the drawn set stays) when the
        /// pack is not staged.</summary>
        static bool Town3Pack()
        {
            if (t3PackState >= 0) return t3PackState == 1;
            t3PackState = 0;
            if (File.Exists(T3Plank) && File.Exists(T3Skirt)) { t3PackState = 1; return true; }
            if (!File.Exists(T3PackSrc)) { Log("TOWN 3: the Country House pack is not staged (tools/store-assets.ps1) - the drawn walls stay"); return false; }
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            if (!t.LoadImage(File.ReadAllBytes(T3PackSrc))) { UnityEngine.Object.DestroyImmediate(t); return false; }
            int sw = t.width, sh = t.height; var src = t.GetPixels32(); UnityEngine.Object.DestroyImmediate(t);
            float S = sw / 4096f;
            Directory.CreateDirectory(T3GenDir);
            // (v2) no cross-fade on the plank: the faded 100 px showed as a ghosted vertical band every repeat (3x3 / half-offset check);
            // the plain cut wraps on a butt joint across the boards, as a plank wall's end joints do
            Town3Cut(src, sw, sh, 200 * S, 1900 * S, 1560 * S, 3343 * S, 0f, 512, 512, 1.30f, 0.90f, T3Plank);
            Town3Cut(src, sw, sh, 0, 4000 * S, 965 * S, 1395 * S, 96 * S, 512, 128, 1.10f, 0.95f, T3Skirt);
            AssetDatabase.Refresh();
            HmImport(T3Plank, 512); HmImport(T3Skirt, 512);
            Log("TOWN 3: weathered plank and skirting cut from the owner's Country House pack");
            t3PackState = 1;
            return true;
        }

        /// <summary>Source columns x0..x1, rows y0..y1 (pixels from the image's top) as w x h, a box filter; the first
        /// <paramref name="blend"/> source pixels cross-faded from the columns past x1 so the cut wraps in U.</summary>
        static void Town3Cut(Color32[] src, int sw, int sh, float x0, float x1, float y0, float y1, float blend, int w, int h, float lift, float sat, string path)
        {
            var px = new Color32[w * h];
            float sx = (x1 - x0) / w, sy = (y1 - y0) / h;
            int sub = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(sx, sy)), 1, 6);
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                {
                    float r = 0, g = 0, b = 0;
                    for (int v = 0; v < sub; v++)
                        for (int u = 0; u < sub; u++)
                        {
                            float xc = (i + (u + 0.5f) / sub) * sx;
                            float yTop = y0 + (h - 1 - j + (v + 0.5f) / sub) * sy;
                            float yRow = sh - 1 - yTop;
                            HmFetch(src, sw, sh, x0 + xc, yRow, true, out float r1, out float g1, out float b1);
                            if (xc < blend)
                            {
                                HmFetch(src, sw, sh, x1 + xc, yRow, true, out float r2, out float g2, out float b2);
                                float k = xc / blend;
                                r1 = r2 + (r1 - r2) * k; g1 = g2 + (g1 - g2) * k; b1 = b2 + (b1 - b2) * k;
                            }
                            r += r1; g += g1; b += b1;
                        }
                    float n = sub * sub * 255f;
                    r /= n; g /= n; b /= n;
                    float l = 0.3f * r + 0.59f * g + 0.11f * b;
                    r = Mathf.Clamp01((l + (r - l) * sat) * lift); g = Mathf.Clamp01((l + (g - l) * sat) * lift); b = Mathf.Clamp01((l + (b - l) * sat) * lift);
                    px[j * w + i] = new Color32((byte)(r * 255f), (byte)(g * 255f), (byte)(b * 255f), 255);
                }
            var o = new Texture2D(w, h, TextureFormat.RGB24, false);
            o.SetPixels32(px);
            File.WriteAllBytes(path, o.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(o);
        }

        /// <summary>TOWN 3's walls: a village, inlet or Bat Cave shop wearing TOWN 2's grey or brown boards wears the
        /// pack's weathered horizontal plank instead (grey or brown-stained), one in two of the others too.</summary>
        static string Town3WallPick(string wall, string zone, int h, bool shop)
        {
            if (!Town3Pack()) return wall;
            bool woodZone = zone == "village" || zone == "inlet" || zone == "batcave" || zone == "gorge";
            if (!woodZone) return wall;
            if (wall == "w_board_grey") { t3PackWalls++; return "t3plank_grey"; }
            if ((wall == "w_board_brown" || wall == "w_logs" || wall == "w_shake") && (h / 71) % 2 == 0) { t3PackWalls++; return (h / 73) % 2 == 0 ? "t3plank_brown" : "t3plank_grey"; }
            return wall;
        }

        /// <summary>TOWN 3's materials (TownMat2 hands these keys here).</summary>
        static Material Town3Mat(string key)
        {
            if (key.StartsWith("mk") && key.IndexOf(':') > 0 && mkMats != null) return MkMaterial(key);   // the owner's kit (PSXRacingBuilder.MtnKit)
            string P = MeshPrefix + "Town3_";
            switch (key)
            {
                case "t3plank_grey":
                case "t3plank_brown":
                {
                    var m = MakeMat(P + (key == "t3plank_grey" ? "PlankGrey" : "PlankBrown"), T3Plank,
                                    tint: key == "t3plank_grey" ? new Color(1.0f, 1.0f, 1.0f) : new Color(1.12f, 0.98f, 0.82f));
                    m.mainTextureScale = new Vector2(4f / T3PlankU, 4f / T3PlankV);   // wall UVs run in 4 m tiles
                    EditorUtility.SetDirty(m);
                    return m;
                }
                case "t3skirt":
                {
                    if (!Town3Pack()) return TownMat2("darkwood");
                    var m = MakeMat(P + "Skirt", T3Skirt);
                    m.mainTextureScale = new Vector2(1f / T3SkirtU, 1f / T3SkirtV);   // skirt UVs in metres
                    EditorUtility.SetDirty(m);
                    return m;
                }
            }
            return null;
        }

        /// <summary>Every building as the loop builds it: (its map index, the footprint, the bay it is or null).
        /// With TOWN 3 off: the map's buildings one for one.</summary>
        static List<(int, WorldBuilding, Town3Bay)> Town3Expand(WorldBuilding[] bs, bool on)
        {
            var o = new List<(int, WorldBuilding, Town3Bay)>();
            t3Split = 0; t3Bays = 0; t3FalseFronts = 0; t3GableWins = 0; t3Rails = 0; t3Steps = 0; t3Pilasters = 0; t3Party = 0;
            t3PartyWin = 0; t3Awnings = 0; t3Piers = 0; t3Dormers = 0; t3StoneChim = 0; t3Wings = 0; t3PackWalls = 0;
            for (int i = 0; i < bs.Length; i++)
            {
                var b = on ? T3CutBack(i, bs[i]) : bs[i];
                if (!on || !Town3Splits(i, b, o)) o.Add((i, b, null));
            }
            return o;
        }

        static int t3Short;
        /// <summary>
        /// (12-23) A shop on a lot that climbs behind it stands at its street side, cut into the hill. A deep one (32 m, 7806 m right) ran on into the
        /// slope until the grass lay on its roof: such a building ends where the ground behind comes within 1.6 m of its eave (9 m deep at the least).
        /// </summary>
        static WorldBuilding T3CutBack(int i, WorldBuilding b)
        {
            if (b.xz == null || b.xz.Length < 8 || b.area < 60f || b.area > 4000f || (b.role ?? "").Length > 0 || b.fx * b.fx + b.fz * b.fz <= 0.25f) return b;
            string kind = b.kind ?? "yes", zone = b.zone ?? "lake";
            if (!(zone == "village" || zone == "downtown" || zone == "inlet" || (zone == "batcave" && b.dist < 40f)) || kind == "house" || kind == "shed" || kind == "garage" || kind == "garages" || kind == "roof") return b;
            var ring = WorldPts(b.xz); Vector3 cen = Vector3.zero; foreach (var p in ring) cen += p; cen /= ring.Length;
            float sxx = 0, szz = 0, sxz = 0; foreach (var p in ring) { float dx = p.x - cen.x, dz = p.z - cen.z; sxx += dx * dx; szz += dz * dz; sxz += dx * dz; }
            float ang = 0.5f * Mathf.Atan2(2f * sxz, sxx - szz); Vector3 ax = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang)), az = new Vector3(-ax.z, 0, ax.x), toRoad = new Vector3(b.fx, 0, b.fz).normalized;
            // o: the way out of its front; s: along the front
            Vector3 o = Mathf.Abs(Vector3.Dot(toRoad, ax)) > Mathf.Abs(Vector3.Dot(toRoad, az)) ? ax : az; if (Vector3.Dot(o, toRoad) < 0f) o = -o; Vector3 s = new Vector3(o.z, 0, -o.x);
            float s0 = float.MaxValue, s1 = float.MinValue, d0 = float.MaxValue, d1 = float.MinValue, gMax = b.g1;
            foreach (var p in ring) { float u = Vector3.Dot(p - cen, s), w = Vector3.Dot(p - cen, o); s0 = Mathf.Min(s0, u); s1 = Mathf.Max(s1, u); d0 = Mathf.Min(d0, w); d1 = Mathf.Max(d1, w); gMax = Mathf.Max(gMax, WorldGroundY(p.x, p.z)); }
            if (d1 - d0 < 11f || b.area / Mathf.Max(1f, (s1 - s0) * (d1 - d0)) < 0.85f) return b;
            float gl = float.MaxValue, gh = float.MinValue;
            for (int q = 0; q <= 8; q++) { Vector3 p = cen + s * Mathf.Lerp(s0, s1, q / 8f) + o * (d1 + 1.5f); float g = WorldGroundY(p.x, p.z); gl = Mathf.Min(gl, g); gh = Mathf.Max(gh, g); }
            if (gMax + 0.2f - gl <= 2f) return b;
            float eave = gh + 0.25f + 2f * 3.4f, deep = d1 - d0;
            for (float t = 9f; t < d1 - d0; t += 0.5f)
            {
                float g = float.MinValue; for (int q = 0; q <= 8; q++) { Vector3 p = cen + s * Mathf.Lerp(s0 - 0.5f, s1 + 0.5f, q / 8f) + o * (d1 - t); g = Mathf.Max(g, Mathf.Max(WorldGroundY(p.x, p.z), DrapeY(p.x, p.z))); }
                if (g > eave - 1.6f) { deep = t; break; }
            }
            if (deep > d1 - d0 - 1f) return b;
            var c = new[] { cen + s * s0 + o * d1, cen + s * s1 + o * d1, cen + s * s1 + o * (d1 - deep), cen + s * s0 + o * (d1 - deep) };
            float g0 = float.MaxValue, g1 = float.MinValue; foreach (var p in c) { float g = WorldGroundY(p.x, p.z); g0 = Mathf.Min(g0, g); g1 = Mathf.Max(g1, g); }
            t3Short++; t3wDebug.Append($"\n[short {i} {b.st:0} {(b.side > 0 ? "L" : "R")}: {deep:0.0} m deep of {d1 - d0:0.0}, eave {eave:0.0}]");
            return new WorldBuilding { xz = new[] { c[0].x, c[0].z, c[1].x, c[1].z, c[2].x, c[2].z, c[3].x, c[3].z }, kind = b.kind, levels = b.levels, roof = b.roof, height = b.height, st = b.st, side = b.side, dist = b.dist,
                area = (s1 - s0) * deep, zone = b.zone, role = b.role, fx = b.fx, fz = b.fz, g0 = g0, g1 = g1 };
        }

        static bool Town3Splits(int i, WorldBuilding b, List<(int, WorldBuilding, Town3Bay)> o)
        {
            if (b.xz == null || b.xz.Length < 8 || b.area < 60f || b.area > 4000f) return false;
            string kind = b.kind ?? "yes", zone = b.zone ?? "lake", role = b.role ?? "";
            bool shopZone = zone == "village" || zone == "downtown" || zone == "inlet" || (zone == "batcave" && b.dist < 40f);
            if (!shopZone || role.Length > 0) return false;
            if (kind == "house" || kind == "shed" || kind == "garage" || kind == "garages" || kind == "hotel" || kind == "roof" || kind == "church" || kind == "static_caravan") return false;
            // a building the owner's video shows with its own walls or roof stays whole (it matches the video)
            var look = world.stage == StagePrefix ? VideoLook(i) : null;
            if (look != null && (look.wall != null || look.roof != null || look.pitch >= 0f)) return false;
            var ring = WorldPts(b.xz);
            Vector3 cen = Vector3.zero; foreach (var p in ring) cen += p; cen /= ring.Length;
            float sxx = 0, szz = 0, sxz = 0; foreach (var p in ring) { float dx = p.x - cen.x, dz = p.z - cen.z; sxx += dx * dx; szz += dz * dz; sxz += dx * dz; }
            float ang = 0.5f * Mathf.Atan2(2f * sxz, sxx - szz);
            Vector3 ax = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang)), az = new Vector3(-ax.z, 0, ax.x);
            float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
            foreach (var p in ring) { float u = Vector3.Dot(p - cen, ax), w = Vector3.Dot(p - cen, az); x0 = Mathf.Min(x0, u); x1 = Mathf.Max(x1, u); z0 = Mathf.Min(z0, w); z1 = Mathf.Max(z1, w); }
            if (b.area / Mathf.Max(1f, (x1 - x0) * (z1 - z0)) < 0.85f) return false;
            // the frontage: the axis that runs along the street (square to the way to the road)
            Vector3 toRoad = (b.fx * b.fx + b.fz * b.fz) > 0.25f ? new Vector3(b.fx, 0, b.fz).normalized : Vector3.zero;
            bool alongX = toRoad == Vector3.zero ? (x1 - x0) >= (z1 - z0) : Mathf.Abs(Vector3.Dot(toRoad, ax)) < Mathf.Abs(Vector3.Dot(toRoad, az));
            Vector3 sAx = alongX ? ax : az, dAx = alongX ? az : ax;
            float s0 = alongX ? x0 : z0, s1 = alongX ? x1 : z1, d0 = alongX ? z0 : x0, d1 = alongX ? z1 : x1;
            float F = s1 - s0;
            // (the kit) from two 6 m fronts on: as one building they stood under one roof, one blank gable over two shops
            if (F < (MtnKitOn ? 11.4f : 15f)) return false;
            if (worldLaid) return false;   // (mtnroads) one roof on the photo is one building
            int h = Hash(b.xz[0], b.xz[1]);
            float target = 6.5f + (h % 5) * 0.9f;   // 6.5 - 10.1 m a shop
            int n = Mathf.Clamp(Mathf.RoundToInt(F / target), 2, 9);
            // (the kit) a bay a shopfront wide: 6, 8 or 10 m of the kit's fronts, the row's own length shared among them
            var kitRow = MtnKitOn ? MkFit(F, h, MkTwo, out _) : null; if (kitRow != null && kitRow.Count < 2) kitRow = null;
            if (kitRow == null && F < 15f) return false;
            if (kitRow != null) n = kitRow.Count;
            var wts = new float[n]; float sum = 0f;
            for (int k = 0; k < n; k++) { int hk = Hash(k * 3.1f + 0.5f, (h % 1000) + 0.25f); wts[k] = kitRow != null ? kitRow[k].w : 0.78f + 0.44f * ((hk / 7) % 97) / 96f; sum += wts[k]; }
            float s = s0;
            var rowFloors = new int[n];
            for (int k = 0; k < n; k++)
            {
                float w = F * wts[k] / sum, sb = k == n - 1 ? s1 : s + w;
                Vector3 P(float su, float dv) => cen + sAx * su + dAx * dv;
                var c = new[] { P(s, d0), P(sb, d0), P(sb, d1), P(s, d1) };
                var nb = new WorldBuilding
                {
                    xz = new[] { c[0].x, c[0].z, c[1].x, c[1].z, c[2].x, c[2].z, c[3].x, c[3].z },
                    kind = b.kind, levels = b.levels, roof = b.roof, height = b.height, st = b.st, side = b.side, dist = b.dist,
                    area = (sb - s) * (d1 - d0), zone = b.zone, role = b.role, fx = b.fx, fz = b.fz,
                };
                // the bay's own ground (the row's lowest and highest would sink or lift every bay on a slope)
                float gl = float.MaxValue, gh = float.MinValue;
                foreach (var q in c) { float g = WorldGroundY(q.x, q.z); gl = Mathf.Min(gl, g); gh = Mathf.Max(gh, g); }
                { var m = P((s + sb) * 0.5f, (d0 + d1) * 0.5f); float g = WorldGroundY(m.x, m.z); gl = Mathf.Min(gl, g); gh = Mathf.Max(gh, g); }
                nb.g0 = Mathf.Max(b.g0, gl); nb.g1 = Mathf.Min(b.g1, gh); if (nb.g1 < nb.g0) nb.g1 = nb.g0;
                // (12-21 evening) its own place along the street: every bay took the row's one street level, so on a climbing street the
                // end shops stood sunk or raised
                if (world.stage == StagePrefix) { var m = P((s + sb) * 0.5f, (d0 + d1) * 0.5f); nb.st = Town3StationNear(m, b.st) * Spacing; }
                // the bay's storeys by the loop's own rule for a shop (BuildWorldBuildings: levels, else village 7 in 10
                // two storeys, other shops 4 in 10)
                int hb = Hash(nb.xz[0], nb.xz[1]);
                if (kitRow != null && b.levels <= 0) nb.levels = kitRow[k].w == 8f && hb % 10 < 4 ? 1 : 2;   // an 8 m bay: the log shop (one storey) or the balcony
                rowFloors[k] = nb.levels > 0 ? nb.levels : zone == "village" ? (hb % 10 < 7 ? 2 : 1) : (hb % 10 < 4 ? 2 : 1);
                o.Add((i, nb, new Town3Bay { cen = cen, splitAx = sAx, u0 = s, u1 = sb, cutLo = k > 0, cutHi = k < n - 1, index = k, count = n, rowFloors = rowFloors }));
                s = sb;
            }
            t3Split++; t3Bays += n;
            return true;
        }

        /// <summary>The route station nearest a place, looked for 120 m either side of route metre <paramref name="st"/>.</summary>
        static int Town3StationNear(Vector3 p, float st)
        {
            int i0 = StationAt(st), best = i0; float bd = float.MaxValue; int r = Mathf.CeilToInt(120f / Spacing);
            for (int i = Mathf.Max(0, i0 - r); i <= Mathf.Min(stageWp.Count - 1, i0 + r); i++)
            { float dx = stageWp[i].x - p.x, dz = stageWp[i].z - p.z, d = dx * dx + dz * dz; if (d < bd) { bd = d; best = i; } }
            return best;
        }

        /// <summary>Is p on (or within <paramref name="tol"/> of) a cut line between this bay and its neighbour?</summary>
        static bool Town3PartyAt(Town3Bay bay, Vector3 p, float tol = 0.6f)
        {
            if (bay == null) return false;
            float u = Vector3.Dot(new Vector3(p.x - bay.cen.x, 0, p.z - bay.cen.z), bay.splitAx);
            return (bay.cutLo && Mathf.Abs(u - bay.u0) < tol) || (bay.cutHi && Mathf.Abs(u - bay.u1) < tol);
        }

        static bool Town3PartyEdge(Town3Bay bay, Vector3 a, Vector3 c) => bay != null && Town3PartyAt(bay, a, 0.05f) && Town3PartyAt(bay, c, 0.05f)
            && Mathf.Abs(Vector3.Dot(new Vector3(a.x - c.x, 0, a.z - c.z), bay.splitAx)) < 0.05f;

        /// <summary>A wall between two bays: the wall art over the storeys the neighbour hides; where this bay stands
        /// taller, its upper storeys get TOWN 2's windows and trim as any side wall (round 1 left them blank).</summary>
        static void Town3PartyWall(TownBuf buf, Town2Style st, Town3Bay bay, Vector3 a, Vector3 c, Vector3 dir, Vector3 outN, float len,
                                   float floorY, float top, int floors, float storey)
        {
            const float tile = 4f;
            float u = Vector3.Dot(new Vector3((a.x + c.x) * 0.5f - bay.cen.x, 0, (a.z + c.z) * 0.5f - bay.cen.z), bay.splitAx);
            int nb = Mathf.Abs(u - bay.u0) < Mathf.Abs(u - bay.u1) ? bay.index - 1 : bay.index + 1;
            int nf = nb >= 0 && nb < bay.rowFloors.Length ? bay.rowFloors[nb] : floors;
            float split = nf < floors ? floorY + nf * storey : top;
            buf.Quad(st.wall, new Vector3(a.x, floorY, a.z), new Vector3(a.x, split, a.z), new Vector3(c.x, split, c.z), new Vector3(c.x, floorY, c.z),
                     new Vector2(0, floorY / tile), new Vector2(0, split / tile), new Vector2(len / tile, split / tile), new Vector2(len / tile, floorY / tile));
            if (split < top - 0.4f)
            {
                Town2Wall(buf, a, c, dir, outN, len, split, top, floors - nf, storey, st, false, false, false);
                t3PartyWin++;
            }
            t3Party++;
        }

        /// <summary>A board along a straight edge a-b, hanging down from it: <paramref name="h"/> deep, <paramref name="t"/>
        /// thick, its face toward <paramref name="outward"/> (horizontal).</summary>
        static void Town3EdgeBoard(TownBuf buf, string k, Vector3 a, Vector3 b, Vector3 outward, float h, float t, float drop = 0f)
        {
            Vector3 d = b - a; float L = d.magnitude; if (L < 0.05f) return; d /= L;
            Vector3 o = new Vector3(outward.x, 0, outward.z).normalized;
            Vector3 up = Vector3.Cross(d, o).normalized; if (up.y < 0) up = -up;
            Vector3 c = (a + b) * 0.5f - up * (h * 0.5f + drop) + o * (t * 0.5f);
            buf.Box(k, c, d, up, Vector3.Cross(d, up).normalized, L * 0.5f, h * 0.5f, t * 0.5f);
        }

        /// <summary>A window set flush in a gable or false front (no reveal can be cut in a single face): the glass
        /// cell a hair proud of the face, its casing and sill boards round it. p = the bottom centre on the face.</summary>
        static void Town3FlushWindow(TownBuf buf, Vector3 p, Vector3 outN, float w, float h, string trimKey, int winCell)
        {
            Vector3 o = new Vector3(outN.x, 0, outN.z).normalized;
            Vector3 dir = new Vector3(o.z, 0, -o.x);   // so that outN = (-dir.z, 0, dir.x)
            Vector3 A = p - dir * (w * 0.5f) + o * 0.02f, B = p + dir * (w * 0.5f) + o * 0.02f, up = Vector3.up * h;
            var r = Town2Cell('w', winCell);
            if (!(mkWalls && MkOpening(buf, 'w', A, A + up, B + up, B, w, h, winCell)))
                buf.Quad("open", A, A + up, B + up, B, new Vector2(r.x, r.y), new Vector2(r.x, r.w), new Vector2(r.z, r.w), new Vector2(r.z, r.y));
            const float cw = 0.09f, cp = 0.03f;
            CasingBoard(buf, trimKey, p - dir * (w * 0.5f + cw), p - dir * (w * 0.5f), h + cw, o, cp);
            CasingBoard(buf, trimKey, p + dir * (w * 0.5f), p + dir * (w * 0.5f + cw), h + cw, o, cp);
            TrimBox(buf, trimKey, p - dir * (w * 0.5f + cw + 0.03f) + Vector3.up * h, p + dir * (w * 0.5f + cw + 0.03f) + Vector3.up * h, o, cw + 0.03f, cp + 0.012f);
            TrimBox(buf, trimKey, p - dir * (w * 0.5f + 0.12f) - Vector3.up * 0.06f, p + dir * (w * 0.5f + 0.12f) - Vector3.up * 0.06f, o, 0.06f, 0.07f);
            t3GableWins++;
        }

        /// <summary>
        /// A GABLE ROOF over the oriented box (x along <paramref name="ax"/>, the ridge along x): its overhang held to 0
        /// where it meets the next bay, fascia boards along the eaves and up the rakes, gutters, a ridge cap, the gable
        /// triangles in the wall art with a window where there is height for one, a false front on a shop bay's street
        /// gable (one in two), and a capped chimney on a house. Returns how many chimneys.
        /// </summary>
        static int Town3GableRoof(TownBuf buf, Vector3 cen, Vector3 ax, Vector3 az, float x0, float x1, float z0, float z1,
                                  float eave, float pitchDeg, string roofMat, string gableWall, string trimKey, int winCell,
                                  Town3Bay bay, int h, bool shop, bool chimneyOk, Vector3 toRoad, bool house = false, float footY = 0f, Vector3 kitOut = default, bool kitWhole = false)
        {
            float ov = kitWhole ? 0.25f : 0.4f;   // (behind the kit's gable front, whose own eaves stand 0)
            Vector3 Pt(float u, float w, float y) => cen + ax * u + az * w + Vector3.up * y;
            float zm = (z0 + z1) * 0.5f, half = (z1 - z0) * 0.5f;
            float rise = Mathf.Tan(pitchDeg * Mathf.Deg2Rad) * half, ridge = eave + rise;
            // which ends front the street, which meet a neighbour
            bool partyX0 = Town3PartyAt(bay, Pt(x0, zm, 0)), partyX1 = Town3PartyAt(bay, Pt(x1, zm, 0));
            bool partyZ0 = Town3PartyAt(bay, Pt((x0 + x1) * 0.5f, z0, 0)), partyZ1 = Town3PartyAt(bay, Pt((x0 + x1) * 0.5f, z1, 0));
            int ffEnd = 0;   // -1 = a false front at x0, +1 at x1
            if (shop && bay != null && ((h / 61) % 2 == 0))
            {
                if (!partyX0 && Vector3.Dot(-ax, toRoad) > 0.6f) ffEnd = -1;
                else if (!partyX1 && Vector3.Dot(ax, toRoad) > 0.6f) ffEnd = 1;
            }
            float ox0 = partyX0 || ffEnd == -1 ? 0f : ov, ox1 = partyX1 || ffEnd == 1 ? 0f : ov;
            float oz0 = partyZ0 ? 0f : ov, oz1 = partyZ1 ? 0f : ov;
            // (the kit) no eave or rake out over the side its shopfronts stand on: their own top edge is the building's
            bool kit = kitOut != Vector3.zero, kx0 = kit && Vector3.Dot(-ax, kitOut) > 0.7f, kx1 = kit && Vector3.Dot(ax, kitOut) > 0.7f;
            if (kx0) ox0 = 0f; if (kx1) ox1 = 0f; if (kit && Vector3.Dot(-az, kitOut) > 0.7f) oz0 = 0f; if (kit && Vector3.Dot(az, kitOut) > 0.7f) oz1 = 0f;
            float slope = rise / Mathf.Max(0.5f, half);
            float yE0 = eave - oz0 * slope, yE1 = eave - oz1 * slope;
            var e0 = Pt(x0 - ox0, z0 - oz0, yE0); var e1 = Pt(x1 + ox1, z0 - oz0, yE0);
            var e2 = Pt(x1 + ox1, z1 + oz1, yE1); var e3 = Pt(x0 - ox0, z1 + oz1, yE1);
            var r0 = Pt(x0 - ox0, zm, ridge); var r1 = Pt(x1 + ox1, zm, ridge);
            float tile = roofMat == "shingle" || roofMat == "tilered" ? 3f : 2.5f;
            float ru = x1 - x0 + ox0 + ox1;
            float rw0 = Vector3.Distance(e0, r0), rw1 = Vector3.Distance(e3, r0);
            buf.QuadR(roofMat, e0, r0, r1, e1, Vector2.zero, new Vector2(0, rw0 / tile), new Vector2(ru / tile, rw0 / tile), new Vector2(ru / tile, 0));
            buf.QuadR(roofMat, e2, r1, r0, e3, Vector2.zero, new Vector2(0, rw1 / tile), new Vector2(ru / tile, rw1 / tile), new Vector2(ru / tile, 0));
            buf.QuadR("trim", e1, r1, r0, e0, Vector2.zero, new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0));
            buf.QuadR("trim", e3, r0, r1, e2, Vector2.zero, new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0));
            // (12-23) it runs on under the roof of the kit's front: the two need not be quite square to each other, and the wall showed red through
            // the wedge between them (Bat Cave, 11235 and 11530 m left)
            if (kitWhole && kx1)
            {
                const float dn = 0.035f, on = 1.3f; var a0 = Pt(x1 - 0.1f, z0, eave - dn); var a1 = Pt(x1 + on, z0, eave - dn); var b0 = Pt(x1 - 0.1f, zm, ridge - dn); var b1 = Pt(x1 + on, zm, ridge - dn); var c0 = Pt(x1 - 0.1f, z1, eave - dn); var c1 = Pt(x1 + on, z1, eave - dn);
                float rq = Vector3.Distance(a0, b0) / tile, on2 = (on + 0.1f) / tile;
                buf.QuadR(roofMat, a0, b0, b1, a1, Vector2.zero, new Vector2(0, rq), new Vector2(on2, rq), new Vector2(on2, 0)); buf.QuadR(roofMat, c1, b1, b0, c0, Vector2.zero, new Vector2(0, rq), new Vector2(on2, rq), new Vector2(on2, 0));
            }
            // the roof's edges: fascia along the eaves (and a gutter under it), boards up the rakes, a ridge cap
            if (oz0 > 0f) { Town3EdgeBoard(buf, trimKey, e0, e1, -az, 0.20f, 0.03f); Town3EdgeBoard(buf, "downspout", e0 + ax * 0.02f, e1 - ax * 0.02f, -az, 0.10f, 0.11f, 0.08f); }
            if (oz1 > 0f) { Town3EdgeBoard(buf, trimKey, e3, e2, az, 0.20f, 0.03f); Town3EdgeBoard(buf, "downspout", e3 + ax * 0.02f, e2 - ax * 0.02f, az, 0.10f, 0.11f, 0.08f); }
            if (ox0 > 0f) { Town3EdgeBoard(buf, trimKey, e0, r0, -ax, 0.18f, 0.035f); Town3EdgeBoard(buf, trimKey, r0, e3, -ax, 0.18f, 0.035f); }
            if (ox1 > 0f) { Town3EdgeBoard(buf, trimKey, e1, r1, ax, 0.18f, 0.035f); Town3EdgeBoard(buf, trimKey, r1, e2, ax, 0.18f, 0.035f); }
            buf.Box(roofMat, Pt((x0 - ox0 + x1 + ox1) * 0.5f, zm, ridge + 0.03f), ax, Vector3.up, az, ru * 0.5f, 0.045f, 0.14f, 0.4f);
            // the gable triangles in the wall art (a 4 m tile on the wall's own world height, as TOWN 2's walls)
            const float gt = 4f;
            float gv0 = eave / gt;
            foreach (int end in new[] { -1, 1 })
            {
                float u = end < 0 ? x0 : x1;
                var g0 = Pt(u, z0, eave); var g1 = Pt(u, z1, eave); var g2 = Pt(u, zm, ridge);
                if (kitWhole && (end < 0 ? kx0 : kx1)) continue;   // (inside, under the kit front's roof)
                if (end < 0) buf.Tri(gableWall, g1, g0, g2, new Vector2(0, gv0), new Vector2((z1 - z0) / gt, gv0), new Vector2((z1 - z0) / (2f * gt), gv0 + rise / gt));
                else buf.Tri(gableWall, g0, g1, g2, new Vector2(0, gv0), new Vector2((z1 - z0) / gt, gv0), new Vector2((z1 - z0) / (2f * gt), gv0 + rise / gt));
                bool party = end < 0 ? partyX0 : partyX1, kitGable = end < 0 ? kx0 : kx1;
                if (party || (kitGable && kitWhole)) continue;   // (one kit gable front is this end: its own gable stands there)
                Vector3 outN = ax * end;
                if (ffEnd == end)
                {
                    // the false front: the street wall carried up square past the ridge, a cornice and a coping on top
                    float top = Mathf.Max(ridge + 0.55f, eave + 1.3f);
                    float wA = z0 - 0.06f, wB = z1 + 0.06f;
                    Vector3 F(float w, float y, float off) => Pt(u, w, y) + outN * off;
                    // front (its face out), back (seen from behind, over the roof), the two ends and the top
                    // (a wall runs with its outside on the left of travel: at x0 (out = -ax) from z0 to z1, at x1 the other way)
                    float ws = end < 0 ? wA : wB, we = end < 0 ? wB : wA;
                    buf.Quad(gableWall, F(ws, eave, 0.012f), F(ws, top, 0.012f), F(we, top, 0.012f), F(we, eave, 0.012f),
                             new Vector2(0, eave / gt), new Vector2(0, top / gt), new Vector2((wB - wA) / gt, top / gt), new Vector2((wB - wA) / gt, eave / gt));
                    buf.QuadR(gableWall, F(ws, eave, -0.14f), F(ws, top, -0.14f), F(we, top, -0.14f), F(we, eave, -0.14f),
                              new Vector2(0, eave / gt), new Vector2(0, top / gt), new Vector2((wB - wA) / gt, top / gt), new Vector2((wB - wA) / gt, eave / gt));
                    foreach (float w in new[] { wA, wB })
                        buf.Box(trimKey, Pt(u, w, (eave + top) * 0.5f) - outN * 0.064f, az, Vector3.up, ax, 0.03f, (top - eave) * 0.5f, 0.08f);
                    buf.Box(trimKey, Pt(u, zm, top + 0.05f) - outN * 0.064f, az, Vector3.up, ax, (wB - wA) * 0.5f + 0.1f, 0.05f, 0.14f);
                    // the cornice: a board proud of the face under the coping
                    Vector3 c0 = F(ws, top - 0.34f, 0.012f), c1 = F(we, top - 0.34f, 0.012f);
                    TrimBox(buf, trimKey, c0, c1, outN, 0.3f, 0.09f);
                    if (top - eave > 1.6f) Town3FlushWindow(buf, Pt(u, zm, eave + 0.3f) + outN * 0.012f, outN, 1.1f, Mathf.Min(1.1f, top - eave - 1.0f), trimKey, winCell);
                    t3FalseFronts++;
                    continue;
                }
                if (rise >= (kitGable ? 2.4f : 1.6f))
                {
                    float wh = Mathf.Min(1.15f, rise * 0.48f), ww = Mathf.Min(0.85f, wh * 0.75f);
                    Town3FlushWindow(buf, Pt(u, zm, eave + (kitGable ? 0.95f : 0.3f)), outN, ww, wh, trimKey, winCell);
                }
            }
            int chim = 0;
            // (round 2) HOUSES: a fieldstone chimney up the outside of the far gable end (one in two), dormers on the slope
            // that faces the road (one in three steep, long roofs)
            bool extChim = false;
            if (house && (h / 83) % 2 == 0)
            {
                int end = Vector3.Dot(ax, toRoad) > 0f ? -1 : 1;
                bool partyEnd = end < 0 ? partyX0 : partyX1;
                if (!partyEnd && footY < eave - 1f)
                {
                    float uE = end < 0 ? x0 : x1;
                    float stackTop = ridge + 0.9f;
                    buf.Box("stone", Pt(uE + end * 0.45f, zm, (footY + eave - 0.3f) * 0.5f), ax, Vector3.up, az, 0.45f, (eave - 0.3f - footY) * 0.5f, 0.8f, 0.5f);
                    buf.Box("stone", Pt(uE + end * 0.42f, zm, (eave - 0.3f + stackTop) * 0.5f), ax, Vector3.up, az, 0.36f, (stackTop - eave + 0.3f) * 0.5f, 0.46f, 0.5f);
                    buf.Box("stone", Pt(uE + end * 0.42f, zm, stackTop + 0.05f), ax, Vector3.up, az, 0.44f, 0.06f, 0.54f, 0.5f);
                    extChim = true; t3StoneChim++; chim = 1;
                }
            }
            if (house && pitchDeg >= 28f && x1 - x0 >= 7f && rise >= 2.0f && (h / 89) % 3 == 0)
            {
                int sgn = Vector3.Dot(-az, toRoad) >= Vector3.Dot(az, toRoad) ? -1 : 1;
                bool partySide = sgn < 0 ? partyZ0 : partyZ1;
                if (!partySide)
                {
                    float W(float t) => sgn < 0 ? z0 + t : z1 - t;
                    float Y(float t) => eave + t * slope;
                    Vector3 n = az * sgn;
                    const float tf = 0.7f, hw = 0.85f, fh = 1.35f, dr = 0.55f;
                    float yf = Y(tf), yTop = yf + fh, yR = yTop + dr;
                    if (yR < ridge - 0.25f)
                    {
                        float tb = (yTop - 0.05f - eave) / slope, tr = (yR - eave) / slope;
                        int nd = x1 - x0 >= 11f ? 2 : 1;
                        for (int k = 0; k < nd; k++)
                        {
                            float uc = Mathf.Lerp(x0, x1, nd == 1 ? 0.5f : (k == 0 ? 0.3f : 0.7f));
                            Vector3 Q(float uu, float t, float y) => Pt(uu, W(t), y);
                            void Two(string key, Vector3 a, Vector3 b, Vector3 c, Vector3 d) { buf.Quad(key, a, b, c, d, Vector2.zero, new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0)); buf.QuadR(key, a, b, c, d, Vector2.zero, new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0)); }
                            void TwoT(string key, Vector3 a, Vector3 b, Vector3 c) { buf.Tri(key, a, b, c, Vector2.zero, new Vector2(0, 1), new Vector2(1, 0)); buf.Tri(key, a, c, b, Vector2.zero, new Vector2(1, 0), new Vector2(0, 1)); }
                            // the front wall in the wall art (world UVs), its gable, the cheeks back to the roof
                            Vector3 fl0 = Q(uc - hw, tf, yf), fl1 = Q(uc - hw, tf, yTop), fr1 = Q(uc + hw, tf, yTop), fr0 = Q(uc + hw, tf, yf);
                            buf.Quad(gableWall, fl0, fl1, fr1, fr0, new Vector2(0, yf / gt), new Vector2(0, yTop / gt), new Vector2(2 * hw / gt, yTop / gt), new Vector2(2 * hw / gt, yf / gt));
                            buf.QuadR(gableWall, fl0, fl1, fr1, fr0, new Vector2(0, yf / gt), new Vector2(0, yTop / gt), new Vector2(2 * hw / gt, yTop / gt), new Vector2(2 * hw / gt, yf / gt));
                            TwoT(gableWall, fl1, fr1, Q(uc, tf, yR));
                            TwoT(gableWall, fl0, fl1, Q(uc - hw, tb, yTop - 0.05f));
                            TwoT(gableWall, fr0, fr1, Q(uc + hw, tb, yTop - 0.05f));
                            // its roof: two slopes from eaves 0.1 m past the cheeks to its ridge, back into the main roof
                            Two(roofMat, Q(uc - hw - 0.12f, tf - 0.2f, yTop - 0.06f), Q(uc, tf - 0.2f, yR + 0.02f), Q(uc, tr, yR + 0.02f), Q(uc - hw - 0.12f, tb, yTop - 0.06f));
                            Two(roofMat, Q(uc + hw + 0.12f, tf - 0.2f, yTop - 0.06f), Q(uc, tf - 0.2f, yR + 0.02f), Q(uc, tr, yR + 0.02f), Q(uc + hw + 0.12f, tb, yTop - 0.06f));
                            Town3EdgeBoard(buf, trimKey, Q(uc - hw - 0.12f, tf - 0.2f, yTop - 0.06f), Q(uc, tf - 0.2f, yR + 0.02f), n, 0.14f, 0.03f);
                            Town3EdgeBoard(buf, trimKey, Q(uc, tf - 0.2f, yR + 0.02f), Q(uc + hw + 0.12f, tf - 0.2f, yTop - 0.06f), n, 0.14f, 0.03f);
                            Town3FlushWindow(buf, Q(uc, tf, yf + 0.25f), n, 0.8f, Mathf.Min(1.0f, fh - 0.4f), trimKey, winCell);
                            t3Dormers++;
                        }
                    }
                }
            }
            if (chimneyOk && !extChim && x1 - x0 > 6f)
            {
                float cy0 = eave - 0.4f, cy1 = ridge + 0.9f;
                Vector3 cc = Pt(x0 + 1.1f, zm + (z1 - z0) * 0.12f, (cy0 + cy1) * 0.5f);
                buf.Box("t3chimney", cc, ax, Vector3.up, az, 0.42f, (cy1 - cy0) * 0.5f, 0.42f);
                buf.Box("stone", Pt(x0 + 1.1f, zm + (z1 - z0) * 0.12f, cy1 + 0.05f), ax, Vector3.up, az, 0.5f, 0.06f, 0.5f, 0.5f);
                chim = 1;
            }
            return chim;
        }

        /// <summary>A hipped roof's edge (after <see cref="HipRoof"/>): fascia and a gutter round the whole eave.</summary>
        static void Town3HipEdges(TownBuf buf, List<Vector3> ring, float eave, float pitchDeg, string trimKey, Vector3 kitOut = default)
        {
            const float ov = 0.45f;   // HipRoof's own overhang
            float yOut = eave - ov * Mathf.Tan(pitchDeg * Mathf.Deg2Rad);
            var outer = RingOffset(ring, ov);
            int n = ring.Count;
            for (int i = 0; i < n; i++)
            {
                Vector3 a = outer[i] + Vector3.up * yOut, c = outer[(i + 1) % n] + Vector3.up * yOut;
                Vector3 e = c - a; e.y = 0; if (e.sqrMagnitude < 0.04f) continue;
                Vector3 outN = new Vector3(-e.z, 0, e.x).normalized;
                if (kitOut != Vector3.zero && Vector3.Dot(outN, kitOut) > 0.98f) continue;   // behind the kit's fronts
                Town3EdgeBoard(buf, trimKey, a, c, outN, 0.20f, 0.03f);
                Vector3 inset = e.normalized * 0.03f;
                // no gutter on a front's own short return (it lay as a loose grey bar on the next bay's roof)
                if (kitOut != Vector3.zero && e.magnitude < 5f && Mathf.Abs(Vector3.Dot(outN, kitOut)) < 0.4f) continue;
                Town3EdgeBoard(buf, "downspout", a + inset, c - inset, outN, 0.10f, 0.11f, 0.08f);
            }
        }

        /// <summary>A flat roof's edge: a coping on the parapet, proud both sides, and a cornice board under it.</summary>
        static void Town3FlatEdges(TownBuf buf, List<Vector3> ring, float parapetTop, string trimKey, Vector3 kitOut = default)
        {
            int n = ring.Count;
            for (int i = 0; i < n; i++)
            {
                Vector3 a = ring[i], c = ring[(i + 1) % n];
                Vector3 e = new Vector3(c.x - a.x, 0, c.z - a.z); float L = e.magnitude; if (L < 0.3f) continue;
                Vector3 d = e / L, outN = new Vector3(-d.z, 0, d.x);
                if (kitOut != Vector3.zero && Vector3.Dot(outN, kitOut) > 0.98f) continue;   // the kit's fronts have their own cornice
                Vector3 mid = new Vector3((a.x + c.x) * 0.5f, parapetTop + 0.05f, (a.z + c.z) * 0.5f);
                buf.Box("concrete", mid, d, Vector3.up, outN, L * 0.5f + 0.1f, 0.06f, 0.16f, 0.5f);
                if (trimKey != null) TrimBox(buf, trimKey, new Vector3(a.x, parapetTop - 0.36f, a.z), new Vector3(c.x, parapetTop - 0.36f, c.z), outN, 0.3f, 0.1f);
            }
        }

        /// <summary>A porch's extras: a railing (top and bottom rails, balusters at 0.3 m) along its front and ends where
        /// the floor stands 0.35 m or more over the ground, with a gap for the steps; timber steps down to the
        /// ground at the gap (none that would reach the shoulder); a fascia on the porch roof's front edge.</summary>
        static void Town3PorchExtras(TownBuf buf, Vector3 pa, Vector3 pc, Vector3 fa, Vector3 fc, Vector3 dir, Vector3 outN,
                                     float floorY, float py, string trimKey, bool veranda, float halfW)
        {
            float len = Vector3.Distance(new Vector3(fa.x, 0, fa.z), new Vector3(fc.x, 0, fc.z));
            // the porch roof's front edge
            Town3EdgeBoard(buf, trimKey, new Vector3(fa.x, py + 0.02f, fa.z) + outN * 0.02f, new Vector3(fc.x, py + 0.02f, fc.z) + outN * 0.02f, outN, 0.2f, 0.03f);
            // the skirt: boards from the porch floor down into the ground along its front and ends (the floor stood on
            // posts alone, a sheet in the air seen from the road)
            // (round 2: the round-1 skirt was the 128 px plank texture smeared into a pale band) the skirting set 0.2 m in
            // under the porch's front, in the pack's vertical weathered boards (UV in metres), and a fieldstone pier under
            // every porch post standing in front of it
            float SkirtFoot(Vector3 p) => Mathf.Min(floorY - 0.05f, WorldGroundY(p.x, p.z) - 0.25f);
            Vector3 inF = -outN * 0.2f, inA = dir * 0.2f;
            void Skirt(Vector3 s0, Vector3 s1)
            {
                float top = floorY - 0.03f, b0 = SkirtFoot(s0), b1 = SkirtFoot(s1);
                if (top - Mathf.Min(b0, b1) < 0.12f) return;
                float L = Vector3.Distance(new Vector3(s0.x, 0, s0.z), new Vector3(s1.x, 0, s1.z));
                // (12-21 evening) a skirt taller than its boards (0.8 m) showed their ends as a seam every 0.8 m, a stack of panels:
                // a porch that high stands on a fieldstone wall
                if (top - Mathf.Min(b0, b1) > T3SkirtV + 0.35f)
                {
                    const string sk = "stone"; const float su = 0.5f;
                    buf.Quad(sk, new Vector3(s0.x, b0, s0.z), new Vector3(s0.x, top, s0.z), new Vector3(s1.x, top, s1.z), new Vector3(s1.x, b1, s1.z),
                             new Vector2(0, b0 * su), new Vector2(0, top * su), new Vector2(L * su, top * su), new Vector2(L * su, b1 * su));
                    return;
                }
                buf.Quad("t3skirt", new Vector3(s0.x, b0, s0.z), new Vector3(s0.x, top, s0.z), new Vector3(s1.x, top, s1.z), new Vector3(s1.x, b1, s1.z),
                         // v in metres down from the floor (the strip's top under the floor: its board ends wrap only on a skirt over 0.8 m)
                         new Vector2(0, T3SkirtV + b0 - top), new Vector2(0, T3SkirtV), new Vector2(L, T3SkirtV), new Vector2(L, T3SkirtV + b1 - top));
            }
            if (!veranda)
            {
                Vector3 fa2 = fa + inF + inA, fc2 = fc + inF - inA;
                Skirt(fa2, fc2); Skirt(pa + inA, fa2); Skirt(fc2, pc - inA);
                int np = Mathf.Max(2, Mathf.RoundToInt((len - 0.6f) / 2.6f) + 1);
                for (int k = 0; k < np; k++)
                {
                    Vector3 p = Vector3.Lerp(fa, fc, k / (float)(np - 1)) - outN * 0.15f;
                    float g = WorldGroundY(p.x, p.z) - 0.3f;
                    if (floorY - g < 0.45f) continue;
                    buf.Box("stone", new Vector3(p.x, (g + floorY - 0.02f) * 0.5f, p.z), dir, Vector3.up, outN, 0.2f, (floorY - 0.02f - g) * 0.5f, 0.2f, 0.5f);
                    t3Piers++;
                }
            }
            Vector3 mid = Vector3.Lerp(fa, fc, 0.5f);
            // (12-23) the porch's floor is solid: a car drove through it to the wall
            if (mkWalls && stepCv != null)
            {
                float gLo = float.MaxValue; foreach (var q in new[] { pa, pc, fa, fc }) gLo = Mathf.Min(gLo, WorldGroundY(q.x, q.z)); Vector3 cc = (pa + pc + fa + fc) * 0.25f; float dp = Vector3.Dot(Flat3(fa - pa), outN);
                if (floorY - gLo > 0.12f && dp > 0.3f) { cc.y = (floorY + gLo - 0.3f) * 0.5f; MsBoxCollide(stepCv, stepCt, cc, dir, outN, len * 0.5f, (floorY - gLo + 0.3f) * 0.5f, dp * 0.5f); }
            }
            float gMid = WorldGroundY(mid.x + outN.x * 0.6f, mid.z + outN.z * 0.6f);
            float lift = floorY - gMid;
            const float gap = 1.3f;
            if (lift >= 0.35f && len >= 2.4f)
            {
                // the railing along the front, either side of the steps' gap, and the two ends back to the wall
                void Rail(Vector3 r0, Vector3 r1)
                {
                    Vector3 d = r1 - r0; d.y = 0; float L = d.magnitude; if (L < 0.3f) return; d /= L;
                    Vector3 o = new Vector3(-d.z, 0, d.x);
                    Vector3 m = (r0 + r1) * 0.5f;
                    buf.Box(trimKey, new Vector3(m.x, floorY + 0.92f, m.z), d, Vector3.up, o, L * 0.5f, 0.035f, 0.05f);
                    buf.Box(trimKey, new Vector3(m.x, floorY + 0.10f, m.z), d, Vector3.up, o, L * 0.5f, 0.03f, 0.04f);
                    int nbal = Mathf.Max(1, Mathf.FloorToInt(L / 0.3f));
                    for (int k = 1; k < nbal; k++)
                    {
                        Vector3 q = Vector3.Lerp(r0, r1, k / (float)nbal);
                        buf.Box(trimKey, new Vector3(q.x, floorY + 0.51f, q.z), d, Vector3.up, o, 0.02f, 0.38f, 0.02f);
                    }
                }
                Vector3 f0 = fa - outN * 0.15f, f1 = fc - outN * 0.15f;
                // (12-22) a long porch has a flight of steps every 16 m or so (a 50 m row of shops had one)
                int flights = mkWalls ? Mathf.Max(1, Mathf.RoundToInt(len / 16f)) : 1; Vector3 from = f0;
                Vector3 FlightAt(int k) => Vector3.Lerp(fa, fc, (k + 0.5f) / flights);
                for (int k = 0; k < flights; k++) { Vector3 fm = FlightAt(k) - outN * 0.15f; Rail(from, fm - dir * (gap * 0.5f)); from = fm + dir * (gap * 0.5f); }
                Rail(from, f1);
                Rail(pa - outN * 0.0f + outN * 0.05f, f0); Rail(f1, pc + outN * 0.05f);
                t3Rails++;
                // (the kit's wood) open steps - stringers, treads, a hand rail on a long run - in place of the solid blocks
                if (mkWalls) { for (int k = 0; k < flights; k++) { Vector3 fm = FlightAt(k); if (MkSteps(buf, new Vector3(fm.x, floorY, fm.z), dir, outN, floorY, gap - 0.1f, halfW, "mkm:Deck", trimKey)) t3Steps++; } return; }
                // the steps: risers of at most 0.19 m, treads 0.28 m, out from the porch's front at the gap
                int nSteps = Mathf.Clamp(Mathf.CeilToInt(lift / 0.19f) - 1, 1, 8);
                float rise = lift / (nSteps + 1);
                Vector3 far = mid + outN * (0.28f * nSteps + 0.1f);
                if (!StageCorridor(far.x, far.z, halfW + 1.0f, out _))
                {
                    for (int k = 0; k < nSteps; k++)
                    {
                        float top = floorY - rise * (k + 1);
                        Vector3 c = mid + outN * (0.14f + 0.28f * k + 0.05f);
                        float bottom = WorldGroundY(c.x, c.z) - 0.3f;
                        if (top - bottom < 0.05f) break;
                        buf.Box("planks", new Vector3(c.x, (top + bottom) * 0.5f, c.z), dir, Vector3.up, outN, gap * 0.5f - 0.05f, (top - bottom) * 0.5f, 0.15f, 0.5f);
                    }
                    t3Steps++;
                }
            }
        }

        /// <summary>Pilaster boards on a long wall that is not a shop front: one at every third window bay's edge (the
        /// same bay grid TOWN 2's windows stand on, so a board never crosses a window).</summary>
        static void Town3Pilasters(TownBuf buf, Vector3 a, Vector3 dir, Vector3 outN, float len, float floorY, float top, float bay, string trimKey)
        {
            if (len < 12f) return;
            int nb = Mathf.FloorToInt((len - 0.7f) / bay);
            float start = (len - nb * bay) * 0.5f;
            for (int k = 3; k < nb; k += 3)
            {
                float s = start + bay * k;
                Vector3 p = a + dir * s;
                buf.Box(trimKey, new Vector3(p.x, (floorY + top) * 0.5f, p.z) + outN * 0.04f, dir, Vector3.up, outN, 0.13f, (top - floorY) * 0.5f, 0.04f);
                t3Pilasters++;
            }
        }

        static void Town3CountAwning() => t3Awnings++;

        /// <summary>TOWN 3's walls are cut on one grid a storey (set while its buildings are made).</summary>
        static bool t3Grid;
        /// <summary>
        /// (12-21 evening) One storey's wall round its openings on ONE GRID: every upright cut runs the storey's full height and every level cut
        /// the wall's full length, so neighbouring pieces share their corners. The old piers met the window columns part way up an edge; with
        /// the sky's light stored a corner, the two sides of such an edge had different light: the dark and pale blocks beside the windows.
        /// A row 0.45 m under the eave holds the eave's shade there, and no piece is longer than 3.4 m.
        /// </summary>
        static void Town3WallGrid(List<Town2Hole> holes, float len, float y0, float y1, bool underEave, Action<float, float, float, float> rect)
        {
            var S = new List<float> { 0f, len }; var Y = new List<float> { y0, y1 };
            foreach (var h in holes) { S.Add(h.s0); S.Add(h.s1); Y.Add(h.y0); Y.Add(h.y1); }
            if (underEave && y1 - y0 > 1.2f) { float e = y1 - 0.45f; bool near = false; foreach (float y in Y) if (Mathf.Abs(y - e) < 0.16f) near = true; if (!near) Y.Add(e); }
            S.Sort(); Y.Sort();
            for (int i = S.Count - 1; i > 0; i--) if (S[i] - S[i - 1] < 0.004f) S.RemoveAt(i == S.Count - 1 ? i - 1 : i);
            for (int i = Y.Count - 1; i > 0; i--) if (Y[i] - Y[i - 1] < 0.004f) Y.RemoveAt(i == Y.Count - 1 ? i - 1 : i);
            var S2 = new List<float>();
            for (int i = 0; i + 1 < S.Count; i++) { int n = Mathf.Max(1, Mathf.CeilToInt((S[i + 1] - S[i]) / 3.4f)); for (int k = 0; k < n; k++) S2.Add(Mathf.Lerp(S[i], S[i + 1], k / (float)n)); }
            S2.Add(S[S.Count - 1]);
            for (int i = 0; i + 1 < S2.Count; i++)
                for (int j = 0; j + 1 < Y.Count; j++)
                {
                    float sc = (S2[i] + S2[i + 1]) * 0.5f, yc = (Y[j] + Y[j + 1]) * 0.5f; bool hole = false;
                    foreach (var h in holes) if (sc > h.s0 && sc < h.s1 && yc > h.y0 && yc < h.y1) { hole = true; break; }
                    if (!hole) rect(S2[i], S2[i + 1], Y[j], Y[j + 1]);
                }
        }

        /// <summary>Batch: only cut the pack tiles (for their tile checks).</summary>
        public static void Town3PackCut() { t3PackState = -1; Debug.Log("[Town3PackCut] " + (Town3Pack() ? "made" : "pack not staged")); }

        /// <summary>
        /// A HOUSE'S REAR WING (round 2: "real massing instead of one box"): a one-storey lean-to 3 m deep along 60 % of the
        /// eave wall away from the road, its shed roof falling away from the house below the main eave, a window on its
        /// back wall (TOWN 2's openings), plain ends, a stone footing, fascia and gutter, and its walls in the collider.
        /// Left out where any corner would come within 3 m of the road's shoulder or the roof would fall under 2 m.
        /// </summary>
        static bool Town3Wing(TownBuf buf, List<Vector3> cv, List<int> ct, Vector3 cen, Vector3 ax, Vector3 az, float x0, float x1, float z0, float z1,
                              float floorY, float eave, Town2Style st, string roofMat, Vector3 toRoad, float halfW, int h)
        {
            int sgn = Vector3.Dot(-az, toRoad) >= Vector3.Dot(az, toRoad) ? 1 : -1;   // the side away from the road
            const float D = 3.0f;
            float L = (x1 - x0) * 0.6f;
            if (L < 3.5f) return false;
            float ua = (h / 101) % 2 == 0 ? x0 + 0.3f : x1 - 0.3f - L, ub = ua + L;
            float wH = sgn > 0 ? z1 : z0, wO = wH + sgn * D;
            Vector3 Pt(float u, float w, float y) => cen + ax * u + az * w + Vector3.up * y;
            foreach (var p in new[] { Pt(ua, wO, 0), Pt(ub, wO, 0), Pt(ua, wH, 0), Pt(ub, wH, 0) })
                if (StageCorridor(p.x, p.z, halfW + 3f, out _)) return false;
            float yH = Mathf.Min(floorY + 3.1f, eave - 0.55f), pitchK = Mathf.Clamp((yH - floorY - 2.1f) / D, 0.1f, 0.27f), yO = yH - D * pitchK;
            if (yO < floorY + 2.0f) return false;
            float foot = float.MaxValue;
            foreach (var p in new[] { Pt(ua, wO, 0), Pt(ub, wO, 0), Pt(ua, wH, 0), Pt(ub, wH, 0) }) foot = Mathf.Min(foot, WorldGroundY(p.x, p.z) - 0.6f);
            if (foot > floorY - 0.05f) foot = floorY - 0.3f;
            Vector3 outN = az * sgn, dir = new Vector3(outN.z, 0, -outN.x);
            // the back wall with its window(s): a to c along dir
            Vector3 A = Pt(ua, wO, 0), C = Pt(ub, wO, 0);
            if (Vector3.Dot(C - A, dir) < 0f) { var tmp = A; A = C; C = tmp; }
            Town2Wall(buf, A, C, dir, outN, L, floorY, yO, 1, yO - floorY, st, false, false, true);
            // the ends: trapezoids up under the shed roof (both faces; the inside is never seen)
            const float gt = 4f;
            foreach (float u in new[] { ua, ub })
            {
                Vector3 a0 = Pt(u, wH, floorY), a1 = Pt(u, wH, yH), b1 = Pt(u, wO, yO), b0 = Pt(u, wO, floorY);
                buf.Quad(st.wall, a0, a1, b1, b0, new Vector2(0, floorY / gt), new Vector2(0, yH / gt), new Vector2(D / gt, yO / gt), new Vector2(D / gt, floorY / gt));
                buf.QuadR(st.wall, a0, a1, b1, b0, new Vector2(0, floorY / gt), new Vector2(0, yH / gt), new Vector2(D / gt, yO / gt), new Vector2(D / gt, floorY / gt));
                Vector3 f0 = Pt(u, wH, foot), f1 = Pt(u, wO, foot);
                buf.Quad("stone", f0, a0, b0, f1, Vector2.zero, new Vector2(0, (floorY - foot) / 2f), new Vector2(D / 2f, (floorY - foot) / 2f), new Vector2(D / 2f, 0));
                buf.QuadR("stone", f0, a0, b0, f1, Vector2.zero, new Vector2(0, (floorY - foot) / 2f), new Vector2(D / 2f, (floorY - foot) / 2f), new Vector2(D / 2f, 0));
                int ci = cv.Count; cv.Add(f0); cv.Add(a1); cv.Add(b1); cv.Add(f1); ct.Add(ci); ct.Add(ci + 2); ct.Add(ci + 1); ct.Add(ci); ct.Add(ci + 3); ct.Add(ci + 2);
            }
            // the back wall's footing and collider
            {
                Vector3 f0 = new Vector3(A.x, foot, A.z) + outN * 0.06f, f1 = new Vector3(C.x, foot, C.z) + outN * 0.06f;
                buf.Quad("stone", f0, new Vector3(A.x, floorY, A.z) + outN * 0.06f, new Vector3(C.x, floorY, C.z) + outN * 0.06f, f1,
                         Vector2.zero, new Vector2(0, (floorY - foot) / 2f), new Vector2(L / 2f, (floorY - foot) / 2f), new Vector2(L / 2f, 0));
                int ci = cv.Count; cv.Add(new Vector3(A.x, foot, A.z)); cv.Add(new Vector3(A.x, yO, A.z)); cv.Add(new Vector3(C.x, yO, C.z)); cv.Add(new Vector3(C.x, foot, C.z));
                ct.Add(ci); ct.Add(ci + 2); ct.Add(ci + 1); ct.Add(ci); ct.Add(ci + 3); ct.Add(ci + 2);
            }
            // the shed roof, 0.3 m past the ends and 0.4 m past the back wall, both faces; fascia and gutter at its low edge
            float ov = 0.4f, yOv = yO - ov * pitchK;
            Vector3 r0 = Pt(ua - 0.3f, wH, yH + 0.06f), r1 = Pt(ub + 0.3f, wH, yH + 0.06f), r2 = Pt(ub + 0.3f, wO + sgn * ov, yOv + 0.06f), r3 = Pt(ua - 0.3f, wO + sgn * ov, yOv + 0.06f);
            float tile = roofMat == "shingle" || roofMat == "tilered" ? 3f : 2.5f, run = Vector3.Distance(r0, r3);
            buf.Quad(roofMat, r0, r1, r2, r3, Vector2.zero, new Vector2((L + 0.6f) / tile, 0), new Vector2((L + 0.6f) / tile, run / tile), new Vector2(0, run / tile));
            buf.QuadR(roofMat, r0, r1, r2, r3, Vector2.zero, new Vector2((L + 0.6f) / tile, 0), new Vector2((L + 0.6f) / tile, run / tile), new Vector2(0, run / tile));
            Town3EdgeBoard(buf, st.trim, r3, r2, outN, 0.18f, 0.03f);
            Town3EdgeBoard(buf, "downspout", r3 + ax * 0.02f, r2 - ax * 0.02f, outN, 0.10f, 0.11f, 0.07f);
            t3Wings++;
            return true;
        }

        static string Town3Summary() =>
            $"TOWN 3 (PSX_STAGETOWN3): {t3Split} shop rows split into {t3Bays} bays ({t3Party} walls between bays), {t3FalseFronts} false fronts, " +
            $"{t3GableWins} gable / front / dormer windows, {t3Rails} porch railings, {t3Steps} porch steps, {t3Pilasters} pilasters; round 2: " +
            $"{t3PartyWin} walls over a lower neighbour with windows, {t3Awnings} awning shops, {t3Piers} stone piers, {t3Dormers} dormers, {t3StoneChim} outside stone chimneys, {t3Wings} rear wings, {t3PackWalls} walls in the pack's weathered plank (pack {(t3PackState == 1 ? "used" : "NOT staged")}).";
    }
}
