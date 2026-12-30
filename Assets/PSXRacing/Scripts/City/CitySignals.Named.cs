using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// (MEDIANS-145) Crossings that carry a full signal in the overhead photo (heads over the road, a stop line on every approach, crosswalks) and in the map only as signalled footways, so that no signal node ever marked them. Counted over
    /// the whole city: the game's 1,163 signals against every signal node and every signalled footway of the map, the differences looked at in the photo. Crossings with a pedestrian signal beside them, where the side street keeps its STOP, are not in here.
    /// Read by everything that asks CitySignals.All: the poles, the stop lines, the traffic, the race cars. PSX_CITY_SIGNAMED=1 (OFF: as PC144).
    /// </summary>
    public static partial class CitySignals
    {
        public static bool NamedOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SIGNAMED") != "0";
        static readonly (int node, float x, float z)[] namedSig =
        {
            (4381, 3824.9f, 15156.7f),    // Mallard Creek Road at Medical Plaza Drive
            (1309, -3575.7f, 3349.4f),    // Camden Road at Park Avenue
            (12849, -3852.7f, 3346.3f),   // South Tryon Street at West Kingston Avenue
        };
        static void NamedSignals(CityMap map, bool[] sig)
        {
            if (!NamedOn) return;
            foreach (var r in namedSig) if (!CityParts.Here(new Vector2(r.x, r.z))) continue; else if (r.node < map.nodes.Length && (map.nodes[r.node] - new Vector2(r.x, r.z)).sqrMagnitude < 4f) sig[r.node] = true; else Debug.LogWarning($"[Signals] named crossing {r.node} is not at ({r.x},{r.z}) on this map: left out");
        }
    }
}
