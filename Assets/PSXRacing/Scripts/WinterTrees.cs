using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// (winter145) THE WINTER CROWNS OF THE BEECHES, near and far, stages and Charlotte. Two of the stages' kinds, half of a mountain
    /// wood, wore a sheet of held brown leaves in winter; the others a "bare" sheet that still had every leaf's outline, half filled,
    /// and read as dark brown leaves a few metres off. Here is what they wear with the LAB row "winterlook": twigs without a leaf
    /// (tools/bare-twigs.py), and far cards drawn from the same mesh in the same twigs (PSXRacingBuilder.EnsureWinterTrees, the tree
    /// match's own bake), so near and far cover the same share of the sky. The stages' small beech (beech_tree_01, one tree in 150)
    /// keeps brown leaves, dull, near and far.
    ///
    /// One small Resources asset, as <see cref="StageBeechLimbs"/>: no stage scene, kit or city tile is built again. It points at store
    /// files and is not in the repo; without it the beeches wear the old twigs, and the held leaves are only dulled (the row says so).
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
        /// <summary>The bare twigs, for a beech without a far card (the saplings).</summary>
        public Material twigs;
        /// <summary>The young red maples, sourwoods and dogwoods without a leaf ("RP_RedMaple_bare145" ..): their own winter sheet holds
        /// five or six brown leaves on every sprig. They are drawn near only, so there is no far card to them.</summary>
        public Material[] saplings = new Material[0];

        static WinterTrees got; static bool looked;
        static WinterTrees Get() { if (!looked || (got == null && !Application.isPlaying)) { looked = true; got = Resources.Load<WinterTrees>(ResourcePath); } return got; }
        /// <summary>For the LAB row: null when the far cards are in this build.</summary>
        public static string Built => Get() != null && got.trees != null && got.trees.Length > 0 ? null : "NO BARE TWIGS (BUILD)";

        public static Material Twigs => Get() != null ? got.twigs : null;
        /// <summary>The bare sprigs for a sapling that wears this winter leaf ("RP_RedMaple_Winter_Matched"), or null.</summary>
        public static Material Sapling(string leaf)
        {
            if (leaf == null || !leaf.StartsWith("RP_") || Get() == null || got.saplings == null) return null;
            foreach (var m in got.saplings)
                if (m != null && leaf.StartsWith(m.name.Substring(0, m.name.Length - Bare.Length) + "_Winter")) return m;
            return null;
        }
        /// <summary>The end of a bare sapling material's name.</summary>
        public const string Bare = "_bare145";
        public static bool IsSapling(Material m) => m != null && m.name.StartsWith("RP_") && m.name.EndsWith(Bare);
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
