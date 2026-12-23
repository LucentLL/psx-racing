using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// THE HEIGHTS THAT ARE FEET (SMALL BUILDINGS 10, 2026-12-22, PSX_CITY_SMALLBLDG3 letter f; agent BLDGCLT). OpenStreetMap's Charlotte
    /// building import wrote whole numbers of feet where OSM's unit is the metre. LowRiseApply mended the sheds, shops and big plain boxes; every
    /// block of flats and every small building outside the landuse zones kept its number as metres: a two-storey garden apartment of 24 feet
    /// stood as a seven-storey brick slab, a 16-foot shop as five storeys (the long flat brick blocks of N Tryon Street and NoDa on the owner's
    /// slides 19 and 21 of 12-22). tools/city/feet.py names them (CityFeet.Data.cs); here each gets its height, and the wall such a building has:
    ///   - tagged a shop, or one storey in a shopping or office parcel: a shop (the strip centre's rules take it from there);
    ///   - a block of flats: a walk-up under a pitched roof, its complex's walls (CityMeshes.Flats.cs); elsewhere the plain brick block (the exporter guessed "shop" for each big building=yes).
    /// A height LowRiseApply already set is left alone, so is all of Uptown inside the loop, every landmark and every building drawn by its parts.
    /// OFF: no footprint is touched.
    /// </summary>
    public static partial class CityMeshes
    {
        public static bool SmallBldg3Feet = Sb3Letter('f');
        const byte FeetPlain = 0, FeetHomes = 1, FeetHouse = 2, FeetBig = 3, FeetShop = 4;
        static CityMap feetMap;
        /// <summary>The last FeetApply's counts (the picture job's log).</summary>
        public static string FeetReportText = "";
        /// <summary>The buildings the last FeetApply lowered by more than 15 m: metres lowered, was, is, plan m2, kind, lat, lon.</summary>
        public static readonly List<string> FeetBigDrops = new List<string>();
        /// <summary>The footprints the last FeetApply changed (Editor/FeetCheck.cs measures some of them as built).</summary>
        public static readonly List<int> FeetSet = new List<int>();

        /// <summary>The correction gives this building its use: remember what its row said before (a row without a look counts for the yard, not for the walls).</summary>
        static void FeetUse(CityMap.Footprint f, int fi, bool has)
        {
            f.feetUse = !has;
            if (!has && lrOf != null && lrOf.TryGetValue(fi, out var old)) f.feetUse0 = old.kind;
        }

        /// <summary>Once a map, after LowRiseApply and before anything else reads a height (CityBuildings.Precompute).</summary>
        public static void FeetApply(CityMap map)
        {
            if (!SmallBldg3Feet || feetMap == map) return;
            feetMap = map; FeetBigDrops.Clear(); FeetSet.Clear();
            var blob = System.Convert.FromBase64String(string.Concat(FeetRows));
            var fs = map.footprints;
            int rows = blob.Length / 10, done = 0, already = 0, uptown = 0, none = 0, shops = 0, flats = 0, plain = 0, houses = 0, towers = 0, walkups = 0;
            var seen = new HashSet<int>();
            float sum0 = 0f, sum1 = 0f;
            for (int r = 0; r < rows; r++)
            {
                int o = r * 10;
                var p = new Vector2(System.BitConverter.ToInt32(blob, o) * 0.1f, System.BitConverter.ToInt32(blob, o + 4) * 0.1f) * CityMap.LayoutScale;
                byte num = blob[o + 8], kind = blob[o + 9];
                int tx = Mathf.FloorToInt(p.x / CityMap.FootCell), tz = Mathf.FloorToInt(p.y / CityMap.FootCell);
                int best = -1; float bestA = float.MaxValue;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        var list = map.FootprintsInTile(tx + dx, tz + dz);
                        if (list == null) continue;
                        foreach (int fi in list)
                        {
                            var g = fs[fi];
                            if (g.pts == null || g.pts.Length < 3 || g.part || g.hidden || g.replaced || g.landmark != 0) continue;
                            float reach = g.hu + g.hv;
                            if ((g.centre - p).sqrMagnitude > reach * reach || !InPoly(g.pts, p)) continue;
                            float a = 4f * g.hu * g.hv;
                            if (a < bestA) { bestA = a; best = fi; }
                        }
                    }
                if (best < 0) { none++; continue; }
                var f = fs[best];
                if (!seen.Add(best)) continue;
                if (Mathf.Abs(f.h - num) > 0.06f) { already++; continue; }   // (LowRiseApply has set it, or another building's number)
                if (CityPoles.Uptown(map, f.centre)) { uptown++; continue; }
                float area = LrArea(f.pts), h1 = Mathf.Max(3.2f, num * 0.3048f);
                sum0 += f.h; sum1 += h1; done++; FeetSet.Add(best);
                if (f.h >= 20f) towers++;
                if (f.h - h1 > 15f) FeetBigDrops.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.0}\t{1:0}\t{2:0.0}\t{3:0}\t{4}\t{5:0.000000}\t{6:0.000000}",
                    f.h - h1, f.h, h1, area, kind == FeetHomes ? "flats" : kind == FeetHouse ? "house" : kind == FeetBig ? "big" : kind == FeetShop ? "shop" : "plain",
                    35.18456015184093 + f.centre.y / 111132.0, -80.81770185962013 + f.centre.x / (111320.0 * System.Math.Cos(35.18456 * System.Math.PI / 180.0))));
                f.feetH0 = f.h; f.h = h1; f.wasStyle = f.style;
                if (f.style == 3) { houses++; continue; }
                bool has = LrInfoOf(best, out var info);
                if (kind == FeetHomes || (has && info.kind == LrHomes))
                {
                    // two and three storeys of flats (the import's median: 24 feet, to the ridge). A walk-up block is the
                    // residential block of CityMeshes.HouseWalls.cs under a pitched roof, its walls its complex's
                    f.style = 2; flats++;
                    if (area >= 150f && area <= 3500f && h1 <= 14f && f.roof == 0 && !f.noSwap) { FlatsMark(f); walkups++; }   // (CityMeshes.Flats.cs)
                    FeetUse(f, best, has); if (!has) lrOf[best] = new LrInfo { kind = LrHomes, flags = LrFHeight | LrFHeightInt, h0 = num, area = area, cls = LcApart };
                    continue;
                }
                if (h1 >= 20f) { plain++; continue; }
                int parcel = ParcelKindOnly(map, f.centre);
                bool shop = kind != FeetBig && h1 <= 9.1f && area >= 150f && (kind == FeetShop || parcel == 2 || (parcel == 1 && h1 <= 7.6f));
                if (shop)
                {
                    shops++; f.style = 4;
                    if (f.h < 5.9f && area >= 250f) f.h = 5.9f + 0.4f * ((LrHash(f.centre, 7) >> 8) & 0xFF) / 255f;   // (the shopfront needs ShopFloorH + 1.5 m)
                    FeetUse(f, best, has); if (!has) lrOf[best] = new LrInfo { kind = LrShop, flags = LrFHeight | LrFHeightInt, h0 = num, area = area, cls = LcStrip };
                }
                else { plain++; f.style = 2; }
            }
            FeetReportText = $"feet: {rows} rows, {done} heights set (mean {sum0 / Mathf.Max(1, done):0.0} -> {sum1 / Mathf.Max(1, done):0.0} m; {towers} stood at 20 m or more): {flats} flats ({walkups} walk-up blocks under a pitched roof), {shops} shops, {houses} houses, {plain} plain; " +
                             $"{already} had another height already, {uptown} inside the Uptown loop, {none} rows with no building of ours";
            Debug.Log("[City] SMALL BUILDINGS 10 " + FeetReportText);
        }
    }
}
