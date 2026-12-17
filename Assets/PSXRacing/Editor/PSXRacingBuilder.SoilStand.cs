using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// A TRUNK'S FOOT IS IN SOIL THAT CAN HOLD IT (trees-1217; the owner's slide 8, Chimney Rock in fall: "I've never
    /// seen red weeds, or whatever this is, and it's floating in the air" - a red maple bush whose trunk hung in front
    /// of a rock cut, its foot halfway down the stone).
    ///
    /// THE CAUSE. PlaceCliffs asked for "bushes and young trees whose crowns hang over the edge" 0.35 m IN FRONT of a
    /// cut's crest, and the ledge plants' fit then moved one that met the rock up to 1.2 m farther toward the road at
    /// the SAME height: in the air. Nothing asked what was under the foot, there or anywhere else.
    ///
    /// THE RULE, for every plant with a trunk on every stage (the ledges' bushes and young beeches, the understory, the
    /// canopy over a rock cut): the ground half a metre round the foot falls away no steeper than about 50 degrees.
    /// A site that fails steps straight out from the road, half a metre at a time, to the first place that passes and
    /// that its own rules allow; none within reach: not planted. Ferns and grass still grow out of the face's cracks.
    /// PSX_SOILSTAND=0: off (a stage scene build).
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        static readonly bool SoilRule = System.Environment.GetEnvironmentVariable("PSX_SOILSTAND") != "0";
        /// <summary>Sites asked, moved to soil, refused (no soil in reach): ledge, understory, canopy.</summary>
        static readonly int[,] soilN = new int[3, 3];

        static string SoilReport()
        {
            string s = $"Soil under every trunk ({(SoilRule ? "on" : "OFF, PSX_SOILSTAND=0")}): ledge bushes and saplings {soilN[0, 0]} asked, {soilN[0, 1]} moved to soil, {soilN[0, 2]} not planted; " +
                       $"understory {soilN[1, 0]} / {soilN[1, 1]} / {soilN[1, 2]}; canopy over a rock cut {soilN[2, 0]} / {soilN[2, 1]} / {soilN[2, 2]}.";
            System.Array.Clear(soilN, 0, soilN.Length);
            return s;
        }

        /// <summary>Does the ground at (x, z) hold a trunk: nothing within <paramref name="r"/> of it lower than a 50-degree
        /// fall. <paramref name="y"/>: the ground there; <paramref name="low"/>: the lowest of it round the foot.</summary>
        static bool SoilHolds(float x, float z, float r, out float y, out float low)
        {
            y = low = 0f;
            if (!StageCorridor(x, z, ForestBand + 10f, out RoadFoot f)) return false;
            y = low = StageStandY(x, z, f);
            bool near = f.d < RoadWidth * 0.5f + 16f;   // (a cut, its top and a fill tail are near the road: past that the lattice is the ground)
            for (int a = 0; a < 8; a++)
            {
                float an = a * Mathf.PI * 0.25f, nx = x + Mathf.Cos(an) * r, nz = z + Mathf.Sin(an) * r;
                float g = near && StageCorridor(nx, nz, ForestBand + 12f, out RoadFoot nf) ? StageStandY(nx, nz, nf) : StageLatticeY(nx, nz);
                low = Mathf.Min(low, g);
            }
            return y - low <= r * 1.2f + 0.1f;
        }

        /// <summary>The site itself if it holds a trunk, else the nearest place straight out from the road that does and that
        /// the plant's own rules allow (<paramref name="baseAt"/>; NaN: not there). False: none within <paramref name="reach"/> m.</summary>
        static bool SoilSpot(int cls, ref float x, ref float z, float r, float reach, System.Func<float, float, float, float> baseAt, float scale,
                             out float y, out float low, out bool moved, bool askFirst = false)
        {
            moved = false;
            soilN[cls, 0]++;
            if (SoilHolds(x, z, r, out y, out low) && !(askFirst && float.IsNaN(baseAt(x, z, scale)))) return true;
            if (StageCorridor(x, z, ForestBand + 10f, out RoadFoot f))
            {
                var dir = OutFromRoad(f, x, z);
                for (float t = 0.5f; t <= reach + 0.01f; t += 0.5f)
                {
                    float nx = x + dir.x * t, nz = z + dir.y * t;
                    if (float.IsNaN(baseAt(nx, nz, scale)) || !SoilHolds(nx, nz, r, out y, out low)) continue;
                    x = nx; z = nz; moved = true; soilN[cls, 1]++;
                    return true;
                }
            }
            soilN[cls, 2]++;
            return false;
        }

        /// <summary>A trunk's base on soil that holds it, or NaN (the ledge plants' fit: a move stays on the ground).</summary>
        static float SoilBaseAt(float x, float z, float s) =>
            !float.IsNaN(UnderBaseAt(x, z, s)) && SoilHolds(x, z, 0.5f, out _, out float low) ? low - 0.06f : float.NaN;
    }
}
