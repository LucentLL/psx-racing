using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// (winter145) THE WINTER CROWNS OF THREE BEECHES, near and far. The stages' beech_tree_03 and 07, half of a mountain wood,
    /// wore a sheet of held brown leaves in winter and in snow, and their far cards are pictures of that. Here is what they wear
    /// with the LAB row "winterlook": the bare twigs the other beeches wear, and far cards drawn from the same mesh in the same
    /// twigs (PSXRacingBuilder.EnsureWinterTrees, the tree match's own bake), so near and far cover the same share of the sky.
    /// The small beech (beech_tree_01, one tree in 150) keeps its brown leaves, dull, near and far.
    ///
    /// One small Resources asset, as <see cref="StageBeechLimbs"/>: no stage scene is built again. It points at store files and is
    /// not in the repo; without it the beeches are bare near, and their old far cards are only dulled (the row says so).
    /// </summary>
    public class WinterTrees : ScriptableObject
    {
        public const string ResourcePath = "WinterTrees";

        [System.Serializable]
        public class Tree
        {
            /// <summary>The far card's mesh this look belongs to (its name and its size, m): the sheets are cut to its frame.</summary>
            public string card; public Vector3 size;
            /// <summary>What its leaf cards wear, winter and snow; its far card in winter, and in snow.</summary>
            public Material leaf, far, farSnow;
        }
        public Tree[] trees = new Tree[0];

        static WinterTrees got; static bool looked;
        static WinterTrees Get() { if (!looked || (got == null && !Application.isPlaying)) { looked = true; got = Resources.Load<WinterTrees>(ResourcePath); } return got; }
        /// <summary>For the LAB row: null when the far cards are in this build.</summary>
        public static string Built => Get() != null && got.trees != null && got.trees.Length > 0 ? null : "NO FAR TWIGS (BUILD)";

        /// <summary>The winter look of the species with this far card, or null.</summary>
        public static Tree For(Mesh card)
        {
            if (card == null || Get() == null || got.trees == null) return null;
            foreach (var t in got.trees)
                if (t != null && t.card == card.name && t.leaf != null && t.far != null && (card.bounds.size - t.size).sqrMagnitude < 0.01f) return t;
            return null;
        }
    }
}
