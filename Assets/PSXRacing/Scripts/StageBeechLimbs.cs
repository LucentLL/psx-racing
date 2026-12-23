using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE STAGES' SCANNED BEECHES WITH BARK ALL THE WAY UP (2026-12-23; the coordinator, NC 226A 7,868 m and Blowing
    /// Rock: "a tree trunk changes from bark to plain dark grey in a hard horizontal line, about 2 to 3 m up").
    ///
    /// Four of the Forest pack's canopy beeches (02, 03, 06, 07) wear a scan of a real trunk's foot; above it the
    /// pack's own UVs are folded into one sliver of that sheet, so the trunk ran on in one flat grey. The city's kit
    /// was cured on 12-19 (PSXRacingBuilder.CTSplitFolded: those triangles go to a slot of their own in the pack's
    /// tiling beech bark, tinted to the scan); the stages' forests kept the pack's meshes.
    ///
    /// The same cut of the same four trees, in one small Resources asset (PSXRacingBuilder.EnsureStageBeechLimbs, made
    /// with the city's tree kit on a PC content pass or by its own batch entry). A stage's forest swaps them in when it
    /// starts (MeshForest.Init), so a stage scene that was built with the pack's meshes needs no new build.
    /// PSX_STAGE_LIMBS=0: the pack's meshes, as before.
    /// </summary>
    public class StageBeechLimbs : ScriptableObject
    {
        public const string ResourcePath = "StageBeechLimbs";

        [System.Serializable]
        public class Tree
        {
            /// <summary>The pack mesh it stands in for (its nearest level's name), and how many slots that has.</summary>
            public string pack; public int slots;
            /// <summary>The three mesh levels with the limbs' slot last.</summary>
            public Mesh[] lods = new Mesh[3];
            /// <summary>The limbs' bark.</summary>
            public Material limb;
        }
        public Tree[] trees = new Tree[0];

        public static bool On = System.Environment.GetEnvironmentVariable("PSX_STAGE_LIMBS") != "0";

        /// <summary>A stage's species with the cured beeches in the pack's places (a copy; the scene's list stays).</summary>
        public static MeshForest.Variant[] Swap(MeshForest.Variant[] from)
        {
            if (!On || from == null) return from;
            var all = Resources.Load<StageBeechLimbs>(ResourcePath);
            if (all == null || all.trees == null || all.trees.Length == 0)
            {
                // (the asset is made by an editor step, not kept in the repo: a build without it says so and keeps the pack's trunks)
                foreach (var vr in from)
                    if (vr != null && vr.lods != null && vr.lods.Length > 0 && vr.lods[0] != null && vr.lods[0].name.StartsWith("beech_tree_0") && vr.height > 8f)
                    { Debug.LogWarning("[MeshForest] StageBeechLimbs is not in this build: the scanned beeches are plain grey above the scan (PSXRacingBuilder.BuildStageBeechLimbs, PSX_PC_CONTENT=1)"); break; }
                return from;
            }
            var by = new Dictionary<string, Tree>();
            foreach (var t in all.trees) if (t != null && !string.IsNullOrEmpty(t.pack) && t.limb != null && t.lods != null && t.lods.Length == 3 && t.lods[0] != null) by[t.pack] = t;
            MeshForest.Variant[] mine = null; int n = 0;
            for (int v = 0; v < from.Length; v++)
            {
                var vr = from[v];
                if (vr == null || vr.lods == null || vr.lods.Length < 3 || vr.lods[0] == null || vr.mats == null || !by.TryGetValue(vr.lods[0].name, out var t)) continue;
                if (t.slots != vr.lods[0].subMeshCount || vr.mats.Length != t.slots || vr.leafSub == null || vr.leafSub.Length != t.slots) continue;
                mine ??= (MeshForest.Variant[])from.Clone();
                mine[v] = vr.WithLimbs(t.lods, t.limb); n++;
            }
            if (n > 0) Debug.Log($"[MeshForest] {n} scanned beeches with bark all the way up (StageBeechLimbs)");
            return mine ?? from;
        }
    }
}
