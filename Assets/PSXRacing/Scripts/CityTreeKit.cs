using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// CHARLOTTE'S MESH TREE KIT (2026-11-11): the species the city's mesh trees
    /// are drawn with, from the owner's packs - NatureManufacture Forest (beeches,
    /// small beeches), Meadow (broad poplars, grey willow), Objective Environment
    /// Big Oak and Big Poplar - each with the pack's own LODs and an impostor made
    /// from that model, and per species its crown as a volume (the radius of
    /// every vertex in each of <see cref="Bands"/> height bands) so a tree is
    /// fitted against what stands round it before it is drawn.
    ///
    /// One Resources asset written by the PC scene pass
    /// (PSXRacingBuilder.EnsureCityTreeKit, PSX_PC_CONTENT=1) and deleted by any
    /// other: the web and phone builds carry no store content and keep the cards.
    /// </summary>
    public class CityTreeKit : ScriptableObject
    {
        public const string ResourcePath = "CityTreeKit";
        public const int Bands = 16;   // (round 2: 12 -> 16, a street tree's crown base read finer against the 4.6 m envelope)

        /// <summary>What a species stands for (CityMeshTrees picks by it).</summary>
        public enum Role : byte
        {
            /// <summary>Big Oak: the old city's willow oaks, park and yard hero trees.</summary>
            Oak,
            /// <summary>The Forest beeches: woods, yards, mixed hardwood, creek sycamores.</summary>
            Broad,
            /// <summary>The Meadow poplars: tulip-tree role, and the street trees (clear stem, crown high).</summary>
            Poplar,
            /// <summary>The small beeches: young understory trees.</summary>
            Small,
            /// <summary>Big Poplar (columnar): sparingly.</summary>
            Columnar,
            /// <summary>The grey willow bushes: crape myrtle's multi-stem stand-in.</summary>
            Shrub,
            /// <summary>A Meadow poplar kept in leaf all year, darker: the loblolly pine's stand-in
            /// (no owned pine model).</summary>
            PineStandIn,
            /// <summary>A beech always bare: the dead snags.</summary>
            Snag,
            /// <summary>ROUND 2: a STREET TREE made from an owned model - its crown
            /// narrowed (width scaled apart from height: vase or column) and
            /// limbed up (the lowest branch rings cut, the trunk drawn taller),
            /// as Uptown's grate trees are pruned clear of buses and awnings.</summary>
            Street,
            /// <summary>(trees-1214 round 3) THE OWNED PINE (the Mountain Environment pack's, the stages' white pine): the city's
            /// loblolly, in a kit built with the pack's files staged. Picked by name (CityMeshTrees.gPineReal), never by role.</summary>
            Pine,
        }

        /// <summary>Per variant: the triangles of each mesh level (0-2) at
        /// the kit build (the cost tools read it).</summary>
        public int[] lodTris;

        public MeshForest.Variant[] variants;
        public string[] names;
        public Role[] roles;
        /// <summary>Per variant x <see cref="Bands"/>: the crown's radius (m, at
        /// scale 1) about the trunk in each height band of the model's own height.</summary>
        public float[] crown;
        /// <summary>Per variant: where the leaves begin, as a share of the height.</summary>
        public float[] crownBase;
        /// <summary>ROUND 3 (2026-11-15, "trees don't seem accurate for Charlotte
        /// and are often too tall"): per variant, the CHARLOTTE FORM it is, or 0
        /// (a tree of rounds 1-2). CityMeshTrees picks these by group; their
        /// <see cref="roles"/> entry is the nearest round-2 role, so an older
        /// build reading this kit still stands up.</summary>
        public byte[] group3;
        /// <summary>A street tree as the city prunes one: a clear trunk to the
        /// lane's clearance and a ROUND or BROAD crown on it (grates, median
        /// rows, strip frontages) - a young willow oak, a pear, a maple.</summary>
        public const byte G3Street = 1;
        /// <summary>The old neighbourhoods' willow oak: large, broad, limbed up
        /// high, its canopy over the street.</summary>
        public const byte G3Avenue = 2;
        /// <summary>The loblolly / shortleaf pine's stand-in: a long bare
        /// trunk, the crown in the top two fifths, dark all year.</summary>
        public const byte G3Pine = 3;
        /// <summary>A crape myrtle: the grey willow drawn up into a vase.</summary>
        public const byte G3Myrtle = 4;
        public int Group3(int v) => group3 != null && v < group3.Length ? group3[v] : 0;
        public ComputeShader cull;
        /// <summary>TREE MATCH (2026-11-16): the city's CARD atlas per dress (5; the sixteen cells of
        /// CityTrees.Cells), cut from this kit's own trees in that dress - worn by the tiles' card
        /// meshes and CityFar's far trees in place of the retro billboard atlas while the mesh trees
        /// draw (CityMeshTrees), so a tree's cards and its meshes are the same trees in the same
        /// leaf. Null entries: the retro atlas as before.</summary>
        public Texture2D[] cardAtlas;
        /// <summary>(trees-1214 round 3) The card atlas with the OWNED PINE in its three pine cells, per dress (5); null in a kit
        /// built without the pine's files. Worn by the pine cards of a freeway wood's edge (CityMeshTrees.StandBackdrop).</summary>
        public Texture2D[] cardAtlasWall;
        /// <summary>The MEDIUM level distances (ForestDetailPrefs and PopFix scale
        /// them as the stages').</summary>
        public float lod0To = 65f, lod1To = 140f, meshRange = 240f, farRange = 1200f;

        static CityTreeKit cached;
        static bool tried;
        static ResourceRequest request;

        /// <summary>(skyline 12-24) Ask for the kit ahead, on the loading thread: a second and more of meshes, materials and
        /// textures that <see cref="Get"/> otherwise reads in the frame the first tree stands up in.</summary>
        public static void Request() { if (cached == null && !tried && request == null) request = Resources.LoadAsync<CityTreeKit>(ResourcePath); }
        /// <summary>Asked for and not here yet.</summary>
        public static bool Arriving => request != null && !request.isDone;

        /// <summary>The kit, or null (no PC content in this build).</summary>
        public static CityTreeKit Get()
        {
            if (cached != null || tried) return cached;
            tried = true;
            cached = request != null ? request.asset as CityTreeKit : null;   // (on its way still: this waits for it)
            request = null;
            if (cached == null) cached = Resources.Load<CityTreeKit>(ResourcePath);
            return cached;
        }

        /// <summary>Forget the loaded kit (the editor rewrote it).</summary>
        public static void Reset() { cached = null; tried = false; request = null; }

        public float CrownR(int v, int band) => crown != null && v * Bands + band < crown.Length ? crown[v * Bands + band] : 0f;
    }
}
