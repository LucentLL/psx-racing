using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// FLATS THE EXPORT TOOK FOR SHOPS (SMALL BUILDINGS 14, agent BLDGCLT, 2026-12-23, letter a). A building OpenStreetMap calls nothing but
    /// building=yes and that is 600 m2 or more became a shop: along Kilborne Drive, Farm Pond Lane and a hundred other roads whole apartment
    /// complexes stood with a black shop front down their long side. charlotte_flatuse.bytes (tools/city/flatuse.py: the land records' answer, one
    /// byte a building) says which of them are flats and which are rows of town houses, and how many storeys they have. Flats become the walk-ups of
    /// CityMeshes.Flats.cs, town houses the siding rows with a door a unit of CityMeshes.HouseParts.cs.
    /// Here too: a walk-up's brick is the houses' brick with house windows cut in it, not the atlas's office wall.
    /// </summary>
    public static partial class CityMeshes
    {
        public const string FlatUseResName = "charlotte_flatuse";
        static CityMap flatUseMap;
        public static string FlatUseReport = "";

        /// <summary>Once a map, after FeetApply and before FlatsApply (CityBuildings.Precompute).</summary>
        public static void FlatUseApply(CityMap map)
        {
            if (!SmallBldg3Flats || flatUseMap == map || lrOf == null) return;
            flatUseMap = map;
            var ta = Resources.Load<TextAsset>(FlatUseResName);
            if (ta == null) { Debug.LogError("[City] letter a: " + FlatUseResName + ".bytes is not in Resources (tools/city/flatuse.py)"); return; }
            var b = ta.bytes; Resources.UnloadAsset(ta);
            if (b.Length < 8 || b[0] != 'F' || b[1] != 'L' || b[2] != 'U' || b[3] != '1') { Debug.LogError("[City] " + FlatUseResName + ".bytes: bad header"); return; }
            int rows = System.BitConverter.ToInt32(b, 4), none = 0, other = 0, flats = 0, town = 0, big = 0;
            var fs = map.footprints;
            for (int r = 0, o = 8; r < rows; r++, o += 10)
            {
                var p = new Vector2(System.BitConverter.ToInt32(b, o) * 0.1f, System.BitConverter.ToInt32(b, o + 4) * 0.1f) * CityMap.LayoutScale;
                int kind = b[o + 8], st = Mathf.Clamp(b[o + 9], 1, 6), best = -1; float bestA = float.MaxValue;
                int tx = Mathf.FloorToInt(p.x / CityMap.FootCell), tz = Mathf.FloorToInt(p.y / CityMap.FootCell);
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
                if (f.style != 4 || f.gable || f.flats != 0 || CityPoles.Uptown(map, f.centre)) { other++; continue; }
                float area = LrArea(f.pts);
                if (f.wasStyle == 255) f.wasStyle = f.style;   // (the streets' kerbs and walks stay; its yard is a home's: a lawn, not a shop's asphalt)
                f.noSwap = true; f.feetUse = false;   // (with letter f on too its yard stayed a shop's)
                lrOf[best] = new LrInfo { kind = LrHomes, flags = LrFHeight, h0 = f.h, area = area, cls = LcApart };
                f.h = st <= 1 ? 4.4f : st * 3.1f + 1.1f;   // (to the ridge: two storeys 7.3 m, three 10.4, as the import's own flats)
                f.style = 2;
                if (f.roof == 0 && f.h <= 14f && kind == 2 && area >= 60f) { f.style = 3; f.h = Mathf.Max(f.h, st >= 3 ? 11.0f : 8.6f); town++; }
                else if (f.roof == 0 && f.h <= 14f && area <= 3500f) { FlatsMark(f); flats++; }
                else big++;
            }
            FlatUseReport = $"flats taken for shops: {rows} rows, {flats} walk-ups, {town} rows of town houses, {big} large blocks; {other} not a shop any more, {none} without a building of ours";
            Debug.Log("[City] SMALL BUILDINGS 14 " + FlatUseReport);
        }

        /// <summary>A walk-up's brick wall (its ground storey, or all of it): the houses' brick, house windows set back in it, a concrete ledge under
        /// the siding. Returns the height it reaches, or <paramref name="y0"/> when it lays none.</summary>
        static float FlatsBrickWall(TileMeshes tm, Vector2 a, Vector2 c, float y0, float y1, Vector2 outward, float floor, int bays, int storeys, float pitch, float winH, float sill, float groundHi)
        {
            if (flatNow == null || !Sb2Here || !SmallBldg3Flats || storeys < 1 || !HmReady()) return y0;
            uint h = LrHash(flatNow.flatsAt, 53);
            int kind = (h & 3u) == 0u ? HmOld : HmNew;
            var pal = kind == HmOld ? HmOldTints : HmNewTints;
            var tint = HmTint(pal[(int)((h >> 7) % (uint)pal.Length)]);
            float top = houseBrickBase && storeys > 1 ? floor + pitch : y1;
            hmAt = houseBrickAt;
            HmWall(tm, kind, tint, a, c, y0, top, outward, floor, bays, houseBrickBase ? 1 : storeys, pitch, winH, sill, groundHi);
            if (top < y1 - 0.01f) HmLedge(tm, a, c, top, outward);
            return top;
        }

        /// <summary>The sidings one complex is painted in, a block each (SidingCols): a neighbourhood is not one colour, and not a paint chart.</summary>
        static readonly int[][] FlatsFamilies = { new[] { 3, 1, 0 }, new[] { 6, 1, 0 }, new[] { 4, 5, 0 }, new[] { 1, 5, 6 }, new[] { 3, 5, 0 }, new[] { 4, 0, 1 } };
        static int FlatsPaintOf(CityMap.Footprint f)
        {
            if (!SmallBldg3Flats) return FlatsPaints[(int)((LrHash(f.flatsAt, 43) >> 5) % (uint)FlatsPaints.Length)];
            var fam = FlatsFamilies[(int)((LrHash(f.flatsAt, 43) >> 5) % (uint)FlatsFamilies.Length)];
            return fam[(int)((LrHash(f.centre, 61) >> 4) % (uint)fam.Length)];
        }
    }
}
