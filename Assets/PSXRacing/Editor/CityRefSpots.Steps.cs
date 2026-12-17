using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// STEPS-1215 (owner 12-15 on PC125's University City Circuit: "Some intersections look like they were involved
    /// in an earthquake" - a wedge of pavement lying lower than the pavement round it at a junction).
    ///
    /// THE STEP SCAN reads the tile AS DRAWN (CityMeshes.Build's own meshes, no model of them): the Roads mesh's
    /// lying sheets are welded at 0.5 mm; every edge one triangle uses (a sheet's free edge) is walked every 0.25 m:
    ///   STEP  5 cm past the edge the highest pavement lies LOWER than the edge by more than 2 cm (reported at 2 cm
    ///         and at 3 cm) and nothing lies over the edge itself: the eye sees a riser, or under the sheet.
    ///   HOLE  no pavement 5 cm past the edge, pavement again within 1.5 m at the same height, and what fills the
    ///         gap (ground, kerb, barrier top) is absent or more than 3 cm lower: a crack a lower layer shows through.
    /// Every sample goes to the nearest junction node (3+ arms) within 45 m, else "mid-block".
    ///
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunStepProbe    pictures + the scan at named spots
    ///        PSX_STEPS_SPOTS="id,e13224,47,1,1.0;id,x,z,hdg"  (edge, s, dir +1/-1, metres right of the way line; or x,z,heading)
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunStepCensus   the census
    ///        PSX_STEPS_SCOPE="near:x,z,r;sample:300" or "all";  PSX_STEPS_MAXMIN=12 (stops building tiles then, says so)
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunStepSurvey   a driver's-eye frame of each approach
    ///        PSX_STEPS_SURVEY="route:c7:12;signals:12" or "nodes:a,b,c"
    ///   PSX_STEPS_TAG names the files (old / new); PSX_STEPS_DIR the folder (default Screenshots/City/steps).
    /// </summary>
    public static partial class CityRefSpots
    {
        static readonly CultureInfo StInv = CultureInfo.InvariantCulture;
        const float StCellM = 2f, StSampleM = 0.25f, StWeldM = 0.0005f, StNodeReachM = 45f;

        struct StT { public Vector3 a, b, c; public int slot; public byte layer; }

        sealed class StSet
        {
            public Vector3 org;
            public readonly List<StT> t = new List<StT>();
            public readonly Dictionary<long, List<int>> grid = new Dictionary<long, List<int>>();
            static long K(int i, int j) => ((long)i << 32) ^ (uint)j;
            public void Add(StT x)
            {
                int id = t.Count; t.Add(x);
                int i0 = Mathf.FloorToInt(Mathf.Min(x.a.x, Mathf.Min(x.b.x, x.c.x)) / StCellM), i1 = Mathf.FloorToInt(Mathf.Max(x.a.x, Mathf.Max(x.b.x, x.c.x)) / StCellM);
                int j0 = Mathf.FloorToInt(Mathf.Min(x.a.z, Mathf.Min(x.b.z, x.c.z)) / StCellM), j1 = Mathf.FloorToInt(Mathf.Max(x.a.z, Mathf.Max(x.b.z, x.c.z)) / StCellM);
                if ((i1 - i0 + 1) * (j1 - j0 + 1) > 4096) return;   // a far-reaching ground sheet: not what a 5 cm probe asks for
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        long k = K(i, j);
                        if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<int>(8);
                        l.Add(id);
                    }
            }
            /// <summary>The highest surface of a layer over (x, z) with yLo &lt;= y &lt;= yHi, triangle skip left out.</summary>
            public bool Top(float x, float z, byte layer, float yLo, float yHi, int skip, out float y, out int ti)
            {
                y = float.MinValue; ti = -1;
                if (!grid.TryGetValue(K(Mathf.FloorToInt(x / StCellM), Mathf.FloorToInt(z / StCellM)), out var l)) return false;
                for (int q = 0; q < l.Count; q++)
                {
                    int id = l[q]; if (id == skip) continue;
                    var r = t[id]; if (r.layer != layer) continue;
                    float den = (r.b.z - r.c.z) * (r.a.x - r.c.x) + (r.c.x - r.b.x) * (r.a.z - r.c.z);
                    if (Mathf.Abs(den) < 1e-9f) continue;
                    float l1 = ((r.b.z - r.c.z) * (x - r.c.x) + (r.c.x - r.b.x) * (z - r.c.z)) / den;
                    float l2 = ((r.c.z - r.a.z) * (x - r.c.x) + (r.a.x - r.c.x) * (z - r.c.z)) / den;
                    float l3 = 1f - l1 - l2;
                    if (l1 < -1e-4f || l2 < -1e-4f || l3 < -1e-4f) continue;
                    float yy = l1 * r.a.y + l2 * r.b.y + l3 * r.c.y;
                    if (yy < yLo || yy > yHi) continue;
                    if (yy > y) { y = yy; ti = id; }
                }
                return ti >= 0;
            }
        }

        static void StLoadMesh(StSet set, Mesh m, CityMeshes.Slot[] slots, byte layer, int fixedSlot, Vector3 off)
        {
            if (m == null) return;
            var v = m.vertices; var nv = m.normals;
            for (int sm = 0; sm < m.subMeshCount; sm++)
            {
                int slot = slots != null && sm < slots.Length ? (int)slots[sm] : fixedSlot;
                var tr = m.GetTriangles(sm);
                for (int i = 0; i + 2 < tr.Length; i += 3)
                {
                    Vector3 a = v[tr[i]], b = v[tr[i + 1]], c = v[tr[i + 2]];
                    var n = Vector3.Cross(b - a, c - a);
                    float mag = n.magnitude;
                    if (mag < 1e-7f || n.y < 0.5f * mag) continue;
                    // the road slab's own tongue (its normals set straight up, its plane not level): a closing face, not a sheet
                    if (layer == 0 && nv.Length == v.Length && nv[tr[i]] == Vector3.up && nv[tr[i + 1]] == Vector3.up && nv[tr[i + 2]] == Vector3.up && n.y < 0.9994f * mag) continue;
                    set.Add(new StT { a = a + off, b = b + off, c = c + off, slot = slot, layer = layer });
                }
            }
        }

        static void StLoad(StSet set, CityMeshes.TileMeshes tm)
        {
            if (tm == null) return;
            var off = tm.origin - set.org;   // tile origins are whole tiles: exact
            StLoadMesh(set, tm.roads, tm.roadSlots, 0, -1, off);
            StLoadMesh(set, tm.ground, tm.groundSlots, 1, -2, off);
            StLoadMesh(set, tm.kerbs, null, 1, -3, off);
            StLoadMesh(set, tm.barriers, null, 1, -4, off);
        }

        struct StHit { public Vector3 p; public float dy; public int hi, lo; public bool hole, tilt; public float gap; }

        static string StSlotName(int s)
        {
            if (s < 0) return s == -2 ? "ground" : s == -3 ? "kerb" : s == -4 ? "barrier" : "roads?";
            if (CityMeshes.RoadSlot(s, out int prof, out int surf)) return prof == CityMeshes.JunctionProfile ? "slab" : "ribbon";
            return ((CityMeshes.Slot)s).ToString();
        }

        /// <summary>The scan of one set (region-local coordinates). minDrop: the smallest drop recorded (m).</summary>
        static List<StHit> StScan(StSet set, float minDrop, System.Func<Vector3, bool> inside)
        {
            var hits = new List<StHit>();
            var weld = new Dictionary<(long, long, long), int>();
            int Id(Vector3 p)
            {
                var q = ((long)Mathf.Round(p.x / StWeldM), (long)Mathf.Round(p.y / StWeldM), (long)Mathf.Round(p.z / StWeldM));
                if (!weld.TryGetValue(q, out int id)) weld[q] = id = weld.Count;
                return id;
            }
            var count = new Dictionary<long, int>();
            var owner = new Dictionary<long, (int tri, int k)>();
            for (int i = 0; i < set.t.Count; i++)
            {
                var r = set.t[i]; if (r.layer != 0) continue;
                int ia = Id(r.a), ib = Id(r.b), ic = Id(r.c);
                for (int k = 0; k < 3; k++)
                {
                    int u = k == 0 ? ia : k == 1 ? ib : ic, w = k == 0 ? ib : k == 1 ? ic : ia;
                    if (u == w) continue;
                    long ek = u < w ? ((long)u << 32) | (uint)w : ((long)w << 32) | (uint)u;
                    count.TryGetValue(ek, out int cn); count[ek] = cn + 1;
                    owner[ek] = (i, k);
                }
            }
            foreach (var kv in count)
            {
                if (kv.Value != 1) continue;
                var (ti, k) = owner[kv.Key];
                var r = set.t[ti];
                Vector3 pa = k == 0 ? r.a : k == 1 ? r.b : r.c, pb = k == 0 ? r.b : k == 1 ? r.c : r.a, pc = k == 0 ? r.c : k == 1 ? r.a : r.b;
                var d = new Vector2(pb.x - pa.x, pb.z - pa.z);
                float L = d.magnitude; if (L < 0.02f) continue;
                d /= L;
                var n = new Vector2(d.y, -d.x);
                if (Vector2.Dot(n, new Vector2(pc.x - pa.x, pc.z - pa.z)) > 0f) n = -n;
                int ns = Mathf.Max(1, Mathf.RoundToInt(L / StSampleM));
                for (int s = 0; s < ns; s++)
                {
                    var P = Vector3.Lerp(pa, pb, (s + 0.5f) / ns);
                    if (inside != null && !inside(P)) continue;
                    // another sheet lies over this edge: the edge is not seen
                    if (set.Top(P.x - n.x * 0.03f, P.z - n.y * 0.03f, 0, P.y + 0.003f, P.y + 1.2f, ti, out _, out _)) continue;
                    if (set.Top(P.x, P.z, 0, P.y + 0.003f, P.y + 1.2f, ti, out _, out _)) continue;
                    if (set.Top(P.x + n.x * 0.05f, P.z + n.y * 0.05f, 0, P.y - 1.2f, P.y + 1.2f, ti, out float yo, out int to))
                    {
                        float dy = yo - P.y;
                        if (dy < -minDrop) hits.Add(new StHit { p = P, dy = dy, hi = r.slot, lo = set.t[to].slot, gap = L / ns });
                        else if (dy < minDrop)
                        {
                            // TILT: the pavement past the edge falls away (or climbs) against this sheet's own slope:
                            // more than 8 % + 3 cm within 1, 2 or 3 m (two roads that should be one surface, joined by a ramp)
                            float worst = 0f; int wl = -1;
                            for (int dk = 1; dk <= 3; dk++)
                            {
                                float dd = dk;
                                if (!set.Top(P.x - n.x * dd, P.z - n.y * dd, 0, P.y - 1.2f, P.y + 1.2f, -1, out float yi, out _)) continue;
                                if (!set.Top(P.x + n.x * dd, P.z + n.y * dd, 0, P.y - 1.2f, P.y + 1.2f, -1, out float yd, out int td)) continue;
                                float rel = Mathf.Abs(yd - (P.y + (P.y - yi)));   // against the sheet's own plane carried on
                                if (rel > 0.08f * dd + 0.03f && rel > worst) { worst = rel; wl = td; }
                            }
                            if (wl >= 0) hits.Add(new StHit { p = P, dy = -worst, hi = r.slot, lo = set.t[wl].slot, tilt = true, gap = L / ns });
                        }
                    }
                    else
                    {
                        // the pavement's edge: a crack when pavement starts again within 1.5 m at this height with nothing at its level between
                        float gap = 0f;
                        for (float g = 0.15f; g <= 1.5f; g += 0.15f)
                            if (set.Top(P.x + n.x * g, P.z + n.y * g, 0, P.y - 0.3f, P.y + 0.3f, ti, out _, out _)) { gap = g; break; }
                        if (gap <= 0f) continue;
                        float gm = Mathf.Max(0.05f, gap * 0.5f);
                        bool fill = set.Top(P.x + n.x * gm, P.z + n.y * gm, 1, P.y - 0.03f, P.y + 3f, -1, out _, out _);
                        if (fill) continue;
                        float depth = set.Top(P.x + n.x * gm, P.z + n.y * gm, 1, P.y - 5f, P.y, -1, out float yf, out int tf) ? yf - P.y : -9.99f;
                        hits.Add(new StHit { p = P, dy = depth, hi = r.slot, lo = tf >= 0 ? set.t[tf].slot : -9, hole = true, gap = L / ns });
                    }
                }
            }
            return hits;
        }

        // ---------------------------------------------------------------- junction nodes
        sealed class StNodes
        {
            public CityMap map; public int[] deg; public string[] kind;
            public readonly Dictionary<long, List<int>> grid = new Dictionary<long, List<int>>();
            static long K(int i, int j) => ((long)i << 32) ^ (uint)j;
            public StNodes(CityMap map, CityMeshes.Trims trims)
            {
                this.map = map;
                int N = map.nodes.Length;
                deg = new int[N]; kind = new string[N];
                var sig = new HashSet<int>();
                try { foreach (var j in CitySignals.All(map, trims)) if (j.signal && j.nodes != null) foreach (int n in j.nodes) sig.Add(n); } catch (System.Exception ex) { Debug.LogWarning("[Steps] signals: " + ex.Message); }
                var zone = new Dictionary<int, bool>();
                try { foreach (var z in CityMeshes.Zones) { zone.TryGetValue(z.node, out bool bay); zone[z.node] = bay || z.bay; } } catch { }
                for (int n = 0; n < N; n++)
                {
                    int k = 0, one = 0;
                    foreach (int ei in map.nodeEdges[n]) { var e = map.edges[ei]; if (e.a == e.b) continue; k++; if (e.oneway || e.link) one++; }
                    deg[n] = k;
                    if (k < 3) continue;
                    kind[n] = sig.Contains(n) ? "signal" : zone.TryGetValue(n, out bool bay) ? (bay ? "turn bay" : "merge/split zone") : one >= 2 ? "one-way arms (divided / ramp)" : k == 3 ? "3-arm" : "4-arm+";
                    long key = K(Mathf.FloorToInt(map.nodes[n].x / 64f), Mathf.FloorToInt(map.nodes[n].y / 64f));
                    if (!grid.TryGetValue(key, out var l)) grid[key] = l = new List<int>();
                    l.Add(n);
                }
            }
            public int Nearest(float x, float z, float reach)
            {
                int best = -1; float bd = reach * reach;
                int ci = Mathf.FloorToInt(x / 64f), cj = Mathf.FloorToInt(z / 64f);
                for (int j = cj - 1; j <= cj + 1; j++)
                    for (int i = ci - 1; i <= ci + 1; i++)
                        if (grid.TryGetValue(K(i, j), out var l))
                            foreach (int n in l) { float d = (map.nodes[n] - new Vector2(x, z)).sqrMagnitude; if (d < bd) { bd = d; best = n; } }
                return best;
            }
        }

        sealed class StAgg
        {
            public float step2M, step3M, holeM, tiltM, worst; public Vector3 at; public bool worstHole;
            public readonly Dictionary<string, float> cls = new Dictionary<string, float>();
        }

        static string StClass(StHit h) => h.hole ? "HOLE (" + StSlotName(h.hi) + " | " + (h.lo == -9 ? "void" : StSlotName(h.lo)) + ")"
            : h.tilt ? "TILT " + StSlotName(h.hi) + " against " + StSlotName(h.lo) : "STEP " + StSlotName(h.hi) + " over " + StSlotName(h.lo);

        /// <summary><see cref="Shoot"/> with its own field of view (the hood camera's).</summary>
        static void StShoot(string dir, string name, Vector3 pos, Quaternion rot, float fov, int W, int H)
        {
            var camGO = new GameObject("~stepCam");
            var cam = camGO.AddComponent<Camera>();
            cam.transform.SetPositionAndRotation(pos, rot);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.72f, 0.78f, 0.86f);
            cam.nearClipPlane = 0.3f; cam.farClipPlane = FarM; cam.fieldOfView = fov;
            var rt = new RenderTexture(W, H, 24);
            cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            RenderTexture.active = null; cam.targetTexture = null;
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            Object.DestroyImmediate(tex); Object.DestroyImmediate(rt); Object.DestroyImmediate(camGO);
        }

        static string StDir()
        {
            string d = System.Environment.GetEnvironmentVariable("PSX_STEPS_DIR");
            if (string.IsNullOrEmpty(d)) d = Path.Combine(ProjectRoot(), "Screenshots", "City", "steps");
            Directory.CreateDirectory(d);
            return d;
        }
        static string StTag() => System.Environment.GetEnvironmentVariable("PSX_STEPS_TAG") ?? "run";
        static string StSwitches()
        {
            var l = new List<string>();
            foreach (System.Collections.DictionaryEntry kv in System.Environment.GetEnvironmentVariables())
            { string k = kv.Key as string; if (k != null && k.StartsWith("PSX_CITY_")) l.Add(k + "=" + kv.Value); }
            l.Sort(); return l.Count == 0 ? "(no PSX_CITY_ switch set)" : string.Join(" ", l);
        }

        /// <summary>
        /// THE SEAT CENSUS (whole city, no tile is built: the drawn profile itself). A ramp or branch station that the
        /// height solve SEATED on a host road (it is drawn inside or against the host's pavement) must move with the
        /// host when the drawn profile's vertical curves move the host. Listed: every following station whose drawn
        /// change stands more than 3 cm off its host's (CityElevation.VsSeatOff), grouped into places (one per
        /// branch edge end) by the junction they belong to.
        /// </summary>
        static void StSeatCensus(CityMap map, StNodes nodes, StringBuilder sb, string dir, string tag)
        {
            var off = CityElevation.VsSeatOff;
            var places = new Dictionary<long, (int edge, int node, float worst, Vector2 at, int n, float len, int host, bool follower, bool hard, int why)>();
            foreach (var (ei, st, h, hsAt, d, fol) in off)
            {
                var e = map.edges[ei];
                float s = e.stS[st];
                int node = s < e.length * 0.5f ? e.a : e.b;
                long key = ((long)ei << 1) | (s < e.length * 0.5f ? 0L : 1L);
                places.TryGetValue(key, out var p);
                if (p.n == 0) { p.edge = ei; p.node = node; p.host = h; p.follower = true; }
                p.n++; if ((fol & 1) == 0) p.follower = false; if ((fol & 2) != 0) p.hard = true;
                if (Mathf.Abs(d) > Mathf.Abs(p.worst)) { p.worst = d; p.at = e.PointAt(s); p.host = h; p.why = fol; }
                places[key] = p;
            }
            int over5 = 0, over10 = 0, over20 = 0, hardP = 0, hardS = 0; foreach (var p in places.Values) { float a = Mathf.Abs(p.worst); if (a > 0.05f) over5++; if (a > 0.10f) over10++; if (a > 0.20f) over20++; if (p.hard) hardP++; }
            foreach (var q in off) if ((q.Item6 & 2) != 0) hardS++;
            sb.AppendLine($"SEAT CENSUS {tag} (whole city, the drawn profile): {CityElevation.VsSeatStations} stations follow a host ({CityElevation.VsFollowers} of them past a seat's end, against the host's pavement; {CityElevation.VsFollowParted} of those more than 0.45 m off = parted in height, not read); {CityElevation.VsSeatHard} are the solve's SEATS (a ramp inside its host's pavement: read against the host's drawn SURFACE), the rest soft street seats (read against the host's drawn CHANGE); MORE THAN 3 cm OFF THEIR HOST: {off.Count} stations at {places.Count} branch ends (over 5 cm: {over5}, over 10 cm: {over10}, over 20 cm: {over20}); of them at the solve's seats and past their ends: {hardS} stations at {hardP} branch ends; branch edges put back on their host by the fix: {CityElevation.VsSeatClosedEdges} ({CityElevation.VsSeatClosedStations} stations, up to {CityElevation.VsSeatClosedMax:0.000} m; {CityElevation.VsSeatHeld} stations held by a deck or structure, {CityElevation.VsSeatRefused} branch edges with a station over 0.6 m off left whole)");
            sb.AppendLine("   " + CityElevation.VSmoothReport);
            // (round 2) why each branch end is still off (the reason of its worst station; the first that applies)
            string Why(int w, float worst) => (w & 4) != 0 ? "1 two levels: its edge left whole (a seat station over 0.6 m off; a wall between)"
                : (w & 8) != 0 ? "2 structure (the station or its host on a bridge / deck)"
                : (w & 16) != 0 ? "3 held by a deck / structure bound"
                : (w & 32) != 0 ? "4 junction end (the node keeps its height)"
                : (w & 64) != 0 ? "4b the greater of two roads that follow each other (left; the lesser moves)"
                : (w & 128) != 0 ? "4c still stepped, as PC125: weighted, the bend would be a hump"
                : (w & 256) != 0 ? "4d parted when first read (over 0.45 m): left, its ease does not fit"
                : (w & 1) != 0 ? "5 past the seat's end" : (w & 2) != 0 ? "6 other: a seat station" : "7 other: a soft street seat";
            var byWhy = new SortedDictionary<string, (int n, float worst)>();
            foreach (var p in places.Values) { string k = Why(p.why, p.worst); byWhy.TryGetValue(k, out var b); b.n++; b.worst = Mathf.Max(b.worst, Mathf.Abs(p.worst)); byWhy[k] = b; }
            sb.AppendLine("   BY REASON (branch ends still off, the worst in m):");
            foreach (var kv in byWhy) sb.AppendLine($"      {kv.Key,-78} {kv.Value.n,5} {kv.Value.worst,7:0.000}");
            var byKind = new SortedDictionary<string, (int n, float worst)>();
            foreach (var p in places.Values) { string k = (nodes.deg[p.node] >= 3 ? nodes.kind[p.node] : "2-arm node") + (map.edges[p.edge].link ? ", ramp / link" : ", street branch"); byKind.TryGetValue(k, out var b); b.n++; b.worst = Mathf.Max(b.worst, Mathf.Abs(p.worst)); byKind[k] = b; }
            sb.AppendLine("   BY JUNCTION KIND (branch ends off, the worst in m):");
            foreach (var kv in byKind) sb.AppendLine($"      {kv.Key,-48} {kv.Value.n,5} {kv.Value.worst,7:0.000}");
            var tsv = new StringBuilder("rank\tedge\tnode\tkind\thost\tx\tz\tlatlon\toff_m\tstations\tfollower_only\tbranch\thost_name\thard_seat\treason\n");
            sb.AppendLine("   WORST 30 (branch edge, its node, game x z, lat lon, the branch's drawn surface against its host's in m: - = the branch lies UNDER the pavement it runs in):");
            int rank = 0;
            foreach (var p in places.Values.OrderByDescending(q => Mathf.Abs(q.worst)))
            {
                rank++;
                string kd = nodes.deg[p.node] >= 3 ? nodes.kind[p.node] : "2-arm node";
                string ll = CityAudit.LatLon(p.at.x, p.at.y);
                tsv.Append(string.Format(StInv, "{0}\t{1}\t{2}\t{3}\t{4}\t{5:0.0}\t{6:0.0}\t{7}\t{8:0.000}\t{9}\t{10}\t{11}\t{12}\t{13}\t{14}\n", rank, p.edge, p.node, kd, p.host, p.at.x, p.at.y, ll, p.worst, p.n, p.follower ? 1 : 0, map.edges[p.edge].name, map.edges[p.host].name, p.hard ? 1 : 0, Why(p.why, p.worst)));
                if (rank <= 30) sb.AppendLine(string.Format(StInv, "   {0,2}. e{1} at n{2} [{3}] x {4:0.0} z {5:0.0} ({6}) {7:+0.000;-0.000} m over {8} stations{9}; '{10}' on host e{11} '{12}'", rank, p.edge, p.node, kd, p.at.x, p.at.y, ll, p.worst, p.n, (p.hard ? " SEAT" : " soft") + (p.follower ? " (past the seat's end only)" : ""), map.edges[p.edge].name, p.host, map.edges[p.host].name));
            }
            File.WriteAllText(Path.Combine(dir, "seatcensus_" + tag + ".tsv"), tsv.ToString());
            // (round 2) the tiles that hold a corrected edge (48 m round each of its points): the line gate's PSX_LG_TILES for an
            // OLD | NEW of exactly what the fix can have changed
            var tl = new SortedSet<(int, int)>();
            float TT = CityMeshes.TileSize;
            foreach (int ei in CityElevation.VsSeatClosedList)
                foreach (var p in map.edges[ei].pts)
                    for (int tz = Mathf.FloorToInt((p.y - 48f) / TT); tz <= Mathf.FloorToInt((p.y + 48f) / TT); tz++)
                        for (int tx = Mathf.FloorToInt((p.x - 48f) / TT); tx <= Mathf.FloorToInt((p.x + 48f) / TT); tx++) tl.Add((tx, tz));
            var tls = new StringBuilder();
            foreach (var (tx, tz) in tl) tls.Append(tx).Append(' ').Append(tz).Append('\n');
            File.WriteAllText(Path.Combine(dir, "seat_tiles_" + tag + ".txt"), tls.ToString());
            sb.AppendLine($"   corrected edges {CityElevation.VsSeatClosedList.Count} on {tl.Count} tiles (seat_tiles_{tag}.txt); eases no tried length kept inside the grade-break measure: {CityElevation.VsSeatEaseOver}; ends by the gate's measure {(CityElevation.VsEndFitOn ? "ON" : "OFF (PSX_CITY_STEPFIX_ENDS=0: as round 2)")}: {CityElevation.VsSeatThru} ends eased through a two-arm node, {CityElevation.VsSeatSpans} spans between two runs drawn again, {CityElevation.VsSeatPartedTaken} stations first read as parted taken with an end's ease, {CityElevation.VsSeatTapered} ends and spans weighted (no ease fits: part of PC125's step left), {CityElevation.VsSeatBetter} ends and spans on a better ease that still reads over PC125 (a bend under the hump limit in open road: the correction kept whole)");
            // (round 3) what the ends' and spans' reading decided, place by place
            var pl = new StringBuilder("pass\tedge\troad\twhat\ts\tx\tz\tlatlon\tlength_m\tmeasure_pct\n");
            var plBy = new SortedDictionary<string, int>();
            foreach (var q in CityElevation.VsPlanLog)
            {
                var ed = map.edges[q.edge]; var qp = ed.PointAt(Mathf.Clamp(q.s, 0f, ed.length));
                pl.Append(string.Format(StInv, "{0}\t{1}\t{2}\t{3}\t{4:0.0}\t{5:0.0}\t{6:0.0}\t{7}\t{8:0.0}\t{9:0.000}\n", q.pass, q.edge, ed.name, q.what, q.s, qp.x, qp.y, CityAudit.LatLon(qp.x, qp.y), q.a, q.b * 100f));
                plBy.TryGetValue(q.what, out int pn); plBy[q.what] = pn + 1;
            }
            File.WriteAllText(Path.Combine(dir, "planlog_" + tag + ".tsv"), pl.ToString());
            foreach (var kv in plBy) sb.AppendLine($"      {kv.Value,5}  {kv.Key}");
            // (round 3) the solve's own forecast of the line gate's new grade breaks
            CityElevation.NewBreakCensus(map);
            var nb = new StringBuilder("edge\troad\ts\tx\tz\tlatlon\tk_new_pct\tk_pc125_pct\tlimit_pct\n");
            foreach (var b in CityElevation.VsNewBreaks)
            {
                var ed = map.edges[b.edge]; var bp = ed.PointAt(b.s);
                nb.Append(string.Format(StInv, "{0}\t{1}\t{2:0.0}\t{3:0.0}\t{4:0.0}\t{5}\t{6:0.000}\t{7:0.000}\t{8:0.000}\n", b.edge, ed.name, b.s, bp.x, bp.y, CityAudit.LatLon(bp.x, bp.y), b.kNew * 100f, b.kOrg * 100f, b.lim * 100f));
            }
            File.WriteAllText(Path.Combine(dir, "newbreaks_" + tag + ".tsv"), nb.ToString());
            sb.AppendLine($"   the solve's own forecast of new grade breaks (its reading of the gate's measure over the limit where PC125's is not within 24 m, along the {CityElevation.VsChangedEdges} edges the fix changed): {CityElevation.VsNewBreaks.Count} (newbreaks_{tag}.tsv)");
        }

        /// <summary>
        /// (round 2) THE TOUCH CENSUS, whole city, plan + drawn profile, no tile built (CityElevation.VsTouchOff): every pair of
        /// road ribbons whose pavements touch or overlap in plan with no seat between them, the lesser road's stations more
        /// than 3 cm off the greater road's drawn surface. Excused by rule and counted apart: the greater road on structure
        /// there (a bridge, a tunnel, a deck), more than 1.5 m apart (a grade separation). Listed apart: 0.6 - 1.5 m (two
        /// levels by the tile build's own 0.6 m rule: a wall or a bank stands between). Lots are not roads: none here.
        /// </summary>
        static void StTouchCensus(CityMap map, StNodes nodes, StringBuilder sb, string dir, string tag)
        {
            var off = CityElevation.VsTouchOff;
            string Kind(CityMap.Edge e, CityMap.Edge h) => e.oneway && h.oneway && !e.link && !h.link && !string.IsNullOrEmpty(e.name) && e.name == h.name ? "two halves of one divided road"
                : e.link ? "ramp / link beside a road" : h.link ? "road beside a ramp / link" : "street beside a road";
            var places = new Dictionary<long, (int e, int h, float worst, Vector2 at, float m, int n, int band)>();
            foreach (var (ei, st, h, hsAt, d, band, m) in off)
            {
                long key = ((long)ei << 24) ^ (uint)h;
                places.TryGetValue(key, out var p);
                if (p.n == 0) { p.e = ei; p.h = h; p.band = band; }
                p.n++; p.m += m; if (band < p.band) p.band = band;
                if (Mathf.Abs(d) > Mathf.Abs(p.worst)) { p.worst = d; p.at = map.edges[ei].PointAt(map.edges[ei].stS[st]); }
                places[key] = p;
            }
            var byKind = new SortedDictionary<string, (int n, float m, float worst, int n2, float m2)>();
            int one = 0, two = 0; float mOne = 0f, mTwo = 0f;
            foreach (var p in places.Values)
            {
                string k = Kind(map.edges[p.e], map.edges[p.h]);
                byKind.TryGetValue(k, out var b);
                if (p.band == 0) { b.n++; b.m += p.m; b.worst = Mathf.Max(b.worst, Mathf.Min(Mathf.Abs(p.worst), 0.6f)); one++; mOne += p.m; }
                else { b.n2++; b.m2 += p.m; two++; mTwo += p.m; }
                byKind[k] = b;
            }
            sb.AppendLine($"TOUCH CENSUS {tag} (whole city; road against road, no seat; PSX_CITY_STEPFIX_TOUCH {(CityElevation.VsTouchOn ? "ON" : "off")}): {CityElevation.VsTouchStations} stations of a lesser road touch a greater road's pavement in plan; excused: {CityElevation.VsTouchStructure} with the greater road on structure, {CityElevation.VsTouchSeparated} more than 1.5 m apart; MORE THAN 3 cm APART: {off.Count} stations in {places.Count} pairs: ONE SURFACE BY THE TILE BUILD'S RULE (3 cm - 0.6 m) {one} pairs, {mOne:0} m; two levels (0.6 - 1.5 m) {two} pairs, {mTwo:0} m");
            sb.AppendLine("   BY KIND (pairs 3 cm - 0.6 m, metres, worst m | pairs 0.6 - 1.5 m, metres):");
            foreach (var kv in byKind) sb.AppendLine($"      {kv.Key,-34} {kv.Value.n,5} {kv.Value.m,8:0} {kv.Value.worst,7:0.000} | {kv.Value.n2,5} {kv.Value.m2,8:0}");
            var tsv = new StringBuilder("rank\tedge\tgreater\tnode\tnode_kind\tkind\tx\tz\tlatlon\toff_m\tmetres\tstations\tband\tname\tgreater_name\n");
            sb.AppendLine("   WORST 30 of the one-surface band (lesser edge / greater edge, nearest junction, game x z, lat lon, m apart: - = the lesser road lies under, metres of it):");
            int rank = 0;
            foreach (var p in places.Values.OrderBy(q => q.band).ThenByDescending(q => Mathf.Abs(q.worst)))
            {
                rank++;
                int nd = nodes.Nearest(p.at.x, p.at.y, 120f);
                string k = Kind(map.edges[p.e], map.edges[p.h]);
                string ll = CityAudit.LatLon(p.at.x, p.at.y);
                tsv.Append(string.Format(StInv, "{0}\t{1}\t{2}\t{3}\t{4}\t{5}\t{6:0.0}\t{7:0.0}\t{8}\t{9:0.000}\t{10:0.0}\t{11}\t{12}\t{13}\t{14}\n", rank, p.e, p.h, nd, nd >= 0 ? nodes.kind[nd] : "", k, p.at.x, p.at.y, ll, p.worst, p.m, p.n, p.band, map.edges[p.e].name, map.edges[p.h].name));
                if (rank <= 30 && p.band == 0) sb.AppendLine(string.Format(StInv, "   {0,2}. e{1} / e{2} at n{3} [{4}] x {5:0.0} z {6:0.0} ({7}) {8:+0.000;-0.000} m, {9:0} m; '{10}' against '{11}'; {12}", rank, p.e, p.h, nd, nd >= 0 ? nodes.kind[nd] : "-", p.at.x, p.at.y, ll, p.worst, p.m, map.edges[p.e].name, map.edges[p.h].name, k));
            }
            File.WriteAllText(Path.Combine(dir, "touchcensus_" + tag + ".tsv"), tsv.ToString());
        }

        /// <summary>
        /// (JUNCTION-1217) THE CONTACT CENSUS: every place where two pavements must be one surface (CityElevation.JlContacts), how
        /// far it stands off beyond what is allowed, on the drawn profile as it is now; and the tiles where the rule moved a road.
        /// With PSX_CITY_JLEVEL=0 the same contacts are listed and nothing is moved (the OLD column).
        /// </summary>
        static void StLevelCensus(CityMap map, StNodes nodes, StringBuilder sb, string dir, string tag)
        {
            sb.AppendLine("CONTACT CENSUS " + tag + ": " + CityElevation.JlReport);
            var tsv = new StringBuilder("kind\tedge\thost\ts\ths\tx\tz\tlatlon\tbefore_m\tnow_m\tallowed_m\tover_m\tname\thost_name\n");
            var all = new List<(CityElevation.JlContact c, float now, float over)>();
            foreach (var c in CityElevation.JlContacts)
            {
                float now = CityElevation.JlOffNow(map, c);
                all.Add((c, now, Mathf.Max(0f, Mathf.Abs(now) - c.allow)));
            }
            foreach (CityElevation.JlKind k in System.Enum.GetValues(typeof(CityElevation.JlKind)))
            {
                var l = all.Where(q => q.c.kind == k).ToList(); if (l.Count == 0) continue;
                sb.AppendLine(string.Format(StInv, "   {0,-6} {1,6} contacts; beyond what is allowed by 3 cm: {2,5} (over 10 cm {3,4}, over 20 cm {4,4}), worst {5:0.000} m", k, l.Count, l.Count(q => q.over > 0.03f), l.Count(q => q.over > 0.1f), l.Count(q => q.over > 0.2f), l.Max(q => q.over)));
                var seen = new HashSet<long>();
                foreach (var q in l.OrderByDescending(q => q.over))
                {
                    if (q.over <= 0.03f) break;
                    if (!seen.Add(((long)q.c.e << 24) ^ q.c.h)) continue;
                    var e = map.edges[q.c.e]; var p = e.PointAt(q.c.s);
                    tsv.Append(string.Format(StInv, "{0}\t{1}\t{2}\t{3:0.0}\t{4:0.0}\t{5:0.0}\t{6:0.0}\t{7}\t{8:0.000}\t{9:0.000}\t{10:0.000}\t{11:0.000}\t{12}\t{13}\n", k, q.c.e, q.c.h, q.c.s, q.c.hs, p.x, p.y, CityAudit.LatLon(p.x, p.y), q.c.off, q.now, q.c.allow, q.over, e.name, map.edges[q.c.h].name));
                }
            }
            File.WriteAllText(Path.Combine(dir, "contacts_" + tag + ".tsv"), tsv.ToString());
            var tl = new SortedSet<(int, int)>(); float TT = CityMeshes.TileSize; int[] by = new int[5];
            foreach (var (ei, s, d) in CityElevation.JlMoved)
            {
                float a = Mathf.Abs(d); by[a < 0.02f ? 0 : a < 0.05f ? 1 : a < 0.1f ? 2 : a < 0.2f ? 3 : 4]++;
                var p = map.edges[ei].PointAt(s);
                for (int tz = Mathf.FloorToInt((p.y - 24f) / TT); tz <= Mathf.FloorToInt((p.y + 24f) / TT); tz++)
                    for (int tx = Mathf.FloorToInt((p.x - 24f) / TT); tx <= Mathf.FloorToInt((p.x + 24f) / TT); tx++) tl.Add((tx, tz));
            }
            var tls = new StringBuilder(); foreach (var (tx, tz) in tl) tls.Append(tx).Append(' ').Append(tz).Append('\n');
            File.WriteAllText(Path.Combine(dir, "level_tiles_" + tag + ".txt"), tls.ToString());
            sb.AppendLine($"   stations moved by 5 mm - 2 cm {by[0]}, to 5 cm {by[1]}, to 10 cm {by[2]}, to 20 cm {by[3]}, more {by[4]}; on {tl.Count} tiles (level_tiles_{tag}.txt)");
            var mv = new StringBuilder("edge\tlink\tcls\ts\tx\tz\td_m\tname\n");
            foreach (var (ei, s, d) in CityElevation.JlMoved.OrderByDescending(q => Mathf.Abs(q.d)).Take(400)) { var e = map.edges[ei]; var p = e.PointAt(s); mv.Append(string.Format(StInv, "{0}\t{1}\t{2}\t{3:0.0}\t{4:0.0}\t{5:0.0}\t{6:0.000}\t{7}\n", ei, e.link ? 1 : 0, e.cls, s, p.x, p.y, d, e.name)); }
            File.WriteAllText(Path.Combine(dir, "level_moved_" + tag + ".tsv"), mv.ToString());
        }

        static bool stNoExit; static int stWorstCode;
        static void StExit(int code)
        {
            stWorstCode = Mathf.Max(stWorstCode, code);
            if (Application.isBatchMode && !stNoExit) EditorApplication.Exit(code);
        }
        /// <summary>One editor for several parts (the map is loaded and solved once): the census when PSX_STEPS_SCOPE is
        /// set, the probe when PSX_STEPS_SPOTS is, the survey when PSX_STEPS_SURVEY is.
        ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunStepBatch</summary>
        public static void RunStepBatch()
        {
            stNoExit = true; stWorstCode = 0;
            try
            {
                if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("PSX_STEPS_SCOPE"))) RunStepCensus();
                if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("PSX_STEPS_SPOTS"))) RunStepProbe();
                if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("PSX_STEPS_SURVEY"))) RunStepSurvey();
            }
            finally { stNoExit = false; }
            if (Application.isBatchMode) EditorApplication.Exit(stWorstCode);
        }

        /// <summary>The seat census alone (seconds after the map's load): -executeMethod PSXRacing.EditorTools.CityRefSpots.RunSeatCensus</summary>
        public static void RunSeatCensus()
        {
            int code = 0; string dir = StDir(), tag = StTag();
            var sb = new StringBuilder($"SEAT CENSUS RUN {System.DateTime.Now:yyyy-MM-dd HH:mm} tag {tag}; PSX_CITY_STEPFIX {(CityMeshes.StepFixOn ? "ON" : "OFF")}; switches: {StSwitches()}\n");
            try
            {
                var map = CityMap.Get();
                if (map == null) throw new System.Exception("no city data");
                var trims = CityMeshes.NodeTrims(map);
                var nd2 = new StNodes(map, trims);
                StSeatCensus(map, nd2, sb, dir, tag);
                StTouchCensus(map, nd2, sb, dir, tag);
                StLevelCensus(map, nd2, sb, dir, tag);
                sb.AppendLine("SEAT CENSUS OK");
            }
            catch (System.Exception ex) { sb.AppendLine("SEAT CENSUS FAILED: " + ex); Debug.LogException(ex); code = 1; }
            File.WriteAllText(Path.Combine(dir, "seatcensus_" + tag + ".txt"), sb.ToString());
            Debug.Log("[Steps]\n" + sb);
            StExit(code);
        }

        // ================================================================ THE CENSUS
        public static void RunStepCensus()
        {
            int code = 0;
            string dir = StDir(), tag = StTag();
            var sb = new StringBuilder();
            var tsv = new StringBuilder("rank\tnode\tkind\tx\tz\tlatlon\tworst_m\tworst_is_hole\tstep3_m\tstep2_m\thole_m\tclasses\troads\ttilt_m\n");
            try
            {
                var map = CityMap.Get();
                if (map == null) throw new System.Exception("no city data");
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var trims = CityMeshes.NodeTrims(map);
                var buildings = CityBuildings.Precompute(map);
                var nodes = new StNodes(map, trims);
                float T = CityMeshes.TileSize;
                float maxMin = float.TryParse(System.Environment.GetEnvironmentVariable("PSX_STEPS_MAXMIN"), NumberStyles.Float, StInv, out float mm) ? mm : 12f;
                string scopeEnv = System.Environment.GetEnvironmentVariable("PSX_STEPS_SCOPE");
                if (string.IsNullOrEmpty(scopeEnv)) scopeEnv = "all";
                var all = new List<int>(); for (int n = 0; n < map.nodes.Length; n++) if (nodes.deg[n] >= 3) all.Add(n);
                var scope = new List<int>(); var seen = new HashSet<int>(); var scopeNote = new List<string>();
                foreach (var part in scopeEnv.Split(';'))
                {
                    var q = part.Split(':');
                    if (q[0] == "all") { foreach (int n in all) if (seen.Add(n)) scope.Add(n); scopeNote.Add($"all {all.Count} junctions"); }
                    else if (q[0] == "near" && q.Length > 1)
                    {
                        var c = q[1].Split(','); var p = new Vector2(float.Parse(c[0], StInv), float.Parse(c[1], StInv)); float r = float.Parse(c[2], StInv);
                        int k = 0; foreach (int n in all.OrderBy(n => (map.nodes[n] - p).sqrMagnitude)) { if ((map.nodes[n] - p).magnitude > r) break; if (seen.Add(n)) { scope.Add(n); k++; } }
                        scopeNote.Add($"{k} junctions within {r:0} m of ({p.x:0},{p.y:0})");
                    }
                    else if (q[0] == "sample" && q.Length > 1)
                    {
                        int want = int.Parse(q[1]); int stride = Mathf.Max(1, all.Count / Mathf.Max(1, want)); int k = 0;
                        for (int i = stride / 2; i < all.Count && k < want; i += stride) if (seen.Add(all[i])) { scope.Add(all[i]); k++; }
                        scopeNote.Add($"an even sample of {k} of the city's {all.Count} junctions (every {stride}th by node id)");
                    }
                    else if (q[0] == "nodes" && q.Length > 1) { foreach (var s in q[1].Split(',')) if (int.TryParse(s, out int n) && n >= 0 && n < map.nodes.Length && seen.Add(n)) scope.Add(n); scopeNote.Add("named nodes"); }
                }
                // the tiles, in the scope's order
                var tiles = new List<(int x, int z)>(); var tset = new HashSet<long>();
                foreach (int n in scope)
                {
                    var p = map.nodes[n];
                    for (int tz = Mathf.FloorToInt((p.y - StNodeReachM) / T); tz <= Mathf.FloorToInt((p.y + StNodeReachM) / T); tz++)
                        for (int tx = Mathf.FloorToInt((p.x - StNodeReachM) / T); tx <= Mathf.FloorToInt((p.x + StNodeReachM) / T); tx++)
                            if (tset.Add(((long)tx << 32) ^ (uint)tz)) tiles.Add((tx, tz));
                }
                sb.AppendLine($"STEP CENSUS {System.DateTime.Now:yyyy-MM-dd HH:mm} tag {tag}; PSX_CITY_STEPFIX {(CityMeshes.StepFixOn ? "ON" : "OFF")}; switches: {StSwitches()}");
                sb.AppendLine($"graph {map.graphHash:x8}, {map.edges.Length} edges, {all.Count} junction nodes (3+ arms); scope: {string.Join(" + ", scopeNote)} = {scope.Count} junctions on {tiles.Count} tiles of {T:0} m; map + trims + buildings {clock.Elapsed.TotalSeconds:0} s");
                StSeatCensus(map, nodes, sb, dir, tag);
                var agg = new Dictionary<int, StAgg>();
                var mid = new StAgg();
                double buildMs = 0, scanMs = 0; long roadTris = 0; int done = 0; var scanned = new HashSet<long>();
                var budget = System.Diagnostics.Stopwatch.StartNew();
                foreach (var (tx, tz) in tiles)
                {
                    if (budget.Elapsed.TotalMinutes > maxMin) break;
                    var c0 = System.Diagnostics.Stopwatch.StartNew();
                    var tm = CityMeshes.Build(map, trims, buildings, tx, tz);
                    buildMs += c0.Elapsed.TotalMilliseconds;
                    done++; scanned.Add(((long)tx << 32) ^ (uint)tz);
                    if (tm == null || tm.roads == null) continue;
                    for (int sm = 0; sm < tm.roads.subMeshCount; sm++) roadTris += tm.roads.GetIndexCount(sm) / 3;
                    c0.Restart();
                    var set = new StSet { org = tm.origin };
                    StLoad(set, tm);
                    var hits = StScan(set, 0.02f, null);
                    scanMs += c0.Elapsed.TotalMilliseconds;
                    foreach (var h in hits)
                    {
                        var w = h.p + set.org;
                        int n = nodes.Nearest(w.x, w.z, StNodeReachM);
                        StAgg a;
                        if (n < 0) a = mid; else if (!agg.TryGetValue(n, out a)) agg[n] = a = new StAgg();
                        if (h.hole) a.holeM += h.gap; else if (h.tilt) a.tiltM += h.gap; else { a.step2M += h.gap; if (h.dy < -0.03f) a.step3M += h.gap; }
                        bool counts = h.hole || h.tilt || h.dy < -0.03f;
                        if (counts) { string c = StClass(h); a.cls.TryGetValue(c, out float m0); a.cls[c] = m0 + h.gap; }
                        float mag = h.hole ? Mathf.Min(-h.dy, 9.99f) : -h.dy;
                        if (counts && mag > a.worst) { a.worst = mag; a.at = w; a.worstHole = h.hole; }
                    }
                    Object.DestroyImmediate(tm.roads); if (tm.ground != null) Object.DestroyImmediate(tm.ground);
                }
                // a junction is scanned when every tile its reach touches was
                bool Whole(int n)
                {
                    var p = map.nodes[n];
                    for (int tz = Mathf.FloorToInt((p.y - StNodeReachM) / T); tz <= Mathf.FloorToInt((p.y + StNodeReachM) / T); tz++)
                        for (int tx = Mathf.FloorToInt((p.x - StNodeReachM) / T); tx <= Mathf.FloorToInt((p.x + StNodeReachM) / T); tx++)
                            if (!scanned.Contains(((long)tx << 32) ^ (uint)tz)) return false;
                    return true;
                }
                var scopeDone = scope.Where(Whole).ToList();
                sb.AppendLine($"tiles built {done} of {tiles.Count}{(done < tiles.Count ? $" (STOPPED at the {maxMin:0} min budget)" : "")}; junctions wholly scanned {scopeDone.Count} of {scope.Count}; tile build {buildMs / Mathf.Max(1, done):0} ms a tile ({buildMs / 1000.0:0} s), scan {scanMs / Mathf.Max(1, done):0} ms a tile; road triangles {roadTris / Mathf.Max(1, done)} a tile ({roadTris} in all)");
                // a junction FAILS with 0.5 m or more of step over 3 cm, or of hole
                const float FailM = 0.5f, TiltFailM = 1f;
                var byKind = new SortedDictionary<string, (int n, int fail, int fail2, float m3, float mh)>();
                var byClass = new SortedDictionary<string, (int junctions, float m)>();
                int fails = 0, fails2 = 0, holeJ = 0, tiltJ = 0, stepJ = 0; float m3 = 0, m2 = 0, mh = 0, mt = 0;
                var rows = new List<(int n, StAgg a)>();
                foreach (int n in scopeDone)
                {
                    agg.TryGetValue(n, out var a);
                    string kd = nodes.kind[n] ?? "?";
                    byKind.TryGetValue(kd, out var bk); bk.n++;
                    if (a != null)
                    {
                        bool f = a.step3M >= FailM || a.holeM >= FailM || a.tiltM >= TiltFailM;
                        if (f) { fails++; bk.fail++; rows.Add((n, a)); foreach (var c in a.cls) if (c.Value >= FailM) { byClass.TryGetValue(c.Key, out var bc); bc.junctions++; bc.m += c.Value; byClass[c.Key] = bc; } }
                        if (a.step2M >= FailM || a.holeM >= FailM) { fails2++; bk.fail2++; }
                        if (a.holeM >= FailM) holeJ++;
                        if (a.tiltM >= TiltFailM) tiltJ++;
                        if (a.step3M >= FailM) stepJ++;
                        mt += a.tiltM;
                        m3 += a.step3M; m2 += a.step2M; mh += a.holeM; bk.m3 += a.step3M; bk.mh += a.holeM;
                    }
                    byKind[kd] = bk;
                }
                sb.AppendLine($"CENSUS {tag}: FAILING junctions (0.5 m or more of step over 3 cm, or of hole, or 1 m or more of tilt): {fails} of {scopeDone.Count}; by fault: step over 3 cm {stepJ}, tilt (two sheets joined by a ramp: over 8 % + 3 cm against the sheet's own slope within 3 m) {tiltJ}, hole {holeJ}; at a 2 cm step threshold {fails2} (steps and holes only); tilt metres {mt:0.0}; step metres over 3 cm {m3:0.0}, over 2 cm {m2:0.0}; hole metres {mh:0.0}; mid-block (no junction within {StNodeReachM:0} m) step metres over 3 cm {mid.step3M:0.0}, hole metres {mid.holeM:0.0}");
                sb.AppendLine("BY JUNCTION KIND (junctions, failing at 3 cm, failing at 2 cm, step metres over 3 cm, hole metres):");
                foreach (var kv in byKind) sb.AppendLine($"   {kv.Key,-32} {kv.Value.n,6} {kv.Value.fail,6} {kv.Value.fail2,6} {kv.Value.m3,9:0.0} {kv.Value.mh,9:0.0}");
                sb.AppendLine("BY CLASS (failing junctions carrying 0.5 m or more of it, metres):");
                foreach (var kv in byClass.OrderByDescending(k => k.Value.m)) sb.AppendLine($"   {kv.Key,-44} {kv.Value.junctions,6} {kv.Value.m,9:0.0}");
                sb.AppendLine("WORST 30 (node, kind, game x z, lat lon, worst step m, metres over 3 cm, hole metres, classes, roads):");
                int rank = 0;
                foreach (var (n, a) in rows.OrderByDescending(r => r.a.worstHole ? 0.5f * Mathf.Min(r.a.worst, 1f) : r.a.worst).ThenByDescending(r => r.a.step3M))
                {
                    rank++;
                    string roads = string.Join(" / ", map.nodeEdges[n].Select(ei => map.edges[ei].name).Where(s => !string.IsNullOrEmpty(s)).Distinct().Take(3));
                    string cls = string.Join("; ", a.cls.OrderByDescending(c => c.Value).Take(3).Select(c => $"{c.Key} {c.Value:0.0} m"));
                    string ll = CityAudit.LatLon(a.at.x, a.at.z);
                    tsv.Append(string.Format(StInv, "{0}\t{1}\t{2}\t{3:0.0}\t{4:0.0}\t{5}\t{6:0.000}\t{7}\t{8:0.0}\t{9:0.0}\t{10:0.0}\t{11}\t{12}\t{13:0.0}\n", rank, n, nodes.kind[n], a.at.x, a.at.z, ll, a.worst, a.worstHole ? 1 : 0, a.step3M, a.step2M, a.holeM, cls, roads, a.tiltM));
                    if (rank <= 30) sb.AppendLine(string.Format(StInv, "  {0,2}. n{1} [{2}] x {3:0.0} z {4:0.0} ({5}) worst {6:0.000} m{7}, step {8:0.0} m over 3 cm, tilt {12:0.0} m, hole {9:0.0} m; {10}; {11}", rank, n, nodes.kind[n], a.at.x, a.at.z, ll, a.worst, a.worstHole ? " (hole)" : "", a.step3M, a.holeM, cls, roads, a.tiltM));
                }
                sb.AppendLine($"STEP CENSUS OK in {clock.Elapsed.TotalSeconds:0} s");
            }
            catch (System.Exception ex) { sb.AppendLine("STEP CENSUS FAILED: " + ex); Debug.LogException(ex); code = 1; }
            File.WriteAllText(Path.Combine(dir, "census_" + tag + ".txt"), sb.ToString());
            File.WriteAllText(Path.Combine(dir, "census_" + tag + ".tsv"), tsv.ToString());
            Debug.Log("[Steps]\n" + sb);
            StExit(code);
        }

        // ================================================================ THE PROBE (pictures, who drew what, sections)
        static readonly List<(Vector3 a, Vector3 b, Vector3 c, string who)> stRecs = new List<(Vector3, Vector3, Vector3, string)>();
        static Vector2 stSpot; static float stSpotR = 60f;
        static void StHook(object bucket, List<int> tl, int t0)
        {
            var v = CityMeshes.ProvVerts(bucket);
            if (v == null || tl == null) return;
            var o = CityMeshes.ProvTileOrigin;
            bool near = false;
            for (int i = t0; i < tl.Count && !near; i++)
            {
                int vi = tl[i]; if (vi < 0 || vi >= v.Count) continue;
                var p = v[vi] + o;
                if ((new Vector2(p.x, p.z) - stSpot).sqrMagnitude < stSpotR * stSpotR) near = true;
            }
            if (!near) return;
            var st = new System.Diagnostics.StackTrace(1, true);
            var sbw = new StringBuilder(); int got = 0;
            for (int i = 0; i < st.FrameCount && got < 4; i++)
            {
                var f = st.GetFrame(i); var m = f.GetMethod();
                string tn = m?.DeclaringType?.Name ?? "";
                if (tn == "Bucket" || m?.Name == "EarcutInto" || m?.Name == "StripTris") continue;
                string nm = m == null ? "?" : m.Name;
                int lt = nm.IndexOf('<'), gt = nm.IndexOf('>');
                if (lt >= 0 && gt > lt) nm = nm.Substring(lt + 1, gt - lt - 1);
                else if (tn.StartsWith("<")) { int g2 = tn.IndexOf('>'); if (g2 > 1) nm = tn.Substring(1, g2 - 1); }
                string file = f.GetFileName(); file = file == null ? "?" : Path.GetFileName(file);
                if (got > 0) sbw.Append(" < ");
                sbw.Append(nm).Append(" (").Append(file).Append(':').Append(f.GetFileLineNumber()).Append(')');
                got++;
            }
            string who = sbw.ToString();
            for (int i = t0; i + 2 < tl.Count; i += 3)
            {
                int ia = tl[i], ib = tl[i + 1], ic = tl[i + 2];
                if (ia >= v.Count || ib >= v.Count || ic >= v.Count) continue;
                stRecs.Add((v[ia] + o, v[ib] + o, v[ic] + o, who));
            }
        }
        /// <summary>Who drew the pavement at a point: the recorded triangle over (x, z) nearest in height.</summary>
        static string StWho(Vector3 w)
        {
            string best = "?"; float bd = 0.05f;
            foreach (var r in stRecs)
            {
                float den = (r.b.z - r.c.z) * (r.a.x - r.c.x) + (r.c.x - r.b.x) * (r.a.z - r.c.z);
                if (Mathf.Abs(den) < 1e-9f) continue;
                float l1 = ((r.b.z - r.c.z) * (w.x - r.c.x) + (r.c.x - r.b.x) * (w.z - r.c.z)) / den;
                float l2 = ((r.c.z - r.a.z) * (w.x - r.c.x) + (r.a.x - r.c.x) * (w.z - r.c.z)) / den;
                float l3 = 1f - l1 - l2;
                if (l1 < -0.02f || l2 < -0.02f || l3 < -0.02f) continue;
                float d = Mathf.Abs(l1 * r.a.y + l2 * r.b.y + l3 * r.c.y - w.y);
                if (d < bd) { bd = d; best = r.who; }
            }
            return best;
        }

        struct StSpot { public string id; public Vector3 pos; public Vector2 fwd; public int edge; public float s; }
        static List<StSpot> StSpots(CityMap map, string env)
        {
            var l = new List<StSpot>();
            foreach (var item in (env ?? "").Split(';'))
            {
                var v = item.Split(',');
                if (v.Length < 4) continue;
                var sp = new StSpot { id = v[0].Trim(), edge = -1 };
                if (v[1].Trim().StartsWith("p") || v[1].Trim().StartsWith("q"))
                {
                    // "id,pEDGE,x,z": the eye on that edge 22 m short of the point, looking at it along the edge ("id,q,x,z": the nearest road)
                    var at = new Vector2(float.Parse(v[2], StInv), float.Parse(v[3], StInv));
                    int ei;
                    if (v[1].Trim().StartsWith("q")) { if (!map.NearestRoadPoint(at, 80f, false, out ei, out _, out _)) continue; }
                    else ei = int.Parse(v[1].Trim().Substring(1));
                    var e = map.edges[ei];
                    float bs = 0f, bd = 1e9f;
                    for (int k = 0; k + 1 < e.pts.Length; k++)
                    {
                        var a = e.pts[k]; var b = e.pts[k + 1]; var ab = b - a;
                        float t = Mathf.Clamp01(Vector2.Dot(at - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                        float dd = (a + ab * t - at).magnitude;
                        if (dd < bd) { bd = dd; bs = e.s[k] + t * ab.magnitude; }
                    }
                    float dir = bs < e.length * 0.5f ? -1f : 1f;
                    float s = Mathf.Clamp(bs - dir * 22f, 0f, e.length);
                    var tg = e.TangentAt(s) * dir;
                    var p = e.PointAt(s);
                    sp.pos = new Vector3(p.x, e.YAt(s), p.y); sp.fwd = tg; sp.edge = ei; sp.s = s;
                }
                else if (v[1].Trim().StartsWith("e"))
                {
                    int ei = int.Parse(v[1].Trim().Substring(1)); var e = map.edges[ei];
                    float s = Mathf.Clamp(float.Parse(v[2], StInv), 0f, e.length); float dir = float.Parse(v[3], StInv) >= 0f ? 1f : -1f;
                    float off = v.Length > 4 ? float.Parse(v[4], StInv) : 0f;
                    var t = e.TangentAt(s) * dir; var right = new Vector2(t.y, -t.x);
                    var p = e.PointAt(s) + right * off;
                    sp.pos = new Vector3(p.x, e.YAt(s), p.y); sp.fwd = t; sp.edge = ei; sp.s = s;
                }
                else
                {
                    float x = float.Parse(v[1], StInv), z = float.Parse(v[2], StInv), hdg = float.Parse(v[3], StInv) * Mathf.Deg2Rad;
                    float y = 0f;
                    if (map.NearestRoadPoint(new Vector2(x, z), 60f, false, out int ei, out float s, out _)) { y = map.edges[ei].YAt(s); sp.edge = ei; sp.s = s; }
                    sp.pos = new Vector3(x, y, z); sp.fwd = new Vector2(Mathf.Sin(hdg), Mathf.Cos(hdg));
                }
                l.Add(sp);
            }
            return l;
        }

        public static void RunStepProbe()
        {
            int code = 0;
            string dir = StDir(), tag = StTag();
            var sb = new StringBuilder($"STEP PROBE {System.DateTime.Now:yyyy-MM-dd HH:mm} tag {tag}; PSX_CITY_STEPFIX {(CityMeshes.StepFixOn ? "ON" : "OFF")}; switches: {StSwitches()}\n");
            bool shots = System.Environment.GetEnvironmentVariable("PSX_STEPS_SHOTS") != "0";
            float R = float.TryParse(System.Environment.GetEnvironmentVariable("PSX_STEPS_R"), NumberStyles.Float, StInv, out float rr) ? rr : 45f;
            float ahead = float.TryParse(System.Environment.GetEnvironmentVariable("PSX_STEPS_AHEAD"), NumberStyles.Float, StInv, out float ah) ? ah : 22f;
            var go = new GameObject("~citySteps");
            try
            {
                var map = CityMap.Get();
                if (map == null) throw new System.Exception("no city data");
                var trims = CityMeshes.NodeTrims(map);
                var buildings = CityBuildings.Precompute(map);
                var nodes = new StNodes(map, trims);
                { var ss = new StringBuilder(); StSeatCensus(map, nodes, ss, dir, tag); StTouchCensus(map, nodes, ss, dir, tag); sb.Append(ss); }
                float T = CityMeshes.TileSize;
                CityWorld world = null;
                if (shots)
                {
                    PSXRacingBuilder.EnsureCityTextures();
                    DayLight();
                    world = go.AddComponent<CityWorld>();
                }
                foreach (var sp in StSpots(map, System.Environment.GetEnvironmentVariable("PSX_STEPS_SPOTS")))
                {
                    var f3 = new Vector3(sp.fwd.x, 0f, sp.fwd.y);
                    var centre = sp.pos + f3 * ahead;
                    sb.Append(string.Format(StInv, "== {0}: eye over ({1:0.0}, {2:0.00}, {3:0.0}) heading {4:0} deg ({5}); nearest edge e{6} '{7}' s {8:0.0}; scan centre ({9:0.0}, {10:0.0}) R {11:0}\n",
                        sp.id, sp.pos.x, sp.pos.y, sp.pos.z, Mathf.Repeat(Mathf.Atan2(sp.fwd.x, sp.fwd.y) * Mathf.Rad2Deg, 360f), CityAudit.LatLon(sp.pos.x, sp.pos.z), sp.edge, sp.edge >= 0 ? map.edges[sp.edge].name : "", sp.s, centre.x, centre.z, R));
                    var c2 = new Vector2(centre.x, centre.z);
                    for (int e = 0; e < map.edges.Length; e++)
                    {
                        var E = map.edges[e]; if (E == null || E.pts == null) continue;
                        float best = 1e9f, bs = 0f;
                        for (int k = 0; k + 1 < E.pts.Length; k++)
                        {
                            var a = E.pts[k]; var b = E.pts[k + 1]; var ab = b - a;
                            float t = Mathf.Clamp01(Vector2.Dot(c2 - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                            float dd = (a + ab * t - c2).magnitude;
                            if (dd < best) { best = dd; bs = E.s[k] + t * ab.magnitude; }
                        }
                        if (best > R) continue;
                        sb.Append(string.Format(StInv, "  e{0} '{1}' n{2}->n{3} len {4:0.0} d {5:0.0} at s {6:0.0}: cls {7} link {8} oneway {9} lanes {10} width {11:0.00} prof {12} y(s) {13:0.00} y(0) {14:0.00} y(len) {15:0.00}\n",
                            e, E.name, E.a, E.b, E.length, best, bs, E.cls, E.link, E.oneway, E.lanes, E.width, E.profile, E.YAt(bs), E.YAt(0f), E.YAt(E.length)));
                    }
                    for (int n = 0; n < map.nodes.Length; n++)
                        if ((map.nodes[n] - c2).magnitude < R) sb.Append(string.Format(StInv, "  n{0} ({1:0.0},{2:0.0}) arms {3} [{4}] edges {5}\n", n, map.nodes[n].x, map.nodes[n].y, nodes.deg[n], nodes.kind[n], string.Join(",", map.nodeEdges[n])));
                    // every ramp near: its solved stations, its drawn profile and the pavement it runs beside
                    foreach (var E in map.edges)
                    {
                        if (E == null || E.pts == null || !(E.link || E.index == sp.edge) || E.stS == null) continue;
                        if ((E.PointAt(0f) - c2).magnitude > R + 40f && (E.PointAt(E.length) - c2).magnitude > R + 40f && (E.PointAt(E.length * 0.5f) - c2).magnitude > R + 40f) continue;
                        sb.Append($"  PROFILE e{E.index} '{E.name}' len {E.length:0.0} width {E.width:0.00} lm {E.lmOff:0.00}/{E.lmPlus:0.00}/{E.lmMinus:0.00} trims {trims.atA[E.index]:0.0}/{trims.atB[E.index]:0.0}; seats:{CityElevation.DescribeSeats(E.index)}\n");
                        var ss = new List<float>(E.stS);
                        for (float s = 0f; s < E.length; s += 4f) ss.Add(s);
                        ss.Sort();
                        float last = -9f;
                        foreach (float s in ss)
                        {
                            if (s - last < 0.5f) continue; last = s;
                            var p = E.PointAt(s);
                            // the nearest other road there
                            int oi = -1; float od = 1e9f, os = 0f;
                            for (int e2 = 0; e2 < map.edges.Length; e2++)
                            {
                                var O = map.edges[e2]; if (O == null || O.pts == null || e2 == E.index) continue;
                                if (Mathf.Abs(O.pts[0].x - p.x) > 400f || Mathf.Abs(O.pts[0].y - p.y) > 400f) continue;
                                for (int k = 0; k + 1 < O.pts.Length; k++)
                                {
                                    var a = O.pts[k]; var b = O.pts[k + 1]; var ab = b - a;
                                    float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                                    float dd = (a + ab * t - p).magnitude;
                                    if (dd < od) { od = dd; oi = e2; os = O.s[k] + t * ab.magnitude; }
                                }
                            }
                            int st = System.Array.IndexOf(E.stS, s);
                            string host = oi >= 0 && od < 40f ? string.Format(StInv, "nearest e{0} d {1:0.0} (pavement gap {2:0.0}) y {3:0.000} (its station profile {5:0.000}) -> this is {4:+0.000;-0.000} m", oi, od, od - trims.HalfWidthAt(map.edges[oi], os) - trims.HalfWidthAt(E, s), map.edges[oi].YAt(os), E.YAt(s) - map.edges[oi].YAt(os), map.edges[oi].StationYAt(os)) : "";
                            sb.Append(string.Format(StInv, "    s {0,6:0.0} {1} stationY {2:0.000} drawnY {3:0.000}  {4}\n", s, st >= 0 ? (E.SeatedAt(st) ? "ST seated" : "ST       ") : "         ", E.StationYAt(s), E.YAt(s), host));
                        }
                    }
                    try { foreach (var zz in CityMeshes.Zones) if ((map.nodes[zz.node] - c2).magnitude < R + 60f) sb.Append(string.Format(StInv, "  ZONE e{0} n{1} host e{2} style {3} k {4} D {5:0.0} wN {6:0.00} theta {7:0.0} {8}{9}\n", zz.branch, zz.node, zz.host, zz.style, zz.k, zz.D, zz.wN, zz.theta, zz.merge ? "merge" : "diverge", zz.bay ? " BAY" : "")); } catch { }

                    // the tiles round the scan centre, built here with the recorder on
                    stRecs.Clear(); stSpot = c2; stSpotR = R + 6f;
                    int tx0 = Mathf.FloorToInt((centre.x - R) / T), tx1 = Mathf.FloorToInt((centre.x + R) / T), tz0 = Mathf.FloorToInt((centre.z - R) / T), tz1 = Mathf.FloorToInt((centre.z + R) / T);
                    var set = new StSet { org = new Vector3(tx0 * T, 0f, tz0 * T) };
                    CityMeshes.ProvHook = StHook;
                    double buildMs = 0; int builtN = 0;
                    for (int tz = tz0; tz <= tz1; tz++)
                        for (int tx = tx0; tx <= tx1; tx++)
                        {
                            var c0 = System.Diagnostics.Stopwatch.StartNew();
                            var tm = CityMeshes.Build(map, trims, buildings, tx, tz);
                            buildMs += c0.Elapsed.TotalMilliseconds; builtN++;
                            StLoad(set, tm);
                        }
                    CityMeshes.ProvHook = null;
                    sb.Append($"  tiles {tx0}..{tx1} x {tz0}..{tz1}: {builtN} built in {buildMs:0} ms; {set.t.Count} lying triangles, {stRecs.Count} recorded near\n");
                    var cl = centre - set.org;
                    var hits = StScan(set, 0.02f, p => (new Vector2(p.x - cl.x, p.z - cl.z)).sqrMagnitude < R * R);
                    // grouped: who is high, who is low
                    var groups = new Dictionary<string, (float m, float min, float max, Vector3 at)>();
                    float tot3 = 0f, tot2 = 0f, totH = 0f, totT = 0f;
                    foreach (var h in hits)
                    {
                        var w = h.p + set.org;
                        if (h.hole) totH += h.gap; else if (h.tilt) totT += h.gap; else { tot2 += h.gap; if (h.dy < -0.03f) tot3 += h.gap; }
                        if (!h.hole && !h.tilt && h.dy >= -0.03f) continue;
                        string hi = StWho(w), lo = h.tilt ? StSlotName(h.lo) : h.hole ? (h.lo == -9 ? "void" : StSlotName(h.lo)) : StWho(new Vector3(w.x, w.y + h.dy, w.z));
                        string key = StClass(h) + "\n      HIGH " + hi + "\n      LOW  " + lo;
                        groups.TryGetValue(key, out var g);
                        float mag = -h.dy;
                        if (g.m <= 0f) { g.min = mag; g.max = mag; g.at = w; }
                        if (mag > g.max) { g.max = mag; g.at = w; }
                        g.min = Mathf.Min(g.min, mag); g.m += h.gap;
                        groups[key] = g;
                    }
                    sb.Append(string.Format(StInv, "  SCAN within {0:0} m: step metres over 3 cm {1:0.0}, over 2 cm {2:0.0}, hole metres {3:0.0}, tilt metres {4:0.0}\n", R, tot3, tot2, totH, totT));
                    foreach (var kv in groups.OrderByDescending(g => g.Value.m))
                        sb.Append(string.Format(StInv, "    {0:0.0} m, drop {1:0.000}..{2:0.000} m, worst at x {3:0.0} z {4:0.0} y {5:0.00} (node n{6}): {7}\n", kv.Value.m, kv.Value.min, kv.Value.max, kv.Value.at.x, kv.Value.at.z, kv.Value.at.y, nodes.Nearest(kv.Value.at.x, kv.Value.at.z, 80f), kv.Key));
                    // every sample, for the plan
                    var hs = new StringBuilder("x\tz\ty\tdy\thole\thigh\tlow\n");
                    foreach (var h in hits) { var w = h.p + set.org; hs.Append(string.Format(StInv, "{0:0.00}\t{1:0.00}\t{2:0.000}\t{3:0.000}\t{4}\t{5}\t{6}\n", w.x, w.z, w.y, h.dy, h.hole ? 1 : 0, StSlotName(h.hi), h.lo == -9 ? "void" : StSlotName(h.lo))); }
                    File.WriteAllText(Path.Combine(dir, $"{sp.id}_hits_{tag}.tsv"), hs.ToString());
                    // the sections across the travel line: every 4 m ahead, 0.1 m across, the top pavement against the eye's road
                    var right3 = new Vector3(sp.fwd.y, 0f, -sp.fwd.x);
                    var sec = new StringBuilder("ahead\tacross\tx\tz\ty\tlayers\tslot\twho\n");
                    for (float d = 0f; d <= 2f * ahead + 0.01f; d += 4f)
                        for (float a = -16f; a <= 16.001f; a += 0.1f)
                        {
                            var w = sp.pos + f3 * d + right3 * a; var q = w - set.org;
                            int layers = 0; float ytop = 0f; int ttop = -1; float yLo = sp.pos.y - 8f;
                            // every sheet over the point, top first
                            float yHi = sp.pos.y + 8f;
                            while (set.Top(q.x, q.z, 0, yLo, yHi, -1, out float yy, out int tt)) { if (layers == 0) { ytop = yy; ttop = tt; } layers++; yHi = yy - 0.002f; if (layers > 6) break; }
                            if (layers == 0) continue;
                            sec.Append(string.Format(StInv, "{0:0}\t{1:0.0}\t{2:0.00}\t{3:0.00}\t{4:0.000}\t{5}\t{6}\t{7}\n", d, a, w.x, w.z, ytop, layers, StSlotName(set.t[ttop].slot), Mathf.Abs(a * 10f - Mathf.Round(a * 10f / 5f) * 5f) < 0.01f ? StWho(new Vector3(w.x, ytop, w.z)) : ""));
                        }
                    File.WriteAllText(Path.Combine(dir, $"{sp.id}_section_{tag}.tsv"), sec.ToString());
                    if (shots)
                    {
                        world.DropAll();
                        var eye = sp.pos + Vector3.up * 1.05f;
                        world.EnsureRing(eye, 1);
                        world.EnsureRing(centre, 1);
                        var look = sp.pos + f3 * 30f + Vector3.up * 0.2f;
                        StShoot(dir, $"{sp.id}_eye_{tag}", eye, Quaternion.LookRotation(look - eye), 72f, 1920, 1080);
                        // the plan from 7 m over the road (the canopies stay behind the camera)
                        Shoot(dir, $"{sp.id}_plan_{tag}", new Vector3(centre.x, sp.pos.y + 7f, centre.z), Quaternion.LookRotation(Vector3.down, f3), 24f, 1440, 1440);
                        // a low raking frame from the side, across the travel line
                        var side = centre - right3 * 14f + Vector3.up * 1.0f - f3 * 6f;
                        Shoot(dir, $"{sp.id}_side_{tag}", side, Quaternion.LookRotation(centre + Vector3.up * 0.1f - side), 0f, 1920, 1080);
                        world.DropAll();
                    }
                }
                sb.Append("STEP PROBE OK\n");
            }
            catch (System.Exception ex) { sb.Append("STEP PROBE FAILED: " + ex + "\n"); Debug.LogException(ex); code = 1; }
            finally { CityMeshes.ProvHook = null; Object.DestroyImmediate(go); }
            File.WriteAllText(Path.Combine(dir, "probe_" + tag + ".txt"), sb.ToString());
            Debug.Log("[Steps]\n" + sb);
            StExit(code);
        }

        // ================================================================ THE SURVEY (a frame of each approach)
        public static void RunStepSurvey()
        {
            int code = 0;
            string dir = StDir(), tag = StTag();
            var sb = new StringBuilder("set\tnode\tkind\tx\tz\tlatlon\tarm_edge\troad\tfile\n");
            var go = new GameObject("~cityStepSurvey");
            try
            {
                var map = CityMap.Get();
                if (map == null) throw new System.Exception("no city data");
                CityTracks.Register(map);
                var trims = CityMeshes.NodeTrims(map);
                var nodes = new StNodes(map, trims);
                PSXRacingBuilder.EnsureCityTextures();
                DayLight();
                var world = go.AddComponent<CityWorld>();
                var picks = new List<(string set, int n)>();
                foreach (var part in (System.Environment.GetEnvironmentVariable("PSX_STEPS_SURVEY") ?? "route:c7:12;signals:12").Split(';'))
                {
                    var q = part.Split(':');
                    if (q[0] == "route" && q.Length > 2)
                    {
                        var route = map.routes?.FirstOrDefault(r => r.id == q[1]);
                        if (route == null) { Debug.LogWarning("[Steps] no route " + q[1]); continue; }
                        var jn = new List<int>();
                        foreach (int ei in route.edges) { var e = map.edges[ei]; foreach (int n in new[] { e.a, e.b }) if (nodes.deg[n] >= 3 && !jn.Contains(n)) jn.Add(n); }
                        int want = int.Parse(q[2]); float stride = Mathf.Max(1f, jn.Count / (float)want);
                        for (int k = 0; k < want && Mathf.FloorToInt(k * stride) < jn.Count; k++) picks.Add((q[1], jn[Mathf.FloorToInt(k * stride)]));
                    }
                    else if (q[0] == "signals" && q.Length > 1)
                    {
                        var sg = new List<int>(); for (int n = 0; n < map.nodes.Length; n++) if (nodes.kind[n] == "signal" && nodes.deg[n] >= 4) sg.Add(n);
                        int want = int.Parse(q[1]); int stride = Mathf.Max(1, sg.Count / Mathf.Max(1, want));
                        for (int i = stride / 2, k = 0; i < sg.Count && k < want; i += stride, k++) picks.Add(("signals", sg[i]));
                    }
                    else if (q[0] == "nodes" && q.Length > 1) foreach (var s in q[1].Split(',')) if (int.TryParse(s, out int n)) picks.Add(("nodes", n));
                }
                foreach (var (setName, n) in picks)
                {
                    var c = map.nodes[n];
                    world.DropAll();
                    world.EnsureRing(new Vector3(c.x, 0f, c.y), 1);
                    int arm = 0;
                    foreach (int ei in map.nodeEdges[n])
                    {
                        var e = map.edges[ei]; if (e.a == e.b) continue;
                        bool atA = e.a == n;
                        // a one-way arm leaving the junction is no approach
                        if (e.oneway && atA) continue;
                        float back = Mathf.Min(26f, e.length * 0.8f);
                        float s = atA ? back : e.length - back;
                        var t = e.TangentAt(s) * (atA ? -1f : 1f);   // toward the node
                        var right = new Vector2(t.y, -t.x);
                        var p = e.PointAt(s) + right * (e.oneway ? 0f : Mathf.Min(e.width * 0.25f, 3f));
                        var eye = new Vector3(p.x, e.YAt(s) + EyeM, p.y);
                        float yn = e.YAt(atA ? 0f : e.length);
                        var look = new Vector3(c.x, yn + 0.3f, c.y);
                        string file = $"sv_{setName}_n{n}_a{arm}_{tag}";
                        Shoot(dir, file, eye, Quaternion.LookRotation(look - eye), 0f, 960, 540);
                        sb.Append(string.Format(StInv, "{0}\t{1}\t{2}\t{3:0.0}\t{4:0.0}\t{5}\t{6}\t{7}\t{8}\n", setName, n, nodes.kind[n], c.x, c.y, CityAudit.LatLon(c.x, c.y), ei, e.name, file));
                        arm++;
                        if (arm >= 4) break;
                    }
                }
                world.DropAll();
            }
            catch (System.Exception ex) { sb.Append("STEP SURVEY FAILED: " + ex + "\n"); Debug.LogException(ex); code = 1; }
            finally { Object.DestroyImmediate(go); }
            File.WriteAllText(Path.Combine(dir, "survey_" + tag + ".tsv"), sb.ToString());
            Debug.Log("[Steps]\n" + sb);
            StExit(code);
        }
    }
}
