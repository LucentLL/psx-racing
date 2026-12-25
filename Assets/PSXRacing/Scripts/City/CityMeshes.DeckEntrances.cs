using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// NOTHING STANDS IN A PARKING DECK'S ENTRANCE (PC143). Of the city's 222 drawn entrances, 13 had a tree or a lamp between the
    /// door and the street (counted with every prop, lamp, sign and tree of the tiles round them; DeckKitSim.Blocked). The doors came
    /// after the planting: nothing told a lamp or a tree that a car turns in there. Each such entrance has its lane kept clear here,
    /// 4.1 m either side of the door's middle from the wall to the curb: a lamp looks for the next free place along its street
    /// (TryLamp), a tree is not planted. A signal pole and a power pole stay where they are (two entrances).
    /// On; PSX_CITY_DECKENTRY=0: as before.
    /// </summary>
    public static partial class CityMeshes
    {
        public static bool DeckEntryOn = System.Environment.GetEnvironmentVariable("PSX_CITY_DECKENTRY") != "0";
        const float DeckEntryHalfM = 4.1f;
        /// <summary>The door's middle on the wall (x, z), metres from the wall to the curb.</summary>
        static readonly float[] deckEntryAt =
        {
            -9057.6f, -4370.4f, 12f,   -2882.3f, 4395.7f, 6f,    -2764.0f, 4187.2f, 12f,   -2739.0f, -1910.4f, 12f,
            -2466.4f, 4779.9f, 3.5f,   -2332.5f, 4893.9f, 3.5f,  -2117.9f, 4562.7f, 7.5f,  -1981.1f, -3842.2f, 12f,
            -1865.0f, 4821.6f, 8f,     -1717.5f, 4299.5f, 9f,    -783.8f, 2694.1f, 13.5f,  7843.3f, 14381.6f, 12f,
            -1931.0f, 4757.5f, 13.5f,    // the door on East 6th Street that decks3-1224 opens (CityDecks.OtherDoors, way 120628264)
        };
        static CityMap deckEntryMap; static Vector2[] deckEntryOut;

        /// <summary>Is the plan point in the lane of one of those entrances, or within <paramref name="pad"/> of it?</summary>
        public static bool AtDeckEntrance(CityMap map, Vector2 p, float pad)
        {
            if (!DeckEntryOn) return false;
            int k = -1;
            for (int i = 0; i < deckEntryAt.Length; i += 3)
                if (Mathf.Abs(p.x - deckEntryAt[i]) < 20f && Mathf.Abs(p.y - deckEntryAt[i + 1]) < 20f) { k = i; break; }
            if (k < 0) return false;
            if (deckEntryMap != map) { deckEntryOut = DeckEntryNormals(map); deckEntryMap = map; }
            var n = deckEntryOut[k / 3]; if (n == default) return false;
            var d = p - new Vector2(deckEntryAt[k], deckEntryAt[k + 1]);
            float o = Vector2.Dot(d, n), s = Vector2.Dot(d, new Vector2(-n.y, n.x));
            return o > -0.5f && o < deckEntryAt[k + 2] + 1f + pad && Mathf.Abs(s) < DeckEntryHalfM + pad;
        }

        /// <summary>Which way each door looks: out of the building's wall it stands in (the nearest wall longer than 7 m).</summary>
        static Vector2[] DeckEntryNormals(CityMap map)
        {
            var r = new Vector2[deckEntryAt.Length / 3]; var best = new float[r.Length]; for (int i = 0; i < best.Length; i++) best[i] = 2.5f;
            foreach (var f in map.footprints)
            {
                if (f == null || f.pts == null || f.pts.Length < 3) continue;
                for (int i = 0; i < r.Length; i++)
                {
                    var w = new Vector2(deckEntryAt[i * 3], deckEntryAt[i * 3 + 1]); if ((f.centre - w).sqrMagnitude > 200f * 200f) continue;
                    for (int k = 0; k < f.pts.Length; k++)
                    {
                        Vector2 a = f.pts[k], b = f.pts[(k + 1) % f.pts.Length]; float d = RoadsideOccupancy.DistToSeg(w, a, b);
                        if (d < best[i] && Vector2.Distance(a, b) > 7f) { best[i] = d; r[i] = new Vector2(b.y - a.y, a.x - b.x).normalized; }
                    }
                }
            }
            return r;
        }

        /// <summary>The trees of a tile that stand in such a lane leave; every other keeps its place.</summary>
        internal static void DropAtDeckEntrances(CityMap map, List<CityTrees.Tree> trees)
        {
            if (DeckEntryOn) trees.RemoveAll(t => AtDeckEntrance(map, new Vector2(t.foot.x, t.foot.z), 0f));
        }
    }
}
