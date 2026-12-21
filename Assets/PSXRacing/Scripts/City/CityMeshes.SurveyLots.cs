using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  DRIVES-1221 (PSX_CITY_SURVEYLOTS=1, default OFF): DRIVEWAYS AND
    //  COMMERCIAL PAVING WHERE THE COUNTY SURVEYED THEM.
    //
    //  The plan (<project>/CityPlan/charlotte_lotplan.bytes, "PLOT" v1, made by
    //  tools/city/survey_lots.py from the county's Single Family Driveway and
    //  Commercial Paved layers; credit Mecklenburg County GIS) holds OUTLINE
    //  GEOMETRY, so it lives outside Assets: read at a bake, never packed into
    //  a player (the tile fingerprint covers it, CityTileBake.DataFiles).
    //
    //  * The paving polygons join map.lots after every other lot (OSM's, the
    //    stations', the entrances' own), so the lot machinery lays them: cut
    //    into the ground lattice, ON the lattice's own triangles (the paving
    //    IS the ground there: flush with the land round it, no sheet over it,
    //    no edge to see under), cut where a road's pavement or a junction fan
    //    lies, the ground showing in their holes. A commercial polygon is a
    //    full lot (not an aisle): where its edge meets the land, not a
    //    street's frontage, a mouth, a building or another lot, it carries
    //    the lots' 6 in concrete kerb (CityMeshes.Walks EmitLotCurbs). An OSM lot laid first keeps
    //    what it covers (its stalls with it). Driveways (kind 2) are the
    //    ground's pavement concrete, commercial paving (kind 1) the lots'
    //    asphalt, no stalls. Everything that keeps out of a lot keeps out of
    //    them: trees, poles, signs, lamps (RoadsideOccupancy), the interior
    //    fill houses (CityHouses.OnRealSite).
    //  * The MOUTHS: the county's parcel layers stop at the property line, so
    //    the paving across the verge and the walk is the game's. Each mouth is
    //    a driveway (CityHouses.Driveway) from THE GAME'S road edge to 0.8 m
    //    into the polygon, square to the street, the surveyed width: its curb
    //    cut, its apron and the walk across it are the existing driveway
    //    paths (ApronAt, the curb-cut wings, the walk backing).
    //  * The game's own invented house driveways stay only outside the
    //    survey's coverage (64 m cells, CoveredAt).
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool SurveyLotsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SURVEYLOTS") == "1";
        public const string SurveyLotPlanFile = "charlotte_lotplan.bytes";
        /// <summary>How far a mouth reaches into its polygon past where the survey's polygon begins.</summary>
        const float SurveyMouthIntoM = 3.0f;
        /// <summary>A mouth longer than this from the game's road edge is not one (the polygon belongs to another street).</summary>
        const float SurveyMouthMaxM = 16f;

        public struct SurveyMouth { public int poly, edge; public float s, half, reach, s0, s1; public sbyte side; public byte flags; }

        public static class SurveyLotStats
        {
            public static int trimmed, footprintHoles, polys, com, drv, mouths, mouthsBuilt, mouthsJunction, mouthsFar, mouthsElevated, mouthsFrontageServed, coveredCells;
            public static float comM2, drvM2;
            public static string report = "off";
        }

        static CityMap surveyMapFor;
        static float svCell; static int svGx0, svGz0, svGw, svGh; static byte[] svCov;
        static SurveyMouth[] svMouths;
        static Dictionary<long, List<int>> svMouthsByTile;
        static CityHouses.Driveway[] svDrive;      // built at the first tile build that asks (needs the trims)
        static byte[] svDriveState;                // 0 not yet, 1 built, 2 none

        /// <summary>The plan's path: <project>/CityPlan/charlotte_lotplan.bytes (editor and bake only).</summary>
        public static string SurveyLotPlanPath() => Path.Combine(Path.GetDirectoryName(Application.dataPath), "CityPlan", SurveyLotPlanFile);

        /// <summary>The survey's paving and mouths join the map (CityMap.Parse, after the lot entrances). Off, or no plan:
        /// nothing changes.</summary>
        static CityMap.Lot[] svBaseLots;

        /// <summary>(tools) The switch flipped in-process: the map's lots back to their own, then the survey's added again
        /// when on; the lots' caches and the houses' decisions forgotten. Drop and rebuild the world's tiles after it.</summary>
        public static void SetSurveyLotsForTools(CityMap map, bool on)
        {
            if (svBaseLots != null) map.lots = svBaseLots;
            SurveyLotsOn = on;
            InstallSurveyLots(map);
            lotMapFor = null;
            CityHouses.ResetForTools();
        }

        public static void InstallSurveyLots(CityMap map)
        {
            svBaseLots = map.lots;
            surveyMapFor = null; svCov = null; svMouths = null; svMouthsByTile = null; svDrive = null; svDriveState = null;
            map.surveyLotsFrom = -1;
            SurveyLotStats.trimmed = SurveyLotStats.footprintHoles = SurveyLotStats.polys = SurveyLotStats.com = SurveyLotStats.drv = SurveyLotStats.mouths = 0;
            SurveyLotStats.mouthsBuilt = SurveyLotStats.mouthsJunction = SurveyLotStats.mouthsFar = SurveyLotStats.mouthsElevated = SurveyLotStats.mouthsFrontageServed = 0;
            SurveyLotStats.comM2 = SurveyLotStats.drvM2 = 0f;
            if (!SurveyLotsOn) { SurveyLotStats.report = "off"; return; }
            string path = SurveyLotPlanPath();
            if (!File.Exists(path))
            {
                SurveyLotStats.report = "no plan";
                Debug.LogWarning("[SurveyLots] " + path + " missing (tools\\county-pavement.ps1 -LotPlan): no surveyed lots or driveways; the game's own driveways");
                return;
            }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var lots = new List<CityMap.Lot>(map.lots ?? System.Array.Empty<CityMap.Lot>());
            int from = lots.Count;
            var mouths = new List<SurveyMouth>();
            try
            {
                using (var r = new BinaryReader(new MemoryStream(File.ReadAllBytes(path))))
                {
                    if (new string(r.ReadChars(4)) != "PLOT" || r.ReadInt32() != 1) throw new System.Exception("not PLOT v1");
                    int ne = r.ReadInt32();
                    if (ne != map.edges.Length) throw new System.Exception($"made for {ne} edges, the map has {map.edges.Length}");
                    svCell = r.ReadSingle(); svGx0 = r.ReadInt32(); svGz0 = r.ReadInt32(); svGw = r.ReadInt32(); svGh = r.ReadInt32();
                    svCov = r.ReadBytes((svGw * svGh + 7) / 8);
                    int np = r.ReadInt32();
                    var polyLot = new int[np];
                    for (int i = 0; i < np; i++)
                    {
                        byte kind = r.ReadByte();
                        int nr = r.ReadUInt16();
                        Vector2[] ring = null; var holes = new List<Vector2[]>();
                        for (int k = 0; k < nr; k++)
                        {
                            int n = r.ReadUInt16();
                            var q = new Vector2[n];
                            for (int j = 0; j < n; j++) q[j] = new Vector2(r.ReadSingle(), r.ReadSingle());
                            if (k == 0) ring = q; else holes.Add(q);
                        }
                        int nRuns = r.ReadByte();
                        var rf = new Vector2[nRuns]; var ru = new Vector2[nRuns]; var rn = new byte[nRuns];
                        for (int k = 0; k < nRuns; k++) { rf[k] = new Vector2(r.ReadSingle(), r.ReadSingle()); ru[k] = new Vector2(r.ReadSingle(), r.ReadSingle()).normalized; rn[k] = r.ReadByte(); }
                        polyLot[i] = -1;
                        if (ring == null || ring.Length < 3) continue;
                        float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
                        foreach (var q in ring) { x0 = Mathf.Min(x0, q.x); z0 = Mathf.Min(z0, q.y); x1 = Mathf.Max(x1, q.x); z1 = Mathf.Max(z1, q.y); }
                        var lot = new CityMap.Lot
                        {
                            ring = ring, box = new Vector4(x0, z0, x1, z1), u = nRuns > 0 ? ru[0] : Vector2.right,
                            runFoot = rf, runN = rn, runU = ru,
                            holes = holes.ToArray(), holeKind = new byte[holes.Count], aisleOnly = kind == 2, survey = kind,
                        };
                        // the map's own buildings standing in the paving (the survey is newer or older than the map there):
                        // a hole round each, so the building stands on its ground and no paving runs under its walls
                        SvFootprintHoles(map, ring, lot.box, holes);
                        if (holes.Count != lot.holes.Length) { lot.holes = holes.ToArray(); lot.holeKind = new byte[holes.Count]; }
                        polyLot[i] = lots.Count;
                        lots.Add(lot);
                        float a = SvRingArea(ring); foreach (var h in holes) a -= SvRingArea(h);
                        if (kind == 2) { SurveyLotStats.drv++; SurveyLotStats.drvM2 += a; } else { SurveyLotStats.com++; SurveyLotStats.comM2 += a; }
                    }
                    int nm = r.ReadInt32();
                    for (int i = 0; i < nm; i++)
                    {
                        var m = new SurveyMouth { poly = r.ReadInt32(), edge = r.ReadInt32(), s = r.ReadSingle(), side = r.ReadSByte(), half = r.ReadSingle(),
                                                  reach = r.ReadSingle(), s0 = r.ReadSingle(), s1 = r.ReadSingle(), flags = r.ReadByte() };
                        if (m.edge < 0 || m.edge >= map.edges.Length || m.poly < 0 || m.poly >= np || polyLot[m.poly] < 0) continue;
                        m.poly = polyLot[m.poly];
                        mouths.Add(m);
                    }
                    // the map's own lots trimmed to the survey (plan v1 files without the section: none)
                    if (r.BaseStream.Position + 4 <= r.BaseStream.Length)
                    {
                        int osmEnd = map.stationLotsFrom >= 0 ? map.stationLotsFrom : from;
                        int nt = r.ReadInt32();
                        var extra = new List<CityMap.Lot>();
                        for (int t = 0; t < nt; t++)
                        {
                            int li = r.ReadInt32(); int npc = r.ReadUInt16();
                            var pieces = new List<(Vector2[] ring, List<Vector2[]> holes)>();
                            for (int k = 0; k < npc; k++)
                            {
                                int nr = r.ReadUInt16(); Vector2[] ring = null; var hs = new List<Vector2[]>();
                                for (int j = 0; j < nr; j++)
                                {
                                    int n = r.ReadUInt16(); var q = new Vector2[n];
                                    for (int v = 0; v < n; v++) q[v] = new Vector2(r.ReadSingle(), r.ReadSingle());
                                    if (j == 0) ring = q; else hs.Add(q);
                                }
                                if (ring != null && ring.Length >= 3) pieces.Add((ring, hs));
                            }
                            if (li < 0 || li >= osmEnd || pieces.Count == 0) continue;
                            var old = lots[li];
                            for (int k = 0; k < pieces.Count; k++)
                            {
                                var hs = new List<Vector2[]>(old.holes); var hk = new List<byte>(old.holeKind);
                                foreach (var h in pieces[k].holes) { hs.Add(h); hk.Add(0); }
                                var nl = new CityMap.Lot
                                {
                                    ring = pieces[k].ring, box = CityStations.BoxOf(pieces[k].ring), u = old.u, runFoot = old.runFoot, runN = old.runN, runU = old.runU,
                                    holes = hs.ToArray(), holeKind = hk.ToArray(), aisleOnly = old.aisleOnly,
                                };
                                if (k == 0) lots[li] = nl; else extra.Add(nl);
                            }
                            SurveyLotStats.trimmed++;
                        }
                        lots.AddRange(extra);
                    }
                }
            }
            catch (System.Exception ex)
            {
                SurveyLotStats.report = "unreadable";
                Debug.LogWarning("[SurveyLots] " + SurveyLotPlanFile + " not used: " + ex.Message);
                svCov = null;
                return;
            }
            map.lots = lots.ToArray();
            map.surveyLotsFrom = from;
            svMouths = mouths.ToArray();
            svMouthsByTile = new Dictionary<long, List<int>>();
            for (int i = 0; i < svMouths.Length; i++)
            {
                var e = map.edges[svMouths[i].edge];
                var p = e.PointAt(Mathf.Clamp(svMouths[i].s, 0f, e.length));
                // a mouth reaches at most SurveyMouthMaxM + the road's half from its centreline point: index it by that box
                float rr = SurveyMouthMaxM + e.HalfMax + 4f;
                for (int tx = Mathf.FloorToInt((p.x - rr) / TileSize); tx <= Mathf.FloorToInt((p.x + rr) / TileSize); tx++)
                    for (int tz = Mathf.FloorToInt((p.y - rr) / TileSize); tz <= Mathf.FloorToInt((p.y + rr) / TileSize); tz++)
                    {
                        long k = LotTileKey(tx, tz);
                        if (!svMouthsByTile.TryGetValue(k, out var l)) svMouthsByTile[k] = l = new List<int>(8);
                        l.Add(i);
                    }
            }
            svDrive = new CityHouses.Driveway[svMouths.Length];
            svDriveState = new byte[svMouths.Length];
            int cov = 0; foreach (var b in svCov) for (int k = 0; k < 8; k++) if ((b & (1 << k)) != 0) cov++;
            SurveyLotStats.polys = lots.Count - from; SurveyLotStats.mouths = svMouths.Length; SurveyLotStats.coveredCells = cov;
            surveyMapFor = map;
            lotMapFor = null;   // the lots' tile index and caches are rebuilt with them
            SurveyLotStats.report = $"{SurveyLotStats.com} commercial paving polygons ({SurveyLotStats.comM2 / 1e6f:0.00} km2), {SurveyLotStats.drv} driveways ({SurveyLotStats.drvM2 / 1e6f:0.00} km2), {svMouths.Length} mouths, {cov} surveyed 64 m cells, {SurveyLotStats.footprintHoles} map buildings cut out of the paving, {SurveyLotStats.trimmed} of the map's own lots trimmed to the survey";
            Debug.Log($"[SurveyLots] lot plan loaded in {clock.ElapsedMilliseconds} ms: {SurveyLotStats.report} (PSX_CITY_SURVEYLOTS on)");
        }

        static readonly HashSet<int> svHoleSeen = new HashSet<int>();
        static void SvFootprintHoles(CityMap map, Vector2[] ring, Vector4 b, List<Vector2[]> holes)
        {
            svHoleSeen.Clear();   // per lot: a footprint listed in several tiles is cut once
            if (map.footprints == null) return;
            for (int tx = Mathf.FloorToInt(b.x / TileSize); tx <= Mathf.FloorToInt(b.z / TileSize); tx++)
                for (int tz = Mathf.FloorToInt(b.y / TileSize); tz <= Mathf.FloorToInt(b.w / TileSize); tz++)
                {
                    var fl = map.FootprintsInTile(tx, tz);
                    if (fl == null) continue;
                    foreach (int fi in fl)
                    {
                        var f = map.footprints[fi];
                        if (f == null || f.replaced || f.pts == null || f.pts.Length < 3) continue;
                        var c = f.centre;
                        if (svHoleSeen.Contains(fi)) continue;
                        bool hit = c.x >= b.x && c.x <= b.z && c.y >= b.y && c.y <= b.w && InRing(ring, c);
                        if (!hit) foreach (var q in f.pts) if (q.x >= b.x && q.x <= b.z && q.y >= b.y && q.y <= b.w && InRing(ring, q)) { hit = true; break; }
                        if (!hit) foreach (var q in ring) if (InRing(f.pts, q)) { hit = true; break; }
                        if (!hit) continue;
                        holes.Add(f.pts);
                        svHoleSeen.Add(fi);
                        SurveyLotStats.footprintHoles++;
                    }
                }
        }

        static float SvRingArea(Vector2[] r)
        {
            float a = 0f;
            for (int i = 0, j = r.Length - 1; i < r.Length; j = i++) a += r[j].x * r[i].y - r[i].x * r[j].y;
            return Mathf.Abs(0.5f * a);
        }

        /// <summary>(switch on) Is the plan point on surveyed paving (a survey lot or driveway, not in a hole) or within
        /// <paramref name="pad"/> of it? A street lamp or a furniture post is not stood there (it moves on by its own rule).</summary>
        public static bool SurveyPavedAt(CityMap map, Vector2 p, float pad)
        {
            if (!SurveyLotsOn || surveyMapFor != map || map.surveyLotsFrom < 0) return false;
            for (int k = 0; k < 5; k++)
            {
                var q = p + (k == 0 ? Vector2.zero : k == 1 ? new Vector2(pad, 0f) : k == 2 ? new Vector2(-pad, 0f) : k == 3 ? new Vector2(0f, pad) : new Vector2(0f, -pad));
                var ll = LotsInTile(map, Mathf.FloorToInt(q.x / TileSize), Mathf.FloorToInt(q.y / TileSize));
                if (ll == null) continue;
                foreach (int li in ll)
                {
                    var L = map.lots[li]; if (L.survey == 0) continue;
                    var b = L.box; if (q.x < b.x || q.x > b.z || q.y < b.y || q.y > b.w || !InRing(L.ring, q)) continue;
                    bool hole = false; foreach (var h in L.holes) if (InRing(h, q)) { hole = true; break; }
                    if (!hole) return true;
                }
            }
            return false;
        }

        // ------------------------------------------------------------------
        //  THE PAVED MASK (round 3): Resources/charlotte_lotmask.bytes ("PLMK"
        //  v1, tools/city/lot_mask.py): which 4 m cells are surveyed paving -
        //  no outline, so it MAY ship. Read where the lot plan is not (a
        //  player): the roadside mask marks those cells, so trees planted
        //  live (a device whose tree density differs from the bake's) and
        //  signs stand off the paving the baked tiles carry.
        // ------------------------------------------------------------------
        static Dictionary<long, byte[]> svMask; static bool svMaskTried; static float svMaskCell = 4f; static int svMaskBC = 16;
        /// <summary>(tools) Read the mask even where the plan is loaded (a player's view of the city).</summary>
        public static bool SurveyMaskModeForTools;

        static bool EnsureSurveyMask()
        {
            if (svMaskTried) return svMask != null;
            svMaskTried = true;
            var ta = Resources.Load<TextAsset>("charlotte_lotmask");
            if (ta == null) return false;
            try
            {
                using (var r = new BinaryReader(new MemoryStream(ta.bytes)))
                {
                    if (new string(r.ReadChars(4)) != "PLMK" || r.ReadInt32() != 1) return false;
                    svMaskCell = r.ReadSingle(); svMaskBC = r.ReadInt32(); int n = r.ReadInt32();
                    svMask = new Dictionary<long, byte[]>(n);
                    int nb = (svMaskBC * svMaskBC + 7) / 8;
                    for (int i = 0; i < n; i++) { int bx = r.ReadInt32(), bz = r.ReadInt32(); svMask[((long)bx << 32) ^ (uint)bz] = r.ReadBytes(nb); }
                }
            }
            catch (System.Exception ex) { Debug.LogWarning("[SurveyLots] charlotte_lotmask.bytes unreadable: " + ex.Message); svMask = null; }
            finally { Resources.UnloadAsset(ta); }
            return svMask != null;
        }

        /// <summary>Is the point in a surveyed paved cell of the mask?</summary>
        public static bool SurveyMaskAt(Vector2 p)
        {
            if (!EnsureSurveyMask()) return false;
            int ix = Mathf.FloorToInt(p.x / svMaskCell), iz = Mathf.FloorToInt(p.y / svMaskCell);
            int bx = Mathf.FloorToInt((float)ix / svMaskBC), bz = Mathf.FloorToInt((float)iz / svMaskBC);
            if (!svMask.TryGetValue(((long)bx << 32) ^ (uint)bz, out var bits)) return false;
            int i = (iz - bz * svMaskBC) * svMaskBC + (ix - bx * svMaskBC);
            return (bits[i >> 3] & (1 << (i & 7))) != 0;
        }

        /// <summary>Should the roadside mask read the paved mask (switch on, and the lot plan not loaded - a player, or
        /// the tools' player view)?</summary>
        public static bool SurveyMaskWanted(CityMap map) => SurveyLotsOn && (SurveyMaskModeForTools || map.surveyLotsFrom < 0);

        /// <summary>The paved mask's cells inside [min, max] (world), as cell centres (RoadsideOccupancy marks them).</summary>
        public static void SurveyMaskCells(Vector2 min, Vector2 max, List<Vector2> into)
        {
            into.Clear();
            if (!EnsureSurveyMask()) return;
            int ix0 = Mathf.FloorToInt(min.x / svMaskCell), ix1 = Mathf.FloorToInt(max.x / svMaskCell);
            int iz0 = Mathf.FloorToInt(min.y / svMaskCell), iz1 = Mathf.FloorToInt(max.y / svMaskCell);
            for (int iz = iz0; iz <= iz1; iz++)
                for (int ix = ix0; ix <= ix1; ix++)
                {
                    int bx = Mathf.FloorToInt((float)ix / svMaskBC), bz = Mathf.FloorToInt((float)iz / svMaskBC);
                    if (!svMask.TryGetValue(((long)bx << 32) ^ (uint)bz, out var bits)) { ix = (bx + 1) * svMaskBC - 1; continue; }
                    int i = (iz - bz * svMaskBC) * svMaskBC + (ix - bx * svMaskBC);
                    if ((bits[i >> 3] & (1 << (i & 7))) != 0) into.Add(new Vector2((ix + 0.5f) * svMaskCell, (iz + 0.5f) * svMaskCell));
                }
        }

        /// <summary>Did the county survey this point's 64 m cell (so the game invents no driveway there)?</summary>
        public static bool SurveyCoveredAt(CityMap map, Vector2 p)
        {
            if (!SurveyLotsOn || svCov == null || surveyMapFor != map) return false;
            int ix = Mathf.FloorToInt(p.x / svCell) - svGx0, iz = Mathf.FloorToInt(p.y / svCell) - svGz0;
            if (ix < 0 || iz < 0 || ix >= svGw || iz >= svGh) return false;
            int i = iz * svGw + ix;
            return (svCov[i >> 3] & (1 << (i & 7))) != 0;
        }

        /// <summary>Every surveyed mouth's driveway that reaches the rectangle (built now if it was not yet).</summary>
        public static void SurveyMouthsNear(CityMap map, CityMeshes.Trims trims, Vector2 min, Vector2 max, List<CityHouses.Driveway> into)
        {
            if (!SurveyLotsOn || svMouths == null || surveyMapFor != map) return;
            var seen = new HashSet<int>();
            for (int tx = Mathf.FloorToInt(min.x / TileSize); tx <= Mathf.FloorToInt(max.x / TileSize); tx++)
                for (int tz = Mathf.FloorToInt(min.y / TileSize); tz <= Mathf.FloorToInt(max.y / TileSize); tz++)
                {
                    if (!svMouthsByTile.TryGetValue(LotTileKey(tx, tz), out var l)) continue;
                    foreach (int i in l)
                    {
                        if (!seen.Add(i)) continue;
                        var d = SurveyDrive(map, trims, i);
                        if (d == null || d.max.x < min.x || d.min.x > max.x || d.max.y < min.y || d.min.y > max.y) continue;
                        into.Add(d);
                    }
                }
        }

        // ------------------------------------------------------------------
        //  THE APRON RAMP (round 2). The control drive (switch off, the game's
        //  own driveways) kicked as hard as the survey's: the cause is shared.
        //  A driveway is laid ON the lattice, which the road's corridor holds
        //  10 cm under the tarmac, while the walk across its mouth stands on
        //  the curb cut's lip: its back 0.2-0.3 m over the driveway behind it,
        //  a ledge the front wheels drop off (logged: 0.28 m at Damask Drive).
        //  With the switch on, every driveway mouth of the tile (the survey's
        //  and the game's own) gets a concrete ramp from the walk's back as
        //  BUILT (the top of every surface already laid across the mouth,
        //  per 0.25 m: curb cut, walk, verge, backing) down at 1:10 to the
        //  driveway, never under the ground, its sides closed down to the
        //  land (a solid, nothing to see under).
        // ------------------------------------------------------------------
        const float RampGrade = 0.10f, RampMinDropM = 0.03f;
        public static int RampsLaid, RampsNoWalk;

        static readonly float[] rampTop = new float[48], rampSide = new float[48];
        static void EmitSurveyRamps(CityMap map, TileMeshes tm, Vector2 min)
        {
#if UNITY_EDITOR
            if (MouthDumpTo != null) { MouthDumpTile(map, tm, min); return; }
#endif
            if (!SurveyLotsOn || tileDrives.Count == 0) return;
            var o = tm.origin; var pb = buckets[(int)Slot.Pavement];
            const float Bin = 0.25f; int nb = rampTop.Length;
            foreach (var d in tileDrives)
            {
                if (d.toLot) continue;
                if (d.foot.x < min.x || d.foot.x >= min.x + TileSize || d.foot.y < min.y || d.foot.y >= min.y + TileSize) continue;
                var tan = (d.quad[1] - d.quad[0]); float hw = 0.5f * tan.magnitude; if (hw < 0.5f) continue; tan /= 2f * hw;
                var mid0 = 0.5f * (d.quad[0] + d.quad[1]);
                var nrm = d.nrm;
                Vector2 P(float u, float a) => mid0 + nrm * u + tan * a;
                float yRef = LatticeY(map, mid0.x, mid0.y) + 0.10f;
                // the top of everything already built across the mouth (road edge, gutter, curb cut, walk, verge, backing),
                // per 0.25 m out from the road's edge
                for (int k = 0; k < nb; k++) { rampTop[k] = float.NegativeInfinity; rampSide[k] = float.NegativeInfinity; }
                for (int bi = 0; bi < buckets.Length; bi++)
                {
                    var bk = buckets[bi];
                    if (bk == null || bk.v.Count == 0) continue;
                    // the ground's own surfaces only: no wall, roof, foundation, structure or water (a house's pad at the
                    // driveway's end raised the first ramp into a block against its wall)
                    if (bi == (int)Slot.Concrete || bi == (int)Slot.Water || (bi >= (int)Slot.FacadeTower && bi <= (int)Slot.RoofFlat) ||
                        bi == (int)Slot.Structure || bi == (int)Slot.Crown || bi == (int)Slot.HousePaint) continue;
                    var vs = bk.v;
                    for (int i = 0; i < vs.Count; i++)
                    {
                        var v = vs[i]; var q = new Vector2(v.x + o.x, v.z + o.z) - mid0;
                        float u = Vector2.Dot(q, nrm); if (u < -0.3f || u >= Mathf.Min(nb * Bin, d.len + 4f)) continue; if (u < 0f) u = 0f;
                        float aa = Mathf.Abs(Vector2.Dot(q, tan));
                        if (aa > hw + 1.5f) continue;
                        float y = v.y + o.y; if (y > yRef + 0.6f || y < yRef - 1.5f) continue;
                        int k = (int)(u / Bin);
                        if (aa <= hw * 0.8f) { if (y > rampTop[k]) rampTop[k] = y; }
                        else if (aa > hw && y > rampSide[k]) rampSide[k] = y;   // the land just beside the driveway
                    }
                }
                // the ramp: the upper envelope of every surface across the mouth and the land just beside it, never
                // rising or falling faster than 1:10 either way (round 3: the verge meets the driveway's edge, no slot)
                int k0 = -1, k1 = -1;
                var hs = new float[nb]; var lat = new float[nb];
                for (int k = 0; k < nb; k++)
                {
                    var c = P((k + 0.5f) * Bin, 0f); lat[k] = LatticeY(map, c.x, c.y);
                    float best = float.NegativeInfinity;
                    for (int j = 0; j < nb; j++)
                    {
                        float t = Mathf.Max(rampTop[j], rampSide[j]); if (float.IsNegativeInfinity(t)) continue;
                        best = Mathf.Max(best, t - RampGrade * Bin * Mathf.Abs(k - j));
                    }
                    hs[k] = best;
                }
                for (int k = 0; k < nb; k++)
                {
                    float h = hs[k];
                    bool dip = float.IsNegativeInfinity(rampTop[k]) || h > rampTop[k] + 0.015f;
                    if (k0 < 0 && dip && h > lat[k] + 0.015f) k0 = Mathf.Max(0, k - 1);
                    if (k0 >= 0 && h > lat[k] + 0.005f) k1 = k;
                    if (k0 >= 0 && h <= lat[k] + 0.005f) break;
                }
                if (k0 < 0) continue;
                k1 = Mathf.Min(nb - 1, k1 + 1);
                for (int k = k0; k < k1; k++)
                {
                    float ua = k * Bin + 0.5f * Bin, ub = (k + 1) * Bin + 0.5f * Bin;
                    float ha = Mathf.Max(hs[k], lat[k] + 0.005f), hb2 = Mathf.Max(hs[k + 1], lat[k + 1] + 0.005f);
                    Vector2 la = P(ua, -hw), ra = P(ua, hw), lb = P(ub, -hw), rb = P(ub, hw);
                    Vector3 W(Vector2 w, float y) => new Vector3(w.x - o.x, Mathf.Max(y, LatticeY(map, w.x, w.y) + 0.005f) - o.y, w.y - o.z);
                    Vector3 G(Vector2 w) => new Vector3(w.x - o.x, LatticeY(map, w.x, w.y) - 0.05f - o.y, w.y - o.z);
                    Vector2 U(Vector2 w) => GroundUV(true, w.x, w.y);
                    pb.Up(W(la, ha), W(ra, ha), W(rb, hb2), W(lb, hb2), U(la), U(ra), U(rb), U(lb));
                    foreach (var (s0, s1) in new[] { (la, lb), (ra, rb) })
                    {
                        Vector3 t0 = W(s0, ha), t1 = W(s1, hb2), g0 = G(s0), g1 = G(s1);
                        var uv0 = new Vector2(ua * 0.25f, 0f); var uv1 = new Vector2(ub * 0.25f, 0f); var uv2 = new Vector2(ub * 0.25f, 0.1f); var uv3 = new Vector2(ua * 0.25f, 0.1f);
                        pb.Quad(g0, g1, t1, t0, uv0, uv1, uv2, uv3);
                        pb.Quad(g0, t0, t1, g1, uv0, uv3, uv2, uv1);
                    }
                }
                RampsLaid++;
            }
        }

        /// <summary>(tools) The lots' and driveways' build counters since the last reset.</summary>
        public static string LotStatsLineForTools() =>
            $"lots {LotStats.lots}, lot pieces {LotStats.pieces} ({LotStats.lotM2:0} m2), driveway pieces {DriveStats.pieces} ({DriveStats.m2:0} m2), lot work {LotStats.ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency:0} ms";

        /// <summary>(tools) The plan's mouths, and one mouth's driveway (built now if it was not yet; null: none).</summary>
        public static int SurveyMouthCount => svMouths != null ? svMouths.Length : 0;
        public static SurveyMouth SurveyMouthForTools(int i) => svMouths[i];
        public static CityHouses.Driveway SurveyDriveForTools(CityMap map, CityMeshes.Trims trims, int i) =>
            SurveyLotsOn && svMouths != null && surveyMapFor == map && i >= 0 && i < svMouths.Length ? SurveyDrive(map, trims, i) : null;

        static CityHouses.Driveway SurveyDrive(CityMap map, CityMeshes.Trims trims, int i)
        {
            if (svDriveState[i] != 0) return svDrive[i];
            svDriveState[i] = 2;
            var m = svMouths[i];
            var e = map.edges[m.edge];
            float s = Mathf.Clamp(m.s, 0f, e.length);
            if (e.ElevatedAt(s)) { SurveyLotStats.mouthsElevated++; return null; }
            // a frontage mouth (placed by rule) gives way to an entrance the map or the stations already cut in its span
            if ((m.flags & 1) != 0 && map.lotEntrances != null)
                foreach (var en in map.lotEntrances)
                    if (en.edge == m.edge && en.side == m.side && en.s >= m.s0 - 5f && en.s <= m.s1 + 5f) { SurveyLotStats.mouthsFrontageServed++; return null; }
            float hw = Mathf.Max(1.2f, m.half);
            // clear of a junction's fan, as the game's own driveways are (CityHouses.JunctionClearM)
            if (trims != null)
                for (int k = 0; k < 2; k++)
                {
                    int nd = k == 0 ? e.a : e.b;
                    if (!trims.patch[nd] || map.nodeEdges[nd].Count < 3) continue;
                    float along = k == 0 ? s : e.length - s;
                    if (along < trims.TrimAt(e, nd) + hw + CityHouses.FlareM + 1f) { SurveyLotStats.mouthsJunction++; return null; }
                }
            var Q = e.PointAt(s); var tan = e.TangentAt(s);
            var left = LineModel.SectionLeft(e, s);
            LineModel.Extents(e, s, out float eM, out float eP);
            float sideS = m.side > 0 ? 1f : -1f;
            float edgeOff = sideS > 0f ? eP : eM;
            var nrm = left * sideS;
            float to = Mathf.Max(m.reach + SurveyMouthIntoM, edgeOff + 0.6f);
            if (to - edgeOff > SurveyMouthMaxM) { SurveyLotStats.mouthsFar++; return null; }
            var F = Q + nrm * edgeOff;
            var T = Q + nrm * to;
            float len = to - edgeOff;
            var d = new CityHouses.Driveway { foot = F, target = T, nrm = nrm, along = tan, edge = e.index, s = s, len = len, owner = -1 - i };
            // anticlockwise, as CityHouses.MakeDrive lays its quads
            Vector2 a = F - tan * hw, b = F + tan * hw, c = T + tan * hw, dd = T - tan * hw;
            if (sideS > 0f) { d.quad[0] = a; d.quad[1] = b; d.quad[2] = c; d.quad[3] = dd; }
            else { d.quad[0] = b; d.quad[1] = a; d.quad[2] = dd; d.quad[3] = c; }
            float fw = hw + CityHouses.FlareM, fr = Mathf.Min(CityHouses.FlareRunM, len);
            Vector2 fa = F - tan * fw, fb = F + tan * fw, fc = F + nrm * fr + tan * hw, fd = F + nrm * fr - tan * hw;
            if (sideS > 0f) { d.flare[0] = fa; d.flare[1] = fb; d.flare[2] = fc; d.flare[3] = fd; }
            else { d.flare[0] = fb; d.flare[1] = fa; d.flare[2] = fd; d.flare[3] = fc; }
            d.min = Vector2.Min(Vector2.Min(Vector2.Min(fa, fb), Vector2.Min(c, dd)), Vector2.Min(a, b));
            d.max = Vector2.Max(Vector2.Max(Vector2.Max(fa, fb), Vector2.Max(c, dd)), Vector2.Max(a, b));
            svDrive[i] = d; svDriveState[i] = 1;
            SurveyLotStats.mouthsBuilt++;
            return d;
        }
    }
}
