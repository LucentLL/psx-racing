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
        public static bool SurveyLotsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SURVEYLOTS") != "0";
        public const string SurveyLotPlanFile = "charlotte_lotplan.bytes";
        /// <summary>How far a mouth reaches into its polygon past where the survey's polygon begins.</summary>
        const float SurveyMouthIntoM = 3.0f;
        /// <summary>A mouth longer than this from the game's road edge is not one (the polygon belongs to another street).</summary>
        const float SurveyMouthMaxM = 16f;

        public struct SurveyMouth { public int poly, edge; public float s, half, reach, s0, s1; public sbyte side; public byte flags; }

        public static class SurveyLotStats
        {
            public static int trimmed, footprintHoles, polys, com, drv, mouths, mouthsBuilt, mouthsJunction, mouthsFar, mouthsElevated, mouthsFrontageServed, coveredCells;
            public static float comM2, drvM2, walkM2;
            public static int walks;
            public static string report = "off";
        }

        static CityMap surveyMapFor;
        static float svCell; static int svGx0, svGz0, svGw, svGh; static byte[] svCov;
        static SurveyMouth[] svMouths;
        static Dictionary<long, List<int>> svMouthsByTile;
        static CityHouses.Driveway[] svDrive;      // built at the first tile build that asks (needs the trims)
        static byte[] svDriveState;                // 0 not yet, 1 built, 2 none

        /// <summary>The plan's path: <project>/CityPlan/charlotte_lotplan.bytes (editor and bake only).</summary>
        public static string SurveyLotPlanPath() => System.Environment.GetEnvironmentVariable("PSX_GM_LOTPLAN") is string pl0 && pl0.Length > 0 ? pl0 : Path.Combine(Path.GetDirectoryName(Application.dataPath), "CityPlan", SurveyLotPlanFile);

        /// <summary>The survey's paving and mouths join the map (CityMap.Parse, after the lot entrances). Off, or no plan:
        /// nothing changes.</summary>
        static CityMap.Lot[] svBaseLots;

        /// <summary>(tools) The switch flipped in-process: the map's lots back to their own, then the survey's added again
        /// when on; the lots' caches and the houses' decisions forgotten. Drop and rebuild the world's tiles after it.</summary>
        public static void SetSurveyLotsForTools(CityMap map, bool on)
        {
            if (svBaseLots != null) map.lots = svBaseLots;
            SurveyLotsOn = on;
            InstallSurveyLots(map); if (TracedStallsOn) TsInstall(map);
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
            SurveyLotStats.comM2 = SurveyLotStats.drvM2 = SurveyLotStats.walkM2 = 0f; SurveyLotStats.walks = 0;
            if (!SurveyLotsOn) { SurveyLotStats.report = "off"; return; }
            string path = SurveyLotPlanPath();
            // a player never holds the plan (the county's outlines stay out of it): its tiles come from the bake with the
            // lots in them, and what it plants itself reads the paved mask (below). Said once in the log, not a warning
            if (CityPlayerView)
            {
                SurveyLotStats.report = "in the baked tiles";
                Debug.Log("[SurveyLots] surveyed driveways and lots are in the baked tiles; live trees read the paved mask");
                return;
            }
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
                            holes = holes.ToArray(), holeKind = new byte[holes.Count], aisleOnly = kind >= 2, survey = kind,   // (ROADSALL-16) kind 3: a private walk or plaza of the paved Uptown disc (tools/city/lot_walks.py), concrete, no kerb
                        };
                        // the map's own buildings standing in the paving (the survey is newer or older than the map there):
                        // a hole round each, so the building stands on its ground and no paving runs under its walls
                        SvFootprintHoles(map, ring, lot.box, holes);
                        if (holes.Count != lot.holes.Length) { lot.holes = holes.ToArray(); lot.holeKind = new byte[holes.Count]; }
                        polyLot[i] = lots.Count;
                        lots.Add(lot);
                        float a = SvRingArea(ring); foreach (var h in holes) a -= SvRingArea(h);
                        if (kind == 3) { SurveyLotStats.walks++; SurveyLotStats.walkM2 += a; }
                        else if (kind == 2) { SurveyLotStats.drv++; SurveyLotStats.drvM2 += a; } else { SurveyLotStats.com++; SurveyLotStats.comM2 += a; }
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
                    if (SoftEdgeOn) SvReadFillers(r, lots);   // (GROUND-143)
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

        /// <summary>(GROUND-143) The plan's last section, "FILL" (tools/city/soft_lots.py; a plan without it: none): the pointed ends of the grass between two
        /// lots, or a lot and a wall. They come last of all lots, so every other surface goes first.</summary>
        static void SvReadFillers(BinaryReader r, List<CityMap.Lot> lots)
        {
            var st = r.BaseStream; if (st.Position + 8 > st.Length || new string(r.ReadChars(4)) != "FILL") { Debug.LogWarning("[SurveyLots] the plan has no fillers (tools/city/soft_lots.py)"); return; }
            int n = r.ReadInt32(), got = 0;
            try
            {
            for (int i = 0; i < n; i++)
            {
                byte kind = r.ReadByte(); int nr = r.ReadUInt16(); Vector2[] ring = null; var hs = new List<Vector2[]>();
                for (int j = 0; j < nr; j++) { var q = new Vector2[r.ReadUInt16()]; for (int v = 0; v < q.Length; v++) q[v] = new Vector2(r.ReadSingle(), r.ReadSingle()); if (j == 0) ring = q; else hs.Add(q); }
                if (ring == null || ring.Length < 3) continue; got++;
                lots.Add(new CityMap.Lot { ring = ring, box = CityStations.BoxOf(ring), u = Vector2.right, runFoot = System.Array.Empty<Vector2>(), runU = System.Array.Empty<Vector2>(), runN = System.Array.Empty<byte>(), holes = hs.ToArray(), holeKind = new byte[hs.Count], aisleOnly = kind >= 2, survey = kind, filler = true });
            }
            }
            catch (System.Exception ex) { Debug.LogWarning($"[SurveyLots] the plan's fillers are cut off after {got} of {n}: {ex.Message}"); }   // (what was read stays; the surveyed lots do too)
            Debug.Log($"[SurveyLots] {got} fillers between lots and walls");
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

        /// <summary>(ROADSALL-25) THE GROUND BETWEEN THE SURVEYED LOTS IS OPEN GROUND. The game's guesses - an asphalt yard in every
        /// commercial parcel, a 3 to 6 m concrete apron round every shop, a strip between two lots paved over - were made while nobody
        /// knew which ground is paved. Where the county surveyed it, what it did not draw is grass (Atando Avenue n6249: verge and
        /// yard are grass on the photograph, ours was asphalt from the walk to the walls). Uptown inside <see cref="G2UptownM"/> keeps its paved
        /// blocks. Part of PSX_CITY_SURVEYLOTS; PSX_CITY_SURVEYGROUND=0 takes this part out again.</summary>
        public static bool SurveyGroundOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SURVEYGROUND") != "0";
        const float SurveyApronM = 0.4f;   // (round a building: the foot of its wall)
        static bool SurveyGroundAt(CityMap map, Vector2 p) =>
            SurveyGroundOn && SurveyLotsOn && map != null && (p - map.uptown).sqrMagnitude > G2UptownM * G2UptownM && SurveyCoveredAt(map, p);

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
        //  THE ROADSIDE STRIP (round 4). A surveyed lot's outline is the
        //  county's; the road beside it is the game's, a metre or three wider
        //  or further over in places, so the paving ran up to the tarmac and
        //  took the ground the walk, the grass and the posts stand on (six
        //  sign and signal posts stood in new asphalt in 36 tiles). A surveyed
        //  commercial lot keeps off a road by its walk and StripPastWalkM, at
        //  a junction's corners by StripCornerM; a car crosses the strip at
        //  the mouths, which pave it.
        // ------------------------------------------------------------------
        const float StripMinM = 1.6f, StripPastWalkM = 1.2f, StripCornerM = 4.5f, StripCornerRunM = 20f;
        static readonly List<LotBand> tileStrips = new List<LotBand>(128);

        /// <summary>The strips of every road through the tile's lots (BuildLotBands' segments, gathered in
        /// <see cref="bandRanges"/>), either side of the centreline, to the road's ends: they close round a corner.</summary>
        static void SurveyRoadStrips(CityMap map)
        {
            foreach (var kv in bandRanges)
            {
                var e = map.edges[kv.Key]; bool ja = map.nodeEdges[e.a].Count >= 3, jb = map.nodeEdges[e.b].Count >= 3;
                foreach (var r in kv.Value)
                {
                    int n = Mathf.Max(1, Mathf.CeilToInt((r.y - r.x) / 6f));
                    for (int k = 0; k < n; k++)
                    {
                        float s0 = Mathf.Lerp(r.x, r.y, (float)k / n), s1 = Mathf.Lerp(r.x, r.y, (float)(k + 1) / n), sm = 0.5f * (s0 + s1);
                        if (e.ElevatedAt(sm) || TracedOn && OlTraced(map, e.PointAt(sm))) continue;   // (GROUND 12-31) beside a road laid as the survey drew it the lots end where the survey ends them
                        float corner = (ja && sm < StripCornerRunM) || (jb && e.length - sm < StripCornerRunM) ? StripCornerM : 0f;
                        float wP = Mathf.Max(corner, Mathf.Max(StripMinM, PlannedWalkW(map, e, 1, sm) + StripPast(map, e, 1, sm))), wM = Mathf.Max(corner, Mathf.Max(StripMinM, PlannedWalkW(map, e, -1, sm) + StripPast(map, e, -1, sm)));
                        float wP0 = wP, wP1 = wP, wM0 = wM, wM1 = wM;
                        if (SoftEdgeOn) { wP0 = SoftStripW(map, e, 1, s0, ja, jb); wP1 = SoftStripW(map, e, 1, s1, ja, jb); wM0 = SoftStripW(map, e, -1, s0, ja, jb); wM1 = SoftStripW(map, e, -1, s1, ja, jb); }   // (GROUND-143) no step in the lot's edge
                        Vector2 p0 = e.PointAt(s0), p1 = e.PointAt(s1), l0 = LineModel.SectionLeft(e, s0), l1 = LineModel.SectionLeft(e, s1);
                        LineModel.Extents(e, s0, out float m0, out float q0); LineModel.Extents(e, s1, out float m1, out float q1);
                        var poly = new[] { p0 - l0 * (m0 + wM0), p1 - l1 * (m1 + wM1), p1 + l1 * (q1 + wP1), p0 + l0 * (q0 + wP0) };
                        float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
                        foreach (var v in poly) { x0 = Mathf.Min(x0, v.x); z0 = Mathf.Min(z0, v.y); x1 = Mathf.Max(x1, v.x); z1 = Mathf.Max(z1, v.y); }
                        if (!MeetsSurveyLot(map, x0, z0, x1, z1)) continue;
                        tileStrips.Add(new LotBand { poly = poly, x0 = x0, z0 = z0, x1 = x1, z1 = z1 });
                    }
                }
            }
        }

        static bool MeetsSurveyLot(CityMap map, float x0, float z0, float x1, float z1)
        {
            foreach (int li in tileLots)
            {
                var L = map.lots[li]; if (L.survey != 1) continue;
                if (L.box.z >= x0 && L.box.x <= x1 && L.box.w >= z0 && L.box.y <= z1) return true;
            }
            return false;
        }

        static bool OnRoadStrip(Vector2 q)
        {
            foreach (var b in tileStrips)
                if (q.x >= b.x0 && q.x <= b.x1 && q.y >= b.z0 && q.y <= b.z1 && InRing(b.poly, q)) return true;
            return false;
        }

        /// <summary>(tools) The lots' and driveways' build counters since the last reset.</summary>
        public static string LotStatsLineForTools() =>
            $"lots {LotStats.lots}, lot pieces {LotStats.pieces} ({LotStats.lotM2:0} m2), driveway pieces {DriveStats.pieces} ({DriveStats.m2:0} m2), lot work {LotStats.ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency:0} ms";

        /// <summary>(tools) The plan's mouths, and one mouth's driveway (built now if it was not yet; null: none).</summary>
        public static int SurveyMouthCount => svMouths != null ? svMouths.Length : 0;
        public static SurveyMouth SurveyMouthForTools(int i) => svMouths[i];
        public static CityHouses.Driveway SurveyDriveForTools(CityMap map, CityMeshes.Trims trims, int i) =>
            SurveyLotsOn && svMouths != null && surveyMapFor == map && i >= 0 && i < svMouths.Length ? SurveyDrive(map, trims, i) : null;

        /// <summary>(GROUND-143, TODO 171) PSX_CITY_DRIVERULES = 1 / 0; the default is here. A mouth was judged by whoever asked first: the drawn junction
        /// (wider) refused 1,216 driveways that the rules' junction lets stand, and which of the two asked hung on the order of the tiles. Now the answer
        /// hangs on the driveway alone: a house's, or a lot's neck up to 12 m wide, is asked of the rules' junction (935 laid); a wider frontage or a
        /// guessed mouth of the DRAWN one. Over the county's photos, 84 places all over the city, 51 of them clear: right at 46; the rules' junction for
        /// all (= A) at 34, the drawn one for all (= B) at 17.</summary>
        public static bool DriveRulesOn = System.Environment.GetEnvironmentVariable("PSX_CITY_DRIVERULES") != "0";
        static readonly bool driveRulesA = System.Environment.GetEnvironmentVariable("PSX_CITY_DRIVERULES") == "A", driveRulesB = System.Environment.GetEnvironmentVariable("PSX_CITY_DRIVERULES") == "B";
        /// <summary>Is the mouth surely a driveway: a house's, or a neck of a lot no wider than a double lane (not a row of parking along the walk, not one placed by rule)?</summary>
        static bool SurveyMouthSure(CityMap map, in SurveyMouth m) => driveRulesA || !driveRulesB && (map.lots[m.poly].survey == 2 || (m.flags & 1) == 0 && m.s1 - m.s0 <= 12f);
        /// <summary>The drawn junctions' trims of the same city, once a tile build has made them (a player that builds no tiles never does: as asked).</summary>
        static Trims DrawnTrims(Trims t) => t != null && t.control == null && surfTrims != null && surfTrims.atA.Length == t.atA.Length ? surfTrims : t;
        /// <summary>The drawn junctions are made now: what was judged before them is judged again.</summary>
        static void SurveyDrivesAgain() { if (!DriveRulesOn || svDriveState == null) return; System.Array.Clear(svDriveState, 0, svDriveState.Length); System.Array.Clear(svDrive, 0, svDrive.Length); }
        static CityHouses.Driveway SurveyDrive(CityMap map, CityMeshes.Trims trims, int i)
        {
            if (svDriveState[i] != 0) return svDrive[i];
            if (DriveRulesOn) trims = !SurveyMouthSure(map, svMouths[i]) ? DrawnTrims(trims) : trims != null && trims.control != null ? trims.control : trims;   // (GROUND-143, TODO 171) the same answer whoever asks first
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
            if (TracedOn && OlTracedDrive(map, m, e, s, hw, i, out var od)) { if (od == null) return null; svDrive[i] = od; svDriveState[i] = 1; return od; }   // (GROUND 12-31) on a road laid as one surface
            // clear of a junction's fan, as the game's own driveways are (CityHouses.JunctionClearM)
            if (trims != null)
                for (int k = 0; k < 2; k++)
                {
                    int nd = k == 0 ? e.a : e.b;
                    if (!trims.patch[nd] || map.nodeEdges[nd].Count < 3) continue;
                    float along = k == 0 ? s : e.length - s;
                    if (along < trims.TrimAt(e, nd) + hw + CityHouses.FlareM + 1f)
                    {
                        if (Ground3On && G3SlideMouth(map, trims, i, e, ref s, ref hw)) break;   // (GROUND-1224) (clear of both ends)
                        SurveyLotStats.mouthsJunction++; return null;
                    }
                }
            var Q = e.PointAt(s); var tan = e.TangentAt(s);
            var left = LineModel.SectionLeft(e, s);
            LineModel.Extents(e, s, out float eM, out float eP);
            float sideS = m.side > 0 ? 1f : -1f;
            float edgeOff = sideS > 0f ? eP : eM;
            var nrm = left * sideS;
            float to = Mathf.Max(m.reach + SurveyMouthIntoM + LineModel.SplitTaperAt(e, s, m.side > 0 ? 1 : -1), edgeOff + 0.6f);   // (LANES 143) the lot steps back with a split's taper: the slab reaches on to it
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
