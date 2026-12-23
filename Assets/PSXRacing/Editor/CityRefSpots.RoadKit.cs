using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// LANES-16 (12-23): A ROAD TYPE NEEDS ITS PAINT. The lane plan gives some streets five lanes one way (RoadProfiles.Ow5, Xw5); a kit
    /// made before those rows has no surface for them and CityWorld.MatFor lends them the four-lane one's, whose dashes then stand
    /// beside the lanes. This paints the missing surfaces, makes their materials, writes the city kit and - where the HD sets are in -
    /// their rows in the TextureHDMap. A scene build does the same (EnsureCityKit); a tile bake alone does not.
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunRoadKit   -> city_roadkit.txt at the project's root
    /// </summary>
    public static partial class CityRefSpots
    {
        public static void RunRoadKit()
        {
            int code = 0; var log = new StringBuilder();
            try
            {
                PSXRacingBuilder.EnsureCityTextures();
                var kit = AssetDatabase.LoadAssetAtPath<PSXRacing.City.CityKit>("Assets/PSXRacing/Resources/CityKit.asset"); int none = 0;
                for (int i = 0; i < kit.slots.Length; i++) if (kit.slots[i] == null) { none++; log.AppendLine("  slot " + i + " has no material"); }
                log.AppendLine($"city kit: {kit.slots.Length} slots, {none} without a material");
                log.AppendLine($"HD map: {TextureHDTool.AddMissingRoads(log)} road rows added");
            }
            catch (Exception ex) { log.AppendLine("FAILED " + ex); code = 1; }
            File.WriteAllText(Path.Combine(Directory.GetParent(Application.dataPath).FullName, "city_roadkit.txt"), log.ToString()); Debug.Log("[RoadKit]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
