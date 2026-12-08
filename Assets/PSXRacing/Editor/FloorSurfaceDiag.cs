using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROUND B2 (city-bases2, 12-07 night) - a diagnostic, editor only, never part of the sanity check.
    /// What the DRAWN surface in front of every entrance wall is (which mesh slot: lattice, pavement, walk,
    /// lot / junction slab, road...) and how far it lies from the floor rule's model (FrontY, FrontGround,
    /// the builder's LatticeAt), sampled exactly as SANITY B1 samples it (1 m out, every metre, the door at
    /// the middle). A sample outside its building's tile is read again from the tile it lies in (built for
    /// it), which B1 reads as the lattice.
    ///   -executeMethod PSXRacing.EditorTools.FloorSurfaceDiag.Run
    ///   PSX_DIAG_LIST  a file of "id,x,z" lines (a footprint id: its centre's tile; a fill box, id &lt; 0: x,z's)
    ///   PSX_DIAG_EVERY else every Nth tile that draws a building that is not a house (default 8)
    /// Writes floor_diag.csv and floor_diag.txt in the project root.
    /// </summary>
    public static class FloorSurfaceDiag
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>A tile's drawn ground and road meshes, gridded, each triangle with its slot.</summary>
        sealed class Surf
        {
            const float Cell = 4f, Margin = 8f;
            const int N = 68;
            float x0, z0;
            readonly List<Vector3> v = new List<Vector3>(1 << 18);
            readonly List<int> tri = new List<int>(1 << 19);
            readonly List<int> triSlot = new List<int>(1 << 17);
            readonly List<int>[] cells = new List<int>[N * N];
            public Surf() { for (int i = 0; i < cells.Length; i++) cells[i] = new List<int>(8); }
            public void Reset(float tileX, float tileZ)
            {
                x0 = tileX - Margin; z0 = tileZ - Margin;
                v.Clear(); tri.Clear(); triSlot.Clear();
                foreach (var c in cells) c.Clear();
            }
            public void Add(Mesh m, CityMeshes.Slot[] slots, Vector3 origin)
            {
                if (m == null) return;
                var vs = m.vertices;
                int b = v.Count;
                for (int i = 0; i < vs.Length; i++) v.Add(vs[i] + origin);
                for (int sm = 0; sm < m.subMeshCount; sm++)
                {
                    int slot = slots != null && sm < slots.Length ? (int)slots[sm] : -1;
                    var ts = m.GetTriangles(sm);
                    for (int i = 0; i + 2 < ts.Length; i += 3)
                    {
                        Vector3 p = v[b + ts[i]], q = v[b + ts[i + 1]], r = v[b + ts[i + 2]];
                        var nrm = Vector3.Cross(q - p, r - p);
                        float mag = nrm.magnitude;
                        if (mag < 1e-6f || Mathf.Abs(nrm.y) < 0.25f * mag) continue;
                        int ti = tri.Count;
                        tri.Add(b + ts[i]); tri.Add(b + ts[i + 1]); tri.Add(b + ts[i + 2]);
                        triSlot.Add(slot);
                        int cx0 = Mathf.Clamp((int)((Mathf.Min(p.x, Mathf.Min(q.x, r.x)) - x0) / Cell), 0, N - 1);
                        int cx1 = Mathf.Clamp((int)((Mathf.Max(p.x, Mathf.Max(q.x, r.x)) - x0) / Cell), 0, N - 1);
                        int cz0 = Mathf.Clamp((int)((Mathf.Min(p.z, Mathf.Min(q.z, r.z)) - z0) / Cell), 0, N - 1);
                        int cz1 = Mathf.Clamp((int)((Mathf.Max(p.z, Mathf.Max(q.z, r.z)) - z0) / Cell), 0, N - 1);
                        for (int cz = cz0; cz <= cz1; cz++)
                            for (int cx = cx0; cx <= cx1; cx++) cells[cz * N + cx].Add(ti);
                    }
                }
            }
            /// <summary>The highest drawn surface over (x, z) at or under yMax, and its slot; also the next one under it.</summary>
            public bool Top(float x, float z, float yMax, out float y, out int slot, out float y2, out int slot2)
            {
                y = float.NegativeInfinity; slot = -1; y2 = float.NegativeInfinity; slot2 = -1;
                int cx = (int)((x - x0) / Cell), cz = (int)((z - z0) / Cell);
                if (cx < 0 || cz < 0 || cx >= N || cz >= N) return false;
                bool hit = false;
                foreach (int ti in cells[cz * N + cx])
                {
                    Vector3 a = v[tri[ti]], b = v[tri[ti + 1]], c = v[tri[ti + 2]];
                    float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                    if (Mathf.Abs(d) < 1e-9f) continue;
                    float l1 = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / d;
                    float l2 = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / d;
                    float l3 = 1f - l1 - l2;
                    const float e = -1e-4f;
                    if (l1 < e || l2 < e || l3 < e) continue;
                    float yy = l1 * a.y + l2 * b.y + l3 * c.y;
                    if (yy > yMax) continue;
                    int s = triSlot[ti / 3];
                    if (yy > y) { y2 = y; slot2 = slot; y = yy; slot = s; hit = true; }
                    else if (yy > y2) { y2 = yy; slot2 = s; }
                }
                return hit;
            }
        }

        struct Sample
        {
            public int id; public byte kind; public bool core; public int rec, j; public bool mid;
            public Vector2 p, n; public bool inTile;
            public float drawn, frontY, frontYB, frontGround, lattice, floor, foot, floorOld, footOld, under; public int slot, underSlot;
            public float ndrawn; public int nslot;
        }

        static string SlotName(int s)
        {
            if (s < 0) return "none";
            var sl = (CityMeshes.Slot)s;
            if (sl == CityMeshes.Slot.Ground) return "ground";
            if (sl == CityMeshes.Slot.Pavement) return "pavement";
            if (sl == CityMeshes.Slot.Sidewalk) return "walk";
            if (sl == CityMeshes.Slot.WalkPaver) return "walkpaver";
            if (sl == CityMeshes.Slot.MedianBed) return "medianbed";
            if (sl == CityMeshes.Slot.Concrete) return "concrete";
            if (CityMeshes.RoadSlot(s, out int prof, out _)) return prof == CityMeshes.JunctionProfile ? "slab" : "road";
            return "slot" + s;
        }

        static bool B1DoorKind(byte k) => k == CityMeshes.FloorKindShopsCore || k == CityMeshes.FloorKindShopsCov || k == CityMeshes.FloorKindGf || k == CityMeshes.FloorKindFillShop;

        /// <summary>The diag's time cap in minutes when set by <see cref="RunB1ThenDiag"/> (else PSX_DIAG_MAXMIN).</summary>
        static float capOverride = float.NaN;

        /// <summary>One hold of the shared sandbox: SANITY B1 whole city (its env), then the diag in the time left of
        /// PSX_DIAG_JOBMIN minutes (default 26) from the start. -executeMethod PSXRacing.EditorTools.FloorSurfaceDiag.RunB1ThenDiag</summary>
        public static void RunB1ThenDiag()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try { CitySanity.RunBuildings(); }
            catch (System.Exception ex) { Debug.LogException(ex); }
            float total = float.TryParse(System.Environment.GetEnvironmentVariable("PSX_DIAG_JOBMIN"), NumberStyles.Float, Inv, out float jm) && jm > 0 ? jm : 26f;
            float left = total - (float)clock.Elapsed.TotalMinutes;
            if (left < 2f) { Debug.Log($"[FloorDiag] no time left for the diag ({left:0.0} min)"); return; }
            capOverride = left;
            try { Run(); }
            catch (System.Exception ex) { Debug.LogException(ex); }
            finally { capOverride = float.NaN; }
        }

        /// <summary>One hold: SANITY B1 as the env sets it (NEW), its files kept as city_sanity_b1_new.*, then the OLD
        /// rule's pass (PSX_SANITY_B1_MODE=0) over the tiles from PSX_B1_OLDTAIL_SKIP on (the rest of a whole-city OLD
        /// pass whose first part another hold ran with PSX_SANITY_B1_MAXTILES), kept as city_sanity_b1_oldtail.*.
        /// -executeMethod PSXRacing.EditorTools.FloorSurfaceDiag.RunB1NewThenOldTail</summary>
        public static void RunB1NewThenOldTail()
        {
            string root = Directory.GetParent(Application.dataPath).FullName;
            void Keep(string tag)
            {
                foreach (var n in new[] { "city_sanity_b1.txt", "city_sanity_b1.csv", "city_sanity_b1_worst.tsv" })
                {
                    var p = Path.Combine(root, n);
                    if (File.Exists(p)) File.Copy(p, Path.Combine(root, n.Replace("city_sanity_b1", "city_sanity_b1_" + tag)), true);
                }
            }
            try { CitySanity.RunBuildings(); Keep("new"); }
            catch (System.Exception ex) { Debug.LogException(ex); }
            string skip = System.Environment.GetEnvironmentVariable("PSX_B1_OLDTAIL_SKIP");
            if (string.IsNullOrEmpty(skip)) return;
            System.Environment.SetEnvironmentVariable("PSX_SANITY_B1_MODE", "0");
            System.Environment.SetEnvironmentVariable("PSX_SANITY_B1_SKIP", skip);
            System.Environment.SetEnvironmentVariable("PSX_SANITY_B1_VERIFY", "0");
            System.Environment.SetEnvironmentVariable("PSX_SANITY_B1_NBR", "0");
            System.Environment.SetEnvironmentVariable("PSX_SANITY_B1_MAXTILES", "");
            System.Environment.SetEnvironmentVariable("PSX_SANITY_B1_MAXMIN", "8");
            try { CitySanity.RunBuildings(); Keep("oldtail"); }
            catch (System.Exception ex) { Debug.LogException(ex); }
        }

        public static void Run()
        {
            var log = new StringBuilder();
            void Line(string s) { log.AppendLine(s); Debug.Log("[FloorDiag] " + s); }
            string root = Directory.GetParent(Application.dataPath).FullName;
            var map = CityMap.Get();
            if (map == null) { Line("no city map"); File.WriteAllText(Path.Combine(root, "floor_diag.txt"), log.ToString()); return; }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var trims = CityMeshes.NodeTrims(map);
            var buildings = CityBuildings.Precompute(map);
            float T = CityMeshes.TileSize;

            // the tiles
            var tileSet = new HashSet<long>();
            var tiles = new List<Vector2Int>();
            void AddTile(Vector2 q)
            {
                int tx = Mathf.FloorToInt(q.x / T), tz = Mathf.FloorToInt(q.y / T);
                if (tileSet.Add(((long)tx << 32) ^ (uint)tz)) tiles.Add(new Vector2Int(tx, tz));
            }
            string listPath = System.Environment.GetEnvironmentVariable("PSX_DIAG_LIST");
            if (!string.IsNullOrEmpty(listPath) && File.Exists(listPath))
            {
                foreach (var ln in File.ReadAllLines(listPath))
                {
                    var p = ln.Split(',');
                    if (p.Length < 3 || !int.TryParse(p[0], out int id)) continue;
                    if (id >= 0 && id < map.footprints.Length) AddTile(map.footprints[id].centre);
                    else if (float.TryParse(p[1], NumberStyles.Float, Inv, out float x) && float.TryParse(p[2], NumberStyles.Float, Inv, out float z)) AddTile(new Vector2(x, z));
                }
                Line($"tiles from {listPath}: {tiles.Count}");
            }
            else
            {
                int every = int.TryParse(System.Environment.GetEnvironmentVariable("PSX_DIAG_EVERY"), out int ev) && ev > 0 ? ev : 8;
                var all = new List<Vector2Int>(); var allSet = new HashSet<long>();
                void AddAll(Vector2 q) { int tx = Mathf.FloorToInt(q.x / T), tz = Mathf.FloorToInt(q.y / T); if (allSet.Add(((long)tx << 32) ^ (uint)tz)) all.Add(new Vector2Int(tx, tz)); }
                foreach (var f in map.footprints) if (f.propKind == 0 && !f.hidden && f.style != 3 && !f.gable) AddAll(f.centre);
                if (buildings != null) foreach (var kv in buildings) foreach (var b in kv.Value) if (b.kind == 0 && !b.gable) AddAll(b.pos);
                all.Sort((x, y) => x.y != y.y ? x.y.CompareTo(y.y) : x.x.CompareTo(y.x));
                for (int i = 0; i < all.Count; i += every) { tiles.Add(all[i]); tileSet.Add(((long)all[i].x << 32) ^ (uint)all[i].y); }
                Line($"every {every}th of {all.Count} tiles: {tiles.Count}");
            }
            tiles.Sort((x, y) => x.y != y.y ? x.y.CompareTo(y.y) : x.x.CompareTo(y.x));
            float maxMin = float.TryParse(System.Environment.GetEnvironmentVariable("PSX_DIAG_MAXMIN"), NumberStyles.Float, Inv, out float mm) && mm > 0 ? mm : 18f;
            float nbMax = maxMin + 6f;
            // (RunB1ThenDiag: the time the hold has left, two thirds to the tiles, the rest to their neighbours)
            if (!float.IsNaN(capOverride)) { maxMin = capOverride * 0.62f; nbMax = capOverride - 0.6f; }

            var surf = new Surf();
            var samples = new List<Sample>(1 << 18);
            var deferred = new Dictionary<long, List<int>>();
            bool keepFix = CityMeshes.FloorFixOn;
            int built = 0;
            try
            {
                CityMeshes.FloorFixOn = true;
                CityMeshes.FloorDrawnStats.Reset();
                Line($"as built: PSX_CITY_FLOORFIX on, PSX_CITY_FLOORFIX_DRAWN {(CityMeshes.FloorDrawnOn ? "ON" : "OFF")}");
                foreach (var t in tiles)
                {
                    if (clock.Elapsed.TotalMinutes > maxMin) { Line($"time cap: {built} of {tiles.Count} tiles"); break; }
                    CityMeshes.FloorAudit = new List<CityMeshes.FloorRec>();
                    var tm = CityMeshes.Build(map, trims, buildings, t.x, t.y);
                    var recs = CityMeshes.FloorAudit;
                    CityMeshes.FloorAudit = null;
                    built++;
                    if (recs.Count > 0)
                    {
                        surf.Reset(t.x * T, t.y * T);
                        surf.Add(tm.ground, tm.groundSlots, tm.origin);
                        surf.Add(tm.roads, tm.roadSlots, tm.origin);
                        for (int ri = 0; ri < recs.Count; ri++)
                        {
                            var r = recs[ri];
                            float len = Vector2.Distance(r.a, r.c);
                            if (len < 0.05f) continue;
                            float yMax = Mathf.Max(r.floor, r.floorOld) + 8f;
                            float s0, s1;
                            if (r.t0 == r.t1) { s0 = s1 = r.t0 * len; }
                            else
                            {
                                s0 = r.t0 * len; s1 = r.t1 * len;
                                float inset = Mathf.Min(0.5f, len * 0.25f);
                                if (r.t0 <= 0f) s0 = Mathf.Max(s0, inset);
                                if (r.t1 >= 1f) s1 = Mathf.Min(s1, len - inset);
                                if (s1 < s0) s0 = s1 = (r.t0 + r.t1) * 0.5f * len;
                            }
                            var dir = (r.c - r.a) / len;
                            int k = s1 > s0 ? Mathf.Max(2, Mathf.CeilToInt(s1 - s0)) : 0;
                            for (int j = 0; j <= k; j++)
                            {
                                float sm = k == 0 ? s0 : Mathf.Lerp(s0, s1, j / (float)k);
                                var p = r.a + dir * sm + r.n * CityMeshes.FrontOutM;
                                bool mid = k == 0 || j * 2 == k || (k % 2 == 1 && (j * 2 == k - 1));
                                bool inTile = Mathf.FloorToInt(p.x / T) == t.x && Mathf.FloorToInt(p.y / T) == t.y;
                                var smp = new Sample
                                {
                                    id = r.id, kind = r.kind, core = r.core, rec = ri, j = j, mid = mid && B1DoorKind(r.kind), p = p, n = r.n, inTile = inTile,
                                    frontY = CityMeshes.FrontY(map, p), frontYB = CityMeshes.FrontYB(map, p), frontGround = CityMeshes.FrontGround(map, p.x, p.y), lattice = CityMeshes.LatticeAt(map, p.x, p.y),
                                    floor = r.floor, foot = r.foot, floorOld = r.floorOld, footOld = r.footOld,
                                    drawn = float.NaN, slot = -1, under = float.NaN, underSlot = -1, ndrawn = float.NaN, nslot = -1,
                                };
                                if (inTile && surf.Top(p.x, p.y, yMax, out float y, out int sl, out float y2, out int sl2)) { smp.drawn = y; smp.slot = sl; if (sl2 >= 0) { smp.under = y2; smp.underSlot = sl2; } }
                                int si = samples.Count;
                                samples.Add(smp);
                                if (!inTile)
                                {
                                    long key = ((long)Mathf.FloorToInt(p.x / T) << 32) ^ (uint)Mathf.FloorToInt(p.y / T);
                                    if (!deferred.TryGetValue(key, out var dl)) deferred[key] = dl = new List<int>();
                                    dl.Add(si);
                                }
                            }
                        }
                    }
                    foreach (var m in new[] { tm.ground, tm.roads, tm.barriers, tm.kerbs, tm.water, tm.banks, tm.buildings, tm.buildingCollider, tm.lampPosts, tm.guardrails })
                        if (m != null) Object.DestroyImmediate(m);
                    if (built % 200 == 0) { Debug.Log($"[FloorDiag] {built}/{tiles.Count} tiles, {samples.Count} samples, {clock.Elapsed.TotalMinutes:0.0} min"); System.GC.Collect(); }
                }
                Line(CityMeshes.FloorDrawnStats.Line());
                // the samples outside their building's tile: read from the tile they lie in
                int nb = 0;
                foreach (var kv in deferred)
                {
                    if (clock.Elapsed.TotalMinutes > nbMax) { Line($"time cap in the neighbour pass: {nb} of {deferred.Count}"); break; }
                    int tx = (int)(kv.Key >> 32), tz = (int)(uint)(kv.Key & 0xFFFFFFFF);
                    var tm = CityMeshes.Build(map, trims, buildings, tx, tz);
                    nb++;
                    surf.Reset(tx * T, tz * T);
                    surf.Add(tm.ground, tm.groundSlots, tm.origin);
                    surf.Add(tm.roads, tm.roadSlots, tm.origin);
                    foreach (int si in kv.Value)
                    {
                        var smp = samples[si];
                        float yMax = Mathf.Max(smp.floor, smp.floorOld) + 8f;
                        if (surf.Top(smp.p.x, smp.p.y, yMax, out float y, out int sl, out _, out _)) { smp.ndrawn = y; smp.nslot = sl; samples[si] = smp; }
                    }
                    foreach (var m in new[] { tm.ground, tm.roads, tm.barriers, tm.kerbs, tm.water, tm.banks, tm.buildings, tm.buildingCollider, tm.lampPosts, tm.guardrails })
                        if (m != null) Object.DestroyImmediate(m);
                    if (nb % 200 == 0) { Debug.Log($"[FloorDiag] neighbours {nb}/{deferred.Count}, {clock.Elapsed.TotalMinutes:0.0} min"); System.GC.Collect(); }
                }
                Line($"built {built} tiles + {nb} neighbour tiles; {samples.Count} samples ({deferred.Count} neighbour tiles asked); {clock.Elapsed.TotalMinutes:0.0} min");
            }
            finally
            {
                CityMeshes.FloorAudit = null;
                CityMeshes.FloorFixOn = keepFix;
            }

            var csv = new StringBuilder(samples.Count * 160);
            csv.AppendLine("id,kind,core,rec,j,mid,x,z,nx,nz,intile,slot,drawn,under_slot,under,frontY,frontYB,frontGround,lattice,floor,foot,floorOld,footOld,nslot,ndrawn");
            foreach (var s in samples)
                csv.AppendLine(string.Format(Inv, "{0},{1},{2},{3},{4},{5},{6:0.00},{7:0.00},{8:0.000},{9:0.000},{10},{11},{12:0.000},{13},{14:0.000},{15:0.000},{16:0.000},{17:0.000},{18:0.000},{19:0.000},{20:0.000},{21:0.000},{22:0.000},{23},{24:0.000}",
                    s.id, s.kind, s.core ? 1 : 0, s.rec, s.j, s.mid ? 1 : 0, s.p.x, s.p.y, s.n.x, s.n.y, s.inTile ? 1 : 0, SlotName(s.slot), s.drawn, SlotName(s.underSlot), s.under,
                    s.frontY, s.frontYB, s.frontGround, s.lattice, s.floor, s.foot, s.floorOld, s.footOld, SlotName(s.nslot), s.ndrawn));
            File.WriteAllText(Path.Combine(root, "floor_diag.csv"), csv.ToString());
            Line($"floor_diag.csv: {samples.Count} rows; {clock.Elapsed.TotalMinutes:0.0} min in all");
            File.WriteAllText(Path.Combine(root, "floor_diag.txt"), log.ToString());
        }
    }
}
