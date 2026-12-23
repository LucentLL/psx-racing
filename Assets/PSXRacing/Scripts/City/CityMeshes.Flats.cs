using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// BLOCKS OF FLATS (SMALL BUILDINGS 11, 2026-12-22; agent BLDGCLT; after the owner's street-level photos of six complexes). Two parts:
    ///
    /// 1. THE LOOK, for the blocks letter f finds (CityMeshes.Feet.cs) and those of letter a. Charlotte's garden apartments stand in complexes:
    ///    every block of one has the same walls, colour and roof, the next complex has others. A complex = the blocks within
    ///    <see cref="FlatsLinkM"/> of each other; it draws once: lap siding, siding over a brick ground storey, or brick all the way up; one
    ///    siding colour, one brick, one roof. Two storeys and more under a low pitched roof (eave at <see cref="FlatsEave"/> of the height),
    ///    as many whole storeys as the height holds, and a door only under each stair gable, not one a unit.
    /// 2. THE MISSING BLOCKS, PSX_CITY_SMALLBLDG3 letter a: the footprint export leaves an untagged building of 250 to 500 m2 out, so whole
    ///    complexes stood empty by the road. charlotte_flats.txt (tools/city/flats.py: which, and what they must keep clear of) is read after
    ///    the shipped footprints, so every other building keeps its number; the generated houses, trees, lamps, lot entrances and far copies ask
    ///    the map for its buildings and make room by themselves.
    /// With both letters off no footprint is a block of flats and nothing here runs.
    /// </summary>
    public static partial class CityMeshes
    {
        public static bool SmallBldg3Flats = Sb3Letter('a');
        public const string FlatsResName = "charlotte_flats";
        const float FlatsLinkM = 75f, FlatsEave = 0.80f;
        const byte FlatSiding = 1, FlatBase = 2, FlatBrick = 3;
        /// <summary>The footprint being drawn when it is a block of flats, else null.</summary>
        static CityMap.Footprint flatNow;
        static CityMap flatsMap;
        /// <summary>The first footprint of letter a in the last map read (-1: none).</summary>
        public static int FlatsFirst = -1;
        public static string FlatsReportText = "";

        static int FlatsStoreys(float h) => h < 4.95f ? 1 : Mathf.Clamp(Mathf.RoundToInt(h / 3.4f), 2, 4);

        /// <summary>Footprint <paramref name="f"/> is a block of flats: a pitched-roofed walk-up, never lower than its storeys need.</summary>
        static void FlatsMark(CityMap.Footprint f)
        {
            f.style = 3; f.flats = FlatSiding;
            int n = FlatsStoreys(f.h);
            f.h = Mathf.Max(f.h, n * 2.5f / FlatsEave + 0.05f);
        }

        /// <summary>Letter a: the shipped footprints with the missing blocks after them (CityMap.ParseFootprints' caller).</summary>
        public static CityMap.Footprint[] FlatsAppend(CityMap.Footprint[] shipped)
        {
            FlatsFirst = -1;
            if (!SmallBldg3Flats || shipped == null) return shipped;
            var ta = Resources.Load<TextAsset>(FlatsResName);
            if (ta == null) { Debug.LogError("[City] letter a: " + FlatsResName + ".txt is not in Resources (tools/city/flats.py)"); return shipped; }
            var all = new List<CityMap.Footprint>(shipped);
            foreach (string line in ta.text.Split('\n'))
            {
                if (line.Length < 2 || line[0] != 'F') continue;
                var w = line.Trim().Split(' ');
                if (w.Length < 5) continue;
                var f = new CityMap.Footprint { h = float.Parse(w[1], CultureInfo.InvariantCulture), pts = new Vector2[w.Length - 2], noSwap = true };
                for (int i = 2; i < w.Length; i++)
                {
                    int c = w[i].IndexOf(',');
                    f.pts[i - 2] = new Vector2(float.Parse(w[i].Substring(0, c), CultureInfo.InvariantCulture), float.Parse(w[i].Substring(c + 1), CultureInfo.InvariantCulture)) * CityMap.LayoutScale;
                }
                FlatsMark(f);
                CityMap.BoxOf(f);
                all.Add(f);
            }
            FlatsFirst = shipped.Length;
            Resources.UnloadAsset(ta);
            return all.ToArray();
        }

        /// <summary>Once a map, after FeetApply (CityBuildings.Precompute): the complexes and what each one's walls are.</summary>
        public static void FlatsApply(CityMap map)
        {
            if ((!SmallBldg3Feet && !SmallBldg3Flats) || flatsMap == map) return;
            flatsMap = map; flatNow = null;
            var fs = map.footprints;
            var ids = new List<int>();
            for (int i = 0; i < fs.Length; i++) if (fs[i].flats != 0) ids.Add(i);
            var root = new int[ids.Count];
            var cells = new Dictionary<long, List<int>>();
            int Find(int i) { while (root[i] != i) i = root[i] = root[root[i]]; return i; }
            for (int i = 0; i < ids.Count; i++)
            {
                root[i] = i;
                var p = fs[ids[i]].centre;
                int cx = Mathf.FloorToInt(p.x / FlatsLinkM), cz = Mathf.FloorToInt(p.y / FlatsLinkM);
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                        if (cells.TryGetValue(((long)(cx + dx) << 32) ^ (uint)(cz + dz), out var l))
                            foreach (int j in l)
                                if ((fs[ids[j]].centre - p).sqrMagnitude < FlatsLinkM * FlatsLinkM)
                                {
                                    int a = Find(i), b = Find(j);
                                    if (a != b) root[Mathf.Max(a, b)] = Mathf.Min(a, b);   // (the complex's lowest number names it)
                                }
                long k = ((long)cx << 32) ^ (uint)cz;
                if (!cells.TryGetValue(k, out var own)) cells[k] = own = new List<int>();
                own.Add(i);
            }
            var n = new int[4]; int complexes = 0;
            for (int i = 0; i < ids.Count; i++)
            {
                var f = fs[ids[i]];
                int r = Find(i);
                if (r == i) complexes++;
                f.flatsAt = fs[ids[r]].centre;
                uint h = LrHash(f.flatsAt, 41) % 100u;
                f.flats = h < 34u ? FlatSiding : h < 68u ? FlatBase : FlatBrick;
                n[f.flats]++;
            }
            FlatsReportText = $"flats: {ids.Count} walk-up blocks in {complexes} complexes ({n[FlatSiding]} siding, {n[FlatBase]} siding over brick, {n[FlatBrick]} brick); " +
                              $"{(FlatsFirst < 0 ? 0 : fs.Length - FlatsFirst)} of them the export's missing ones";
            Debug.Log("[City] SMALL BUILDINGS 11 " + FlatsReportText);
        }

        /// <summary>The colours an apartment complex is painted: white, cream, sage, grey-blue, light grey, tan (SidingCols).</summary>
        static readonly int[] FlatsPaints = { 0, 1, 3, 4, 5, 6 };

        /// <summary>Is <paramref name="c"/> the block of flats being drawn? Then its complex's siding colour (the far copy of a brick one: brick).</summary>
        static bool FlatsTint(Vector2 c, out Color32 tint)
        {
            tint = default;
            if (flatNow == null || (c - flatNow.centre).sqrMagnitude > 9f) return false;
            var k = skylineBuild && flatNow.flats == FlatBrick ? new Vector3(0.72f, 0.42f, 0.34f) : SidingCols[FlatsPaints[(int)((LrHash(flatNow.flatsAt, 43) >> 5) % (uint)FlatsPaints.Length)]];
            tint = new Color32(TintByte(k.x), TintByte(k.y), TintByte(k.z), 0);
            return true;
        }

        /// <summary>HouseBlockBegin's walls for a block of flats: its complex's, its own whole storeys.</summary>
        static void FlatsBegin(CityMap.Footprint f)
        {
            bool brick = f.flats != FlatSiding;
            houseBrickLook = brick ? HouseBrickLooks[(int)((LrHash(f.flatsAt, 47) >> 3) % (uint)HouseBrickLooks.Length)] : -1;
            houseBrickBase = f.flats == FlatBase;
            houseStoreyM = Mathf.Max(HouseMinStoreyM, FlatsEave * f.h / FlatsStoreys(f.h) - 0.02f);
            if (FlatsTint(f.centre, out var t)) Bucket.Tint = t;
            HouseRoofToneFor(f.flatsAt, EraModern);
        }
    }
}
