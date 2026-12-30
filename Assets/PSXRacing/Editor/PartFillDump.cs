using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>(CITY PART 1, 12-30) The whole city's made-up houses written to a file, as they stand with the data that lies here: PSX_FILL_OUT. Made once with the shipped data; citypart.py cuts the finished
    /// places' tiles out of it (Resources/charlotte_fillkeep.bytes), and a second dump with the new data shows that only crossed houses are missing.
    /// -executeMethod PSXRacing.EditorTools.PartFillDump.Run</summary>
    public static class PartFillDump
    {
        public static void Run()
        {
            string file = System.Environment.GetEnvironmentVariable("PSX_FILL_OUT"); var map = CityMap.Get(); CityMeshes.HouseMixPrime(map); var trims = CityMeshes.NodeTrims(map); var proc = CityBuildings.Precompute(map);
            var n = CityHouses.PartDump(map, trims, proc, file); Debug.Log($"[PartFillDump] {file}: {n.tiles} tiles, {n.lots} along the streets, {n.fill} behind them");
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(0);
        }
    }
}
