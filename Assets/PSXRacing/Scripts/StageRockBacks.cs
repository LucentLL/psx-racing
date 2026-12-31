using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE ROCKS IN THE MOUNTAIN ROADS' CUTS HAVE A BACK (owner 12-31, Little Switzerland 1:28: "an issue since rocks were first
    /// implemented, I often see invisible sides of rocks sticking out from the cliff face"). The Meadow pack's scanned cliffs are open
    /// shells: a face and nothing behind it. Where one stands proud of the cut, or turned from it, the driver looks into the side
    /// that is not there. The same meshes with every open rim carried back into the hill and closed, in one Resources asset
    /// (PSXRacingBuilder.EnsureStageRockBacks; built like <see cref="StageBeechLimbs"/>: a stage's forest swaps them in when it starts,
    /// so no stage is built again, no rock moves and none goes). PSX_ROCKBACKS=0: the open shells.
    /// </summary>
    public class StageRockBacks : ScriptableObject
    {
        public const string ResourcePath = "StageRockBacks";
        /// <summary>The pack's mesh and the closed one, level by level.</summary>
        public Mesh[] open = new Mesh[0], closed = new Mesh[0];
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_ROCKBACKS") != "0";

        /// <summary>The pack's shell a closed one was made of (the checks).</summary>
        public static Mesh OpenOf(Mesh closed) { var all = Resources.Load<StageRockBacks>(ResourcePath); int i = all == null ? -1 : System.Array.IndexOf(all.closed, closed); return i >= 0 ? all.open[i] : null; }

        public static MeshForest.Variant[] Swap(MeshForest.Variant[] from)
        {
            if (!On || from == null) return from;
            var all = Resources.Load<StageRockBacks>(ResourcePath); var by = new Dictionary<Mesh, Mesh>();
            if (all != null) for (int i = 0; i < all.open.Length && i < all.closed.Length; i++) if (all.open[i] != null && all.closed[i] != null) by[all.open[i]] = all.closed[i];
            MeshForest.Variant[] mine = null; int n = 0, missed = 0;
            for (int v = 0; v < from.Length; v++)
            {
                var vr = from[v]; if (vr == null || vr.lods == null || vr.lods.Length == 0 || vr.lods[0] == null || !vr.lods[0].name.StartsWith("cliff_", System.StringComparison.Ordinal)) continue;
                if (!by.ContainsKey(vr.lods[0])) { missed++; continue; }
                var lods = (Mesh[])vr.lods.Clone(); for (int l = 0; l < lods.Length; l++) if (lods[l] != null && by.TryGetValue(lods[l], out var m)) lods[l] = m;
                mine ??= (MeshForest.Variant[])from.Clone(); mine[v] = vr.WithLods(lods); n++;
            }
            if (missed > 0) Debug.LogWarning($"[MeshForest] StageRockBacks is not in this build: {missed} kinds of rock are open behind (PSXRacingBuilder.BuildStageRockBacks, PSX_PC_CONTENT=1)");
            else if (n > 0) Debug.Log($"[MeshForest] {n} kinds of rock closed behind (StageRockBacks)");
            return mine ?? from;
        }
    }
}
