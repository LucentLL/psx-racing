using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// (knock-1226, owner 12-26: "I'm not a fan of these wooden post fences in the mountains. I don't think they are used
    /// well.") THE LAB ROW "nofences", LIVE: the Meadow fence spans (PSXRacingBuilder.Fences: three variants of the stage
    /// forest, 2,216 spans on nine mountain stages, no collider on any) are not drawn; no stage is rebuilt. ON BY DEFAULT since the
    /// before | after sheet of 12-26 (nine places: the edge looks better and nowhere bare); PSX_NOFENCES=0 or the row OFF = as before.
    /// They stand only where the roadside plan calls for no rail (its kind is Open), so nothing is left open at a drop
    /// (Editor/KnockFence.Measure reads the built ground at every span, 12-26: 2,216 of 2,216 read, the rail rule met at none that stands beside its road).
    /// </summary>
    public partial class MeshForest
    {
        static bool fencesGone = System.Environment.GetEnvironmentVariable("PSX_NOFENCES") != "0";
        public static bool FencesGone
        {
            get => fencesGone;
            set { fencesGone = value; foreach (var f in live) if (f != null) f.ApplyFences(); }
        }

        /// <summary>The fence's meshes by their name (Meadow/Fence/wood_fence_type_03_A, B, C).</summary>
        public const string FenceMesh = "wood_fence_type_03";
        public static bool IsFence(Variant v) => v != null && v.lods != null && v.lods.Length > 0 && v.lods[0] != null && v.lods[0].name.StartsWith(FenceMesh);

        float[] fenceD2;

        /// <summary>For the tools: how many fence variants have a reach now (0 with the row on); -1 before the forest is set up.</summary>
        public int FencesInReach()
        {
            if (!inited || variants == null || maxD2 == null) return -1;
            int n = 0; for (int v = 0; v < variants.Length; v++) if (IsFence(variants[v]) && maxD2[v] > 0f) n++;
            return n;
        }

        /// <summary>The fence variants' reach: none while the row is on (the draw lists, the GPU cull and its shadows all ask it).</summary>
        public void ApplyFences()
        {
            if (!inited || variants == null || maxD2 == null) return;
            bool any = false;
            for (int v = 0; v < variants.Length; v++)
            {
                if (!IsFence(variants[v])) continue;
                if (fenceD2 == null) fenceD2 = (float[])maxD2.Clone();
                maxD2[v] = fencesGone ? 0f : fenceD2[v];
                any = true;
            }
            if (!any) return;
            GpuConiferReach();
            lastCam = new Vector3(1e9f, 0f, 0f);   // (the lists of the machines without the GPU path are made again)
        }
    }
}
