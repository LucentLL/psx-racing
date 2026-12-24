using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// THE KEPT GROUND (SMALL BUILDINGS, 2026-12-23). The building letters move houses, lawns, filling stations and car parks, and the height grid
    /// follows them; the rail, the noise walls and the bridges' feet stand on that grid, so a raised lawn beside the line moved the whole track
    /// (99 tiles). The owner's rule is the other way round: the track keeps its grade and the ground comes to it. So with any letter on, every grid
    /// corner within reach of a rail line, a noise wall, a bridge, a creek's banks or a lot's entrance has the height it has with the letters off, and the track's solve asks the car
    /// parks that lay under it then. A street's kerb and walk (none, roll, upright) likewise: they ask what is built beside the street, and a house
    /// moved back gave whole streets another kerb. Both come from Resources/charlotte_keepground.bytes, our own derived numbers (Editor/BldgKeepGround.cs makes it,
    /// with the letters off, after the last change of the roads). Never read with the letters off.
    /// </summary>
    public static partial class CityHouses
    {
        public const string KeepResName = "charlotte_keepground";
        const uint KeepMagic = 0x3550454Bu;   // "KEP5"
        /// <summary>How far from a line's middle, a wall or a deck's edge a corner is kept (the bed's and the feet's widest reach, and a cell's diagonal).</summary>
        public const float KeepReachM = 26f;
        /// <summary>A grid cell's diagonal: every corner whose cell a point can lie in.</summary>
        const float KeepCellM = 11.4f;
        static bool KeepWanted => CityMeshes.SmallBldg3On || CityMeshes.SmallBldg3StripOn || CityMeshes.SmallBldg3Kinds || CityMeshes.SmallBldg3Flats || CityStations.CanopyOn;
        static CityMap keepFor; static bool keepRead; static long[] keepK; static float[] keepY, keepN; static HashSet<long> keepSlab; static byte[] keepCls; static float[] keepSum; const int KeepGroups = 512;
        public static string KeepReport = "";
        /// <summary>Tools: the file's bytes from elsewhere (CITYSIM), or an empty array for "as if there were none".</summary>
        public static byte[] KeepBytes;
        /// <summary>Tools: more places to keep (a driveway's mouth on the street's edge: its first 12 m; and single grid corners ix, iz), measured: where a raised lawn made a home's driveway steeper than 15 % or moved the walk it crosses
        /// (tools: BldgIdent.Tops with the letters off and on, keepcorners.py; the list lies beside the road plans, never in the repo).</summary>
        public static List<Vector2> KeepMouths; public static List<Vector2Int> KeepExtra;
        /// <summary>Tools: the rail's solve writes every station that lies on a car park's slab here.</summary>
        public static List<Vector2> KeepSlabLog;

        static long KeepSlabKey(Vector2 p) => ((long)Mathf.RoundToInt(p.x * 20f) << 32) ^ (uint)Mathf.RoundToInt(p.y * 20f);

        static void KeepLoad(CityMap map)
        {
            if (keepRead && keepFor == map) return;
            keepRead = true; keepFor = map; keepK = null; keepY = null; keepN = null; keepSlab = null; keepCls = null; keepSum = null; KeepReport = "off";
            if (!KeepWanted || map == null) return;
            var ta = KeepBytes == null ? Resources.Load<TextAsset>(KeepResName) : null;
            byte[] b = KeepBytes ?? (ta != null ? ta.bytes : null); if (ta != null) Resources.UnloadAsset(ta);
            if (b == null || b.Length < 16) { KeepReport = "no file"; if (KeepBytes == null) Debug.LogError("[City] " + KeepResName + ".bytes is not in Resources: rail, noise walls and bridges follow the moved lawns (BldgKeepGround.Bake)"); return; }
            try { KeepRead(map, b); } catch (System.Exception ex) { keepK = null; keepCls = null; keepSlab = null; keepSum = null; KeepReport = "damaged: " + ex.Message; Debug.LogError("[City] " + KeepResName + ".bytes: " + KeepReport); return; }
            if (keepK != null) Debug.Log("[City] SMALL BUILDINGS: the ground by rail, noise walls and bridges as it was: " + KeepReport);
        }

        static void KeepRead(CityMap map, byte[] b)
        {
            using (var r = new BinaryReader(new MemoryStream(b)))
            {
                uint m = r.ReadUInt32(), gh = r.ReadUInt32(); int n = r.ReadInt32(), s = r.ReadInt32();
                if (m != KeepMagic || gh != map.graphHash)
                {
                    KeepReport = $"made for other roads ({gh:x8}, the map is {map.graphHash:x8})";
                    Debug.LogError("[City] " + KeepResName + ".bytes: " + KeepReport + " - run BldgKeepGround.Bake again"); return;
                }
                keepK = new long[n]; keepY = new float[n]; keepN = new float[n]; keepSlab = new HashSet<long>();
                int at = 0; while (at < n) { int ix = r.ReadInt16(), iz = r.ReadInt16(), run = r.ReadUInt16(); for (int k = 0; k < run; k++) { keepK[at] = LKey(ix, iz + k); keepY[at++] = float.NaN; } }   // (written in the keys' order: nothing to sort at a load)
                int pads = r.ReadInt32(); for (int k = 0; k < pads; k++) { int i = r.ReadInt32(); keepY[i] = r.ReadSingle(); keepN[i] = r.ReadSingle(); }
                for (int k = 0; k < s; k++) keepSlab.Add(r.ReadInt64());
                keepCls = r.ReadBytes(map.edges.Length); if (keepCls.Length != map.edges.Length) keepCls = null;
                keepSum = new float[2 * KeepGroups]; for (int k = 0; k < keepSum.Length; k++) keepSum[k] = r.ReadSingle();
                KeepReport = $"{n} corners ({pads} by a building), {s} rail stations on a car park, {(keepCls == null ? 0 : keepCls.Length)} streets' kerbs";
            }
        }

        /// <summary>Is this corner's height kept, and what is it? <paramref name="nat"/>: the land there with today's roads: the file holds what the
        /// buildings of then made of it, so a road re-graded since takes its kept ground along.</summary>
        static bool Kept(CityMap map, int ix, int iz, float nat, out float y)
        {
            y = 0f; if (keepFor != map || !keepRead) KeepLoad(map);
            if (keepK == null) return false;
            int i = System.Array.BinarySearch(keepK, LKey(ix, iz)); if (i < 0) return false;
            y = float.IsNaN(keepY[i]) ? nat : nat == keepN[i] ? keepY[i] : nat + (keepY[i] - keepN[i]); return true;
        }

        /// <summary>Does the house's own level ground reach a kept corner (then its floor is no higher than that ground needs, and no lawn is raised)?</summary>
        static bool KeepNear(CityMap map, House h, out float top)
        {
            top = float.NegativeInfinity; if (keepFor != map || !keepRead) KeepLoad(map);
            if (keepK == null) return false;
            var v = h.V; bool any = false; float ex = Mathf.Abs(h.u.x) * h.hu + Mathf.Abs(v.x) * h.hv + PadBlendM, ez = Mathf.Abs(h.u.y) * h.hu + Mathf.Abs(v.y) * h.hv + PadBlendM;
            for (int iz = Mathf.CeilToInt((h.c.y - ez) / LatCell); iz <= Mathf.FloorToInt((h.c.y + ez) / LatCell); iz++)
                for (int ix = Mathf.CeilToInt((h.c.x - ex) / LatCell); ix <= Mathf.FloorToInt((h.c.x + ex) / LatCell); ix++)
                    if (Kept(map, ix, iz, Rec(map, ix, iz).nat, out float y)) { any = true; if (BoxDist(h, new Vector2(ix * LatCell, iz * LatCell)) <= PadFlatM) top = Mathf.Max(top, y); }
            return any;
        }

        /// <summary>A street's kerb and walk (CityMeshes.Cs3ClassBits) as it was: they ask how much is built beside the street.</summary>
        public static bool KeptClass(CityMap map, int edge, out int bits)
        {
            bits = 0; if (keepFor != map || !keepRead) KeepLoad(map);
            if (keepCls == null) return false;
            bits = keepCls[edge]; return true;
        }

        /// <summary>The rail's solve: does the station lie on a car park's slab? With the kept ground: did it before the letters moved the car parks.</summary>
        public static bool RailSlab(CityMap map, Vector2 p)
        {
            if (keepFor != map || !keepRead) KeepLoad(map);
            bool on = keepSlab != null ? keepSlab.Contains(KeepSlabKey(p)) : CityMeshes.RailOnLotSlab(map, p);
            if (on && KeepSlabLog != null) KeepSlabLog.Add(p);
            return on;
        }

        /// <summary>The streets' widths and heights in <see cref="KeepGroups"/> groups: what the file was made with.</summary>
        static double[] KeepSums(CityMap map)
        {
            var q = new double[2 * KeepGroups];
            foreach (var e in map.edges)
            {
                int g = 2 * (e.index % KeepGroups); q[g] += e.width + 0.37 * e.shl + 0.73 * e.shr;
                if (e.stY != null) { double y = 0.0; foreach (float v in e.stY) y += v; q[g + 1] += y / Mathf.Max(1, e.stY.Length); }
            }
            return q;
        }

        /// <summary>THE BAKE'S GATE (Editor/CityTileBake, CityAudit.LotEntranceBake): with a building letter on, is the kept ground there and was it made
        /// with these roads? The file, the graph, every street's width and height, and (trims given) the land under the corners a building had graded.
        /// False stops the bake: nothing falls back in silence.</summary>
        public static bool KeepCheck(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> buildings, out string why)
        {
            why = "letters off: not needed"; if (!KeepWanted) return true;
            if (trims != null) Bind(map, trims, buildings); if (keepFor != map || !keepRead) KeepLoad(map);
            const string again = ": run BldgKeepGround.Bake (PSX_CITY_SMALLBLDG3=0) with today's roads";
            if (keepK == null || keepCls == null || keepSum == null) { why = KeepResName + ".bytes: " + KeepReport + again; return false; }
            var now = KeepSums(map); int bad = 0; double most = 0.0;
            for (int k = 0; k < now.Length; k++) { double d = System.Math.Abs(now[k] - keepSum[k]); most = System.Math.Max(most, d); if (d > 0.02) bad++; }
            if (bad > 0) { why = $"{KeepResName}.bytes was made with other streets ({bad} of {now.Length} sums of widths and heights differ, by up to {most:0.00} m){again}"; return false; }
            int n = 0, off = 0; if (trims != null) for (int i = 0; i < keepK.Length; i++) if (!float.IsNaN(keepY[i]) && i % 8 == 0) { n++; if (Mathf.Abs(Rec(map, (int)(keepK[i] >> 32), (int)(uint)keepK[i]).nat - keepN[i]) > 0.02f) off++; }
            if (off > 0) { why = $"{KeepResName}.bytes was made with other land ({off} of {n} corners looked at stand more than 20 mm elsewhere){again}"; return false; }
            why = $"kept ground OK: {KeepReport}, {n} corners compared"; return true;
        }

        /// <summary>The file (tools, letters off, after the rail's solve ran with <see cref="KeepSlabLog"/>): all corners within reach of what must not move.</summary>
        public static byte[] KeepMake(CityMap map, out string report)
        {
            var set = new HashSet<long>(); int[] by = new int[7];
            void Mark(Vector2 p, float r, int kind)
            {
                for (int iz = Mathf.CeilToInt((p.y - r) / LatCell); iz <= Mathf.FloorToInt((p.y + r) / LatCell); iz++)
                    for (int ix = Mathf.CeilToInt((p.x - r) / LatCell); ix <= Mathf.FloorToInt((p.x + r) / LatCell); ix++)
                        if ((new Vector2(ix * LatCell, iz * LatCell) - p).sqrMagnitude <= r * r && set.Add(LKey(ix, iz))) by[kind]++;
            }
            void Line(Vector2[] q, float r, int kind) { for (int i = 0; i + 1 < q.Length; i++) { int n = Mathf.Max(1, Mathf.CeilToInt((q[i + 1] - q[i]).magnitude / 4f)); for (int k = 0; k <= n; k++) Mark(Vector2.Lerp(q[i], q[i + 1], k / (float)n), r, kind); } }
            foreach (var l in CityRail.KeepLines()) Line(l, KeepReachM, 0);
            foreach (var w in CityNoiseWalls.Walls) if (w.pts != null) Line(w.pts, KeepReachM, 1);
            foreach (var e in map.edges)
                for (float s = 0f; s <= e.length; s += 4f)
                    if (e.bridge || e.ElevatedAt(s) || e.ElevatedAt(s - 24f) || e.ElevatedAt(s + 24f)) Mark(e.PointAt(s), e.width * 0.5f + KeepReachM, 2);
            // a creek's clay banks and a culvert's ditch lie on the grid beside the carved channel: a lawn there lifted them by up to 1.9 m
            foreach (var w in map.waters)
            {
                if (w.lake) continue; float r = (w.ravine ? 5f : CityElevation.CreekFlatHalf(w) + 4.5f) + KeepCellM;
                for (int i = 0; i + 1 < w.pts.Length; i++)
                {
                    int n = Mathf.Max(1, Mathf.CeilToInt((w.pts[i + 1] - w.pts[i]).magnitude / 4f));
                    for (int k = 0; k <= n; k++) { var p = Vector2.Lerp(w.pts[i], w.pts[i + 1], k / (float)n); if (!w.ravine) Mark(p, r, 3); else if (map.NearestRoadPoint(p, 45f, false, out _, out _, out _)) Mark(p, r, 4); }
                }
            }
            // a lot's entrance keeps its slope: the ground under its first 12 m (a building's level ground there made 31 of them steeper than 15 %)
            if (map.lotEntrances != null) for (int i = 0; i < map.lotEntrances.Length; i++)
            {
                CityMeshes.LotEntranceFrame(map, i, out var m, out var n, out var t); float h = map.lotEntrances[i].half;
                for (float d = 0f; d <= 12f; d += 4f) for (int k = -1; k <= 1; k++) Mark(m + n * d + t * (h * k), KeepCellM, 5);
            }
            if (KeepMouths != null) foreach (var m in KeepMouths)
                if (map.NearestRoadPoint(m, 30f, false, out int ei, out float es, out _))
                {
                    var n = (m - map.edges[ei].PointAt(es)).normalized; var t = new Vector2(-n.y, n.x);
                    for (float d = 0f; d <= 12f; d += 4f) for (int k = -1; k <= 1; k++) Mark(m + n * d + t * (2f * k), KeepCellM, 6);
                }
            if (KeepExtra != null) foreach (var c in KeepExtra) if (set.Add(LKey(c.x, c.y))) by[6]++;
            var l2 = new List<long>(set); l2.Sort(); var slab = new HashSet<long>(); if (KeepSlabLog != null) foreach (var p in KeepSlabLog) slab.Add(KeepSlabKey(p));
            var ms = new MemoryStream(); int runs = 0; var padI = new List<int>(); var padY = new List<float>(); var padN = new List<float>();
            using (var w = new BinaryWriter(ms))
            {
                w.Write(KeepMagic); w.Write(map.graphHash); w.Write(l2.Count); w.Write(slab.Count);
                for (int i = 0; i < l2.Count;)
                {
                    int j = i; while (j + 1 < l2.Count && l2[j + 1] == l2[j] + 1 && (int)(uint)l2[j + 1] != 0 && j - i < 60000) j++;
                    int ix = (int)(l2[i] >> 32), iz = (int)(uint)l2[i]; w.Write((short)ix); w.Write((short)iz); w.Write((ushort)(j - i + 1)); runs++;
                    for (int k = i; k <= j; k++) { float ny = Rec(map, ix, iz + (k - i)).nat, ly = Lattice(map, ix, iz + (k - i)); if (ly != ny) { padI.Add(k); padY.Add(ly); padN.Add(ny); } }
                    i = j + 1;
                }
                w.Write(padI.Count); for (int k = 0; k < padI.Count; k++) { w.Write(padI[k]); w.Write(padY[k]); w.Write(padN[k]); }
                var sl = new List<long>(slab); sl.Sort(); foreach (long k in sl) w.Write(k);
                foreach (var e in map.edges) w.Write(CityMeshes.StreetClassBits(map, e));
                foreach (double v in KeepSums(map)) w.Write((float)v);
            }
            report = $"{l2.Count} corners, {padI.Count} of them by a building (rail {by[0]}, noise walls {by[1]}, bridges {by[2]}, creeks {by[3]}, culverts {by[4]}, lots' entrances {by[5]}, listed driveways {by[6]}) in {runs} runs, {slab.Count} rail stations on a car park, {map.edges.Length} streets' kerbs, graph {map.graphHash:x8}";
            return ms.ToArray();
        }
    }
}
