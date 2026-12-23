using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEditor;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// Resources/charlotte_keepground.bytes (CityHouses.Keep.cs): the height grid by rail, noise walls and bridges and every street's kerb, as they are
    /// with the building letters off. Two editor starts, after the last change of the roads and before the city bake:
    ///   PSX_CITY_SMALLBLDG3=0   Unity.exe -batchmode -quit -projectPath X -executeMethod PSXRacing.EditorTools.BldgKeepGround.Bake
    ///   (letters on)            Unity.exe -batchmode -quit -projectPath X -executeMethod PSXRacing.EditorTools.CityAudit.LotEntranceBake
    /// It refuses with a letter on (exit 3). In CITYSIM (PSX_SIM_OUT set) it writes the file there.
    /// </summary>
    public static class BldgKeepGround
    {
        public static void Bake()
        {
            string sim = System.Environment.GetEnvironmentVariable("PSX_SIM_OUT"); int code = 0; string line;
            if (CityMeshes.SmallBldg3On || CityMeshes.SmallBldg3StripOn || CityMeshes.SmallBldg3Flats || CityMeshes.SmallBldg3Kinds || CityStations.CanopyOn) { line = "FAILED: a building letter is on; start it with PSX_CITY_SMALLBLDG3=0"; code = 3; }
            else
            {
                var map = CityMap.Get(); CityMeshes.HouseMixPrime(map); var trims = CityMeshes.NodeTrims(map); var proc = CityBuildings.Precompute(map);
                CityHouses.KeepSlabLog = new List<Vector2>();
                var tm = CityMeshes.Build(map, trims, proc, -1, 25);   // (a tile with a line in it: the first one solves the whole net)
                foreach (var q in typeof(CityMeshes.TileMeshes).GetFields()) if (q.FieldType == typeof(Mesh) && q.GetValue(tm) is Mesh m && m != null) Object.DestroyImmediate(m);
                byte[] b = CityHouses.KeepMake(map, out string report); int slab = CityHouses.KeepSlabLog.Count; CityHouses.KeepSlabLog = null;
                string path = string.IsNullOrEmpty(sim) ? "Assets/PSXRacing/Resources/" + CityHouses.KeepResName + ".bytes" : Path.Combine(sim, CityHouses.KeepResName + ".bytes");
                if (slab == 0) { line = "FAILED: no rail station on a car park, the rail was not solved"; code = 2; }
                else { File.WriteAllBytes(path, b); line = $"OK {b.Length} bytes, {report}"; if (string.IsNullOrEmpty(sim)) AssetDatabase.ImportAsset(path); }
            }
            if (code == 0) Debug.Log("[KeepGround] " + line); else Debug.LogError("[KeepGround] " + line);
            System.Console.WriteLine("[KeepGround] " + line);
            if (Application.isBatchMode && string.IsNullOrEmpty(sim)) EditorApplication.Exit(code);
        }
    }
}
