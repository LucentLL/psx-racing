using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEditor;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// Resources/charlotte_keepground.bytes (CityHouses.Keep.cs): the height grid by rail, noise walls and bridges as it is with the building letters
    /// off. Run after the last change of the roads and before the city bake:
    ///   Unity.exe -batchmode -quit -projectPath X -executeMethod PSXRacing.EditorTools.BldgKeepGround.Bake
    /// It works with the letters off whatever the default is, then makes the lots' entrances with the default letters (CityAudit.LotEntranceBake): one
    /// editor start for both files. In CITYSIM (PSX_SIM_OUT set) it writes the file there.
    /// </summary>
    public static class BldgKeepGround
    {
        public static void Bake()
        {
            string sim = System.Environment.GetEnvironmentVariable("PSX_SIM_OUT");
            bool h = CityMeshes.SmallBldg3On, s = CityMeshes.SmallBldg3StripOn, l = CityMeshes.SmallBldg3Long, p = CityMeshes.SmallBldg3Patio, f = CityMeshes.SmallBldg3Feet, a = CityMeshes.SmallBldg3Flats, k = CityMeshes.SmallBldg3Kinds, g = CityStations.CanopyOn;
            CityMeshes.SmallBldg3On = CityMeshes.SmallBldg3StripOn = CityMeshes.SmallBldg3Long = CityMeshes.SmallBldg3Patio = CityMeshes.SmallBldg3Feet = CityMeshes.SmallBldg3Flats = CityMeshes.SmallBldg3Kinds = CityStations.CanopyOn = false;
            Reload();
            var map = CityMap.Get(); CityMeshes.HouseMixPrime(map); var trims = CityMeshes.NodeTrims(map); var proc = CityBuildings.Precompute(map);
            CityHouses.KeepSlabLog = new List<Vector2>();
            var tm = CityMeshes.Build(map, trims, proc, -1, 25);   // (a tile with a line in it: the first one solves the whole net)
            foreach (var q in typeof(CityMeshes.TileMeshes).GetFields()) if (q.FieldType == typeof(Mesh) && q.GetValue(tm) is Mesh m && m != null) Object.DestroyImmediate(m);
            byte[] b = CityHouses.KeepMake(map, out string report); int slab = CityHouses.KeepSlabLog.Count; CityHouses.KeepSlabLog = null;
            string path = string.IsNullOrEmpty(sim) ? "Assets/PSXRacing/Resources/" + CityHouses.KeepResName + ".bytes" : Path.Combine(sim, CityHouses.KeepResName + ".bytes");
            File.WriteAllBytes(path, b);
            Debug.Log($"[KeepGround] {path}: {b.Length} bytes, {report}"); System.Console.WriteLine($"[KeepGround] {b.Length} bytes, {report}");
            CityMeshes.SmallBldg3On = h; CityMeshes.SmallBldg3StripOn = s; CityMeshes.SmallBldg3Long = l; CityMeshes.SmallBldg3Patio = p; CityMeshes.SmallBldg3Feet = f; CityMeshes.SmallBldg3Flats = a; CityMeshes.SmallBldg3Kinds = k; CityStations.CanopyOn = g;
            if (!string.IsNullOrEmpty(sim)) return;
            AssetDatabase.ImportAsset(path);
            if (slab == 0) Debug.LogError("[KeepGround] no rail station on a car park: the rail was not solved");
            Reload(); CityAudit.LotEntranceBake();   // (ends the editor in batch mode)
        }

        static void Reload() => typeof(CityMap).GetField("loaded", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.SetValue(null, null);
    }
}
