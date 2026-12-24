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
    /// It refuses with a letter on (exit 3) and without the list CityPlan/charlotte_keepcorners.txt (exit 4). In CITYSIM (PSX_SIM_OUT set) it writes the file there.
    /// </summary>
    public static class BldgKeepGround
    {
        /// <summary>The measured list, "M x z" a home driveway's mouth, "C ix iz" a grid corner: PSX_KEEP_CORNERS, else &lt;project&gt;/CityPlan/charlotte_keepcorners.txt.
        /// Missing = an error (PSX_KEEP_NOLIST=1: make the file without it, for the measuring).</summary>
        static bool List(out string why)
        {
            why = null; CityHouses.KeepExtra = null; CityHouses.KeepMouths = null; if (System.Environment.GetEnvironmentVariable("PSX_KEEP_NOLIST") == "1") return true;
            string p = System.Environment.GetEnvironmentVariable("PSX_KEEP_CORNERS"); if (string.IsNullOrEmpty(p)) p = Path.Combine(Path.GetDirectoryName(Application.dataPath), "CityPlan", "charlotte_keepcorners.txt");
            if (!File.Exists(p)) { why = p + " is missing"; return false; }
            var l = new List<Vector2Int>(); var m = new List<Vector2>(); var I = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var s in File.ReadAllLines(p))
            {
                var q = s.Trim().Split(' '); if (q.Length != 3) continue;
                if (q[0] == "C") l.Add(new Vector2Int(int.Parse(q[1], I), int.Parse(q[2], I))); else if (q[0] == "M") m.Add(new Vector2(float.Parse(q[1], I), float.Parse(q[2], I)));
            }
            if (l.Count + m.Count == 0) { why = p + " is empty"; return false; }
            CityHouses.KeepExtra = l; CityHouses.KeepMouths = m; Debug.Log($"[KeepGround] list: {m.Count} driveways, {l.Count} corners"); return true;
        }

        public static void Bake()
        {
            string sim = System.Environment.GetEnvironmentVariable("PSX_SIM_OUT"); int code = 0; string line;
            if (CityMeshes.SmallBldg3On || CityMeshes.SmallBldg3StripOn || CityMeshes.SmallBldg3Flats || CityMeshes.SmallBldg3Kinds || CityStations.CanopyOn) { line = "FAILED: a building letter is on; start it with PSX_CITY_SMALLBLDG3=0"; code = 3; }
            else if (!List(out string why)) { line = "FAILED: " + why; code = 4; }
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
