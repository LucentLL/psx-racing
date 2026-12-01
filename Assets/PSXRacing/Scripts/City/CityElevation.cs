using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// Solves road heights and answers ground heights for the city.
    ///
    /// The circuits' rule carries over whole: the land is graded TO the road,
    /// never the other way round. Every edge starts life following the real
    /// ground (the 60 m road grid, see <see cref="RoadBaseY"/>), smoothed and
    /// grade-limited (the USGS 3DEP bare earth averaged over each 60 m cell,
    /// rebuilt from the 30 m land grid since WP-13); then OpenStreetMap's FACTS
    /// turn into structure:
    ///
    ///   bridge=yes on an edge     -> the whole edge is a deck: it holds a
    ///                                straight line between its ends and never
    ///                                pins the land.
    ///   crossing (no shared node) -> the OVER edge takes a hump that clears
    ///                                the under road by <see cref="ClearanceM"/>,
    ///                                approach-graded, merging into a viaduct
    ///                                where humps overlap (I-77 through uptown).
    ///   ...unless the under road is a FREEWAY MAINLINE and the over road a
    ///   surface street, in which case the freeway is dug into a TRENCH under
    ///   it instead. Charlotte's inner freeways (the Belk, Brookshire) run in
    ///   cuts under streets that stay at grade; raising every cross street
    ///   onto an embankment would hump the whole uptown grid.
    ///   water span                -> the road HOLDS its line across the span
    ///                                while the ground is carved to the creek's
    ///                                bed (sampled from 3DEP, WP-04b).
    ///
    /// Stations marked elevated get a deck and piers and NO ground pin; the
    /// ground query pins only to grounded stations, with the circuits' shelf /
    /// sink / blend shape — looked up through the tile-local spatial hash
    /// instead of a whole-track Gaussian, because an O(track) walk is a
    /// non-starter against 25,000 edges.
    /// </summary>
    public static partial class CityElevation
    {
        public const float StationStep = 10f;
        public const float ClearanceM = 5.0f;   // under-side of deck over road below
        public const float DeckThick = 0.55f;
        /// <summary>How far below the tarmac the coarse 8 m lattice sits
        /// inside a road corridor. NOT a kerb any more: it was 0.20 m and the
        /// road's side was a 0.32 m vertical collider face, which made a
        /// 20 cm wall the length of every street in Charlotte (the owner:
        /// "roads sitting cm above the ground do not need rails/walls, they
        /// should meet the ground properly by DOT standards"). The lattice is
        /// now only HIDDEN under the exact verge surface CityMeshes lays
        /// beside every grounded edge (RoadsideRules.CityHideMarginM), and it
        /// is the verge, flush with the tarmac, that the car meets. Half the
        /// old sink is safe only because the allowance under it is now
        /// measured where the lattice actually overshoots: at a SAG
        /// (<see cref="MeasureSags"/>).</summary>
        public const float CorridorSink = RoadsideRules.CityHideMarginM;
        public const float CorridorBlend = 26f;
        /// <summary>Air between a deck's soffit and the land under it. A
        /// bridge is OVER something, and the 60 m DEM sees neither the creek
        /// nor the railway cut it was built to cross: 800 decks tagged
        /// bridge=yes stood on land the DEM called level, and the grass grew
        /// up through the concrete. The land under structure is capped this
        /// far below the soffit, and never raised.</summary>
        public const float UnderDeckAir = 1.2f;
        /// <summary>How far past a grounded corridor its "never above the
        /// tarmac" cap still holds: the diagonal of an 8 m lattice cell, so
        /// no vertex that can touch the pavement's cells sits above it.</summary>
        public const float CapReach = 5f;
        /// <summary>How far outside a DECK's own half width the land is dug
        /// to <see cref="UnderDeckAir"/> under its soffit. It was the whole
        /// corridor plus half the blend (hw + 19.5 m), measured from CLAMPED
        /// segment projections, so every elevated polyline vertex was a disc
        /// that dug 1.75 m pits 15-25 m along the grounded approach beyond
        /// the rails (1,427 approach ends city-wide). The dig is the deck's
        /// footprint now, from true perpendicular feet (and the outer wedge
        /// of a bend INSIDE the structure, which no true foot reaches); past it a deck's
        /// pavement is protected like any other (never under land, the same
        /// <see cref="CapReach"/> band), which is all the at-grade decks
        /// needed.</summary>
        public const float CapPadM = 2f;
        // (FloorFlatM, the 11.5 m every grounded road held its land flat for
        // before it fell at 1V:3H, went with WP-14: a road's FLOOR is now its
        // section's fill - flat across RoadsideRules.CityBenchM, then
        // RoadsideRules.CityFillSlope - see Ground.)
        /// <summary>The longest run, along a road, between two corners of
        /// one 8 m lattice triangle: the cell diagonal. The sag allowance is
        /// measured over chords this long (it bounds the 8 m chords too).</summary>
        public const float SagChordM = 8f * 1.41421356f;
        /// <summary>Above the base ground by this much = on structure, as a
        /// LAST RESORT. It was 1.4 m and it decided most of the decks in the
        /// city: the SRTM grid was min-filtered (6.6 m low on average, 20 m
        /// low beside every valley), so a road on any hillside stood proud
        /// of the "ground" and became a floating slab with rails. Decks now
        /// come from the facts (<see cref="MarkStructure"/>); a road merely
        /// above the terrain is an EMBANKMENT and the ground is graded up to
        /// it. This margin only catches an untagged viaduct.</summary>
        public const float ElevMarginM = 3.5f;
        /// <summary>Stations the <see cref="ElevMarginM"/> last resort made
        /// structure in the last solve (the audit's TerrainFidelity reports
        /// it: real hills put more roads above the 60 m grid).</summary>
        public static int MarginStructureStations { get; private set; }
        /// <summary>Of those, on a twin deck's edge or one meeting it at a
        /// node (plan B1: what the twin holds can have lifted).</summary>
        public static int MarginStationsNearTwins { get; private set; }

        // ------------------------------------------------------------------
        //  Water (WP-04b). The exporter samples each creek's BED from USGS
        //  3DEP 1/3" every 20 m along the county's (or 3DHP's) surveyed line
        //  and makes it fall downstream (section WBED). The ground is carved
        //  to it: a flat floor under the water, then banks at 1V:2H until
        //  they meet the land. It replaced a fixed 3.6 m carve along RG2's
        //  traced lines, which sat 3-8 m high in valleys the old grid had
        //  filled, and would have dug a second trench into the valleys the
        //  real ground now shows. The numbers below are the whole shape.
        // ------------------------------------------------------------------
        /// <summary>The water surface stands this far under the sampled bed
        /// (the 10 m pixels straddle the channel, so the bed reads high).</summary>
        public const float WaterBelowBed = 0.1f;
        /// <summary>A creek's carved floor, under its water surface: deep
        /// enough that the 8 m lattice, which only meets the floor at its
        /// vertices, still shows water along the whole line.</summary>
        public const float CarveBelowWater = 0.8f;
        /// <summary>A creek's flat floor reaches this far each side of its
        /// line: the lattice's half diagonal at least, so the vertex nearest
        /// any point of the line is on the floor.</summary>
        public const float CreekFlatMin = 6f, CreekFlatPad = 3f;
        /// <summary>The bank, from the floor's edge up to the land.</summary>
        public const float BankSlope = 0.5f;
        /// <summary>A ravine (a small stream: no water, no span) is carved
        /// this far under its bed, with a floor this wide each side.</summary>
        public const float RavineBelowBed = 0.4f, RavineFlat = 3f;
        /// <summary>No carve past this distance from a line (the query box
        /// of <see cref="Ground"/>).</summary>
        public const float CarveReachM = 36f;
        /// <summary>A lake's surface under its level in the hydro-flattened
        /// 3DEP (WBED's one value for a lake).</summary>
        public const float LakeBelowLevel = 0.3f;

        /// <summary>A water span's soffit stands at least this far over the
        /// water under it (WP-25's figure). The span is lifted to it, with
        /// 4.5% approaches, like a crossing's hump: the water is at its real
        /// level since WP-04b, and a road the 60 m grid averages down into a
        /// valley (I-485 over Reedy Creek's tributary, on a fill the grid
        /// cannot see) would otherwise have the creek standing over its deck.</summary>
        public const float WaterDeckClearM = 1.0f;
        /// <summary>The water surface under each water span (NaN where no
        /// water is found), measured once per solve.</summary>
        static float[] spanWaterY;
        static bool[] spanLifted;
        public static float SpanWaterY(int span) => spanWaterY != null && span < spanWaterY.Length ? spanWaterY[span] : float.NaN;
        /// <summary>Water spans the solve lifted to clear their water, and
        /// the most any was lifted, for the audit.</summary>
        public static int SpansLiftedForWater { get; private set; }
        public static float SpanWaterLiftMax { get; private set; }

        public static float CreekFlatHalf(CityMap.Water w) => Mathf.Max(CreekFlatMin, w.width * 0.5f + CreekFlatPad);

        /// <summary>The bed, metres above the datum, at arc length
        /// <paramref name="s"/> along the water's line; NaN without WBED.
        /// Samples stand every bedStep metres from the first point, and the
        /// last one at the line's end.</summary>
        public static float BedYAt(CityMap.Water w, float s)
        {
            var b = w.bedY;
            if (b == null || b.Length == 0) return float.NaN;
            if (b.Length == 1 || !(w.bedStep > 0f)) return b[0];
            int last = b.Length - 1;
            float sLast = (last - 1) * w.bedStep;
            if (s >= sLast)
                return Mathf.Lerp(b[last - 1], b[last], Mathf.Clamp01((s - sLast) / Mathf.Max(1e-3f, w.length - sLast)));
            float f = Mathf.Max(0f, s) / w.bedStep;
            int k = Mathf.Min(last - 1, (int)f);
            return Mathf.Lerp(b[k], b[k + 1], f - k);
        }

        /// <summary>A creek's water surface at arc length s (above the datum),
        /// or the old fixed rule where the data has no bed.</summary>
        public static float CreekSurfaceY(CityMap.Water w, float s, Vector2 p)
        {
            float bed = BedYAt(w, s);
            return float.IsNaN(bed) ? RiverSurfaceY(p.x, p.y) : bed - WaterBelowBed;
        }

        /// <summary>Distance from p to segment si of a water line, and the
        /// arc length of the foot.</summary>
        public static float WaterFoot(CityMap.Water w, int si, Vector2 p, out float s)
        {
            if (si + 1 >= w.pts.Length) si = Mathf.Max(0, w.pts.Length - 2);
            Vector2 a = w.pts[si], d = w.pts[si + 1] - a;
            float L2 = d.sqrMagnitude;
            float t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, d) / L2) : 0f;
            s = w.s[si] + Mathf.Sqrt(L2) * t;
            return Vector2.Distance(p, a + d * t);
        }

        const float ApproachGrade = 0.045f;

        /// <summary>
        /// How far an approach has fallen below its apex at distance d, on a
        /// road whose crests need radius r (<see cref="CrestRadius"/>). It was
        /// d x ApproachGrade, a TENT: a crossing's hump, a raised node's cone
        /// and a water span's plateau met their 4.5% approaches at an apex, a
        /// 9% crest a car at speed leaves the road over (the launch audit's
        /// commonest cause). Now the apex is a vertical curve: a parabola from
        /// level to the approach grade over ApproachGrade x r, then the same
        /// 4.5%. Never lower than the tent (d^2/2r &lt;= d g for d &lt;= g r, and
        /// the line beyond runs g^2 r/2 above it), so every clearance the tent
        /// held still holds.
        /// </summary>
        static float ApproachDrop(float d, float r)
        {
            if (!VerticalCurvesOn) return Mathf.Max(0f, d) * ApproachGrade;   // the tent, as it was (PSX_CITY_VCURVES=0)
            if (d <= 0f) return 0f;
            float d1 = ApproachGrade * r;
            return d <= d1 ? d * d / (2f * r) : ApproachGrade * d - 0.5f * ApproachGrade * d1;
        }

        /// <summary>The race routes' edges (their crests are judged at race
        /// speed), for the solve that is running.</summary>
        static bool[] routeEdge;
        static float CrestR(CityMap.Edge e) => CrestRadius(e, routeEdge != null && e.index < routeEdge.Length && routeEdge[e.index]);
        /// <summary>A crossing closer than this to the end of the freeway
        /// edge is AT the junction, not near it; the hump rule keeps it.</summary>
        const float TrenchEndM = 20f;

        static float MaxGrade(CityMap.Edge e) =>
            e.cls >= 5 && !e.link ? 0.04f : e.link ? 0.08f : e.cls == 4 ? 0.05f : e.cls == 0 ? 0.08f : 0.065f;

        // ------------------------------------------------------------------
        //  Base terrain: the real one. A 30 m grid baked by the exporter from
        //  USGS 3DEP 1/3" bare earth, each node the mean of its 30 m cell
        //  (WP-13; 60 m from WP-04, and before that the AWS skadi tiles,
        //  opened, closed and blurred flat), bilinear per query. Heights are
        //  metres above the DATUM, pinned at 97.0 m ASL (WP-02; it used to be
        //  the grid's lowest point less two metres, and would have moved with
        //  the ground), so world y = 0 is 97 m ASL.
        //
        //  PDEM v3 (WP-13): u32 'PDEM' | i32 3 | u32 nx, nz | f32 x0, z0,
        //  cell, base, scale | u32 B, nbx, nbz | u32 off[nbx*nbz + 1] |
        //  payload. The grid is cut into blocks of B x B cells (B + 1 nodes a
        //  side, one node shared with the next block, so a cell never
        //  straddles two), each node a zigzag varint residual against a
        //  planar prediction from the nodes before it (tools/city/lib/
        //  pdem3.mjs writes it). The compressed blob is all that stays
        //  resident: a block is decoded when a query first lands in it, into
        //  a cache of BlockCacheSlots blocks (a tile build touches one to
        //  four), so the whole u16 grid (5.9 MB at 30 m) is never held.
        //
        //  PDEM v2 / v1 (a plain nx*nz u16 grid after the header; v1 without
        //  the scale, 0.1 hard-coded) are still read: the grid is then one
        //  resident array, as it was.
        // ------------------------------------------------------------------
        const uint MagicDem = 0x4D454450;   // "PDEM"
        static bool demTried;
        static int demNX, demNZ, demVersion;
        static float demX0, demZ0, demCell, demBase, demScale = 0.1f;
        /// <summary>v1/v2: the whole grid.</summary>
        static ushort[] dem;
        /// <summary>v3: the blocks' bytes, where their payload starts, and
        /// each block's offset into it.</summary>
        static byte[] demBlob;
        static int demPay, demB, demNBX, demNBZ;
        static int[] demOff;
        /// <summary>v3: how many decoded blocks are held. 128 blocks of
        /// 33 x 33 nodes are 279 KB; the road grid's one pass over the city
        /// (BuildRoadDem) walks a row of 51 blocks at a time.</summary>
        public const int BlockCacheSlots = 128;
        static ushort[][] slotData;
        static int[] slotBlock, blockSlot;
        static int slotHand;
        /// <summary>Blocks decoded since the grid loaded (the budget probe's
        /// cache census).</summary>
        public static long BlockDecodes { get; private set; }

        static bool DemLoaded => dem != null || demBlob != null;

        static void EnsureDem()
        {
            if (demTried) return;
            if (!CharlotteData.Ready) return;   // not yet downloaded: try again later, never cache the miss
            demTried = true;
            var ta = CharlotteData.Load("charlotte_dem");
            if (ta == null) { Debug.LogWarning("[City] charlotte_dem.bytes missing — using value-noise terrain"); return; }
            // Take the bytes and let the asset go BEFORE the grid is built,
            // so the TextAsset's copy and the grid are never both held.
            byte[] bytes = ta.bytes;
            Resources.UnloadAsset(ta);
            LoadDem(bytes);
        }

        /// <summary>
        /// Install a height grid from PDEM bytes (v1, v2 or v3), wherever they
        /// came from: Resources today (<see cref="EnsureDem"/>), a separately
        /// downloaded Charlotte data file later (plan WP-29, critic C46). v3
        /// keeps the bytes themselves (the blocks decode from them on demand);
        /// v1/v2's u16 payload is block-copied, not read one value at a time.
        /// Returns false (and keeps the previous grid) on a bad header.
        /// </summary>
        public static bool LoadDem(byte[] bytes)
        {
            demTried = true;
            if (bytes == null || bytes.Length < 32) { Debug.LogError("[City] charlotte_dem.bytes: too short"); return false; }
            int version, nx, nz, headLen;
            float x0, z0, cell, bas, scale;
            int B = 0, nbx = 0, nbz = 0;
            int[] off = null;
            using (var r = new BinaryReader(new MemoryStream(bytes)))
            {
                if (r.ReadUInt32() != MagicDem) { Debug.LogError("[City] charlotte_dem.bytes: bad magic"); return false; }
                version = r.ReadInt32();
                if (version < 1 || version > 3) { Debug.LogError("[City] charlotte_dem.bytes: version " + version + " (reader knows 1, 2 and 3)"); return false; }
                nx = r.ReadInt32(); nz = r.ReadInt32();
                x0 = r.ReadSingle(); z0 = r.ReadSingle(); cell = r.ReadSingle(); bas = r.ReadSingle();
                scale = version >= 2 ? r.ReadSingle() : 0.1f;
                if (version >= 3)
                {
                    B = r.ReadInt32(); nbx = r.ReadInt32(); nbz = r.ReadInt32();
                    if (B < 1 || nbx != (nx - 2) / Mathf.Max(1, B) + 1 || nbz != (nz - 2) / Mathf.Max(1, B) + 1 || (long)12 * 4 + 4L * (nbx * nbz + 1) > bytes.Length)
                    { Debug.LogError($"[City] charlotte_dem.bytes: v3 block table {nbx} x {nbz} of {B} does not fit a {nx} x {nz} grid"); return false; }
                    off = new int[nbx * nbz + 1];
                    for (int k = 0; k < off.Length; k++) off[k] = (int)r.ReadUInt32();
                }
                headLen = (int)r.BaseStream.Position;
            }
            if (nx < 2 || nz < 2 || !(cell > 0f) || !(scale > 0f))
            {
                Debug.LogError($"[City] charlotte_dem.bytes: header says {nx} x {nz} (cell {cell}, scale {scale})");
                return false;
            }
            if (version >= 3)
            {
                if (headLen + (long)off[off.Length - 1] != bytes.Length)
                {
                    Debug.LogError($"[City] charlotte_dem.bytes: v3 index says {off[off.Length - 1]} bytes of blocks, the file holds {bytes.Length - headLen}");
                    return false;
                }
                demBlob = bytes; demPay = headLen; demOff = off; demB = B; demNBX = nbx; demNBZ = nbz;
                blockSlot = new int[nbx * nbz];
                for (int k = 0; k < blockSlot.Length; k++) blockSlot[k] = -1;
                slotData = new ushort[BlockCacheSlots][];
                slotBlock = new int[BlockCacheSlots];
                for (int k = 0; k < BlockCacheSlots; k++) slotBlock[k] = -1;
                slotHand = 0;
                BlockDecodes = 0;
                dem = null;
            }
            else
            {
                long want = (long)nx * nz * 2;
                if (headLen + want != bytes.Length)
                {
                    Debug.LogError($"[City] charlotte_dem.bytes: header says {nx} x {nz} (cell {cell}, scale {scale}) but holds {bytes.Length - headLen} bytes of grid");
                    return false;
                }
                var grid = new ushort[nx * nz];
                if (System.BitConverter.IsLittleEndian) System.Buffer.BlockCopy(bytes, headLen, grid, 0, (int)want);
                else for (int i = 0; i < grid.Length; i++) grid[i] = (ushort)(bytes[headLen + 2 * i] | bytes[headLen + 2 * i + 1] << 8);
                dem = grid;
                demBlob = null; demOff = null; blockSlot = null; slotData = null; slotBlock = null;
            }
            demVersion = version;
            demNX = nx; demNZ = nz; demX0 = x0; demZ0 = z0; demCell = cell; demBase = bas; demScale = scale;
            return true;
        }

        /// <summary>The decoded block (bx, bz), <paramref name="w"/> nodes a
        /// row: from the cache, or decoded into the next slot round.</summary>
        static ushort[] Block(int bx, int bz, out int w)
        {
            w = Mathf.Min(demB, demNX - 1 - bx * demB) + 1;
            int id = bz * demNBX + bx;
            int slot = blockSlot[id];
            if (slot >= 0) return slotData[slot];
            slot = slotHand;
            slotHand = (slotHand + 1) % BlockCacheSlots;
            if (slotBlock[slot] >= 0) blockSlot[slotBlock[slot]] = -1;
            var data = slotData[slot] ??= new ushort[(demB + 1) * (demB + 1)];
            int h = Mathf.Min(demB, demNZ - 1 - bz * demB) + 1;
            int p = demPay + demOff[id];
            var src = demBlob;
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                {
                    uint z = 0; int sh = 0; byte c;
                    do { c = src[p++]; z |= (uint)(c & 0x7F) << sh; sh += 7; } while ((c & 0x80) != 0);
                    int res = (z & 1) != 0 ? -(int)((z + 1) >> 1) : (int)(z >> 1);
                    int k = j * w + i;
                    int pred = i == 0 && j == 0 ? 0
                             : j == 0 ? data[k - 1]
                             : i == 0 ? data[k - w]
                             : data[k - 1] + data[k - w] - data[k - w - 1];
                    data[k] = (ushort)(pred + res);
                }
            slotBlock[slot] = id;
            blockSlot[id] = slot;
            BlockDecodes++;
            return data;
        }

        /// <summary>One grid node's stored step (v1/v2 array or v3 block).</summary>
        static int Node(int ix, int iz)
        {
            if (dem != null) return dem[iz * demNX + ix];
            int bx = Mathf.Min(ix / demB, demNBX - 1), bz = Mathf.Min(iz / demB, demNBZ - 1);
            var blk = Block(bx, bz, out int w);
            return blk[(iz - bz * demB) * w + ix - bx * demB];
        }

        /// <summary>Metres per stored height step (the PDEM header's scale).</summary>
        public static float DemScale { get { EnsureDem(); return DemLoaded ? demScale : 0f; } }
        /// <summary>Metres between the grid's nodes (30 since WP-13).</summary>
        public static float DemCellM { get { EnsureDem(); return DemLoaded ? demCell : 0f; } }
        public static int DemVersion { get { EnsureDem(); return DemLoaded ? demVersion : 0; } }
        /// <summary>What the grid holds resident: v3's compressed blob and the
        /// decoded block cache, or v1/v2's whole array.</summary>
        public static long DemResidentBytes
        {
            get
            {
                EnsureDem();
                if (dem != null) return dem.LongLength * 2;
                if (demBlob == null) return 0;
                long n = demBlob.LongLength + (demOff.LongLength + blockSlot.LongLength + slotBlock.LongLength) * 4;
                foreach (var s in slotData) if (s != null) n += s.LongLength * 2;
                return n;
            }
        }

        /// <summary>The DEM's datum in metres above sea level: add it to a
        /// world y to get an altitude. 0 without a DEM.</summary>
        public static float DatumASL { get { EnsureDem(); return DemLoaded ? demBase : 0f; } }
        public static bool HasDem { get { EnsureDem(); return DemLoaded; } }

        public static float BaseY(float x, float z)
        {
            EnsureDem();
            if (!DemLoaded) return NoiseY(x, z);
            x /= CityMap.LayoutScale; z /= CityMap.LayoutScale;
            float fx = (x - demX0) / demCell, fz = (z - demZ0) / demCell;
            int ix = Mathf.Clamp(Mathf.FloorToInt(fx), 0, demNX - 2);
            int iz = Mathf.Clamp(Mathf.FloorToInt(fz), 0, demNZ - 2);
            float tx = Mathf.Clamp01(fx - ix), tz = Mathf.Clamp01(fz - iz);
            float a, b, c, d;
            if (dem != null)
            {
                a = dem[iz * demNX + ix]; b = dem[iz * demNX + ix + 1];
                c = dem[(iz + 1) * demNX + ix]; d = dem[(iz + 1) * demNX + ix + 1];
            }
            else
            {
                // ix <= nx - 2, so the cell's four nodes are in this one block
                int bx = Mathf.Min(ix / demB, demNBX - 1), bz = Mathf.Min(iz / demB, demNBZ - 1);
                var blk = Block(bx, bz, out int w);
                int k = (iz - bz * demB) * w + ix - bx * demB;
                a = blk[k]; b = blk[k + 1]; c = blk[k + w]; d = blk[k + w + 1];
            }
            return ((a * (1f - tx) + b * tx) * (1f - tz) + (c * (1f - tx) + d * tx) * tz) * demScale;
        }

        // ------------------------------------------------------------------
        //  THE ROADS' GROUND (WP-04). The solve reads the grid through a
        //  Gaussian of RoadDemSigmaCells cells of a 60 m grid; the land
        //  (Ground) reads the 30 m grid raw. On the real 3DEP ground two
        //  carriageways 20-40 m apart, or a ramp and the road it runs inside,
        //  sampled the grid's local slope at their own centrelines and came
        //  out at different heights (1.85 m between I-277's squeezed
        //  carriageways, a 2.5 m step where a slip lane changes host), which
        //  the filtered grid had hidden. Smoothing what the ROADS read, not
        //  the land, puts every road that shares a hillside on the same hill;
        //  the roadside grading still meets the real land beside them. WP-06
        //  replaces it with measured road profiles (plan R2).
        //
        //  WP-13: the roads keep reading a 60 m grid. It is rebuilt from the
        //  30 m nodes with the [1/4, 1/2, 1/4] weights each way, which is the
        //  60 m cell's area mean again (a 60 m cell is its own 30 m cell and
        //  half of each neighbour's), so the solved roads stay where WP-04 put
        //  them and only the land beside them gains the finer ground. It also
        //  keeps the one transient array at 811 x 916 floats (3 MB) instead of
        //  the 30 m grid's 12 MB.
        // ------------------------------------------------------------------
        public static float RoadDemSigmaCells = ReadRoadSigma();
        static float ReadRoadSigma()
        {
            // a measuring override (nothing sets it in a build)
            var v = System.Environment.GetEnvironmentVariable("PSX_CITY_ROADSIGMA");
            return v != null && float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f) ? f : RoadDemSigmaDefault;
        }
        public const float RoadDemSigmaDefault = 0.8f;
        /// <summary>The cell of the grid the roads read (see above).</summary>
        public const float RoadGridCellM = 60f;
        static float[] roadDem;
        static int roadNX, roadNZ;
        static float roadCell;

        /// <summary>The grid the solve reads (see RoadDemSigmaCells), built at
        /// the start of a solve and dropped at its end.</summary>
        static void BuildRoadDem()
        {
            roadDem = null;
            if (!DemLoaded || !(RoadDemSigmaCells > 0.05f)) return;
            // 30 m nodes -> the 60 m grid (every second node, 1-2-1 each way)
            int f = Mathf.Max(1, Mathf.RoundToInt(RoadGridCellM / demCell));
            if (f != 1 && f != 2) f = 1;
            int nx = (demNX - 1) / f + 1, nz = (demNZ - 1) / f + 1;
            // ONE grid-sized array (3 MB for 811 x 916): the coarse grid is
            // built into it, its rows are blurred through a row buffer, then
            // each column in place through a column buffer. A second full
            // array would be 3 MB more of a phone's WebGL heap at load, which
            // never shrinks.
            var outp = new float[nx * nz];
            if (f == 1)
            {
                for (int z = 0; z < nz; z++) for (int x = 0; x < nx; x++) outp[z * nx + x] = Node(x, z);
            }
            else
            {
                // row by row of 30 m nodes, so the block cache walks one row of
                // blocks at a time; each node adds its weight to the coarse
                // nodes it belongs to, and the edges divide by what they got
                for (int iz = 0; iz < demNZ; iz++)
                {
                    int z0 = iz / 2; bool zOdd = (iz & 1) != 0;
                    for (int ix = 0; ix < demNX; ix++)
                    {
                        float v = Node(ix, iz);
                        int x0 = ix / 2; bool xOdd = (ix & 1) != 0;
                        if (!zOdd)
                        {
                            if (!xOdd) outp[z0 * nx + x0] += 0.25f * v;
                            else { outp[z0 * nx + x0] += 0.125f * v; if (x0 + 1 < nx) outp[z0 * nx + x0 + 1] += 0.125f * v; }
                        }
                        else
                        {
                            for (int zz = z0; zz <= z0 + 1 && zz < nz; zz++)
                            {
                                if (!xOdd) outp[zz * nx + x0] += 0.125f * v;
                                else { outp[zz * nx + x0] += 0.0625f * v; if (x0 + 1 < nx) outp[zz * nx + x0 + 1] += 0.0625f * v; }
                            }
                        }
                    }
                }
                // an edge node lost the half of its kernel outside the grid
                for (int z = 0; z < nz; z++)
                {
                    float wz = z == 0 || z == nz - 1 ? 0.75f : 1f;
                    for (int x = 0; x < nx; x++)
                        outp[z * nx + x] /= wz * (x == 0 || x == nx - 1 ? 0.75f : 1f);
                }
            }
            float sg = RoadDemSigmaCells;
            int r = Mathf.CeilToInt(sg * 3f);
            var k = new float[2 * r + 1];
            float ks = 0f;
            for (int i = -r; i <= r; i++) { k[i + r] = Mathf.Exp(-0.5f * i * i / (sg * sg)); ks += k[i + r]; }
            for (int i = 0; i < k.Length; i++) k[i] /= ks;
            var row = new float[nx];
            for (int z = 0; z < nz; z++)
            {
                System.Array.Copy(outp, z * nx, row, 0, nx);
                for (int x = 0; x < nx; x++)
                {
                    float acc = 0f;
                    for (int i = -r; i <= r; i++) acc += k[i + r] * row[Mathf.Clamp(x + i, 0, nx - 1)];
                    outp[z * nx + x] = acc;
                }
            }
            var col = new float[nz];
            for (int x = 0; x < nx; x++)
            {
                for (int z = 0; z < nz; z++) col[z] = outp[z * nx + x];
                for (int z = 0; z < nz; z++)
                {
                    float acc = 0f;
                    for (int i = -r; i <= r; i++) acc += k[i + r] * col[Mathf.Clamp(z + i, 0, nz - 1)];
                    outp[z * nx + x] = acc * demScale;
                }
            }
            roadNX = nx; roadNZ = nz; roadCell = demCell * f;
            roadDem = outp;
        }

        /// <summary>The ground as the road solve reads it: <see cref="BaseY"/>
        /// through the roads' Gaussian while a solve runs.</summary>
        public static float RoadBaseY(float x, float z)
        {
            if (roadDem == null) return BaseY(x, z);
            x /= CityMap.LayoutScale; z /= CityMap.LayoutScale;
            float fx = (x - demX0) / roadCell, fz = (z - demZ0) / roadCell;
            int ix = Mathf.Clamp(Mathf.FloorToInt(fx), 0, roadNX - 2);
            int iz = Mathf.Clamp(Mathf.FloorToInt(fz), 0, roadNZ - 2);
            float tx = Mathf.Clamp01(fx - ix), tz = Mathf.Clamp01(fz - iz);
            float a = roadDem[iz * roadNX + ix], b = roadDem[iz * roadNX + ix + 1];
            float c = roadDem[(iz + 1) * roadNX + ix], d = roadDem[(iz + 1) * roadNX + ix + 1];
            return (a * (1f - tx) + b * tx) * (1f - tz) + (c * (1f - tx) + d * tx) * tz;
        }

        /// <summary>How far apart two carriageways of one divided road may be
        /// and still read one terrain line (see <see cref="PairedRoadBaseY"/>).</summary>
        public const float PairReachM = 45f;
        /// <summary>Stations and nodes that read the ground at a divided
        /// road's midline in the last solve.</summary>
        public static int PairedStations { get; private set; }
        /// <summary>Per edge, the edges that may be its opposite carriageway
        /// (see <see cref="PairedRoadBaseY"/>): one-way, not a ramp, the same
        /// name, their boxes within <see cref="PairReachM"/>. Found once per
        /// solve by name, so a station tests a handful of edges instead of
        /// querying the segment hash (that query cost the solve 0.4 s).</summary>
        static int[][] pairCands;
        /// <summary>Per candidate edge, the box of every block of
        /// <see cref="PairBlock"/> segments, so a station skips the blocks
        /// that cannot hold its foot (I-485's edges run to hundreds of
        /// points).</summary>
        static Rect[][] pairBlocks;
        const int PairBlock = 16;

        static bool PairCarriageway(CityMap.Edge e) => e.oneway && !e.link && !string.IsNullOrEmpty(e.name);

        static void BuildPairCandidates(CityMap map)
        {
            pairCands = new int[map.edges.Length][];
            pairBlocks = new Rect[map.edges.Length][];
            var byName = new Dictionary<string, List<int>>();
            foreach (var o in map.edges)
            {
                if (!PairCarriageway(o) || o.pts.Length < 2) continue;
                if (!byName.TryGetValue(o.name, out var l)) byName[o.name] = l = new List<int>();
                l.Add(o.index);
                int segs = o.pts.Length - 1, nb = (segs + PairBlock - 1) / PairBlock;
                var blocks = new Rect[nb];
                for (int b = 0; b < nb; b++)
                {
                    int s0 = b * PairBlock, s1 = Mathf.Min(segs, s0 + PairBlock);
                    Vector2 mn = o.pts[s0], mx = o.pts[s0];
                    for (int k = s0 + 1; k <= s1; k++) { mn = Vector2.Min(mn, o.pts[k]); mx = Vector2.Max(mx, o.pts[k]); }
                    blocks[b] = Rect.MinMaxRect(mn.x, mn.y, mx.x, mx.y);
                }
                pairBlocks[o.index] = blocks;
            }
            var box = new Rect[map.edges.Length];
            foreach (var l in byName.Values)
                foreach (int i in l)
                {
                    var o = map.edges[i];
                    Vector2 mn = o.pts[0], mx = o.pts[0];
                    foreach (var q in o.pts) { mn = Vector2.Min(mn, q); mx = Vector2.Max(mx, q); }
                    box[i] = Rect.MinMaxRect(mn.x - PairReachM, mn.y - PairReachM, mx.x + PairReachM, mx.y + PairReachM);
                }
            var tmp = new List<int>();
            foreach (var e in map.edges)
            {
                if (!PairCarriageway(e) || e.cls < 2 || !byName.TryGetValue(e.name, out var l)) continue;
                tmp.Clear();
                foreach (int i in l)
                    if (i != e.index && box[i].Overlaps(box[e.index])) tmp.Add(i);
                if (tmp.Count > 0) pairCands[e.index] = tmp.ToArray();
            }
        }

        /// <summary>
        /// The roads' ground under a carriageway of a DIVIDED road, read at
        /// the midline between it and its opposite carriageway: the nearest
        /// one-way, non-ramp edge of the same name within
        /// <see cref="PairReachM"/>, running the other way. Both carriageways
        /// then climb the same hill. On the real ground (WP-04) the two sides
        /// of I-77, I-85 or I-277 read the grid's slope 20-40 m apart and
        /// solved up to a metre apart, which squeezed carriageways show as an
        /// open edge between them. Anything else reads
        /// <see cref="RoadBaseY"/> at its own point.
        /// </summary>
        static float PairedRoadBaseY(CityMap map, CityMap.Edge e, Vector2 p, Vector2 dir)
        {
            var cands = pairCands != null && e.index < pairCands.Length ? pairCands[e.index] : null;
            if (cands == null) return RoadBaseY(p.x, p.y);
            float best = PairReachM; Vector2 q = p; bool found = false;
            foreach (int oi in cands)
            {
                var o = map.edges[oi];
                var blocks = pairBlocks[oi];
                for (int si = 0; si + 1 < o.pts.Length; si++)
                {
                    if (si % PairBlock == 0)
                    {
                        var bb = blocks[si / PairBlock];
                        if (p.x < bb.xMin - best || p.x > bb.xMax + best || p.y < bb.yMin - best || p.y > bb.yMax + best)
                        { si += PairBlock - 1; continue; }
                    }
                    Vector2 a = o.pts[si], d = o.pts[si + 1] - a;
                    // a cheap reject before the foot: both ends past the reach on one side
                    if ((a.x < p.x - best && a.x + d.x < p.x - best) || (a.x > p.x + best && a.x + d.x > p.x + best) ||
                        (a.y < p.y - best && a.y + d.y < p.y - best) || (a.y > p.y + best && a.y + d.y > p.y + best)) continue;
                    float L2 = d.sqrMagnitude;
                    if (L2 < 1e-6f) continue;
                    if (Vector2.Dot(d / Mathf.Sqrt(L2), dir) > -0.85f) continue;   // not running the other way
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, d) / L2);
                    var f = a + d * t;
                    float dist = Vector2.Distance(p, f);
                    if (dist < best) { best = dist; q = f; found = true; }
                }
            }
            if (!found) return RoadBaseY(p.x, p.y);
            PairedStations++;
            var m = (p + q) * 0.5f;
            return RoadBaseY(m.x, m.y);
        }

        static float NoiseY(float x, float z)
        {
            return ValueNoise(x, z, 1701f) * 8.0f
                 + ValueNoise(x + 9173f, z - 4711f, 613f) * 4.2f
                 + ValueNoise(x - 3137f, z + 8291f, 211f) * 1.5f;
        }

        static float ValueNoise(float x, float z, float wavelength)
        {
            float fx = x / wavelength, fz = z / wavelength;
            int ix = Mathf.FloorToInt(fx), iz = Mathf.FloorToInt(fz);
            float tx = fx - ix, tz = fz - iz;
            tx = tx * tx * (3f - 2f * tx);
            tz = tz * tz * (3f - 2f * tz);
            float a = Hash01(ix, iz), b = Hash01(ix + 1, iz);
            float c = Hash01(ix, iz + 1), d = Hash01(ix + 1, iz + 1);
            return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), tz) * 2f - 1f;
        }

        static float Hash01(int x, int z)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + z * 668265263) + 1442695041u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }

        // ------------------------------------------------------------------
        //  The solve, at load.
        // ------------------------------------------------------------------
        /// <summary>Which crossings the solver actually enforced after the
        /// mutual-conflict prune. The audit reads this: judging a pruned
        /// crossing by the clearance rule it was excused from is a false FAIL.</summary>
        public static bool[] EnforcedCrossings { get; private set; }
        /// <summary>Crossings solved as a trench under the over road rather
        /// than a hump over the under road. For the audit and the preview.</summary>
        public static bool[] TrenchedCrossings { get; private set; }
        public static int TrenchCount { get; private set; }
        /// <summary>Per crossing (plan B2, the PROFILE report): why a
        /// crossing whose under road is a freeway mainline was NOT dug into a
        /// trench; null where it was, and where the rule never applied (the
        /// under road is no freeway mainline).</summary>
        public static string[] TrenchWhy { get; private set; }
        /// <summary>One line on the last solve's trench decisions (plan B2),
        /// for the PROFILE report; null before B2's group rule.</summary>
        public static string TrenchDecisionReport { get; private set; }

        /// <summary>Where the last solve spent its time (ms per phase), for
        /// the budget probe.</summary>
        public static string LastSolvePhases { get; private set; } = "";

        /// <summary>For the launch audit (Editor/CityLaunchAudit): keep each
        /// edge's station profile as the terrain gave it (step 1, before any
        /// trench, seat, raise or cone), so a crest can be traced to the pass
        /// that made it and the solve's distance from the survey measured.
        /// Off in the game.</summary>
        public static bool KeepTerrainProfiles;
        public static float[][] TerrainProfiles { get; private set; }

        public static void Solve(CityMap map)
        {
            var phaseClock = System.Diagnostics.Stopwatch.StartNew();
            var phases = new System.Text.StringBuilder();
            void Phase(string name) { HTrace(map, name); phases.Append(name).Append(' ').Append(phaseClock.ElapsedMilliseconds).Append(", "); phaseClock.Restart(); }
            // the drawn profile is the presentation pass's, after the solve:
            // nothing in the solve may read it (see CityElevation.VSmooth.cs)
            foreach (var e in map.edges) { e.vS = null; e.vY = null; }
            rprfData = map.measuredEdges > 0;
            realData = map.measuredEdges * 10 >= map.edges.Length * 9;
            nodeYSolved = null;
            crossingOn = null;
            crossingTarget = null;
            routeEdge = new bool[map.edges.Length];
            if (map.routes != null) foreach (var rt in map.routes) foreach (int ei in rt.edges) routeEdge[ei] = true;
            EnsureDem();
            BuildRoadDem();
            Phase("road grid");
            BuildPairCandidates(map);
            PrepareWater(map);
            Phase("pairs+water");
            map.nodeY = new float[map.nodes.Length];
            PairedStations = 0;
            for (int i = 0; i < map.nodes.Length; i++)
            {
                // a node of a divided road reads the midline too, through its
                // first carriageway arm (its ends must agree with the stations)
                map.nodeY[i] = RoadBaseY(map.nodes[i].x, map.nodes[i].y);
                foreach (int ei in map.nodeEdges[i])
                {
                    var ne = map.edges[ei];
                    if (!ne.oneway || ne.link || ne.cls < 2 || ne.length < 1f) continue;
                    var dir = ne.a == i ? ne.TangentAt(0f) : ne.TangentAt(ne.length);
                    map.nodeY[i] = PairedRoadBaseY(map, ne, map.nodes[i], dir);
                    break;
                }
            }
            // THE MEASURED PROFILES (section RPRF, leftover item 1): a node a
            // measured road reaches stands where the lidar puts that road's
            // end (every measured arm ends on one height: the exporter pins
            // them), and the unmeasured streets there blend to it below
            MeasuredStations = 0; MeasuredCutCount = 0;
            measuredNodeY = null;
            heightTouched = null;
            MeasuredEasedNodes = 0;
            if (RprfOn && map.measuredEdges > 0)
            {
                var landNodeY = (float[])map.nodeY.Clone();
                measuredNodeY = new float[map.nodes.Length];
                for (int i = 0; i < measuredNodeY.Length; i++) measuredNodeY[i] = float.NaN;
                foreach (var e in map.edges)
                {
                    if (!Measured(e)) continue;
                    if (float.IsNaN(measuredNodeY[e.a])) { measuredNodeY[e.a] = e.mY[0]; map.nodeY[e.a] = e.mY[0]; }
                    if (float.IsNaN(measuredNodeY[e.b])) { measuredNodeY[e.b] = e.mY[e.mY.Length - 1]; map.nodeY[e.b] = e.mY[e.mY.Length - 1]; }
                }
                heightTouched = new bool[map.nodes.Length];
                for (int i = 0; i < measuredNodeY.Length; i++) heightTouched[i] = !float.IsNaN(measuredNodeY[i]);
                EaseUnmeasuredNodes(map, landNodeY);
            }

            // 1. per-edge profile from the terrain - or, for a measured road,
            // from its own lidar profile (already smoothed and limited to
            // AASHTO curvature offline: no Smooth, no ClampGrade here)
            foreach (var e in map.edges)
            {
                int n = Mathf.Max(2, Mathf.CeilToInt(e.length / StationStep) + 1);
                e.stS = new float[n];
                e.stY = new float[n];
                e.stElev = new bool[n];
                bool measured = Measured(e);
                for (int i = 0; i < n; i++)
                {
                    float at = i == n - 1 ? e.length : i * e.length / (n - 1);
                    e.stS[i] = at;
                    if (measured) { e.stY[i] = e.MeasuredYAt(at); continue; }
                    var p = e.PointAt(at);
                    e.stY[i] = PairedRoadBaseY(map, e, p, e.TangentAt(at));
                }
                if (measured) MeasuredStations += n;
                else
                {
                    Smooth(e.stY, 2.5f);
                    ClampGrade(e, MaxGrade(e));
                }
                BlendEndsToNodes(map, e);
                // (leftover item 1 finish) the ends' offsets added on top of
                // a clamped profile can take it past its class's grade (a node
                // eased toward a measured junction, 1.4 m in 17 m): clamped
                // again where the ends themselves allow it
                if (RprfOn && !measured && Touched(e) && e.length >= 2f && Mathf.Abs(e.stY[n - 1] - e.stY[0]) / e.length < MaxGrade(e))
                {
                    float g = MaxGrade(e);
                    for (int i = 1; i < n - 1; i++)
                        e.stY[i] = Mathf.Clamp(e.stY[i], e.stY[i - 1] - g * (e.stS[i] - e.stS[i - 1]), e.stY[i - 1] + g * (e.stS[i] - e.stS[i - 1]));
                    for (int i = n - 2; i >= 1; i--)
                        e.stY[i] = Mathf.Clamp(e.stY[i], e.stY[i + 1] - g * (e.stS[i + 1] - e.stS[i]), e.stY[i + 1] + g * (e.stS[i + 1] - e.stS[i]));
                }
                // OSM's bridges are decks end to end, whatever the terrain
                // under them does.
                if (e.bridge) for (int i = 0; i < n; i++) e.stElev[i] = true;
            }
            // (freeways only) an unmeasured ramp at a measured freeway node keeps
            // its profile as step 1 left it, for its climb-out (ClimbOut)
            rampBase = null;
            if (RprfOn && heightTouched != null)
            {
                rampBase = new Dictionary<int, (float[] s, float[] y)>();
                foreach (var e in map.edges)
                    if (e.link && !Measured(e) && Touched(e)) rampBase[e.index] = ((float[])e.stS.Clone(), (float[])e.stY.Clone());
            }
            TerrainProfiles = null;
            if (KeepTerrainProfiles)
            {
                TerrainProfiles = new float[map.edges.Length][];
                foreach (var e in map.edges) TerrainProfiles[e.index] = (float[])e.stY.Clone();
            }
            Phase("profiles");

            // 2. trenches, before anything lifts anything: they only ever
            // LOWER a freeway, and every raise below reads the lowered height.
            SinkTrenches(map);
            Phase("trenches");

            HTrace(map, "after trenches");
            // 2b. every ramp beside its mainline IS the mainline there. Seated
            // now, so no junction below reads a ramp end that disagrees with
            // the road it joins; locked, so no raise lifts it off again; and
            // re-seated after every pass that moves a host.
            var seatClock = System.Diagnostics.Stopwatch.StartNew();
            PrepareSeats(map);
            SeatPrepMs = seatClock.ElapsedMilliseconds;
            SeatBranches(map);
            Phase("seats");

            // 3-7. structure and junction agreement, to a fixed point.
            //
            // Two forces both only push roads UP: a crossing lifts its OVER
            // edge clear of the road below, and a junction node takes the
            // highest incident end so ramps meet the mainline they climb to.
            // Each can invalidate the other, so neither order of two passes
            // settles it. Monotone + bounded means iterating CONVERGES; run to
            // quiescence and finish on a raise, so the clearance rule is the
            // one that holds exactly.
            for (int it = 0; it < 4; it++)
            {
                RaiseAllCrossings(map);
                HoldWaterSpans(map);
                HoldCulverts(map);
                HoldBridges(map);
                HTrace(map, $"loop{it} raise+holds");
                float moved = ReconcileNodes(map);
                HTrace(map, $"loop{it} reconcile");
                SeatBranches(map);
                HTrace(map, $"loop{it} seats");
                if (moved < 0.05f) break;
            }

            // 8. a gentle pass over the interiors: reconciliation can leave a
            // cliff INSIDE a mid-length edge (its ends are fixed by nodes that
            // genuinely disagree). Ends stay put; interiors ease. BEFORE the
            // final raise, so nothing can lower a deck after its clearance is
            // guaranteed.
            foreach (var e in map.edges)
            {
                // NEVER STEEPER THAN THE EDGE'S OWN ENDS. The forward sweep
                // pins to the start and the backward sweep to the end, so
                // when the ends disagree by more than the clamp can span the
                // two sweeps meet in a cliff at the first station — 2.4 m in
                // 10 m on a 124 m piece of I-277 whose nodes sat 9.7 m apart.
                // An edge that has to climb 7.8% end to end climbs 7.8% all
                // the way, which is what the road honestly does.
                int last = e.stY.Length - 1;
                float ends = Mathf.Abs(e.stY[last] - e.stY[0]) / Mathf.Max(e.length, 1f);
                float g = Mathf.Max(MaxGrade(e) * 1.6f, ends * 1.05f);
                // (leftover item 1) a measured road keeps its real grades
                if (Measured(e))
                    for (int i = 1; i < e.mY.Length; i++)
                        g = Mathf.Max(g, Mathf.Abs(e.mY[i] - e.mY[i - 1]) / Mathf.Max(0.5f, e.length / (e.mY.Length - 1)) * 1.05f);
                for (int pass = 0; pass < 2; pass++)
                {
                    // A seated station is a fixed point the sweep eases
                    // TOWARD, never one it moves.
                    for (int i = 1; i < e.stY.Length - 1; i++)
                    {
                        if (e.SeatedAt(i)) continue;
                        float ds = e.stS[i] - e.stS[i - 1];
                        e.stY[i] = Mathf.Clamp(e.stY[i], e.stY[i - 1] - g * ds, e.stY[i - 1] + g * ds);
                    }
                    for (int i = e.stY.Length - 2; i >= 1; i--)
                    {
                        if (e.SeatedAt(i)) continue;
                        float ds = e.stS[i + 1] - e.stS[i];
                        e.stY[i] = Mathf.Clamp(e.stY[i], e.stY[i + 1] - g * ds, e.stY[i + 1] + g * ds);
                    }
                }
            }

            // Holds before the final raise; nothing below this line may move a
            // road except the raise itself. Three fresh passes: within one, an
            // under-road that is itself OVER something later in the same
            // layer group can rise after being measured.
            HoldWaterSpans(map);
            HoldCulverts(map);
            HoldBridges(map);
            RaiseAllCrossings(map, fresh: true);
            RaiseAllCrossings(map, fresh: true);
            RaiseAllCrossings(map, fresh: true);
            SeatBranches(map);

            // THE ENDS MUST MEET, AND THE APPROACH MUST HAVE ROOM. The fresh
            // raises lift some edge ends; the snap takes the highest at each
            // node; but the other edges' ends stayed where they were, and at
            // a degree-2 node that is a step the size of the lift (4.6 m in
            // 1 m on the 277 belt, in the first race path built through the
            // graph). Blending each edge's own ends up to its nodes was the
            // first answer and it fails on short edges: a 36 m street
            // approach to a bridge lifted 6.6 m is a 37% ramp however it is
            // blended within itself. A real approach embankment runs back
            // through the next junctions, and so does this: every node whose
            // incident ends fall short of it seeds an APPROACH CONE at 4.5%
            // through the graph (RaiseCone), which carries on through any
            // node it still stands above. Raises only; iterated with the
            // crossing raise until nothing moves, ending on the cones so the
            // ends are exact (the audit's clearance margin covers the few
            // centimetres a final cone can take from a deck's underside).
            // A seat can move a ramp's FAR end (see ClimbOut), and that end's
            // node and neighbours are this loop's business: iterate until
            // neither the cones nor the seats move anything.
            //
            // TWIN DECKS (plan B1, critic C12): the two decks of one structure
            // (DeckPairs: West 5th Street's two carriageways over I-77) take
            // ONE height - raises only, inside this loop, so the cones carry
            // each hold into the approaches and the vertical curves below
            // round every crest it makes. The loop ends only when the holds
            // move nothing either.
            TwinHoldMoves = 0; TwinHoldSkipped = 0; TwinHoldRounds = 0;
            for (int k = 0; k < 12; k++)
            {
                RaiseAllCrossings(map, fresh: true);
                HTrace(map, $"k{k} raise");
                SnapNodesToEnds(map);
                HTrace(map, $"k{k} snap");
                int seatMoves = SeatBranches(map);
                HTrace(map, $"k{k} seats");
                int twinMoves = HoldTwinDecks(map);
                HTrace(map, $"k{k} twins");
                TwinHoldMoves += twinMoves;
                // a street the loop still lifted over its cut: the cut gives
                // the excess back (plan B2)
                int relaxMoves = RelaxTrenches(map);
                int coneMoves = RaiseConesFromNodes(map);
                HTrace(map, $"k{k} cones");
                if (coneMoves == 0 && seatMoves == 0 && twinMoves == 0 && relaxMoves == 0) break;
            }
            SnapNodesToEnds(map);
            SeatBranches(map);
            Phase("raises");

            // 8b. VERTICAL CURVES: every crest the passes above left sharp
            // (a hump's apex, a cone's tent, a seat's climb-out, two arms
            // meeting at a node) is rounded to what a car at the road's speed
            // can take without leaving it. See VerticalCurves.
            if (VerticalCurvesOn)
            {
                for (int round = 0; round < 2; round++)
                {
                    VerticalCurves(map, round);
                    HTrace(map, $"vc{round}");
                    RaiseAllCrossings(map, fresh: true);
                    SnapNodesToEnds(map);
                    // (leftover item 1) a hump the fresh raise carried to an
                    // edge's end goes on into the next edge as a cone: the
                    // curves may not lift a measured road round it any more
                    if (measuredNodeY != null) { RaiseConesFromNodes(map); SnapNodesToEnds(map); }
                    SeatBranches(map);
                    // a crest the curves rounded by lifting a street over its
                    // cut: the cut gives that back too (plan B2), before the
                    // last round, which rounds what this moves (critic C12)
                    if (RelaxTrenches(map) > 0)
                    {
                        RaiseAllCrossings(map, fresh: true);
                        SnapNodesToEnds(map);
                        RaiseConesFromNodes(map);
                        SnapNodesToEnds(map);
                        SeatBranches(map);
                    }
                }
                // and once more with nothing after it: the snap and the seats
                // leave a node above an arm's end (the fan's centre stands at
                // the node, the arm's corner at its own end: a ramp inside the
                // fan). The pass starts by lifting every end to its node, and
                // it can neither raise a road under a crossing nor lower the
                // deck over it, so the clearances the raise just set hold.
                VerticalCurves(map, 2);
            }
            // THE TWINS AFTER THE CURVES (critic C12). The curves round each
            // carriageway on its own chain - its own junction planes, pins and
            // crossing windows - so twins held to one height come out of them
            // up to ~0.2 m apart. A RaiseHump now would put back unrounded
            // humps, and re-running the curves broke the twins again (two
            // rounds left 0.198 m) while lifting the stations round every
            // crest they could not settle (3.5 m margin decks +8.8%: the
            // 2026-10-02 run). So the last word is a POINTWISE hold: each
            // interior deck station beside its twin rises to the twin's height
            // there, nothing else moves. The higher of two crest-limited
            // profiles is crest-limited (the larger of two functions only bends
            // UP where they cross), so this adds no crest the curves did not
            // allow; it may add a gentle sag where the two cross, which is
            // measured (TwinFinalSagAdded) for the TWIN report and package B4.
            RoundI277(map);   // OFF unless PSX_CITY_I277_ROUND=1 (exit 3A)
            TwinDyBeforeFinal = TwinDy(map, out _);
            FinalTwinHold(map);
            TwinDyAfterCurves = TwinDy(map, out TwinDyWorstPair);
            HoldStreetHalves(map);
            HoldGroundTwins(map);
            GradeGuard(map);
            Phase("vcurves");

            // 9. mark structure LAST, from the facts: decks over crossings,
            // embankments everywhere else.
            R10TraceStep(map, "begin");
            MarkStructure(map);
            R10TraceStep(map, "mark");
            InheritSeatStructure(map);
            R10TraceStep(map, "inherit");
            AlignTwinStructure(map);
            R10TraceStep(map, "align");
            // the twin-deck table on what is on structure NOW (critic C1):
            // decks only the solve made, side by side, are pairs too
            DeckPairs.Complete(map);
            // plan L3: a union's two decks end on ONE abutment line
            UnionAbutments(map);
            R10TraceStep(map, "abutments");
            MeasureTwinDy(map);
            MeasureSags(map);
            RealReport = MeasureReal(map);

            // (10. the water was prepared first: PrepareWater)
            Phase("structure");
            // 11. THE DRAWN PROFILE: every grade break the stations leave is
            // rounded for what the road shows and the cars drive on; the
            // stations above stay as solved (CityElevation.VSmooth.cs)
            nodeYSolved = (float[])map.nodeY.Clone();
            DrawnProfile(map);
            Phase("drawn");
            LastSolvePhases = phases.ToString().TrimEnd(' ', ',') + " ms";
            TwinHoldReport = !TwinHoldsOn ? "twin holds OFF (PSX_CITY_TWINHOLD=0)"
                : $"twin holds: {TwinHoldMoves} raises in the cone loop ({TwinHoldSkipped} station checks left apart, more than {TwinHoldMaxDyM} m off their partner); after the curves {TwinDyBeforeFinal:0.000} m apart at worst, the pointwise hold raised {TwinFinalRaised} stations (up to {TwinFinalRaiseMax:0.000} m; {TwinFinalClamped} taken back by the crest guard; sag added up to {TwinFinalSagAdded * 100f:0.00}%, crest added up to {TwinFinalCrestAdded * 100f:0.000}%), worst station dy now {TwinDyAfterCurves:0.000} m; TWIN (e) p50 {TwinDyP50:0.000} / p95 {TwinDyP95:0.000} / max {TwinDyMax:0.000} m over {TwinDySamples} samples" +
                  (TwinDyWorstPair >= 0 ? $" (e{map.deckPairs[TwinDyWorstPair].a}/e{map.deckPairs[TwinDyWorstPair].b})" : "") +
                  $"; deck ends aligned on {TwinAlignedPairs} pairs (+{TwinAlignedStations} stations on structure); one abutment line (L3): {AbutmentEnds} deck ends carried on to their twin's on {AbutmentPairs} pairs (up to {AbutmentMaxM:0.0} m; {AbutmentStations} stations inserted; {AbutmentSkipped} left: a junction or more than {TwinAlignMaxM:0} m); 3.5 m margin stations {MarginStructureStations} ({MarginStationsNearTwins} on or beside a twin deck's edge); decks carried past their edge's end over the road under (round 5): {ReachPastStations} stations on {ReachPastEdges} edges; {GroundTwinReport}";
            roadDem = null;
            pairCands = null;
            pairBlocks = null;
        }

        /// <summary>
        /// The water, before any road is solved (it depends on no road): each
        /// bed into the world frame (WBED is metres ASL); each lake one flat
        /// surface, its level in the hydro-flattened 3DEP where the data has
        /// it, else the lowest of its shore; and the water surface under each
        /// water span, which <see cref="HoldWaterSpans"/> keeps the deck
        /// clear of.
        /// </summary>
        static void PrepareWater(CityMap map)
        {
            foreach (var w in map.waters)
            {
                w.bedY = null;
                if (w.bedASL != null && HasDem)
                {
                    w.bedY = new float[w.bedASL.Length];
                    for (int k = 0; k < w.bedY.Length; k++) w.bedY[k] = w.bedASL[k] - DatumASL;
                }
                if (!w.lake) { w.surfaceY = 0f; continue; }
                if (w.bedY != null) { w.surfaceY = w.bedY[0] - LakeBelowLevel; continue; }
                float min = float.MaxValue;
                foreach (var p in w.pts) min = Mathf.Min(min, BaseY(p.x, p.y));
                w.surfaceY = min - 0.6f;
            }
            spanWaterY = new float[map.wspans.Length];
            spanLifted = new bool[map.wspans.Length];
            SpansLiftedForWater = 0; SpanWaterLiftMax = 0f;
            CulvertCrossingsHeld = 0; CulvertHoldMaxM = 0f; culvertHeld.Clear();
            var near = new HashSet<int>();
            for (int k = 0; k < map.wspans.Length; k++)
            {
                spanWaterY[k] = float.NaN;
                var ws = map.wspans[k];
                var e = map.edges[ws.edge];
                var p = e.PointAt((Mathf.Clamp(ws.s0, 0f, e.length) + Mathf.Clamp(ws.s1, 0f, e.length)) * 0.5f);
                near.Clear();
                map.WaterSegsInRect(p - Vector2.one * 40f, p + Vector2.one * 40f, near);
                float best = 40f;
                foreach (int packed in near)
                {
                    var w = map.waters[packed >> 12];
                    if (w.lake)
                    {
                        if (CityMap.LakeContains(w, p)) { spanWaterY[k] = w.surfaceY; best = 0f; }
                        continue;
                    }
                    if (w.bedY == null) continue;   // no bed, no level: the old rules stand
                    float d = WaterFoot(w, packed & 0xFFF, p, out float sw);
                    if (d < best) { best = d; spanWaterY[k] = CreekSurfaceY(w, sw, p); }
                }
            }
        }

        /// <summary>
        /// Dig a freeway under the surface streets that cross it.
        ///
        /// Only where the OVER road is a street (or an expressway) and the
        /// UNDER road a freeway mainline. Everywhere else — freeway over
        /// freeway, ramp over anything — the hump rule stands. The street
        /// keeps its ground level and its OSM bridge tag makes it a deck;
        /// when the tag is a bare layer=1 with no bridge=yes the stations over
        /// the cut are marked structure here, or the street would pin the
        /// ground up under itself and float over the trench.
        ///
        /// THE CUT RUNS THROUGH THE INTERCHANGES. The first cut only trenched
        /// a crossing 150 m clear of the freeway's next junction, so the
        /// trough could climb back out before a node whose height is the
        /// highest of its incident ends. Uptown's freeways have a ramp every
        /// two hundred metres; most crossings failed the test, the street
        /// was humped 6.6 m onto a 58 m bridge, and its 36 m approach edges
        /// could not climb that (26% steps on North Caldwell Street). Real
        /// Charlotte keeps the street at grade and the Belk in one continuous
        /// cut, with the ramps climbing out of it. So: the trough is carried
        /// through the freeway's own nodes into the next mainline edge, those
        /// nodes are PINNED to the cut (<see cref="pinnedNodeY"/> — the one
        /// place the max-of-ends rule yields), and every ramp meeting them
        /// blends DOWN to the cut, once, before the raise loop begins.
        /// Afterwards the cut is an ordinary set of low heights the monotone
        /// solver only ever raises where something real demands it.
        /// </summary>
        static float[] pinnedNodeY;

        /// <summary>PSX_CITY_TRENCHRULE=0: the trench decisions as they were
        /// before plan B2 - per crossing, a whole edge exempt for a water span
        /// anywhere on it, <see cref="TrenchEndM"/> to the EDGE's end, ramps
        /// never dug (a measuring override; nothing sets it in a build).</summary>
        /// <summary>
        /// MEASURED ROAD PROFILES (leftover item 1, 2026-10-03; plan B7 /
        /// FD-E). The owner: "a lot of roads dip down and go up under
        /// bridges, but they do so at angles, not smooth transitions like DOT
        /// requires." Every road read its height off the smoothed land, which
        /// cannot see a freeway's cut, so every street bridge over a freeway
        /// was made by digging a 4.5% V under it (<see cref="SinkTrenches"/>).
        /// Tier 1 and 2 roads now carry their real profile from USGS 3DEP
        /// lidar (section RPRF; tools/city/lib/roadprofile.mjs: sampled at
        /// these stations, decks drawn abutment to abutment, smoothed and
        /// limited to AASHTO curvature offline), so the freeway sits in its
        /// own continuous cut, a street dips under a freeway where it really
        /// does, and this solve only tops up (clearance, seats, twins, the
        /// junctions with unmeasured streets). No trench is dug under a
        /// measured road. OFF (2026-10-03): it failed its launch gate - the
        /// city-wide LAUNCH audit went 115 -> 206 spots, mostly junction fans
        /// and mitred joints on measured T2 streets (Docs/CHARLOTTE.md
        /// "HEIGHTS"); with the junction landings and the rest of the finish
        /// attempt (same day) it was 178, still over the gate of 115. The
        /// shipped data carries no RPRF (export with --rprf), and
        /// PSX_CITY_RPRF=1 turns this on - and every rule of the finish
        /// attempt with it - for a data file that does. FREEWAYS ONLY (the
        /// owner, same day): --rprf now writes the motorway and trunk
        /// mainlines' profiles only; boxed LAUNCH 15 (gate 12), the uptown
        /// route 1, grades past 16% 4 (gate 3): still OFF.
        ///
        /// REAL HEIGHTS (2026-10-25, the owner: "Actual ground elevation needs
        /// to be correct so roads can correctly be on ground or use
        /// bridges"): the data now carries EVERY road's profile (export
        /// --rprf; tools/city/lib/roadprofile.mjs opts.all, which also
        /// lowers the road under a tagged bridge that falls short of its
        /// clearance by up to 2 m), so this is ON whenever the data has the
        /// section; PSX_CITY_RPRF=0 (or <see cref="RprfOverride"/> = false
        /// in the editor) solves every road from the smoothed land as before.
        /// </summary>
        public static bool RprfOn => (RprfOverride ?? !rprfEnvOff) && rprfData;
        static readonly bool rprfEnvOff = System.Environment.GetEnvironmentVariable("PSX_CITY_RPRF") == "0";
        /// <summary>Editor A/B (CityRealHeights): null = the environment's word.</summary>
        public static bool? RprfOverride;
        /// <summary>The solved map carries RPRF (set at the start of each solve).</summary>
        static bool rprfData, realData;
        /// <summary>
        /// REAL HEIGHTS: the measured profiles cover (nearly) every road, so
        /// nothing becomes a deck because a height rule lifted it - structure
        /// is what OSM tags (a bridge's deck and the under road's corridor it
        /// spans, a water span, a twin deck's shared abutment line), never
        /// the <see cref="ElevMarginM"/> margin. PSX_CITY_REAL=0 keeps the
        /// margin with the measured data (an A/B of this one rule).
        /// </summary>
        public static bool RealOn => RprfOn && realData && !realEnvOff;
        static readonly bool realEnvOff = System.Environment.GetEnvironmentVariable("PSX_CITY_REAL") == "0";
        /// <summary>One line on the last solve's REAL HEIGHTS: how far the
        /// solve moved the measured profiles, on structure and off it.</summary>
        public static string RealReport { get; private set; } = "";
        /// <summary>
        /// PSX_CITY_REAL_VC=0: the vertical curves pass treats a measured
        /// road as any other (as shipped: no frozen measured stations, the
        /// junction plane at the first station). Measured 2026-10-25: city
        /// launch 132 (UNLOAD 736, uptown route 3) against 134 (620, 1) with
        /// the RPRF-era rules, and an I-277 deck at 33.5% - so the measured
        /// rules (frozen stations, junction landings) stay on by default.
        /// </summary>
        public static bool RealCurvesShipped => RealOn && realVcEnv;
        static readonly bool realVcEnv = System.Environment.GetEnvironmentVariable("PSX_CITY_REAL_VC") == "0";
        static bool CurvesMeasured(CityMap.Edge e) => Measured(e) && !RealCurvesShipped;
        /// <summary>Does this edge stand on its measured profile?</summary>
        public static bool Measured(CityMap.Edge e) => RprfOn && e.mY != null;
        /// <summary>Stations solved from a measured profile, last solve.</summary>
        public static int MeasuredStations { get; private set; }
        /// <summary>Street-over-freeway crossings whose measured freeway runs
        /// at least 2 m under the land there: the real cuts, which replace the
        /// dug trenches (the audit's "freeways in trenches" count).</summary>
        public static int MeasuredCutCount { get; private set; }
        /// <summary>A top-up on a measured road (a hump, a cone) is added to a
        /// profile that already curves (offline, to the stopping-sight
        /// radius): its own crest radius is this much over the launch radius
        /// (<see cref="CrestRadius"/>), so the sum stays inside it and the
        /// curves pass has nothing to ratchet.</summary>
        const float MeasuredTopUpRadius = 1.6f;
        /// <summary>Crest projections the curves pass left at a station still
        /// on its measured profile (the offline design's), last round.</summary>
        static int measuredCrestsLeft;
        /// <summary>Per node: the measured height of the measured roads that
        /// reach it (NaN where none does), for the cone seeds; null when the
        /// solve has no measured profiles.</summary>
        static float[] measuredNodeY;
        /// <summary>How far (along the graph) a measured junction's offset
        /// from the smoothed land eases out into the unmeasured streets
        /// around it.</summary>
        const float MeasuredEaseM = 150f;
        /// <summary>Unmeasured nodes eased toward a measured junction, last solve.</summary>
        public static int MeasuredEasedNodes { get; private set; }
        /// <summary>
        /// A neighbourhood street still reads the smoothed land, which can
        /// stand 1-2 m off the lidar where it meets a measured road; blended
        /// within one short edge that was a 19-22% ramp (Armory Drive,
        /// Morehead Ridge Drive). So every unmeasured node within
        /// <see cref="MeasuredEaseM"/> of a measured one (nearest by the
        /// graph, over unmeasured edges) takes that junction's offset,
        /// fading linearly with the distance.
        /// </summary>
        static void EaseUnmeasuredNodes(CityMap map, float[] landNodeY)
        {
            int N = map.nodes.Length;
            var dist = new float[N]; var src = new int[N];
            var pq = new SortedSet<(float d, int n)>();
            for (int n = 0; n < N; n++)
            {
                dist[n] = float.PositiveInfinity; src[n] = -1;
                if (!float.IsNaN(measuredNodeY[n])) { dist[n] = 0f; src[n] = n; pq.Add((0f, n)); }
            }
            while (pq.Count > 0)
            {
                var top = pq.Min; pq.Remove(top);
                int n = top.n; float d = top.d;
                if (d > dist[n]) continue;
                foreach (int ei in map.nodeEdges[n])
                {
                    var e = map.edges[ei];
                    // freeways only: the offset eases out along the RAMPS, and
                    // never moves a node a street reaches (streets solve as shipped)
                    if (Measured(e) || e.a == e.b || !e.link) continue;
                    int o = e.a == n ? e.b : e.a;
                    if (!float.IsNaN(measuredNodeY[o])) continue;
                    bool street = false;
                    foreach (int oi in map.nodeEdges[o]) { var oe = map.edges[oi]; if (!oe.link && !Measured(oe)) { street = true; break; } }
                    if (street) continue;
                    float nd = d + e.length;
                    if (nd > MeasuredEaseM || nd >= dist[o]) continue;
                    if (!float.IsPositiveInfinity(dist[o])) pq.Remove((dist[o], o));
                    dist[o] = nd; src[o] = src[n]; pq.Add((nd, o));
                }
            }
            for (int n = 0; n < N; n++)
            {
                if (!float.IsNaN(measuredNodeY[n]) || src[n] < 0) continue;
                int m = src[n];
                float off = (measuredNodeY[m] - landNodeY[m]) * (1f - dist[n] / MeasuredEaseM);
                if (Mathf.Abs(off) < 0.01f) continue;
                map.nodeY[n] += off;
                MeasuredEasedNodes++;
                heightTouched[n] = true;
            }
        }
        /// <summary>Is this node lifted above where the lidar puts it (or,
        /// with no measured road there, above the smoothed land)?</summary>
        static bool NodeLifted(CityMap map, int n, float y)
        {
            if (measuredNodeY != null && !float.IsNaN(measuredNodeY[n])) return y > measuredNodeY[n] + 0.5f;
            return y > RoadBaseY(map.nodes[n].x, map.nodes[n].y) + 0.5f;
        }
        /// <summary>REAL HEIGHTS' own census (<see cref="RealReport"/>): how
        /// far the solve's stations stand off each road's measured profile
        /// (lifted / lowered, on structure or off it), and how much road OSM
        /// does not tag as a bridge is drawn as structure.</summary>
        static string MeasureReal(CityMap map)
        {
            if (!RprfOn) return "REAL HEIGHTS off (no RPRF in the data, or PSX_CITY_RPRF=0)";
            int st = 0, up05 = 0, up14 = 0, up14El = 0, dn05 = 0, dn14 = 0, worstE = -1;
            float worst = 0f, worstS = 0f, upLenOff = 0f, untagM = 0f, structM = 0f;
            foreach (var e in map.edges)
            {
                if (e.stS == null || e.stS.Length < 2) continue;
                float h = e.length / (e.stS.Length - 1);
                for (int i = 0; i < e.stS.Length; i++)
                {
                    if (i > 0 && e.stElev[i] && e.stElev[i - 1]) { structM += h; if (!e.bridge) untagM += h; }
                    if (!Measured(e)) continue;
                    st++;
                    float dy = e.stY[i] - e.MeasuredYAt(e.stS[i]);
                    if (dy > 0.5f) up05++;
                    if (dy > 1.4f) { up14++; if (e.stElev[i]) up14El++; else upLenOff += h; }
                    if (dy < -0.5f) dn05++;
                    if (dy < -1.4f) dn14++;
                    if (!e.stElev[i] && dy > worst) { worst = dy; worstE = e.index; worstS = e.stS[i]; }
                }
            }
            return $"REAL HEIGHTS {(RealOn ? "ON" : "off (margin rule kept)")}: {st} measured stations; the solve lifted {up05} > 0.5 m and {up14} > 1.4 m off their profile ({up14El} of them on structure, " +
                   $"{upLenOff:0} m of road off structure; worst off structure {worst:0.00} m at e{worstE}{(worstE >= 0 ? " '" + map.edges[worstE].name + "'" : "")} s {worstS:0}), lowered {dn05} > 0.5 m / {dn14} > 1.4 m; " +
                   $"structure {structM / 1000f:0.0} km, on roads OSM does not tag as a bridge {untagM:0} m (deck reach over the road under, water spans, twin abutment lines)";
        }

        /// <summary>Margin stations NOT made structure because the lidar
        /// measured the road on the ground there (an embankment), last solve.</summary>
        public static int MeasuredMarginExempt { get; private set; }

        /// <summary>PSX_CITY_HTRACE (leftover item 1, debugging): "e1252@0,e230@157,n4116" -
        /// the listed stations' (edge@arc) and nodes' heights after each step of the solve, to the log.</summary>
        static readonly string htraceSpec = System.Environment.GetEnvironmentVariable("PSX_CITY_HTRACE");
        /// <summary>Diagnostics (Editor/ElevDiffProbe): called at every traced step of the solve.</summary>
        public static System.Action<CityMap, string> SolveHook;
        static void HTrace(CityMap map, string where)
        {
            SolveHook?.Invoke(map, where);
            if (string.IsNullOrEmpty(htraceSpec) || map.edges[0].stY == null) return;
            var sb = new System.Text.StringBuilder("[HTRACE] ").Append(where).Append(':');
            foreach (var tok in htraceSpec.Split(','))
            {
                var t = tok.Trim();
                if (t.StartsWith("n") && int.TryParse(t.Substring(1), out int nd) && nd < map.nodes.Length && map.nodeY != null) { sb.Append(' ').Append(t).Append('=').Append(map.nodeY[nd].ToString("0.00")); continue; }
                int at = t.IndexOf('@');
                if (t.StartsWith("e") && at > 1 && int.TryParse(t.Substring(1, at - 1), out int ei) && ei < map.edges.Length
                    && float.TryParse(t.Substring(at + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float sv))
                {
                    var e = map.edges[ei];
                    if (e.stY != null) sb.Append(' ').Append(t).Append('=').Append(e.YAt(sv).ToString("0.00"));
                }
            }
            Debug.Log(sb.ToString());
        }

        public static bool TrenchGroupsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_TRENCHRULE") != "0";
        /// <summary>Crossings of one street over one freeway within this of
        /// each other are ONE decision (plan B2): West 5th Street's two
        /// carriageways over I-77's two are four crossings and one cut.</summary>
        public const float TrenchGroupReachM = 60f;
        /// <summary>A ramp under the street within this of a dug mainline's
        /// crossing, running within acos(<see cref="RampEnvelopeCos"/>) of it,
        /// is in the same cut (plan B2 rule (d)).</summary>
        public const float RampEnvelopeM = 60f, RampEnvelopeCos = 0.9f;
        /// <summary>A ramp in the cut climbs back out at its own grade.</summary>
        const float RampCutGrade = 0.08f;
        /// <summary>A trench's cut stays this far clear of a water span.</summary>
        public const float TrenchWaterPadM = 10f;
        /// <summary>The crossings the B2 rule decided differently from the
        /// old one, one line each, for the PROFILE report.</summary>
        public static List<string> TrenchRedecided { get; private set; } = new List<string>();

        /// <summary>
        /// THE TRENCH DECISIONS (plan B2, 2026-10-02). Before, each crossing
        /// decided alone: a water span ANYWHERE on the freeway's edge exempted
        /// the whole edge (I-77 southbound under West 5th St, for a creek
        /// 240 m away), a crossing within 20 m of the EDGE's end was skipped
        /// (an OSM way split is no junction: Rea Rd over I-485 at 15 m and
        /// 2 m), and ramps were never dug - so one carriageway sat in a cut
        /// and the street humped over the other, 10.8 m over the dug one
        /// where the real separation is 4.9-5.5 m, the two carriageways 5.0 m
        /// apart in height (real 0.4). Now:
        ///   * a crossing's cut is blocked by water only where the cut reaches
        ///     it: depth / 4.5% + 10 m along the freeway, through its nodes;
        ///   * <see cref="TrenchEndM"/> is the distance along the freeway to
        ///     its nearest REAL junction (a node of three arms or more),
        ///     through way splits;
        ///   * crossings of one street over one freeway within
        ///     <see cref="TrenchGroupReachM"/> are ONE decision: all dug, to
        ///     one bottom (the lowest any of them needs), flat on each
        ///     carriageway across every member's section - or, where any
        ///     member's cut would reach water, or every member stands at a
        ///     junction, none;
        ///   * a ramp passing under the same street beside a dug mainline
        ///     (<see cref="RampEnvelopeM"/>, parallel) is dug with it, as deep
        ///     as its own street needs, climbing out at a ramp's grade through
        ///     the nodes where only ramps meet, so it no longer humps the
        ///     street;
        ///   * where the solve still lifts a street over its cut, the cut
        ///     gives the excess back (<see cref="RelaxTrenches"/>).
        /// The DECISION layer only (critic D1): the cut's shape is still the
        /// 4.5% V the solver always made; plan B4 rounds it, B7 replaces it.
        /// </summary>
        static void SinkTrenches(CityMap map)
        {
            int NC = map.crossings.Length;
            TrenchedCrossings = new bool[NC];
            TrenchCount = 0;
            TrenchWhy = new string[NC];
            TrenchRedecided = new List<string>();
            TrenchDecisionReport = null;
            trenchGroups = null; TrenchRelaxRaised = 0; TrenchRelaxGroups = 0;
            trenchUnits = new List<(int group, List<int> crossings)>(); trenchPost = null; trenchGiven = null;
            trenchPre = new Dictionary<long, float>(); trenchWant = new Dictionary<long, List<(int g, float want)>>();
            pinnedNodeY = new float[map.nodes.Length];
            for (int i = 0; i < pinnedNodeY.Length; i++) pinnedNodeY[i] = float.NaN;

            // which edges carry water, and where
            var wet = new bool[map.edges.Length];
            var spansOf = new List<Vector2>[map.edges.Length];
            foreach (var ws in map.wspans) { wet[ws.edge] = true; (spansOf[ws.edge] ??= new List<Vector2>(2)).Add(new Vector2(ws.s0, ws.s1)); }
            // UNDERPASSES (exit 3A): each freeway-over-street crossing's
            // freeway height before any cut, to see which ones a cut reaches
            var preOverY = new float[NC];
            for (int ci = 0; ci < NC; ci++)
            {
                preOverY[ci] = float.NaN;
                var c = map.crossings[ci];
                var o = map.edges[c.over]; var u = map.edges[c.under];
                if (!c.forced || o.cls < 5 || o.link || o.tunnel || u.cls >= 5 || u.link || u.tunnel || u.bridge || wet[c.under]) continue;
                ProjectOn(o, c.at, out float so);
                preOverY[ci] = o.YAt(so);
            }

            // (edge, flat bottom from sLo to sHi, target, climb grade, carried
            // through nodes: 1 into the freeway mainline, 2 a ramp's into the
            // ramps it continues as, 0 not)
            var pending = new List<(int edge, float sLo, float sHi, float target, float grade, int carry, int group)>();
            void Dig(int ci, CityMap.Edge over, float sO, CityMap.Edge under)
            {
                float half = under.width * 0.5f + 7f;
                for (int i = 0; i < over.stS.Length; i++)
                    if (Mathf.Abs(over.stS[i] - sO) <= half) over.stElev[i] = true;
                // (plan B2) a crossing near the street's node: its deck runs on
                // into the street beyond, or that street's first metres stand
                // grounded over the cut (East 7th Street's e9180 put a
                // retaining face beside the lane of the ramp dug under it)
                if (TrenchGroupsOn)
                {
                    if (sO - half < 0f) DeckThrough(map, over, over.a, half - sO, 0);
                    if (sO + half > over.length) DeckThrough(map, over, over.b, sO + half - over.length, 0);
                }
                TrenchedCrossings[ci] = true;
                TrenchCount++;
            }

            // the old rule, per crossing (also the B2 report's "before")
            var oldWhy = new string[NC];
            var sUs = new float[NC]; var sOs = new float[NC];
            var cand = new List<int>();
            for (int ci = 0; ci < NC; ci++)
            {
                var c = map.crossings[ci];
                var over = map.edges[c.over];
                var under = map.edges[c.under];
                bool mainline = under.cls >= 5 && !under.link;
                if (!mainline) continue;
                ProjectOn(under, c.at, out sUs[ci]);
                ProjectOn(over, c.at, out sOs[ci]);
                if (!c.forced) { TrenchWhy[ci] = oldWhy[ci] = "not forced (layers guessed)"; continue; }
                if (under.tunnel) { TrenchWhy[ci] = oldWhy[ci] = "under road a tunnel"; continue; }
                if (over.cls >= 5 || over.link) { TrenchWhy[ci] = oldWhy[ci] = "over road a freeway or ramp"; continue; }
                // leftover item 1: a measured freeway is already in its real
                // cut (or on its real grade); nothing is dug under the bridge
                if (Measured(under))
                {
                    TrenchWhy[ci] = oldWhy[ci] = "measured (RPRF): the real profile, no V";
                    var pu = under.PointAt(sUs[ci]);
                    if (under.YAt(sUs[ci]) <= RoadBaseY(pu.x, pu.y) - 2f) MeasuredCutCount++;
                    continue;
                }
                if (wet[c.under]) oldWhy[ci] = "a water span somewhere on the under edge (whole edge)";
                else if (sUs[ci] < TrenchEndM || under.length - sUs[ci] < TrenchEndM) oldWhy[ci] = $"within {TrenchEndM:0} m of the under edge's end";
                cand.Add(ci);
            }

            if (!TrenchGroupsOn)
            {
                foreach (int ci in cand)
                {
                    var c = map.crossings[ci];
                    if (oldWhy[ci] != null) { TrenchWhy[ci] = oldWhy[ci]; continue; }
                    var over = map.edges[c.over];
                    pending.Add((c.under, sUs[ci], sUs[ci], over.YAt(sOs[ci]) - ClearanceM - DeckThick, ApproachGrade, 1, -1));
                    Dig(ci, over, sOs[ci], map.edges[c.under]);
                }
                TrenchDecisionReport = "the trench rule before plan B2 (PSX_CITY_TRENCHRULE=0)";
            }
            else
            {
                // ---- one decision per group of crossings
                var parent = new Dictionary<int, int>(cand.Count);
                int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
                foreach (int ci in cand) parent[ci] = ci;
                for (int p = 0; p < cand.Count; p++)
                    for (int q = p + 1; q < cand.Count; q++)
                    {
                        var cp = map.crossings[cand[p]]; var cq = map.crossings[cand[q]];
                        if ((cp.at - cq.at).sqrMagnitude > TrenchGroupReachM * TrenchGroupReachM) continue;
                        if (RoadKey(map.edges[cp.over]) != RoadKey(map.edges[cq.over])) continue;
                        if (RoadKey(map.edges[cp.under]) != RoadKey(map.edges[cq.under])) continue;
                        parent[Find(cand[p])] = Find(cand[q]);
                    }
                var groups = new SortedDictionary<int, List<int>>();
                foreach (int ci in cand) { int r = Find(ci); if (!groups.TryGetValue(r, out var l)) groups[r] = l = new List<int>(); l.Add(ci); }

                int dugGroups = 0, dugX = 0, humpWater = 0, humpJunction = 0, rampX = 0, nowDug = 0, nowHumped = 0;
                var groupOfDug = new List<(List<int> members, float target)>();
                trenchGroups = new List<List<int>>();
                foreach (var kv in groups)
                {
                    var members = kv.Value;
                    string hard = null; int soft = 0;
                    float target = float.MaxValue;
                    foreach (int ci in members)
                    {
                        var c = map.crossings[ci];
                        var over = map.edges[c.over]; var under = map.edges[c.under];
                        float t = over.YAt(sOs[ci]) - ClearanceM - DeckThick;
                        target = Mathf.Min(target, t);
                        string w = CutReachesWater(map, spansOf, c.under, sUs[ci], under.YAt(sUs[ci]) - t, ApproachGrade, true);
                        if (w != null && hard == null) hard = $"x{ci}'s cut would reach {w}";
                        if (JunctionDistance(map, c.under, sUs[ci]) < TrenchEndM) soft++;
                    }
                    if (hard != null || soft == members.Count)
                    {
                        string why = hard != null ? "a water span within the cut's reach (" + hard + ")"
                                                  : $"every crossing of the group within {TrenchEndM:0} m of a junction";
                        if (hard != null) humpWater++; else humpJunction++;
                        foreach (int ci in members)
                        {
                            TrenchWhy[ci] = (members.Count > 1 ? "group: " : "") + why;
                            if (oldWhy[ci] == null) { nowHumped++; TrenchRedecided.Add($"x{ci} '{map.edges[map.crossings[ci].over].name}' over '{map.edges[map.crossings[ci].under].name}' e{map.crossings[ci].under}: dug before, now at grade - {TrenchWhy[ci]}"); }
                        }
                        continue;
                    }
                    dugGroups++;
                    groupOfDug.Add((members, target));
                    int gid = trenchGroups.Count;
                    trenchGroups.Add(new List<int>(members));
                    var unitOf = new Dictionary<int, int>();
                    // one flat bottom per carriageway, between the group's crossings on it
                    var span = new Dictionary<int, Vector2>();
                    foreach (int ci in members)
                    {
                        var c = map.crossings[ci];
                        span[c.under] = span.TryGetValue(c.under, out var v) ? new Vector2(Mathf.Min(v.x, sUs[ci]), Mathf.Max(v.y, sUs[ci])) : new Vector2(sUs[ci], sUs[ci]);
                        if (!unitOf.TryGetValue(c.under, out int u)) { unitOf[c.under] = u = trenchUnits.Count; trenchUnits.Add((gid, new List<int>())); }
                        trenchUnits[u].crossings.Add(ci);
                        Dig(ci, map.edges[c.over], sOs[ci], map.edges[c.under]);
                        dugX++;
                        if (oldWhy[ci] != null) { nowDug++; TrenchRedecided.Add($"x{ci} '{map.edges[c.over].name}' over '{map.edges[c.under].name}' e{c.under}: at grade before ({oldWhy[ci]}), now dug with its group of {members.Count}"); }
                    }
                    // ...across the whole group: every member's crossing point
                    // projected onto each carriageway, so the two carriageways'
                    // bottoms span the same sections (a skewed street crosses
                    // them metres apart along the freeway, and two V's centred
                    // there stood 1-2 m apart across the median)
                    var keys = new List<int>(span.Keys);
                    foreach (int ue in keys)
                    {
                        var v = span[ue];
                        foreach (int ci in members)
                        {
                            ProjectOn(map.edges[ue], map.crossings[ci].at, out float sp);
                            v = new Vector2(Mathf.Min(v.x, sp), Mathf.Max(v.y, sp));
                        }
                        span[ue] = v;
                    }
                    foreach (var sv in span) pending.Add((sv.Key, sv.Value.x, sv.Value.y, target, ApproachGrade, 1, unitOf[sv.Key]));
                }

                // ---- (d) ramps beside a dug mainline under the same street
                for (int ri = 0; ri < NC; ri++)
                {
                    var rc = map.crossings[ri];
                    var ramp = map.edges[rc.under];
                    if (!rc.forced || !ramp.link || ramp.tunnel || TrenchedCrossings[ri]) continue;
                    var rover = map.edges[rc.over];
                    if (rover.cls >= 5 || rover.link) continue;
                    string rkey = RoadKey(rover);
                    ProjectOn(ramp, rc.at, out float sR);
                    ProjectOn(rover, rc.at, out float sRo);
                    for (int gi = 0; gi < groupOfDug.Count; gi++)
                    {
                        var (members, target) = groupOfDug[gi];
                        bool inside = false;
                        foreach (int ci in members)
                        {
                            var mc = map.crossings[ci];
                            if (RoadKey(map.edges[mc.over]) != rkey) break;
                            if ((mc.at - rc.at).sqrMagnitude > RampEnvelopeM * RampEnvelopeM) continue;
                            if (Mathf.Abs(Vector2.Dot(ramp.TangentAt(sR), map.edges[mc.under].TangentAt(sUs[ci]))) < RampEnvelopeCos) continue;
                            inside = true; break;
                        }
                        if (!inside) continue;
                        // dug for its own street (no deeper: the street over it
                        // can stand higher than over the mainline)
                        float rTarget = rover.YAt(sRo) - ClearanceM - DeckThick;
                        string w = CutReachesWater(map, spansOf, rc.under, sR, ramp.YAt(sR) - rTarget, RampCutGrade, false);
                        if (w != null) { TrenchWhy[ri] = "ramp beside a dug mainline, but its cut would reach " + w; break; }
                        pending.Add((rc.under, sR, sR, rTarget, RampCutGrade, 2, trenchUnits.Count));
                        trenchUnits.Add((gi, new List<int> { ri }));
                        trenchGroups[gi].Add(ri);
                        Dig(ri, rover, sRo, ramp);
                        rampX++;
                        TrenchRedecided.Add($"x{ri} '{rover.name}' over ramp e{rc.under}: humped the street before, now in the cut beside its mainline");
                        break;
                    }
                }
                TrenchDecisionReport = $"{cand.Count} street-over-freeway crossings in {groups.Count} groups: {dugGroups} groups dug ({dugX} crossings, one bottom each) and {rampX} ramps beside them in the cut; " +
                                       $"{groups.Count - dugGroups} groups at grade ({humpWater} for a water span within the cut's reach, {humpJunction} at a junction); " +
                                       $"redecided: {nowDug} dug that were at grade, {nowHumped} at grade that were dug, {rampX} ramps";
            }

            // Sink, and carry the trough through the mainline's nodes into
            // its neighbours until it has climbed back to their own profiles.
            // A ramp in the cut climbs out the same way along its own ramps,
            // through nodes where only ramps meet (a ramp's way split, its
            // own forks): West 5th Street's ramp e338 meets e8463 40 m past
            // the street, and stopped at that node it climbed 6 m in 40 m.
            var queue = new Queue<(int edge, float sLo, float sHi, float target, float grade, int carry, int group)>(pending);
            int guard = 0;
            bool underpassesQueued = false;
            UnderpassCrossings = 0; UnderpassDeepestM = 0f;
        drain:
            while (queue.Count > 0 && guard++ < 200000)
            {
                var (ei, sLo, sHi, target, grade, carry, group) = queue.Dequeue();
                var e = map.edges[ei];
                bool moved = false;
                for (int i = 0; i < e.stS.Length; i++)
                {
                    float want = target + Mathf.Max(0f, Mathf.Max(sLo - e.stS[i], e.stS[i] - sHi)) * grade;
                    long key = ((long)ei << 20) | (uint)i;
                    // what each group's cut wants here, against the profile
                    // before any cut (RelaxTrenches gives it back)
                    if (group >= 0 && trenchPre != null)
                    {
                        if (!trenchPre.TryGetValue(key, out float pre)) pre = e.stY[i];
                        if (want < pre - 0.01f)
                        {
                            trenchPre[key] = pre;
                            if (!trenchWant.TryGetValue(key, out var wl)) trenchWant[key] = wl = new List<(int, float)>(1);
                            wl.Add((group, want));
                        }
                    }
                    if (e.stY[i] > want + 0.01f) { e.stY[i] = want; moved = true; }
                }
                if (!moved || carry == 0) continue;
                // the ends: pin the node and continue into every other mainline
                // edge there (a ramp's cut: every other ramp)
                foreach (var (node, endS) in new[] { (e.a, 0f), (e.b, e.length) })
                {
                    float wantEnd = target + Mathf.Max(0f, Mathf.Max(sLo - endS, endS - sHi)) * grade;
                    float endY = e.a == node ? e.stY[0] : e.stY[e.stY.Length - 1];
                    if (endY > wantEnd + 0.01f) continue;      // the trough faded before this end
                    if (carry == 2)
                    {
                        // a ramp's: only where nothing but ramps meet
                        bool rampsOnly = true;
                        foreach (var oi in map.nodeEdges[node]) { var o = map.edges[oi]; if (!o.link || o.tunnel) { rampsOnly = false; break; } }
                        if (!rampsOnly) continue;
                    }
                    if (!float.IsNaN(pinnedNodeY[node]) && pinnedNodeY[node] <= endY + 0.01f) continue;
                    pinnedNodeY[node] = endY;
                    foreach (var oi in map.nodeEdges[node])
                    {
                        if (oi == ei) continue;
                        var o = map.edges[oi];
                        if (carry == 1 ? (o.cls < 5 || o.link || o.tunnel)
                            : carry == 3 ? (o.cls >= 5 || o.link || o.tunnel || o.bridge || o.a == o.b)
                            : (!o.link || o.tunnel || o.a == o.b)) continue;
                        float oAt = o.a == node ? 0f : o.length;
                        float g = carry == 1 ? ApproachGrade : RampCutGrade;
                        if (!TrenchGroupsOn) { if (wet[oi]) continue; }
                        else if (spansOf[oi] != null)
                        {
                            // not into water: the cut on o reaches as far as
                            // o stands above the node's pinned height allows
                            float reach = Mathf.Max(0f, o.YAt(oAt) - endY) / g + TrenchWaterPadM;
                            bool hit = false;
                            foreach (var sp in spansOf[oi])
                            {
                                float from = oAt == 0f ? sp.x : o.length - sp.y;
                                if (from - TrenchWaterPadM < reach) { hit = true; break; }
                            }
                            if (hit) continue;
                        }
                        queue.Enqueue((oi, oAt, oAt, endY, g, carry, group));
                    }
                }
            }

            // Every edge meeting a pinned node takes the cut's height at that
            // end, now, once — the only lowering in the solve. A RAMP is cut
            // down along its own cone (8%, a ramp's grade) so a short one is
            // steep rather than stepped; a surface street that shares a node
            // with the cut blends over its usual length.
            // UNDERPASSES (exit 3A, 2026-10-05): a freeway the cuts above
            // have lowered where it crosses OVER a street is in (the climb
            // out of) a cut there; it does not hump out of it - the street
            // goes under it, dug like a ramp (8%) and carried through its
            // own junctions. Humped instead, its 4.5% approach cone lifted
            // I-277 out of the N Davidson / N Caldwell cuts, the street
            // bridges rose 6 m to clear it, and their cones put E 12th St
            // and the exit 3A ramp on 6-11 m of deck.
            if (UnderpassOn && !underpassesQueued)
            {
                underpassesQueued = true;
                for (int ci = 0; ci < NC; ci++)
                {
                    if (float.IsNaN(preOverY[ci])) continue;
                    var c = map.crossings[ci];
                    var over = map.edges[c.over]; var under = map.edges[c.under];
                    ProjectOn(over, c.at, out float sO);
                    ProjectOn(under, c.at, out float sU);
                    float yO = over.YAt(sO);
                    if (yO > preOverY[ci] - UnderpassReachedM) continue;   // no cut reached it
                    float target = yO - ClearanceM - DeckThick, depth = under.YAt(sU) - target;
                    if (depth <= 0.01f) continue;
                    string w = CutReachesWater(map, spansOf, c.under, sU, depth, RampCutGrade, false);
                    if (w != null) { TrenchWhy[ci] = "underpass would reach " + w + " (humped)"; continue; }
                    TrenchWhy[ci] = $"UNDERPASS: the freeway is in a cut here, the street dug {depth:0.0} m under it";
                    queue.Enqueue((c.under, sU, sU, target, RampCutGrade, 3, -1));
                    UnderpassCrossings++;
                    UnderpassDeepestM = Mathf.Max(UnderpassDeepestM, depth);
                }
                // the street's other crossings (a ramp beside the freeway over
                // the same street) take the same underpass to their own need
                var dugStreet = new HashSet<int>();
                foreach (var q in queue) dugStreet.Add(q.edge);
                for (int ci = 0; ci < NC; ci++)
                {
                    var c = map.crossings[ci];
                    if (!c.forced || !dugStreet.Contains(c.under) || !float.IsNaN(preOverY[ci]) && TrenchWhy[ci] != null) continue;
                    var over = map.edges[c.over]; var under = map.edges[c.under];
                    ProjectOn(over, c.at, out float sO);
                    ProjectOn(under, c.at, out float sU);
                    float target = over.YAt(sO) - ClearanceM - DeckThick, depth = under.YAt(sU) - target;
                    if (depth <= 0.01f) continue;
                    TrenchWhy[ci] = $"UNDERPASS: beside the freeway's underpass, the street dug {depth:0.0} m under it";
                    queue.Enqueue((c.under, sU, sU, target, RampCutGrade, 3, -1));
                    UnderpassCrossings++;
                }
                if (queue.Count > 0) goto drain;
            }
            // THE CUTS ARE A CEILING for the approach cones (exit 3A): each dug
            // crossing's under road, at its bottom, climbing out at the grade
            // it was dug with (RaiseCone)
            cutCaps = new List<(float s, float y, float grade)>[map.edges.Length];
            for (int ci = 0; ci < NC; ci++)
            {
                bool under = TrenchedCrossings[ci], street = TrenchWhy[ci] != null && TrenchWhy[ci].StartsWith("UNDERPASS");
                if (!UnderpassOn || !under && !street) continue;
                var c = map.crossings[ci];
                var u = map.edges[c.under];
                ProjectOn(u, c.at, out float sU);
                (cutCaps[c.under] ??= new List<(float, float, float)>(2)).Add((sU, u.YAt(sU), street ? RampCutGrade : ApproachGrade));
            }
            // ...carried through the nodes along the road it was dug in (the
            // freeway's mainline, the street's own blocks), so a cone that
            // reaches the cut by another edge meets the same ceiling there
            cutCapNode = new float[map.nodes.Length];
            for (int i = 0; i < cutCapNode.Length; i++) cutCapNode[i] = float.PositiveInfinity;
            cutCapGrade = new float[map.edges.Length];
            for (int ei = 0; ei < map.edges.Length; ei++)
            {
                if (cutCaps[ei] == null) continue;
                var e = map.edges[ei];
                cutCapGrade[ei] = cutCaps[ei][0].grade;
                cutCapNode[e.a] = Mathf.Min(cutCapNode[e.a], CutCap(e, 0f));
                cutCapNode[e.b] = Mathf.Min(cutCapNode[e.b], CutCap(e, e.length));
            }
            for (int round = 0; round < 64; round++)
            {
                bool changed = false;
                foreach (var e in map.edges)
                {
                    if (e.a == e.b || e.tunnel || e.link) continue;
                    float g = e.cls >= 5 ? ApproachGrade : RampCutGrade;
                    float ya = cutCapNode[e.a], yb = cutCapNode[e.b];
                    if (float.IsInfinity(ya) && float.IsInfinity(yb)) continue;
                    if (cutCapGrade[e.index] == 0f) cutCapGrade[e.index] = g;
                    if (ya + e.length * g < yb - 0.01f) { cutCapNode[e.b] = ya + e.length * g; changed = true; }
                    if (yb + e.length * g < ya - 0.01f) { cutCapNode[e.a] = yb + e.length * g; changed = true; }
                }
                if (!changed) break;
            }

            foreach (var e in map.edges)
            {
                bool pa = !float.IsNaN(pinnedNodeY[e.a]), pb = !float.IsNaN(pinnedNodeY[e.b]);
                if (!pa && !pb) continue;
                if (pa) map.nodeY[e.a] = pinnedNodeY[e.a];
                if (pb) map.nodeY[e.b] = pinnedNodeY[e.b];
                if (e.link)
                {
                    foreach (var (node, fromA) in new[] { (e.a, true), (e.b, false) })
                    {
                        if (float.IsNaN(pinnedNodeY[node])) continue;
                        float cut = pinnedNodeY[node];
                        for (int i = 0; i < e.stS.Length; i++)
                        {
                            float dist = fromA ? e.stS[i] : e.length - e.stS[i];
                            float want = cut + dist * 0.08f;
                            if (e.stY[i] > want) e.stY[i] = want;
                        }
                    }
                }
                else BlendEndsToNodes(map, e);
            }
            // the cut as SinkTrenches leaves it, where a group's cut wants it
            // (RelaxTrenches gives back from here)
            if (trenchWant != null)
            {
                trenchPost = new Dictionary<long, float>(trenchWant.Count);
                foreach (var key in trenchWant.Keys) trenchPost[key] = map.edges[(int)(key >> 20)].stY[(int)(key & 0xFFFFF)];
                trenchGiven = new float[trenchUnits.Count];
            }
        }

        /// <summary>The dug groups (their crossings, ramps in the cut
        /// included), each lowered station's height before any cut, and what
        /// each group's cut wants there (plan B2; <see cref="RelaxTrenches"/>).</summary>
        /// <summary>UNDERPASSES (exit 3A, 2026-10-05; OFF: PSX_CITY_UNDERPASS=1 turns
        /// them on - 61 freeway steps over 8% when on): a street under a freeway that a cut has lowered by more
        /// than <see cref="UnderpassReachedM"/> at the crossing is dug under it
        /// instead of the freeway humping out of its cut.</summary>
        public static readonly bool UnderpassOn = System.Environment.GetEnvironmentVariable("PSX_CITY_UNDERPASS") == "1";
        public const float UnderpassReachedM = 0.25f;
        public static int UnderpassCrossings { get; private set; }
        public static float UnderpassDeepestM { get; private set; }

        static List<(float s, float y, float grade)>[] cutCaps;
        static float[] cutCapNode, cutCapGrade;
        static float CutCap(CityMap.Edge e, float s)
        {
            if (cutCaps == null || e.index >= cutCaps.Length) return float.PositiveInfinity;
            float cap = float.PositiveInfinity;
            var l = cutCaps[e.index];
            if (l != null) foreach (var (cs, cy, g) in l) cap = Mathf.Min(cap, cy + Mathf.Abs(s - cs) * g);
            if (cutCapNode != null && cutCapGrade[e.index] > 0f)
                cap = Mathf.Min(cap, Mathf.Min(cutCapNode[e.a] + s * cutCapGrade[e.index], cutCapNode[e.b] + (e.length - s) * cutCapGrade[e.index]));
            return cap;
        }

        static List<List<int>> trenchGroups;
        /// <summary>The cut's units: one per carriageway of a dug group, one
        /// per ramp in its cut (the group, the unit's crossings).</summary>
        static List<(int group, List<int> crossings)> trenchUnits;
        static Dictionary<long, float> trenchPre, trenchPost;
        static Dictionary<long, List<(int g, float want)>> trenchWant;
        /// <summary>What each unit has given back so far this solve.</summary>
        static float[] trenchGiven;
        /// <summary>A dug group whose street stands more than this over the
        /// clearance its cut was dug for gives the excess back.</summary>
        public const float TrenchRelaxMinM = 0.1f;
        /// <summary>How much more one carriageway of a group may give back
        /// than the one with the least spare (PROFILE judges the two at
        /// 0.5 m).</summary>
        public const float TrenchPairSlackM = 0.4f;
        /// <summary>Stations the last solve raised giving cuts back, and the
        /// groups that gave.</summary>
        public static int TrenchRelaxRaised { get; private set; }
        public static int TrenchRelaxGroups { get; private set; }

        /// <summary>
        /// ONE MOVE, NOT TWO (plan B2). A cut is dug for its street's height
        /// when the solve begins; the raise loop can still lift that street
        /// (a cone from a junction that met a raised ramp, a twin's hold) -
        /// West 5th Street rose 3 m on its ramp to I-77's southbound exit,
        /// and stood 7.6 m over a freeway dug 5.55 m under where it began.
        /// Then the freeway gives the excess back: every station a dug group
        /// lowered rises from where the cut left it by the spare clearance over
        /// the crossings of its own carriageway - at most
        /// <see cref="TrenchPairSlackM"/> more than the group's other
        /// carriageway gives, so the two stay together; a ramp in the cut by
        /// no more than its carriageways - never above where it was before the
        /// cut, and by no more than the least any other cut there has given.
        /// The cones carry the rise along the freeway. Raises only, so the
        /// loop it runs in still settles. Returns the stations raised.
        /// </summary>
        static int RelaxTrenches(CityMap map)
        {
            if (!TrenchGroupsOn || trenchGroups == null || trenchWant == null || trenchWant.Count == 0 || trenchPost == null) return 0;
            // each unit's spare clearance over its own crossings
            int U = trenchUnits.Count;
            var spare = new float[U];
            for (int u = 0; u < U; u++)
            {
                float E = float.MaxValue;
                foreach (int ci in trenchUnits[u].crossings)
                {
                    var c = map.crossings[ci];
                    var over = map.edges[c.over]; var under = map.edges[c.under];
                    ProjectOn(over, c.at, out float sO);
                    ProjectOn(under, c.at, out float sU);
                    E = Mathf.Min(E, over.YAt(sO) - DeckThick - ClearanceM - under.YAt(sU));
                }
                spare[u] = E;
            }
            // what each unit has given in all, after this round: what it has
            // given plus its spare now, but a carriageway no more than
            // TrenchPairSlackM over its group's least such total (PROFILE
            // judges the two carriageways at 0.5 m; bounding each round
            // instead let the slack add up round on round: Lakeview Road's
            // two carriageways of I-77 1.38 m apart in the B2 audit run), and a
            // ramp in the cut no more than its group's carriageways have (it
            // meets them at their gores: more, and its stub to the gore
            // climbs - 20% on I-485's at Shopton Road, emulated)
            var total = new float[U];
            var cwMin = new float[trenchGroups.Count];
            for (int g = 0; g < cwMin.Length; g++) cwMin[g] = float.MaxValue;
            bool IsRamp(int u) => map.edges[map.crossings[trenchUnits[u].crossings[0]].under].link;
            for (int u = 0; u < U; u++)
            {
                total[u] = trenchGiven[u] + (spare[u] < float.MaxValue ? Mathf.Max(0f, spare[u]) : 0f);
                if (!IsRamp(u)) cwMin[trenchUnits[u].group] = Mathf.Min(cwMin[trenchUnits[u].group], total[u]);
            }
            bool any = false;
            for (int u = 0; u < U; u++)
            {
                float cap = cwMin[trenchUnits[u].group];
                if (cap == float.MaxValue) cap = 0f;
                float want = IsRamp(u) ? Mathf.Min(total[u], cap) : Mathf.Min(total[u], cap + TrenchPairSlackM);
                if (want > trenchGiven[u] + TrenchRelaxMinM) { trenchGiven[u] = want; any = true; }
            }
            if (!any) return 0;
            int raised = 0;
            var gave = new HashSet<int>();
            foreach (var kv in trenchWant)
            {
                int ei = (int)(kv.Key >> 20), i = (int)(kv.Key & 0xFFFFF);
                var e = map.edges[ei];
                if (i >= e.stY.Length || e.SeatedAt(i)) continue;
                // the cut rises by the least any unit cutting here has given
                float G = float.MaxValue; int by = -1;
                foreach (var (u, _) in kv.Value) if (trenchGiven[u] < G) { G = trenchGiven[u]; by = u; }
                float floor = Mathf.Min(trenchPre[kv.Key], trenchPost[kv.Key] + G);
                if (e.stY[i] >= floor - 0.02f) continue;
                e.stY[i] = floor;
                raised++;
                if (by >= 0) gave.Add(trenchUnits[by].group);
            }
            TrenchRelaxRaised += raised;
            TrenchRelaxGroups = Mathf.Max(TrenchRelaxGroups, gave.Count);
            return raised;
        }

        /// <summary>A deck's reach past the end of its edge (a crossing near
        /// the over road's node): the stations of the road's continuation
        /// there (its best-aligned arm, within 60 degrees) within
        /// <paramref name="left"/> of the node are structure too.</summary>
        static void DeckThrough(CityMap map, CityMap.Edge from, int node, float left, int hops)
        {
            if (left <= 0f || hops > 3) return;
            Vector2 dirIn = from.b == node ? from.TangentAt(from.length) : -from.TangentAt(0f);
            CityMap.Edge best = null; float bestDot = 0.5f;
            foreach (int oi in map.nodeEdges[node])
            {
                var o = map.edges[oi];
                if (o == from || o.a == o.b || o.stS == null) continue;
                Vector2 d = o.a == node ? o.TangentAt(0f) : -o.TangentAt(o.length);
                float dot = Vector2.Dot(d, dirIn) + (RoadKey(o) == RoadKey(from) ? 0.5f : 0f);
                if (dot > bestDot) { bestDot = dot; best = o; }
            }
            if (best == null) return;
            bool fromA = best.a == node;
            for (int i = 0; i < best.stS.Length; i++)
                if ((fromA ? best.stS[i] : best.length - best.stS[i]) <= left) best.stElev[i] = true;
            if (left > best.length) DeckThrough(map, best, fromA ? best.b : best.a, left - best.length, hops + 1);
        }

        /// <summary>A road's identity for the trench groups: its name, or the
        /// edge itself when it has none.</summary>
        static string RoadKey(CityMap.Edge e) => string.IsNullOrEmpty(e.name) ? "#" + e.index : e.name;

        /// <summary>Would a cut <paramref name="depth"/> deep at arc
        /// <paramref name="sAt"/> of edge <paramref name="ei"/>, climbing out at
        /// <paramref name="grade"/>, reach a water span (plus
        /// <see cref="TrenchWaterPadM"/>)? Along the edge, and with
        /// <paramref name="through"/> on into the freeway mainline beyond its
        /// nodes, as the trough is carried. The span found, or null.</summary>
        static string CutReachesWater(CityMap map, List<Vector2>[] spansOf, int ei, float sAt, float depth, float grade, bool through)
        {
            float reach = Mathf.Max(0f, depth) / grade + TrenchWaterPadM;
            var e = map.edges[ei];
            string hit = SpanIn(spansOf, ei, sAt - reach, sAt + reach);
            if (hit != null || !through) return hit;
            hit = WaterBeyond(map, spansOf, ei, e.b, reach - (e.length - sAt), 0);
            return hit ?? WaterBeyond(map, spansOf, ei, e.a, reach - sAt, 0);
        }

        static string SpanIn(List<Vector2>[] spansOf, int ei, float lo, float hi)
        {
            var l = spansOf[ei];
            if (l == null) return null;
            foreach (var sp in l)
                if (sp.y + TrenchWaterPadM >= lo && sp.x - TrenchWaterPadM <= hi)
                    return $"the water span on e{ei} at s {sp.x:0}-{sp.y:0}";
            return null;
        }

        static string WaterBeyond(CityMap map, List<Vector2>[] spansOf, int from, int node, float left, int hops)
        {
            if (left <= 0f || hops > 8) return null;
            foreach (int oi in map.nodeEdges[node])
            {
                if (oi == from) continue;
                var o = map.edges[oi];
                if (o.cls < 5 || o.link || o.tunnel || o.a == o.b) continue;
                bool fromA = o.a == node;
                string hit = fromA ? SpanIn(spansOf, oi, 0f, left) : SpanIn(spansOf, oi, o.length - left, o.length);
                if (hit != null) return hit;
                hit = WaterBeyond(map, spansOf, oi, fromA ? o.b : o.a, left - o.length, hops + 1);
                if (hit != null) return hit;
            }
            return null;
        }

        /// <summary>How far along the road from arc <paramref name="s"/> of
        /// edge <paramref name="ei"/> its nearest JUNCTION is: a node of three
        /// arms or more, or a dead end; a node of two (an OSM way split) is
        /// walked through. Searched to <see cref="TrenchEndM"/> (beyond that
        /// the exact distance does not matter).</summary>
        static float JunctionDistance(CityMap map, int ei, float s)
        {
            var e = map.edges[ei];
            return Mathf.Min(JunctionAlong(map, ei, e.b, e.length - s, 0), JunctionAlong(map, ei, e.a, s, 0));
        }

        static float JunctionAlong(CityMap map, int from, int node, float d, int hops)
        {
            if (d >= TrenchEndM || hops > 8) return d;
            var arms = map.nodeEdges[node];
            if (arms.Count != 2) return d;
            int oi = arms[0] == from ? arms[1] : arms[0];
            var o = map.edges[oi];
            if (o.a == o.b) return d;
            return JunctionAlong(map, oi, o.a == node ? o.b : o.a, d + o.length, hops + 1);
        }

        /// <summary>
        /// Which stations are a DECK (no ground under them) and which are an
        /// EMBANKMENT (the ground graded up to them). A tagged bridge and a
        /// water span were marked as they were solved; here every enforced
        /// crossing marks its OVER road as structure across the under road's
        /// whole corridor and blend, both sides (<see cref="DeckReach"/>), so
        /// the under road's verge is never pinned up into a bank by the road
        /// crossing it. Beyond that reach the approach is a fill. Anything
        /// still standing more than <see cref="ElevMarginM"/> above the
        /// terrain is taken for an untagged viaduct.
        /// </summary>
        static void MarkStructure(CityMap map)
        {
            ReachPastStations = ReachPastEdges = 0;
            for (int ci = 0; ci < map.crossings.Length; ci++)
            {
                if (crossingOn != null && ci < crossingOn.Length && !crossingOn[ci]) continue;
                var c = map.crossings[ci];
                var over = map.edges[c.over];
                var under = map.edges[c.under];
                ProjectOn(over, c.at, out float sO);
                ProjectOn(under, c.at, out float sU);
                float reach = DeckReach(over, under, sO, sU);
                for (int i = 0; i < over.stS.Length; i++)
                    if (Mathf.Abs(over.stS[i] - sO) <= reach) over.stElev[i] = true;
                if (ReachPastEndOn && RealOn) ReachPastEnd(map, over, under, sO, sU);
            }
            int margin = 0, marginTwin = 0, marginMeasured = 0;
            // (plan B1) which edges are a twin deck's or meet one at a node:
            // the margin stations there are counted apart, for the TWIN report
            bool[] nearTwin = null;
            if (map.deckUnionsOf != null)
            {
                nearTwin = new bool[map.edges.Length];
                var nodeTwin = new bool[map.nodes.Length];
                foreach (var e in map.edges)
                    if (map.deckUnionsOf[e.index] != null) { nodeTwin[e.a] = true; nodeTwin[e.b] = true; }
                foreach (var e in map.edges) nearTwin[e.index] = nodeTwin[e.a] || nodeTwin[e.b];
            }
            // a road over a creek pipe is an EMBANKMENT whatever it stands
            // over the grid (plan B2, owner Q8): never a deck by the margin -
            // nor is any road beside the pipe (a divided road's other
            // carriageway: its margin deck's cap dug 3.3 m under Highland
            // Creek Parkway's culvert, the first B2 run)
            var culvertWin = new Dictionary<int, List<Vector2>>();
            void Exempt(int ei, float a, float b)
            {
                if (!culvertWin.TryGetValue(ei, out var l)) culvertWin[ei] = l = new List<Vector2>(1);
                l.Add(new Vector2(a, b));
            }
            if (map.creekCulverts != null)
            {
                var near = new HashSet<int>();
                foreach (var x in map.creekCulverts)
                {
                    if (x.edge < 0 || x.edge >= map.edges.Length) continue;
                    Exempt(x.edge, x.s - x.halfAlong - StationStep, x.s + x.halfAlong + StationStep);
                    var at = map.edges[x.edge].PointAt(x.s);
                    near.Clear();
                    map.EdgeSegsInRect(at - Vector2.one * CulvertBesideM, at + Vector2.one * CulvertBesideM, near);
                    foreach (int packed in near)
                    {
                        int ei = packed >> 12, si = packed & 0xFFF;
                        if (ei == x.edge) continue;
                        var o = map.edges[ei];
                        if (si + 1 >= o.pts.Length) continue;
                        ProjectOn(o, at, out float so);
                        if (Vector2.Distance(o.PointAt(so), at) > CulvertBesideM) continue;
                        Exempt(ei, so - x.halfAlong - StationStep, so + x.halfAlong + StationStep);
                    }
                }
            }
            // REAL HEIGHTS: structure is what OSM tags, never a height margin
            if (!RealOn)
            foreach (var e in map.edges)
            {
                culvertWin.TryGetValue(e.index, out var win);
                for (int i = 0; i < e.stS.Length; i++)
                {
                    if (e.stElev[i]) continue;
                    if (win != null)
                    {
                        bool inWin = false;
                        foreach (var w in win) if (e.stS[i] >= w.x && e.stS[i] <= w.y) { inWin = true; break; }
                        if (inWin) continue;
                    }
                    var p = e.PointAt(e.stS[i]);
                    if (e.stY[i] > RoadBaseY(p.x, p.y) + ElevMarginM)
                    {
                        // leftover item 1: the lidar SAW this road on the
                        // ground here (an embankment, not a deck), and the
                        // solve kept it there
                        if (Measured(e) && e.MeasuredGroundAt(e.stS[i]) && Mathf.Abs(e.stY[i] - e.MeasuredYAt(e.stS[i])) < 0.5f)
                        { marginMeasured++; continue; }
                        e.stElev[i] = true; margin++;
                        if (nearTwin != null && nearTwin[e.index]) marginTwin++;
                    }
                }
            }
            MarginStructureStations = margin;
            MarginStationsNearTwins = marginTwin;
            MeasuredMarginExempt = marginMeasured;
        }

        /// <summary>
        /// The SAG at every station: how much the grade INCREASES there
        /// (grade out minus grade in, never negative), kept on the edge.
        /// <see cref="CityMap.Edge.SagAt"/> turns it into the extra sink the
        /// corridor pin needs at any arc position.
        ///
        /// The ground under a road is an 8 m lattice pinned from the road's
        /// own height, and a lattice is straight between its corners while
        /// the road bends at its stations. On a straight road the corners and
        /// the road points share one affine projection, so by Jensen the
        /// straight lattice runs ABOVE the bent road only where the profile is
        /// convex from below — a dip, the foot of an approach cone, a trench
        /// floor — and BELOW it at a crest. This measured the other way round
        /// until 2026-09-13: humps were sunk (up to 0.66 m of 20 cm kerb over
        /// a 6.5%/6.5% crest) and dips got nothing, and a replica of the
        /// lattice put grass 15 cm through the lanes of a 6.5% dip even with
        /// the old 0.20 m sink. With this allowance it holds exactly 0.10 m
        /// under the tarmac on every orientation and phase the replica tried
        /// (dip, cone foot, smooth sag, dip-then-crest, two dips).
        ///
        /// A node is a break too: the chord from one arm through the node to
        /// another sees the rise of both, so an edge END carries the worst
        /// pair it forms with any other arm there (a flat side street meeting
        /// a hill road is a sag for the path onto the hill; a straight grade
        /// through a node is not).
        /// </summary>
        static void MeasureSags(CityMap map)
        {
            foreach (var e in map.edges)
            {
                int n = e.stY.Length;
                e.stSag = new float[n];
                for (int i = 1; i < n - 1; i++)
                {
                    float d1 = e.stS[i] - e.stS[i - 1], d2 = e.stS[i + 1] - e.stS[i];
                    if (d1 < 0.5f || d2 < 0.5f) continue;
                    float gIn = (e.stY[i] - e.stY[i - 1]) / d1;
                    float gOut = (e.stY[i + 1] - e.stY[i]) / d2;
                    e.stSag[i] = Mathf.Max(0f, gOut - gIn);
                }
            }
            var rises = new List<(CityMap.Edge e, bool atA, float rise)>(8);
            for (int n = 0; n < map.nodes.Length; n++)
            {
                rises.Clear();
                foreach (var ei in map.nodeEdges[n])
                {
                    var e = map.edges[ei];
                    int last = e.stS.Length - 1;
                    if (last < 1 || e.a == e.b) continue;
                    bool fromA = e.a == n;
                    float ds = fromA ? e.stS[1] - e.stS[0] : e.stS[last] - e.stS[last - 1];
                    if (ds < 0.5f) continue;
                    float rise = fromA ? (e.stY[1] - e.stY[0]) / ds : (e.stY[last - 1] - e.stY[last]) / ds;
                    rises.Add((e, fromA, rise));
                }
                for (int i = 0; i < rises.Count; i++)
                {
                    float worst = 0f;
                    for (int j = 0; j < rises.Count; j++)
                        if (j != i) worst = Mathf.Max(worst, rises[i].rise + rises[j].rise);
                    var (e, atA, _) = rises[i];
                    int st = atA ? 0 : e.stSag.Length - 1;
                    e.stSag[st] = Mathf.Max(e.stSag[st], worst);
                }
            }
        }

        // ------------------------------------------------------------------
        //  Ramps beside their mainlines
        // ------------------------------------------------------------------
        /// <summary>
        /// THE RAMP IS THE MAINLINE UNTIL IT LEAVES IT.
        ///
        /// Reported as "entrance ramps going up through the centre of a road
        /// like a staircase in the centre of a house". OSM joins a ramp to its
        /// carriageway at the END of the taper, so for its last hundred metres
        /// or so a ramp's ribbon lies inside the mainline's; CityMeshes clips
        /// it against the host there (see EmitBranch) — but only while the two
        /// are within 0.6 m in height, and nothing here ever made them so.
        /// Every edge was solved on its own profile and they met at the NODE,
        /// so a ramp still climbing toward its overpass, or a mainline dug
        /// into a trench under a suburban bridge, left the ramp standing up to
        /// five metres out of the lanes it was drawn inside: the clip let go,
        /// and the ramp's sliver climbed through the air like a stair
        /// stringer. The census counted 5.7 km of it city-wide, 2.3 km of it
        /// more than a metre off.
        ///
        /// So a branch station inside its host's gore (CityMeshes.BranchSeats,
        /// the tile's own walk in plan) is SEATED: it takes the host's height
        /// under it, every pass that raises roads leaves it alone, and it is
        /// put back on the host after every pass that moves hosts. Beyond the
        /// last seated station the branch CLIMBS OUT at its class's grade (or
        /// the grade its far end demands, if steeper), which is where a real
        /// ramp starts to separate vertically: after it has separated in plan.
        /// </summary>
        static readonly List<(int edge, int st, int host, float hostS)> seated = new List<(int, int, int, float)>(4096);
        /// <summary>Stations of a street BRANCH (not a ramp) inside its host's
        /// gore zone: the vertical curves pull them onto the host's height
        /// (see VerticalCurves), softly - never the host onto them.</summary>
        static readonly List<(int edge, int st, int host, float hostS)> streetSeats = new List<(int, int, int, float)>(2048);
        /// <summary>Per street seat: the ribbon that station shapes runs into
        /// its host's lanes there (CityMeshes.Seat.overlaps) - the seats the
        /// vertical curves PIN, not just pull.</summary>
        static readonly List<bool> streetSeatInto = new List<bool>(2048);
        /// <summary>Each seated run's last station and which way leads away
        /// from the host (+1 toward the edge's b end).</summary>
        static readonly List<(int edge, int boundary, int dir)> climbs = new List<(int, int, int)>(1024);

        /// <summary>Seated stations, per solve: pure plan geometry.</summary>
        public static int SeatedStationCount => seated.Count;
        /// <summary>What finding the seats cost this solve, for the load log.</summary>
        public static long SeatPrepMs { get; private set; }

        /// <summary>For the audit: which stations of an edge are seated and on
        /// what, and where it climbs out.</summary>
        public static string DescribeSeats(int edge)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var (ei, st, h, hs) in seated)
                if (ei == edge && h >= 0) sb.Append($" st{st}->e{h}@{hs:0}");
            foreach (var (ei, b, d) in climbs)
                if (ei == edge) sb.Append($" climb from st{b} dir{d}");
            return sb.Length == 0 ? " (no seats)" : sb.ToString();
        }

        /// <summary>The steepest a lane seated on two hosts may climb between
        /// its two seated runs (see PrepareSeats; the grade audit's ceiling is
        /// 16%, and the raises after the seats can still move a host).</summary>
        const float SeatStepGrade = 0.10f;
        /// <summary>The step between two such runs that starts the split: a
        /// grade this steep is near the audit's ceiling; anything gentler was
        /// always left as it was.</summary>
        const float SeatStepTrigger = 0.13f;
        /// <summary>Stations given up by runs meeting on two hosts, last solve.</summary>
        public static int SeatStepsSplit { get; private set; }
        /// <summary>Stations put in at the seat zones' ends and inside them (CityMeshes.SeatIntoOnly), last solve.</summary>
        public static int SeatStationsAdded { get; private set; }
        /// <summary>A seat zone's end within this of a station is that station.</summary>
        const float SeatEndSnapM = 0.5f;
        /// <summary>Inside a seat zone no two stations further apart than this.</summary>
        const float SeatStationMaxM = 5f;

        /// <summary>The node trims the seats were found with (plan only): the
        /// junction landings run each arm's plane out to its fan's corner.</summary>
        static CityMeshes.Trims solveTrims;
        static void PrepareSeats(CityMap map)
        {
            seated.Clear();
            SeatStationsFreed = 0;
            climbs.Clear();
            seatRuns.Clear();
            seatPairs.Clear();
            SeatStepsSplit = 0;
            foreach (var e in map.edges) e.stSeat = null;
            // (dividers round 3) no divider plan from these trims: only the OSM bridges
            // are structure yet, and the one plan is made on the solved state
            CityMeshes.DividerSeatPass = true;
            CityMeshes.Trims seatTrims;
            try { seatTrims = CityMeshes.ComputeTrims(map); }
            finally { CityMeshes.DividerSeatPass = false; }
            solveTrims = seatTrims;
            var seats = CityMeshes.BranchSeats(map, seatTrims);
            // (launch spots 2026-11-05) the links beside their host at a fan, seated like ramps
            seats.AddRange(CityMeshes.BesideLinkSeats(map, seatTrims, PlanePosLive));
            // (round 11, STREETSEAT) a street branch too, where its ribbon runs into its host's pavement
            R11StreetSeats = 0;
            if (R11StreetSeatOn && CityMeshes.SeatIntoOnly)
            {
                var ss = CityMeshes.StreetIntoSeats(map, seatTrims, out int refusedRoom, out int refusedBoth);
                R11StreetSeats = ss.Count; R11StreetRefusedRoom = refusedRoom; R11StreetRefusedBoth = refusedBoth;
                seats.AddRange(ss);
            }
            // REAL HEIGHTS round 3 (CityMeshes.SeatIntoOnly): the seat zone is
            // where the ramp's ribbon is IN its host's pavement, and it ends
            // between stations 8-10 m apart. A station at its end, and none
            // more than SeatStationMaxM apart inside it, so the ramp is on its
            // host exactly as far as the host's pavement covers it and leaves
            // it from there (a station past the end held the ramp on the host
            // up to a station's length outside it).
            SeatStationsAdded = 0;
            if (CityMeshes.SeatIntoOnly)
                foreach (var seat in seats)
                    foreach (var (ei, s0, s1, dir) in seat.pieces)
                    {
                        var e = map.edges[ei];
                        float sEnd = dir > 0 ? s1 : s0;
                        if (sEnd > 0.5f && sEnd < e.length - 0.5f)
                        {
                            int near = 0;
                            for (int i = 1; i < e.stS.Length; i++) if (Mathf.Abs(e.stS[i] - sEnd) < Mathf.Abs(e.stS[near] - sEnd)) near = i;
                            if (Mathf.Abs(e.stS[near] - sEnd) > SeatEndSnapM) { InsertStation(e, sEnd); SeatStationsAdded++; }
                        }
                        for (int guard = 0; guard < 128; guard++)
                        {
                            int wi = -1; float wl = SeatStationMaxM;
                            for (int i = 1; i < e.stS.Length; i++)
                            {
                                float a = Mathf.Max(e.stS[i - 1], s0), b = Mathf.Min(e.stS[i], s1);
                                if (b - a < 0.5f) continue;   // not in the zone
                                float l = e.stS[i] - e.stS[i - 1];
                                if (l > wl) { wl = l; wi = i; }
                            }
                            if (wi < 0) break;
                            float a2 = Mathf.Max(e.stS[wi - 1], s0), b2 = Mathf.Min(e.stS[wi], s1);
                            InsertStation(e, 0.5f * (a2 + b2)); SeatStationsAdded++;
                        }
                    }
            // the other branches' zones, for the vertical curves' SOFT seats
            streetSeats.Clear();
            streetSeatInto.Clear();
            if (VerticalCurvesOn)
                foreach (var seat in CityMeshes.BranchSeats(map, seatTrims, streetsOnly: true))
                    foreach (var (ei, s0, s1, dir) in seat.pieces)
                    {
                        var e = map.edges[ei];
                        for (int i = 1; i < e.stS.Length - 1; i++)
                        {
                            if (e.stS[i] < s0 - 0.01f || e.stS[i] > s1 + 0.01f) continue;
                            int h = seat.HostAt(e.PointAt(e.stS[i]), out float hs);
                            if (h < 0 || h == ei) continue;
                            streetSeats.Add((ei, i, h, hs));
                            // does the ribbon this station shapes (to its
                            // neighbours either side) run INTO the host's lanes?
                            bool into = false;
                            foreach (var (oe, o0, o1) in seat.overlaps)
                                if (oe == ei && o1 >= e.stS[i - 1] && o0 <= e.stS[i + 1]) { into = true; break; }
                            streetSeatInto.Add(into);
                        }
                    }
            // Each run's stations inside the gore, first, per edge, so the
            // runs of one edge can be judged against each other.
            var runs = new List<(CityMeshes.Seat seat, int ei, int first, int last, int dir)>();
            var runsOf = new Dictionary<int, List<int>>();
            foreach (var seat in seats)
                foreach (var (ei, s0, s1, dir) in seat.pieces)
                {
                    var e = map.edges[ei];
                    int n = e.stS.Length;
                    int first = -1, last = -1;
                    float tol = CityMeshes.SeatIntoOnly ? SeatEndSnapM : 0.01f;
                    for (int i = 0; i < n; i++)
                        if (e.stS[i] >= s0 - tol && e.stS[i] <= s1 + tol) { if (first < 0) first = i; last = i; }
                    if (first < 0) continue;
                    if (!runsOf.TryGetValue(ei, out var l)) runsOf[ei] = l = new List<int>(2);
                    l.Add(runs.Count);
                    runs.Add((seat, ei, first, last, dir));
                }
            // Each run's range as it will be seated: ONE station past its far
            // end (the height between the last seated station and the next
            // is a lerp, and a climb starting inside the run lifts its last
            // few metres off the host before the tile stops clipping them).
            int R = runs.Count;
            var rFirst = new int[R];
            var rLast = new int[R];
            for (int r = 0; r < R; r++)
            {
                var (seat, ei, first, last, dir) = runs[r];
                int n = map.edges[ei].stS.Length;
                // (into-only seats: the zone's end IS a station, put there above)
                if (!CityMeshes.SeatIntoOnly)
                {
                    if (dir > 0 && last < n - 1) last++;
                    if (dir < 0 && first > 0) first--;
                }
                rFirst[r] = first; rLast[r] = last;
            }
            // Two runs of one edge walked in from its opposite ends: where
            // they overlap, the run seated first keeps the shared stations
            // (the seating below skips a station already seated), so the
            // other's range starts, or ends, where it really does. Each such
            // pair is watched by SeatBranches (see SplitTwoHosts).
            var pairsOf = new List<(int ei, int a, int b)>();
            foreach (var kv in runsOf)
            {
                var list = kv.Value;
                if (list.Count < 2) continue;
                foreach (int a in list)
                    foreach (int b in list)
                    {
                        if (runs[a].dir <= 0 || runs[b].dir >= 0 || runs[a].seat == runs[b].seat) continue;
                        if (rFirst[a] > rLast[a] || rFirst[b] > rLast[b]) continue;
                        if (rFirst[b] <= rLast[a])
                        {
                            if (a < b) rFirst[b] = rLast[a] + 1; else rLast[a] = rFirst[b] - 1;
                            if (rFirst[a] > rLast[a] || rFirst[b] > rLast[b]) continue;
                        }
                        pairsOf.Add((kv.Key, a, b));
                    }
            }
            var runSlot = new int[R];
            for (int r = 0; r < R; r++)
            {
                runSlot[r] = -1;
                var seat = runs[r].seat;
                int ei = runs[r].ei, first = rFirst[r], last = rLast[r], dir = runs[r].dir;
                if (first > last) continue;
                var e = map.edges[ei];
                int n = e.stS.Length;
                var mine = new List<int>();
                for (int i = first; i <= last; i++)
                {
                    // (round 11, STREETSEAT) a street branch's node end stays the junction's: seated, it
                    // would pin the node and stand every other arm's landing down there
                    if (!e.link && (i == 0 || i == n - 1)) continue;
                    int h = seat.HostAt(e.PointAt(e.stS[i]), out float hs);
                    if (h < 0 || h == ei) continue;
                    e.stSeat ??= new bool[n];
                    if (e.stSeat[i]) continue;      // already seated from its other end
                    e.stSeat[i] = true;
                    mine.Add(seated.Count);
                    seated.Add((ei, i, h, hs));
                }
                if (mine.Count == 0) continue;
                int boundary = dir > 0 ? last : first;
                int climb = -1;
                if ((dir > 0 && boundary < n - 1) || (dir < 0 && boundary > 0))
                {
                    climb = climbs.Count;
                    climbs.Add((ei, boundary, dir));
                }
                runSlot[r] = seatRuns.Count;
                seatRuns.Add((mine, climb, dir));
            }
            foreach (var (ei, a, b) in pairsOf)
                if (runSlot[a] >= 0 && runSlot[b] >= 0) seatPairs.Add((ei, runSlot[a], runSlot[b]));
        }

        /// <summary>The seated runs that meet another from their edge's other
        /// end: each run's indices into <see cref="seated"/> (in station
        /// order), its entry in <see cref="climbs"/> (or -1) and its
        /// direction; and the pairs, as (edge, run from the a end, run from
        /// the b end).</summary>
        static readonly List<(List<int> seats, int climb, int dir)> seatRuns = new List<(List<int>, int, int)>(1024);
        static readonly List<(int edge, int a, int b)> seatPairs = new List<(int, int, int)>(64);

        /// <summary>
        /// TWO HOSTS AT ONCE (WP-04). A short slip lane beside one road at its
        /// a end and another at its b end is seated on both, and where the two
        /// runs meet it steps from one host's height to the other's between
        /// two stations. On the old filtered ground the roads of a corner
        /// agreed; on the real 3DEP ground they stand 1.3-1.8 m apart, and the
        /// step was a 16-19% grade in 7-9 m (e271 between a ramp and Little
        /// Rock Road; e9017, W. T. Harris Boulevard's ramp). So each time the
        /// hosts have moved, a step steeper than <see cref="SeatStepTrigger"/>
        /// is split: the longer run gives up its station at the meeting point,
        /// alternately, until the lane can climb from one host to the other at
        /// <see cref="SeatStepGrade"/> over the stations freed (its climbs run
        /// from the new ends). Stations are only ever freed, never re-seated,
        /// so the solve's passes still converge.
        /// </summary>
        static void SplitTwoHosts(CityMap map)
        {
            foreach (var (ei, a, b) in seatPairs)
            {
                var e = map.edges[ei];
                var A = seatRuns[a]; var B = seatRuns[b];
                bool split = false;
                for (int guard = 0; guard < 64 && A.seats.Count > 0 && B.seats.Count > 0; guard++)
                {
                    int ia = seated[A.seats[A.seats.Count - 1]].st, ib = seated[B.seats[0]].st;
                    if (ib <= ia) break;
                    float dy = Mathf.Abs(e.stY[ia] - e.stY[ib]);
                    float span = Mathf.Max(0.5f, e.stS[ib] - e.stS[ia]);
                    if (dy <= (split ? SeatStepGrade : SeatStepTrigger) * span) break;
                    split = true;
                    bool fromA = A.seats.Count >= B.seats.Count;
                    var run = fromA ? A : B;
                    int k = fromA ? run.seats.Count - 1 : 0;
                    var t = seated[run.seats[k]];
                    seated[run.seats[k]] = (t.edge, t.st, -1, 0f);
                    e.stSeat[t.st] = false;
                    run.seats.RemoveAt(k);
                    if (run.climb >= 0)
                        climbs[run.climb] = run.seats.Count == 0 ? (ei, -1, run.dir)
                            : (ei, seated[run.seats[fromA ? run.seats.Count - 1 : 0]].st, run.dir);
                    SeatStepsSplit++;
                }
            }
        }

        /// <summary>Put every seated station back on its host, meet the
        /// nodes the seated runs end at, and grade each climb out. Returns
        /// how many far ends the climbs had to move, for the loop that
        /// reconciles nodes after it.</summary>
        static int SeatBranches(CityMap map)
        {
            if (seated.Count == 0) return 0;
            foreach (var (ei, st, h, hs) in seated)
                if (h >= 0) map.edges[ei].stY[st] = map.edges[h].YAt(hs);
            SplitTwoHosts(map);
            foreach (var (ei, st, h, hs) in seated)
            {
                if (h < 0) continue;   // freed (SplitTwoHosts)
                var e = map.edges[ei];
                if (st == 0) SeatNode(map, e.a, e.stY[0]);
                else if (st == e.stY.Length - 1) SeatNode(map, e.b, e.stY[st]);
            }
            int moves = 0;
            foreach (var (ei, boundary, dir) in climbs)
                if (boundary >= 0) moves += ClimbOut(map, map.edges[ei], boundary, dir, farEnds: true);
            return moves;
        }

        /// <summary>A node a seated run ends at takes the run's height, and so
        /// does every other RAMP end there (with its own climb out). A through
        /// road's end is never moved from here — at a merge node those ends
        /// are the host the run was seated on — and a higher one keeps the
        /// node up with it.</summary>
        static void SeatNode(CityMap map, int node, float y)
        {
            float ny = y;
            foreach (var oi in map.nodeEdges[node])
            {
                var o = map.edges[oi];
                if (o.a == o.b) continue;
                bool atA = o.a == node;
                int st = atA ? 0 : o.stY.Length - 1;
                if (o.SeatedAt(st)) continue;
                if (!o.link) { ny = Mathf.Max(ny, o.stY[st]); continue; }
                if (Mathf.Abs(o.stY[st] - y) < 0.01f) continue;
                o.stY[st] = y;
                ClimbOut(map, o, st, atA ? 1 : -1, farEnds: false);
            }
            map.nodeY[node] = ny;
        }

        /// <summary>
        /// From a fixed station, away along the edge: no steeper than the
        /// class allows, unless the next fixed height (a seated station or the
        /// far end) needs steeper, and then exactly as steep as that.
        ///
        /// A long ramp beside its mainline is seated to within a station of its
        /// far end, and that end's node was solved without it: a collector
        /// road on the I-277 bridge for 70 of its 81 m had 10 m left to drop
        /// 4.6 m to a node at ground level (50%), and one lying in the 277 cut
        /// for all 261 m had a junction 2.7 m above the cut at its far end. So
        /// with <paramref name="farEnds"/>, a far END out of reach of
        /// <see cref="ClimbReach"/> is moved into it: RAISED when it is too low
        /// (the node and its other arms follow through the solver's own snap
        /// and cones, which is why the caller counts the move), and LOWERED
        /// when it is too high but only where nothing but ground put it there
        /// (<see cref="LowerFarNode"/>). Anything else keeps the steep climb,
        /// which is what the geometry honestly is.
        /// </summary>
        static int ClimbOut(CityMap map, CityMap.Edge e, int from, int dir, bool farEnds)
        {
            int n = e.stY.Length;
            int far = from + dir;
            while (far > 0 && far < n - 1 && !e.SeatedAt(far)) far += dir;
            far = Mathf.Clamp(far, 0, n - 1);
            if (far == from) return 0;
            (float[] s, float[] y) rb = default;
            bool baseRamp = !Measured(e) && rampBase != null && rampBase.TryGetValue(e.index, out rb);
            float OwnAt(float at) => baseRamp ? BaseAt(rb, at) : e.MeasuredYAt(at);
            if (Measured(e) || baseRamp)
            {
                // (freeways only, 2026-10-03) and so does an unmeasured ramp at
                // a measured freeway, on the profile step 1 gave it: the seat
                // down in the freeway's real cut eases out on the same cosine
                // (an 8% line from the seat was a 38% step where it met a cone)
                // (leftover item 1) a measured ramp already leaves its host
                // on its real grade: the seat's offset from the measured
                // profile fades out over it on a cosine (C1, within the
                // launch radius), from each seated end - not an 8% line
                // from the seat, whose far end was a crest a car at speed
                // left (five climb-out launches in the first boxed run)
                float spanM = Mathf.Abs(e.stS[far] - e.stS[from]);
                if (spanM < 0.5f) return 0;
                float dFrom = e.stY[from] - OwnAt(e.stS[from]);
                bool farSeated = e.SeatedAt(far);
                int movesM = 0;
                // a far END the span cannot ease the seat's offset out to (at
                // three quarters of the class grade, on the cosine) carries
                // the rest: raised, or lowered where only ground put it there
                if (farEnds && !farSeated && (far == 0 || far == n - 1) && e.link)
                {
                    float carry = Mathf.Abs(dFrom) - MaxGrade(e) * 0.75f * spanM / (Mathf.PI * 0.5f);
                    if (carry > 0.02f)
                    {
                        int farNode = far == 0 ? e.a : e.b;
                        float want = OwnAt(e.stS[far]) + Mathf.Sign(dFrom) * carry;
                        if (dFrom > 0f && e.stY[far] < want - 0.02f) { e.stY[far] = want; movesM++; }
                        else if (dFrom < 0f && e.stY[far] > want + 0.02f && LowerFarNode(map, farNode, e, want)) movesM++;
                    }
                }
                float dFar = e.stY[far] - OwnAt(e.stS[far]);
                float lFrom = Mathf.Min(spanM, Mathf.Max(30f, Mathf.Abs(dFrom) / 0.015f)), lFar = Mathf.Min(spanM, Mathf.Max(30f, Mathf.Abs(dFar) / 0.015f));
                // (round 11, CLIMBC1) the offset leaves the seat on the seat's own grade (C1)
                if (R11ClimbC1On)
                {
                    float mFrom = R11SeatGradeOff(e, from, dir, OwnAt, spanM);
                    float mFar = farSeated ? R11SeatGradeOff(e, far, -dir, OwnAt, spanM) : 0f;
                    float rc = CrestR(e);
                    lFrom = R11ClimbLen(dFrom, mFrom, lFrom, spanM, rc);
                    lFar = R11ClimbLen(dFar, mFar, lFar, spanM, rc);
                    for (int i = from + dir; i != far; i += dir)
                    {
                        float a = Mathf.Abs(e.stS[i] - e.stS[from]), b = Mathf.Abs(e.stS[far] - e.stS[i]);
                        e.stY[i] = OwnAt(e.stS[i]) + R11Ease(dFrom, mFrom, lFrom, a) + R11Ease(dFar, mFar, lFar, b);
                    }
                    return movesM;
                }
                for (int i = from + dir; i != far; i += dir)
                {
                    float a = Mathf.Abs(e.stS[i] - e.stS[from]), b = Mathf.Abs(e.stS[far] - e.stS[i]);
                    float wa = a >= lFrom ? 0f : 0.5f * (1f + Mathf.Cos(Mathf.PI * a / lFrom));
                    float wb = b >= lFar ? 0f : 0.5f * (1f + Mathf.Cos(Mathf.PI * b / lFar));
                    e.stY[i] = OwnAt(e.stS[i]) + dFrom * wa + dFar * wb;
                }
                return movesM;
            }
            float yZ = e.stY[from];
            float span = Mathf.Abs(e.stS[far] - e.stS[from]);
            if (span < 0.5f) return 0;
            int moves = 0;
            if (farEnds && (far == 0 || far == n - 1) && !e.SeatedAt(far) && e.link)
            {
                float reach = ClimbReach(e) * span;
                int farNode = far == 0 ? e.a : e.b;
                if (e.stY[far] < yZ - reach - 0.02f)
                {
                    e.stY[far] = yZ - reach;
                    moves++;
                }
                else if (e.stY[far] > yZ + reach + 0.02f && LowerFarNode(map, farNode, e, yZ + reach))
                    moves++;
            }
            float g = Mathf.Max(MaxGrade(e), Mathf.Abs(e.stY[far] - yZ) / span * 1.05f);
            for (int i = from + dir; i != far; i += dir)
            {
                float d = Mathf.Abs(e.stS[i] - e.stS[from]);
                e.stY[i] = Mathf.Clamp(e.stY[i], yZ - g * d, yZ + g * d);
            }
            return moves;
        }

        /// <summary>The host a seated station sits on, or -1. A scan: only the
        /// rare refused-or-not lowering asks.</summary>
        static int SeatHostOf(int edge, int station)
        {
            foreach (var (ei, st, h, _) in seated)
                if (ei == edge && st == station) return h;
            return -1;
        }

        /// <summary>Probes only (CityLaunchAudit.ProbeEdges): a seated station's host and arc, or -1.</summary>
        public static int SeatHost(int edge, int station, out float hostS)
        {
            foreach (var (ei, st, h, hs) in seated)
                if (ei == edge && st == station && h >= 0) { hostS = hs; return h; }
            hostS = 0f;
            return -1;
        }

        /// <summary>The steepest a ramp may leave its host at before its far
        /// end is moved instead: one and a half times its class's grade (12%
        /// on a link) — the relax pass's own ceiling.</summary>
        static float ClimbReach(CityMap.Edge e) => MaxGrade(e) * 1.5f;

        /// <summary>
        /// Lower a ramp junction to <paramref name="y"/>, with every arm, IF
        /// nothing but the ground put it where it is: at its own terrain (not
        /// raised for a crossing or an approach), not pinned by a trench, every
        /// arm a ramp (a street would be dragged into a dip), no arm on
        /// structure or seated at that end. Every other arm eases down to it at
        /// its own grade. False when refused.
        /// </summary>
        static bool LowerFarNode(CityMap map, int node, CityMap.Edge from, float y)
        {
            if (map.nodeY[node] > RoadBaseY(map.nodes[node].x, map.nodes[node].y) + 0.5f) return false;
            if (pinnedNodeY != null && !float.IsNaN(pinnedNodeY[node])) return false;
            foreach (var oi in map.nodeEdges[node])
            {
                var o = map.edges[oi];
                if (!o.link || o.a == o.b) return false;
                int st = o.a == node ? 0 : o.stY.Length - 1;
                if (o.stElev[st]) return false;
                // Seated on some other road, that end is not ours to move; seated
                // on the very ramp being lowered, it follows it anyway.
                if (o.SeatedAt(st) && SeatHostOf(oi, st) != from.index) return false;
            }
            map.nodeY[node] = y;
            foreach (var oi in map.nodeEdges[node])
            {
                var o = map.edges[oi];
                bool atA = o.a == node;
                int st = atA ? 0 : o.stY.Length - 1;
                o.stY[st] = y;
                if (o != from) ClimbOut(map, o, st, atA ? 1 : -1, farEnds: false);
            }
            return true;
        }

        /// <summary>A seated station stands on whatever its host stands on: a
        /// ramp inside a bridge deck's pavement is on the deck.</summary>
        static void InheritSeatStructure(CityMap map)
        {
            foreach (var (ei, st, h, hs) in seated)
                if (h >= 0 && map.edges[h].ElevatedAt(hs)) map.edges[ei].stElev[st] = true;
        }

        /// <summary>
        /// A DECK THAT ENDS OVER THE ROAD UNDER IT (REAL HEIGHTS round 5; the
        /// I-277 / I-77 interchange: the John Belk Freeway's tagged decks end
        /// 7-12 m past where a wide loop ramp passes under them at 45 degrees,
        /// so the ramp's pavement ran on under I-277's GROUND approach, whose
        /// retaining faces stood across its lanes: 7 walls in ramp lanes).
        /// The deck carries on past its edge's end, along the through arm
        /// beyond the node, as far as the under road's drawn pavement (its
        /// widest half, the over road's, 2 m) reaches along it at the crossing's
        /// angle - the same rule as <see cref="DeckReach"/> inside the edge,
        /// to the pavement only. Heights untouched (structure is marked after
        /// the solve). PSX_CITY_REACH_PAST=0 is the before.
        /// </summary>
        static void ReachPastEnd(CityMap map, CityMap.Edge over, CityMap.Edge under, float sO, float sU)
        {
            var tO = over.TangentAt(sO); var tU = under.TangentAt(sU);
            float cos = Vector2.Dot(tO, tU);
            float sin = Mathf.Max(0.4f, Mathf.Sqrt(Mathf.Max(0f, 1f - cos * cos)));
            float need = (under.HalfMax + over.HalfMax + 2f) / sin;
            for (int end = 0; end < 2; end++)
            {
                float past = need - (end == 0 ? sO : over.length - sO);
                if (past <= 0.5f) continue;
                var from = over; int node = end == 0 ? over.a : over.b;
                for (int hop = 0; hop < 3 && past > 0.5f; hop++)
                {
                    // the through arm: the straightest continuation, a road like this one
                    var dIn = node == from.b ? from.TangentAt(from.length) : -from.TangentAt(0f);
                    CityMap.Edge nx = null; float best = 0.95f;
                    foreach (int oi in map.nodeEdges[node])
                    {
                        if (oi == from.index) continue;
                        var o = map.edges[oi];
                        if (o.a == o.b || o.link != over.link || o.tunnel || o.stS == null) continue;
                        var dOut = o.a == node ? o.TangentAt(0f) : -o.TangentAt(o.length);
                        float d = Vector2.Dot(dIn, dOut);
                        if (d > best) { best = d; nx = o; }
                    }
                    if (nx == null || nx == under) break;
                    bool atA = nx.a == node;
                    for (int i = 0; i < nx.stS.Length; i++)
                    {
                        float dist = atA ? nx.stS[i] : nx.length - nx.stS[i];
                        if (dist <= past && !nx.stElev[i]) { nx.stElev[i] = true; ReachPastStations++; }
                    }
                    ReachPastEdges++;
                    past -= nx.length;
                    from = nx; node = atA ? nx.b : nx.a;
                }
            }
        }
        public static bool ReachPastEndOn = System.Environment.GetEnvironmentVariable("PSX_CITY_REACH_PAST") != "0";
        public static int ReachPastStations, ReachPastEdges;

        /// <summary>How far along the over road, either side of the crossing
        /// point, its deck must run to clear the under road's graded
        /// corridor: the under road's corridor and most of its blend plus
        /// the over road's own corridor, stretched for an oblique crossing.</summary>
        public static float DeckReach(CityMap.Edge over, CityMap.Edge under, float sO, float sU)
        {
            var tO = over.TangentAt(sO);
            var tU = under.TangentAt(sU);
            float cos = Vector2.Dot(tO, tU);
            float sin = Mathf.Max(0.4f, Mathf.Sqrt(Mathf.Max(0f, 1f - cos * cos)));
            float across = under.CorridorHalf + CorridorBlend * 0.85f + over.CorridorHalf;
            return across / sin;
        }

        /// <summary>A tagged bridge holds at least the straight line between
        /// its two ends: a deck does not sag into the valley it was built to
        /// cross. Raises only, like everything else here.</summary>
        static void HoldBridges(CityMap map)
        {
            foreach (var e in map.edges)
            {
                if (!e.bridge || e.stY.Length < 3) continue;
                float y0 = e.stY[0], y1 = e.stY[e.stY.Length - 1];
                for (int i = 1; i < e.stY.Length - 1; i++)
                {
                    if (e.SeatedAt(i)) continue;
                    float hold = Mathf.Lerp(y0, y1, e.stS[i] / e.length);
                    if (e.stY[i] < hold) e.stY[i] = hold;
                }
            }
        }

        /// <summary>Every grade separation lifts its OVER edge clear of the
        /// under road's CURRENT height. Lowest stack first, so an edge that is
        /// over one road and under a third reads the raised height when the
        /// higher deck solves. Idempotent and monotonic: safe to run again.</summary>
        static bool[] crossingOn;
        static float[] crossingTarget;

        static void RaiseAllCrossings(CityMap map, bool fresh = false)
        {
            crossingOn ??= PruneMutualCrossings(map);
            EnforcedCrossings = crossingOn;
            if (crossingTarget == null || crossingTarget.Length != map.crossings.Length)
            {
                crossingTarget = new float[map.crossings.Length];
                for (int i = 0; i < crossingTarget.Length; i++) crossingTarget[i] = float.NaN;
            }
            // A SEATED station is its host's (RaiseHump skips it), so a ramp
            // seated beside its mainline takes the mainline's height where it
            // crosses something. On a skewed pair crossing the same road the
            // mainline's hump peaks at its own crossing, metres along from the
            // ramp's: the I-77 connector over I-85 cleared it by 4.35 m (the
            // WP-10 review's audit, once PARA had moved it 4 m clear of I-77).
            // Where a seated branch would clear what it crosses by less than
            // the audit's margin, the stations its hump needs higher than the
            // host are FREED and take the hump: the branch rises off its host
            // there (a separate deck), and nowhere else changes. (Raising the
            // host instead stood I-77 0.8 m above its own other carriageway.)
            Dictionary<int, List<int>> seatsOf = null;
            if (seated.Count > 0)
            {
                seatsOf = new Dictionary<int, List<int>>();
                for (int k = 0; k < seated.Count; k++)
                {
                    if (seated[k].host < 0) continue;
                    if (!seatsOf.TryGetValue(seated[k].edge, out var l)) seatsOf[seated[k].edge] = l = new List<int>();
                    l.Add(k);
                }
            }
            var order = new List<int>();
            for (int i = 0; i < map.crossings.Length; i++) if (crossingOn[i]) order.Add(i);
            order.Sort((p, q) => map.edges[map.crossings[p].over].layer
                .CompareTo(map.edges[map.crossings[q].over].layer));
            foreach (var ci in order)
            {
                var c = map.crossings[ci];
                var over = map.edges[c.over];
                var under = map.edges[c.under];
                ProjectOn(over, c.at, out float sOver);
                // The target LATCHES on first computation. A ramp that both
                // MEETS a street at a node and passes under it further along
                // otherwise feeds back: crossing raises street, node lifts
                // ramp tip, next pass reads the lifted ramp and raises the
                // street again — one such cluster once ratcheted 24 m into
                // the sky. Stacks still solve: within the first pass, lower
                // decks are raised before higher ones read them.
                if (fresh || float.IsNaN(crossingTarget[ci]))
                {
                    ProjectOn(under, c.at, out float sUnder);
                    float t = under.YAt(sUnder) + ClearanceM + DeckThick;
                    crossingTarget[ci] = fresh && !float.IsNaN(crossingTarget[ci])
                        ? Mathf.Max(crossingTarget[ci], t) : t;
                }
                RaiseHump(over, sOver, crossingTarget[ci]);
                // (in the FRESH passes only: by then every host has taken its
                // own humps, so a branch is freed only where it really falls short)
                if (fresh && seatsOf != null && seatsOf.TryGetValue(c.over, out var seats))
                {
                    ProjectOn(under, c.at, out float sU);
                    if (over.YAt(sOver) - DeckThick - under.YAt(sU) < ClearanceM - SeatFreeMarginM)
                    {
                        int freed = 0;
                        foreach (var k in seats)
                        {
                            var (ei, st, h, hs) = seated[k];
                            if (h < 0) continue;
                            float want = crossingTarget[ci] - ApproachDrop(Mathf.Abs(over.stS[st] - sOver), CrestR(over));
                            if (map.edges[h].YAt(hs) >= want) continue;
                            seated[k] = (ei, st, -1, hs);
                            over.stSeat[st] = false;
                            freed++;
                        }
                        if (freed > 0) { SeatStationsFreed += freed; RaiseHump(over, sOver, crossingTarget[ci]); }
                    }
                }
            }
        }

        /// <summary>A seated branch clearing what it crosses by less than
        /// ClearanceM minus this is freed there (see RaiseAllCrossings): just
        /// inside the audit's 0.6 m margin, so only a branch that would fail
        /// it moves. (At 0.3 m it freed branches clearing 4.4-4.7 m, which
        /// passed, and opened two deck gaps on the Uptown Loop's tiles.)</summary>
        const float SeatFreeMarginM = 0.55f;
        /// <summary>Seated stations freed to take a crossing's hump, last solve.</summary>
        public static int SeatStationsFreed { get; private set; }

        /// <summary>
        /// Two crossings of the SAME two edges in OPPOSITE directions, close
        /// enough that their approach humps overlap, cannot both hold at these
        /// grades — each iteration raised one past the other and the pair
        /// ratcheted 20 m into the sky (braided interchange ramps are where
        /// this lives). Keep the one whose over-edge carries the higher stack
        /// (layer, then class, then length).
        /// </summary>
        static bool[] PruneMutualCrossings(CityMap map)
        {
            var on = new bool[map.crossings.Length];
            for (int i = 0; i < on.Length; i++) on[i] = true;
            var byPair = new Dictionary<long, List<int>>();
            for (int i = 0; i < map.crossings.Length; i++)
            {
                var c = map.crossings[i];
                long a = Mathf.Min(c.over, c.under), b = Mathf.Max(c.over, c.under);
                long key = (a << 20) | b;
                if (!byPair.TryGetValue(key, out var list)) byPair[key] = list = new List<int>(2);
                list.Add(i);
            }
            int pruned = 0;
            foreach (var list in byPair.Values)
            {
                if (list.Count < 2) continue;
                for (int m = 0; m < list.Count; m++)
                    for (int n = m + 1; n < list.Count; n++)
                    {
                        var cm = map.crossings[list[m]];
                        var cn = map.crossings[list[n]];
                        if (cm.over == cn.over) continue;             // same direction: a real double-cross
                        if (!on[list[m]] || !on[list[n]]) continue;
                        if (Vector2.Distance(cm.at, cn.at) > 500f) continue;
                        var em = map.edges[cm.over];
                        var en = map.edges[cn.over];
                        bool mWins = em.layer != en.layer ? em.layer > en.layer
                                   : em.cls != en.cls ? em.cls > en.cls
                                   : em.length >= en.length;
                        on[mWins ? list[n] : list[m]] = false;
                        pruned++;
                    }
            }
            if (pruned > 0) Debug.Log($"[City] pruned {pruned} mutually-conflicting grade separations");
            return on;
        }

        /// <summary>Water spans hold a straight line between their approach
        /// heights and are always structure.</summary>
        static void HoldWaterSpans(CityMap map)
        {
            for (int k = 0; k < map.wspans.Length; k++)
            {
                var ws = map.wspans[k];
                var e = map.edges[ws.edge];
                float s0 = Mathf.Clamp(ws.s0, 0f, e.length);
                float s1 = Mathf.Clamp(ws.s1, 0f, e.length);
                if (s1 - s0 < 2f) continue;
                // THE DECK CLEARS ITS WATER (WP-04b): lifted, never lowered,
                // with its approaches at the crossings' grade
                float wy = SpanWaterY(k);
                if (!float.IsNaN(wy))
                {
                    float want = wy + WaterDeckClearM + DeckThick;
                    float low = float.MaxValue;
                    for (int i = 0; i < e.stS.Length; i++)
                        if (e.stS[i] >= s0 && e.stS[i] <= s1 && !e.SeatedAt(i)) low = Mathf.Min(low, e.stY[i]);
                    if (low < want)
                    {
                        RaiseSpan(e, s0, s1, want);
                        if (!spanLifted[k]) { spanLifted[k] = true; SpansLiftedForWater++; }
                        SpanWaterLiftMax = Mathf.Max(SpanWaterLiftMax, want - low);
                    }
                }
                float y0 = e.YAt(s0), y1 = e.YAt(s1);
                bool any = false;
                for (int i = 0; i < e.stS.Length; i++)
                {
                    if (e.stS[i] < s0 || e.stS[i] > s1 || e.SeatedAt(i)) continue;
                    float t = (e.stS[i] - s0) / (s1 - s0);
                    float hold = Mathf.Lerp(y0, y1, t);
                    if (e.stY[i] < hold) e.stY[i] = hold;
                    e.stElev[i] = true;
                    any = true;
                }
                // A span narrower than the station step can fall between two
                // stations (the surveyed creeks are narrower than RG2's
                // traced ones): the two stations round its middle carry it.
                if (!any)
                {
                    float mid = (s0 + s1) * 0.5f;
                    int lo = 0;
                    while (lo + 2 < e.stS.Length && e.stS[lo + 1] <= mid) lo++;
                    for (int i = lo; i <= lo + 1 && i < e.stS.Length; i++)
                        if (!e.SeatedAt(i)) e.stElev[i] = true;
                }
            }
        }

        /// <summary>Road crossings over a creek pipe the last solve raised to
        /// the pipe's cover, and the most any rose (plan B2, owner Q8).</summary>
        /// <summary>Two carriageways of one road over one creek pipe, their
        /// crossings within <see cref="CulvertTwinM"/>, stand within
        /// <see cref="CulvertTwinDyM"/> of each other there (the lower is
        /// raised: HoldCulverts).</summary>
        public const float CulvertTwinM = 60f, CulvertTwinDyM = 1f;
        /// <summary>Roads within this of a creek pipe's crossing (a divided
        /// road's other carriageway) are embankments there too.</summary>
        public const float CulvertBesideM = 30f;
        public static int CulvertCrossingsHeld { get; private set; }
        public static float CulvertHoldMaxM { get; private set; }
        static readonly HashSet<int> culvertHeld = new HashSet<int>();

        /// <summary>
        /// A ROAD OVER A CREEK OSM PIPES UNDER IT (plan B2, owner Q8;
        /// <see cref="CityMap.creekCulverts"/>) keeps the pipe's cover: at
        /// least <see cref="CityCulverts.MinFillM"/> over the creek's carved
        /// floor across the creek's flat floor (the crossing's halfAlong),
        /// falling away like a crossing's hump. Raises only, and the stations
        /// stay on the GROUND: an embankment over a pipe, not a deck. It
        /// replaces the water span's hold (the deck's soffit a metre over the
        /// water, 0.75 m higher than this).
        /// </summary>
        static void HoldCulverts(CityMap map)
        {
            if (map.creekCulverts == null || !HasDem) return;
            for (int ci = 0; ci < map.creekCulverts.Length; ci++)
            {
                var x = map.creekCulverts[ci];
                if (x.edge < 0 || x.edge >= map.edges.Length) continue;
                var e = map.edges[x.edge];
                float want = CulvertFloorY(x) + CityCulverts.MinFillM;
                // ONE FILL: the other carriageway of the same road over the
                // same pipe stands within a metre of this one (the land between
                // is graded to the lower; three metres apart, Highland Creek
                // Parkway's higher carriageway stood on nothing - the B2 run).
                // Only below secondary: a secondary or bigger road's two
                // carriageways already read one ground line (PairedRoadBaseY);
                // five pairs city-wide, West 5th Street's over Irwin Creek one
                var at = e.PointAt(x.s);
                for (int cj = 0; cj < map.creekCulverts.Length && e.cls < 2; cj++)
                {
                    var o = map.creekCulverts[cj];
                    if (cj == ci || o.water != x.water || o.edge == x.edge || o.edge < 0 || o.edge >= map.edges.Length) continue;
                    var oe = map.edges[o.edge];
                    if (string.IsNullOrEmpty(e.name) || oe.name != e.name) continue;
                    if ((oe.PointAt(o.s) - at).sqrMagnitude > CulvertTwinM * CulvertTwinM) continue;
                    want = Mathf.Max(want, oe.YAt(o.s) - CulvertTwinDyM);
                }
                float s0 = Mathf.Clamp(x.s - x.halfAlong, 0f, e.length), s1 = Mathf.Clamp(x.s + x.halfAlong, 0f, e.length);
                float low = Mathf.Min(e.YAt(s0), e.YAt(s1), e.YAt(x.s));
                for (int i = 0; i < e.stS.Length; i++)
                    if (e.stS[i] >= s0 && e.stS[i] <= s1 && !e.SeatedAt(i)) low = Mathf.Min(low, e.stY[i]);
                if (low >= want - 1e-3f) continue;
                RaiseSpan(e, s0, s1, want);
                CulvertHoldMaxM = Mathf.Max(CulvertHoldMaxM, want - low);
                if (culvertHeld.Add(ci)) CulvertCrossingsHeld++;
            }
        }

        /// <summary>A creek pipe's invert under a road crossing: the creek's
        /// carved floor there (its bed less the water's and the carve's
        /// depth, as <see cref="Ground"/> carves an open creek).</summary>
        public static float CulvertFloorY(CityMap.CulvertCrossing x) => x.bedASL - DatumASL - WaterBelowBed - CarveBelowWater;

        /// <summary>A flat-topped hump: at least <paramref name="targetY"/>
        /// from s0 to s1, falling away at the approach grade either side
        /// (seated stations are their hosts').</summary>
        static void RaiseSpan(CityMap.Edge e, float s0, float s1, float targetY)
        {
            float r = CrestR(e);
            for (int i = 0; i < e.stS.Length; i++)
            {
                if (e.SeatedAt(i)) continue;
                float off = Mathf.Max(0f, Mathf.Max(s0 - e.stS[i], e.stS[i] - s1));
                float want = targetY - ApproachDrop(off, r);
                if (e.stY[i] < want) e.stY[i] = want;
            }
        }

        /// <summary>
        /// Junctions meet exactly: a node takes the HIGHEST incident end (a
        /// raised mainline lifts its ramps' tips, never the reverse) and every
        /// edge re-blends. A stub too short to ramp levels its two nodes — but
        /// ONLY over small disagreements: a big disagreement across a stub
        /// stays a steep little ramp, which is what the geometry honestly is.
        /// Returns how far any node moved, for convergence.
        /// </summary>
        const float RigidStubM = 25f;
        const float RigidStubMaxDelta = 2.5f;

        static float ReconcileNodes(CityMap map)
        {
            float moved = 0f;
            for (int n = 0; n < map.nodes.Length; n++)
            {
                float best = float.MinValue;
                foreach (var ei in map.nodeEdges[n])
                {
                    var e = map.edges[ei];
                    float endY = e.a == n ? e.stY[0] : e.stY[e.stY.Length - 1];
                    if (endY > best) best = endY;
                }
                if (best > float.MinValue)
                {
                    moved = Mathf.Max(moved, Mathf.Abs(best - map.nodeY[n]));
                    map.nodeY[n] = best;
                }
            }
            foreach (var e in map.edges)
            {
                if (e.a == e.b) continue;
                // A stub or a fragment with one end in a cut is a ramp out
                // of the cut, however short; levelling it would lift the cut.
                if (pinnedNodeY != null && (!float.IsNaN(pinnedNodeY[e.a]) || !float.IsNaN(pinnedNodeY[e.b]))) continue;
                // ...and one seated on a host has the host's heights, whatever
                // they disagree by; levelling it lifts a node off the host.
                if (e.stSeat != null) continue;
                bool atMeasured = Measured(e) && measuredNodeY != null
                    && Mathf.Abs(map.nodeY[e.a] - e.mY[0]) < 0.3f && Mathf.Abs(map.nodeY[e.b] - e.mY[e.mY.Length - 1]) < 0.3f;
                if (e.length < RigidStubM && !atMeasured)
                {
                    float d = Mathf.Abs(map.nodeY[e.a] - map.nodeY[e.b]);
                    if (d > 0.01f && d < RigidStubMaxDelta)
                    {
                        float m = Mathf.Max(map.nodeY[e.a], map.nodeY[e.b]);
                        map.nodeY[e.a] = m;
                        map.nodeY[e.b] = m;
                        moved = Mathf.Max(moved, d);
                    }
                }
                else if (e.length < 90f && e.length >= RigidStubM && !atMeasured)
                {
                    // A short viaduct fragment whose nodes disagree by more
                    // than it can climb gets its LOW node raised to what the
                    // climb can reach. Raising only, so clearances hold; the
                    // lift cascades outward through later rounds.
                    float feasible = e.length * MaxGrade(e) * 1.6f;
                    float hi = Mathf.Max(map.nodeY[e.a], map.nodeY[e.b]);
                    float lo = Mathf.Min(map.nodeY[e.a], map.nodeY[e.b]);
                    if (hi - lo > feasible)
                    {
                        float lift = hi - feasible - lo;
                        if (map.nodeY[e.a] < map.nodeY[e.b]) map.nodeY[e.a] += lift;
                        else map.nodeY[e.b] += lift;
                        moved = Mathf.Max(moved, lift);
                    }
                }
            }
            foreach (var e in map.edges) BlendEndsToNodes(map, e);
            return moved;
        }

        /// <summary>
        /// Lift the network around a node with an approach cone: every edge
        /// out of the node rises to at least (y - distance x ApproachGrade),
        /// and where the cone still stands above the far node it carries on
        /// through it — the same 4.5% RaiseHump uses within one edge, taken
        /// across junctions. Raises only. A one-metre sliver between a raised
        /// bridge and a low junction is simply passed through.
        /// </summary>
        /// (Each queued node carries the cone's apex and how far along the
        /// graph it already is from it, so the rounded top (ApproachDrop)
        /// runs on through a node instead of starting a new crest there.)
        static readonly List<(int node, float apex, float d0, float y)> coneQueue = new List<(int, float, float, float)>(64);
        static bool RaiseCone(CityMap map, int node, float y)
        {
            coneQueue.Clear();
            coneQueue.Add((node, y, 0f, y));
            int head = 0;
            bool any = false;
            while (head < coneQueue.Count && head < 4000)
            {
                var (n, apex, d0, ny) = coneQueue[head++];
                if (cutCapNode != null && ny > cutCapNode[n]) ny = cutCapNode[n];
                if (map.nodeY[n] < ny) map.nodeY[n] = ny;
                foreach (var ei in map.nodeEdges[n])
                {
                    var e = map.edges[ei];
                    bool fromA = e.a == n;
                    bool moved = false, seatedOn = false;
                    int count = e.stS.Length;
                    float r = CrestR(e);
                    if (Measured(e))
                    {
                        r *= MeasuredTopUpRadius;
                        // (leftover item 1) ADDITIVE over the measured road:
                        // the node's lift above the road's own measured end,
                        // fading as the cone falls, on top of the real grade
                        // (an envelope at 4.5% from the apex would flatten a
                        // real 6% road and lift everything down it)
                        float mEnd = e.MeasuredYAt(fromA ? 0f : e.length);
                        float lift0 = ny - mEnd, drop0 = ApproachDrop(d0, r);
                        if (lift0 <= 0.02f) continue;
                        for (int k = 0; k < count; k++)
                        {
                            int i = fromA ? k : count - 1 - k;
                            if (e.SeatedAt(i)) { seatedOn = true; break; }
                            float dist = fromA ? e.stS[i] : e.length - e.stS[i];
                            float fall = ApproachDrop(d0 + dist, r) - drop0;
                            float lift = lift0 - fall;
                            if (lift <= 0f) break;
                            // ...and never over the cone's own envelope from the
                            // node: a road climbing away from it is not lifted
                            // above the node (twin holds and additive cones fed
                            // each other 1.2 m a round on Tuckaseegee Road)
                            float want = Mathf.Min(e.MeasuredYAt(e.stS[i]) + lift, ny - fall);
                            if (e.stY[i] < want - 0.02f) { e.stY[i] = want; moved = true; }
                        }
                        if (moved) any = true;
                        if (!moved || seatedOn) continue;
                        int farM = fromA ? e.b : e.a;
                        float fallFar = ApproachDrop(d0 + e.length, r) - drop0;
                        float liftFar = lift0 - fallFar;
                        float farWantM = Mathf.Min(e.MeasuredYAt(fromA ? e.length : 0f) + liftFar, ny - fallFar);
                        if (liftFar > 0.02f && farWantM > map.nodeY[farM] + 0.02f)
                            coneQueue.Add((farM, farWantM + ApproachDrop(d0 + e.length, r), d0 + e.length, farWantM));
                        continue;
                    }
                    // Walked AWAY from the node, and stopped by the first
                    // seated station: an embankment does not run through a
                    // ramp that is lying on its mainline, and it must not
                    // come out of the far side and lift the mainline's node.
                    for (int k = 0; k < count; k++)
                    {
                        int i = fromA ? k : count - 1 - k;
                        if (e.SeatedAt(i)) { seatedOn = true; break; }
                        float dist = fromA ? e.stS[i] : e.length - e.stS[i];
                        float want = apex - ApproachDrop(d0 + dist, r);
                        // ...and by a cut: an embankment does not fill the cut
                        // a street bridge was given (exit 3A: the I-277 cut
                        // under N Davidson St filled from N Brevard St's hump)
                        float cap = CutCap(e, e.stS[i]);
                        if (want > cap) { want = cap; seatedOn = true; }
                        if (e.stY[i] < want - 0.02f) { e.stY[i] = want; moved = true; }
                        if (seatedOn) break;
                    }
                    if (moved) any = true;
                    if (!moved || seatedOn) continue;
                    int far = fromA ? e.b : e.a;
                    float farWant = apex - ApproachDrop(d0 + e.length, r);
                    if (farWant > map.nodeY[far] + 0.02f) coneQueue.Add((far, apex, d0 + e.length, farWant));
                }
            }
            return any;
        }

        /// <summary>
        /// Seed a cone from every node that stands ABOVE THE GROUND — every
        /// node a raise or a snap has lifted — and from any node an incident
        /// end falls short of. Not from every node: a road descending a real
        /// 6% hill away from a junction is not an embankment, and a cone from
        /// there would flatten every downhill in the county to 4.5%. Returns
        /// how many cones actually moved something, for the convergence loop.
        /// </summary>
        static int RaiseConesFromNodes(CityMap map)
        {
            int seeded = 0;
            for (int n = 0; n < map.nodes.Length; n++)
            {
                float y = map.nodeY[n];
                // (leftover item 1) a measured node stands where the lidar
                // puts it: a real road leaving a junction on a fill is no
                // embankment to cone (it flattened every real 5-8% ramp down
                // from W 5th St to I-77 and lifted the street 5 m)
                bool seed = NodeLifted(map, n, y);
                if (!seed)
                    foreach (var ei in map.nodeEdges[n])
                    {
                        var e = map.edges[ei];
                        float endY = e.a == n ? e.stY[0] : e.stY[e.stY.Length - 1];
                        if (endY < y - 0.02f) { seed = true; break; }
                    }
                if (!seed) continue;
                if (RaiseCone(map, n, y)) seeded++;
            }
            return seeded;
        }

        /// <summary>After the final raise, patches need node heights that match
        /// the raised arm ends — max of ends, no re-blend, so the clearance
        /// the raise just guaranteed is not disturbed.</summary>
        static void SnapNodesToEnds(CityMap map)
        {
            for (int n = 0; n < map.nodes.Length; n++)
            {
                float best = float.MinValue;
                foreach (var ei in map.nodeEdges[n])
                {
                    var e = map.edges[ei];
                    float endY = e.a == n ? e.stY[0] : e.stY[e.stY.Length - 1];
                    if (endY > best) best = endY;
                }
                if (best > float.MinValue) map.nodeY[n] = best;
            }
        }

        /// <summary>Gaussian along the stations, sigma in stations. The SRTM
        /// grid is 60 m and a road is sampled every 10, so the raw profile
        /// carries the grid's facets; 25 m of smoothing takes them out
        /// without flattening a real hill.</summary>
        static readonly List<float> smoothScratch = new List<float>(256);
        static void Smooth(float[] y, float sigma)
        {
            int n = y.Length;
            if (n < 4) return;
            int r = Mathf.CeilToInt(sigma * 2.5f);
            smoothScratch.Clear();
            for (int i = 0; i < n; i++)
            {
                float sum = 0f, wsum = 0f;
                for (int k = -r; k <= r; k++)
                {
                    int j = Mathf.Clamp(i + k, 0, n - 1);
                    float w = Mathf.Exp(-k * k / (2f * sigma * sigma));
                    sum += y[j] * w; wsum += w;
                }
                smoothScratch.Add(sum / wsum);
            }
            for (int i = 0; i < n; i++) y[i] = smoothScratch[i];
        }

        static void ClampGrade(CityMap.Edge e, float g)
        {
            for (int i = 1; i < e.stY.Length; i++)
            {
                float ds = e.stS[i] - e.stS[i - 1];
                e.stY[i] = Mathf.Clamp(e.stY[i], e.stY[i - 1] - g * ds, e.stY[i - 1] + g * ds);
            }
            for (int i = e.stY.Length - 2; i >= 0; i--)
            {
                float ds = e.stS[i + 1] - e.stS[i];
                e.stY[i] = Mathf.Clamp(e.stY[i], e.stY[i + 1] - g * ds, e.stY[i + 1] + g * ds);
            }
        }

        /// <summary>Returns how far either end moved, for the final
        /// convergence loop.
        ///
        /// C1 (leftover item 1 finish, 2026-10-03; the owner: "a lot of sharp
        /// angles at transitions between grades instead of smooth splines").
        /// Each end's offset to its node faded LINEARLY over half the edge
        /// (at most 90 m): a grade break of offset/L at the node AND another
        /// where the fade stopped. Now it fades on a smoothstep, which adds no
        /// grade at either end of the fade - and an edge up to 180 m long
        /// carries both offsets on ONE smoothstep over its whole length (the
        /// two halves met in a kink; on a 34 m street between an eased node
        /// and a measured one that was a 22% step, Armory Drive). With the
        /// measured heights only (RprfOn): OFF keeps the shipped linear fade.</summary>
        static float BlendEndsToNodes(CityMap map, CityMap.Edge e)
        {
            if (e.length < 2f)   // (L = length/2 under 1 m: the same test as shipped)
            {
                // a stub too short to blend just takes its nodes' line
                float ya = map.nodeY[e.a], yb = map.nodeY[e.b];
                float was = Mathf.Max(Mathf.Abs(ya - e.stY[0]), Mathf.Abs(yb - e.stY[e.stY.Length - 1]));
                for (int i = 0; i < e.stY.Length; i++)
                    e.stY[i] = Mathf.Lerp(ya, yb, e.length > 0f ? e.stS[i] / e.length : 0f);
                return was;
            }
            float dA = map.nodeY[e.a] - e.stY[0];
            float dB = map.nodeY[e.b] - e.stY[e.stY.Length - 1];
            if (!RprfOn || !Touched(e))
            {
                // as shipped (heights OFF): linear over half the edge, at most 90 m
                float Lh = Mathf.Min(e.length * 0.5f, 90f);
                for (int i = 0; i < e.stY.Length; i++)
                {
                    float fromA = e.stS[i], fromB = e.length - e.stS[i];
                    if (fromA < Lh) e.stY[i] += dA * (1f - fromA / Lh);
                    if (fromB < Lh) e.stY[i] += dB * (1f - fromB / Lh);
                }
                return Mathf.Max(Mathf.Abs(dA), Mathf.Abs(dB));
            }
            const float L = 90f;
            for (int i = 0; i < e.stY.Length; i++)
            {
                if (e.length <= 2f * L)
                {
                    float w = Smooth01(e.stS[i] / e.length);
                    e.stY[i] += dA * (1f - w) + dB * w;
                    continue;
                }
                float fromA = e.stS[i], fromB = e.length - e.stS[i];
                if (fromA < L) e.stY[i] += dA * (1f - Smooth01(fromA / L));
                if (fromB < L) e.stY[i] += dB * (1f - Smooth01(fromB / L));
            }
            return Mathf.Max(Mathf.Abs(dA), Mathf.Abs(dB));
        }

        static float Smooth01(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        /// <summary>FREEWAYS ONLY (the owner, 2026-10-03): the measured
        /// profiles are the motorway and trunk mainlines' (export_osm.mjs
        /// writes RPRF for those edges only), and the rules of the finish
        /// attempt (C1 end blends, junction landings, the grade guard) run
        /// only where a road meets a measured node or one eased toward it:
        /// a ramp or street at a freeway junction. Every other road solves as
        /// shipped. Per node: measured, or moved by EaseUnmeasuredNodes.</summary>
        static bool[] heightTouched;
        static Dictionary<int, (float[] s, float[] y)> rampBase;
        static float BaseAt((float[] s, float[] y) b, float at)
        {
            int n = b.s.Length;
            if (at <= b.s[0]) return b.y[0];
            for (int i = 1; i < n; i++) if (at <= b.s[i]) return Mathf.Lerp(b.y[i - 1], b.y[i], (at - b.s[i - 1]) / Mathf.Max(1e-4f, b.s[i] - b.s[i - 1]));
            return b.y[n - 1];
        }
        static bool Touched(CityMap.Edge e) => heightTouched != null && (heightTouched[e.a] || heightTouched[e.b]);
        static bool MeasuredNode(int n) => measuredNodeY != null && !float.IsNaN(measuredNodeY[n]);

        /// <summary>
        /// THE I-277 ROUND (exit 3A, 2026-10-06; OFF: PSX_CITY_I277_ROUND=1, with
        /// PSX_CITY_UNDERPASS=1). With the underpasses on, the cuts are a
        /// ceiling for the cones, but the snaps, the twin holds and the raises
        /// still lift I-277 past it, so a station held in its cut sat beside a
        /// lifted node: 28-61 steps past 8%. Last, before the final twin hold,
        /// the mainline is solved ONCE as one profile over all its carriageways
        /// and their nodes: the largest profile no steeper than
        /// <see cref="I277RoundGrade"/> under what the passes left (and under
        /// each cut's ceiling, so a cut stays a cut), lifted back to what it
        /// must clear - each road it crosses over at ClearanceM + DeckThick,
        /// never above where it stands now. The larger of two grade-limited
        /// profiles is grade-limited, so no station-to-station step is left
        /// steeper than the grade. Held: seated stations, tunnels, water spans,
        /// culverts, a bridge over nothing in the crossing list (a railway),
        /// and every node another road's mainline meets. A ramp or street at a
        /// node that moved follows it over a blend; the seated runs go back on
        /// their host (SeatBranches).
        /// </summary>
        public static readonly bool I277RoundOn = System.Environment.GetEnvironmentVariable("PSX_CITY_I277_ROUND") == "1";
        public const float I277RoundGrade = 0.04f;
        public static int I277RoundMoved { get; private set; }
        public static float I277RoundLoweredM { get; private set; }
        public static float I277RoundRaisedM { get; private set; }
        static bool IsI277(CityMap.Edge e) => e.cls >= 5 && !e.link && e.name != null && e.name.Contains("I-277");

        static void RoundI277(CityMap map)
        {
            I277RoundMoved = 0; I277RoundLoweredM = 0f; I277RoundRaisedM = 0f;
            if (!I277RoundOn) return;
            int NE = map.edges.Length, V = 0;
            var off = new int[NE];
            for (int i = 0; i < NE; i++) off[i] = -1;
            foreach (var e in map.edges)
            {
                if (e.stS == null || e.stS.Length == 0 || e.a == e.b || !IsI277(e)) continue;
                off[e.index] = V; V += e.stS.Length;
            }
            if (V == 0) return;
            var nodeV = new Dictionary<int, int>();
            foreach (var e in map.edges)
                if (off[e.index] >= 0)
                {
                    if (!nodeV.ContainsKey(e.a)) nodeV[e.a] = V + nodeV.Count;
                    if (!nodeV.ContainsKey(e.b)) nodeV[e.b] = V + nodeV.Count;
                }
            int VT = V + nodeV.Count;
            var adj = new List<(int to, float w)>[VT];
            for (int v = 0; v < VT; v++) adj[v] = new List<(int, float)>(3);
            void Link(int a, int b, float w) { w = Mathf.Max(0f, w); adj[a].Add((b, w)); adj[b].Add((a, w)); }
            var cur = new float[VT]; var top = new float[VT]; var need = new float[VT];
            var covered = new bool[VT];
            var why = new byte[VT];   // what held a station (the report): 1 seat/tunnel, 2 a road's node, 3 a clearance, 4 a bridge, 5 water, 6 culvert
            for (int v = 0; v < VT; v++) { top[v] = float.PositiveInfinity; need[v] = float.NegativeInfinity; }
            foreach (var e in map.edges)
            {
                int o = off[e.index];
                if (o < 0) continue;
                int n = e.stS.Length;
                var caps = cutCaps != null && e.index < cutCaps.Length ? cutCaps[e.index] : null;
                for (int i = 0; i < n; i++)
                {
                    float y = e.stY[i];
                    cur[o + i] = y;
                    float t = y;
                    if (caps != null) foreach (var (cs, cy, g) in caps) t = Mathf.Min(t, cy + Mathf.Abs(e.stS[i] - cs) * g);
                    top[o + i] = t;
                    if (e.SeatedAt(i) || e.tunnel) { need[o + i] = y; why[o + i] = 1; }
                    if (i > 0) Link(o + i - 1, o + i, e.stS[i] - e.stS[i - 1]);
                }
                Link(nodeV[e.a], o, e.stS[0]);
                Link(o + n - 1, nodeV[e.b], e.length - e.stS[n - 1]);
            }
            foreach (var kv in nodeV)
            {
                float y = map.nodeY[kv.Key];
                cur[kv.Value] = y; top[kv.Value] = y;
                foreach (int ei in map.nodeEdges[kv.Key])
                {
                    var x = map.edges[ei];
                    if (off[ei] < 0 && !x.link) { need[kv.Value] = y; why[kv.Value] = 2; break; }
                }
            }
            // what it must clear: each road it crosses over (never above where it is now)
            foreach (var c in map.crossings)
            {
                int o = off[c.over];
                if (o < 0) continue;
                var over = map.edges[c.over]; var under = map.edges[c.under];
                ProjectOn(over, c.at, out float sO);
                ProjectOn(under, c.at, out float sU);
                float cos = Mathf.Abs(Vector2.Dot(over.TangentAt(sO), under.TangentAt(sU)));
                float sin = Mathf.Max(0.4f, Mathf.Sqrt(Mathf.Max(0f, 1f - cos * cos)));
                float win = (under.width * 0.5f + 3f) / sin + StationStep;
                float req = under.YAt(sU) + ClearanceM + DeckThick;
                for (int i = 0; i < over.stS.Length; i++)
                    if (Mathf.Abs(over.stS[i] - sO) <= win)
                    {
                        need[o + i] = Mathf.Max(need[o + i], Mathf.Min(req, cur[o + i]));
                        covered[o + i] = true; why[o + i] = 3;
                    }
            }
            foreach (var e in map.edges)
            {
                int o = off[e.index];
                if (o < 0 || !e.bridge) continue;
                // (correction: held at its height, a lifted bridge's hold filled
                // the trench beside it 8.3 m; it may settle up to 2 m)
                for (int i = 0; i < e.stS.Length; i++) if (!covered[o + i]) { need[o + i] = cur[o + i] - 2f; why[o + i] = 4; }
            }
            foreach (var ws in map.wspans)
            {
                int o = ws.edge >= 0 && ws.edge < NE ? off[ws.edge] : -1;
                if (o < 0) continue;
                var e = map.edges[ws.edge];
                for (int i = 0; i < e.stS.Length; i++)
                    if (e.stS[i] >= ws.s0 - StationStep && e.stS[i] <= ws.s1 + StationStep) { need[o + i] = cur[o + i]; why[o + i] = 5; }
            }
            if (map.creekCulverts != null)
                foreach (var cv in map.creekCulverts)
                {
                    int o = cv.edge >= 0 && cv.edge < NE ? off[cv.edge] : -1;
                    if (o < 0) continue;
                    var e = map.edges[cv.edge];
                    for (int i = 0; i < e.stS.Length; i++) if (Mathf.Abs(e.stS[i] - cv.s) <= 20f) { need[o + i] = cur[o + i]; why[o + i] = 6; }
                }
            // the two spreads: down from every station's top at the grade (the
            // largest grade-limited profile under the tops), and down from
            // every must-clear at the grade (the smallest one over them)
            // what it must stay under: each road crossing over it, ClearanceM +
            // DeckThick above it (the first run raised I-277 into the Caldwell,
            // Davidson, 7th and Hamilton bridges: 18 under-height, -2.48 m)
            var ceil = new float[VT];
            for (int v = 0; v < VT; v++) ceil[v] = float.PositiveInfinity;
            foreach (var c in map.crossings)
            {
                int o = off[c.under];
                if (o < 0) continue;
                var over = map.edges[c.over]; var under = map.edges[c.under];
                ProjectOn(over, c.at, out float sO);
                ProjectOn(under, c.at, out float sU);
                float cos = Mathf.Abs(Vector2.Dot(over.TangentAt(sO), under.TangentAt(sU)));
                float sin = Mathf.Max(0.4f, Mathf.Sqrt(Mathf.Max(0f, 1f - cos * cos)));
                float win = (over.width * 0.5f + 3f) / sin + StationStep;
                float lim = over.YAt(sO) - ClearanceM - DeckThick;
                for (int i = 0; i < under.stS.Length; i++)
                    if (Mathf.Abs(under.stS[i] - sU) <= win) ceil[o + i] = Mathf.Min(ceil[o + i], lim);
            }
            var src = new int[VT];
            float[] Spread(float[] init, bool fromBelow)
            {
                var d = (float[])init.Clone();
                if (fromBelow) for (int v = 0; v < VT; v++) src[v] = v;
                var pq = new SortedSet<(float k, int v)>();
                for (int v = 0; v < VT; v++) if (!float.IsInfinity(d[v])) pq.Add((fromBelow ? -d[v] : d[v], v));
                while (pq.Count > 0)
                {
                    var m = pq.Min; pq.Remove(m);
                    float dv = d[m.v];
                    foreach (var (to, w) in adj[m.v])
                    {
                        float cand = fromBelow ? dv - I277RoundGrade * w : dv + I277RoundGrade * w;
                        bool better = fromBelow ? cand > d[to] + 1e-4f : cand < d[to] - 1e-4f;
                        if (!better) continue;
                        if (!float.IsInfinity(d[to])) pq.Remove((fromBelow ? -d[to] : d[to], to));
                        d[to] = cand;
                        if (fromBelow) src[to] = src[m.v];
                        pq.Add((fromBelow ? -cand : cand, to));
                    }
                }
                return d;
            }
            var below = Spread(top, false);
            var above = Spread(need, true);
            var F = new float[VT];
            var under1 = Spread(ceil, false);
            // the min of grade-limited profiles is grade-limited too: no step
            for (int v = 0; v < VT; v++) F[v] = Mathf.Min(Mathf.Max(below[v], above[v]), under1[v]);
            var worst = new List<(float dy, string at)>();
            foreach (var e in map.edges)
            {
                int o = off[e.index];
                if (o < 0) continue;
                for (int i = 0; i < e.stS.Length; i++)
                {
                    float dy = F[o + i] - e.stY[i];
                    if (dy > 1f) { var q = e.PointAt(e.stS[i]); worst.Add((dy, $"e{e.index} s{e.stS[i]:0} ({q.x:0},{q.y:0}) +{dy:0.0} held by {why[src[o + i]]} at v{src[o + i]}")); }
                    if (Mathf.Abs(dy) < 0.01f) continue;
                    I277RoundMoved++;
                    if (dy < 0f) I277RoundLoweredM = Mathf.Max(I277RoundLoweredM, -dy); else I277RoundRaisedM = Mathf.Max(I277RoundRaisedM, dy);
                    e.stY[i] = F[o + i];
                }
            }
            foreach (var kv in nodeV)
            {
                int n = kv.Key;
                float dy = F[kv.Value] - map.nodeY[n];
                if (Mathf.Abs(dy) < 0.01f) continue;
                map.nodeY[n] = F[kv.Value];
                // a ramp or street at the node follows it over a blend
                foreach (int ei in map.nodeEdges[n])
                {
                    var x = map.edges[ei];
                    if (off[ei] >= 0 || x.stS == null || x.length < 0.5f) continue;
                    bool atA = x.a == n;
                    float B = Mathf.Min(x.length, Mathf.Max(40f, Mathf.Abs(dy) / I277RoundGrade));
                    for (int i = 0; i < x.stS.Length; i++)
                    {
                        if (x.SeatedAt(i)) continue;
                        float from = atA ? x.stS[i] : x.length - x.stS[i];
                        float f = 1f - from / B;
                        if (f <= 0f) continue;
                        x.stY[i] += dy * f * f * (3f - 2f * f);
                    }
                }
            }
            SeatBranches(map);
            worst.Sort((a, b) => b.dy.CompareTo(a.dy));
            var top5 = new System.Text.StringBuilder();
            for (int k = 0; k < worst.Count && k < 6; k++) top5.Append(" | ").Append(worst[k].at);
            Debug.Log($"[I277Round] {VT} stations+nodes, {I277RoundMoved} moved, lowered up to {I277RoundLoweredM:0.0} m, raised up to {I277RoundRaisedM:0.0} m; raised > 1 m: {worst.Count}{top5}");
        }

        /// <summary>Edges the last solve's grade guard eased (report).</summary>
        public static int GradeGuarded { get; private set; }
        const float GuardGrade = 0.155f;
        /// <summary>
        /// THE GRADE GUARD (leftover item 1 finish, 2026-10-03). The audit
        /// fails a station-to-station grade past 16% on any edge of 30 m or
        /// more. The passes above can leave one where they meet - a node
        /// lowered by the curves beside a station a cone lifted, a measured
        /// junction's offset eased onto a short street (Armory Drive 22%,
        /// Bethel Road 18%). Last, on every such edge whose own ends allow
        /// it, the interior is eased to GuardGrade, ends and seats held. Not
        /// on a bridge, nor on an edge with a crossing, a water span or a
        /// culvert on it: their heights are clearances.
        /// </summary>
        static void GradeGuard(CityMap map)
        {
            GradeGuarded = 0;
            if (!RprfOn) return;   // heights OFF: as shipped
            var held = new HashSet<int>();
            foreach (var c in map.crossings) { held.Add(c.over); held.Add(c.under); }
            foreach (var ws in map.wspans) held.Add(ws.edge);
            if (map.creekCulverts != null) foreach (var x in map.creekCulverts) held.Add(x.edge);
            foreach (var e in map.edges)
            {
                if (e.bridge || e.a == e.b || e.length < 30f || held.Contains(e.index) || !Touched(e)) continue;
                int n = e.stY.Length;
                bool steep = false;
                for (int i = 1; i < n && !steep; i++)
                {
                    float ds = e.stS[i] - e.stS[i - 1];
                    if (ds >= 0.5f && Mathf.Abs(e.stY[i] - e.stY[i - 1]) / ds > GuardGrade) steep = true;
                }
                if (!steep || Mathf.Abs(e.stY[n - 1] - e.stY[0]) / e.length > GuardGrade * 0.9f) continue;
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int i = 1; i < n - 1; i++)
                    {
                        if (e.SeatedAt(i)) continue;
                        float ds = e.stS[i] - e.stS[i - 1];
                        e.stY[i] = Mathf.Clamp(e.stY[i], e.stY[i - 1] - GuardGrade * ds, e.stY[i - 1] + GuardGrade * ds);
                    }
                    for (int i = n - 2; i >= 1; i--)
                    {
                        if (e.SeatedAt(i)) continue;
                        float ds = e.stS[i + 1] - e.stS[i];
                        e.stY[i] = Mathf.Clamp(e.stY[i], e.stY[i + 1] - GuardGrade * ds, e.stY[i + 1] + GuardGrade * ds);
                    }
                }
                GradeGuarded++;
            }
        }

        // ------------------------------------------------------------------
        //  Vertical curves (2026-09-30)
        // ------------------------------------------------------------------
        /// <summary>The speed a road is judged at for its crests (km/h):
        /// what a driver in a hurry carries there, not the posted limit. The
        /// launch audit (Editor/CityLaunchAudit) judges by the same table.</summary>
        public static float JudgedKmh(CityMap.Edge e) =>
            e.link ? (e.cls >= 5 ? 90f : e.cls >= 3 ? 80f : 70f)
                   : e.cls >= 5 ? 150f : e.cls == 4 ? 130f : e.cls == 3 ? 110f : e.cls == 2 ? 100f : e.cls == 1 ? 90f : 70f;
        /// <summary>A race route's roads are judged at least this fast.</summary>
        public const float RouteKmh = 140f;
        /// <summary>The vertical-velocity kick (m/s) one station's grade break
        /// may give a car at the road's judged speed: dg &lt;= kick / v. A break
        /// of dg separates a free-flying car from the road by (v dg)^2 / 2G, so
        /// 1 m/s is 5 cm - the springs' static compression, the wheels just
        /// keep their load.</summary>
        public const float VcurveKickMs = 1.0f;

        /// <summary>The vertical DESIGN speed (mph) of a road (owner_decisions,
        /// 2026-10-02): motorway 65, trunk and primary 50, secondary and
        /// tertiary 40, local 30, ramps 40, loop ramps 30. The PROFILE audit
        /// judges by the same table (Editor/CityAudit.Profile.cs).</summary>
        public static float VerticalMph(CityMap.Edge e)
        {
            if (e.link) return IsLoopRamp(e) ? 30f : 40f;
            return e.cls >= 5 ? 65f : e.cls >= 3 ? 50f : e.cls >= 1 ? 40f : 30f;
        }

        /// <summary>A loop ramp: a link turning 120 degrees or more at a mean
        /// radius under 120 m (a cloverleaf's loop; a diamond's ramp turns
        /// less, or wider).</summary>
        public static bool IsLoopRamp(CityMap.Edge e)
        {
            if (!e.link || e.pts == null || e.pts.Length < 3) return false;
            float turn = 0f;
            for (int i = 1; i + 1 < e.pts.Length; i++)
            {
                Vector2 d0 = e.pts[i] - e.pts[i - 1], d1 = e.pts[i + 1] - e.pts[i];
                if (d0.sqrMagnitude < 1e-6f || d1.sqrMagnitude < 1e-6f) continue;
                turn += Mathf.Abs(Vector2.SignedAngle(d0, d1));
            }
            return turn >= 120f && e.length / (turn * Mathf.Deg2Rad) < 120f;
        }

        /// <summary>AASHTO's comfort sag radius (m) at <paramref name="mph"/>:
        /// K = V^2 / 46.5 ft per %, R = 100 K ft. 2,769 m at 65 mph, 1,639 at
        /// 50, 1,049 at 40, 590 at 30, 410 at 25.</summary>
        public static float SagComfortR(float mph) => mph * mph / 46.5f * 100f * 0.3048f;

        /// <summary>AASHTO's crest K (ft per % of grade change) for stopping
        /// sight distance (Green Book table 3-34), and the sag K for headlight
        /// sight distance (table 3-36), by design speed (mph), interpolated.
        /// R = 100 K ft.</summary>
        static readonly float[] KMph = { 15f, 20f, 25f, 30f, 35f, 40f, 45f, 50f, 55f, 60f, 65f, 70f };
        static readonly float[] KCrest = { 3f, 7f, 12f, 19f, 29f, 44f, 61f, 84f, 114f, 151f, 193f, 247f };
        static readonly float[] KSagHeadlight = { 10f, 17f, 26f, 37f, 49f, 64f, 79f, 96f, 115f, 136f, 157f, 181f };
        static float KAt(float[] k, float mph)
        {
            if (mph <= KMph[0]) return k[0];
            for (int i = 1; i < KMph.Length; i++)
                if (mph <= KMph[i]) return Mathf.Lerp(k[i - 1], k[i], (mph - KMph[i - 1]) / (KMph[i] - KMph[i - 1]));
            return k[k.Length - 1];
        }
        /// <summary>AASHTO crest radius (m) for stopping sight at <paramref name="mph"/>.</summary>
        public static float CrestStopR(float mph) => KAt(KCrest, mph) * 30.48f;
        /// <summary>AASHTO sag radius (m) for headlight sight at <paramref name="mph"/>.</summary>
        public static float SagHeadlightR(float mph) => KAt(KSagHeadlight, mph) * 30.48f;

        /// <summary>PSX_CITY_VSAG=1: the sag side of the limiter (plan L3/B4).
        /// OFF: L3's two audits (2026-10-03) both broke the profiles. A sag
        /// lowered its free neighbours, a crest beside a pin raised them, and
        /// the pair pumped: a deck that may only rise (or the node beside it)
        /// ended 3-5 m off its approach - I-485 over I-77 52%, I-277 and
        /// Brookshire Freeway bridges 20-41%, unions split 4-9 m, 55-174 lane
        /// steps. Sag rounding needs a raise-only rule tried offline first.</summary>
        public static bool SagLimitOn = System.Environment.GetEnvironmentVariable("PSX_CITY_VSAG") == "1";
        /// <summary>The last 30 m before a STOP or a signal is judged at 25 mph
        /// (plan B4): a car stopping there takes a tighter sag.</summary>
        const float CtlApproachM = 30f, CtlMph = 25f;

        /// <summary>PSX_CITY_VCURVES=0 switches the pass off (a measuring
        /// override: the launch audit's BEFORE; nothing sets it in a build).</summary>
        public static bool VerticalCurvesOn = System.Environment.GetEnvironmentVariable("PSX_CITY_VCURVES") != "0";
        /// <summary>What the last solve's vertical curves did, for the audits.</summary>
        public static string VcurveReport { get; private set; } = "";
        static string debugUnsettled = "";
        /// <summary>The most the pass may raise or lower any station: a crest
        /// held between pins is left as it is (and counted), not chased.</summary>
        /// <summary>Plan B4 asked for 3.0 / 3.0. Tried in L3's first audit
        /// (2026-10-03): decks that may only rise, rounded on both sides,
        /// ratcheted up to the cap every round - I-485 and a Brookshire
        /// Freeway ramp 3-9 m up beside their seats, grades to 41%, unions split
        /// 8.8 m apart. Kept at 1.5 / 0.8.</summary>
        public const float VcurveMaxRaiseM = 1.5f, VcurveMaxLowerM = 0.8f;
        /// <summary>(leftover item 1) A measured road's station rises at most
        /// this in one curves round: its top-ups are already rounded
        /// (MeasuredTopUpRadius), so a bigger lift is a ratchet, not a curve.</summary>
        public const float VcurveMeasuredRaiseM = 0.15f;
        /// <summary>How far a soft-seated street branch may stand off its
        /// host's height (see VerticalCurves).</summary>
        public const float SoftSeatTol = 0.03f;
        /// <summary>PSX_CITY_VPLANES=0: junctions keep their arms' own grades
        /// (a measuring override).</summary>
        static readonly bool FanPlanesOn = System.Environment.GetEnvironmentVariable("PSX_CITY_VPLANES") != "0";
        /// <summary>PSX_CITY_PLANEPOS=0: a junction arm's landing plane is the
        /// arm's grade at the node times its arc length (before 2026-11-04),
        /// not the junction plane at the arm's own plan position.</summary>
        static readonly bool PlanePosOn = System.Environment.GetEnvironmentVariable("PSX_CITY_PLANEPOS") != "0";
        /// <summary>An arm is landed on its major neighbour's profile only when
        /// its fan corner (its trim) is at least this far out.</summary>
        const float BesideTrimMinM = 4f;
        /// <summary>Junctions that keep the old plane (a spot that cannot pass
        /// reverts to live there): n625, where the link landed on the major
        /// arm's profile left a new 5.3 cm road-on-road step in the city sweep,
        /// and n5015 (South Boulevard), where it moved a guardrail end square
        /// to the boulevard's edge line (boxed drive audit BLUNT rail ends 8 -> 9).</summary>
        static readonly HashSet<int> PlanePosLive = new HashSet<int> { 625, 5015 };
        /// <summary>The junction landings (leftover item 1 finish): a
        /// measured road is free this far from a junction node; an ease is at
        /// least / at most this long.</summary>
        const float LandingFreeM = 60f, LandingMinM = 4f, LandingMaxM = 120f;
        /// <summary>A node where streets meet: three arms or more.</summary>
        static bool LandingNode(CityMap map, int n)
        {
            int arms = 0;
            foreach (int ei in map.nodeEdges[n]) { var e = map.edges[ei]; if (e.a != e.b && e.length >= 0.5f) arms++; }
            return arms >= 3;
        }
        /// <summary>PSX_CITY_SEATPIN=0: street branches only soft-seated, as
        /// before the pins (a measuring override; see VerticalCurves).</summary>
        static readonly bool SeatPinsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SEATPIN") != "0";
        /// <summary>A street branch station is pinned on its host only within
        /// this of it: the tile builder's attach range (CityMeshes.AttachDy);
        /// further apart the two are drawn as different levels.</summary>
        public const float SeatPinMaxDy = 0.6f;

        /// <summary>The crest radius a road needs at its judged speed: the
        /// larger of 1.5 v^2/G (the curve takes two thirds of the wheels'
        /// load) and StationStep v / kick (each station's break within
        /// <see cref="VcurveKickMs"/>) - the second binds at every speed.</summary>
        public static float CrestRadius(CityMap.Edge e, bool route)
        {
            float v = Mathf.Max(JudgedKmh(e), route ? RouteKmh : 0f) / 3.6f;
            return Mathf.Max(1.5f * v * v / 9.81f, StationStep * v / VcurveKickMs);
        }

        /// <summary>
        /// VERTICAL CURVES. The owner, 2026-09-30: "many sections of road that
        /// meet at sharp angles that result in launching the car at high
        /// speed. All roads should meet at smooth junctions and transitions."
        /// Every pass above shapes a road with straight lines - a crossing's
        /// hump is a 4.5% TENT with its apex over the road below, a cone
        /// another tent at every raised node, a seat's climb-out an 8% line
        /// off the host, a node the meeting of two arms solved apart - and a
        /// car at speed leaves the road at every such apex (the launch audit
        /// measured it: Editor/CityLaunchAudit).
        ///
        /// So the profile is given a CREST LIMIT: along every edge, and
        /// through every node from each arm to the arm it continues into
        /// (the node's through pairs; a two-arm node always), no grade may
        /// fall faster than the spacing over <see cref="CrestRadius"/>. Each
        /// violated break is projected out with the smallest change (the
        /// middle station down, its neighbours up, in proportion to what the
        /// break owes each), Gauss-Seidel over the stations still moving, so
        /// a sharp apex becomes a curve spread over as many stations as its
        /// angle needs. Sags are left alone: a sag presses the car into the
        /// road.
        ///
        /// What may not move, and which way: a SEATED station is its host's
        /// (fixed; SeatBranches re-seats after); an over road within the deck
        /// reach of its crossing, a tagged bridge and a water span may only
        /// rise (their clearance is a floor, and a hump's cone would come
        /// straight back if lowered); an under road within its crossing's
        /// footprint, and a trench's pinned node, may only fall. A crest held
        /// on both sides by such pins is rounded by raising what can rise.
        /// The crossings are re-raised fresh after each round.
        /// </summary>
        static void VerticalCurves(CityMap map, int round)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int E = map.edges.Length, N = map.nodes.Length;
            debugUnsettled = "";
            var R = new float[E];
            for (int i = 0; i < E; i++) R[i] = CrestR(map.edges[i]);
            // plan L3/B4: THE SAG SIDE of the limiter - AASHTO's comfort radius
            // at the road's design speed (owner_decisions), 25 mph over the
            // last 30 m before a STOP or a signal
            var RS = new float[E];
            for (int i = 0; i < E; i++) RS[i] = SagLimitOn ? SagComfortR(VerticalMph(map.edges[i])) : 0f;
            float rsCtl = SagComfortR(CtlMph);
            bool Ctl(int node) => map.nodeControl != null && node >= 0 && node < map.nodeControl.Length && (map.nodeControl[node] & 6) != 0;
            float RsAt(CityMap.Edge e, int i)
            {
                float r = RS[e.index];
                if (r <= 0f || e.a == e.b) return r;
                float s = e.stS[i];
                if ((s <= CtlApproachM && Ctl(e.a)) || (e.length - s <= CtlApproachM && Ctl(e.b))) r = Mathf.Min(r, rsCtl);
                return r;
            }
            int sagStuck = 0, sagMoves = 0;
            measuredCrestsLeft = 0;

            // mobility: bit 1 may fall, bit 2 may rise
            const byte Down = 1, Up = 2, Free = 3;
            var mob = new byte[E][];
            // (leftover item 1) stations still on their measured profile: the
            // offline design's, so a crest AT one is not chased (its neighbours
            // lifted round it, a round's cap at a time: W Morehead St's node
            // went up 4.8 m in three rounds)
            var mFrozen = new bool[E][];
            var nodeMob = new byte[N];
            for (int n = 0; n < N; n++) nodeMob[n] = Free;
            // (leftover item 1 finish) the street-branch stations, which the
            // seat pins below move onto their hosts
            var seatStation = new HashSet<long>();
            foreach (var (sei, si, _, _) in streetSeats) seatStation.Add(((long)sei << 20) | (uint)si);
            int landingFreed = 0;
            foreach (var e in map.edges)
            {
                int n = e.stY.Length;
                var m = mob[e.index] = new byte[n];
                for (int i = 0; i < n; i++) m[i] = e.SeatedAt(i) ? (byte)0 : Free;
                // (leftover item 1) a measured road still on its measured
                // profile is already curved to AASHTO offline: it is a fixed
                // point here (lifting its neighbours round a crest it could
                // not lower ratcheted N Tryon St 3.5 m in 8 m). What the
                // solve raised off it (humps, cones) is rounded as before.
                //
                // EXCEPT AT A JUNCTION (leftover item 1 finish, 2026-10-03).
                // The offline design limits each chain on its own; where
                // streets meet, every arm's end was pinned to one node height
                // and nothing curved the arms into each other. Frozen, a
                // measured station could only fall, so the node could not be
                // held on its major road's plane (the plane needs every arm
                // free), no arm landed on it and no street branch was pinned
                // onto its host: the launch audit's junction fans 21 -> 35 and
                // mitred joints 11 -> 33 (half of them the mesh standing off
                // the data, a branch's ribbon under its host's). Within
                // LandingFreeM of a node of three arms or more, and on every
                // street-branch station, a measured road is as free as any
                // other: the junction landings below shape it.
                if (CurvesMeasured(e))
                {
                    var fz = mFrozen[e.index] = new bool[n];
                    float freeA = e.a != e.b && LandingNode(map, e.a) ? LandingFreeM : -1f;
                    float freeB = e.a != e.b && LandingNode(map, e.b) ? LandingFreeM : -1f;
                    for (int i = 0; i < n; i++)
                    {
                        if (e.stS[i] <= freeA || e.length - e.stS[i] <= freeB || seatStation.Contains(((long)e.index << 20) | (uint)i)) { landingFreed++; continue; }
                        if (Mathf.Abs(e.stY[i] - e.MeasuredYAt(e.stS[i])) < 0.1f) { m[i] = e.SeatedAt(i) ? (byte)0 : Down; fz[i] = true; }
                    }
                }
                // the ends ARE the node (raised to it first: the ribbon's end
                // and the fan's centre must agree before anything is judged)
                if (e.a != e.b)
                {
                    if (e.stY[0] < map.nodeY[e.a]) e.stY[0] = map.nodeY[e.a];
                    if (e.stY[n - 1] < map.nodeY[e.b]) e.stY[n - 1] = map.nodeY[e.b];
                }
            }
            foreach (var ws in map.wspans)
            {
                var e = map.edges[ws.edge];
                for (int i = 0; i < e.stS.Length; i++)
                    if (e.stS[i] >= ws.s0 - StationStep && e.stS[i] <= ws.s1 + StationStep) mob[e.index][i] &= Up;
            }
            // a road over a creek pipe keeps the pipe's cover (HoldCulverts),
            // as a water span's deck did - except on a road that also carries
            // a trench's cut (plan B2) and stands well over the cover (three
            // rounds lower at most 2.4 m): there an Up-only window beside the
            // cut's lip made the curves round the lip by lifting the window
            // 4.2 m (I-277's ramp e329 under East 7th Street, 17.6% grade,
            // the B2 run)
            var floorY = new float[E][];
            float[] NewFloor(int n) { var f = new float[n]; for (int k = 0; k < n; k++) f[k] = float.NegativeInfinity; return f; }
            HashSet<int> cutEdges = null;
            if (trenchWant != null && trenchWant.Count > 0)
            {
                cutEdges = new HashSet<int>();
                foreach (var key in trenchWant.Keys) cutEdges.Add((int)(key >> 20));
            }
            if (map.creekCulverts != null && HasDem)
                foreach (var x in map.creekCulverts)
                {
                    if (x.edge < 0 || x.edge >= E) continue;
                    var e = map.edges[x.edge];
                    if (cutEdges != null && cutEdges.Contains(x.edge) &&
                        e.YAt(x.s) > CulvertFloorY(x) + CityCulverts.MinFillM + 3f * VcurveMaxLowerM + 0.1f)
                    {
                        // no Up-only window, but never under the pipe's cover:
                        // the curves may lower 3 m a round since plan L3
                        float fl = CulvertFloorY(x) + CityCulverts.MinFillM;
                        var fe = floorY[e.index] ??= NewFloor(e.stS.Length);
                        for (int i = 0; i < e.stS.Length; i++)
                            if (e.stS[i] >= x.s - x.halfAlong - StationStep && e.stS[i] <= x.s + x.halfAlong + StationStep) fe[i] = Mathf.Max(fe[i], fl);
                        continue;
                    }
                    for (int i = 0; i < e.stS.Length; i++)
                        if (e.stS[i] >= x.s - x.halfAlong - StationStep && e.stS[i] <= x.s + x.halfAlong + StationStep) mob[e.index][i] &= Up;
                }
            var on = crossingOn;
            for (int ci = 0; ci < map.crossings.Length; ci++)
            {
                if (on != null && ci < on.Length && !on[ci]) continue;
                var c = map.crossings[ci];
                var over = map.edges[c.over]; var under = map.edges[c.under];
                ProjectOn(over, c.at, out float sO);
                ProjectOn(under, c.at, out float sU);
                float cos = Vector2.Dot(over.TangentAt(sO), under.TangentAt(sU));
                float sin = Mathf.Max(0.4f, Mathf.Sqrt(Mathf.Max(0f, 1f - cos * cos)));
                // the deck over the road below may only rise (the hump itself
                // is already a vertical curve, ApproachDrop; lowering its
                // approach would only be lifted back by the fresh raise)
                float over1 = (under.width * 0.5f + 3f) / sin + StationStep;
                var fzO = mFrozen[over.index];
                for (int i = 0; i < over.stS.Length; i++)
                    if (Mathf.Abs(over.stS[i] - sO) <= over1)
                    {
                        // (leftover item 1 finish) a MEASURED deck is free in
                        // the first two rounds: its height there is the lidar's
                        // plus what the holds added (a twin's hold lifted I-277
                        // e2308 over N Brevard St 0.4 m to its partner, a crest
                        // of 4.8% in one station on the uptown route at 150
                        // km/h, which a deck that may only rise could not lose).
                        // The fresh raise after each round puts back any
                        // clearance it gives up; the last round, with no raise
                        // after it, holds it as before (frozen: it may rise).
                        if (CurvesMeasured(over) && round < 2) { if (fzO != null) fzO[i] = false; if (!over.SeatedAt(i)) mob[over.index][i] = Free; }
                        else if (fzO != null && fzO[i]) { fzO[i] = false; if (!over.SeatedAt(i)) mob[over.index][i] = Up; }
                        else mob[over.index][i] &= Up;
                    }
                float foot = (over.width * 0.5f + 6f) / sin + StationStep;
                for (int i = 0; i < under.stS.Length; i++)
                    if (Mathf.Abs(under.stS[i] - sU) <= foot) mob[under.index][i] &= Down;
            }
            if (pinnedNodeY != null)
                for (int n = 0; n < N; n++) if (!float.IsNaN(pinnedNodeY[n])) nodeMob[n] &= Down;
            // a node moves only as every arm's end may
            foreach (var e in map.edges)
            {
                if (e.a == e.b) continue;
                nodeMob[e.a] &= mob[e.index][0];
                nodeMob[e.b] &= mob[e.index][e.stY.Length - 1];
            }

            // the through pairs: (arm i's first station, node, arm j's first station)
            var pairs = new List<(int n, int ei, int ej)>(N * 2);
            var armDir = new List<(int ei, Vector2 d)>(8);
            for (int n = 0; n < N; n++)
            {
                armDir.Clear();
                foreach (int ei in map.nodeEdges[n])
                {
                    var e = map.edges[ei];
                    if (e.a == e.b || e.length < 0.5f) continue;
                    armDir.Add((ei, e.a == n ? e.TangentAt(0f) : -e.TangentAt(e.length)));
                }
                for (int p = 0; p < armDir.Count; p++)
                    for (int q = p + 1; q < armDir.Count; q++)
                        if (armDir.Count == 2 ? Vector2.Dot(armDir[p].d, armDir[q].d) < 0.3f : Vector2.Dot(armDir[p].d, armDir[q].d) < -0.7f)
                            pairs.Add((n, armDir[p].ei, armDir[q].ei));
            }
            var nodePairs = new List<int>[N];
            for (int k = 0; k < pairs.Count; k++)
            {
                int n = pairs[k].n;
                (nodePairs[n] ??= new List<int>(2)).Add(k);
            }

            // THE MINOR ROAD MEETS THE MAJOR ROAD'S CROSS-SECTION. A junction
            // of three or more arms is drawn as one fan of triangles from the
            // node to each arm's two corners, and the ribbons are level across,
            // so where two graded roads cross the corners cannot lie on one
            // plane: the fan folds, and the lanes that pass beside the centre
            // cross the folds (the launch audit's junction-fan spots, lift-off
            // from 40 km/h). As a road designer does it: the node's MAJOR
            // through pair keeps its grade, level across; every other arm
            // leaves the node on that plane over its first station, held there
            // (with the node) while the crest limit curves it back to its own
            // grade further out.
            //
            // THE JUNCTION LANDINGS (leftover item 1 finish, 2026-10-03; the
            // owner: "a lot of sharp angles at transitions between grades
            // instead of smooth splines"). Holding only an arm's first station
            // on the plane left a straight line from the node to it and a
            // grade break at the station and at the node. Now every other arm
            // runs ON the plane across the major road's pavement (d0: its half
            // width over the sine of the angle the arm meets it at, plus a
            // metre) and then eases from the plane's grade into its own
            // profile on a C1 curve (a cubic Hermite: the plane's height and
            // grade at d0, the arm's own at d0 + L) as long as AASHTO asks at
            // the arm's design speed - 25 mph on a STOP/signal approach and on
            // a minor arm into a bigger road, whose traffic stops or yields
            // there: crest K for stopping sight, sag K for headlight sight
            // (the target), else the comfort K (the fail line), else the
            // gentlest that fits before the arm's next landing or anything
            // the pass may not move. The landing is held; the crest limit
            // rounds what lies beyond it. With the measured heights only
            // (RprfOn); OFF keeps the plane at the first station, as shipped.
            int planeHeld = 0, landedArms = 0, landTarget = 0, landComfort = 0, landShort = 0;
            float planeMove = 0f;
            var landLs = new List<float>(1024);
            for (int n = 0; n < N && FanPlanesOn; n++)
            {
                if (map.nodeEdges[n].Count < 3 || nodePairs[n] == null || (nodeMob[n] & Free) != Free) continue;
                int best = -1; float bestKey = float.MinValue;
                foreach (int k in nodePairs[n])
                {
                    var P = map.edges[pairs[k].ei]; var Q = map.edges[pairs[k].ej];
                    float key = Mathf.Min(P.link ? P.cls - 0.5f : P.cls, Q.link ? Q.cls - 0.5f : Q.cls) * 100f + P.width + Q.width;
                    if (key > bestKey) { bestKey = key; best = k; }
                }
                var MP = map.edges[pairs[best].ei]; var MQ = map.edges[pairs[best].ej];
                Vector2 uP = MP.a == n ? MP.TangentAt(0f) : -MP.TangentAt(MP.length);
                Vector2 uQ = MQ.a == n ? MQ.TangentAt(0f) : -MQ.TangentAt(MQ.length);
                int p1 = MP.a == n ? 1 : MP.stY.Length - 2, q1 = MQ.a == n ? 1 : MQ.stY.Length - 2;
                float hP = Mathf.Abs(MP.stS[p1] - MP.stS[MP.a == n ? 0 : MP.stY.Length - 1]);
                float hQ = Mathf.Abs(MQ.stS[q1] - MQ.stS[MQ.a == n ? 0 : MQ.stY.Length - 1]);
                if (hP < 0.5f || hQ < 0.5f) continue;
                var axis = (uQ - uP).normalized;
                float gAlong = ((Get(MQ, q1) - map.nodeY[n]) / hQ - (Get(MP, p1) - map.nodeY[n]) / hP) * 0.5f;
                float hwMaj = Mathf.Max(MP.HalfMax, MQ.HalfMax);
                float majKey = Mathf.Min(MP.link ? MP.cls - 0.5f : MP.cls, MQ.link ? MQ.cls - 0.5f : MQ.cls);
                bool held = false;
                foreach (int ei in map.nodeEdges[n])
                {
                    if (ei == MP.index || ei == MQ.index) continue;
                    var e = map.edges[ei];
                    if (e.a == e.b || e.stY.Length < 3) continue;   // its first station is the far node
                    int last = e.stY.Length - 1;
                    bool atA = e.a == n;
                    int i1 = atA ? 1 : last - 1, i0 = atA ? 0 : last;
                    float h = Mathf.Abs(e.stS[i1] - e.stS[i0]);
                    if (h < 0.5f || mob[ei][i1] != Free) continue;
                    var u = atA ? e.TangentAt(0f) : -e.TangentAt(e.length);
                    float gp = gAlong * Vector2.Dot(axis, u);
                    float y0 = map.nodeY[n];
                    // (road layers, 2026-11-04) the plane where the arm IS. It used
                    // to be the arm's grade at the node (gp, the pair's mean grade
                    // along the axis) times its arc length, so an arm that curves (a
                    // link peeling off its host, then running beside it) was held
                    // on a plane its host never met: at the Josh Birmingham diverge
                    // n5178 the link ran 1.6% out to its 31.8 m trim while the host
                    // beside it climbed 3.8%, 62 cm apart where the fan joins them
                    // (a launch at 50 km/h). Now the plane at a point is the major
                    // arm on that side of the node at its nearest point (its own
                    // profile, which the fan's corners on it are drawn from), level
                    // across, so an arm beside the major road meets its corners at
                    // their height. Only for a link (a ramp) whose trim is 4 m
                    // out or more and runs BESIDE the major arm on that side of the node
                    // (centres within both half widths + 1.5 m): any other arm keeps the
                    // old plane, which the city sweep found right for them (applied to
                    // every arm, street arms beside a split moved 0.5 m at n9972 and
                    // West Boulevard's split at n5212 stepped 25 cm).
                    // PSX_CITY_PLANEPOS=0: as before everywhere.
                    Vector2 nodeP = atA ? e.PointAt(0f) : e.PointAt(e.length);
                    // the major arm on the trim's side of the node (along the axis)
                    bool beside = false;
                    CityMap.Edge bm = MQ;
                    if (PlanePosOn)
                    {
                        // (a fan's corner: a mitre's arms end at the node, where
                        // every arm is beside every other)
                        float dt = Mathf.Min(solveTrims != null ? solveTrims.TrimAt(e, n) : 0f, e.length);
                        var pt = e.PointAt(atA ? dt : e.length - dt);
                        bm = Vector2.Dot(axis, pt - nodeP) >= 0f ? MQ : MP;
                        beside = e.link && dt >= BesideTrimMinM && Vector2.Distance(pt, bm.PointAt(ArcOn(bm, pt))) <= bm.HalfMax + e.HalfMax + 1.5f;
                    }
                    // the major arm's height at its point nearest p (its own profile
                    // there), no further out than the major arm's trim: the fan's
                    // corners on it stand at its trim height, and the arm's corners
                    // must meet them (n5015: a link 7 m past South Boulevard's trim
                    // took the boulevard's height there and stood 3 cm over it)
                    float bmTrim = solveTrims != null ? solveTrims.TrimAt(bm, n) : 0f;
                    if (bmTrim < BesideTrimMinM || PlanePosLive.Contains(n)) beside = false;
                    float MajorY(Vector2 p)
                    {
                        float at = ArcOn(bm, p);
                        at = bm.a == n ? Mathf.Min(at, bmTrim) : Mathf.Max(at, bm.length - bmTrim);
                        return bm.YAt(at);
                    }
                    float PlaneY(float d) => beside ? MajorY(e.PointAt(atA ? d : e.length - d)) : y0 + gp * d;
                    float PlaneG(float d) => beside ? (PlaneY(d + 0.5f) - PlaneY(Mathf.Max(0f, d - 0.5f))) / (d + 0.5f - Mathf.Max(0f, d - 0.5f)) : gp;
                    // a street branch running into its host is pinned onto it
                    // (below): the plane only holds its first station, as before
                    bool branch = false;
                    for (int k = 1; k < last && !branch; k++) if (seatStation.Contains(((long)ei << 20) | (uint)k)) branch = true;
                    float Lc = -1f, d0 = 0f;
                    bool landShortNow = false;
                    // (heights OFF: the plane at the first station only, as shipped)
                    if (!branch && RprfOn && !RealCurvesShipped && MeasuredNode(n))
                    {
                        float sin = Mathf.Abs(axis.x * u.y - axis.y * u.x);
                        // ...and at least to the arm's trim: the fan (or the
                        // cluster's paving) is drawn straight from the node to
                        // the arm's corners there, so the corners must be ON
                        // the plane, and the ease starts past them
                        float trim = solveTrims != null ? solveTrims.TrimAt(e, n) : 0f;
                        d0 = Mathf.Min(Mathf.Max(hwMaj / Mathf.Max(0.4f, sin) + 1f, trim + 0.5f), 0.5f * e.length);
                        float mph = VerticalMph(e);
                        if (Ctl(n) || (e.link ? e.cls - 0.5f : e.cls) < majKey) mph = Mathf.Min(mph, CtlMph);
                        float rCrest = Mathf.Max(CrestStopR(mph), R[ei]);
                        float rSagT = SagHeadlightR(mph), rSagF = SagComfortR(mph);
                        float dMax = LandingNode(map, atA ? e.b : e.a) ? 0.5f * e.length : e.length - 0.5f * StationStep;
                        for (int k = 1; k < last; k++)
                        {
                            int i = atA ? k : last - k;
                            if (mob[ei][i] != Free) { dMax = Mathf.Min(dMax, Mathf.Abs(e.stS[i] - e.stS[i0]) - 1f); break; }
                        }
                        float firstT = -1f, firstF = -1f, bestF = -1f, bestFScore = float.MaxValue;
                        const float gCap = 0.15f;
                        float tg0 = PlaneG(d0), tb0 = PlaneY(d0) - tg0 * d0;
                        for (float L = LandingMinM; d0 + L <= dMax + 1e-3f && L <= LandingMaxM; L += Mathf.Max(2f, 0.15f * L))
                        {
                            Ease(e, atA, tb0, tg0, d0, L, out float ep0, out float eY1, out float eg1, out float c0, out float c1);
                            // never a ramp past 15% (the audit fails 16%) unless the
                            // plane or the arm itself is that steep (a short ease
                            // between two heights far apart: 18% on Tilley Morris Rd)
                            if (HermiteMaxGrade(ep0, tg0 * L, eY1, eg1 * L, L) > Mathf.Max(gCap, Mathf.Max(Mathf.Abs(tg0), Mathf.Abs(eg1)) + 0.005f)) continue;
                            float sT = Mathf.Max(Need(c0, rSagT, rCrest), Need(c1, rSagT, rCrest));
                            float sF = Mathf.Max(Need(c0, rSagF, rCrest), Need(c1, rSagF, rCrest));
                            if (sT <= 1f) { firstT = L; break; }
                            if (sF <= 1f && firstF < 0f) firstF = L;
                            if (sF < bestFScore) { bestFScore = sF; bestF = L; }
                        }
                        Lc = firstT > 0f ? firstT : firstF > 0f ? firstF : bestF;
                        landShortNow = firstT <= 0f && firstF <= 0f;
                        if (Lc > 0f) { if (firstT > 0f) landTarget++; else if (firstF > 0f) landComfort++; else landShort++; }
                    }
                    if (Lc <= 0f)
                    {
                        // no room for a landing (or a branch): the plane at the first station, as before
                        float want = PlaneY(h);
                        float y1 = e.stY[i1];
                        float to = Mathf.Clamp(want, y1 - VcurveMaxLowerM, y1 + VcurveMaxRaiseM);
                        planeMove = Mathf.Max(planeMove, Mathf.Abs(to - y1));
                        e.stY[i1] = to;
                        mob[ei][i1] = 0;
                        held = true; planeHeld++;
                        continue;
                    }
                    float g0 = PlaneG(d0), b0 = PlaneY(d0) - g0 * d0;
                    Ease(e, atA, b0, g0, d0, Lc, out float hp0, out float hY1, out float hg1, out _, out _);
                    // an AASHTO ease is held whole (the launch radius is far
                    // tighter, the crest limit has nothing to do there); one
                    // short of room only on the plane, so the limit may round on
                    bool holding = true, shortOfRoom = landShortNow;
                    for (int k = 1; k < last; k++)
                    {
                        int i = atA ? k : last - k;
                        float d = Mathf.Abs(e.stS[i] - e.stS[i0]);
                        if (d > d0 + Lc + 1e-3f) break;
                        float want = d <= d0 ? PlaneY(d) : Hermite(hp0, g0 * Lc, hY1, hg1 * Lc, (d - d0) / Lc);
                        float yv = e.stY[i];
                        float to = Mathf.Clamp(want, yv - VcurveMaxLowerM, yv + VcurveMaxRaiseM);
                        planeMove = Mathf.Max(planeMove, Mathf.Abs(to - yv));
                        e.stY[i] = to;
                        // held on the plane (to the first station past the
                        // major road's pavement); the ease beyond stays free,
                        // for the crest limit to round further if it must
                        if (holding) { mob[ei][i] = 0; planeHeld++; }
                        if (d >= d0 && shortOfRoom) holding = false;
                    }
                    held = true; landedArms++; landLs.Add(Lc);
                }
                if (held) nodeMob[n] = 0;
            }
            // the arc length on an edge of its plan point nearest p
            static float ArcOn(CityMap.Edge M, Vector2 p)
            {
                float best = float.MaxValue, at = 0f, acc = 0f;
                for (int i = 0; i + 1 < M.pts.Length; i++)
                {
                    Vector2 a = M.pts[i], d = M.pts[i + 1] - a;
                    float L = d.magnitude;
                    float t = L > 1e-4f ? Mathf.Clamp01(Vector2.Dot(p - a, d) / (L * L)) : 0f;
                    float q = (a + d * t - p).sqrMagnitude;
                    if (q < best) { best = q; at = acc + t * L; }
                    acc += L;
                }
                return Mathf.Clamp(at, 0f, M.length);
            }
            // the ease's shape: the plane (height y0 + gp d0, grade gp) at d0,
            // the arm's own height and grade at d0 + L, a cubic Hermite between;
            // c0/c1 its curvature (1/m, + a sag) at either end
            static void Ease(CityMap.Edge e, bool atA, float y0, float gp, float d0, float L, out float p0, out float Y1, out float g1, out float c0, out float c1)
            {
                float d1 = d0 + L;
                float lo = Mathf.Max(0f, d1 - 2f), hi = Mathf.Min(e.length, d1 + 2f);
                float yLo = e.YAt(atA ? lo : e.length - lo), yHi = e.YAt(atA ? hi : e.length - hi);
                g1 = hi - lo > 0.1f ? (yHi - yLo) / (hi - lo) : gp;
                p0 = y0 + gp * d0;
                Y1 = e.YAt(atA ? d1 : e.length - d1);
                float delta = Y1 - (p0 + 0.5f * (gp + g1) * L);
                c0 = (g1 - gp) / L + 6f * delta / (L * L);
                c1 = (g1 - gp) / L - 6f * delta / (L * L);
            }
            static float HermiteMaxGrade(float p0, float m0, float p1, float m1, float L)
            {
                float g = 0f;
                for (int k = 0; k <= 8; k++)
                {
                    float t = k / 8f, t2 = t * t;
                    float dy = (6f * t2 - 6f * t) * p0 + (3f * t2 - 4f * t + 1f) * m0 + (-6f * t2 + 6f * t) * p1 + (3f * t2 - 2f * t) * m1;
                    g = Mathf.Max(g, Mathf.Abs(dy) / L);
                }
                return g;
            }
            static float Hermite(float p0, float m0, float p1, float m1, float t)
            {
                float t2 = t * t, t3 = t2 * t;
                return (2f * t3 - 3f * t2 + 1f) * p0 + (t3 - 2f * t2 + t) * m0 + (-2f * t3 + 3f * t2) * p1 + (t3 - t2) * m1;
            }
            // how far past its radius a curvature is (<= 1 passes)
            static float Need(float c, float rSag, float rCrest) => c >= 0f ? c * rSag : -c * rCrest;
            landLs.Sort();
            string landReport = $"junction landings: {landedArms} arms eased onto their junction's plane (AASHTO headlight/stopping K {landTarget}, comfort K {landComfort}, short of room {landShort}; L p50 {(landLs.Count > 0 ? landLs[landLs.Count / 2] : 0f):0} / max {(landLs.Count > 0 ? landLs[landLs.Count - 1] : 0f):0} m), {landingFreed} measured stations freed at junctions";

            // STREET BRANCHES ONTO THEIR HOSTS, PINNED. The soft seats (in the
            // sweeps below) pulled each station to within SoftSeatTol of its
            // host, but where the crest limit disagreed the two cycled and
            // froze, and the branch stayed off its host where the lanes merge:
            // North Caldwell Street 0.30 m under East 12th Street where it is
            // cut against it, a 0.28 m rise in 0.6 m of lane that stopped a
            // car dead at 70 km/h. A station whose ribbon runs INTO the host's
            // lanes (streetSeatInto; beside them it stays a soft seat) and that
            // may move that way is set on its host and HELD, as a ramp's seat
            // is, and the crest limit rounds the road around it instead (within
            // the pass's raise and lower caps); it follows its host again after
            // the sweeps. Only within SeatPinMaxDy: past it the tile builder
            // draws the two as different levels.
            int pinnedSeats = 0;
            var pinnedAt = new List<int>(256);
            if (SeatPinsOn)
                for (int k = 0; k < streetSeats.Count; k++)
                {
                    if (!streetSeatInto[k]) continue;
                    var (ei, i, h, hs) = streetSeats[k];
                    var e = map.edges[ei];
                    if (i <= 0 || i >= e.stY.Length - 1) continue;
                    byte m = mob[ei][i];
                    if (m == 0) continue;
                    float target = map.edges[h].YAt(hs), off = target - e.stY[i];
                    if (!(Mathf.Abs(off) <= SeatPinMaxDy)) continue;
                    if ((off > 0f && (m & Up) == 0) || (off < 0f && (m & Down) == 0)) continue;
                    e.stY[i] = target;
                    mob[ei][i] = 0;
                    pinnedSeats++;
                    pinnedAt.Add(k);
                }

            // the variables: interior stations in e.stY, nodes in map.nodeY
            float Get(CityMap.Edge e, int i) => e.a != e.b && i == 0 ? map.nodeY[e.a] : e.a != e.b && i == e.stY.Length - 1 ? map.nodeY[e.b] : e.stY[i];
            byte Mob(CityMap.Edge e, int i) => e.a != e.b && i == 0 ? nodeMob[e.a] : e.a != e.b && i == e.stY.Length - 1 ? nodeMob[e.b] : mob[e.index][i];
            var activeE = new bool[E]; var nextE = new bool[E];
            var activeN = new bool[N]; var nextN = new bool[N];
            for (int i = 0; i < E; i++) activeE[i] = true;
            for (int n = 0; n < N; n++) activeN[n] = nodePairs[n] != null;
            float maxRaise = 0f, maxLower = 0f;
            var before = new float[E][];
            foreach (var e in map.edges) before[e.index] = (float[])e.stY.Clone();
            var nodeBefore = (float[])map.nodeY.Clone();
            // no station moves further than this from where the pass found it:
            // a crest held between pins is left, not chased up the hill
            float Lo(CityMap.Edge e, int i) => Mathf.Max((e.a != e.b && i == 0 ? nodeBefore[e.a] : e.a != e.b && i == e.stY.Length - 1 ? nodeBefore[e.b] : before[e.index][i]) - VcurveMaxLowerM,
                                                       floorY[e.index] != null ? floorY[e.index][i] : float.NegativeInfinity);
            float Hi(CityMap.Edge e, int i) => (e.a != e.b && i == 0 ? nodeBefore[e.a] : e.a != e.b && i == e.stY.Length - 1 ? nodeBefore[e.b] : before[e.index][i]) + (CurvesMeasured(e) ? VcurveMeasuredRaiseM : VcurveMaxRaiseM);

            void Touch(CityMap.Edge e, int i)
            {
                nextE[e.index] = true;
                if (e.a == e.b) return;
                int last = e.stY.Length - 1;
                if (i <= 1) { nextN[e.a] = true; if (last <= 1) nextN[e.b] = true; }
                if (i >= last - 1) { nextN[e.b] = true; if (last <= 1) nextN[e.a] = true; }
                if (i == 0) foreach (int oi in map.nodeEdges[e.a]) nextE[oi] = true;
                if (i == last) foreach (int oi in map.nodeEdges[e.b]) nextE[oi] = true;
            }
            void Put(CityMap.Edge e, int i, float y)
            {
                if (e.a != e.b && i == 0) map.nodeY[e.a] = y;
                else if (e.a != e.b && i == e.stY.Length - 1) map.nodeY[e.b] = y;
                else e.stY[i] = y;
                Touch(e, i);
            }
            // one break (a, b, c): h1 = b - a, h2 = c - b along the path
            // the break raises the grade by g2 - g1; the crest limit is
            // g2 - g1 >= -(h1 + h2) / 2R. Returns true when it moved anything.
            int stuck = 0;
            // A crest held between pins with no feasible curve cycles its
            // neighbours; a constraint projected this often is left as it is.
            const int FreezeAfter = 40;
            var hits = new byte[E][];
            var pairHits = new byte[pairs.Count];
            var seatHits = new byte[streetSeats.Count];
            bool Project(CityMap.Edge ea, int ia, CityMap.Edge eb, int ib, CityMap.Edge ec, int ic, float h1, float h2, float r, float rs)
            {
                if (h1 < 0.5f || h2 < 0.5f) return false;
                float ya = Get(ea, ia), yb = Get(eb, ib), yc = Get(ec, ic);
                float brk = (yc - yb) / h2 - (yb - ya) / h1;
                float excess = -(h1 + h2) / (2f * r) - brk;
                float ca = 1f / h1, cb = -(1f / h1 + 1f / h2), cc = 1f / h2;
                if (excess >= 2e-4f)
                {
                    // (leftover item 1) a crest AT a station still on its
                    // measured design, or one that may not fall beside one,
                    // is the offline design's: projecting it only lifts what
                    // can rise round it, a round's cap at a time (W Morehead
                    // St's node 4.8 m, East Independence Expressway's deck)
                    bool fb = mFrozen[eb.index] != null && mFrozen[eb.index][ib];
                    bool fa = mFrozen[ea.index] != null && mFrozen[ea.index][ia];
                    bool fc = mFrozen[ec.index] != null && mFrozen[ec.index][ic];
                    if ((fa || fb || fc) && (Mob(eb, ib) & Down) == 0) { measuredCrestsLeft++; return false; }
                }
                if (!(excess >= 2e-4f))   // (and never on a NaN)
                {
                    // THE SAG SIDE (plan L3/B4): brk <= (h1 + h2) / 2 R_sag, the
                    // middle up and the neighbours down - FREE stations only. A
                    // station that may move one way only is the crest pass's
                    // pin: a deck that may only rise, rounded on both sides,
                    // ratcheted up every round (L3's first audit), and an under
                    // road's footprint (a trench's bottom) sank station by
                    // station. The sag is rounded outside them.
                    if (!(rs > 0f)) return false;
                    float over = brk - (h1 + h2) / (2f * rs);
                    if (!(over >= 2e-4f)) return false;
                    bool sa = Mob(ea, ia) == Free && ya > Lo(ea, ia) + 1e-4f;
                    bool sb = Mob(eb, ib) == Free && yb < Hi(eb, ib) - 1e-4f;
                    bool sc = Mob(ec, ic) == Free && yc > Lo(ec, ic) + 1e-4f;
                    float nrm = (sa ? ca * ca : 0f) + (sb ? cb * cb : 0f) + (sc ? cc * cc : 0f);
                    if (nrm < 1e-9f) { sagStuck++; return false; }
                    float mu = over / nrm;
                    if (sa) Put(ea, ia, Mathf.Max(Lo(ea, ia), ya - mu * ca));
                    if (sb) Put(eb, ib, Mathf.Min(Hi(eb, ib), yb - mu * cb));
                    if (sc) Put(ec, ic, Mathf.Max(Lo(ec, ic), yc - mu * cc));
                    sagMoves++;
                    return true;
                }
                bool ma = (Mob(ea, ia) & Up) != 0 && ya < Hi(ea, ia) - 1e-4f;
                bool mb = (Mob(eb, ib) & Down) != 0 && yb > Lo(eb, ib) + 1e-4f;
                bool mc = (Mob(ec, ic) & Up) != 0 && yc < Hi(ec, ic) - 1e-4f;
                float norm = (ma ? ca * ca : 0f) + (mb ? cb * cb : 0f) + (mc ? cc * cc : 0f);
                if (norm < 1e-9f) { stuck++; return false; }
                float lam = excess / norm;
                if (ma) Put(ea, ia, Mathf.Min(Hi(ea, ia), ya + lam * ca));
                if (mb) Put(eb, ib, Mathf.Max(Lo(eb, ib), yb + lam * cb));
                if (mc) Put(ec, ic, Mathf.Min(Hi(ec, ic), yc + lam * cc));
                return true;
            }

            // every crest past its limit (0.2% of grade slack), and every sag
            // past the comfort radius (0.1%), without moving anything
            int Residual(out int sagBad)
            {
                int bad = 0, sbad = 0;
                void Brk(CityMap.Edge ea, int ia, CityMap.Edge eb, int ib, CityMap.Edge ec, int ic, float h1, float h2, float r, float rs)
                {
                    if (h1 < 0.5f || h2 < 0.5f) return;
                    float ya = Get(ea, ia), yb = Get(eb, ib), yc = Get(ec, ic);
                    float brk = (yc - yb) / h2 - (yb - ya) / h1;
                    if (-(h1 + h2) / (2f * r) - brk > 0.002f) bad++;
                    if (rs > 0f && brk - (h1 + h2) / (2f * rs) > 0.001f) sbad++;
                }
                foreach (var e in map.edges)
                    for (int i = 1; i < e.stY.Length - 1; i++)
                        Brk(e, i - 1, e, i, e, i + 1, e.stS[i] - e.stS[i - 1], e.stS[i + 1] - e.stS[i], R[e.index], RsAt(e, i));
                foreach (var (nd, pi, pj) in pairs)
                {
                    var A = map.edges[pi]; var B = map.edges[pj];
                    int ia = A.a == nd ? 1 : A.stY.Length - 2, ja = A.a == nd ? 0 : A.stY.Length - 1;
                    int ib = B.a == nd ? 1 : B.stY.Length - 2, jb = B.a == nd ? 0 : B.stY.Length - 1;
                    Brk(A, ia, A, ja, B, ib, Mathf.Abs(A.stS[ia] - A.stS[ja]), Mathf.Abs(B.stS[ib] - B.stS[jb]), Mathf.Max(R[pi], R[pj]), Mathf.Max(RsAt(A, ja), RsAt(B, jb)));
                }
                sagBad = sbad;
                return bad;
            }
            int violBefore = Residual(out int sagBefore);

            int sweeps = 0, moves = 0;
            var late = new int[E];   // projections per edge in the last 50 sweeps (a debug trail for a pass that does not settle)
            var lateNode = new int[N];
            for (; sweeps < 800; sweeps++)
            {
                bool any = false;
                stuck = 0;
                System.Array.Clear(nextE, 0, E); System.Array.Clear(nextN, 0, N);
                for (int ei = 0; ei < E; ei++)
                {
                    if (!activeE[ei]) continue;
                    var e = map.edges[ei];
                    int n = e.stY.Length;
                    var hc = hits[ei] ??= new byte[n];
                    for (int k = 1; k < n - 1; k++)
                    {
                        int i = (sweeps & 1) == 0 ? k : n - 1 - k;
                        if (hc[i] >= FreezeAfter) continue;
                        if (Project(e, i - 1, e, i, e, i + 1, e.stS[i] - e.stS[i - 1], e.stS[i + 1] - e.stS[i], R[ei], RsAt(e, i))) { any = true; moves++; hc[i]++; if (sweeps >= 750) late[ei]++; }
                    }
                }
                for (int nd = 0; nd < N; nd++)
                {
                    if (!activeN[nd] || nodePairs[nd] == null) continue;
                    foreach (int k in nodePairs[nd])
                    {
                        if (pairHits[k] >= FreezeAfter) continue;
                        var (_, pi, pj) = pairs[k];
                        var A = map.edges[pi]; var B = map.edges[pj];
                        int ia = A.a == nd ? 1 : A.stY.Length - 2, ja = A.a == nd ? 0 : A.stY.Length - 1;
                        int ib = B.a == nd ? 1 : B.stY.Length - 2, jb = B.a == nd ? 0 : B.stY.Length - 1;
                        float hA = Mathf.Abs(A.stS[ia] - A.stS[ja]), hB = Mathf.Abs(B.stS[ib] - B.stS[jb]);
                        if (Project(A, ia, A, ja, B, ib, hA, hB, Mathf.Max(R[pi], R[pj]), Mathf.Max(RsAt(A, ja), RsAt(B, jb)))) { any = true; moves++; pairHits[k]++; if (sweeps >= 750) lateNode[nd]++; }
                    }
                }
                // SOFT SEATS: a street branch inside its host's gore zone is
                // drawn clipped to the host's edge, its inner edge at the host's
                // height; standing apart from the host there (up to the clip's
                // 0.6 m), the lane beside the seam tilted and dropped back to
                // the branch's own height where the clip let go - a 0.24 m step
                // in a metre on the Independence route. The branch comes onto
                // the host (never the host onto it), within SoftSeatTol.
                for (int k = 0; k < streetSeats.Count; k++)
                {
                    var (ei, i, h, hs) = streetSeats[k];
                    if (!activeE[ei] || seatHits[k] >= FreezeAfter) continue;
                    var e = map.edges[ei];
                    float target = map.edges[h].YAt(hs), y = Get(e, i), off = y - target;
                    if (!(Mathf.Abs(off) > SoftSeatTol)) continue;
                    byte m = Mob(e, i);
                    float to = off > 0f ? target + SoftSeatTol : target - SoftSeatTol;
                    if (off > 0f && (m & Down) != 0) to = Mathf.Max(to, Lo(e, i));
                    else if (off < 0f && (m & Up) != 0) to = Mathf.Min(to, Hi(e, i));
                    else continue;
                    if (Mathf.Abs(to - y) < 1e-3f) continue;
                    Put(e, i, to);
                    seatHits[k]++; any = true; moves++;
                }
                if (!any) break;
                var t1 = activeE; activeE = nextE; nextE = t1;
                var t2 = activeN; activeN = nextN; nextN = t2;
            }
            // the pinned seats follow their hosts, which the sweeps may have moved
            foreach (int k in pinnedAt)
            {
                var (ei, i, h, hs) = streetSeats[k];
                float target = map.edges[h].YAt(hs);
                if (Mathf.Abs(target - map.edges[ei].stY[i]) <= SeatPinMaxDy) map.edges[ei].stY[i] = target;
            }
            // the ends take their nodes again
            int moved = 0;
            foreach (var e in map.edges)
            {
                int n = e.stY.Length;
                if (e.a != e.b) { e.stY[0] = map.nodeY[e.a]; e.stY[n - 1] = map.nodeY[e.b]; }
                var b0 = before[e.index];
                for (int i = 0; i < n; i++)
                {
                    float d = e.stY[i] - b0[i];
                    if (Mathf.Abs(d) > 0.01f) moved++;
                    if (d > maxRaise) maxRaise = d;
                    if (-d > maxLower) maxLower = -d;
                }
            }
            int violAfter = Residual(out int sagAfter);
            int frozen = 0;
            foreach (var hc in hits) if (hc != null) foreach (var c in hc) if (c >= FreezeAfter) frozen++;
            foreach (var c in pairHits) if (c >= FreezeAfter) frozen++;
            int softOff = 0;
            foreach (var (ei, i, h, hs) in streetSeats) if (Mathf.Abs(map.edges[ei].stY[i] - map.edges[h].YAt(hs)) > SoftSeatTol + 0.02f) softOff++;
            if (sweeps >= 800)
            {
                var worstE = new List<int>(); for (int i = 0; i < E; i++) if (late[i] > 0) worstE.Add(i);
                worstE.Sort((x, y) => late[y].CompareTo(late[x]));
                var sbd = new System.Text.StringBuilder(" UNSETTLED:");
                for (int k = 0; k < Mathf.Min(6, worstE.Count); k++)
                {
                    var e = map.edges[worstE[k]];
                    sbd.Append($" e{e.index} '{e.name}'{(e.link ? " L" : "")} cls{e.cls} len{e.length:0} n{e.stY.Length} x{late[e.index]} mob[");
                    for (int i = 0; i < e.stY.Length && i < 14; i++) sbd.Append(Mob(e, i));
                    sbd.Append("] y[");
                    for (int i = 0; i < e.stY.Length && i < 14; i++) sbd.Append(Get(e, i).ToString("0.00")).Append(' ');
                    sbd.Append($"] a{e.a}(deg{map.nodeEdges[e.a].Count}) b{e.b}(deg{map.nodeEdges[e.b].Count});");
                }
                for (int nd = 0; nd < N; nd++) if (lateNode[nd] > 20) { sbd.Append($" node{nd} x{lateNode[nd]} mob{nodeMob[nd]} pairs{nodePairs[nd]?.Count};"); if (sbd.Length > 3000) break; }
                debugUnsettled = sbd.ToString();
            }
            string r0 = round == 0 ? "" : VcurveReport + "; ";
            VcurveReport = r0 + debugUnsettled + $" round {round}: {violBefore} crests past their limit -> {violAfter} ({frozen} frozen cycling, {stuck} held by pins), {(SagLimitOn ? $"{sagBefore} sags past the comfort radius -> {sagAfter} ({sagStuck} held by pins, {sagMoves} projections), " : "sags OFF, ")}{planeHeld} junction-arm stations held on their junction's plane (up to {planeMove:0.00} m; {landReport}), {streetSeats.Count} street-branch stations seated ({pinnedSeats} pinned, {softOff} still off their host), {sweeps} sweeps, {moves} projections, {moved} stations moved > 1 cm (up to +{maxRaise:0.00} / -{maxLower:0.00} m), {clock.ElapsedMilliseconds} ms";
        }

        // ------------------------------------------------------------------
        //  TWIN DECKS (plan B1; DeckPairs): one structure, one height, one
        //  abutment line.
        // ------------------------------------------------------------------

        /// <summary>PSX_CITY_TWINHOLD=0 turns the twin-deck holds, the deck-end
        /// alignment and the land under a union's gap off (the TWIN report's
        /// before-numbers; never in a build).</summary>
        public static bool TwinHoldsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_TWINHOLD") != "0";
        /// <summary>A twin station further than this off its partner is left
        /// alone: two decks that far apart in height are a split level or a
        /// ramp climbing away, not one deck's two halves (a union ends there,
        /// plan A2). The humps of a skewed crossing put one carriageway's
        /// peak up to ~0.8 m over the other's (I-277 e2026/e2029).</summary>
        public const float TwinHoldMaxDyM = 1.0f;
        /// <summary>What the holds leave between twins after the curves (C12).</summary>
        public const float TwinHoldTolM = 0.02f;
        public static int TwinHoldMoves { get; private set; }
        public static int TwinHoldSkipped { get; private set; }
        public static int TwinHoldRounds { get; private set; }
        public static float TwinDyBeforeFinal { get; private set; }
        public static int TwinFinalRaised { get; private set; }
        public static float TwinFinalRaiseMax { get; private set; }
        /// <summary>The largest grade break the pointwise hold after the
        /// curves added at any station it touched or beside one: as a sag
        /// (grade out minus grade in, up) and as a crest (down; the higher of
        /// two crest-limited profiles adds none, bar the resampling of the
        /// twin at this edge's stations).</summary>
        public static float TwinFinalSagAdded { get; private set; }
        public static float TwinFinalCrestAdded { get; private set; }
        /// <summary>Raises the crest guard took back (some or all of).</summary>
        public static int TwinFinalClamped { get; private set; }
        /// <summary>The TWIN report's (e), measured at the end of the solve:
        /// the union twins' height difference every 2 m where both are decks
        /// by the facts and on structure (up to <see cref="TwinHoldMaxDyM"/>).</summary>
        public static float TwinDyP50 { get; private set; }
        public static float TwinDyP95 { get; private set; }
        public static float TwinDyMax { get; private set; }
        public static int TwinDySamples { get; private set; }

        /// <summary>The (e) numbers over the table as it stands (the TWIN
        /// report computes its own; this is the solve's copy, so a launch or
        /// budget log carries them too).</summary>
        static void MeasureTwinDy(CityMap map)
        {
            TwinDyP50 = TwinDyP95 = TwinDyMax = 0f; TwinDySamples = 0;
            if (map.deckPairs == null) return;
            var d = new List<float>(4096);
            foreach (var pr in map.deckPairs)
            {
                if (!pr.union || pr.solved) continue;
                var A = map.edges[pr.a]; var B = map.edges[pr.b];
                for (float s = pr.a0; s <= pr.a1 + 0.01f; s += 2f)
                {
                    if (!A.ElevatedAt(s)) continue;
                    float at = pr.ArcOnOther(pr.a, s);
                    if (at < 0f || !B.ElevatedAt(at) || !DeckPairs.DeckAt(pr.a, s) || !DeckPairs.DeckAt(pr.b, at)) continue;
                    float dy = Mathf.Abs(A.YAt(s) - B.YAt(at));
                    if (dy <= TwinHoldMaxDyM) d.Add(dy);
                }
            }
            if (d.Count == 0) return;
            d.Sort();
            float P(float q) => d[Mathf.Clamp(Mathf.CeilToInt(q * d.Count) - 1, 0, d.Count - 1)];
            TwinDyP50 = P(0.5f); TwinDyP95 = P(0.95f); TwinDyMax = d[d.Count - 1]; TwinDySamples = d.Count;
        }
        public static float TwinDyAfterCurves { get; private set; }
        static int TwinDyWorstPair = -1;
        public static int TwinAlignedPairs { get; private set; }
        public static int TwinAlignedStations { get; private set; }
        public static string TwinHoldReport { get; private set; } = "";

        /// <summary>
        /// Every union pair (DeckPairs) to one height: each station of one
        /// deck beside the other's deck rises to the other's height there,
        /// with RaiseHump's flat top and cones. Raises only, so it converges
        /// with every other raise; a seated station is its host's; a station
        /// more than <see cref="TwinHoldMaxDyM"/> off is left (a real split
        /// level). The number of stations raised more than a centimetre.
        /// </summary>
        static int HoldTwinDecks(CityMap map)
        {
            if (!TwinHoldsOn || map.deckPairs == null) return 0;
            int moves = 0;
            foreach (var pr in map.deckPairs)
            {
                if (!pr.union || pr.solved) continue;
                moves += HoldTwin(map, pr, pr.a, true) + HoldTwin(map, pr, pr.b, true);
            }
            return moves;
        }

        /// <summary>
        /// The twin's arc beside station arc <paramref name="s"/> of edge
        /// <paramref name="ei"/>: the pair's map inside its range, a
        /// projection a station beyond it (the range is where the census's 2 m
        /// samples saw both decks, from 1 m in; the station at the edge's end
        /// governs its first 10 m), -1 when the twin is not beside it.
        /// </summary>
        static float TwinArc(CityMap map, DeckPairs.Pair pr, int ei, float s)
        {
            if (s < pr.From(ei) - StationStep - 0.01f || s > pr.To(ei) + StationStep + 0.01f) return -1f;
            float at = pr.ArcOnOther(ei, s);
            if (at >= 0f) return at;
            var e = map.edges[ei]; var o = map.edges[pr.Other(ei)];
            var p = e.PointAt(s);
            ProjectOn(o, p, out at);
            return Vector2.Distance(o.PointAt(at), p) <= e.HalfMax + o.HalfMax + Mathf.Max(0f, pr.gap) + 6f ? at : -1f;
        }

        /// <summary>One deck's stations beside its twin, raised to the twin.
        /// In the cone loop (<paramref name="cones"/>): the stations inside
        /// the pair's range, with RaiseHump's cones. (A station past the range
        /// - the edge's end, a node - was tried on 2026-10-02: its cones ran
        /// through the node into the approaches and lifted 145 more stations
        /// over the 3.5 m margin.) After the curves, pointwise: the interior
        /// stations a step either side of the range and of the deck too (the
        /// station that ends a deck shapes its last 10 m), no cones, then the
        /// crest guard (FinalTwinHold).</summary>
        static int HoldTwin(CityMap map, DeckPairs.Pair pr, int ei, bool cones)
        {
            var e = map.edges[ei]; var o = map.edges[pr.Other(ei)];
            int moves = 0, n = e.stS.Length;
            for (int i = 0; i < n; i++)
            {
                float s = e.stS[i];
                if (e.SeatedAt(i)) continue;
                float at;
                if (cones)
                {
                    if (s < pr.From(ei) - 0.01f || s > pr.To(ei) + 0.01f || !DeckPairs.DeckAt(ei, s)) continue;
                    at = pr.ArcOnOther(ei, s);
                }
                else
                {
                    if (i == 0 || i == n - 1) continue;
                    if (!DeckPairs.DeckAt(ei, s) && !DeckPairs.DeckAt(ei, s - StationStep) && !DeckPairs.DeckAt(ei, s + StationStep)) continue;
                    at = TwinArc(map, pr, ei, s);
                }
                if (at < 0f || !DeckPairs.DeckAt(o.index, at)) continue;
                float target = o.YAt(at);
                if (e.stY[i] >= target - (cones ? 0.01f : 0.001f)) continue;
                if (target - e.stY[i] > TwinHoldMaxDyM) { if (cones) TwinHoldSkipped++; continue; }
                if (cones) RaiseHump(e, s, target);
                else
                {
                    TwinFinalRaiseMax = Mathf.Max(TwinFinalRaiseMax, target - e.stY[i]);
                    e.stY[i] = target;
                    TwinFinalRaised++;
                }
                moves++;
            }
            return moves;
        }

        /// <summary>The pointwise hold after the curves (see Solve), both ways
        /// round, until it settles (three passes at most), with the grade
        /// breaks it added measured.</summary>
        static void FinalTwinHold(CityMap map)
        {
            TwinFinalRaised = 0; TwinFinalRaiseMax = 0f; TwinFinalSagAdded = 0f; TwinFinalCrestAdded = 0f;
            if (!TwinHoldsOn || map.deckPairs == null) return;
            var before = new Dictionary<int, float[]>();
            foreach (var pr in map.deckPairs)
            {
                if (!pr.union || pr.solved) continue;
                foreach (int ei in new[] { pr.a, pr.b })
                    if (!before.ContainsKey(ei)) before[ei] = (float[])map.edges[ei].stY.Clone();
            }
            for (int pass = 0; pass < 4; pass++)
            {
                int moved = 0;
                foreach (var pr in map.deckPairs)
                {
                    if (!pr.union || pr.solved) continue;
                    moved += HoldTwin(map, pr, pr.a, false) + HoldTwin(map, pr, pr.b, false);
                }
                if (moved == 0) break;
            }
            // THE CREST GUARD. Raising a station can only sharpen the crest AT
            // that station (its neighbours' breaks turn toward a sag), and the
            // higher of two crest-limited profiles adds none - but where the
            // raise stops short of a crossing (an edge's end, a seated station,
            // the deck's end) it does: a plateau has corners. Every raised
            // station whose break is now past the curves' own limit (and worse
            // than before) comes back down to the limit, never below where the
            // curves left it, until none is: the curves' crest rule holds over
            // every twin, and what the guard keeps apart is the TWIN report's
            // residual.
            TwinFinalClamped = 0;
            for (int it = 0; it < 12; it++)
            {
                bool any = false;
                foreach (var kv in before)
                {
                    var e = map.edges[kv.Key]; var y0 = kv.Value; var y = e.stY;
                    float r = CrestR(e);
                    for (int i = 1; i + 1 < y.Length; i++)
                    {
                        if (y[i] <= y0[i] + 1e-5f) continue;
                        float h0 = Mathf.Max(0.01f, e.stS[i] - e.stS[i - 1]), h1 = Mathf.Max(0.01f, e.stS[i + 1] - e.stS[i]);
                        float lim = -0.5f * (h0 + h1) / r;
                        float b = (y[i + 1] - y[i]) / h1 - (y[i] - y[i - 1]) / h0;
                        float b0 = (y0[i + 1] - y0[i]) / h1 - (y0[i] - y0[i - 1]) / h0;
                        float want = Mathf.Min(lim, b0);
                        if (b >= want - 1e-5f) continue;
                        float yi = (y[i + 1] / h1 + y[i - 1] / h0 - want) / (1f / h1 + 1f / h0);
                        float ny = Mathf.Max(y0[i], Mathf.Min(y[i], yi));
                        if (ny < y[i] - 1e-6f) { y[i] = ny; any = true; TwinFinalClamped++; }
                    }
                }
                if (!any) break;
            }
            foreach (var kv in before)
            {
                var e = map.edges[kv.Key]; var y0 = kv.Value; var y = e.stY;
                for (int i = 1; i + 1 < y.Length; i++)
                {
                    if (y[i - 1] == y0[i - 1] && y[i] == y0[i] && y[i + 1] == y0[i + 1]) continue;
                    float h0 = Mathf.Max(0.01f, e.stS[i] - e.stS[i - 1]), h1 = Mathf.Max(0.01f, e.stS[i + 1] - e.stS[i]);
                    float b = (y[i + 1] - y[i]) / h1 - (y[i] - y[i - 1]) / h0;
                    float b0 = (y0[i + 1] - y0[i]) / h1 - (y0[i] - y0[i - 1]) / h0;
                    TwinFinalSagAdded = Mathf.Max(TwinFinalSagAdded, b - b0);
                    TwinFinalCrestAdded = Mathf.Max(TwinFinalCrestAdded, b0 - b);
                }
            }
        }

        /// <summary>
        /// ONE STREET'S HALVES AT ONE HEIGHT (owner, 2026-10-25: "I just
        /// crashed into the same West Trade Street median that was supposed
        /// to be removed. It was just shortened and made partially
        /// invisible"). West Trade's two one-way carriageways run with their
        /// paved edges a quarter to one metre apart by the I-77 underpass, and
        /// each was solved on its own: up to 0.22 m apart in height, so the
        /// strip between them was a kerb-high step inside half a metre - drawn
        /// as a thin grass strip, met as a wall by a low car. (The 2026-10-24
        /// fix took the rail off that strip; the step stayed. No lane audit
        /// saw it: it is in no lane.) Now wherever a street's two halves - the
        /// same name, both one-way the opposite ways, not a barriered freeway,
        /// on the ground - run with their ribbons within
        /// <see cref="StreetHalvesGapM"/>, each interior station of the lower
        /// rises to the higher's height beside it (raises only, so it settles;
        /// never an end station, which is a node's; never a seated one; never
        /// more than <see cref="StreetHalvesMaxDyM"/>, which is a real split
        /// level; tapered to nothing over <see cref="StreetHalvesTaperM"/> from
        /// either end, so a junction's approach keeps its grade). Pointwise
        /// after the curves, like the decks' final hold. West Trade by the
        /// I-77 underpass: the worst 0.5 m step across the strip 0.22 -> 0.04 m.
        /// </summary>
        public const float StreetHalvesGapM = 1.5f, StreetHalvesMaxDyM = 0.5f, StreetHalvesTaperM = 25f;
        public static int StreetHalvesRaised { get; private set; }
        public static float StreetHalvesRaiseMax { get; private set; }
        /// <summary>PSX_CITY_HALVES=0: the hold off (the before picture).</summary>
        public static bool StreetHalvesOn = System.Environment.GetEnvironmentVariable("PSX_CITY_HALVES") != "0";
        static void HoldStreetHalves(CityMap map)
        {
            StreetHalvesRaised = 0; StreetHalvesRaiseMax = 0f;
            if (!StreetHalvesOn) return;
            var byName = new Dictionary<string, List<CityMap.Edge>>();
            foreach (var e in map.edges)
            {
                if (!e.oneway || e.link || e.bridge || e.tunnel || e.a == e.b || string.IsNullOrEmpty(e.name)
                    || e.stS == null || e.stS.Length < 3 || CityMeshes.Barriered(e)) continue;
                if (!byName.TryGetValue(e.name, out var l)) byName[e.name] = l = new List<CityMap.Edge>();
                l.Add(e);
            }
            for (int pass = 0; pass < 3; pass++)
            {
                int moved = 0;
                foreach (var l in byName.Values)
                {
                    if (l.Count < 2) continue;
                    foreach (var e in l)
                        for (int i = 1; i + 1 < e.stS.Length; i++)
                        {
                            if (e.SeatedAt(i) || DeckPairs.DeckAt(e.index, e.stS[i])) continue;
                            float s = e.stS[i];
                            var p = e.PointAt(s);
                            var t = e.TangentAt(s);
                            float best = float.MaxValue, target = 0f;
                            foreach (var o in l)
                            {
                                if (o == e) continue;
                                ProjectOn(o, p, out float at);
                                if (at <= 0.01f || at >= o.length - 0.01f) continue;   // past its end: not beside it
                                float d = Vector2.Distance(p, o.PointAt(at));
                                if (d > e.HalfMax + o.HalfMax + StreetHalvesGapM || d >= best) continue;
                                if (Vector2.Dot(t, o.TangentAt(at)) > -0.5f * t.magnitude * o.TangentAt(at).magnitude) continue;
                                best = d; target = o.YAt(at);
                            }
                            if (best == float.MaxValue) continue;
                            float dy = target - e.stY[i];
                            if (dy <= 0.001f || dy > StreetHalvesMaxDyM) continue;
                            // tapered to nothing at the edge's ends: a junction's
                            // approach keeps its own grade (a raise right beside a
                            // node would be a hump in front of it)
                            float allow = StreetHalvesMaxDyM * Mathf.Clamp01(Mathf.Min(s, e.length - s) / StreetHalvesTaperM);
                            float up = Mathf.Min(dy, allow);
                            if (up <= 0.001f) continue;
                            e.stY[i] += up;
                            if (pass == 0) StreetHalvesRaised++;
                            StreetHalvesRaiseMax = Mathf.Max(StreetHalvesRaiseMax, up);
                            moved++;
                        }
                }
                if (moved == 0) break;
            }
        }

        /// <summary>
        /// A FREEWAY'S TWO CARRIAGEWAYS AT ONE HEIGHT ACROSS A NARROW MEDIAN
        /// (REAL HEIGHTS round 4; the owner on the live Uptown Loop: "This is
        /// not how medians work. They don't just start and stop. Go up and down
        /// allowing cars to drive into oncoming traffic", and the I-277 median
        /// rising over and dipping under the carriageway beside it). Each
        /// carriageway reads its own 3DEP cross-section; the export pulls a pair
        /// to within 1.2% of its gap but leaves a pair more than a metre past
        /// that as "two levels", and the curves round each on its own chain. On
        /// a narrow median that is one road: the shared Jersey (GroundTwinRuns,
        /// dy &lt;= 1 m) dropped out where they parted and each carriageway stood
        /// its own wall, or the one wall stood high over one side and low over
        /// the other. So, on the ground, wherever a barriered one-way
        /// carriageway has its opposing twin (same name, the other way) with
        /// the inner edges at most <see cref="GroundTwinGapM"/> apart and no
        /// more than <see cref="GroundTwinMaxDyM"/> off, the two meet at one
        /// height there (pointwise after the curves, like the decks' final hold;
        /// the drawn profile rounds what it leaves).
        ///
        /// Round 6 (still OFF by default - PSX_CITY_GROUND_TWINS=1; the gates, CHARLOTTE.md round 6):
        /// - the move is ONE smooth function along each carriageway's CHAIN
        ///   (its pieces through two-arm nodes): smoothed +-GroundTwinSmoothM over
        ///   the chain's arc, so a node between two pieces moves with both and
        ///   no piece's end steps against the next (round 5's node joints);
        /// - nothing in a carriageway's MERGE/DIVERGE ZONE moves on its own: where
        ///   it runs beside another road as a branch (a carriageway merging onto
        ///   US 74, a ramp's seat) it keeps its height and follows its host
        ///   (round 5's 0.15 m lane step at I-277 e2321 s 43: the hold moved the
        ///   merge carriageway, not US 74, and the clip seam stepped);
        /// - where one side keeps its height the other takes the whole difference
        ///   (each side's share by the other's freedom there);
        /// - every ease is at most ~0.5% of grade: a move eases in from a kept
        ///   station over GroundTwinTaperPerM x the move (GroundTwinTaperM ..
        ///   GroundTwinTaperMaxM), and a ramp following its host eases the host's
        ///   move off past its seat over GroundTwinFollowPerM x the move
        ///   (GroundTwinSeatFadeM .. GroundTwinFollowMaxM, never past a junction),
        ///   through two-arm nodes (round 5's 30 m smoothstep was a 1.5-3.8%
        ///   kink on the ramps: census ramp +61 breaks over 0.5%).
        /// </summary>
        public const float GroundTwinGapM = 9.5f, GroundTwinMaxDyM = 1.0f, GroundTwinTaperM = 40f, GroundTwinSmoothM = 25f, GroundTwinSeatFadeM = 30f;
        /// <summary>(round 6) The eases' length per metre moved, and their longest.</summary>
        public const float GroundTwinTaperPerM = 400f, GroundTwinTaperMaxM = 250f, GroundTwinFollowPerM = 250f, GroundTwinFollowMaxM = 160f;
        /// <summary>(round 5) No hold within this of a junction node (the junction plane's
        /// landing reach), easing in over the next <see cref="GroundTwinJunctionTaperM"/>: the hold's
        /// moves beside the at-grade junctions of the divided expressways were the census's new
        /// "no curve here" breaks (Johnston Rd, Independence Blvd, Albemarle Rd).</summary>
        public const float GroundTwinJunctionClearM = 20f, GroundTwinJunctionTaperM = 60f;
        /// <summary>(round 5) The hold is the freeways' (class 5): PSX_CITY_GROUND_TWINS_CLS4=1 adds the
        /// one-way class-4 carriageways (expressways with at-grade junctions).</summary>
        public static bool GroundTwinsCls4 = System.Environment.GetEnvironmentVariable("PSX_CITY_GROUND_TWINS_CLS4") == "1";
        /// <summary>OFF by default until the gates pass (round 4/5/6; PSX_CITY_GROUND_TWINS=1 switches it on).</summary>
        public static bool GroundTwinsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_GROUND_TWINS") == "1";
        /// <summary>Round 6: a held host keeps its height under the branches seated on it
        /// (PSX_CITY_TWIN_HOSTKEEP=0: it moves and they follow - the census's ramps paid).</summary>
        public static bool GroundTwinHostKeep = System.Environment.GetEnvironmentVariable("PSX_CITY_TWIN_HOSTKEEP") == "1";
        public static string GroundTwinReport { get; private set; } = "";
        public static string GroundTwinDyReport { get; private set; } = "";
        /// <summary>(round 7) The hold's stations at the owner's spots still over 5 cm, and what keeps each side.</summary>
        public static string GroundTwinSpotDiag { get; private set; } = "";
        /// <summary>The owner's spots (round 6 median-step gate): the twin |dy| within
        /// <see cref="GroundTwinSpotR"/> of each, before -> after.</summary>
        static readonly (string name, Vector2 p)[] GroundTwinSpots =
        {
            ("uptown 1'06\" I-277 at the US 74 merge", new Vector2(-1352f, 3929f)),
            ("uptown 3'06\" I-277 by I-77", new Vector2(-3773f, 4455f)),
            ("uptown 4'06\" I-77", new Vector2(-3877f, 4960f)),
            // (round 7) the owner's frames placed from their minimaps (north-up): stopped by the e2029 deck, and on I-77 by e15241
            ("uptown 2'57\"-3'17\" I-277 at e2029", new Vector2(-3890f, 4461f)),
            ("uptown 4'06\" I-77 at e1885", new Vector2(-3845f, 5085f)),
        };
        const float GroundTwinSpotR = 150f;
        static void HoldGroundTwins(CityMap map)
        {
            GroundTwinReport = "ground twins OFF";
            var byName = new Dictionary<string, List<CityMap.Edge>>();
            foreach (var e in map.edges)
            {
                if (!e.oneway || e.link || e.tunnel || e.a == e.b || string.IsNullOrEmpty(e.name) || (e.cls < 5 && !GroundTwinsCls4)
                    || e.stS == null || e.stS.Length < 2 || !CityMeshes.Barriered(e)) continue;
                if (!byName.TryGetValue(e.name, out var l)) byName[e.name] = l = new List<CityMap.Edge>();
                l.Add(e);
            }
            var hold = new HashSet<int>();
            foreach (var l in byName.Values)
                if (l.Count >= 2) foreach (var e in l) if (!e.bridge) hold.Add(e.index);
            // the twin beside a plan point of e (its arc, or -1): the segment grid
            // around the point, each segment projected on alone (a whole-edge
            // projection over every same-name piece cost the solve 80 s)
            var segs = new HashSet<int>();
            CityMap.Edge TwinOf(CityMap.Edge e, Vector2 p, Vector2 t, out float at)
            {
                at = -1f; CityMap.Edge bo = null; float best = float.MaxValue;
                float r = e.HalfMax + GroundTwinGapM + 14f;
                segs.Clear();
                map.EdgeSegsInRect(p - Vector2.one * r, p + Vector2.one * r, segs);
                var tn = t.normalized;
                foreach (int seg in segs)
                {
                    var o = map.edges[seg >> 12];
                    if (o == e || o.bridge || o.name != e.name || !o.oneway || o.link || !CityMeshes.Barriered(o)) continue;
                    int si = seg & 0xFFF;
                    if (si + 1 >= o.pts.Length) continue;
                    Vector2 a0 = o.pts[si], dseg = o.pts[si + 1] - a0;
                    float L2 = dseg.sqrMagnitude;
                    if (L2 < 1e-8f) continue;
                    float L = Mathf.Sqrt(L2);
                    var dir = dseg / L;
                    if (Vector2.Dot(tn, dir) > -0.8f) continue;
                    float along = Vector2.Dot(p - a0, dir);
                    if (along < -0.5f || along > L + 0.5f) continue;
                    float tcl = Mathf.Clamp(along, 0f, L);
                    float a = o.s[si] + tcl;
                    if (a <= 0.01f || a >= o.length - 0.01f) continue;
                    float d = Vector2.Distance(p, a0 + dir * tcl);
                    if (d - e.HalfMax - o.HalfMax > GroundTwinGapM || d >= best) continue;
                    if (DeckPairs.DeckAt(o.index, a)) continue;
                    best = d; bo = o; at = a;
                }
                return bo;
            }
            bool Junction(int n) => map.nodeEdges[n].Count != 2;
            // THE MEDIAN-STEP GATE: the pairs' height difference beside each other
            // (every interior ground station against its twin), per road and at
            // the owner's spots
            Dictionary<string, List<float>> Measure(float[] spotMax)
            {
                var by = new Dictionary<string, List<float>>();
                foreach (var kv in byName)
                {
                    if (kv.Value.Count < 2) continue;
                    var d = new List<float>(1024);
                    foreach (var e in kv.Value)
                    {
                        if (e.bridge) continue;
                        for (int i = 1; i + 1 < e.stS.Length; i++)
                        {
                            if (DeckPairs.DeckAt(e.index, e.stS[i])) continue;
                            var p = e.PointAt(e.stS[i]);
                            var o = TwinOf(e, p, e.TangentAt(e.stS[i]), out float at);
                            if (o == null) continue;
                            float dy = Mathf.Abs(o.YAt(at) - e.stY[i]);
                            d.Add(dy);
                            for (int k = 0; k < GroundTwinSpots.Length; k++)
                                if ((p - GroundTwinSpots[k].p).sqrMagnitude < GroundTwinSpotR * GroundTwinSpotR && dy <= GroundTwinMaxDyM)
                                    spotMax[k] = Mathf.Max(spotMax[k], dy);
                        }
                    }
                    if (d.Count > 0) { d.Sort(); by[kv.Key] = d; }
                }
                return by;
            }
            float P95(List<float> d) => d.Count == 0 ? 0f : d[Mathf.Min(d.Count - 1, (int)(0.95f * d.Count))];
            var spotBefore = new float[GroundTwinSpots.Length];
            var before = Measure(spotBefore);
            string DyReport(Dictionary<string, List<float>> b, Dictionary<string, List<float>> a, float[] sb, float[] sa)
            {
                var all0 = new List<float>(); var all1 = new List<float>();
                foreach (var l in b.Values) all0.AddRange(l);
                if (a != null) foreach (var l in a.Values) all1.AddRange(l);
                all0.Sort(); all1.Sort();
                var sbd = new System.Text.StringBuilder();
                sbd.Append($"narrow-median twins beside each other ({all0.Count} stations): |dy| p95 {P95(all0):0.00} / max {(all0.Count > 0 ? all0[all0.Count - 1] : 0f):0.00} m");
                if (a != null) sbd.Append($" -> p95 {P95(all1):0.00} / max {(all1.Count > 0 ? all1[all1.Count - 1] : 0f):0.00} m");
                sbd.Append("; MEDIAN STEP per road (|dy| p95 / max of those <= 1 m / stations over 5 cm");
                sbd.Append(a != null ? ", before -> after):" : "):");
                var names = new List<string>(b.Keys);
                names.Sort((x, y) => b[y].Count.CompareTo(b[x].Count));
                string Row(List<float> d)
                {
                    float mx = 0f; int over = 0;
                    foreach (float v in d) { if (v <= GroundTwinMaxDyM) mx = Mathf.Max(mx, v); if (v > 0.05f) over++; }
                    return $"{P95(d):0.00}/{mx:0.00}/{over}";
                }
                int shown = 0;
                foreach (var nm in names)
                {
                    if (b[nm].Count < 40 || shown++ >= 12) continue;
                    sbd.Append($" '{nm}' ({b[nm].Count}) {Row(b[nm])}");
                    if (a != null && a.TryGetValue(nm, out var an)) sbd.Append($" -> {Row(an)}");
                    sbd.Append(';');
                }
                sbd.Append(" spots (max |dy| <= 1 m within " + GroundTwinSpotR.ToString("0") + " m):");
                for (int k = 0; k < GroundTwinSpots.Length; k++)
                    sbd.Append($" {GroundTwinSpots[k].name} {sb[k]:0.00}" + (sa != null ? $" -> {sa[k]:0.00} m;" : " m;"));
                return sbd.ToString();
            }
            if (!GroundTwinsOn)
            {
                GroundTwinDyReport = DyReport(before, null, spotBefore, null);
                GroundTwinReport = "ground twins OFF (PSX_CITY_GROUND_TWINS=0); " + GroundTwinDyReport;
                return;
            }

            // ---- MERGE / DIVERGE ZONES: a held carriageway's stations where it
            // runs beside another road as its branch (a ramp's seat, a street
            // branch's gore - the clip zone is inside it) and the station either
            // side (the spans the clip shapes) keep their height; they follow the host
            var zoneKeep = new Dictionary<int, bool[]>();
            void MarkZone(int ei, int st)
            {
                if (!hold.Contains(ei)) return;
                var e = map.edges[ei];
                if (st < 0 || st >= e.stS.Length) return;
                if (!zoneKeep.TryGetValue(ei, out var z)) zoneKeep[ei] = z = new bool[e.stS.Length];
                z[st] = true;
            }
            foreach (var (ei, st, h, hs) in seated) if (h >= 0) MarkZone(ei, st);
            foreach (var (ei, st, h, hs) in streetSeats) if (h >= 0) MarkZone(ei, st);
            // ...and a held HOST keeps its height under every branch seated on it
            // (the stations either side of the seat's arc): the ramps never follow
            // a move (round 6 measured the follow: census ramp +47 breaks over 0.5%,
            // node joints 10 -> 15, six climb-out launches at the seats' ends); the
            // twin across takes the whole difference there instead
            void MarkHost(int h, float hs)
            {
                if (h < 0 || !hold.Contains(h)) return;
                var H = map.edges[h];
                int j = 0; while (j + 2 < H.stS.Length && H.stS[j + 1] <= hs) j++;
                for (int q = j - 1; q <= j + 2; q++) MarkZone(h, q);
            }
            if (GroundTwinHostKeep)
            {
                foreach (var (ei, st, h, hs) in seated) MarkHost(h, hs);
                foreach (var (ei, st, h, hs) in streetSeats) MarkHost(h, hs);
            }
            int zoneStations = 0;
            var zoneKeys = new List<int>(zoneKeep.Keys);
            foreach (int ei in zoneKeys)
            {
                var z = zoneKeep[ei]; var g = (bool[])z.Clone();
                for (int i = 0; i < z.Length; i++)
                    if (z[i]) { if (i > 0) g[i - 1] = true; if (i + 1 < z.Length) g[i + 1] = true; }
                foreach (bool b in g) if (b) zoneStations++;
                zoneKeep[ei] = g;
            }
            // a station this hold never moves
            bool Kept(CityMap.Edge o, int j) =>
                o.SeatedAt(j) || DeckPairs.DeckAt(o.index, o.stS[j])
                || (j == 0 && Junction(o.a)) || (j == o.stS.Length - 1 && Junction(o.b))
                || (zoneKeep.TryGetValue(o.index, out var zk) && zk[j]);

            // ---- THE CHAINS: each carriageway's held pieces through two-arm nodes, in travel order
            CityMap.Edge Step(CityMap.Edge e, bool fwd)
            {
                int n = fwd ? e.b : e.a;
                if (Junction(n)) return null;
                foreach (int oi in map.nodeEdges[n])
                {
                    if (oi == e.index || !hold.Contains(oi)) continue;
                    var o = map.edges[oi];
                    if (fwd ? o.a == n : o.b == n) return o;
                }
                return null;
            }
            var chains = new List<List<CityMap.Edge>>();
            var chained = new HashSet<int>();
            for (int ei = 0; ei < map.edges.Length; ei++)
            {
                if (!hold.Contains(ei) || chained.Contains(ei)) continue;
                var s0 = map.edges[ei];
                var back = new HashSet<int> { ei };
                for (var p = Step(s0, false); p != null && !chained.Contains(p.index) && back.Add(p.index); p = Step(s0, false)) s0 = p;
                var ch = new List<CityMap.Edge>();
                for (var c = s0; c != null && chained.Add(c.index); c = Step(c, true)) ch.Add(c);
                if (ch.Count > 0) chains.Add(ch);
            }
            // per chain: its stations along one arc u, the distance to the nearest
            // kept station (the chain's ends are kept), and the junction ease
            var chU = new List<float[]>(); var chE = new List<CityMap.Edge[]>(); var chI = new List<int[]>();
            var chPin = new List<float[]>(); var chJw = new List<float[]>();
            var free = new Dictionary<int, float[]>();
            foreach (var ch in chains)
            {
                var us = new List<float>(); var es = new List<CityMap.Edge>(); var ix = new List<int>();
                float u0 = 0f;
                foreach (var e in ch)
                {
                    for (int i = 0; i < e.stS.Length; i++) { us.Add(u0 + e.stS[i]); es.Add(e); ix.Add(i); }
                    u0 += e.length;
                }
                int K = us.Count;
                var pin = new float[K]; var jw = new float[K];
                float run = float.MaxValue;
                for (int k = 0; k < K; k++)
                {
                    bool kept = k == 0 || k == K - 1 || Kept(es[k], ix[k]);
                    if (kept) run = 0f; else if (run < float.MaxValue) run += us[k] - us[k - 1];
                    pin[k] = run;
                }
                run = float.MaxValue;
                for (int k = K - 1; k >= 0; k--)
                {
                    bool kept = k == 0 || k == K - 1 || Kept(es[k], ix[k]);
                    if (kept) run = 0f; else if (run < float.MaxValue) run += us[k + 1] - us[k];
                    pin[k] = Mathf.Min(pin[k], run);
                }
                bool j0 = Junction(ch[0].a), j1 = Junction(ch[ch.Count - 1].b);
                for (int k = 0; k < K; k++)
                {
                    float sj = float.MaxValue;
                    if (j0) sj = us[k];
                    if (j1) sj = Mathf.Min(sj, u0 - us[k]);
                    float wj = Mathf.Clamp01((sj - GroundTwinJunctionClearM) / GroundTwinJunctionTaperM);
                    jw[k] = wj * wj * (3f - 2f * wj);
                    float wp = Mathf.Clamp01(pin[k] / GroundTwinTaperM);
                    if (!free.TryGetValue(es[k].index, out var fa)) free[es[k].index] = fa = new float[es[k].stS.Length];
                    fa[ix[k]] = jw[k] * wp * wp * (3f - 2f * wp);
                }
                chU.Add(us.ToArray()); chE.Add(es.ToArray()); chI.Add(ix.ToArray()); chPin.Add(pin); chJw.Add(jw);
            }
            // how free a held carriageway is to move at an arc (0 where it keeps its height)
            float FreedomAt(CityMap.Edge o, float at)
            {
                if (!free.TryGetValue(o.index, out var fa)) return 0f;
                int j = 0; while (j + 2 < o.stS.Length && o.stS[j + 1] <= at) j++;
                float u = Mathf.Clamp01((at - o.stS[j]) / Mathf.Max(1e-3f, o.stS[j + 1] - o.stS[j]));
                return Mathf.Lerp(fa[j], fa[j + 1], u);
            }

            var delta = new Dictionary<int, float[]>();
            int moved = 0, left = 0, nodes = 0; float maxMove = 0f, worstLeft = 0f;
            var movedSt = new HashSet<long>();
            for (int pass = 0; pass < 3; pass++)
            {
                // targets from one snapshot, then applied
                var plan = new List<(CityMap.Edge e, int i, float d)>();
                for (int c = 0; c < chains.Count; c++)
                {
                    var us = chU[c]; var es = chE[c]; var ix = chI[c]; var pin = chPin[c]; var jw = chJw[c];
                    int K = us.Length;
                    var raw = new float[K]; bool any = false;
                    for (int k = 0; k < K; k++)
                    {
                        if (pin[k] <= 0f || jw[k] <= 0f) continue;
                        var e = es[k]; float s = e.stS[ix[k]];
                        var o = TwinOf(e, e.PointAt(s), e.TangentAt(s), out float at);
                        if (o == null) continue;
                        float dy = o.YAt(at) - e.stY[ix[k]];
                        if (Mathf.Abs(dy) > GroundTwinMaxDyM) { if (pass == 0) { left++; worstLeft = Mathf.Max(worstLeft, Mathf.Abs(dy)); } continue; }
                        // this side's share: half where the twin moves too, all of it where the twin keeps its height
                        raw[k] = dy * (1f - 0.5f * FreedomAt(o, at));
                        if (Mathf.Abs(raw[k]) >= 0.002f) any = true;
                    }
                    if (!any) continue;
                    // smoothed along the chain (a triangle +-GroundTwinSmoothM over its arc,
                    // the stations with no twin or kept counting as no move), eased in
                    // from every kept station by the size of the move and from a junction
                    int lo = 0;
                    for (int k = 0; k < K; k++)
                    {
                        if (pin[k] <= 0f || jw[k] <= 0f) continue;
                        while (us[lo] < us[k] - GroundTwinSmoothM) lo++;
                        float sw = 0f, sv = 0f;
                        for (int j = lo; j < K && us[j] < us[k] + GroundTwinSmoothM; j++)
                        {
                            float w = 1f - Mathf.Abs(us[j] - us[k]) / GroundTwinSmoothM;
                            sw += w; sv += w * raw[j];
                        }
                        float ds = sw > 0f ? sv / sw : 0f;
                        float Lt = Mathf.Clamp(GroundTwinTaperPerM * Mathf.Abs(ds), GroundTwinTaperM, GroundTwinTaperMaxM);
                        float wp = Mathf.Clamp01(pin[k] / Lt);
                        ds *= wp * wp * (3f - 2f * wp) * jw[k];
                        if (Mathf.Abs(ds) >= 0.002f) plan.Add((es[k], ix[k], ds));
                    }
                }
                if (plan.Count == 0) break;
                foreach (var (e, i, d) in plan)
                {
                    e.stY[i] += d;
                    if (!delta.TryGetValue(e.index, out var da)) delta[e.index] = da = new float[e.stS.Length];
                    da[i] += d;
                    maxMove = Mathf.Max(maxMove, Mathf.Abs(da[i]));
                    if (movedSt.Add(((long)e.index << 16) | (uint)i)) moved++;
                }
                // a node between two pieces of a chain: both ends took the same move (one arc)
                foreach (var ch in chains)
                    for (int c = 1; c < ch.Count; c++)
                    {
                        var A = ch[c - 1]; var B = ch[c];
                        int node = B.a, ka = A.stY.Length - 1;
                        if (Mathf.Abs(map.nodeY[node] - 0.5f * (A.stY[ka] + B.stY[0])) < 1e-4f) continue;
                        map.nodeY[node] = 0.5f * (A.stY[ka] + B.stY[0]);
                        if (pass == 0) nodes++;
                    }
            }
            // ---- the ramps and branches seated on a moved carriageway move with it:
            // each seated station takes its host's move; the branch's other stations
            // ease it off from the nearest seated one over GroundTwinFollowPerM x the
            // move, never reaching a junction, on through two-arm nodes
            int seatsMoved = 0;
            var branchD = new Dictionary<int, float[]>();
            var branchSeat = new Dictionary<int, bool[]>();
            // a branch with any seat on a moved host: EVERY seated station of it is
            // pinned to its own host's move - 0 on a host that did not move (round 6:
            // a seated station on an unmoved host piece took its neighbour's fade and
            // left its host, a 20% break at e1338's climb-out)
            var touched = new HashSet<int>();
            foreach (var (ei, st, h, hs) in seated) if (h >= 0 && delta.ContainsKey(h)) touched.Add(ei);
            foreach (var (ei, st, h, hs) in streetSeats) if (h >= 0 && delta.ContainsKey(h)) touched.Add(ei);
            void Follow(List<(int edge, int st, int host, float hostS)> list)
            {
                foreach (var (ei, st, h, hs) in list)
                {
                    if (h < 0 || !touched.Contains(ei)) continue;
                    var H = map.edges[h];
                    if (H.stS.Length < 2) continue;
                    var be = map.edges[ei];
                    if (st < 0 || st >= be.stY.Length) continue;
                    int j = 0; while (j + 2 < H.stS.Length && H.stS[j + 1] <= hs) j++;
                    float u = Mathf.Clamp01((hs - H.stS[j]) / Mathf.Max(1e-3f, H.stS[j + 1] - H.stS[j]));
                    float d = delta.TryGetValue(h, out var da) ? Mathf.Lerp(da[j], da[j + 1], u) : 0f;
                    if (!branchD.TryGetValue(ei, out var bd)) { branchD[ei] = bd = new float[be.stS.Length]; branchSeat[ei] = new bool[be.stS.Length]; }
                    bd[st] = d; branchSeat[ei][st] = true;
                }
            }
            Follow(seated); Follow(streetSeats);
            // the arm beyond a two-arm node (null at a junction, a dead end, a held
            // carriageway or another following branch: the ease stops there)
            CityMap.Edge Beyond(CityMap.Edge cur, int nd)
            {
                if (Junction(nd)) return null;
                foreach (int oi in map.nodeEdges[nd])
                {
                    if (oi == cur.index) continue;
                    var nx = map.edges[oi];
                    if (nx.a == nx.b || hold.Contains(oi) || branchD.ContainsKey(oi)) return null;
                    return nx;
                }
                return null;
            }
            // the length the ease has from a branch arc toward one end before a
            // junction (or anything it may not move)
            float Reach(CityMap.Edge be, float s, bool up, float max)
            {
                float dist = up ? be.length - s : s;
                var cur = be; int nd = up ? be.b : be.a;
                for (int guard = 0; guard < 8 && dist < max; guard++)
                {
                    var nx = Beyond(cur, nd);
                    if (nx == null) return dist;
                    bool fromA = nx.a == nd;
                    dist += nx.length; nd = fromA ? nx.b : nx.a; cur = nx;
                }
                return Mathf.Max(dist, max);
            }
            var fadeOn = new List<(CityMap.Edge be, bool up, float dist0, float d0, float L)>();
            foreach (var kv in branchD)
            {
                var be = map.edges[kv.Key]; var bd = kv.Value; var bs = branchSeat[kv.Key];
                int n = bd.Length;
                var add = new float[n];
                for (int i = 0; i < n; i++)
                {
                    float d = bd[i];
                    if (!bs[i])
                    {
                        float bestDist = float.MaxValue; d = 0f; int kb = -1;
                        for (int k = 0; k < n; k++)
                        {
                            if (!bs[k]) continue;
                            float dist = Mathf.Abs(be.stS[k] - be.stS[i]);
                            if (dist < bestDist) { bestDist = dist; d = bd[k]; kb = k; }
                        }
                        if (kb < 0) continue;
                        bool up = i > kb;
                        float L = Mathf.Clamp(GroundTwinFollowPerM * Mathf.Abs(d), GroundTwinSeatFadeM, GroundTwinFollowMaxM);
                        // ...ending clear of the junction's fan beyond (the curves round
                        // nothing there: "no curve here" breaks at e162's far end)
                        float reach = Reach(be, be.stS[kb], up, L + GroundTwinJunctionClearM);
                        L = Mathf.Min(L, reach < L + GroundTwinJunctionClearM ? Mathf.Max(0.5f * reach, reach - GroundTwinJunctionClearM) : L);
                        if (bestDist >= L) continue;
                        float x = 1f - bestDist / L;
                        // the ease goes on past this edge's end (a two-arm node)
                        if ((i == 0 || i == n - 1) && Mathf.Abs(d) >= 0.002f) fadeOn.Add((be, up, bestDist, d, L));
                        d *= x * x * (3f - 2f * x);
                    }
                    add[i] = d;
                }
                for (int i = 0; i < n; i++)
                {
                    if (Mathf.Abs(add[i]) < 0.002f) continue;
                    be.stY[i] += add[i];
                    seatsMoved++;
                }
            }
            foreach (var (be, up, dist0, d0, L) in fadeOn)
            {
                var cur = be; int nd = up ? be.b : be.a; float dist = dist0;
                for (int guard = 0; guard < 8 && dist < L; guard++)
                {
                    var nx = Beyond(cur, nd);
                    if (nx == null) break;
                    float t0 = 1f - dist / L;
                    map.nodeY[nd] += d0 * t0 * t0 * (3f - 2f * t0);
                    bool fromA = nx.a == nd;
                    for (int j = 0; j < nx.stS.Length; j++)
                    {
                        float x = dist + (fromA ? nx.stS[j] : nx.length - nx.stS[j]);
                        if (x >= L) continue;
                        float t = 1f - x / L;
                        nx.stY[j] += d0 * t * t * (3f - 2f * t);
                        seatsMoved++;
                    }
                    nodes++;
                    dist += nx.length; nd = fromA ? nx.b : nx.a; cur = nx;
                }
            }
            var spotAfter = new float[GroundTwinSpots.Length];
            var after = Measure(spotAfter);
            GroundTwinDyReport = DyReport(before, after, spotBefore, spotAfter);
            // (round 7) WHY a spot keeps its step: every measured station within an
            // owner's spot still over 5 cm after the hold, and what keeps each side
            string Why(CityMap.Edge o, int j)
            {
                if (!hold.Contains(o.index)) return "not held";
                var w = new System.Text.StringBuilder();
                if (o.SeatedAt(j)) w.Append("seated ");
                if (DeckPairs.DeckAt(o.index, o.stS[j])) w.Append("deck ");
                if (j == 0 && Junction(o.a)) w.Append("junction-a ");
                if (j == o.stS.Length - 1 && Junction(o.b)) w.Append("junction-b ");
                if (zoneKeep.TryGetValue(o.index, out var zk) && zk[j]) w.Append("zone ");
                w.Append($"free {(free.TryGetValue(o.index, out var fa) ? fa[j] : -1f):0.00} moved {(delta.TryGetValue(o.index, out var da) ? da[j] : 0f):+0.00;-0.00}");
                return w.ToString();
            }
            var diag = new System.Text.StringBuilder();
            foreach (var kv in byName)
            {
                if (kv.Value.Count < 2) continue;
                foreach (var e in kv.Value)
                {
                    if (e.bridge) continue;
                    for (int i = 1; i + 1 < e.stS.Length; i++)
                    {
                        if (DeckPairs.DeckAt(e.index, e.stS[i])) continue;
                        var p = e.PointAt(e.stS[i]);
                        int sk = -1;
                        for (int k = 0; k < GroundTwinSpots.Length; k++)
                            if ((p - GroundTwinSpots[k].p).sqrMagnitude < GroundTwinSpotR * GroundTwinSpotR) sk = k;
                        if (sk < 0) continue;
                        var o = TwinOf(e, p, e.TangentAt(e.stS[i]), out float at);
                        if (o == null) continue;
                        float dy = o.YAt(at) - e.stY[i];
                        if (Mathf.Abs(dy) <= 0.05f) continue;
                        int j = 0; while (j + 2 < o.stS.Length && o.stS[j + 1] <= at) j++;
                        if (at - o.stS[j] > 0.5f * (o.stS[j + 1] - o.stS[j])) j++;
                        diag.Append($"  {GroundTwinSpots[sk].name}: e{e.index} st{i} s {e.stS[i]:0} ({p.x:0},{p.y:0}) dy {dy:+0.00;-0.00} | self {Why(e, i)} | twin e{o.index} s {at:0} st{j} {Why(o, j)}\n");
                    }
                }
            }
            GroundTwinSpotDiag = diag.ToString();
            GroundTwinReport = GroundTwinDyReport + $"; ground twins (narrow medians, one height; round 6 chains): {chains.Count} chains, {moved} stations moved (up to {maxMove:0.00} m), {nodes} two-arm nodes with them, {zoneStations} merge/diverge zone stations kept, {seatsMoved} branch stations followed; {left} station checks left apart (more than {GroundTwinMaxDyM} m: two levels, worst {worstLeft:0.00} m)";
        }

        /// <summary>The largest height difference left between union twins
        /// (station against the partner beside it, within
        /// <see cref="TwinHoldMaxDyM"/>), and the pair it is on.</summary>
        static float TwinDy(CityMap map, out int worstPair)
        {
            worstPair = -1;
            if (!TwinHoldsOn || map.deckPairs == null) return 0f;
            float worst = 0f;
            for (int pi = 0; pi < map.deckPairs.Length; pi++)
            {
                var pr = map.deckPairs[pi];
                if (!pr.union || pr.solved) continue;
                foreach (int ei in new[] { pr.a, pr.b })
                {
                    var e = map.edges[ei]; var o = map.edges[pr.Other(ei)];
                    for (int i = 0; i < e.stS.Length; i++)
                    {
                        float s = e.stS[i];
                        if (e.SeatedAt(i) || !DeckPairs.DeckAt(ei, s)) continue;
                        float at = TwinArc(map, pr, ei, s);
                        if (at < 0f || !DeckPairs.DeckAt(o.index, at)) continue;
                        float dy = Mathf.Abs(o.YAt(at) - e.stY[i]);
                        if (dy > TwinHoldMaxDyM) continue;
                        if (dy > worst) { worst = dy; worstPair = pi; }
                    }
                }
            }
            return worst;
        }

        /// <summary>The longest a deck is carried on to meet its twin's end.</summary>
        public const float TwinAlignMaxM = 15f;

        /// <summary>
        /// ONE ABUTMENT LINE (plan B1): where a union deck's end stops at most
        /// <see cref="TwinAlignMaxM"/> short of its twin's (projected), the
        /// shorter deck is carried on to it, so both end on one line and the
        /// mesh can close them with one face (plan A2). After
        /// <see cref="MarkStructure"/>; structure only, no height moves.
        /// </summary>
        static void AlignTwinStructure(CityMap map)
        {
            TwinAlignedPairs = 0; TwinAlignedStations = 0;
            if (!TwinHoldsOn || map.deckPairs == null) return;
            var add = new List<(CityMap.Edge e, int i)>();
            foreach (var pr in map.deckPairs)
            {
                if (!pr.union) continue;
                int before = add.Count;
                foreach (int ei in new[] { pr.a, pr.b })
                {
                    var e = map.edges[ei]; var o = map.edges[pr.Other(ei)];
                    float s0 = pr.From(ei), s1 = pr.To(ei);
                    for (int i = 0; i < e.stS.Length; i++)
                    {
                        if (e.stElev[i]) continue;
                        float s = e.stS[i];
                        if (s < s0 - TwinAlignMaxM || s > s1 + TwinAlignMaxM) continue;
                        // within reach of THIS pair's deck run on e
                        float nearest = float.MaxValue;
                        for (int j = 0; j < e.stS.Length; j++)
                            if (e.stElev[j] && e.stS[j] >= s0 - 0.01f && e.stS[j] <= s1 + 0.01f)
                                nearest = Mathf.Min(nearest, Mathf.Abs(e.stS[j] - s));
                        if (nearest > TwinAlignMaxM) continue;
                        var p = e.PointAt(s);
                        ProjectOn(o, p, out float at);
                        if (Vector2.Distance(o.PointAt(at), p) > e.HalfMax + o.HalfMax + Mathf.Max(0f, pr.gap) + 2f) continue;
                        if (!o.ElevatedAt(at)) continue;
                        add.Add((e, i));
                    }
                }
                if (add.Count > before) TwinAlignedPairs++;
            }
            foreach (var (e, i) in add) if (!e.stElev[i]) { e.stElev[i] = true; TwinAlignedStations++; }
        }

        // ------------------------------------------------------------------
        //  ONE ABUTMENT LINE (plan L3, the owner on the R1 top view,
        //  2026-10-02 23:40: "these don't make any sense")
        // ------------------------------------------------------------------

        public static int AbutmentPairs { get; private set; }
        public static int AbutmentEnds { get; private set; }
        public static int AbutmentStations { get; private set; }
        public static int AbutmentSkipped { get; private set; }
        public static float AbutmentMaxM { get; private set; }

        /// <summary>
        /// A union's two decks still ended up to a station step apart, each
        /// on its own station: from above, two bridges with staggered ends.
        /// Each END of a union (a structure end on one carriageway and the
        /// matching end on the other, walked out from the pair's middle,
        /// through two-arm nodes) is put on one line square to the pair: the
        /// deck that stops short is carried on to the line through its twin's
        /// end (at most <see cref="TwinAlignMaxM"/>, never through a junction),
        /// with a station inserted exactly there, so its structure ends where
        /// its twin's does. Structure only, no height moves, and only ever
        /// longer. After <see cref="DeckPairs.Complete"/>, so the decks only
        /// the solve made are lined up too.
        /// </summary>
        static void UnionAbutments(CityMap map)
        {
            AbutmentPairs = AbutmentEnds = AbutmentStations = AbutmentSkipped = 0; AbutmentMaxM = 0f; AbutmentForkSkips = 0; AbutmentForkLog.Clear();
            R10AbutReset();
            if (!TwinHoldsOn || map.deckPairs == null) return;
            CityMeshes.SfEnsure(map);   // (roads 12-01) the deck carry asks the judged nodes too
            CityMeshes.sfDeckEdges.Clear();
            for (int pass = 0; pass < 2; pass++)
                foreach (var pr in map.deckPairs)
                {
                    if (!pr.union) continue;
                    var A = map.edges[pr.a]; var B = map.edges[pr.b];
                    float ma = 0.5f * (pr.a0 + pr.a1), mb = 0.5f * (pr.b0 + pr.b1);
                    if (!A.ElevatedAt(ma) || !B.ElevatedAt(mb)) continue;
                    var u = A.PointAt(pr.a1) - A.PointAt(pr.a0);
                    if (u.sqrMagnitude < 1f) continue;
                    u.Normalize();
                    // B runs the same way along u as its own arcs, or the other way
                    var ub = B.PointAt(pr.b1) - B.PointAt(pr.b0);
                    int bDir = Vector2.Dot(ub, u) >= 0f ? 1 : -1;
                    bool moved = false;
                    for (int end = -1; end <= 1; end += 2)
                    {
                        // the end of each deck on this side of the pair (u * end)
                        var ea = WalkToDeckEnd(map, A, ma, end);
                        var eb = WalkToDeckEnd(map, B, mb, end * bDir);
                        if (ea.edge < 0 || eb.edge < 0) continue;
                        float ta = Vector2.Dot(ea.p, u) * end, tb = Vector2.Dot(eb.p, u) * end;
                        if (Mathf.Abs(ta - tb) < 0.05f) continue;
                        var shortEnd = ta < tb ? ea : eb;
                        float target = Mathf.Max(ta, tb);
                        // (roads 11-30, the deck case; replaces stage 4's SF2, which kept the two ends apart) the two
                        // roads of a shallow fork that run onto twin decks start their decks on ONE line: the short end
                        // is carried to its twin's however far that is up to SfDeckCarryMaxM. Wendover n3583:
                        // Independence Blvd's deck starts 22 m before Albemarle Rd's, over the TwinAlignMaxM a carry
                        // may go, so Albemarle's asphalt ran on beside (and its paint across) the other's slab.
                        bool fork = CityMeshes.ShallowForkOn && ForkShared(map, shortEnd);
                        // ...on the line the twin's deck start is DRAWN on (its own cross-section there), met where this
                        // road's edge toward the twin crosses it: the two starts are one joint across the gore, no step
                        if (fork) target = ForkJointTarget(map, shortEnd, ta < tb ? eb : ea, u * end, target);
                        // (round 10) the twin's own deck end: the carry never passes it square to its road
                        int r = CarryDeckTo(map, shortEnd, u * end, target, ta < tb ? eb.p : ea.p, fork ? SfDeckCarryMaxM : TwinAlignMaxM);
                        if (fork)
                        {
                            CityMeshes.sfDeckEdges.Add(ea.edge); CityMeshes.sfDeckEdges.Add(eb.edge);   // (roads 12-01) their deck ends are drawn at their stations
                            AbutmentForkSkips++;
                            if (AbutmentForkLog.Length < 4000) AbutmentForkLog.Append($" e{shortEnd.edge}@{shortEnd.s:0.0} to its twin's line {Mathf.Abs(ta - tb):0.0} m on: {(r > 0 ? "carried" : r < 0 ? "refused" : "none needed")};");
                        }
                        if (r > 0) { AbutmentEnds++; moved = true; AbutmentMaxM = Mathf.Max(AbutmentMaxM, Mathf.Abs(ta - tb)); }
                        else if (r < 0 && pass == 0) AbutmentSkipped++;
                    }
                    if (moved && pass == 0) AbutmentPairs++;
                }
        }

        struct DeckEnd { public int edge; public float s; public int dir; public Vector2 p; }

        /// <summary>(roads 11-30) Deck ends at a shallow fork the one-line rule looked at (since the last solve), and what it did.</summary>
        public static int AbutmentForkSkips;
        public static readonly System.Text.StringBuilder AbutmentForkLog = new System.Text.StringBuilder();
        /// <summary>(roads 11-30) The longest a deck is carried on to its fork partner's deck start.</summary>
        public const float SfDeckCarryMaxM = 40f;

        /// <summary>(roads 11-30) Where a fork partner's deck must start for its edge toward the twin to lie on the
        /// twin's own deck-start cross-section: as a target along <paramref name="axis"/> (CarryDeckTo's measure of
        /// this road's centreline). <paramref name="fallback"/> where the walk finds no such station on this edge.</summary>
        static float ForkJointTarget(CityMap map, DeckEnd shortEnd, DeckEnd twin, Vector2 axis, float fallback)
        {
            var e = map.edges[shortEnd.edge]; var t = map.edges[twin.edge];
            var w = t.TangentAt(twin.s) * twin.dir;                   // outward along the twin, past its deck end
            float prevG = float.NaN, prevS = shortEnd.s;
            for (float k = 0f; k <= SfDeckCarryMaxM * 1.5f; k += 0.25f)
            {
                float s = shortEnd.s + shortEnd.dir * k;
                if (s < 0f || s > e.length) break;
                var p = e.PointAt(s); var tg = e.TangentAt(s); var left = new Vector2(-tg.y, tg.x);
                LineModel.Extents(e, s, out float eM, out float eP);
                bool twinLeft = Vector2.Dot(twin.p - p, left) >= 0f;
                var edge = p + left * (twinLeft ? eP : -eM);
                float g = Vector2.Dot(edge - twin.p, w);
                if (g >= 0f)
                {
                    float sx = float.IsNaN(prevG) || g - prevG < 1e-4f ? s : Mathf.Lerp(prevS, s, Mathf.Clamp01(-prevG / (g - prevG)));
                    return Vector2.Dot(e.PointAt(sx), axis);
                }
                prevG = g; prevS = s;
            }
            return fallback;
        }
        /// <summary>(SF2) The stretch a carry would put on structure (the deck end and up to TwinAlignMaxM on past it)
        /// overlaps the class ribbon of another non-bridge one-way road sharing a node with this edge, running within
        /// 12 degrees of it: the two are a shallow fork's one pavement there.</summary>
        static bool ForkShared(CityMap map, DeckEnd d)
        {
            if (d.edge < 0) return false;
            var e = map.edges[d.edge];
            if (!e.oneway) return false;
            // the edge and its continuations through two-arm nodes (the road the deck end lies on)
            var road = new List<CityMap.Edge> { e };
            foreach (int n in new[] { e.a, e.b })
                if (map.nodeEdges[n].Count == 2) foreach (int oi in map.nodeEdges[n]) if (oi != e.index) road.Add(map.edges[oi]);
            foreach (var x in road)
                foreach (int n in new[] { x.a, x.b })
                {
                    if (map.nodeEdges[n].Count < 3) continue;
                    if (!CityMeshes.SfAt(n)) continue;   // (roads 12-01) the judged nodes only
                    var dx = (x.a == n ? x.PointAt(Mathf.Min(10f, x.length)) : x.PointAt(Mathf.Max(0f, x.length - 10f))) - map.nodes[n];
                    foreach (int oi in map.nodeEdges[n])
                    {
                        if (oi == x.index) continue;
                        var o = map.edges[oi];
                        if (o.bridge || !o.oneway || o.a == o.b) continue;
                        if ((o.a == n) != (x.a == n)) continue;   // opposite senses: a divided road's two carriageways, not a fork
                        // a fork partner: leaves (or meets) the node on the same side within 12 degrees
                        var dO = (o.a == n ? o.PointAt(Mathf.Min(10f, o.length)) : o.PointAt(Mathf.Max(0f, o.length - 10f))) - map.nodes[n];
                        if (dx.sqrMagnitude < 1e-4f || dO.sqrMagnitude < 1e-4f || Vector2.Angle(dx, dO) > 12f) continue;
                        for (float k = -TwinAlignMaxM; k <= TwinAlignMaxM + 0.01f; k += 5f)
                        {
                            float s = Mathf.Clamp(d.s + d.dir * k, 0f, e.length);
                            var p = e.PointAt(s);
                            ProjectOn(o, p, out float at);
                            if (at < 0.5f || at > o.length - 0.5f) continue;
                            if (Vector2.Distance(o.PointAt(at), p) < e.HalfMax + o.HalfMax - 0.5f) return true;
                        }
                    }
                }
            return false;
        }

        /// <summary>From arc <paramref name="s"/> of <paramref name="e"/> (on
        /// structure), walking <paramref name="dir"/> (+1 toward b) to where the
        /// structure ends: the first station off it (InternalStructureEnds'
        /// end), through two-arm nodes onto the edge the road continues as.
        /// edge -1 when the walk runs out (300 m, four edges).</summary>
        static DeckEnd WalkToDeckEnd(CityMap map, CityMap.Edge e, float s, int dir)
        {
            float walked = 0f;
            for (int hop = 0; hop < 4; hop++)
            {
                int n = e.stS.Length;
                if (n < 2) break;
                int i = 0;
                while (i < n - 2 && e.stS[i + 1] <= s) i++;
                // ElevatedAt's rule: [stS[k], stS[k+1]) is on structure when
                // either station is, so a structure ends at the first of two
                // stations off it
                if (dir > 0)
                {
                    for (int k = i + 1; k + 1 < n; k++)
                        if (!e.stElev[k] && !e.stElev[k + 1]) return new DeckEnd { edge = e.index, s = e.stS[k], dir = 1, p = e.PointAt(e.stS[k]) };
                    walked += e.length - s;
                }
                else
                {
                    for (int k = i; k >= 1; k--)
                        if (!e.stElev[k] && !e.stElev[k - 1]) return new DeckEnd { edge = e.index, s = e.stS[k], dir = -1, p = e.PointAt(e.stS[k]) };
                    walked += s;
                }
                // on structure to the node
                int node = dir > 0 ? e.b : e.a;
                float at = dir > 0 ? e.length : 0f;
                var o = walked <= 300f ? TwoArmPartner(map, e, node) : null;
                if (o == null || !o.ElevatedAt(o.a == node ? 0f : o.length))
                {
                    if (walked > 300f) break;
                    // a junction, or the ground from the node on: the end is the node
                    return new DeckEnd { edge = e.index, s = at, dir = dir, p = e.PointAt(at) };
                }
                dir = o.a == node ? 1 : -1;
                s = o.a == node ? 0f : o.length;
                e = o;
            }
            return new DeckEnd { edge = -1 };
        }

        /// <summary>The other arm of a two-arm node (a way split, a bend),
        /// or null at a junction or a dead end.</summary>
        static CityMap.Edge TwoArmPartner(CityMap map, CityMap.Edge e, int node)
        {
            var list = map.nodeEdges[node];
            if (list.Count != 2) return null;
            var o = map.edges[list[0] == e.index ? list[1] : list[0]];
            return o == e || o.a == o.b ? null : o;
        }

        /// <summary>Carry a deck end on along its road (through two-arm nodes)
        /// to the line where dot(p, <paramref name="axis"/>) reaches
        /// <paramref name="target"/>: every station passed goes on structure,
        /// and a station is inserted on the line itself, off structure, so the
        /// structure ends there. 1 = carried; 0 = nothing to do; -1 = left
        /// (a junction, a deck beyond, or further than TwinAlignMaxM).</summary>
        static int CarryDeckTo(CityMap map, DeckEnd d, Vector2 axis, float target, Vector2 twinEnd, float maxM = TwinAlignMaxM)
        {
            var e = map.edges[d.edge];
            float s = d.s; int dir = d.dir;
            float t0 = Vector2.Dot(e.PointAt(s), axis);
            if (target - t0 < 0.05f) return 0;
            if (target - t0 > maxM) return -1;
            // (round 10, ABUTFOOT) this end is already square with the twin's own deck end (or past
            // it) along its own road: the whole carry lies past the twin's abutment
            if (R10AtOrPastFoot(e, s, dir, twinEnd))
            {
                float pastAll = (target - t0) + Mathf.Max(0f, Vector2.Dot(e.PointAt(s) - twinEnd, e.TangentAt(s) * dir));
                if (pastAll > R10AbutTolM)
                {
                    R10AbutPastFoot++;
                    if (R10AbutLog.Length < 20000) R10AbutLog.Append($" e{e.index} s{s:0.0}: at the twin's end already, the line {pastAll:0.0} m past it{(R10AbutFootOn ? " (kept)" : "")};");
                    if (R10AbutFootOn) { R10AbutLimited++; R10AbutLimitMaxM = Mathf.Max(R10AbutLimitMaxM, pastAll); return 0; }
                }
            }
            // march out in half metres, through two-arm nodes
            var path = new List<(CityMap.Edge e, float from, float to)>(2);
            float cur = s, tPrev = t0, walked = 0f;
            bool reached = false;
            // (round 10) where the march passed the twin end's perpendicular: how far it had walked, and
            // the path to there (a carry the line takes more than R10AbutTolM past it is cut back to it)
            float footWalked = -1f, footAt = 0f, footFrom = 0f; int footPath = -1, footDir = 0; CityMap.Edge footE = null;
            bool CutToFoot(float walkedAtLine, string where)
            {
                if (footWalked < 0f) return false;
                float past = walkedAtLine - footWalked;
                if (past <= R10AbutTolM) return false;
                R10AbutPastFoot++;
                if (R10AbutLog.Length < 20000) R10AbutLog.Append($" e{footE.index} {d.s:0.0}->{footAt:0.0}: the line ran {past:0.0} m past the twin's end{where}{(R10AbutFootOn ? ", cut back" : "")};");
                if (!R10AbutFootOn) return false;
                R10AbutLimited++; R10AbutLimitMaxM = Mathf.Max(R10AbutLimitMaxM, past);
                path.RemoveRange(footPath, path.Count - footPath);
                path.Add((footE, footFrom, footAt));
                dir = footDir;
                return true;
            }
            for (int guard = 0; guard < (maxM > TwinAlignMaxM ? 400 : 120) && !reached; guard++)
            {
                float next = cur + dir * 0.5f;
                if (dir > 0 ? next > e.length : next < 0f)
                {
                    path.Add((e, s, dir > 0 ? e.length : 0f));
                    int node = dir > 0 ? e.b : e.a;
                    var o = TwoArmPartner(map, e, node);
                    if (o == null) return -1;   // never through a junction
                    dir = o.a == node ? 1 : -1;
                    e = o; s = cur = o.a == node ? 0f : o.length;
                    tPrev = Vector2.Dot(e.PointAt(cur), axis);
                    if (tPrev >= target) { path.Add((e, s, s)); reached = true; CutToFoot(walked, " (node)"); }
                    continue;
                }
                float tn = Vector2.Dot(e.PointAt(next), axis);
                walked += 0.5f;
                if (walked > maxM * 2f) return -1;
                if (footWalked < 0f && R10PassesFoot(e, cur, next, dir, twinEnd, out float fFoot))
                {
                    footWalked = walked - 0.5f + 0.5f * fFoot;
                    footAt = Mathf.Lerp(cur, next, fFoot); footFrom = s; footPath = path.Count; footDir = dir; footE = e;
                }
                if (tn >= target)
                {
                    float f = tn > tPrev ? Mathf.Clamp01((target - tPrev) / (tn - tPrev)) : 1f;
                    path.Add((e, s, Mathf.Lerp(cur, next, f)));
                    reached = true;
                    CutToFoot(walked - 0.5f + 0.5f * f, "");
                    break;
                }
                tPrev = tn; cur = next;
            }
            if (!reached || path.Count == 0) return -1;
            // another structure starting right past the line: two structures
            // meeting are not this rule's business
            var last = path[path.Count - 1];
            if (dir > 0)
            for (int k = 0; k < last.e.stS.Length; k++)
            {
                float sk = last.e.stS[k];
                bool past = dir > 0 ? sk > last.to + 0.05f : sk < last.to - 0.05f;
                if (!past) continue;
                if (last.e.stElev[k]) return -1;
                if (dir > 0) break;   // the first station past the line (ascending)
            }
            if (dir < 0)
                for (int k = last.e.stS.Length - 1; k >= 0; k--)
                {
                    if (last.e.stS[k] >= last.to - 0.05f) continue;
                    if (last.e.stElev[k]) return -1;
                    break;
                }
            for (int pi = 0; pi < path.Count; pi++)
            {
                var (pe, from, to) = path[pi];
                int kEnd = -1;
                if (pi == path.Count - 1)
                {
                    kEnd = InsertStation(pe, to);
                    pe.stElev[kEnd] = false;
                }
                float lo = Mathf.Min(from, to), hi = Mathf.Max(from, to);
                for (int k = 0; k < pe.stS.Length; k++)
                {
                    if (k == kEnd) continue;
                    float sk = pe.stS[k];
                    if (sk >= lo - 1e-3f && sk <= hi + 1e-3f) pe.stElev[k] = true;
                }
            }
            return 1;
        }

        /// <summary>A station at arc <paramref name="s"/> (an existing one
        /// within 5 cm, or a new one on the profile as it stands: the height is
        /// read off the straight line between its neighbours, so nothing
        /// moves). Every per-station array is kept in step. Its index.</summary>
        static int InsertStation(CityMap.Edge e, float s)
        {
            int n = e.stS.Length;
            for (int i = 0; i < n; i++) if (Mathf.Abs(e.stS[i] - s) < 0.05f) return i;
            int k = 1;
            while (k < n - 1 && e.stS[k] < s) k++;
            if (s >= e.stS[n - 1] || s <= e.stS[0]) return s >= e.stS[n - 1] ? n - 1 : 0;
            float y = e.YAt(s);
            T[] Ins<T>(T[] a, T v)
            {
                var b = new T[a.Length + 1];
                System.Array.Copy(a, 0, b, 0, k);
                b[k] = v;
                System.Array.Copy(a, k, b, k + 1, a.Length - k);
                return b;
            }
            float tY = TerrainProfiles != null && e.index < TerrainProfiles.Length && TerrainProfiles[e.index] != null && TerrainProfiles[e.index].Length == n
                ? Mathf.Lerp(TerrainProfiles[e.index][k - 1], TerrainProfiles[e.index][k], (s - e.stS[k - 1]) / Mathf.Max(1e-4f, e.stS[k] - e.stS[k - 1])) : 0f;
            e.stS = Ins(e.stS, s);
            e.stY = Ins(e.stY, y);
            e.stElev = Ins(e.stElev, false);
            if (e.stSeat != null) e.stSeat = Ins(e.stSeat, false);
            if (e.stSag != null && e.stSag.Length == n) e.stSag = Ins(e.stSag, 0f);
            if (TerrainProfiles != null && e.index < TerrainProfiles.Length && TerrainProfiles[e.index] != null && TerrainProfiles[e.index].Length == n)
                TerrainProfiles[e.index] = Ins(TerrainProfiles[e.index], tY);
            AbutmentStations++;
            return k;
        }

        static void RaiseHump(CityMap.Edge e, float sAt, float targetY)
        {
            // No reach cap, deliberately. A capped hump under a four-level
            // stack ended in a fifteen-metre CLIFF at the cap — which the
            // grade-relax pass then "fixed" by hauling the whole deck down
            // through the road it was built to clear. The cone fades below
            // terrain on its own; distant stations are a comparison and a no-op.
            // The top is a vertical curve (ApproachDrop), not a tent's apex.
            float r = CrestR(e) * (Measured(e) ? MeasuredTopUpRadius : 1f);
            // (leftover item 1) over a measured road the hump is ADDITIVE:
            // the lift the crossing needs above the road's measured height
            // there, fading on top of the real grade, not a 4.5% envelope
            // that flattens the real approach
            float lift0 = Measured(e) ? targetY - e.MeasuredYAt(sAt) : 0f;
            for (int i = 0; i < e.stS.Length; i++)
            {
                // A seated station is its host's; the host takes its own hump.
                if (e.SeatedAt(i)) continue;
                float drop = ApproachDrop(Mathf.Abs(e.stS[i] - sAt), r);
                // (never over the plain hump's envelope: where the measured
                // road climbs away from sAt the lift is not added on top of
                // the climb - the twin holds fed on that, 1.2 m a round)
                float want = Measured(e) ? (lift0 - drop > 0f ? Mathf.Min(e.MeasuredYAt(e.stS[i]) + lift0 - drop, targetY - drop) : float.MinValue) : targetY - drop;
                if (e.stY[i] < want) e.stY[i] = want;
            }
        }

        public static void ProjectOn(CityMap.Edge e, Vector2 p, out float arcS)
        {
            float best = float.MaxValue; arcS = 0f;
            for (int i = 0; i + 1 < e.pts.Length; i++)
            {
                Vector2 a = e.pts[i], d = e.pts[i + 1] - a;
                float L2 = d.sqrMagnitude;
                float t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, d) / L2) : 0f;
                Vector2 q = a + d * t;
                float dd = (p - q).sqrMagnitude;
                if (dd < best) { best = dd; arcS = e.s[i] + Mathf.Sqrt(L2) * t; }
            }
        }

        // ------------------------------------------------------------------
        //  Ground height, per query. Tile-local by construction.
        // ------------------------------------------------------------------
        static HashSet<int> segScratch;
        static HashSet<int> waterScratch;

        public const float MaxCorridorHalf = 24f;

        /// <summary>Which rule set a ground height, for the audit's pit
        /// census: the DEM (after water), the corridor blend, the highest
        /// road FLOOR, the lowest PROTECTED pavement, and the two deck caps.
        /// Values are NaN and edges -1 where the rule did not apply.</summary>
        public struct GroundTerms
        {
            public float dem, blended, result;
            /// <summary>How far the water carved the DEM here (WP-04b).</summary>
            public float carve;
            public float floor; public int floorEdge;
            public float protect; public int protectEdge;
            /// <summary>The lowest road back slope (CUT) line here, whether or
            /// not it cut the land (leftover item 6: a graded house lot never
            /// stands above it); NaN beside no grounded road.</summary>
            public float cut;
            public float deckProtect, deckCap; public int deckEdge;
            /// <summary>The highest floor among GROUNDED roads whose pavement
            /// is within <see cref="PitReachM"/>: the design a pit is judged
            /// against.</summary>
            public float nearFloor; public int nearEdge; public float nearDist;
            /// <summary>WP-25: the creek channel's level where it took the
            /// land from a bridge approach's spill (<see cref="Ground"/>,
            /// THE CHANNEL AT A BRIDGE); NaN where it did not.</summary>
            public float channel;
        }
        /// <summary>How far from a grounded ribbon's pavement the pit census
        /// looks.</summary>
        public const float PitReachM = 25f;

        public static float GroundY(CityMap map, float x, float z) => Ground(map, x, z, out _);

        // ------------------------------------------------------------------
        //  THE SECTION (WP-14). One definition, read by Ground, the tile's
        //  cut-wall test (CityMeshes.InCut) and the probes.
        // ------------------------------------------------------------------
        /// <summary>How far past its pavement edge (<paramref name="edgeM"/>
        /// from the centreline) a road's section reaches: Ground sees every
        /// segment within <see cref="MaxCorridorHalf"/> +
        /// <see cref="CorridorBlend"/> of the point, so that less the edge and
        /// a metre, and at most <see cref="RoadsideRules.CityReachMaxM"/>.</summary>
        public static float SectionReachM(float edgeM) =>
            Mathf.Min(RoadsideRules.CityReachMaxM, MaxCorridorHalf + CorridorBlend - edgeM - 1f);

        /// <summary>The natural land (<see cref="BaseY"/>) at the section's
        /// reach, straight out from the foot <paramref name="foot"/> through
        /// <paramref name="p"/>: what a bank too deep for its slope meets.
        /// <paramref name="land"/> (the land at p) where p is on the line.</summary>
        public static float LandAtReach(Vector2 foot, Vector2 p, float dist, float outM, float land)
        {
            if (dist < 1e-3f) return land;
            var r = foot + (p - foot) * (outM / dist);
            return BaseY(r.x, r.y);
        }

        /// <summary>A FILL at <paramref name="past"/> metres past the
        /// pavement: the pin across the bench, then
        /// <see cref="RoadsideRules.CityFillSlope"/> (1V:4H) down, and never
        /// above the <see cref="RoadsideRules.CityBankSlope"/> (1V:2H) bank
        /// that reaches the land by <paramref name="reach"/> - the land there
        /// (<paramref name="landAtReach"/>) or here, whichever is lower, so it
        /// ends ON the land where the ground query stops seeing the road.
        /// Meaningful where it stands above the land.</summary>
        public static float SectionFill(float pin, float bench, float past, float reach, float land, float landAtReach)
        {
            float f = pin - Mathf.Max(0f, past - bench) * RoadsideRules.CityFillSlope;
            float bank = Mathf.Min(land, landAtReach) + Mathf.Max(0f, reach - past) * RoadsideRules.CityBankSlope;
            return Mathf.Min(f, bank);
        }

        /// <summary>A CUT at <paramref name="past"/> metres past the pavement:
        /// the pin across the band to <paramref name="start"/>, then
        /// <see cref="RoadsideRules.BackSlope"/> (1V:3H) up, and never below
        /// the 1V:2H bank that comes down from the land by
        /// <paramref name="reach"/> (the higher of the land there and here).
        /// Meaningful where it stands below the land.</summary>
        public static float SectionCut(float pin, float start, float past, float reach, float land, float landAtReach)
        {
            float c = pin + Mathf.Max(0f, past - start) * RoadsideRules.BackSlope;
            float bank = Mathf.Max(land, landAtReach) - Mathf.Max(0f, reach - past) * RoadsideRules.CityBankSlope;
            return Mathf.Max(c, bank);
        }

        /// <summary>
        /// The ground height at a point, and why. In order:
        ///
        ///   1. the DEM, carved by creeks and sunk by lakes;
        ///   2. graded to every grounded road beside it by that road's DOT
        ///      SECTION (WP-14, <see cref="RoadsideRules"/>), each side on its
        ///      own: the land lies at the road's pin (tarmac -
        ///      <see cref="CorridorSink"/> - the sag allowance) across the
        ///      pavement and its BENCH, then
        ///        a FILL falls from the bench at 1V:4H down to the land
        ///        (raised to the highest such floor of all the roads, so a
        ///        road's verge is never graded down onto a neighbour's ledge);
        ///        a CUT stays at the pin across the lattice band
        ///        (<see cref="RoadsideRules.CityCutBandM"/>: no 8 m lattice
        ///        triangle that touches the pavement may rise above it) and
        ///        climbs from there at the 1V:3H back slope up to the land
        ///        (lowered to the lowest such cap, so grass never comes
        ///        through a lower road's lanes; where a floor and a cap
        ///        disagree the two roads cannot be graded apart, the upper
        ///        edge stands over a drop, and the tile puts a warranted rail
        ///        on it);
        ///      a section too deep for its slope to meet the land by its reach
        ///      (<see cref="SectionReachM"/>, where this query stops seeing the
        ///      road) steepens to a 1V:2H bank for its last stretch
        ///      (<see cref="SectionFill"/>, <see cref="SectionCut"/>) and meets
        ///      the land exactly there, never a steeper face nor a cliff; a
        ///      smoothstep fade over 20-32 m before stood deep sections at up
        ///      to 1V:1.2H. Measured from the pavement edge the ribbon is
        ///      drawn to (CityMap.Edge.PaveEdgeM). It replaced a fixed
        ///      corridor, flat to 11.5 m past the pavement and blended to the
        ///      DEM over 26 m more, which read on every hill as a road on a
        ///      flat strip;
        ///   3. THE CHANNEL AT A BRIDGE (WP-25): by a creek, the disc round a
        ///      bridge approach's vertex (<see cref="SpillsAtStructure"/>)
        ///      spills at the 1V:2H bank and no further down than the creek's
        ///      carved channel, and under a deck's footprint no disc holds
        ///      the land over the channel at all - the approaches' 1V:4H
        ///      spill buried the water for 20-50 m beside every bridge the
        ///      owner named;
        ///   5. under structure: no higher than any deck's pavement minus the
        ///      sink within the same band, and dug to UnderDeckAir under the
        ///      soffit within <see cref="CapPadM"/> of the deck — both from
        ///      TRUE perpendicular feet on an elevated stretch, or from the
        ///      vertex of a bend inside one (<see cref="InStructureWedge"/>).
        /// </summary>
        public static float Ground(CityMap map, float x, float z, out GroundTerms terms)
        {
            terms = new GroundTerms
            {
                floor = float.NaN, protect = float.NaN, deckProtect = float.NaN, deckCap = float.NaN, nearFloor = float.NaN, cut = float.NaN,
                floorEdge = -1, protectEdge = -1, deckEdge = -1, nearEdge = -1, channel = float.NaN,
            };
            float baseY = BaseY(x, z);

            // creeks and ravines carve, lakes sink
            waterScratch ??= new HashSet<int>();
            waterScratch.Clear();
            float reachW = CarveReachM;
            map.WaterSegsInRect(new Vector2(x - reachW, z - reachW), new Vector2(x + reachW, z + reachW), waterScratch);
            map.RavineSegsInRect(new Vector2(x - reachW, z - reachW), new Vector2(x + reachW, z + reachW), waterScratch);
            var p2 = new Vector2(x, z);
            float demY = baseY;
            // WP-25: the lowest creek channel here (its carved profile, flat
            // floor and banks, whether or not it cut the DEM); MaxValue away
            // from every creek, and with WP-25 off (the A/B instruments'
            // "before"). A ravine is not a channel: a road over one keeps its
            // embankment (a culvert).
            float chanV = float.MaxValue;
            bool channels = !CityMeshes.HydroOff;
            foreach (var packed in waterScratch)
            {
                int wi = packed >> 12, si = packed & 0xFFF;
                var w = map.waters[wi];
                if (w.bedY != null && !w.lake)
                {
                    // CARVED TO THE BED: a flat floor, then banks at
                    // BankSlope until they meet the land (a min, so a valley
                    // the grid already shows is not dug twice)
                    float d = WaterFoot(w, si, p2, out float sAt);
                    if (d >= CarveReachM) continue;
                    float bed = BedYAt(w, sAt);
                    float floorY, flat;
                    if (w.ravine) { floorY = bed - RavineBelowBed; flat = RavineFlat; }
                    else { floorY = bed - WaterBelowBed - CarveBelowWater; flat = CreekFlatHalf(w); }
                    float cut = floorY + Mathf.Max(0f, d - flat) * BankSlope;
                    if (cut < baseY) baseY = cut;
                    if (channels && !w.ravine && cut < chanV) chanV = cut;
                    continue;
                }
                if (w.ravine) continue;
                if (w.lake)
                {
                    // inside: pinned under the surface (below, for every lake
                    // the point is in); near shore: blended down
                    if (!CityMap.LakeContains(w, p2))
                    {
                        float dsh = DistToSeg(w.pts, si, p2);
                        if (dsh < 14f)
                            baseY = Mathf.Min(baseY, Mathf.Lerp(w.surfaceY + 0.4f, baseY, dsh / 14f));
                    }
                }
                else
                {
                    float reach = w.width * 0.5f + 16f;
                    float d = DistToSeg(w.pts, si, p2);
                    if (d < reach)
                    {
                        float t = 1f - d / reach;
                        t = t * t * (3f - 2f * t);
                        baseY -= 3.6f * t;
                    }
                }
            }

            // THE INSIDE OF A LAKE, whatever its shore is doing (WP-04b: the
            // hash holds only a lake's shore now)
            foreach (int li in map.LakesAt(p2))
            {
                var w = map.waters[li];
                if (CityMap.LakeContains(w, p2)) baseY = Mathf.Min(baseY, w.surfaceY - 2.2f);
            }
            terms.carve = demY - baseY;

            // every grounded road beside the point grades it by its section
            // (grounded stations only; WP-14)
            segScratch ??= new HashSet<int>();
            segScratch.Clear();
            float reachR = MaxCorridorHalf + CorridorBlend;
            // only segments within the reach can pin: every other one fails the corridor test below
            map.EdgeSegsNear(new Vector2(x - reachR, z - reachR), new Vector2(x + reachR, z + reachR), segScratch);

            float land = baseY;
            float floorMax = float.MinValue, cutMin = float.MaxValue, capMin = float.MaxValue;
            float deckProtect = float.MaxValue, deckCap = float.MaxValue;
            // WP-25, THE CHANNEL AT A BRIDGE: the floors from clamped feet
            // (the discs round a grounded road's vertices) kept apart from
            // the true feet's, the highest design floor before the channel
            // took any, and whether the point is under a deck's footprint
            float floorClampMax = float.MinValue, floorDesignMax = float.MinValue;
            int floorClampEdge = -1, floorTrueEdge = -1;
            bool underDeck = false;
            float r10Spill = float.MinValue;
            terms.dem = baseY;
            foreach (var packed in segScratch)
            {
                int ei = packed >> 12, si = packed & 0xFFF;
                var e = map.edges[ei];
                Vector2 a = e.pts[si], d = e.pts[si + 1] - a;
                float L2 = d.sqrMagnitude;
                float tRaw = L2 > 1e-8f ? Vector2.Dot(p2 - a, d) / L2 : 0f;
                float t = Mathf.Clamp01(tRaw);
                Vector2 q = a + d * t;
                float dist = Vector2.Distance(p2, q);
                float at = e.s[si] + Mathf.Sqrt(L2) * t;
                // metres past the pavement's edge on this side (negative on it)
                float hw = e.PaveEdgeM(at, e.SideOf(si, p2));
                float past = dist - hw;
                float reachS = SectionReachM(hw);
                if (past > reachS) continue;
                if (e.ElevatedAt(at))
                {
                    // Structure does not pin the land — but the land may not
                    // reach it either. Only BESIDE the deck, at a true
                    // perpendicular foot: a clamped projection turned every
                    // polyline vertex and node of a structure run into a disc
                    // that dug the grounded approach beyond the rails. The one
                    // clamped foot kept is the OUTER WEDGE of a bend inside the
                    // structure, which no segment's true foot covers: without
                    // it a lattice corner there took the DEM, and a replica of
                    // an at-grade deck bending 8 degrees at a vertex put the
                    // land 0.30 m over its surface wherever the DEM stood that
                    // far above the road (see InStructureWedge).
                    if ((tRaw <= 0f || tRaw >= 1f) && !InStructureWedge(map, e, si, tRaw <= 0f, p2)) continue;
                    float deckY = e.YAt(at);
                    // A deck is over SOMETHING; where the DEM shows nothing to
                    // cross, its footprint is dug to leave UnderDeckAir under
                    // the soffit. A cap, never a raise: under a real viaduct
                    // the valley is already deeper. Beside a twin it is one
                    // structure with (plan B1/A2: DeckPairs), the cap runs on
                    // to the middle of the gap the median slab spans, where
                    // the twin's own cap takes over.
                    float capR = hw + CapPadM;
                    float capAir = UnderDeckAir;
                    bool unionDeck = TwinHoldsOn && map.deckUnionsOf != null && map.deckUnionsOf[ei] != null;
                    if (unionDeck)
                        capR = Mathf.Max(capR, DeckPairs.UnionCapReach(map, e, at, -e.SideOf(si, p2), hw));
                    // (round 10, SPILL) a twin deck's median by its abutment - the union's deck, or the
                    // deck it carries on into through a two-arm node (I-277 e2445 past e2448's end): the
                    // spill-through slope from the bridge seat holds it, the soffit's air tapering to the seat
                    if (R10SpillOn && dist > hw && R10TwinMedianSide(map, e, si, p2, past, unionDeck))
                    {
                        float sp = R10SpillFloor(map, e, at, out float dEnd);
                        if (sp > float.MinValue) { r10Spill = Mathf.Max(r10Spill, sp); capAir = R10CapAir(dEnd); }
                    }
                    // (round 11, SPILLUNDER) ...and under the deck's own median half, by its end
                    else if (R10SpillOn && R11SpillUnderOn && dist <= hw && R10TwinMedianSide(map, e, si, p2, 0f, unionDeck))
                    {
                        float sp = R10SpillFloor(map, e, at, out float dEnd);
                        if (sp > float.MinValue && dEnd <= R11SpillUnderM) { r10Spill = Mathf.Max(r10Spill, sp); capAir = R10CapAir(dEnd); R11SpillUnderHits++; }
                    }
                    if (dist <= capR) underDeck = true;
                    if (dist <= capR && deckY - DeckThick - capAir < deckCap)
                    { deckCap = deckY - DeckThick - capAir; terms.deckEdge = ei; }
                    // ...and its pavement is protected like any road's: the
                    // lattice cells it touches never stand above it.
                    float ch = Mathf.Min(e.CorridorHalf, MaxCorridorHalf);
                    if (dist <= ch + CapReach && deckY - CorridorSink < deckProtect)
                    { deckProtect = deckY - CorridorSink; if (terms.deckEdge < 0) terms.deckEdge = ei; }
                    continue;
                }
                // the sag allowance: extra sink where the profile is convex
                // from below, so the straight lattice never rises above the
                // bent road (see MeasureSags)
                float pin = e.YAt(at) - CorridorSink - e.SagAt(at);
                float bench = RoadsideRules.CityBenchM(e.cls, e.link);
                // the land at the section's reach straight out from the road,
                // sampled only where the section binds (SectionCut/SectionFill)
                float atReach = float.NaN;
                // THE CUT (the land above the road): the pin across the
                // lattice band, then the back slope up to the land, steepened
                // to the 1V:2H bank only where it cannot meet it by the reach.
                float band = RoadsideRules.CityCutStartM(e.cls, e.link);
                float cut = pin + Mathf.Max(0f, past - band) * RoadsideRules.BackSlope;
                if (cut < baseY)
                {
                    atReach = LandAtReach(q, p2, dist, hw + reachS, baseY);
                    cut = SectionCut(pin, band, past, reachS, baseY, atReach);
                }
                if (cut < cutMin) cutMin = cut;
                // THE CAP (every road's protection, whatever grades the land
                // round it): no vertex of an 8 m lattice triangle that can
                // touch this pavement stands above it. Across the band that
                // is the pin; from there to the lattice's reach the back
                // slope, whose rise a triangle reaching back under the
                // pavement carries over the edge by less than the sink
                // (RoadsideRules.CityCutBandM); past the reach, nothing.
                if (past <= RoadsideRules.CityLatticeReachM)
                {
                    float cap = pin + Mathf.Max(0f, past - RoadsideRules.CityCutBandM) * RoadsideRules.BackSlope;
                    if (cap < capMin) { capMin = cap; terms.protectEdge = ei; }
                }
                // THE FLOOR (a fill's side): the pin across the bench, then
                // 1V:4H down, steepened to the 1V:2H bank only where it cannot
                // meet the land by the reach - but only where the land is
                // BELOW it. Where the land stands above the road a floor is no
                // fill, and pulled toward that land it raised what the cuts had
                // graded down straight back up (I-277's floor stood the land
                // 5 m over a ramp beside it).
                float floor = pin - Mathf.Max(0f, past - bench) * RoadsideRules.CityFillSlope;
                if (baseY < floor)
                {
                    if (float.IsNaN(atReach)) atReach = LandAtReach(q, p2, dist, hw + reachS, baseY);
                    floor = SectionFill(pin, bench, past, reachS, baseY, atReach);
                }
                if (past <= PitReachM && (float.IsNaN(terms.nearFloor) || floor > terms.nearFloor))
                { terms.nearFloor = floor; terms.nearEdge = ei; terms.nearDist = past; }
                if (floor > floorDesignMax) floorDesignMax = floor;
                if (tRaw <= 0f || tRaw >= 1f)
                {
                    // THE CHANNEL AT A BRIDGE (WP-25): the disc round an
                    // approach's vertex spilled its 1V:4H fill down the creek
                    // beside the deck and buried the water for 20-50 m below
                    // W Trade St, State St and Archdale Dr. By a creek, that
                    // spill stands at the steepest graded bank (1V:2H, a
                    // bridge's spill-through slope) and the channel takes the
                    // rest. Beside the road (a true foot) the section is as it
                    // was: its verge grades onto a 1V:4H fill.
                    if (chanV < floor && SpillsAtStructure(map, e, tRaw <= 0f ? si : si + 1))
                        floor = Mathf.Min(floor, Mathf.Max(chanV, pin - Mathf.Max(0f, past - bench) * RoadsideRules.CityBankSlope));
                    if (floor > floorClampMax) { floorClampMax = floor; floorClampEdge = ei; }
                }
                else if (floor > floorMax) { floorMax = floor; floorTrueEdge = ei; }
            }
            // UNDER A DECK over a creek no disc holds the land at all: the
            // pavement there is the deck, and the channel runs under it
            // (the land was held 4 m over Irwin Creek's water under W Trade
            // St, dug only to the soffit's air). A true foot still holds it:
            // another road's own pavement and verge.
            if (underDeck && chanV < float.MaxValue) floorClampMax = Mathf.Min(floorClampMax, chanV);
            // (round 10, SPILL) ...and in a twin deck's median by its abutment the spill-through slope
            // from the seat holds it, channel or valley under it (the soffit's air still caps it)
            if (r10Spill > floorClampMax) { floorClampMax = r10Spill; floorClampEdge = terms.deckEdge; }
            terms.floorEdge = floorClampMax > floorMax ? floorClampEdge : floorTrueEdge;
            floorMax = Mathf.Max(floorMax, floorClampMax);
            if (floorMax < floorDesignMax - 1e-4f && floorDesignMax > baseY) terms.channel = Mathf.Max(floorMax, baseY);
            if (cutMin < float.MaxValue) terms.cut = cutMin;
            if (floorMax > float.MinValue || cutMin < float.MaxValue)
            {
                // the land cut down to every road's back slope...
                if (cutMin < float.MaxValue) land = Mathf.Min(land, cutMin);
                // ...held up by every road's fill (the upper road's verge is
                // never cut down onto a neighbour's ledge)...
                if (floorMax > float.MinValue) { land = Mathf.Max(land, floorMax); terms.floor = floorMax; }
                terms.blended = land;
                // ...and never above the LOWEST cap this point is beside:
                // grass through a lower road's lanes is worse than a ledge
                if (capMin < float.MaxValue) { land = Mathf.Min(land, capMin); terms.protect = capMin; }
                baseY = land;
            }
            else terms.blended = baseY;
            if (deckProtect < float.MaxValue) { baseY = Mathf.Min(baseY, deckProtect); terms.deckProtect = deckProtect; }
            if (deckCap < float.MaxValue) { baseY = Mathf.Min(baseY, deckCap); terms.deckCap = deckCap; }
            terms.result = baseY;
            return baseY;
        }

        /// <summary>
        /// Is <paramref name="p"/>, whose projection on segment
        /// <paramref name="si"/> clamps to one of its ends, in the outer wedge
        /// of a bend that is structure on BOTH sides? The wedge outside a
        /// polyline vertex is exactly the set of points with no true
        /// perpendicular foot on either segment meeting there. At an interior
        /// vertex the other segment is this edge's own; at a node every other
        /// arm must be on structure at its end (a viaduct split into OSM ways,
        /// a fan on a deck) and give no true foot either. A structure END — a
        /// node with a grounded arm, the edge's run stopping at the vertex — is
        /// not a wedge: that is the disc that dug the approaches.
        ///
        /// The other segment's projection must clamp to the SHARED vertex, not
        /// to its far end: a point beyond the far end has no true foot on it
        /// either, but it is round that far vertex, not in this one's wedge.
        /// WP-11's densify put a vertex 2.4 m into Chestnut Lane's 9 m bridge
        /// over West Fork Twelvemile Creek, and a point on the grounded
        /// approach 2.9 m short of the deck (its first segment's far side)
        /// read as the wedge of that vertex: the deck's cap dug the land under
        /// the approach 1.8 m below the road (the WP-25 culvert audit's hole).
        /// </summary>
        static bool InStructureWedge(CityMap map, CityMap.Edge e, int si, bool atStart, Vector2 p)
        {
            int vi = atStart ? si : si + 1;
            int last = e.pts.Length - 1;
            if (vi > 0 && vi < last)
            {
                int oj = atStart ? si - 1 : si + 1;
                // atStart: the other segment ENDS at the vertex; else it starts there
                return ClampsAt(e.pts[oj], e.pts[oj + 1], p, atStart) && e.ElevatedAt(e.s[vi] + (atStart ? -0.5f : 0.5f));
            }
            int node = vi == 0 ? e.a : e.b;
            bool any = false;
            foreach (var oi in map.nodeEdges[node])
            {
                var o = map.edges[oi];
                if (o == e || o.a == o.b || o.pts.Length < 2) continue;
                bool fromA = o.a == node;
                if (!o.ElevatedAt(fromA ? 0f : o.length)) return false;
                int n = o.pts.Length;
                if (!(fromA ? ClampsAt(o.pts[0], o.pts[1], p, false) : ClampsAt(o.pts[n - 2], o.pts[n - 1], p, true))) return false;
                any = true;
            }
            return any;
        }

        /// <summary>Does <paramref name="p"/>'s projection on segment a-b
        /// clamp to <paramref name="b"/> (<paramref name="atB"/>) or to
        /// <paramref name="a"/>? A degenerate segment clamps to either.</summary>
        static bool ClampsAt(Vector2 a, Vector2 b, Vector2 p, bool atB)
        {
            var d = b - a;
            float L2 = d.sqrMagnitude;
            if (L2 < 1e-8f) return true;
            float t = Vector2.Dot(p - a, d) / L2;
            return atB ? t >= 1f : t <= 0f;
        }

        /// <summary>How far along a grounded road from one of its vertices a
        /// deck may begin for that vertex's disc to be an APPROACH's spill
        /// (<see cref="SpillsAtStructure"/>).</summary>
        public const float SpillReachM = 40f;

        /// <summary>
        /// Is vertex <paramref name="vi"/> of grounded edge
        /// <paramref name="e"/> a bridge approach's: a station of the edge on
        /// structure within <see cref="SpillReachM"/> of it along the edge
        /// (a deck in the middle of the way, W Trade St and State St), or, at
        /// a node, another arm on structure within that of the node (a deck
        /// that is its own way, Archdale Dr)? WP-25's channel takes the land
        /// from such a vertex's disc by a creek (<see cref="Ground"/>).
        /// </summary>
        static bool SpillsAtStructure(CityMap map, CityMap.Edge e, int vi)
        {
            if (StructureNear(e, e.s[vi], SpillReachM)) return true;
            if (vi != 0 && vi != e.pts.Length - 1) return false;
            int node = vi == 0 ? e.a : e.b;
            foreach (var oi in map.nodeEdges[node])
            {
                var o = map.edges[oi];
                if (o == e || o.stS == null) continue;
                if (StructureNear(o, o.a == node ? 0f : o.length, SpillReachM)) return true;
            }
            return false;
        }

        /// <summary>A station of <paramref name="e"/> on structure within
        /// <paramref name="r"/> of arc position <paramref name="at"/>?</summary>
        static bool StructureNear(CityMap.Edge e, float at, float r)
        {
            var st = e.stS;
            if (st == null || st.Length == 0 || e.stElev == null) return false;
            int lo = 0, hi = st.Length - 1;
            float from = at - r;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (st[mid] < from) lo = mid + 1; else hi = mid;
            }
            // one station back: ElevatedAt reads a span on structure when
            // either end of it is
            for (int i = Mathf.Max(0, lo - 1); i < st.Length && st[i] <= at + r; i++)
                if (e.stElev[i]) return true;
            return false;
        }

        static float DistToSeg(Vector2[] pts, int si, Vector2 p)
        {
            if (si + 1 >= pts.Length) si = Mathf.Max(0, pts.Length - 2);
            Vector2 a = pts[si], d = pts[si + 1] - a;
            float L2 = d.sqrMagnitude;
            float t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, d) / L2) : 0f;
            return Vector2.Distance(p, a + d * t);
        }

        /// <summary>Water surface height for a river point. The bed is carved
        /// 3.6 m; the surface sits 1.4 m up it, because the ground lattice is
        /// 8 m and a surface half a metre above the centreline's dip was
        /// under the grass everywhere but the one vertex that hit the
        /// centreline — creeks were invisible from every bridge. Lakes use
        /// their flat surfaceY instead.</summary>
        public static float RiverSurfaceY(float x, float z) => BaseY(x, z) - 3.6f + 1.4f;
    }
}
