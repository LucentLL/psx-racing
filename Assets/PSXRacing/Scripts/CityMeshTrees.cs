using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// CHARLOTTE'S TREES AS MESH TREES (PC profile, 2026-11-11). Owner: "Why are
    /// you still using old tree cards when I've specifically asked to use
    /// Mountain/Meadow dynamic trees, plus free Poplar and Oak from assets."
    ///
    /// The city still plants (or reads off the bake) every tree where it always
    /// did - street trees in their grates, median rows, yards, lots, verges, the
    /// canopy woods and the freeway tree walls (CityTrees) - and the trunk table
    /// still stops the car at each solid one. What changes is how they are
    /// DRAWN: as the owner's pack models through the mountain forest's GPU path
    /// (MeshForest, streamed: MeshForest.Pool.cs), one slot a live tile, with
    /// each model's own LODs and its own impostor at distance. The tile's card
    /// mesh stays as the chunk's cards: drawn only where the slot is not (out
    /// of the wide view cone, past the far range, and until the tile's fit is
    /// done) and still the sun shadow's caster, as on the stages.
    ///
    /// WHICH MODEL: by what the planting chose for the spot (CityTrees.Species,
    /// a street tree's clear stem, a young understory tree) and a hash of the
    /// foot - Big Oak for a share of the old city's willow oaks, the Forest
    /// beeches for woods and mixed hardwood, the Meadow poplars for the
    /// tulip-tree share, small beeches for young trees, grey willow for crape
    /// myrtles, Big Poplar's column at 3% of the hardwoods. Pines have no owned
    /// model: a Meadow poplar kept in leaf all year, darker, stands in.
    /// ROUND 2: every STREET tree is a street form (CityTreeKit.Role.Street:
    /// an owned poplar or beech with its lowest branch rings cut, its trunk
    /// drawn taller and its crown narrowed - vase or column), sized to its
    /// gap; any other tree that meets a wall tries those forms before a
    /// smaller tree, a bush or nothing (round 1 dropped 72% of Uptown's trees).
    ///
    /// NOTHING THROUGH SOLIDS (psx-racing-no-foliage-through-solids): each tree
    /// is tested as a VOLUME - its model's crown radius in twelve height bands,
    /// at the scale it would stand - against the roads' clearance envelope
    /// (nothing within 4.6 m over a pavement, nothing into a deck from below),
    /// building footprints with their roofs (houses with a porch/roof margin),
    /// utility poles, their wires and cobra-heads, signal poles and mast arms,
    /// and every collider standing round it (lamp posts, sign posts, walls,
    /// skybridges). If none fits, the tree is not planted - its trunk leaves
    /// the collider table with it (nothing solid that is not drawn).
    ///
    /// ROUND 2: THE FIT IS SLICED. A tile's frame is queued when it stands up
    /// (its cards and trunks stand as they always did) and fitted a few
    /// milliseconds a frame (<see cref="SliceMs"/>); when it is done its slot
    /// is filled, its cards hand over, and its trunk table is replaced if a
    /// tree moved or went. PSX_CT_SLICE_MS=0: the whole tile in its frame (round 1).
    ///
    /// PSX_CITY_MESHTREES=0: the cards as before. Phones and the web never have
    /// the kit (CityTreeKit is PC content) and keep the cards.
    /// </summary>
    [DefaultExecutionOrder(1400)]
    public partial class CityMeshTrees : MonoBehaviour
    {
        public static bool Enabled = System.Environment.GetEnvironmentVariable("PSX_CITY_MESHTREES") != "0";
        public static CityMeshTrees Instance { get; private set; }
        /// <summary>Cities this run has started mesh trees for (one a level load; the smoke counts the log line).</summary>
        public static int Worlds;

        /// <summary>Milliseconds of fitting a frame may spend (play mode); 0 = a
        /// whole tile in the frame it stands up (round 1).</summary>
        public static float SliceMs = ReadF("PSX_CT_SLICE_MS", 2.5f);
        /// <summary>Slots filled a frame at most (a pool's growth refills every
        /// live tile: spread over frames, cards meanwhile).</summary>
        public static int FillsPerFrame = 4;
        /// <summary>ROUND 1's fit, for the before/after frames: no street forms,
        /// the old collider skip, the old capsule test.</summary>
        public static bool Round1Mode = System.Environment.GetEnvironmentVariable("PSX_CT_ROUND1") == "1";
        /// <summary>THE TREE POP ROUND (2026-11-16, owner since 11-11: tree pop-in
        /// "on every forest setting"): the pool's LOD hand-overs dither over this
        /// share of each level's distance, i.e. at their widest (LOW 46/29/84 m,
        /// MEDIUM 61/34/90 m, HIGH 74/78/135 m), not over the fixed 8/10/13,
        /// 12/16/20 and 18/24/30 m. Same trees, same places, same switch
        /// distances. Providence Rd's visible pop -35/-49/-82 %; the price: on
        /// sparse crowns against the sky the screen-door dots last longer.
        /// PSX_CT_LODFADE=0: the fixed bands as before; a share between 0 and 1
        /// (e.g. 0.35): that share.</summary>
        public static bool LodFade = System.Environment.GetEnvironmentVariable("PSX_CT_LODFADE") != "0";
        public static float LodFadeShare = LodShareOf(ReadF("PSX_CT_LODFADE", 0.6f));
        static float LodShareOf(float s) => s > 0f && s < 1f ? s : 0.6f;

        static float ReadF(string k, float d)
        {
            var s = System.Environment.GetEnvironmentVariable(k);
            return s != null && float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f) ? f : d;
        }

        /// <summary>Plants a slot holds (a tile plants at most CityTrees.MaxPerTile,
        /// plus its street trees).</summary>
        // (trees-1214: with the woods on a tile plants up to CityTrees.WoodsHardCap)
        static int PerSlot => !CityTrees.WoodsOn ? 480 : CityTrees.WoodsStyle >= 2 ? CityTrees.WoodsModelCap + 24 : Mathf.Max(480, CityTrees.WoodsHardCap + 24);

        /// <summary>COST TOOLS (trees-1214): a second pooled forest filled with ANOTHER planting of the live tiles
        /// (the plants given by tile key, <paramref name="perSlot"/> a slot), sharing their card renderers - so an
        /// edit-mode A/B swaps the old planting's forest and the new one's over the same city (SetActive), as
        /// <see cref="TwinForest"/> does for two looks of one planting. The caller owns it and draws one at a time.</summary>
        public MeshForest TwinForestOf(Dictionary<long, List<MeshForest.PoolPlant>> plantsByTile, int perSlot)
        {
            if (forest == null || kit == null || plantsByTile == null) return null;
            float l0 = kit.lod0To, l1 = kit.lod1To, mr = kit.meshRange, fr = kit.farRange;
            if (LodOverride.x > 0f) { l0 = LodOverride.x; l1 = LodOverride.y; mr = LodOverride.z; }
            var twin = MeshForest.CreatePool(null, kit.variants, forest.PoolSlots, perSlot, l0, l1, mr, fr, CityTrees.DressNow, kit.cull,
                                             LodFade ? LodFadeShare : -1f);
            if (twin == null) return null;
            twin.gameObject.name = "CityMeshForest (twin of another planting)";
            foreach (var kv in plantsByTile)
            {
                var plants = kv.Value;
                if (plants == null || plants.Count == 0) continue;
                int tx = (int)(kv.Key >> 24), tz = (int)((kv.Key << 40) >> 40);
                var tile = world.transform.Find("Tile_" + tx + "_" + tz);
                if (tile == null) continue;
                var cardT = tile.Find("Trees");
                var cards = cardT != null ? cardT.GetComponents<Renderer>() : null;
                var c = new Vector3((tx + 0.5f) * CityMeshes.TileSize, 0f, (tz + 0.5f) * CityMeshes.TileSize);
                float lo = float.MaxValue, hi = float.MinValue;
                foreach (var p in plants) { lo = Mathf.Min(lo, p.pos.y); hi = Mathf.Max(hi, p.pos.y + kit.variants[p.variant].height * p.scale); }
                c.y = (lo + hi) * 0.5f;
                float rad = Mathf.Sqrt(2f) * CityMeshes.TileSize * 0.5f + 20f + (hi - lo) * 0.5f;
                if (FillTile(twin, c, rad, cards, plants, null) < 0) break;
            }
            return twin;
        }
        /// <summary>PC: the pool stands at 512 tiles from the start (12-23). A city race's 220 tiles of course and the ring round the car
        /// passed 256 in the owner's own session and in a paused test: the whole forest was made again, and for a moment every tree
        /// showed its far form. The same 512 it grew to; 72 MB more on the graphics card in a small ring. PSX_TREE_POOL=0: as before.</summary>
        static readonly bool WholePool = !Application.isMobilePlatform && System.Environment.GetEnvironmentVariable("PSX_TREE_POOL") != "0";
        const int FirstSlots = 128;   // the baked city's 9 x 9 ring (PlatformProfile.CityRingBaked), its anchors and the tiles leaving

        CityTreeKit kit;
        CityWorld world;
        MeshForest forest;
        readonly Dictionary<long, List<MeshForest.PoolPlant>> plantsOf = new Dictionary<long, List<MeshForest.PoolPlant>>();
        readonly Dictionary<long, int> slotOf = new Dictionary<long, int>();
        readonly Dictionary<long, Transform> tileOf = new Dictionary<long, Transform>();
        readonly List<long> pending = new List<long>();
        readonly Dictionary<long, CityTrees.TreeTile> frames = new Dictionary<long, CityTrees.TreeTile>();
        /// <summary>The tree frame a tile was fitted from (tools: its poles and signals).</summary>
        public CityTrees.TreeTile FrameOf(long key) => frames.TryGetValue(key, out var f) ? f : null;
        public CityWorld World => world;
        public CityTreeKit Kit => kit;
        int[][] byRole;

        /// <summary>A tile's fit in progress (sliced across frames).</summary>
        sealed class Job
        {
            public long key;
            public CityTrees.TreeTile tt;
            public List<CityTrees.Tree> src;
            public int next;
            public List<MeshForest.PoolPlant> plants;
            public List<CityTrees.Tree> keep;
            public int solids;
            public bool changed;
            public double ms;
            public int frames;
            public List<byte> ctx;
            /// <summary>(trees-1214 round 2) The tile's BACKDROP trees: drawn as their cards at every distance, never given to the pool.</summary>
            public List<CityTrees.Tree> cards;
        }
        readonly List<Job> jobs = new List<Job>();
        public int JobsPending => jobs.Count + floorJobs.Count;
        /// <summary>(race-flow 2, 12-13) Tiles fitted whose slot is still to fill (their cards still drawn).</summary>
        public int FillsPending => pending.Count;

        // ---- what the fitting did, since load (the tools print it) ----
        public static int Placed, Grown, Shrunk, Swapped, Dropped, DroppedSolid, Fitted;
        public static int StreetIn, StreetDropped, StreetAsStreetForm, StreetAsShrub, StreetAsOther, NarrowedOther;
        public static readonly int[] RejectBy = new int[6];
        public static readonly string[] RejectNames = { "road envelope", "building", "pole/wire", "signal", "collider", "deck" };
        /// <summary>Dropped trees by the last thing that refused them: [street 0/1][why 0-5, 6 = no size meets the clear stem].</summary>
        public static readonly int[,] DropWhy = new int[2, 7];
        public static readonly List<string> DropSamples = new List<string>();
        public static double FitMs, FitMsMaxFrame, FitMsMaxTile, TreeMsMax;
        /// <summary>Volume tests one tree may take (sizes x species x places) before it
        /// is given up: what bounds a frame's fitting past its budget.</summary>
        public const int MaxTests = 160;
        public static int TestsMax, CappedTrees;
        int tests;
        bool awayKnown;
        double frameSyncMs;
        public static int[] PlacedByRole = new int[16];

        // ---- the per-frame trace (play mode, PSX_CT_TRACE=path or a perf tour) ----
        static System.Text.StringBuilder trace;
        static string tracePath;
        double frameFitMs;
        int frameFills;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook()
        {
            CityWorld.TreeFrameReady -= OnTreeFrame;
            CityWorld.TreeFrameReady += OnTreeFrame;
        }

        /// <summary>This machine draws the city's trees as meshes.</summary>
        public static bool On =>
            Enabled && PlatformProfile.PC && !Application.isMobilePlatform && SystemInfo.supportsComputeShaders &&
            CityTreeKit.Get() != null;

        /// <summary>For an edit-mode tool: hook up to this world now (play mode
        /// does it by itself on the first tree frame).</summary>
        public static CityMeshTrees EnsureFor(CityWorld w)
        {
            Hook();
            if (!On || w == null) return null;
            if (Instance != null && Instance.world == w) return Instance;
            if (Instance != null) DestroyImmediate(Instance.gameObject);
            var go = new GameObject("CityMeshTrees") { hideFlags = HideFlags.DontSave };
            var c = go.AddComponent<CityMeshTrees>();
            c.Setup(w);
            return c.forest != null ? c : null;
        }

        static void OnTreeFrame(long key, CityTrees.TreeTile tt)
        {
            if (tt == null || !On) return;
            // (PC69, owner 11-25: "Why do I still see tree cards (x-shape) on PC") This object is DontSave, so Unity
            // keeps it over a level load, still holding the city that was unloaded: Work() and Flush() stop at
            // world == null and EVERY city after the first of a run kept its card trees (seen on the PC68 exe: no pool
            // line in the log at the second city of a run). A new city takes a new instance and a new pool.
            var w = CityWorld.Active;
            if (Instance == null || (Application.isPlaying && w != null && Instance.world != w))
            {
                if (w == null || !Application.isPlaying) return;
                bool again = Instance != null;
                EnsureFor(w);
                if (Instance == null) return;
                Worlds++;
                Debug.Log("[CityMeshTrees] city " + Worlds + " of this run: mesh trees started" + (again ? " again (the last city's pool is released)" : ""));
            }
            Instance.Queue(key, tt);
        }

        void Setup(CityWorld w)
        {
            Instance = this;
            world = w;
            kit = CityTreeKit.Get();
            int nr = System.Enum.GetValues(typeof(CityTreeKit.Role)).Length;
            var lists = new List<int>[nr];
            for (int r = 0; r < nr; r++) lists[r] = new List<int>();
            // (round 3's Charlotte forms are picked by their group, not by role: the role lists are round 2's own)
            for (int v = 0; v < kit.variants.Length; v++) if (kit.Group3(v) == 0) lists[(int)kit.roles[v]].Add(v);
            byRole = new int[nr][];
            for (int r = 0; r < nr; r++) byRole[r] = lists[r].ToArray();
            Setup3();
            MakeForest(NewTrees ? FirstSlots * (WholePool ? 4 : 2) : FirstSlots);   // (trees-1217: the cards' trees are plants too - grown at once, not in the middle of a drive)
            MatchCards(true);
            string tp = System.Environment.GetEnvironmentVariable("PSX_CT_TRACE");
            if (string.IsNullOrEmpty(tp) && PerfTour.Active)
            {
                string od = System.Environment.GetEnvironmentVariable("PSX_PERFOUT");
                if (!string.IsNullOrEmpty(od)) tp = System.IO.Path.Combine(od, "ctrees_trace.csv");
            }
            if (!string.IsNullOrEmpty(tp) && Application.isPlaying)
            {
                tracePath = tp;
                trace = new System.Text.StringBuilder("frame,time,dt_ms,fit_ms,fills,jobs,live_tiles,slots,slots_used,plants,car_x,car_z,mesh_on,sync_ms\n");
            }
        }

        void MakeForest(int slots)
        {
            if (forest != null)
            {
                // the old forest's slots given back first: each tile's cards stand up again
                foreach (long k in new List<long>(slotOf.Keys)) ReleaseTile(k);
                MeshForest.Retire(forest); forest = null;   // (switched off now, its buffers a few frames later)
            }
            float l0 = kit.lod0To, l1 = kit.lod1To, mr = kit.meshRange, fr = kit.farRange;
            if (LodOverride.x > 0f) { l0 = LodOverride.x; l1 = LodOverride.y; mr = LodOverride.z; }
            SnowHD.LoadTrees(kit.variants);   // (snow 12-21) the city's mesh trees carry snow in the snow dress
            forest = MeshForest.CreatePool(null, kit.variants, slots, PerSlot, l0, l1, mr, fr, CityTrees.DressNow, kit.cull,
                                           LodFade ? LodFadeShare : -1f);
            slotOf.Clear(); moreSlots.Clear();
            if (forest == null) { Debug.LogWarning("[CityMeshTrees] no GPU forest: the city keeps its card trees."); return; }
            foreach (var k in plantsOf.Keys) if (!pending.Contains(k)) pending.Add(k);
        }

        void OnDestroy()
        {
            MatchCards(false);
            ShrubCardsBack();
            MeshForest.Retire(forest); forest = null;
            if (Instance == this) Instance = null;
            WriteTrace();
        }

        // ---- TREE MATCH: the CARDS in the kit's own trees (2026-11-16) ----
        // The tiles' card meshes (shown past the far range, outside the view's cone and
        // until a tile's fit is done) and CityFar's far trees and woods' tint all take
        // the city kit's tree material of the day (CityTrees.MaterialFor). While the
        // mesh trees draw, that material is a copy wearing the tree kit's own card
        // atlas for the dress (CityTreeKit.cardAtlas: the same sixteen cells, the kit's
        // trees in that dress) - so the cards are bare where the meshes are bare and
        // the colours the meshes are. Done here, not in Scripts/City (a change there is
        // a 40-minute tile re-bake): the kit's list entries are swapped for the copies
        // while this component lives, and put back when it goes.
        /// <summary>PSX_TREE_MATCH_CARDS=1: the tiles' cards wear the kit's own trees. DEFAULT OFF (the retro atlas):
        /// MEASURED 2026-11-17 (CityRefSpots.RunTreeCards / TreeMatchAudit.RunStageCards, the trees alone, same eye,
        /// before = PSX_TREE_MATCH=0): the kit's own trees on the cards match the meshes' colour and leaf state, but
        /// the CARD MESHES are the old plantings' - 1/1.3 (Charlotte's tiles) and 1/1.6 (a stage's B cards) of their
        /// mesh trees' height - and the kit's trees are narrower than the retro billboards' round crowns: the cards'
        /// cover fell to 0.3-0.4 of the mesh trees' in winter and 0.4-0.7 in fall (the retro cards: 0.9-1.1). A
        /// sparse far ring and sparse trees in the mirrors, where the owner has asked for full slopes. So OFF until
        /// the cards are baked at their mesh trees' size (a city tile re-bake; a stage scene pass with the B cards
        /// sized from their mesh variant): PSX_TREE_MATCH_CARDS=1 turns them on.</summary>
        // TREE-COST ROUND (2026-11-17): DEFAULT ON with MeshForest.MatchCardsOn (the same switch). The tiles' cards
        // are seen only out of the view's cone (the city camera's far plane is the ring's edge, 1012 m), where the
        // pool's trees within 1.2 km now draw their own far cards for the mirrors (MeshForest.OtherRangeM); what is
        // left in cards - CityFar's far woods past the plane, a tile before its fit - wears the kit's own trees, so
        // the far woods are bare in winter. MEASURED in the mirror (Charlotte arterial, cards / the trees' own far
        // cards): cover 0.94 winter, 0.97 fall.
        public static bool CardAtlas = System.Environment.GetEnvironmentVariable("PSX_TREE_MATCH_CARDS") == "1";
        /// <summary>Tools: the cards' kit atlas on or off now (CardAtlas for this component's life).</summary>
        public void SetCardAtlas(bool on)
        {
            MatchCards(false);
            bool keep = CardAtlas;
            CardAtlas = on;
            if (on) MatchCards(true);
            CardAtlas = keep;
        }
        /// <summary>The cards' light normal (PSX/Lit _PSXCrownCard): a share of the direction to the eye, and up.</summary>
        public static Vector2 CardLight = new Vector2(ReadF("PSX_TM_CARDN", 0.32f), ReadF("PSX_TM_CARDUP", 0.4f));
        /// <summary>The tile cards' albedo gain over the kit atlas: MEASURED (cardsA, 2026-11-17: Charlotte arterial from
        /// 60 m, the foliage's mean luma, mesh trees / cards: 0.78 in winter, 0.75 in fall).</summary>
        public static float CardGain = ReadF("PSX_TM_CARDGAIN", 0.77f);
        Material[] cardWas, cardMine;
        public bool CardsMatched => cardMine != null;

        void MatchCards(bool on)
        {
            var ck = CityKit.Get();
            if (!on)
            {
                bool had = cardMine != null;
                if (cardWas != null && ck != null && ck.trees != null)
                    for (int d = 0; d < cardWas.Length && d < ck.trees.Length; d++)
                        if (cardMine != null && ck.trees[d] == cardMine[d]) ck.trees[d] = cardWas[d];
                if (cardMine != null)
                    foreach (var m in cardMine) if (m != null) { if (Application.isPlaying) Destroy(m); else DestroyImmediate(m); }
                cardWas = cardMine = null;
                if (had && world != null) world.Redress();
                return;
            }
            if (!MeshForest.TreeMatch || !CardAtlas || forest == null || ck == null || ck.trees == null || kit.cardAtlas == null) return;
            cardWas = (Material[])ck.trees.Clone();
            cardMine = new Material[ck.trees.Length];
            int n = 0;
            for (int d = 0; d < ck.trees.Length && d < kit.cardAtlas.Length; d++)
            {
                if (ck.trees[d] == null || kit.cardAtlas[d] == null) continue;
                var m = new Material(ck.trees[d]) { name = ck.trees[d].name + " (tree match)", hideFlags = HideFlags.DontSave };
                m.mainTexture = kit.cardAtlas[d];
                // (the gain on the colour only: the alpha is the cut's - a Color x float scaled it too and thinned the cards)
                var c0 = ck.trees[d].color;
                m.color = new Color(c0.r * CardGain, c0.g * CardGain, c0.b * CardGain, c0.a);
                m.SetVector("_PSXCrownCard", new Vector4(CardLight.x, CardLight.y, 0f, 0f));
                PSXTexDecode.Stamp(m);
                cardMine[d] = m;
                // (the view only: the tiles' cards are the canopy's shadow stand-ins - it stays the one it was)
                SunShadows.CastLike(m, ck.trees[d]);
                ck.trees[d] = m;
                n++;
            }
            if (n == 0) { cardWas = cardMine = null; return; }
            // (the tiles stood up before this component started - the first ring, whose StandTreesNow
            // brought it to life - took the kit's material as it was then: put the copies on them too.
            // The pooled forest holds each tile's cards hidden or shown every frame, as before.)
            if (world != null) world.Redress();
            Debug.Log($"[CityMeshTrees] tree match: the city's tree cards wear the kit's own trees in {n} dresses (PSX_TREE_MATCH_CARDS=0: the retro atlas)");
        }

        void OnApplicationQuit() => WriteTrace();

        static bool traceStarted;
        /// <summary>The trace so far appended to its file (every few seconds:
        /// a tour may end the editor without a quit message).</summary>
        static void WriteTrace()
        {
            if (trace == null || string.IsNullOrEmpty(tracePath) || trace.Length == 0) return;
            try
            {
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(tracePath));
                if (!traceStarted) System.IO.File.WriteAllText(tracePath, trace.ToString());
                else System.IO.File.AppendAllText(tracePath, trace.ToString());
                traceStarted = true;
                trace.Clear();
            }
            catch (System.Exception e) { Debug.Log("[CityMeshTrees] trace write failed: " + e.Message); }
        }

        /// <summary>PSX_CT_FLIP=seconds: F8's A/B flipped on a timer (a tour's
        /// pictures show both).</summary>
        static readonly float FlipEvery = ReadF("PSX_CT_FLIP", 0f);
        float nextFlip = -1f;

        void LateUpdate()
        {
            // (PC69) the city this instance drew was unloaded: go with it, or the pool's culling and draws run on in
            // the next level (OnDestroy releases the pool)
            // (12-23: the forest off at once, or it draws the gone city's trees once more in this very frame)
            if (Application.isPlaying && world == null) { MeshForest.Retire(forest); forest = null; Destroy(gameObject); return; }
            Work(SliceMs > 0f ? SliceMs : float.MaxValue);
            FloorWork(SliceMs <= 0f ? float.MaxValue : RaceFlow.Covering ? 6f : FloorMs);   // (behind the loading screen no frame is seen)
            Flush(FillsPerFrame);
            if (frameFitMs > FitMsMaxFrame) FitMsMaxFrame = frameFitMs;
            if (FlipEvery > 0f && Application.isPlaying)
            {
                if (nextFlip < 0f) nextFlip = Time.realtimeSinceStartup + FlipEvery;
                else if (Time.realtimeSinceStartup > nextFlip)
                {
                    nextFlip = Time.realtimeSinceStartup + FlipEvery;
                    MeshForest.MeshTreesOn = !MeshForest.MeshTreesOn;
                    Debug.Log("[CityMeshTrees] F8 flip: mesh trees " + (MeshForest.MeshTreesOn ? "ON" : "OFF (cards)") + " at frame " + Time.frameCount);
                }
            }
            if (trace != null)
            {
                var car = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
                trace.Append(Time.frameCount).Append(',').Append(Time.realtimeSinceStartup.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)).Append(',')
                     .Append((Time.unscaledDeltaTime * 1000f).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)).Append(',')
                     .Append(frameFitMs.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)).Append(',')
                     .Append(frameFills).Append(',').Append(jobs.Count).Append(',').Append(slotOf.Count).Append(',')
                     .Append(forest != null ? forest.PoolSlots : 0).Append(',').Append(forest != null ? forest.PoolUsed : 0).Append(',')
                     .Append(LivePlants()).Append(',').Append(car.x.ToString("0", System.Globalization.CultureInfo.InvariantCulture)).Append(',')
                     .Append(car.z.ToString("0", System.Globalization.CultureInfo.InvariantCulture)).Append(',').Append(MeshForest.MeshTreesOn ? 1 : 0).Append(',').Append(frameSyncMs.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
                if (Time.frameCount % 300 == 0) WriteTrace();
            }
            // (reset after the record: an unsliced fit runs in the city's own update, before this)
            frameFitMs = 0; frameFills = 0; frameSyncMs = 0;
        }

        /// <summary>A tile's tree frame stood up: its fit queued (or, unsliced,
        /// done now - before the frame stands up, as round 1 did).</summary>
        public void Queue(long key, CityTrees.TreeTile tt)
        {
            for (int i = jobs.Count - 1; i >= 0; i--) if (jobs[i].key == key) jobs.RemoveAt(i);
            var job = new Job
            {
                key = key, tt = tt, src = new List<CityTrees.Tree>(tt.trees),
                plants = new List<MeshForest.PoolPlant>(tt.trees.Count), keep = new List<CityTrees.Tree>(tt.trees.Count),
            };
            frames[key] = tt;
            // unsliced (round 1, play mode): the whole tile now, before it stands up. An
            // edit-mode tool queues it like play mode and Flush() fits it after the
            // stand-up: the tile's sign posts and lamps are colliders by then (the
            // audit's one tree through a CityPost was fitted before its post stood)
            if (SliceMs <= 0f && Application.isPlaying)
            {
                Step(job, float.MaxValue);
                Finish(job, false);
                return;
            }
            jobs.Add(job);
        }

        /// <summary>Fit queued tiles for up to <paramref name="budgetMs"/>.</summary>
        void Work(float budgetMs)
        {
            if (jobs.Count == 0 || world == null) return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            // the physics scene brought up to date once a frame (a tile that just stood
            // up dirties thousands of transforms: its cost is the stand-up's, timed apart)
            Physics.SyncTransforms();
            double sync = clock.Elapsed.TotalMilliseconds;
            frameSyncMs += sync;
            clock.Restart();
            while (jobs.Count > 0 && clock.Elapsed.TotalMilliseconds < budgetMs)
            {
                var job = jobs[0];
                if (!TileAlive(job.key)) { jobs.RemoveAt(0); frames.Remove(job.key); continue; }
                Step(job, budgetMs - (float)clock.Elapsed.TotalMilliseconds);
                if (job.next >= job.src.Count) { jobs.RemoveAt(0); Finish(job, true); }
            }
        }

        bool TileAlive(long key)
        {
            int tx = (int)(key >> 24), tz = (int)((key << 40) >> 40);
            return world != null && world.transform.Find("Tile_" + tx + "_" + tz) != null;
        }

        /// <summary>Fit trees of a job until done or out of time.</summary>
        void Step(Job job, float budgetMs)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var map = world.Map;
            if (!Application.isPlaying || SliceMs <= 0f) Physics.SyncTransforms();
            TileBuildings(job.tt.tx, job.tt.tz);
            job.frames++;
            while (job.next < job.src.Count)
            {
                // (a frame's budget half gone: the next tree waits - one tree is at most MaxTests tests)
                if (budgetMs < float.MaxValue && clock.Elapsed.TotalMilliseconds > budgetMs * 0.6f && job.next > 0) break;
                var t = job.src[job.next++];
                // (trees-1214 round 2) a BACKDROP tree is its card at every distance: never a model, never in the pool
                // (trees-1217: only without the row models - NewTrees; a tree deep in a wood takes the short fit)
                if (CityTrees.IsCard(t) && !NewTrees) { (job.cards ??= new List<CityTrees.Tree>()).Add(t); if (t.solid) job.solids++; continue; }
                if (t.street) StreetIn++;
                var tc = System.Diagnostics.Stopwatch.StartNew();
                tests = 0;
                bool ok = t.stem == CityTrees.StemCard && t.road >= RoadsideOccupancy.NearReachM - 0.01f ? TryDeep(job.tt, t, out var p) : TryTree(map, job.tt, t, out p);
                double tms = tc.Elapsed.TotalMilliseconds;
                if (tms > TreeMsMax) TreeMsMax = tms;
                if (tests > TestsMax) TestsMax = tests;
                if (ok)
                {
                    job.plants.Add(p);
                    if (RecordSites) (job.ctx ??= new List<byte>()).Add((byte)(Round3 && round3Ready ? lastSite : SiteLate(job.tt, t)).ctx);
                    var kt = t; kt.foot = p.pos;
                    if ((p.pos - t.foot).sqrMagnitude > 1e-4f) job.changed = true;
                    // ROUND 3: a tree drawn as a small ornamental has a stem a hand or two thick: it breaks away (Q15)
                    if (Round3 && round3Ready && kt.solid)
                    {
                        float drawn = kit.variants[p.variant].height * p.scale;
                        if (drawn < BreakawayUnderM) { kt.solid = false; job.changed = true; Softened++; }
                        else
                        {
                            // the trunk's collider as thick as the tree drawn: the card's trunk was sized for a taller tree
                            float rr = Mathf.Clamp(t.r * drawn / Mathf.Max(1f, t.h * (t.stem > 0f ? 1.1f : 1.3f)), TreeTrunks.MinRadius, Mathf.Max(TreeTrunks.MinRadius, t.r));
                            if (rr < kt.r - 0.02f) { kt.r = rr; job.changed = true; }
                        }
                    }
                    job.keep.Add(kt);
                    if (kt.solid) job.solids++;
                    Placed++;
                    var role = kit.roles[p.variant];
                    PlacedByRole[(int)role]++;
                    if (t.street)
                    {
                        if (role == CityTreeKit.Role.Street) StreetAsStreetForm++;
                        else if (role == CityTreeKit.Role.Shrub) StreetAsShrub++;
                        else StreetAsOther++;
                    }
                    else if (role == CityTreeKit.Role.Street) NarrowedOther++;
                }
                else
                {
                    job.changed = true;
                    Dropped++; if (t.solid) DroppedSolid++;
                    if (t.street) StreetDropped++;
                    int why = lastWhy >= 0 ? lastWhy : 6;
                    DropWhy[t.street ? 1 : 0, why]++;
                    if (t.street && DropSamples.Count < 60)
                    {
                        // where a grate tree stands against its road: off the pavement's edge by (negative: on it)
                        float off = 99f; string rn = "";
                        foreach (var r in roads) { float d = SegDist(new Vector2(t.foot.x, t.foot.z), r.a, r.b) - (r.hw - 0.3f); if (d < off) { off = d; rn = $"w {2f * (r.hw - 0.3f):0.0} m, y {r.y - t.foot.y:+0.0;-0.0}"; } }
                        DropSamples.Add($"  grate {off:0.00} m off the nearest pavement ({rn})");
                    }
                    if (DropSamples.Count < 60)
                        DropSamples.Add($"{(t.street ? "STREET" : t.species.ToString())} h{t.h:0.0} at ({t.foot.x:0.0}, {t.foot.y:0.0}, {t.foot.z:0.0}): {(why < 6 ? RejectNames[why] : "no size meets the clear stem")}{(lastHit != null && why == 4 ? " (" + lastHit + ")" : "")}");
                }
                if (clock.Elapsed.TotalMilliseconds >= budgetMs) break;
            }
            double ms = clock.Elapsed.TotalMilliseconds;
            job.ms += ms; FitMs += ms; frameFitMs += ms;
        }

        /// <summary>A tile's fit done: its frame rewritten (trees that went,
        /// trees that moved), its trunks replaced if it already stood, its
        /// plants queued for a slot.</summary>
        void Finish(Job job, bool stood)
        {
            var tt = job.tt;
            tt.trees.Clear();
            tt.trees.AddRange(job.keep);
            // (the backdrop trees after the models: a tile's plants and its first trees stay index for index)
            if (job.cards != null) tt.trees.AddRange(job.cards);
            StandBackdrop(job.key, tt.tx, tt.tz, job.cards, job.keep);
            if (NewTrees) AddBrush(job);
            int oldSolids = tt.solids;
            tt.solids = job.solids;
            if (stood && (job.changed || oldSolids != job.solids) && world.Trunks != null && TileAlive(job.key))
                world.Trunks.AddTable(job.key, tt.Trunks());
            plantsOf[job.key] = job.plants;
            if (job.ctx != null) ctxOf[job.key] = job.ctx; else ctxOf.Remove(job.key);
            if (!pending.Contains(job.key)) pending.Add(job.key);
            Fitted++;
            if (job.ms > FitMsMaxTile) FitMsMaxTile = job.ms;
        }

        /// <summary>Tiles given back, tiles stood up: the pool kept in step
        /// with the live city (every frame; an edit-mode tool calls it itself,
        /// which also finishes every fit still queued).</summary>
        public void Flush() { Work(float.MaxValue); FloorMissing(int.MaxValue); FloorWork(float.MaxValue); Flush(int.MaxValue); }

        // ---- THE BACKDROP (trees-1214 round 2): the trees no road sees but through a wood's own edge ----
        // CityTrees gives them the part StemCard: the rows behind an edge's tall row, and the trees deep in a wood.
        // They are drawn as the two crossed cards the tile's own card mesh holds for them, in one mesh a tile, at
        // EVERY distance: nothing changes form, so nothing can pop, and a tree is eight vertices. While the pool
        // draws the tile's models its card mesh is hidden and this one stands in for those trees alone; when the
        // tile's cards show (out of the view's cone) both hold the same cards in the same place.
        public const string BackdropName = "TreesBackdrop";
        // THE BRUSH: at the foot of every skirt and tall-row tree of an edge, a mountain laurel bush of the roadside
        // understory's own atlas (CityUnderstory, the game's woodland-edge shrub; evergreen), 3 to 4 m across - the
        // skirt's trees stand 2.2 m apart, so the bushes close the wood's face from the grass up and hide the feet of
        // the trunks behind. Cards in one mesh a tile, like the backdrop: no model, nothing to pop.
        public const string BrushName = "TreesBrush";
        // (trees-1214 rounds 3 and 4) THE WALL'S PINES: THE OWNED PINE'S OWN LIT CARD. Of an edge's tall-row pines the land
        // cover's share (evergreen forest 75 %, mixed 40 %, deciduous or none 10 %: CityTrees.WoodsPineRow) are cards that
        // wear the Mountain Environment pine's own picture (CityTreeKit.cardAtlasWall, cut by the kit build from the pine's
        // match sheets at 256 px a cell), in a mesh of their own a tile. One form at every distance, like the backdrop.
        //   Round 3's trial wore that picture on the city's card material - a board with one normal, no foliage light -
        //   and FAILED its light match: flat (lit third / shaded third 75 / 54 against the models' 111 / 21), a vivid
        //   yellow-green (saturation 0.89 against 0.48, blue 12 against 41). Round 4 lights it as the trees beside it:
        //   * THE MATERIAL is a copy of the pine's own match card's (the kit's far card of that very tree, with PSX/Lit's
        //     FOLIAGE LIGHT on: _LeafVivid.z), not the city's board material;
        //   * THE LIGHT is the shader's own crown light for a city tile card (PSX/Lit PSXLeafLight, "A CITY TILE CARD":
        //     _PSXCrownCard.x > 0 with no far-card views): by day and at dusk every PIXEL is put back on its crown by
        //     the cell the card wears (across the cell = across the crown, up the cell = up the tree) and takes the
        //     sun by the side of the crown it is on, the crown's own shade behind it, the sky by its height and the
        //     neighbours' shade under a low sun - the very terms the models' leaves take; at night the vertex light
        //     with the crown's normal, as the broadleaf cards beside it;
        //   * THE COLOUR is drawn to the neighbours' (PSX/Lit _LeafVivid.x, the shader's own saturation step; gain, tint).
        //   * THE CROWN: the card material's own crown box (_PSXCrownBox: a pine's crown is the top half of its cell) and a
        //     depth (its .w: the core of an open crown the eye sees into takes the crown's shade, dark at the trunk).
        //   THE MATCH, MEASURED (CityRefSpots LIGHT MATCH: I-485 west, the land cover's share, the cards' needles against the
        //   leaves of the models beside them 10 to 24 m up, at noon / dusk / night, 2026-12-14) - the pine's as a share of
        //   the models': lit third x1.02 / x1.07 / x1.06, saturation x1.15 / x1.21 / x1.15, blue x1.01 / x0.89 / x0.90, and
        //   the SHADED third x2.91 / x1.79 / x2.13: the card's needles have no pixel as dark as a model's leaves deep in
        //   its crown (14.7 of 255 against 5.0 at noon). The depth moves that at dusk (x2.15 at 0, x1.62 at 1), hardly at
        //   noon, not at night (the vertex light). At saturation 0.62: saturation x1.00 / x1.04 / x1.01, blue x1.17 /
        //   x1.12 / x1.15. NOT WITHIN 15 % (the shaded third) - so round 4 is not the default edge
        //   (CityTrees.WoodsRound4Default false; PSX_CITY_WOODS_STYLE=4). With EVERY tall-row pine a card
        //   (PSX_CITY_WOODS_PINESHARE=1) the models left beside them are the bright hardwoods alone and the same card
        //   reads half of them at noon: the match is read at the share that would ship.
        // A kit without the pine: they stay the city's own pine cards in the backdrop's mesh.
        public const string PinesName = "TreesPines";
        /// <summary>The wall's pine cards wear the owned pine's lit card (round 4; only in the round-4 edge, CityTrees.WoodsR4). PSX_CITY_WOODS_PINECARDS=0 / 1; see
        /// THE MATCH, MEASURED above and HANDOFF, TREES-1214 round 4.</summary>
        public static bool PineCards = ReadOnOff("PSX_CITY_WOODS_PINECARDS", PineCardsDefault);
        public const bool PineCardsDefault = true;
        static bool ReadOnOff(string k, bool d) { var s = System.Environment.GetEnvironmentVariable(k); return s == "1" || (s != "0" && d); }
        /// <summary>The lit pine card's look: saturation (PSX/Lit _LeafVivid.x: 1 the sheet's own), gain over the sheet's albedo, tint
        /// (PSX_CITY_PINE_CARDSAT / _CARDGAIN / _CARDTINT="r,g,b"), set by the round's light match against the broadleaf models.</summary>
        public static float PineCardSat = ReadF("PSX_CITY_PINE_CARDSAT", 0.70f);
        public static float PineCardGain = ReadF("PSX_CITY_PINE_CARDGAIN", 1.45f);
        public static Color PineCardTint = ReadRgb("PSX_CITY_PINE_CARDTINT", new Color(1f, 1f, 1f));
        /// <summary>The pine card's night normal (PSX/Lit _PSXCrownCard.xy: a share toward the eye, and up; PSX_CITY_PINE_CARDLIGHT="x,y,0"); the city cards' own is CardLight.</summary>
        public static Vector2 PineCardLight = PineCardLightEnv();
        static Vector2 PineCardLightEnv() { var c = ReadRgb("PSX_CITY_PINE_CARDLIGHT", new Color(0.32f, 0.4f, 0f)); return new Vector2(c.r, c.g); }
        /// <summary>The pine's crown in its atlas cell: centre height (a share of the cell's height), half width (a share of the cell's half width), half height (of the height). PSX_CITY_PINE_CROWNBOX="cy,rx,ry"; read off the atlas: boles to 0.45, tops at 0.95, crowns two thirds of the cell wide.</summary>
        public static Color PineCardCrown = ReadRgb("PSX_CITY_PINE_CROWNBOX", new Color(0.68f, 0.65f, 0.24f));
        /// <summary>The pine card's crown depth (PSX/Lit _PSXCrownBox.w, 0..1): the core of its open crown in the crown's own shade. PSX_CITY_PINE_CARDDEPTH.</summary>
        public static float PineCardDepth = ReadF("PSX_CITY_PINE_CARDDEPTH", 0.7f);
        static Color ReadRgb(string k, Color d)
        {
            var s = System.Environment.GetEnvironmentVariable(k);
            if (string.IsNullOrEmpty(s)) return d;
            var p = s.Split(',');
            if (p.Length == 3 && float.TryParse(p[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float r)
                && float.TryParse(p[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float g)
                && float.TryParse(p[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float b)) return new Color(r, g, b, 1f);
            return d;
        }
        public static bool PineCardsSmooth = System.Environment.GetEnvironmentVariable("PSX_CITY_PINE_CARDSMOOTH") != "0";
        Material[] wallMats;
        Color[] wallBase;
        /// <summary>Wall pine cards standing in the live tiles (tools).</summary>
        public int PineCardTrees { get; private set; }
        public bool WallAtlasOn => WallCardMat(CityTrees.DressNow()) != null;

        Material WallCardMat(int dress)
        {
            if (!CityTrees.WoodsR4 || !PineCards || kit == null || kit.cardAtlasWall == null || gPineReal == null || gPineReal.Length == 0) return null;
            dress = Mathf.Clamp(dress, 0, 4);
            if (dress >= kit.cardAtlasWall.Length || kit.cardAtlasWall[dress] == null) return null;
            // (the pine's OWN far card's material: the kit made it to be lit as that tree's needles are)
            var src = kit.variants[gPineReal[0]];
            var baseMat = src != null && src.matchDress != null && dress < src.matchDress.Length ? src.matchDress[dress] : null;
            if (baseMat == null) return null;
            if (wallMats == null || wallMats.Length != 5) { wallMats = new Material[5]; wallBase = new Color[5]; }
            if (wallMats[dress] == null)
            {
                var m = new Material(baseMat) { name = baseMat.name + " (wall pines)", hideFlags = HideFlags.DontSave };
                m.mainTexture = kit.cardAtlasWall[dress];
                // (the 256 px cell read smooth: these cards stand 30 m from the lane)
                if (PineCardsSmooth) kit.cardAtlasWall[dress].filterMode = FilterMode.Bilinear;
                wallBase[dress] = baseMat.color;
                // a tile's merged card mesh, not the forest's instanced far card: no turning to the eye, no far fades, no
                // per-instance crown frame - the crown's frame is the cell the card wears (_PSXCrownCard.x > 0, .z 0)
                m.DisableKeyword("PSX_LODFADE");
                m.SetVector("_PSXGrowFoot", Vector4.zero);
                m.SetVector("_NeedleShade", Vector4.zero);
                m.enableInstancing = false;
                wallMats[dress] = m;
                PineCardLook(dress);
            }
            return wallMats[dress];
        }

        void PineCardLook(int d)
        {
            var m = wallMats[d]; var c0 = wallBase[d];
            m.color = new Color(c0.r * PineCardGain * PineCardTint.r, c0.g * PineCardGain * PineCardTint.g, c0.b * PineCardGain * PineCardTint.b, c0.a);
            // (the atlas holds the whole albedo where the match sheet holds half: brightness 1, not 2; the foliage light on)
            m.SetVector("_LeafVivid", new Vector4(PineCardSat, 1f, 1f, 0f));
            // (x > 0 turns the tile card's crown light on; by night the vertex light and the lamps take this normal: a share toward the eye, and up)
            m.SetVector("_PSXCrownCard", new Vector4(Mathf.Max(0.01f, PineCardLight.x), PineCardLight.y, 0f, 0f));
            // THE PINE'S CROWN in its cell (PSX/Lit PSXLeafLight's tile-card frame reads _PSXCrownBox: centre, half width, half
            // height as shares of the cell's height): the top half of the tree - a lit top, shaded lower boughs, a bole in its crown's shade
            // (w: the depth - how far the crown's core is darkened where the eye sees into it; PSX/Lit, the boxed tile card)
            m.SetVector("_PSXCrownBox", new Vector4(PineCardCrown.r, PineCardCrown.g, PineCardCrown.b, PineCardDepth));
        }

        /// <summary>The lit pine cards' look set again from PineCardSat / PineCardGain / PineCardTint (the tool's light-match sweep).</summary>
        public void RetunePineCards()
        {
            if (wallMats == null) return;
            for (int d = 0; d < wallMats.Length; d++) if (wallMats[d] != null) PineCardLook(d);
        }

        // (trees-1214 round 3) THE FOREST FLOOR: under an edge's own trees the ground is the wood's floor, not the verge's lawn - a
        // patch of the game's bark mulch (the median beds' ground, CityKit's MedianBed: mulch_dirt_6_city, world-planar 4 m a
        // repeat as the beds lay it) darkened to leaf litter, under every skirt, tall-row and backdrop-row tree, laid on the
        // ground's own lattice a few centimetres up. One mesh a tile; patches overlap (the same texel at the same place).
        public const string FloorName = "TreesFloor";
        public static bool FloorOn = System.Environment.GetEnvironmentVariable("PSX_CITY_WOODS_FLOOR") != "0";
        public static Color FloorTint = ReadRgb("PSX_CITY_WOODS_FLOORTINT", new Color(0.40f, 0.38f, 0.31f));
        const float FloorLiftM = 0.06f, FloorRepeatM = 4f;
        Material floorMat;
        public int FloorPatches { get; private set; }
        Material FloorMat()
        {
            if (floorMat != null) return floorMat;
            var ck = CityKit.Get();
            var b = ck != null ? ck.MaterialFor(CityMeshes.Slot.MedianBed) : null;
            if (b == null) return null;
            floorMat = new Material(b) { name = b.name + " (wood floor)", hideFlags = HideFlags.DontSave };
            var c0 = b.color;
            floorMat.color = new Color(c0.r * FloorTint.r, c0.g * FloorTint.g, c0.b * FloorTint.b, c0.a);
            return floorMat;
        }

        /// <summary>An extra mesh of a tile: 0 the backdrop cards, 1 the brush, 2 the wall's pine cards, 3 the forest floor.</summary>
        sealed class Extra { public MeshRenderer mr; public Mesh mesh; public int kind; public int count; }
        readonly Dictionary<long, List<Extra>> extrasOf = new Dictionary<long, List<Extra>>();
        static readonly List<Vector3> bdV = new List<Vector3>(4096), bdN = new List<Vector3>(4096);
        static readonly List<Vector2> bdUv = new List<Vector2>(4096);
        static readonly List<Color32> bdC = new List<Color32>(1024);   // (the wood floor's alone)
        static readonly List<int> bdT = new List<int>(6144);
        static readonly List<CityTrees.Tree> bdPines = new List<CityTrees.Tree>(256), bdRest = new List<CityTrees.Tree>(1024);
        /// <summary>Backdrop trees and brush bushes standing in the live tiles (tools).</summary>
        public int BackdropTrees { get; private set; }
        public int BrushBushes { get; private set; }
        public static bool BrushOn = System.Environment.GetEnvironmentVariable("PSX_CITY_WOODS_BRUSH") != "0";

        void DropExtras(long key)
        {
            DropFloorJob(key); floorMissed.Remove(key);
            if (!extrasOf.TryGetValue(key, out var list)) return;
            foreach (var x in list)
            {
                if (x.kind == 1) BrushBushes -= x.count; else if (x.kind == 2) PineCardTrees -= x.count; else if (x.kind == 3) FloorPatches -= x.count; else BackdropTrees -= x.count;
                if (x.mesh != null) { if (Application.isPlaying) Destroy(x.mesh); else DestroyImmediate(x.mesh); }
                if (x.mr != null) { if (Application.isPlaying) Destroy(x.mr.gameObject); else DestroyImmediate(x.mr.gameObject); }
            }
            extrasOf.Remove(key);
        }

        Material ExtraMat(int kind, int dress)
        {
            if (kind == 1) return CityUnderstory.MaterialFor(dress);
            if (kind == 3) return WoodFloor.On ? WoodFloor.MaterialFor(SeasonDress.AppliedGround >= 0 ? SeasonDress.AppliedGround : dress, SeasonDress.AppliedPatchy) : FloorMat();
            if (kind == 2) { var w = WallCardMat(dress); if (w != null) return w; }
            return CityTrees.MaterialFor(dress);
        }

        void StandExtra(long key, Transform tile, int tx, int tz, string name, int kind, int count) => StandExtra(key, tile, tx, tz, name, kind, count, bdV, bdN, bdUv, bdC, bdT);
        void StandExtra(long key, Transform tile, int tx, int tz, string name, int kind, int count, List<Vector3> bdV, List<Vector3> bdN, List<Vector2> bdUv, List<Color32> bdC, List<int> bdT)
        {
            var m = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            if (bdV.Count > CityTrees.MaxU16Vertices) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(bdV); m.SetNormals(bdN); m.SetUVs(0, bdUv); if (bdC.Count == bdV.Count && bdC.Count > 0) m.SetColors(bdC);
            m.SetTriangles(bdT, 0, false);
            m.RecalculateBounds();
            var go = new GameObject(name) { layer = CityTrees.FoliageLayer, hideFlags = HideFlags.DontSave };
            go.transform.SetParent(tile, false);
            // (the tile's meshes are laid in tile space at the tile's origin)
            go.transform.position = new Vector3(tx * CityMeshes.TileSize, 0f, tz * CityMeshes.TileSize);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var mr = go.AddComponent<MeshRenderer>();
            var mat = ExtraMat(kind, CityTrees.DressNow());
            mr.sharedMaterial = mat;
            mr.enabled = mat != null;
            // (the tile's own card mesh casts these trees' sun shadows, as it does for every tree; the understory casts none)
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            if (!extrasOf.TryGetValue(key, out var list)) extrasOf[key] = list = new List<Extra>(3);
            list.Add(new Extra { mr = mr, mesh = m, kind = kind, count = count });
            if (kind == 1) BrushBushes += count; else if (kind == 2) PineCardTrees += count; else if (kind == 3) FloorPatches += count; else BackdropTrees += count;
        }

        // THE FLOORS IN SLICES (ground-1224). A floor is one to three milliseconds of work: never in one frame. Queued like the trees' fits, made
        // FloorMs a frame, stood up when it is whole (the tile is some hundred metres off then). One that reaches over a neighbour tile
        // which does not stand yet is made again when it does: the ground there may be banked or paved.
        /// <summary>What the floors may take of one frame (ms).</summary>
        public static float FloorMs = 0.5f;
        sealed class FloorJob { public long key; public int tx, tz; public List<CityTrees.Tree> models, cards; }
        readonly List<FloorJob> floorJobs = new List<FloorJob>(); IEnumerator<int> floorRun; FloorJob floorNow; bool floorWhole;
        readonly Dictionary<long, (FloorJob job, int missing)> floorMissed = new Dictionary<long, (FloorJob, int)>(); int floorAsk;
        static readonly List<Vector3> flV = new List<Vector3>(4096), flN = new List<Vector3>(4096); static readonly List<Vector2> flUv = new List<Vector2>(4096);
        static readonly List<Color32> flC = new List<Color32>(4096); static readonly List<int> flT = new List<int>(6144);

        void DropFloorJob(long key)
        {
            if (floorNow != null && floorNow.key == key) { floorRun = null; floorNow = null; floorWhole = false; }
            for (int i = floorJobs.Count - 1; i >= 0; i--) if (floorJobs[i].key == key) floorJobs.RemoveAt(i);
        }

        MeshRenderer GroundOf(int x, int z)
        {
            var tl = world.transform.Find("Tile_" + x + "_" + z); var g = tl != null ? tl.Find("Ground") : null;
            return g != null ? g.GetComponent<MeshRenderer>() : null;
        }

        /// <summary>Floors made for up to <paramref name="budgetMs"/>: no step begins past half of it, and a whole floor's mesh (the longest step)
        /// only in the first fifth, else in the next frame.</summary>
        void FloorWork(float budgetMs)
        {
            if (world == null || world.Map == null) return;
            if (floorJobs.Count == 0) { if (Application.isPlaying && Time.frameCount % 8 == 0) FloorMissing(1); return; }
            var clock = System.Diagnostics.Stopwatch.StartNew(); double last = 0;
            while (floorJobs.Count > 0 && clock.Elapsed.TotalMilliseconds < budgetMs * 0.5f)
            {
                var j = floorJobs[0];
                if (floorNow != j)
                {
                    if (!TileAlive(j.key)) { floorJobs.RemoveAt(0); continue; }
                    floorNow = j; floorWhole = false; floorRun = WoodFloor.Steps(world.Map, j.tx, j.tz, GroundOf, j.models, j.cards, flV, flN, flUv, flC, flT);
                }
                if (!floorWhole) floorWhole = !floorRun.MoveNext();
                double now = clock.Elapsed.TotalMilliseconds; if (now - last > WoodFloor.StepMsMax) WoodFloor.StepMsMax = now - last; last = now;
                if (!floorWhole) continue;
                if (now > System.Math.Max(budgetMs * 0.2f, budgetMs - 0.4f)) break;
                floorRun = null; floorNow = null; floorWhole = false; floorJobs.RemoveAt(0); WoodFloor.Built++;
                DropFloor(j.key);
                var tile = world.transform.Find("Tile_" + j.tx + "_" + j.tz);
                if (tile != null && WoodFloor.Tris > 0) StandExtra(j.key, tile, j.tx, j.tz, FloorName, 3, WoodFloor.Tris / 2, flV, flN, flUv, flC, flT);
                if (tile != null && WoodFloor.Missing != 0) floorMissed[j.key] = (j, WoodFloor.Missing);
            }
            double ms = clock.Elapsed.TotalMilliseconds; WoodFloor.BuildMs += ms; if (ms > WoodFloor.FrameMsMax) WoodFloor.FrameMsMax = ms;
        }

#if UNITY_EDITOR_WIN
        // (the slice test's own clock: the cycles this thread was given, so another program's turn on the core is not counted)
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern System.IntPtr GetCurrentThread();
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool QueryThreadCycleTime(System.IntPtr thread, out ulong cycles);
        static double ThreadCycles() => QueryThreadCycleTime(GetCurrentThread(), out ulong c) ? c : 0;
#else
        static double ThreadCycles() => 0;
#endif

        /// <summary>(tools) Every live floor made again as a drive makes them, <see cref="FloorMs"/> a "frame": how many floors and frames, the
        /// longest frame and step, the mean; and whether they are the same as in one go.</summary>
        public string FloorSliceTest()
        {
            long Sum() { long s = 0; foreach (var kv in extrasOf) foreach (var x in kv.Value) if (x.kind == 3) { var c = x.mesh.colors32; var p = x.mesh.vertices; for (int i = 0; i < p.Length; i++) s = s * 31 + p[i].GetHashCode() + c[i].a; s += x.mesh.GetIndexCount(0); } return s; }
            FloorsAgain(); FloorWork(float.MaxValue); long whole = Sum(); WoodFloor.StepMsMax = WoodFloor.FrameMsMax = 0; double ms0 = WoodFloor.BuildMs; int n0 = WoodFloor.Built, frames = 0;
            FloorsAgain(); var times = new List<double>(); var own = new List<double>(); var clock = new System.Diagnostics.Stopwatch();
            clock.Start(); while (clock.Elapsed.TotalMilliseconds < 40) { } double perMs = 0; for (int k = 0; k < 20; k++) { clock.Restart(); double y1 = ThreadCycles(); while (clock.Elapsed.TotalMilliseconds < 2) { } perMs = System.Math.Max(perMs, (ThreadCycles() - y1) / clock.Elapsed.TotalMilliseconds); }
            while (floorJobs.Count > 0 && frames < 100000) { clock.Restart(); double y1 = ThreadCycles(); FloorWork(FloorMs); own.Add(perMs > 0 ? (ThreadCycles() - y1) / perMs : 0); times.Add(clock.Elapsed.TotalMilliseconds); frames++; }
            times.Sort(); own.Sort(); int n = WoodFloor.Built - n0; double all = WoodFloor.BuildMs - ms0;
            return $"floors in slices: {n} floors, {all:0.0} ms in {frames} frames; a frame {all / System.Math.Max(1, frames):0.00} ms mean, {(times.Count > 0 ? times[(int)(times.Count * 0.99)] : 0):0.00} at 99 %, {WoodFloor.FrameMsMax:0.00} most; of its own work {(own.Count > 0 ? own[own.Count / 2] : 0):0.00} middle, {(own.Count > 0 ? own[(int)(own.Count * 0.99)] : 0):0.00} at 99 %, {(own.Count > 0 ? own[own.Count - 1] : 0):0.00} most; longest step {WoodFloor.StepMsMax:0.00} ms; a floor {all / System.Math.Max(1, n):0.00} ms; {(Sum() == whole ? "same meshes as in one go" : "NOT THE SAME MESHES")}; {floorMissed.Count} wait for a neighbour tile";
        }

        /// <summary>Floors that reached over a tile that was not there: queued again once it is (<paramref name="most"/> asked in turn).</summary>
        void FloorMissing(int most)
        {
            if (floorMissed.Count == 0 || world == null) return;
            floorKeys.Clear(); floorKeys.AddRange(floorMissed.Keys);
            for (int k = 0; k < Mathf.Min(most, floorKeys.Count); k++)
            {
                long key = floorKeys[(floorAsk = (floorAsk + 1) % floorKeys.Count)]; var (job, missing) = floorMissed[key]; bool came = false;
                for (int g = 0; g < 9 && !came; g++) if ((missing & (1 << g)) != 0 && GroundOf(job.tx + g % 3 - 1, job.tz + g / 3 - 1) != null) came = true;
                if (came) { floorMissed.Remove(key); DropFloorJob(key); floorJobs.Add(job); }
            }
        }
        static readonly List<long> floorKeys = new List<long>();

        /// <summary>A tile's floor alone taken away.</summary>
        void DropFloor(long key)
        {
            if (!extrasOf.TryGetValue(key, out var list)) return;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var x = list[i]; if (x.kind != 3) continue;
                FloorPatches -= x.count;
                if (Application.isPlaying) { Destroy(x.mesh); if (x.mr != null) Destroy(x.mr.gameObject); } else { DestroyImmediate(x.mesh); if (x.mr != null) DestroyImmediate(x.mr.gameObject); }
                list.RemoveAt(i);
            }
        }

        /// <summary>The floor under a tile's wood: one soft-edged sheet (WoodFloor), or OLD a square under every tree of an edge.</summary>
        void StandFloor(long key, Transform tile, int tx, int tz, List<CityTrees.Tree> models, List<CityTrees.Tree> cards)
        {
            if (!CityTrees.WoodsR3 || !FloorOn || world.Map == null) return;
            if (WoodFloor.On)
            {
                DropFloorJob(key); floorMissed.Remove(key);
                floorJobs.Add(new FloorJob { key = key, tx = tx, tz = tz, models = models, cards = cards });   // (made in slices: FloorWork)
                return;
            }
            if (FloorMat() == null) return;
            bdV.Clear(); bdN.Clear(); bdUv.Clear(); bdT.Clear();
            var fo = new Vector3(tx * CityMeshes.TileSize, 0f, tz * CityMeshes.TileSize);
            var fmap = world.Map;
            int patches = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                var list = pass == 0 ? models : cards;
                if (list == null) continue;
                foreach (var t in list)
                {
                    float half;
                    if (t.stem == CityTrees.StemSkirt) half = 1.9f;
                    else if (t.stem == CityTrees.StemWallRow || t.stem == CityTrees.StemPineRow || t.stem == CityTrees.StemBackRow) half = 4.2f;
                    else continue;
                    int v0 = bdV.Count;
                    for (int c = 0; c < 4; c++)
                    {
                        float px = t.foot.x + ((c & 1) == 0 ? -half : half), pz = t.foot.z + ((c & 2) == 0 ? -half : half);
                        bdV.Add(new Vector3(px - fo.x, CityMeshes.LatticeAt(fmap, px, pz) + FloorLiftM, pz - fo.z));
                        bdN.Add(Vector3.up);
                        bdUv.Add(new Vector2(px / FloorRepeatM, pz / FloorRepeatM));
                    }
                    bdT.Add(v0); bdT.Add(v0 + 2); bdT.Add(v0 + 1); bdT.Add(v0 + 1); bdT.Add(v0 + 2); bdT.Add(v0 + 3);
                    patches++;
                }
            }
            if (patches > 0) StandExtra(key, tile, tx, tz, FloorName, 3, patches);
        }

        /// <summary>(LAB "woodfloor") Every live tile's floor made again.</summary>
        public void FloorsAgain()
        {
            if (world == null) return;
            floorJobs.Clear(); floorMissed.Clear(); floorRun = null; floorNow = null; floorWhole = false;
            foreach (long key in new List<long>(extrasOf.Keys)) DropFloor(key);
            foreach (var kv in frames)
            {
                if (!plantsOf.ContainsKey(kv.Key)) continue;   // (still being fitted: its floor comes with the fit)
                int tx = (int)(kv.Key >> 24), tz = (int)((kv.Key << 40) >> 40);
                var tile = world.transform.Find("Tile_" + tx + "_" + tz);
                if (tile != null) StandFloor(kv.Key, tile, tx, tz, kv.Value.trees, null);
            }
        }

        /// <summary>The floors round an eye (LawnBlades: no blade of grass where the litter lies).</summary>
        public static void FloorsIn(Vector3 eye, float half, List<MeshRenderer> into)
        {
            into.Clear();
            if (Instance == null || !WoodFloor.On) return;
            foreach (var kv in Instance.extrasOf)
                foreach (var x in kv.Value)
                {
                    if (x.kind != 3 || x.mr == null || !x.mr.enabled) continue;
                    var b = x.mr.bounds;
                    if (b.min.x < eye.x + half && b.max.x > eye.x - half && b.min.z < eye.z + half && b.max.z > eye.z - half) into.Add(x.mr);
                }
        }

        void StandBackdrop(long key, int tx, int tz, List<CityTrees.Tree> cards, List<CityTrees.Tree> models)
        {
            DropExtras(key);
            if (world == null) return;
            var tile = world.transform.Find("Tile_" + tx + "_" + tz);
            if (tile == null) return;
            if (cards != null && cards.Count > 0)
            {
                // (round 3) the edge's own pine cards apart, when the kit holds the owned pine's picture for them
                bdPines.Clear(); bdRest.Clear();
                bool split = WallCardMat(CityTrees.DressNow()) != null;
                foreach (var t in cards)
                    // (round 4) a tall-row pine card is one of the land cover's share already (CityTrees.PlantEdge); a backdrop pine only for the tool's trial (WoodsPineBack)
                    if (split && t.species == CityTrees.Species.Pine && (t.stem == CityTrees.StemPineRow
                        || (CityTrees.WoodsPineBack && t.stem == CityTrees.StemBackRow && CityTrees.WoodsPineShareHas(t.foot)))) bdPines.Add(t);
                    else bdRest.Add(t);
                if (bdRest.Count > 0)
                {
                    CityTrees.CardData(bdRest, tx, tz, bdV, bdN, bdUv, bdT);
                    StandExtra(key, tile, tx, tz, BackdropName, 0, bdRest.Count);
                }
                if (bdPines.Count > 0)
                {
                    CityTrees.CardData(bdPines, tx, tz, bdV, bdN, bdUv, bdT);
                    StandExtra(key, tile, tx, tz, PinesName, 2, bdPines.Count);
                }
            }
            // (round 3) THE FOREST FLOOR under the edge's own trees
            StandFloor(key, tile, tx, tz, models, cards);
            if (!BrushOn || NewTrees) return;   // (NewTrees: the brush is shrub models, AddBrush)
            bdV.Clear(); bdN.Clear(); bdUv.Clear(); bdT.Clear();
            var origin = new Vector3(tx * CityMeshes.TileSize, 0f, tz * CityMeshes.TileSize);
            int bushes = 0;
            // (the skirt's and the tall row's trees - a tall-row pine is a card since round 3 - not the backdrop rows' nor the
            // trees deep in a wood. MEASURED, I-485 west at 3832 x 2054: bushes under the backdrop rows too and a skirt line
            // of 9 to 12 m trees took the edge from +2.7 to +4.0 ms of the editor's frame for 2 points of the far side's band)
            for (int pass = 0; pass < 2; pass++)
            {
                var list = pass == 0 ? models : cards;
                if (list == null) continue;
                foreach (var t in list)
                {
                    bool skirt = t.stem == CityTrees.StemSkirt;
                    if (pass == 0 ? (!skirt && t.stem != CityTrees.StemWallRow) : t.stem != CityTrees.StemPineRow) continue;
                    float hsh = CityTrees.Hash01(Mathf.RoundToInt(t.foot.x * 4f), Mathf.RoundToInt(t.foot.z * 4f), 77);
                    var foot = t.foot - origin;
                    foot.y += CityTrees.SinkM;
                    CityUnderstory.Card(bdV, bdN, bdUv, bdT, foot, CityUnderstory.CellLaurel, skirt ? Mathf.Lerp(1.3f, 1.75f, hsh) : Mathf.Lerp(1.1f, 1.5f, hsh), hsh * 180f);
                    bushes++;
                }
            }
            if (bushes > 0) StandExtra(key, tile, tx, tz, BrushName, 1, bushes);
        }

        /// <summary>The backdrops, the pines and the brush kept in step: a dropped tile's meshes freed, the day's dress worn.</summary>
        void SyncBackdrops()
        {
            if (extrasOf.Count == 0) return;
            int dress = CityTrees.DressNow();
            List<long> gone = null;
            foreach (var kv in extrasOf)
            {
                bool dead = false;
                foreach (var x in kv.Value)
                {
                    if (x.mr == null) { dead = true; continue; }
                    var want = ExtraMat(x.kind, dress);
                    if (x.mr.sharedMaterial != want) { x.mr.sharedMaterial = want; x.mr.enabled = want != null; }
                }
                if (dead) (gone ??= new List<long>()).Add(kv.Key);
            }
            if (gone != null) foreach (long k in gone) DropExtras(k);
        }

        void Flush(int maxFills)
        {
            SyncBackdrops();
            if (forest == null || world == null) return;
            // a tile dropped: its card renderer went with it
            List<long> gone = null;
            foreach (var kv in slotOf)
                if (!tileOf.TryGetValue(kv.Key, out var tr) || tr == null) (gone ??= new List<long>()).Add(kv.Key);
            if (gone != null)
                foreach (var k in gone)
                {
                    ReleaseTile(k); tileOf.Remove(k);
                    // (bldgclt 12-23: a tile dropped AND built again since the last fill has its NEW plants waiting here: thrown away with the old
                    // ones, the tile kept its flat cards - every picture job with two places in one neighbourhood)
                    if (pending.Contains(k)) continue;
                    plantsOf.Remove(k); ctxOf.Remove(k); frames.Remove(k);
                }
            int fills = 0;
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                if (fills >= maxFills) break;
                long key = pending[i];
                if (!plantsOf.TryGetValue(key, out var plants)) { pending.RemoveAt(i); continue; }
                int tx = (int)(key >> 24), tz = (int)((key << 40) >> 40);
                var tile = world.transform.Find("Tile_" + tx + "_" + tz);
                if (tile == null) { if (Application.isPlaying && Time.frameCount % 120 == 0) { pending.RemoveAt(i); plantsOf.Remove(key); frames.Remove(key); } continue; }
                var cardT = tile.Find("Trees");
                var cards = cardT != null ? cardT.GetComponents<Renderer>() : null;
                if (plants.Count == 0) { pending.RemoveAt(i); continue; }
                tileOf[key] = tile;   // (the slot is given back when the tile is destroyed)
                ReleaseTile(key);
                var c = new Vector3((tx + 0.5f) * CityMeshes.TileSize, 0f, (tz + 0.5f) * CityMeshes.TileSize);
                float lo = float.MaxValue, hi = float.MinValue;
                foreach (var p in plants) { lo = Mathf.Min(lo, p.pos.y); hi = Mathf.Max(hi, p.pos.y + kit.variants[p.variant].height * p.scale); }
                c.y = (lo + hi) * 0.5f;
                float rad = Mathf.Sqrt(2f) * CityMeshes.TileSize * 0.5f + 20f + (hi - lo) * 0.5f;
                var more = new List<int>();
                int slot = FillTile(forest, c, rad, cards, plants, more);
                if (slot < 0)
                {
                    // full: twice the slots, every live tile again (spread over the frames to come)
                    int want = forest.PoolSlots * 2;
                    Debug.Log($"[CityMeshTrees] pool full at {forest.PoolSlots} tiles: growing to {want}");
                    PoolGrowths++;
                    MakeForest(want);
                    if (forest == null) return;
                    i = pending.Count;   // start over (MakeForest queued every tile)
                    continue;
                }
                fills++; frameFills++;
                slotOf[key] = slot;
                if (more.Count > 0) moreSlots[key] = more;
                pending.RemoveAt(i);
            }
        }

        public static int PoolGrowths;
        /// <summary>The MEDIUM level distances in place of the kit's (tools'
        /// pop measure; x = 0: the kit's own).</summary>
        public static Vector3 LodOverride = Vector3.zero;

        /// <summary>The forest made again (new distances or FOREST DETAIL),
        /// every fitted tile refilled.</summary>
        public void Rebuild() { MakeForest(forest != null ? forest.PoolSlots : FirstSlots); Flush(); }

        /// <summary>COST TOOLS (tree-cost round, 2026-11-17): a SECOND pooled forest beside this one, made with
        /// the switches as they stand now and filled with every fitted tile's plants and the same card renderers -
        /// so an edit-mode A/B swaps two standing forests (SetActive) instead of rebuilding one each round (a
        /// rebuild a round drifted the editor's frame by a millisecond a round). The caller owns it: destroy it,
        /// and draw only one of the two at a time (they share the tiles' cards).</summary>
        public MeshForest TwinForest()
        {
            if (forest == null || kit == null) return null;
            float l0 = kit.lod0To, l1 = kit.lod1To, mr = kit.meshRange, fr = kit.farRange;
            if (LodOverride.x > 0f) { l0 = LodOverride.x; l1 = LodOverride.y; mr = LodOverride.z; }
            var twin = MeshForest.CreatePool(null, kit.variants, forest.PoolSlots, PerSlot, l0, l1, mr, fr, CityTrees.DressNow, kit.cull,
                                             LodFade ? LodFadeShare : -1f);
            if (twin == null) return null;
            twin.gameObject.name = "CityMeshForest (twin)";
            foreach (var kv in slotOf)
            {
                if (!plantsOf.TryGetValue(kv.Key, out var plants) || plants.Count == 0) continue;
                int tx = (int)(kv.Key >> 24), tz = (int)((kv.Key << 40) >> 40);
                var tile = world.transform.Find("Tile_" + tx + "_" + tz);
                if (tile == null) continue;
                var cardT = tile.Find("Trees");
                var cards = cardT != null ? cardT.GetComponents<Renderer>() : null;
                var c = new Vector3((tx + 0.5f) * CityMeshes.TileSize, 0f, (tz + 0.5f) * CityMeshes.TileSize);
                float lo = float.MaxValue, hi = float.MinValue;
                foreach (var p in plants) { lo = Mathf.Min(lo, p.pos.y); hi = Mathf.Max(hi, p.pos.y + kit.variants[p.variant].height * p.scale); }
                c.y = (lo + hi) * 0.5f;
                float rad = Mathf.Sqrt(2f) * CityMeshes.TileSize * 0.5f + 20f + (hi - lo) * 0.5f;
                if (FillTile(twin, c, rad, cards, plants, null) < 0) break;
            }
            return twin;
        }
        public MeshForest Forest => forest;
        public int LiveTiles => slotOf.Count;

        /// <summary>Plants in the live tiles.</summary>
        public int LivePlants() { int n = 0; foreach (var kv in plantsOf) if (slotOf.ContainsKey(kv.Key)) n += kv.Value.Count; return n; }

        // ==================================================================
        //  THE FIT
        // ==================================================================

        public const float RoadMargin = 0.05f;
        /// <summary>CityMeshes.StreetDress's TreeLaneClearM: a grate's trunk stands at
        /// least this far off the DRAWN pavement of every road near it.</summary>
        public const float GrateLaneClearM = 0.95f;

        /// <summary>The pavement's half width as drawn, for a GRATE tree whose
        /// trunk is <paramref name="trunkD"/> from the road's line: the map's
        /// width is the road's model, and where its drawn edge is narrower (trims,
        /// sections) the street dress stepped the grate out from the drawn curb, not
        /// the model's - 17% of Uptown/Graham grates stand 0.4-0.8 m inside the
        /// model's half width. The dress kept the trunk GrateLaneClearM off the
        /// drawn pavement, so the drawn edge is no farther out than that. (The
        /// city foliage audit takes the same edge for grate trees.)</summary>
        public static float GratePave(float modelHalf, float trunkD) => Mathf.Min(modelHalf, trunkD - GrateLaneClearM);
        /// <summary>Street trees refused by the road envelope, by the crown band that met it.</summary>
        public static readonly int[] RoadBand = new int[32];
        int lastBand;
        bool fitStreet;
        public const float RoadClearM = 4.6f, DeckUnderM = 1.5f, Margin = 0.35f, BuildingMargin = 0.6f, HouseMargin = 1.6f;
        static readonly float[] StreetScales = { 1f, 1.15f, 1.3f, 0.9f, 0.8f, 0.7f, 0.6f, 0.52f, 1.45f, 1.6f };   // (last: taller, its crown higher over a wide street)
        static readonly float[] StreetScalesR1 = { 1f, 1.15f, 1.3f, 1.45f, 0.9f, 0.8f, 0.7f };
        static readonly float[] Scales = { 1f, 0.86f, 0.74f, 0.62f, 0.52f, 0.44f };
        static readonly Collider[] hits = new Collider[256];

        struct RoadSeg { public Vector2 a, b; public float hw, y; }
        struct VSeg { public Vector2 a, b; public float y0a, y1a, y0b, y1b, r; public int why; }
        struct Box { public Vector2 c, u, v; public float hu, hv, y0, y1; public int why; public string name; }
        /// <summary>Candidates refused by a collider, by its object's name (the tools print it).</summary>
        public static readonly Dictionary<string, int> RejectColliders = new Dictionary<string, int>();
        string lastHit;
        int lastWhy;
        Vector2 lastAway;
        public static readonly List<string> DiagLines = new List<string>();

        readonly List<RoadSeg> roads = new List<RoadSeg>(64);
        readonly List<VSeg> segs = new List<VSeg>(64);
        readonly List<Box> boxes = new List<Box>(64);
        readonly List<Collider> bigSolids = new List<Collider>(8);
        static readonly Collider[] bandHits = new Collider[64];
        readonly HashSet<int> segScratch = new HashSet<int>();

        /// <summary>The plants a tile frame was given (tools).</summary>
        public List<MeshForest.PoolPlant> PlantsOf(long key) => plantsOf.TryGetValue(key, out var l) ? l : null;
        public IEnumerable<long> FittedKeys => plantsOf.Keys;

        readonly List<CityBuildings.B> tileBlds = new List<CityBuildings.B>(256);

        /// <summary>The buildings any crown of tile (tx, tz) could reach: its own
        /// and its neighbours' within 40 m of it.</summary>
        void TileBuildings(int tx, int tz)
        {
            tileBlds.Clear();
            var blds = world.Buildings;
            if (blds == null) return;
            float x0 = tx * CityMeshes.TileSize - 40f, z0 = tz * CityMeshes.TileSize - 40f, x1 = x0 + CityMeshes.TileSize + 80f, z1 = z0 + CityMeshes.TileSize + 80f;
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    long k = ((long)(tx + dx) << 24) ^ ((tz + dz) & 0xFFFFFF);
                    if (!blds.TryGetValue(k, out var list)) continue;
                    foreach (var b in list)
                    {
                        float r = Mathf.Max(b.w, b.d);
                        if (b.pos.x + r < x0 || b.pos.x - r > x1 || b.pos.y + r < z0 || b.pos.y - r > z1) continue;
                        tileBlds.Add(b);
                    }
                }
        }

        static float H(Vector3 f, int salt) => CityTrees.Hash01(Mathf.RoundToInt(f.x * 4f), Mathf.RoundToInt(f.z * 4f), salt);

        bool TryTree(CityMap map, CityTrees.TreeTile tt, in CityTrees.Tree t, out MeshForest.PoolPlant plant)
        {
            if (Round3 && round3Ready) return TryTree3(map, tt, t, out plant);
            plant = default;
            lastAway = Vector2.zero;
            lastWhy = -1; lastHit = null;
            fitStreet = t.street;
            bool young = t.dbh <= 0.125f && t.species != CityTrees.Species.Myrtle && t.species != CityTrees.Species.Bare && t.stem <= 0f;
            float roll = H(t.foot, 11);
            CityTreeKit.Role role; float want;
            bool streetForms = !Round1Mode && byRole.Length > (int)CityTreeKit.Role.Street && byRole[(int)CityTreeKit.Role.Street].Length > 0;
            if (t.stem > 0f) { role = streetForms ? CityTreeKit.Role.Street : CityTreeKit.Role.Poplar; want = streetForms ? t.h * 1.1f : t.h; }
            else if (young) { role = CityTreeKit.Role.Small; want = t.h * 1.2f; }
            else switch (t.species)
            {
                case CityTrees.Species.Oak: role = roll < 0.2f ? CityTreeKit.Role.Oak : roll < 0.78f ? CityTreeKit.Role.Broad : CityTreeKit.Role.Poplar; want = t.h * 1.35f; break;   // (Big Oak is the heaviest: a share, not every willow oak)
                case CityTrees.Species.Hardwood: role = roll < 0.6f ? CityTreeKit.Role.Broad : roll < 0.95f ? CityTreeKit.Role.Poplar : roll < 0.98f ? CityTreeKit.Role.Oak : CityTreeKit.Role.Columnar; want = t.h * 1.3f; break;
                case CityTrees.Species.Pine: role = CityTreeKit.Role.PineStandIn; want = t.h * 1.1f; break;
                case CityTrees.Species.Myrtle: role = CityTreeKit.Role.Shrub; want = t.h * 0.9f; break;
                case CityTrees.Species.Sycamore: role = roll < 0.7f ? CityTreeKit.Role.Broad : CityTreeKit.Role.Poplar; want = t.h * 1.3f; break;
                default: role = CityTreeKit.Role.Snag; want = t.h * 1.3f; break;
            }
            float yaw = H(t.foot, 13) * 360f;
            // MOVE before giving up: up to 3.5 m away from the wall the crown met
            // (the trunk, and its collider, go with it). A street tree stays in its grate.
            var away = Vector2.zero;
            int moves = t.street && !Round1Mode ? 1 : 7;
            int firstWhy = -1; string firstHit = null;
            for (int mv = 0; mv < moves; mv++)
            {
                var foot = t.foot;
                if (mv > 0)
                {
                    if (away.sqrMagnitude < 0.5f) break;
                    // straight away, then 45 degrees either side; 2 m, then 3.5 m
                    float ang = mv == 1 || mv == 4 ? 0f : mv == 2 || mv == 5 ? 45f : -45f;
                    var dir2 = (Vector2)(Quaternion.Euler(0f, 0f, ang) * (Vector3)away.normalized);
                    var q = new Vector2(t.foot.x, t.foot.z) + dir2 * (mv < 4 ? 2f : 3.5f);
                    if (!GroundAt(q, t.foot.y, out float gy)) continue;
                    foot = new Vector3(q.x, gy - CityTrees.SinkM, q.y);
                }
                if (TryAt(map, tt, t, role, want, yaw, foot, out plant)) { if (mv > 0) Moved++; return true; }
                if (mv == 0) { away = lastAway; firstWhy = lastWhy; firstHit = lastHit; }
            }
            // (the drop is booked on what refused the tree where it was planted)
            if (firstWhy >= 0) { lastWhy = firstWhy; lastHit = firstHit; }
            return false;
        }

        /// <summary>The ground (not a road, not a roof) under a point near the
        /// height <paramref name="nearY"/>.</summary>
        static bool GroundAt(Vector2 q, float nearY, out float y)
        {
            y = nearY;
            int n = Physics.RaycastNonAlloc(new Vector3(q.x, nearY + 12f, q.y), Vector3.down, rayHits, 30f, 1 | (1 << CityWorld.RoadLayer) | (1 << CityWorld.SolidLayer), QueryTriggerInteraction.Ignore);
            float best = float.MinValue; Collider what = null;
            for (int i = 0; i < n; i++) if (rayHits[i].point.y > best) { best = rayHits[i].point.y; what = rayHits[i].collider; }
            // the topmost thing there must be ground: not a road, not a building, wall or post
            if (what == null || what.gameObject.layer == CityWorld.SolidLayer || what.gameObject.layer == CityWorld.RoadLayer ||
                what.gameObject.name == "Roads" || what.gameObject.name == "Kerbs" || Mathf.Abs(best - nearY) > 2.5f) return false;
            y = best;
            return true;
        }
        static readonly RaycastHit[] rayHits = new RaycastHit[16];
        public static int Moved;

        Vector2 AwayFromBox(Vector2 p)
        {
            foreach (var bx in boxes)
            {
                var q = p - bx.c;
                float du = Mathf.Abs(Vector2.Dot(q, bx.u)) - bx.hu, dv = Mathf.Abs(Vector2.Dot(q, bx.v)) - bx.hv;
                if (du > 6f || dv > 6f) continue;
                return du > dv ? bx.u * Mathf.Sign(Vector2.Dot(q, bx.u)) : bx.v * Mathf.Sign(Vector2.Dot(q, bx.v));
            }
            return Vector2.zero;
        }

        bool TryAt(CityMap map, CityTrees.TreeTile tt, in CityTrees.Tree t, CityTreeKit.Role role, float want, float yaw, Vector3 foot, out MeshForest.PoolPlant plant)
        {
            plant = default;
            Gather(map, tt, foot, 16f);
            awayKnown = false;
            bool first = true;
            foreach (var r in RoleChain(role, t.street))
            {
                var list = byRole[(int)r];
                if (list.Length == 0) continue;
                int start = Mathf.Min(list.Length - 1, (int)(H(t.foot, 17 + (int)r) * list.Length));
                // a street form stands for whatever was planted: as tall as the card wanted
                float w = r == CityTreeKit.Role.Street && role != CityTreeKit.Role.Street ? t.h * 1.1f : want;
                for (int k = 0; k < list.Length; k++)
                {
                    int v = list[(start + k) % list.Length];
                    float s0 = w / Mathf.Max(0.5f, kit.variants[v].height);
                    s0 = Mathf.Clamp(s0, 0.45f, 1.7f);
                    var scales = t.stem > 0f ? (Round1Mode ? StreetScalesR1 : StreetScales) : Scales;
                    foreach (float f in scales)
                    {
                        float s = s0 * f;
                        if (s < 0.3f || s > 2.2f) continue;
                        // (no crown past the 16 m gathered round the foot: round 2's largest, Big Oak at 0.67, is 15.5 m)
                        if (!Round1Mode && maxR != null && maxR[v] * s > 15.6f) continue;
                        if (t.stem > 0f && kit.crownBase[v] * kit.variants[v].height * s < t.stem - StemSlack) continue;
                        if (!Round1Mode && ++tests > MaxTests) { CappedTrees++; return false; }
                        int why = Conflict(v, s, foot);
                        if (why == 1 || why == 4) { if (why == 1) lastAway = AwayFromBox(new Vector2(foot.x, foot.z)); }
                        if (why >= 0)
                        {
                            RejectBy[why]++; lastWhy = why;
                            if (why == 0 && t.street) RoadBand[Mathf.Clamp(lastBand, 0, RoadBand.Length - 1)]++;
                            if (why == 4 && lastHit != null) { RejectColliders.TryGetValue(lastHit, out int rc); RejectColliders[lastHit] = rc + 1; }
                            continue;
                        }
                        plant = new MeshForest.PoolPlant { pos = foot, yaw = yaw, scale = s, variant = v };
                        if (!first || k > 0) Swapped++;
                        if (f > 1f) Grown++; else if (f < 1f) Shrunk++;
                        return true;
                    }
                }
                first = false;
            }
            return false;
        }

        /// <summary>A street tree's crown may start this much under the card's clear stem
        /// (the road envelope still holds 4.6 m over the pavement on the lane side).</summary>
        const float StemSlack = 1.2f;
        static int BigMask => (1 << CityWorld.SolidLayer) | (1 << CityWorld.RoadLayer) | 1;

        static IEnumerable<CityTreeKit.Role> RoleChain(CityTreeKit.Role r, bool street)
        {
            yield return r;
            if (r == CityTreeKit.Role.Shrub || r == CityTreeKit.Role.Snag) yield break;
            if (Round1Mode)
            {
                if (r != CityTreeKit.Role.Poplar && r != CityTreeKit.Role.PineStandIn) yield return CityTreeKit.Role.Poplar;
                if (r != CityTreeKit.Role.Small) yield return CityTreeKit.Role.Small;
                yield return CityTreeKit.Role.Shrub;
                yield break;
            }
            // a street tree: its forms first (r), then a poplar, and only then smaller
            if (r != CityTreeKit.Role.Poplar && r != CityTreeKit.Role.PineStandIn && r != CityTreeKit.Role.Small && r != CityTreeKit.Role.Street) yield return CityTreeKit.Role.Poplar;
            // any other tree against a wall: the narrow, limbed-up forms before a smaller tree
            if (r != CityTreeKit.Role.Street) yield return CityTreeKit.Role.Street;
            if (street && r == CityTreeKit.Role.Street) yield return CityTreeKit.Role.Poplar;
            if (r != CityTreeKit.Role.Small) yield return CityTreeKit.Role.Small;
            // last: a multi-stem bush where no tree's crown clears what stands round it
            yield return CityTreeKit.Role.Shrub;
        }

        /// <summary>Everything a crown standing at <paramref name="foot"/> could
        /// meet within <paramref name="reach"/>: road pieces, building boxes,
        /// pole and wire segments, signal poles and arms, colliders.</summary>
        void Gather(CityMap map, CityTrees.TreeTile tt, Vector3 foot, float reach)
        {
            roads.Clear(); segs.Clear(); boxes.Clear(); bigSolids.Clear();
            var p = new Vector2(foot.x, foot.z);
            gEdge = null; gEdgeD = 99f; gHomeD = 99f; gBldD = 99f;
            // ROADS: every segment within reach, with its pavement half width and height there
            segScratch.Clear();
            map.EdgeSegsInRect(p - Vector2.one * (reach + 25f), p + Vector2.one * (reach + 25f), segScratch);
            foreach (int packed in segScratch)
            {
                int ei = packed >> 12, si = packed & 0xFFF;
                var e = map.edges[ei];
                if (e.tunnel) continue;
                Vector2 a = e.pts[si], b = e.pts[si + 1], d = b - a;
                float L2 = d.sqrMagnitude;
                float tt0 = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, d) / L2) : 0f;
                float hw = e.width * 0.5f + 0.3f;
                float dc = Vector2.Distance(p, a + d * tt0);
                if (dc - hw < gEdgeD) { gEdgeD = dc - hw; gEdge = e; }   // (the site: the nearest road, to about 40 m)
                if (dc > reach + hw) continue;
                roads.Add(new RoadSeg { a = a, b = b, hw = hw, y = e.YAt(e.s[si] + Mathf.Sqrt(L2) * tt0) });
            }
            // BUILDINGS of this tile and its neighbours (data: drawn or not yet;
            // the tile's own short list - TileBuildings)
            foreach (var b in tileBlds)
            {
                float r = Mathf.Max(b.w, b.d) * 0.75f;
                if ((b.pos - p).sqrMagnitude > (reach + r + 3f) * (reach + r + 3f)) continue;
                float cy = Mathf.Cos(b.yaw), sy = Mathf.Sin(b.yaw);
                bool house = b.gable || CityProps.IsHome(b.kind);
                {
                    var qb = p - b.pos;
                    float bu = Mathf.Max(0f, Mathf.Abs(qb.x * cy - qb.y * sy) - b.w * 0.5f), bv = Mathf.Max(0f, Mathf.Abs(qb.x * sy + qb.y * cy) - b.d * 0.5f);
                    float bd = Mathf.Sqrt(bu * bu + bv * bv);
                    if (house) { if (bd < gHomeD) gHomeD = bd; } else if (bd < gBldD) gBldD = bd;
                }
                float m = house ? HouseMargin : BuildingMargin;
                float roof = b.gable ? 0.45f * Mathf.Min(b.w, b.d) : 0f;
                boxes.Add(new Box
                {
                    c = b.pos, u = new Vector2(cy, -sy), v = new Vector2(sy, cy), hu = b.w * 0.5f + m, hv = b.d * 0.5f + m,
                    y0 = foot.y - 3f, y1 = foot.y + b.h + roof + (house ? 1.5f : 1f), why = 1,
                });
            }
            // POLES, WIRES AND COBRA-HEADS (this tile's)
            if (tt.poles != null)
            {
                foreach (var pl in tt.poles.poles)
                {
                    var f2 = new Vector2(pl.foot.x, pl.foot.z);
                    if ((f2 - p).sqrMagnitude > (reach + 4f) * (reach + 4f)) continue;
                    segs.Add(new VSeg { a = f2, b = f2, y0a = pl.foot.y, y1a = pl.top + 0.3f, y0b = pl.foot.y, y1b = pl.top + 0.3f, r = 0.45f, why = 2 });
                    if (pl.lens != Vector3.zero)
                        segs.Add(new VSeg { a = f2, b = new Vector2(pl.lens.x, pl.lens.z), y0a = pl.lens.y - 0.6f, y1a = pl.top + 0.3f, y0b = pl.lens.y - 0.6f, y1b = pl.lens.y + 0.8f, r = 0.6f, why = 2 });
                }
                foreach (var (pa, pb) in tt.poles.spans)
                {
                    Vector2 a = new Vector2(pa.foot.x, pa.foot.z), b = new Vector2(pb.foot.x, pb.foot.z);
                    if (SegDist(p, a, b) > reach + 1f) continue;
                    float drop = 0.4f + 1.2f * Mathf.Max(1, pa.levels - 1) + 1.2f;   // the levels and the sag
                    segs.Add(new VSeg { a = a, b = b, y0a = pa.top - drop, y1a = pa.top + 0.2f, y0b = pb.top - drop, y1b = pb.top + 0.2f, r = 0.4f, why = 2 });
                }
            }
            // SIGNAL POLES AND THEIR MAST ARMS (each head to its nearest pole)
            if (tt.signals != null)
            {
                foreach (var (sf, top) in tt.signals.poles)
                {
                    var f2 = new Vector2(sf.x, sf.z);
                    if ((f2 - p).sqrMagnitude > (reach + 20f) * (reach + 20f)) continue;
                    segs.Add(new VSeg { a = f2, b = f2, y0a = sf.y, y1a = top + 0.5f, y0b = sf.y, y1b = top + 0.5f, r = 0.5f, why = 3 });
                }
                foreach (var h in tt.signals.heads)
                {
                    var h2 = new Vector2(h.pos.x, h.pos.z);
                    if ((h2 - p).sqrMagnitude > (reach + 20f) * (reach + 20f)) continue;
                    float best = 22f; Vector3 bf = Vector3.zero; float btop = 0f;
                    foreach (var (sf, top) in tt.signals.poles)
                    {
                        float dd = Vector2.Distance(new Vector2(sf.x, sf.z), h2);
                        if (dd < best) { best = dd; bf = sf; btop = top; }
                    }
                    var a = best < 22f ? new Vector2(bf.x, bf.z) : h2;
                    float y1 = Mathf.Max(btop, h.pos.y + 0.8f) + 0.4f;
                    segs.Add(new VSeg { a = a, b = h2, y0a = h.pos.y - 1.4f, y1a = y1, y0b = h.pos.y - 1.4f, y1b = y1, r = 0.9f, why = 3 });
                }
            }
            // COLLIDERS standing round it (lamp posts, sign posts, walls, skybridges ...)
            int mask = (1 << CityWorld.SolidLayer) | (1 << CityWorld.RoadLayer) | 1;
            int n = Physics.OverlapCapsuleNonAlloc(foot + Vector3.down * 2f, foot + Vector3.up * 45f, reach, hits, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var col = hits[i];
                if (col == null || col.name == CityTrees.TrunkName) continue;
                if (col.attachedRigidbody != null && !col.attachedRigidbody.isKinematic) continue;
                var bb = col.bounds;
                string nm = col.gameObject.name;
                if (nm == "Ground" || nm == "Kerbs" || nm == "Roads" || nm == "Banks" || nm == "Water") continue;   // (the road envelope is the data's)
                // a tile-wide collider (its buildings, barriers, guardrails, structures):
                // its box would be the whole tile - asked of the physics, band by band
                if ((bb.extents.x > 14f && bb.extents.z > 14f) || bb.extents.x > 40f || bb.extents.z > 40f)
                {
                    if (!bigSolids.Contains(col)) bigSolids.Add(col);
                    continue;
                }
                // the ground under the tree itself (a small lattice piece, a verge strip).
                // ROUND 2 (THE AUDIT'S 11): round 1 let every small collider lower than
                // 0.6 m over the foot go, and the audit counts crown points from 0.4 m -
                // Big Oak's low limbs and flare met a low wall or kerb block standing
                // 0.4-0.6 m high. Now only what lies under LowestCrown is ground.
                if (bb.max.y < foot.y + (Round1Mode ? 0.6f : LowestCrown)) continue;
                boxes.Add(new Box
                {
                    c = new Vector2(bb.center.x, bb.center.z), u = Vector2.right, v = Vector2.up,
                    hu = bb.extents.x + Margin, hv = bb.extents.z + Margin, y0 = bb.min.y - Margin, y1 = bb.max.y + Margin, why = 4, name = nm + "/" + LayerMask.LayerToName(col.gameObject.layer),
                });
            }
        }

        /// <summary>A crown's points this low over the foot are its roots and
        /// flare in the ground (the audit skips under 0.4 m).</summary>
        public const float LowestCrown = 0.3f;

        /// <summary>The first thing (RejectNames) a crown of species
        /// <paramref name="v"/> at scale <paramref name="s"/> standing at
        /// <paramref name="foot"/> passes into, or -1.</summary>
        int Conflict(int v, float s, Vector3 foot, int mode = 0)
        {
            var p = new Vector2(foot.x, foot.z);
            float hgt = kit.variants[v].height * s;
            for (int b = 0; b < CityTreeKit.Bands; b++)
            {
                float R = kit.CrownR(v, b) * s;
                if (R < 0.02f) continue;
                float y0 = foot.y + hgt * b / CityTreeKit.Bands, y1 = foot.y + hgt * (b + 1) / CityTreeKit.Bands;
                // (mode 1: the data alone - roads, boxes, poles and wires; mode 2: the tile-wide solids alone)
                if (mode != 2)
                foreach (var r in roads)
                {
                    if (y0 > r.y + RoadClearM || y1 < r.y - DeckUnderM) continue;
                    // (hw is already 0.3 m past the pavement: the trunk of a grate tree a metre off the curb fits)
                    // a GRATE tree's trunk stands on the walk by design: held off the pavement
                    // itself by 0.1 m (the audit's line), not by the general 0.35 m past it
                    float dd = SegDist(p, r.a, r.b);
                    float clear = Round1Mode ? r.hw + Margin : fitStreet ? GratePave(r.hw - 0.3f, dd) + 0.1f : r.hw + RoadMargin;
                    if (dd < clear + R) { lastBand = b; return y1 < r.y ? 5 : 0; }
                }
                if (mode != 2)
                foreach (var bx in boxes)
                {
                    if (y0 > bx.y1 || y1 < bx.y0) continue;
                    var q = p - bx.c;
                    float du = Mathf.Max(0f, Mathf.Abs(Vector2.Dot(q, bx.u)) - bx.hu), dv = Mathf.Max(0f, Mathf.Abs(Vector2.Dot(q, bx.v)) - bx.hv);
                    if (du * du + dv * dv < R * R) { lastHit = bx.name; return bx.why; }
                }
                if (mode != 2)
                foreach (var sg in segs)
                {
                    float t = SegT(p, sg.a, sg.b);
                    float sy0 = Mathf.Lerp(sg.y0a, sg.y0b, t), sy1 = Mathf.Lerp(sg.y1a, sg.y1b, t);
                    if (y0 > sy1 || y1 < sy0) continue;
                    if (SegDist(p, sg.a, sg.b) < R + sg.r + Margin) return sg.why;
                }
                if (mode != 1 && bigSolids.Count > 0 && y1 > foot.y + LowestCrown && BigHit(foot, R + Margin, Mathf.Max(y0, foot.y + LowestCrown), y1, v, s, b, out var hit))
                {
                    lastHit = "BIG " + hit.gameObject.name + "/" + LayerMask.LayerToName(hit.gameObject.layer);
                    return 4;
                }
            }
            return -1;
        }

        static readonly Quaternion Eighth = Quaternion.Euler(0f, 45f, 0f);

        /// <summary>A tile-wide solid in the crown's band: the band is a
        /// cylinder (radius <paramref name="rr"/>, <paramref name="lo"/> to
        /// <paramref name="hi"/>). ROUND 2: asked as two boxes, one turned 45
        /// degrees - their common part is an octagon round the cylinder, so
        /// nothing in the band is missed (round 1's capsule was a sphere where
        /// the band was shorter than its width: it missed the band's rim).</summary>
        bool BigHit(Vector3 foot, float rr, float lo, float hi, int v, float s, int b, out Collider hit)
        {
            hit = null;
            if (Round1Mode)
            {
                var c0 = new Vector3(foot.x, lo + rr, foot.z);
                var c1 = new Vector3(foot.x, Mathf.Max(lo + rr, hi - rr), foot.z);
                int n0 = Physics.OverlapCapsuleNonAlloc(c0, c1, rr, bandHits, BigMask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n0; i++) if (bigSolids.Contains(bandHits[i])) { hit = bandHits[i]; break; }
            }
            else
            {
                var centre = new Vector3(foot.x, (lo + hi) * 0.5f, foot.z);
                var half = new Vector3(rr, Mathf.Max(0.01f, (hi - lo) * 0.5f), rr);
                int n1 = Physics.OverlapBoxNonAlloc(centre, half, bandHits, Quaternion.identity, BigMask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n1 && hit == null; i++)
                {
                    var c = bandHits[i];
                    if (!bigSolids.Contains(c)) continue;
                    // the same solid in the turned box too (an octagon about the cylinder)
                    int n2 = Physics.OverlapBoxNonAlloc(centre, half, bandHits2, Eighth, BigMask, QueryTriggerInteraction.Ignore);
                    for (int j = 0; j < n2; j++) if (bandHits2[j] == c) { hit = c; break; }
                }
            }
            if (hit == null) return false;
            // the way away from it: the nearest of 16 rays out from the band's middle
            // (once a place: 16 rays into a tile-wide mesh collider were most of a dear tree's cost)
            bigLo = lo; bigHi = hi; bigRr = rr; bigD = 99f;
            if (awayKnown && DiagLines.Count >= 40 && !(Round3 && round3Ready)) return true;
            awayKnown = true;
            float bd = 99f; Vector3 bdir = Vector3.zero; float hy = (lo + hi) * 0.5f;
            for (int k = 0; k < 16; k++)
            {
                var dir = Quaternion.Euler(0f, k * 22.5f, 0f) * Vector3.forward;
                if (hit.Raycast(new Ray(new Vector3(foot.x, hy, foot.z), dir), out var rh0, rr + 1.5f) && rh0.distance < bd) { bd = rh0.distance; bdir = dir; }
            }
            bigD = bd;
            if (bd < 99f) lastAway = new Vector2(-bdir.x, -bdir.z);
            if (DiagLines.Count < 40)
                DiagLines.Add($"BIG {hit.name} foot ({foot.x:0.0},{foot.y:0.0},{foot.z:0.0}) v{v} s{s:0.00} band {b} y {lo - foot.y:0.0}-{hi - foot.y:0.0} rr {rr:0.0}: nearest ray hit {bd:0.0} m");
            return true;
        }
        static readonly Collider[] bandHits2 = new Collider[64];

        static float SegT(Vector2 p, Vector2 a, Vector2 b)
        {
            var d = b - a; float L2 = d.sqrMagnitude;
            return L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, d) / L2) : 0f;
        }
        static float SegDist(Vector2 p, Vector2 a, Vector2 b) => Vector2.Distance(p, a + (b - a) * SegT(p, a, b));

        public static void ResetCounts()
        {
            Placed = Grown = Shrunk = Swapped = Dropped = DroppedSolid = Fitted = Moved = 0; Softened = 0; DataTests = 0; FitMs = 0; FitMsMaxFrame = 0; FitMsMaxTile = 0; TreeMsMax = 0; TestsMax = 0; CappedTrees = 0;
            StreetIn = StreetDropped = StreetAsStreetForm = StreetAsShrub = StreetAsOther = NarrowedOther = 0;
            System.Array.Clear(RejectBy, 0, RejectBy.Length);
            System.Array.Clear(PlacedByRole, 0, PlacedByRole.Length);
            System.Array.Clear(DropWhy, 0, DropWhy.Length);
            System.Array.Clear(RoadBand, 0, RoadBand.Length);
            DropSamples.Clear();
            RejectColliders.Clear();
        }
    }
}
