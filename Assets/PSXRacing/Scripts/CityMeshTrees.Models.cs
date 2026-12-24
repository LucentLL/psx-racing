using System.Collections.Generic;

using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// NO CROSSED CARDS NEAR A ROAD (trees-1217). The owner, at the start of the Uptown Loop: "Why am I still seeing
    /// 2D tree cards in game on PC? These should all have been replaced with 3D models?" Three things of a wood's edge
    /// were cards at every distance: the two backdrop rows behind a freeway's tall row (CityTrees.StemBackRow), the
    /// trees deep in a wood and past a tile's 640 (StemCard), and the laurel at the edge's feet (BrushName); and the
    /// roadside understory's shrubs (CityUnderstory: inkberry, azalea, laurel) beside them. With the owner's loblolly
    /// kit in the tree kit (PSXRacingBuilder.OwnerTrees) they are plants of the same GPU forest as every other tree:
    ///   * a backdrop row tree and a tree deep in a wood: a "_row" form, whose nearest level is its second one
    ///     (about 2,500 triangles; nobody stands beside them), the far card its own picture past 240 m;
    ///   * the brush and the shrubs: the owner's young magnolia and cedar, low and wide ("_brush"), out to 190 m;
    ///   * every pine is the owner's loblolly, and the edge's skirt is loblolly saplings, red cedar and magnolia
    ///     among the dark broadleaf saplings (CityMeshTrees.Round3's Plan3).
    /// The baked tiles are not touched: the same trees at the same feet, another drawing. A tile with more plants than
    /// a slot of the pool holds takes a second slot (<see cref="FillTile"/>): the pool's size stays what it was.
    /// LAB row "citycardtrees"; PSX_CITY_CARD_TREES=1: the cards as before. A kit built without the owner's trees: as before.
    /// </summary>
    public partial class CityMeshTrees
    {
        static bool modelsWanted = System.Environment.GetEnvironmentVariable("PSX_CITY_CARD_TREES") != "1";
        /// <summary>The switch, live: every standing tile is fitted again when it flips.</summary>
        public static bool ModelsForCards
        {
            get => modelsWanted;
            set { if (modelsWanted == value) return; modelsWanted = value; if (Instance != null) Instance.RefitAll(); }
        }
        /// <summary>What the LAB row says when the kit has no row trees.</summary>
        public static bool ModelsForCardsBuilt { get { var k = CityTreeKit.Get(); return k != null && k.names != null && System.Array.IndexOf(k.names, "LoblollyPine_Mature_row") >= 0; } }

        int[] gLob, gLobEdge, gSkirtLow, gSkirtTall, gRowPine, gRowHard, gBrush;
        bool NewTrees => modelsWanted && gRowPine != null && gRowPine.Length > 0 && gRowHard != null && gRowHard.Length > 0;

        int[] gPineSmall, gMagnolia;
        /// <summary>(buildings 15, 2026-12-23) A pine by a tall wall whose crown finds no room took the old kit's stand-in, a dark narrow poplar
        /// that reads as a SPRUCE (12 to 28 m of it before the block of flats on N Tryon Street). Charlotte has none: such a spot now takes a
        /// younger loblolly of 7 to 14 m, or an evergreen magnolia. (Not the kit's red cedar: its model is a store pack's fir.) PSX_CT_PINESTAND=1: the stand-in as before. Run time only, no tile changes.</summary>
        public static bool PineStandIn = System.Environment.GetEnvironmentVariable("PSX_CT_PINESTAND") == "1";
        bool OwnPineSmall => !PineStandIn && NewTrees && gPineSmall != null && gPineSmall.Length > 0;

        void SetupModels(System.Func<string[], int[]> named)
        {
            gLob = named(new[] { "LoblollyPine_Mature", "LoblollyPine_Edge", "LoblollyPine_Mature" });
            gLobEdge = named(new[] { "LoblollyPine_Edge", "LoblollyPine_Mature", "LoblollyPine_Edge" });
            // (repeats are weights: the pick is a hash into the list)
            gSkirtLow = named(new[] { "LoblollyPine_Young", "EasternRedCedar_Young", "beech_tree_00_A_edge", "LoblollyPine_Young", "SouthernMagnolia_Young", "beech_tree_00_C_edge" });
            gSkirtTall = named(new[] { "LoblollyPine_Young", "EasternRedCedar_Mature", "beech_tree_00_B_edge", "LoblollyPine_Young", "SouthernMagnolia_Mature", "EasternRedCedar_Edge", "beech_tree_00_D_edge" });
            gPineSmall = named(new[] { "LoblollyPine_Edge", "LoblollyPine_Young", "LoblollyPine_Edge", "LoblollyPine_Young" });
            gMagnolia = named(new[] { "SouthernMagnolia_Mature", "SouthernMagnolia_Young" });
            gRowPine = named(new[] { "LoblollyPine_Mature_row", "LoblollyPine_Edge_row", "LoblollyPine_Mature_row" });
            gRowHard = named(new[] { "beech_tree_06_row", "beech_tree_07_row", "05_Poplar_skan_row" });
            gBrush = named(new[] { "SouthernMagnolia_Young_brush", "SouthernMagnolia_Young_brush", "EasternRedCedar_Young_brush" });
            gVerge = named(new[] { "RP_TallVerge_A", "RP_TallVerge_B", "RP_TallVerge_C", "RP_TallVerge_D" });
            gFescue = named(new[] { "RP_Fescue_A", "RP_Fescue_B", "RP_Fescue_C" });
            gBroom = named(new[] { "RP_Broomsedge_A", "RP_Broomsedge_B", "RP_Broomsedge_C" });
            gShrubLow = named(new[] { "RP_Boxwood_A", "RP_Boxwood_B", "RP_Azalea_A", "RP_Azalea_B", "RP_Boxwood_A", "RP_Azalea_B" });
            gShrubClip = named(new[] { "RP_Boxwood_Clipped" });
            gShrubTall = named(new[] { "RP_WaxMyrtle_A", "RP_WaxMyrtle_B" });
        }

        // ---- (verge-1217) REAL GRASS: Codex's tall verge, fescue and broomsedge at the understory's grass cards' feet ----
        int[] gVerge, gFescue, gBroom;
        /// <summary>(verge-1217 round 3) the single shrubs of lawns, medians and beds: Codex's boxwood and azalea, clipped boxwood in a
        /// median bed, wax myrtle where the place is 2 m or more. Without them in the kit: the brush (thicket / bramble) as before.</summary>
        int[] gShrubLow, gShrubClip, gShrubTall;
        static bool shrubsWanted = System.Environment.GetEnvironmentVariable("PSX_CITY_SHRUBS") != "0";
        /// <summary>PSX_CITY_SHRUBS=0: the single shrubs as the brush (thicket / bramble), as PC131. Live: the tiles are fitted again.</summary>
        public static bool EvergreenShrubs { get => shrubsWanted; set { if (shrubsWanted == value) return; shrubsWanted = value; if (Instance != null) Instance.RefitAll(); } }
        bool CityShrubs => shrubsWanted && gShrubLow != null && gShrubLow.Length > 0 && gShrubTall != null && gShrubTall.Length > 0;
        static bool vergeWanted = System.Environment.GetEnvironmentVariable("PSX_CITY_REALVERGE") != "0";
        /// <summary>LAB row "realverge": the baked understory's verge strips (cell 5) as his tall verge, its fescue and
        /// switchgrass clumps (cells 0, 1) as his fescue and broomsedge, at the same feet; the kit thins them out from 48 m
        /// and they are gone by 120 m (MeshForest.Variant thin / maxDist). Live: every standing tile is fitted again.</summary>
        public static bool RealVerge
        {
            get => vergeWanted;
            set { if (vergeWanted == value) return; vergeWanted = value; if (Instance != null) Instance.RefitAll(); }
        }
        /// <summary>The kit holds his grass (PSXRacingBuilder.CityVergeOn when the kit was built).</summary>
        public static bool RealVergeBuilt { get { var k = CityTreeKit.Get(); return k != null && k.names != null && System.Array.IndexOf(k.names, "RP_TallVerge_A") >= 0; } }
        /// <summary>(grass-1221; grass 5.6) the planted medians' ornamental grass, 168,000 crossed cards 1.05 to 1.6 m tall on 967
        /// tiles of the city, is his fescue and broomsedge too (LAB "mediangrass"; PSX_CITY_REALVERGE_MED=1 / 0 holds it).
        /// (12-21's "the switch does nothing" was the test, not the switch: this component, and with it every 3D plant of
        /// the city, stands on the PC profile only (<see cref="On"/>) and the editor job ran without PSX_PROFILE=PC, so it
        /// photographed the web build's cards twice.)</summary>
        static bool vergeMedians = System.Environment.GetEnvironmentVariable("PSX_CITY_REALVERGE_MED") is string vmE && vmE.Length > 0 ? vmE != "0" : VergeMediansDefault;
        /// <summary>The row's default: ONE constant (a player-only build flips it).</summary>
        public const bool VergeMediansDefault = false;   // (until judged in the game)
        public static bool VergeMedians
        {
            get => vergeMedians;
            set { if (vergeMedians == value) return; vergeMedians = value; if (Instance != null) Instance.RefitAll(); }
        }
        bool VergeOn => vergeWanted && gVerge != null && gVerge.Length > 0 && gFescue != null && gFescue.Length > 0 && gBroom != null && gBroom.Length > 0;
        public int VergePlants { get; private set; }
        /// <summary>His tall verge's height share (the brief: 0.75 to 1.2), and the share of strips left out (small gaps).</summary>
        const float VergeLowS = 0.75f, VergeHighS = 1.2f, VergeGap = 0.1f;

        /// <summary>The new trees' plan for a tree they change; false: the plan goes on as before.</summary>
        bool PlanModels(in CityTrees.Tree t, in Site s, float r2, bool wild)
        {
            if (!NewTrees) return false;
            float L(float a, float b) => Mathf.Lerp(a, b, r2);
            bool pine = t.species == CityTrees.Species.Pine;
            if (t.stem == CityTrees.StemSkirt)
            {
                float hs = Mathf.Clamp(t.h * 0.9f, 3.2f, 12.5f);
                St(hs < 6.8f ? gSkirtLow : gSkirtTall, hs, 2.4f, 11f);
                return false;   // (then the old skirt's trees, where none of these stands)
            }
            if (t.stem == CityTrees.StemBackRow)
            {
                if (pine) St(gRowPine, L(21.5f, 24f), 11f, 27f); else St(gRowHard, L(15.5f, 18.5f), 9f, 22f);
                St(gMedium, L(9f, 13f), 5f, 14f);
                St(gSmall, L(4.5f, 7.5f), 2.6f, 8.5f);
                return true;
            }
            if (pine && (t.stem == CityTrees.StemWallRow || t.stem == CityTrees.StemPineRow))
            {
                St(gLobEdge, L(19.5f, 22.5f), 11f, 27f);
                return t.stem == CityTrees.StemPineRow;
            }
            if (pine && !s.young && !t.street)
                St(s.ctx == Ctx.Open || s.ctx == Ctx.Roadside ? gLobEdge : gLob, wild ? L(18f, 26f) : L(15f, 23f), 10f, 28f);
            return false;
        }

        /// <summary>A tree deep in a wood (no road within 25 m of it): nothing to meet but a house, so nothing is asked
        /// of the roads, the wires or the physics.</summary>
        bool TryDeep(CityTrees.TreeTile tt, in CityTrees.Tree t, out MeshForest.PoolPlant plant)
        {
            plant = default;
            var g = t.species == CityTrees.Species.Pine ? gRowPine : t.species == CityTrees.Species.Bare && gSnag.Length > 0 ? gSnag : gRowHard;
            TileFootprints(tt.tx, tt.tz);
            gHomeD = gBldD = 99f;
            GatherFoot(t.foot);
            int v = g[Mathf.Min(g.Length - 1, (int)(H(t.foot, 43) * g.Length))];
            float h0 = Mathf.Max(0.5f, kit.variants[v].height), hT = Mathf.Lerp(17f, 25f, H(t.foot, 37));
            float near = 99f;
            foreach (var f in fpNear) near = Mathf.Min(near, f.dist);
            for (float k = 1f; k > 0.4f; k -= 0.15f)
            {
                float s = Mathf.Clamp(hT * k / h0, MinScale3, MaxScale3);
                if (maxR[v] * s > near) continue;
                plant = new MeshForest.PoolPlant { pos = t.foot, yaw = H(t.foot, 13) * 360f, scale = s, variant = v };
                lastSite = new Site { ctx = Ctx.Woodland, cls = -1, roadD = 99f, homeD = 99f, bldD = 99f };
                return true;
            }
            lastWhy = 1;
            return false;
        }

        // ---- the brush and the shrubs ----
        static readonly List<Vector3> usV = new List<Vector3>(4096);
        static readonly List<Vector2> usUv = new List<Vector2>(4096);
        /// <summary>The understory meshes whose shrubs this component took out, and what their triangles were.</summary>
        const float ShrubFromM = 0.75f;
        sealed class ShrubRec
        {
            public int[] tris; public readonly List<Vector4> shrubs = new List<Vector4>();   // (foot in the mesh's space, height)
            /// <summary>(verge-1217) the grass cards taken out: foot + height, the strip's run (x, z) and kind (0 strip, 1 fescue, 2 switchgrass).</summary>
            public readonly List<(Vector4 foot, Vector2 run, byte kind)> grass = new List<(Vector4, Vector2, byte)>();
        }
        readonly Dictionary<Mesh, ShrubRec> shrubsOut = new Dictionary<Mesh, ShrubRec>();

        void AddBrush(Job job)
        {
            if (gBrush == null || gBrush.Length == 0) return;
            void Put(Vector3 foot, float h, float hsh)
            {
                int v = gBrush[Mathf.Min(gBrush.Length - 1, (int)(hsh * gBrush.Length))];
                job.plants.Add(new MeshForest.PoolPlant { pos = foot, yaw = hsh * 3600f % 360f, scale = h / Mathf.Max(0.5f, kit.variants[v].height), variant = v });
                BrushBushes++;
            }
            if (BrushOn)
                foreach (var t in job.keep)
                {
                    bool skirt = t.stem == CityTrees.StemSkirt;
                    if (!skirt && t.stem != CityTrees.StemWallRow && t.stem != CityTrees.StemPineRow) continue;
                    float hsh = CityTrees.Hash01(Mathf.RoundToInt(t.foot.x * 4f), Mathf.RoundToInt(t.foot.z * 4f), 77);
                    // (in front of the trunk's foot or beside it, never round it: a shrub, not a skirt)
                    float a = hsh * 47f;
                    Put(t.foot + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.7f, Mathf.Lerp(2.0f, 3.1f, hsh), CityTrees.Hash01(Mathf.RoundToInt(t.foot.x * 4f), Mathf.RoundToInt(t.foot.z * 4f), 78));
                }
            var tile = world.transform.Find("Tile_" + job.tt.tx + "_" + job.tt.tz);
            if (tile == null) return;
            foreach (var child in new[] { "Understory", "MedianPlants" })
            {
                var c = tile.Find(child);
                var mf = c != null ? c.GetComponent<MeshFilter>() : null;
                var m = mf != null ? mf.sharedMesh : null;
                if (m == null || !m.isReadable || m.subMeshCount != 1) continue;
                var o = c.position;
                // (grass-1221) the median dress's fescue and switchgrass cards too (CityUnderstory.Card, the same atlas): their
                // blades were 3-5 cm wide (VergeMedians)
                bool grassHere = (child == "Understory" || (child == "MedianPlants" && VergeMedians)) && VergeOn;
                void Plants(ShrubRec r)
                {
                    foreach (var q in r.shrubs)
                    {
                        float hsh = CityTrees.Hash01(Mathf.RoundToInt((o.x + q.x) * 4f), Mathf.RoundToInt((o.z + q.z) * 4f), 79);
                        float want = Mathf.Min(q.w * 0.92f, 3.2f);
                        if (!CityShrubs) { Put(o + (Vector3)q, want, hsh); continue; }
                        // (verge-1217 round 3) a single shrub is an evergreen, never the wood's-edge thicket or bramble
                        var g = want >= 2f ? gShrubTall : child == "MedianPlants" && gShrubClip != null && gShrubClip.Length > 0 && hsh < 0.7f ? gShrubClip : gShrubLow;
                        int v = g[Mathf.Min(g.Length - 1, (int)(hsh * g.Length))];
                        float s = Mathf.Clamp(want / Mathf.Max(0.3f, kit.variants[v].height), 0.75f, 1.25f);
                        job.plants.Add(new MeshForest.PoolPlant { pos = o + (Vector3)q, yaw = hsh * 3600f % 360f, scale = s, variant = v });
                        BrushBushes++;
                    }
                    foreach (var (q, run, kind) in r.grass)
                    {
                        int gx = Mathf.RoundToInt((o.x + q.x) * 4f), gz = Mathf.RoundToInt((o.z + q.z) * 4f);
                        float h1 = CityTrees.Hash01(gx, gz, 81), h2 = CityTrees.Hash01(gx, gz, 82), h3 = CityTrees.Hash01(gx, gz, 83);
                        int v; float yaw, s;
                        if (kind == 0)
                        {
                            if (h3 < VergeGap) continue;   // (small gaps in the band)
                            v = gVerge[Mathf.Min(gVerge.Length - 1, (int)(h1 * gVerge.Length))];
                            // the model's +Z off the road as the strip faced it (its run along the road), flipped half the time
                            yaw = Mathf.Atan2(-run.y, run.x) * Mathf.Rad2Deg + (h2 < 0.5f ? 0f : 180f);
                            s = Mathf.Lerp(VergeLowS, VergeHighS, h3);
                        }
                        else
                        {
                            var g = kind == 1 ? gFescue : gBroom;
                            v = g[Mathf.Min(g.Length - 1, (int)(h1 * g.Length))];
                            yaw = h2 * 360f;
                            s = Mathf.Lerp(0.8f, 1.15f, h3);
                        }
                        job.plants.Add(new MeshForest.PoolPlant { pos = o + (Vector3)q, yaw = yaw, scale = s, variant = v });
                        VergePlants++;
                    }
                }
                // (a tile dropped and stood up again, or fitted again, wears the same mesh: its shrubs are out already)
                if (shrubsOut.TryGetValue(m, out var had)) { Plants(had); continue; }
                m.GetVertices(usV); m.GetUVs(0, usUv);
                if (usUv.Count != usV.Count || (usV.Count & 3) != 0) continue;
                // (a card is four vertices: foot, top, top, foot; a shrub is two crossed cards of one foot: cells 2, 3, 4 of the atlas)
                var keepT = new List<int>(usV.Count * 3 / 2);
                var rec = new ShrubRec();
                for (int q = 0; q < usV.Count; q += 4)
                {
                    var uv = (usUv[q] + usUv[q + 2]) * 0.5f;
                    float h = usV[q + 1].y - usV[q].y;
                    // (a weed at a kerb wears a shrub's cell at a hand's height: it stays the card it is)
                    bool shrub = h >= ShrubFromM && (uv.y > 0.5f ? uv.x > 0.5f : uv.x < 0.25f);
                    // (verge-1217) the grass cards: the verge strip (cell 5, one card) and the fescue / switchgrass clumps (cells 0, 1, crossed)
                    if (!shrub && grassHere)
                    {
                        bool strip = uv.y < 0.5f && uv.x > 0.25f && uv.x < 0.75f, clump = uv.y > 0.5f && uv.x < 0.5f;
                        if (strip || clump)
                        {
                            var gf = (usV[q] + usV[q + 3]) * 0.5f;
                            if (clump && q >= 4 && ((usV[q - 4] + usV[q - 1]) * 0.5f - gf).sqrMagnitude < 1e-4f) continue;   // (its second card)
                            var run = usV[q + 3] - usV[q];
                            rec.grass.Add((new Vector4(gf.x, gf.y, gf.z, h), new Vector2(run.x, run.z).normalized, (byte)(strip ? 0 : uv.x < 0.25f ? 1 : 2)));
                            continue;
                        }
                    }
                    if (!shrub) { keepT.Add(q); keepT.Add(q + 1); keepT.Add(q + 2); keepT.Add(q); keepT.Add(q + 2); keepT.Add(q + 3); continue; }
                    var foot = (usV[q] + usV[q + 3]) * 0.5f;
                    if (q >= 4 && ((usV[q - 4] + usV[q - 1]) * 0.5f - foot).sqrMagnitude < 1e-4f) continue;   // (its second card)
                    rec.shrubs.Add(new Vector4(foot.x, foot.y, foot.z, h));
                }
                if (rec.shrubs.Count == 0 && rec.grass.Count == 0) continue;
                rec.tris = m.triangles;
                if (shrubsOut.Count > 512) foreach (var k in new List<Mesh>(shrubsOut.Keys)) if (k == null) shrubsOut.Remove(k);
                shrubsOut[m] = rec;
                // (12-24) not here, in LateUpdate: a picture of this frame may have drawn this mesh already (GpuSafe.cs)
                if (GpuSafe.CardsEarly && Application.isPlaying) cardsOut.Add((m, keepT));
                else m.SetTriangles(keepT, 0, false);
                Plants(rec);
            }
        }

        /// <summary>The understory meshes whose shrub cards leave at the next Update, and what stays in them. (Their shrubs may
        /// stand one frame beside their cards.)</summary>
        readonly List<(Mesh m, List<int> keep)> cardsOut = new List<(Mesh, List<int>)>();

        void Update()
        {
            if (cardsOut.Count == 0) return;
            foreach (var (m, keep) in cardsOut) if (m != null) m.SetTriangles(keep, 0, false);
            cardsOut.Clear();
        }

        /// <summary>The shrubs' cards back in their meshes (the switch turned off, or this component gone).</summary>
        void ShrubCardsBack()
        {
            cardsOut.Clear();
            foreach (var kv in shrubsOut) if (kv.Key != null) kv.Key.SetTriangles(kv.Value.tris, 0, false);
            shrubsOut.Clear();
        }

        void RefitAll()
        {
            ShrubCardsBack();
            foreach (var kv in new List<KeyValuePair<long, CityTrees.TreeTile>>(frames)) if (TileAlive(kv.Key)) Queue(kv.Key, kv.Value);
        }

        // ---- a tile past one slot ----
        readonly Dictionary<long, List<int>> moreSlots = new Dictionary<long, List<int>>();

        /// <summary>A tile's plants into as many slots as they need (the first with the tile's cards). -1: the pool has not the room.</summary>
        int FillTile(MeshForest f, Vector3 c, float rad, Renderer[] cards, List<MeshForest.PoolPlant> plants, List<int> more)
        {
            int need = (plants.Count + f.PoolPerSlot - 1) / f.PoolPerSlot;
            if (f.PoolSlots - f.PoolUsed < need) return -1;
            int first = f.PoolFill(c, rad, cards, plants, out _);
            for (int k = 1; k < need; k++) { int s = f.PoolFill(c, rad, null, plants, out _, k * f.PoolPerSlot); if (s >= 0) more?.Add(s); }
            return first;
        }

        void ReleaseTile(long key)
        {
            if (slotOf.TryGetValue(key, out int s)) { forest.PoolRelease(s); slotOf.Remove(key); }
            if (moreSlots.TryGetValue(key, out var l)) { foreach (int m in l) forest.PoolRelease(m); moreSlots.Remove(key); }
        }
    }
}
