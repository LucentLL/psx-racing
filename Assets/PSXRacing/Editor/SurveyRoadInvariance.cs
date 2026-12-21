using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PSXRacing.City;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// TRUTH-1220 round 4: does PSX_CITY_SURVEYWALKS move the ROAD? Each listed tile is built OFF and ON
    /// (CityMeshes.Build, the same trims, no buildings bound) and its roads mesh's upward faces are rasterised on a 20 cm
    /// plan lattice, the top face per cell kept: height, slot (= the texture: profile and surface), UV. OFF against ON:
    ///   outline   cells paved on one side only (m2) and the largest distance of such a cell to the other side's paving;
    ///   surface   on cells paved both sides: the largest height difference;
    ///   paint     on cells paved both sides: cells whose slot differs, or whose UV differs by more than 1/2000 (wrapped):
    ///             the paint is the slot's texture at that UV, so an unchanged slot and UV is unchanged paint;
    ///   cost      the roads mesh's triangles OFF / ON.
    ///   -executeMethod PSXRacing.EditorTools.SurveyRoadInvariance.Run   PSX_RI_TILES="tx,tz;tx,tz;..."  PSX_RI_OUT=file
    /// </summary>
    public static class SurveyRoadInvariance
    {
        const float Cell = 0.2f;
        /// <summary>PSX_RI_FLAT: the least cos^2 of a face's tilt counted as paving (0.25: 60 degrees, the default; 0.97: 10 degrees - the driving surface only, not the skirts that run down to the land).</summary>
        static float RiFlat => float.TryParse(Environment.GetEnvironmentVariable("PSX_RI_FLAT"), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 0.25f;

        sealed class Grid
        {
            public int x0, z0, nx, nz; public float[] y; public short[] slot; public float[] u, v;
            public Grid(float minx, float minz, float maxx, float maxz)
            {
                x0 = Mathf.FloorToInt(minx / Cell) - 2; z0 = Mathf.FloorToInt(minz / Cell) - 2;
                nx = Mathf.CeilToInt(maxx / Cell) + 2 - x0; nz = Mathf.CeilToInt(maxz / Cell) + 2 - z0;
                int n = nx * nz; y = new float[n]; slot = new short[n]; u = new float[n]; v = new float[n];
                for (int i = 0; i < n; i++) { y[i] = float.NegativeInfinity; slot[i] = -1; }
            }
        }

        static void Raster(CityMeshes.TileMeshes tm, Grid g)
        {
            var m = tm.roads; if (m == null) return;
            var vs = m.vertices; var uv = m.uv;
            for (int sub = 0; sub < m.subMeshCount; sub++)
            {
                short slot = (short)(tm.roadSlots != null && sub < tm.roadSlots.Length ? (int)tm.roadSlots[sub] : 1000 + sub);
                var tr = m.GetTriangles(sub);
                for (int i = 0; i + 2 < tr.Length; i += 3)
                {
                    Vector3 A = vs[tr[i]], B = vs[tr[i + 1]], C = vs[tr[i + 2]];
                    var n = Vector3.Cross(B - A, C - A); if (n.y <= 0f || n.y * n.y < RiFlat * n.sqrMagnitude) continue;
                    float det = (B.x - A.x) * (C.z - A.z) - (C.x - A.x) * (B.z - A.z); if (Mathf.Abs(det) < 1e-10f) continue;
                    int i0 = Mathf.FloorToInt(Mathf.Min(A.x, Mathf.Min(B.x, C.x)) / Cell), i1 = Mathf.FloorToInt(Mathf.Max(A.x, Mathf.Max(B.x, C.x)) / Cell);
                    int j0 = Mathf.FloorToInt(Mathf.Min(A.z, Mathf.Min(B.z, C.z)) / Cell), j1 = Mathf.FloorToInt(Mathf.Max(A.z, Mathf.Max(B.z, C.z)) / Cell);
                    for (int j = j0; j <= j1; j++)
                        for (int ii = i0; ii <= i1; ii++)
                        {
                            float px = (ii + 0.5f) * Cell, pz = (j + 0.5f) * Cell;
                            float l1 = ((px - A.x) * (C.z - A.z) - (C.x - A.x) * (pz - A.z)) / det;
                            float l2 = ((B.x - A.x) * (pz - A.z) - (px - A.x) * (B.z - A.z)) / det;
                            if (l1 < -1e-5f || l2 < -1e-5f || l1 + l2 > 1f + 1e-5f) continue;
                            int gi = ii - g.x0, gj = j - g.z0; if (gi < 0 || gj < 0 || gi >= g.nx || gj >= g.nz) continue;
                            int k = gj * g.nx + gi;
                            float y = A.y + (B.y - A.y) * l1 + (C.y - A.y) * l2;
                            if (y <= g.y[k]) continue;
                            g.y[k] = y; g.slot[k] = slot;
                            if (uv != null && uv.Length == vs.Length)
                            {
                                var U = uv[tr[i]] + (uv[tr[i + 1]] - uv[tr[i]]) * l1 + (uv[tr[i + 2]] - uv[tr[i]]) * l2;
                                g.u[k] = U.x; g.v[k] = U.y;
                            }
                        }
                }
            }
        }

        /// <summary>(round 4, item 2) The heights a car's wheels meet along the drive's path through a place, OFF and ON:
        /// PSX_RI_KICK="x,z,s0,s1" (the place; metres along the path), PSX_RI_OUT. Rays straight down every 0.25 m along
        /// the path at the wheel tracks (+-0.8 m) and the lane's middle: the first collider hit (name, layer, height).</summary>
        public static void RunKick()
        {
            int code = 0; var inv = CultureInfo.InvariantCulture; var log = new StringBuilder();
            string outPath = Environment.GetEnvironmentVariable("PSX_RI_OUT") ?? "kick.txt";
            var go = new GameObject("~cityRK"); bool was = CityMeshes.SurveyWalksOn;
            try
            {
                var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures();
                var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll();
                var q = (Environment.GetEnvironmentVariable("PSX_RI_KICK") ?? "4187.9,1745.5,30,60").Split(',');
                var at = new Vector2(float.Parse(q[0], inv), float.Parse(q[1], inv)); float s0 = float.Parse(q[2], inv), s1 = float.Parse(q[3], inv);
                var path = SurveyWalkPlayRunner.PathThrough(map, at);
                var rows = new Dictionary<string, string[]>();
                for (int st = 0; st < 2; st++)
                {
                    CityMeshes.SurveyWalksOn = st == 1; CityMeshes.Curbs3Reset(); world.DropAll();
                    world.EnsureRing(new Vector3(at.x, 0f, at.y), 1); Physics.SyncTransforms();
                    for (float s = s0; s <= s1 + 1e-3f; s += 0.25f)
                    {
                        int i = Mathf.Clamp((int)s, 0, path.Count - 2); float f = s - i;
                        var p = Vector3.Lerp(path[i], path[i + 1], f); var t = path[i + 1] - path[i]; t.y = 0f; t.Normalize(); var r = new Vector3(t.z, 0f, -t.x);
                        var cells = new List<string>();
                        foreach (float off in new[] { -0.8f, 0f, 0.8f })
                        {
                            var o = p + r * off + Vector3.up * 20f;
                            if (Physics.Raycast(o, Vector3.down, out var h, 40f, ~0, QueryTriggerInteraction.Ignore))
                                cells.Add(string.Format(inv, "{0:0.000} {1}/{2}", h.point.y, LayerMask.LayerToName(h.collider.gameObject.layer), h.collider.name));
                            else cells.Add("none");
                        }
                        string key = s.ToString("0.00", inv);
                        if (!rows.TryGetValue(key, out var arr)) rows[key] = arr = new string[2];
                        arr[st] = string.Format(inv, "({0:0.0},{1:0.0}) ", p.x, p.z) + string.Join(" | ", cells);
                    }
                }
                log.AppendLine("s_m\tOFF (left track | middle | right track: height layer/collider)\tON");
                foreach (var kv in rows) log.AppendLine(kv.Key + "\t" + kv.Value[0] + "\t" + (kv.Value[1] == kv.Value[0] ? "same" : kv.Value[1]));
                log.AppendLine("RK OK");
            }
            catch (Exception ex) { log.AppendLine("RK FAILED " + ex); code = 1; }
            finally { CityMeshes.SurveyWalksOn = was; CityMeshes.Curbs3Reset(); UnityEngine.Object.DestroyImmediate(go); }
            File.WriteAllText(outPath, log.ToString());
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        // (round 5) WHO EMITS the moving paving: PSX_RI_PROV="x,z,r": the tile with (x, z) built OFF and ON with
        // CityMeshes.ProvHook set; every bucket write with a vertex within r is recorded by its emitter (four frames).
        static Vector2 provAt; static float provR; static Dictionary<string, int> provNow;
        static void ProvRec(object bucket, List<int> tl, int t0)
        {
            var v = CityMeshes.ProvVerts(bucket); if (v == null || tl == null) return;
            var o = CityMeshes.ProvTileOrigin; bool near = false;
            for (int i = t0; i < tl.Count && !near; i++) { int vi = tl[i]; if (vi < 0 || vi >= v.Count) continue; var p = v[vi] + o; if ((new Vector2(p.x, p.z) - provAt).sqrMagnitude < provR * provR) near = true; }
            if (!near) return;
            var st = new System.Diagnostics.StackTrace(1, true); var sb = new StringBuilder(); int got = 0;
            for (int i = 0; i < st.FrameCount && got < 5; i++)
            {
                var f = st.GetFrame(i); var m = f.GetMethod(); string tn = m?.DeclaringType?.Name ?? "";
                if (tn == "Bucket") continue;
                if (got > 0) sb.Append(" < ");
                sb.Append(m?.Name ?? "?").Append(':').Append(f.GetFileLineNumber()); got++;
            }
            string k = sb.ToString(); provNow[k] = provNow.TryGetValue(k, out int c) ? c + (tl.Count - t0) / 3 : (tl.Count - t0) / 3;
        }

        public static void RunProv()
        {
            int code = 0; var inv = CultureInfo.InvariantCulture; var log = new StringBuilder();
            string outPath = Environment.GetEnvironmentVariable("PSX_RI_OUT") ?? "prov.txt";
            var go = new GameObject("~cityRP"); bool was = CityMeshes.SurveyWalksOn;
            try
            {
                var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures();
                var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll();
                var trims = world.NodeTrims; var noBld = new Dictionary<long, List<CityBuildings.B>>();
                var q = (Environment.GetEnvironmentVariable("PSX_RI_PROV") ?? "8352.8,2172.8,3").Split(',');
                provAt = new Vector2(float.Parse(q[0], inv), float.Parse(q[1], inv)); provR = float.Parse(q[2], inv);
                int tx = Mathf.FloorToInt(provAt.x / CityMeshes.TileSize), tz = Mathf.FloorToInt(provAt.y / CityMeshes.TileSize);
                var res = new Dictionary<string, int>[2];
                for (int s = 0; s < 2; s++)
                {
                    CityMeshes.SurveyWalksOn = s == 1; CityMeshes.Curbs3Reset();
                    provNow = res[s] = new Dictionary<string, int>(); CityMeshes.ProvHook = ProvRec;
                    var tm = CityMeshes.Build(map, trims, noBld, tx, tz);
                    CityMeshes.ProvHook = null;
                }
                log.AppendLine($"PROV tile {tx}_{tz} within {provR} m of ({provAt.x},{provAt.y}): emitter -> triangles OFF / ON");
                var keys = new SortedSet<string>(res[0].Keys); keys.UnionWith(res[1].Keys);
                foreach (var k in keys)
                {
                    res[0].TryGetValue(k, out int a); res[1].TryGetValue(k, out int b);
                    log.AppendLine((a == b ? "  same " : "  DIFF ") + a + " / " + b + "  " + k);
                }
            }
            catch (Exception ex) { log.AppendLine("PROV FAILED " + ex); code = 1; }
            finally { CityMeshes.ProvHook = null; CityMeshes.SurveyWalksOn = was; CityMeshes.Curbs3Reset(); UnityEngine.Object.DestroyImmediate(go); }
            File.WriteAllText(outPath, log.ToString());
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        // (round 6) WHAT A WHEEL DRIVES ON. Per tile OFF and ON: every write into a driving-surface bucket is recorded by
        // ProvHook with its triangles (world, at write time) and its writer: "walk" when the stack holds the walk, verge or
        // closing-face builders (EmitWalkSpanCore, LayWalk, EmitStrip, SkirtDown, EmitCornerWalk), else "road" (ribbons,
        // fans, aprons). The OFF carriageway = the "road" writes' top faces on the 20 cm lattice. Every cell whose top face
        // in the FINAL roads mesh (render = collider) differs OFF / ON (paved one side only, height over 1 mm, slot, UV) is
        // classed INSIDE the carriageway / EDGE (within 0.2 m) / OUTSIDE, and by the writer of its top face on each side.
        // (round 7) THE STRICT CARRIAGEWAY. Every write into a driving-surface bucket is tagged by its writer from the
        // stack: walk (EmitWalkSpanCore, LayWalk, EmitCornerWalk, Cs2*), skirt (Skirt*), strip (EmitStrip, LayStrip: verges,
        // seams), lot (Lot*, Aisle*, Apron*, *Entrance*, Drive*, Parcel*), fan (BuildJunctions, *Fan*, *Mitre*), ribbon (a
        // profile slot written by none of these), other. The carriageway = the ribbon and fan top faces.
        static readonly string[] CwNames = { "none", "ribbon", "fan", "walk", "skirt", "strip", "lot", "other" };
        static System.Reflection.FieldInfo bucketsField;
        static List<(Vector3 a, Vector3 b, Vector3 c, byte cls)> cwTris;
        static byte CwClass(int slot)
        {
            var st = new System.Diagnostics.StackTrace(2, false); bool fan = false;
            for (int i = 0; i < st.FrameCount; i++)
            {
                var m = st.GetFrame(i).GetMethod(); string n = (m?.Name ?? "") + "|" + (m?.DeclaringType?.Name ?? "");
                if (n.Contains("EmitWalkSpanCore") || n.Contains("LayWalk") || n.Contains("EmitCornerWalk") || n.Contains("Cs2")) return 3;
                if (n.Contains("Skirt")) return 4;
                if (n.Contains("EmitStrip") || n.Contains("LayStrip") || n.Contains("EmitSeam")) return 5;
                if (n.Contains("Lot") || n.Contains("Aisle") || n.Contains("Apron") || n.Contains("Entrance") || n.Contains("Drive") || n.Contains("Parcel")) return 6;
                if (n.Contains("BuildJunctions") || n.Contains("Fan") || n.Contains("Mitre")) fan = true;
            }
            if (fan) return 2;
            return CityMeshes.RoadSlot(slot, out int prof, out _) && prof != CityMeshes.JunctionProfile ? (byte)1 : (byte)7;
        }
        static void CwRec(object bucket, List<int> tl, int t0)
        {
            if (bucketsField == null) bucketsField = typeof(CityMeshes).GetField("buckets", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            var arr = bucketsField?.GetValue(null) as Array; if (arr == null) return;
            int slot = Array.IndexOf(arr, bucket); if (slot < 0 || !CityMeshes.RoadSlot(slot, out _, out _)) return;
            var v = CityMeshes.ProvVerts(bucket); if (v == null || tl == null) return;
            byte cls = CwClass(slot);
            var o = CityMeshes.ProvTileOrigin;
            for (int i = t0; i + 2 < tl.Count; i += 3)
                if (tl[i] < v.Count && tl[i + 1] < v.Count && tl[i + 2] < v.Count) cwTris.Add((v[tl[i]] + o, v[tl[i + 1]] + o, v[tl[i + 2]] + o, cls));
        }

        /// <summary>Rasterises the hook's triangles: per cell the top face's height and writer, and the carriageway's own top
        /// (ribbon and fan faces only).</summary>
        static void CwRaster(List<(Vector3 a, Vector3 b, Vector3 c, byte cls)> tris, Vector3 org, Grid g, float[] Y, byte[] W, float[] YC)
        {
            for (int k = 0; k < Y.Length; k++) { Y[k] = float.NegativeInfinity; YC[k] = float.NegativeInfinity; }
            foreach (var (A0, B0, C0, cls) in tris)
            {
                Vector3 A = A0 - org, B = B0 - org, C = C0 - org;
                var n = Vector3.Cross(B - A, C - A); if (n.y <= 0f || n.y * n.y < 0.25f * n.sqrMagnitude) continue;
                float det = (B.x - A.x) * (C.z - A.z) - (C.x - A.x) * (B.z - A.z); if (Mathf.Abs(det) < 1e-10f) continue;
                int i0 = Mathf.FloorToInt(Mathf.Min(A.x, Mathf.Min(B.x, C.x)) / Cell), i1 = Mathf.FloorToInt(Mathf.Max(A.x, Mathf.Max(B.x, C.x)) / Cell);
                int j0 = Mathf.FloorToInt(Mathf.Min(A.z, Mathf.Min(B.z, C.z)) / Cell), j1 = Mathf.FloorToInt(Mathf.Max(A.z, Mathf.Max(B.z, C.z)) / Cell);
                for (int j = j0; j <= j1; j++)
                    for (int ii = i0; ii <= i1; ii++)
                    {
                        float px = (ii + 0.5f) * Cell, pz = (j + 0.5f) * Cell;
                        float l1 = ((px - A.x) * (C.z - A.z) - (C.x - A.x) * (pz - A.z)) / det, l2 = ((B.x - A.x) * (pz - A.z) - (px - A.x) * (B.z - A.z)) / det;
                        if (l1 < -1e-5f || l2 < -1e-5f || l1 + l2 > 1f + 1e-5f) continue;
                        int gi = ii - g.x0, gj = j - g.z0; if (gi < 0 || gj < 0 || gi >= g.nx || gj >= g.nz) continue;
                        int k = gj * g.nx + gi; float y = A.y + (B.y - A.y) * l1 + (C.y - A.y) * l2;
                        if (y > Y[k]) { Y[k] = y; W[k] = cls; }
                        if ((cls == 1 || cls == 2) && y > YC[k]) YC[k] = y;
                    }
            }
        }

        public static void RunCarriageway()
        {
            int code = 0; var inv = CultureInfo.InvariantCulture; var log = new StringBuilder();
            string outPath = Environment.GetEnvironmentVariable("PSX_RI_OUT") ?? "cw.txt";
            var go = new GameObject("~cityCW"); bool was = CityMeshes.SurveyWalksOn;
            try
            {
                var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures();
                var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll();
                var trims = world.NodeTrims; var noBld = new Dictionary<long, List<CityBuildings.B>>();
                long inside = 0, edge = 0, outside = 0, tiles = 0, surfMoved = 0, onTop = 0; float dyIn = 0f, dySurf = 0f, dyTop = 0f;
                var topCells = new long[8]; long carrCells = 0;
                var byWriter = new Dictionary<string, long>(); var worst = new List<(float d, string s)>();
                foreach (var part in (Environment.GetEnvironmentVariable("PSX_RI_TILES") ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var q = part.Split(','); int tx = int.Parse(q[0], inv), tz = int.Parse(q[1], inv);
                    var tms = new CityMeshes.TileMeshes[2]; var tris = new List<(Vector3, Vector3, Vector3, byte)>[2];
                    for (int s = 0; s < 2; s++)
                    {
                        CityMeshes.SurveyWalksOn = s == 1; CityMeshes.Curbs3Reset();
                        cwTris = tris[s] = new List<(Vector3, Vector3, Vector3, byte)>(); CityMeshes.ProvHook = CwRec;
                        tms[s] = CityMeshes.Build(map, trims, noBld, tx, tz); CityMeshes.ProvHook = null;
                    }
                    if (tms[0]?.roads == null || tms[1]?.roads == null) continue;
                    tiles++;
                    var org = tms[0].origin;
                    var b = tms[0].roads.bounds; b.Encapsulate(tms[1].roads.bounds);
                    var G = new[] { new Grid(b.min.x, b.min.z, b.max.x, b.max.z), new Grid(b.min.x, b.min.z, b.max.x, b.max.z) };
                    Raster(tms[0], G[0]); Raster(tms[1], G[1]);
                    int N = G[0].y.Length;
                    var Y = new[] { new float[N], new float[N] }; var W = new[] { new byte[N], new byte[N] }; var YC = new[] { new float[N], new float[N] };
                    CwRaster(tris[0], org, G[0], Y[0], W[0], YC[0]); CwRaster(tris[1], org, G[0], Y[1], W[1], YC[1]);
                    int nx = G[0].nx, nz = G[0].nz;
                    for (int k = 0; k < N; k++) { if (!float.IsNegativeInfinity(Y[0][k])) topCells[W[0][k]]++; if (!float.IsNegativeInfinity(YC[0][k])) carrCells++; }
                    for (int k = 0; k < N; k++)
                    {
                        bool a = G[0].slot[k] >= 0, c = G[1].slot[k] >= 0;
                        bool diff = a != c || (a && c && (Mathf.Abs(G[0].y[k] - G[1].y[k]) > 0.001f || G[0].slot[k] != G[1].slot[k] || Wrap(G[0].u[k] - G[1].u[k]) > 5e-4f || Wrap(G[0].v[k] - G[1].v[k]) > 5e-4f));
                        if (!diff) continue;
                        bool carr = !float.IsNegativeInfinity(YC[0][k]);
                        int i = k % nx, j = k / nx; string cls;
                        if (carr) cls = "INSIDE";
                        else
                        {
                            bool near = false;
                            for (int dj = -1; dj <= 1 && !near; dj++) for (int di = -1; di <= 1; di++) { int ii = i + di, jj = j + dj; if (ii >= 0 && jj >= 0 && ii < nx && jj < nz && !float.IsNegativeInfinity(YC[0][jj * nx + ii])) { near = true; break; } }
                            cls = near ? "EDGE" : "OUTSIDE";
                        }
                        string kind = "";
                        if (cls == "INSIDE")
                        {
                            inside++;
                            float d = a && c ? Mathf.Abs(G[0].y[k] - G[1].y[k]) : 0f; dyIn = Mathf.Max(dyIn, d);
                            // the carriageway's own face OFF against ON
                            bool cOn = !float.IsNegativeInfinity(YC[1][k]);
                            float dc = cOn ? Mathf.Abs(YC[0][k] - YC[1][k]) : float.PositiveInfinity;
                            if (!cOn || dc > 0.001f) { surfMoved++; kind = " SURFACE MOVED"; if (cOn) dySurf = Mathf.Max(dySurf, dc); }
                            else { onTop++; kind = " PIECE ON TOP"; dyTop = Mathf.Max(dyTop, Mathf.Max(Y[0][k], Y[1][k]) - YC[0][k]); }
                            var pos = new Vector2(org.x + (i + G[0].x0 + 0.5f) * Cell, org.z + (j + G[0].z0 + 0.5f) * Cell);
                            float sev = !cOn ? 9f : Mathf.Max(dc, d);
                            worst.Add((sev, string.Format(inv, "    tile {0}_{1} ({2:0.0},{3:0.0}){4}: top OFF {5} y {6:0.000} | ON {7} y {8:0.000}; carriageway face OFF y {9:0.000} | ON {10}",
                                tx, tz, pos.x, pos.y, kind, CwNames[W[0][k]], a ? G[0].y[k] : float.NaN, CwNames[W[1][k]], c ? G[1].y[k] : float.NaN, YC[0][k], cOn ? YC[1][k].ToString("0.000", inv) : "none")));
                            if (worst.Count > 400) { worst.Sort((x, y) => y.d.CompareTo(x.d)); worst.RemoveRange(40, worst.Count - 40); }
                        }
                        else if (cls == "EDGE") edge++; else outside++;
                        string wk = cls + kind + ": writer OFF " + CwNames[W[0][k]] + " -> ON " + CwNames[W[1][k]];
                        byWriter[wk] = byWriter.TryGetValue(wk, out long cnt) ? cnt + 1 : 1;
                    }
                    foreach (var tm in tms) foreach (var f in typeof(CityMeshes.TileMeshes).GetFields()) if (f.FieldType == typeof(Mesh) && f.GetValue(tm) is Mesh mm && mm != null) UnityEngine.Object.DestroyImmediate(mm);
                }
                float a2 = Cell * Cell;
                log.AppendLine(string.Format(inv, "STRICT CARRIAGEWAY (ribbon + fan faces) {0} tiles: differing cells INSIDE {1} ({2:0.00} m2; largest height change of the top {3:0.000} m) - of them the driving surface itself moved {4} ({5:0.00} m2, largest {6:0.000} m), a piece on top of an unchanged face {7} ({8:0.00} m2, up to {9:0.000} m over it); EDGE {10} ({11:0.00} m2); OUTSIDE {12} ({13:0.00} m2)",
                    tiles, inside, inside * a2, dyIn, surfMoved, surfMoved * a2, dySurf, onTop, onTop * a2, dyTop, edge, edge * a2, outside, outside * a2));
                log.AppendLine(string.Format(inv, "  OFF top faces by writer (m2): {0}; strict carriageway {1:0} m2", string.Join(", ", System.Linq.Enumerable.Select(System.Linq.Enumerable.Range(0, 8), z => CwNames[z] + " " + (topCells[z] * a2).ToString("0", inv))), carrCells * a2));
                var keys = new List<string>(byWriter.Keys); keys.Sort(StringComparer.Ordinal);
                foreach (var k2 in keys) log.AppendLine(string.Format(inv, "  {0}: {1} cells ({2:0.00} m2)", k2, byWriter[k2], byWriter[k2] * a2));
                worst.Sort((x, y) => y.d.CompareTo(x.d));
                log.AppendLine("  worst inside cells:"); foreach (var w in worst.GetRange(0, Math.Min(20, worst.Count))) log.AppendLine(w.s);
                log.AppendLine("CW OK");
            }
            catch (Exception ex) { log.AppendLine("CW FAILED " + ex); code = 1; }
            finally { CityMeshes.ProvHook = null; CityMeshes.SurveyWalksOn = was; CityMeshes.Curbs3Reset(); UnityEngine.Object.DestroyImmediate(go); }
            File.WriteAllText(outPath, log.ToString());
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
        static float Wrap(float a) { a -= Mathf.Floor(a); return a > 0.5f ? 1f - a : a; }

        // (INTEG-3) WALK AREA AT A PLACE: PSX_WA_AT="x,z,r" (default n1403, 40 m). The place's tile built with the switches
        // as the environment sets them; every bucket write is recorded with its writer's stack. Reports the walk writers'
        // upward area within r (triangle centroids), the curb writers' area, and the emitters of the walk area by stack.
        static List<(Vector3 a, Vector3 b, Vector3 c, string who)> waTris;
        static void WaRec(object bucket, List<int> tl, int t0)
        {
            var v = CityMeshes.ProvVerts(bucket); if (v == null || tl == null) return;
            var o = CityMeshes.ProvTileOrigin;
            string who = null;
            for (int i = t0; i + 2 < tl.Count; i += 3)
            {
                if (tl[i] >= v.Count || tl[i + 1] >= v.Count || tl[i + 2] >= v.Count) continue;
                var A = v[tl[i]] + o; var B = v[tl[i + 1]] + o; var C = v[tl[i + 2]] + o; var cen = (A + B + C) / 3f;
                if ((new Vector2(cen.x, cen.z) - provAt).sqrMagnitude > provR * provR) continue;
                if (who == null)
                {
                    var st = new System.Diagnostics.StackTrace(1, true); var sb = new StringBuilder(); int got = 0;
                    for (int k = 0; k < st.FrameCount && got < 9; k++)
                    {
                        var f = st.GetFrame(k); var m = f.GetMethod(); string tn = m?.DeclaringType?.Name ?? "";
                        if (tn == "Bucket" || tn == "SurveyRoadInvariance") continue;
                        if (got > 0) sb.Append(" < ");
                        sb.Append(tn).Append('.').Append(m?.Name ?? "?").Append(':').Append(System.IO.Path.GetFileName(f.GetFileName() ?? "")).Append(':').Append(f.GetFileLineNumber()); got++;
                    }
                    who = sb.ToString();
                }
                waTris.Add((A, B, C, who));
            }
        }

        public static void RunWalkArea()
        {
            int code = 0; var inv = CultureInfo.InvariantCulture; var log = new StringBuilder();
            string outPath = Environment.GetEnvironmentVariable("PSX_RI_OUT") ?? "walkarea.txt";
            var go = new GameObject("~cityWA");
            try
            {
                var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures();
                var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll();
                var trims = world.NodeTrims; var noBld = new Dictionary<long, List<CityBuildings.B>>();
                var q = (Environment.GetEnvironmentVariable("PSX_WA_AT") ?? "562.5,14486.8,40").Split(',');
                provAt = new Vector2(float.Parse(q[0], inv), float.Parse(q[1], inv)); provR = float.Parse(q[2], inv);
                CityMeshes.Curbs3Reset(); CitySignals.DotReset();
                waTris = new List<(Vector3, Vector3, Vector3, string)>(); CityMeshes.ProvHook = WaRec;
                int tx0 = Mathf.FloorToInt((provAt.x - provR) / CityMeshes.TileSize), tx1 = Mathf.FloorToInt((provAt.x + provR) / CityMeshes.TileSize);
                int tz0 = Mathf.FloorToInt((provAt.y - provR) / CityMeshes.TileSize), tz1 = Mathf.FloorToInt((provAt.y + provR) / CityMeshes.TileSize);
                for (int tx = tx0; tx <= tx1; tx++) for (int tz = tz0; tz <= tz1; tz++) CityMeshes.Build(map, trims, noBld, tx, tz);
                CityMeshes.ProvHook = null;
                double walkUp = 0, curb = 0; var byWho = new Dictionary<string, double>(); var allUp = new Dictionary<string, double>(); var bbox = new Dictionary<string, Vector4>(); var cellA = new Dictionary<string, double>();
                foreach (var (A, B, C, who) in waTris)
                {
                    var n = Vector3.Cross(B - A, C - A); double ar = 0.5 * n.magnitude; if (ar <= 0) continue;
                    bool up = n.y > 0f && n.y * n.y >= 0.25f * n.sqrMagnitude;
                    bool isWalk = who.Contains("EmitWalkSpanCore") || who.Contains("LayWalk") || who.Contains("EmitCornerWalk") || who.Contains("Ground2.cs:602") || who.Contains("Ground2.cs:597") || who.Contains("Houses.cs:90");   // walks, paved ground (frontage / aprons), drive concrete
                    bool isCurb = (who.Contains("Curb") || who.Contains("Kerb") || who.Contains("Cs2")) && !who.Contains("Lid");
                    if (isWalk && up) { walkUp += 0.5 * Mathf.Abs(n.y); byWho[who] = (byWho.TryGetValue(who, out double c0) ? c0 : 0) + 0.5 * Mathf.Abs(n.y); }
                    if (isCurb) curb += ar;
                    if (up) allUp[who] = (allUp.TryGetValue(who, out double c1) ? c1 : 0) + 0.5 * Mathf.Abs(n.y);
                    if (up) { var cc = (A + B + C) / 3f; var r0 = new Vector4(cc.x - provAt.x, cc.z - provAt.y, cc.x - provAt.x, cc.z - provAt.y); if (bbox.TryGetValue(who, out var bb)) r0 = new Vector4(Mathf.Min(bb.x, r0.x), Mathf.Min(bb.y, r0.y), Mathf.Max(bb.z, r0.z), Mathf.Max(bb.w, r0.w)); bbox[who] = r0;
                              int gx = Mathf.FloorToInt((cc.x - provAt.x) / 5f), gz = Mathf.FloorToInt((cc.z - provAt.y) / 5f); var cellK = who + "|" + gx + "," + gz; cellA[cellK] = (cellA.TryGetValue(cellK, out double ca) ? ca : 0) + 0.5 * Mathf.Abs(n.y); }
                }
                log.AppendLine(string.Format(inv, "WALK AREA within {0:0} m of ({1:0.0},{2:0.0}): walk writers' upward plan area {3:0.00} m2; curb writers' area {4:0.00} m2 (SURVEYWALKS {5}, FANTHRU {6}, DOTMARKS {7}, plan edges {8})",
                    provR, provAt.x, provAt.y, walkUp, curb, CityMeshes.SurveyWalksOn ? "on" : "off", CityMeshes.FanThruOn ? "on" : "off", CityMeshes.DotMarksOn ? "on" : "off", CityMeshes.SurveyWalkEdges));
                var ks = new List<string>(byWho.Keys); ks.Sort((x, y) => byWho[y].CompareTo(byWho[x]));
                foreach (var k in ks) log.AppendLine(string.Format(inv, "  {0:0.00} m2  {1}", byWho[k], k));
                log.AppendLine("  ALL upward area by writer (top 25):");
                var ka = new List<string>(allUp.Keys); ka.Sort((x, y) => allUp[y].CompareTo(allUp[x]));
                foreach (var k in ka.GetRange(0, Math.Min(25, ka.Count))) { var bb = bbox[k]; log.AppendLine(string.Format(inv, "  {0:0.00} m2 (x {2:0}..{3:0}, z {4:0}..{5:0} from the node)  {1}", allUp[k], k, bb.x, bb.z, bb.y, bb.w));
                    if (k.Contains("DrivewayCell") || k.Contains("EmitDrivePieces") || k.Contains(":7454")) { var sb2 = new StringBuilder("      5 m cells (x,z: m2):"); foreach (var kv in cellA) if (kv.Key.StartsWith(k + "|")) sb2.AppendFormat(inv, " {0}:{1:0}", kv.Key.Substring(k.Length + 1), kv.Value); log.AppendLine(sb2.ToString()); } }
                // what the plan and the builder say for the arms of the nearest node
                int best = -1; float bd = 1e9f;
                for (int i = 0; i < map.nodes.Length; i++) { float d = (map.nodes[i] - provAt).sqrMagnitude; if (d < bd) { bd = d; best = i; } }
                foreach (int ei in map.nodeEdges[best])
                {
                    var e = map.edges[ei];
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var sb = new StringBuilder();
                        for (float d = 0f; d <= 40f; d += 10f) { float s = e.a == best ? d : e.length - d; if (s < 0f || s > e.length) continue; sb.AppendFormat(inv, " d{0:0}: plan {1:0.00} / survey {2:0.00}", d, CityMeshes.PlannedWalkW(map, e, side, s), CityMeshes.SurveyAtForTools(map, e, side, s)); }
                        log.AppendLine(string.Format(inv, "  n{0} arm e{1} ({2}, cls {3}, len {4:0.0}) side {5}: today {6:0.00}, rural {7};{8}", best, ei, e.name, e.cls, e.length, side, CityMeshes.TodayWalkW(map, e, side), CityMeshes.SurveyRuralForTools(map, e), sb));
                    }
                }
                log.AppendLine("WA OK");
            }
            catch (Exception ex) { log.AppendLine("WA FAILED " + ex); code = 1; }
            finally { CityMeshes.ProvHook = null; UnityEngine.Object.DestroyImmediate(go); }
            File.WriteAllText(outPath, log.ToString());
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        public static void Run()
        {
            int code = 0; var inv = CultureInfo.InvariantCulture; var log = new StringBuilder();
            string outPath = Environment.GetEnvironmentVariable("PSX_RI_OUT") ?? "ri.txt";
            var go = new GameObject("~cityRI"); bool was = CityMeshes.SurveyWalksOn;
            try
            {
                var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures();
                var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll();
                var trims = world.NodeTrims; var noBld = new Dictionary<long, List<CityBuildings.B>>();
                log.AppendLine("tile\ttris_off\ttris_on\tpaved_off_m2\tpaved_on_m2\toff_only_m2\ton_only_m2\tmax_dist_m\tmax_dy_m\tslot_diff_cells\tuv_diff_cells\tpaint_slot_uv_diff_cells");
                foreach (var maskS in (Environment.GetEnvironmentVariable("PSX_RI_DBG") ?? "0").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) { CityMeshes.SurveyDbg = int.Parse(maskS, inv); log.AppendLine("MASK " + maskS);
                double sumOnlyO = 0, sumOnlyN = 0, sumSlot = 0, sumUv = 0; float worstD = 0f, worstDy = 0f; long trO = 0, trN = 0; int tiles = 0;
                var worstAt = new List<string>(); var onlySlots = new Dictionary<string, int>();
                foreach (var part in (Environment.GetEnvironmentVariable("PSX_RI_TILES") ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var q = part.Split(','); int tx = int.Parse(q[0], inv), tz = int.Parse(q[1], inv);
                    var tms = new CityMeshes.TileMeshes[2];
                    bool same = Environment.GetEnvironmentVariable("PSX_RI_SAME") == "1";   // both builds OFF: the build's own noise
                    for (int s = 0; s < 2; s++) { CityMeshes.SurveyWalksOn = s == 1 && !same; CityMeshes.Curbs3Reset(); tms[s] = CityMeshes.Build(map, trims, noBld, tx, tz); }
                    if (tms[0]?.roads == null || tms[1]?.roads == null) { log.AppendLine($"{tx}_{tz}\tno roads"); continue; }
                    var b = tms[0].roads.bounds; b.Encapsulate(tms[1].roads.bounds);
                    var G = new[] { new Grid(b.min.x, b.min.z, b.max.x, b.max.z), new Grid(b.min.x, b.min.z, b.max.x, b.max.z) };
                    Raster(tms[0], G[0]); Raster(tms[1], G[1]);
                    long pO = 0, pN = 0, oO = 0, oN = 0, sd = 0, ud = 0, paintd = 0; float dy = 0f, dmax = 0f;
                    var g0 = G[0]; int nx = g0.nx, nz = g0.nz;
                    for (int k = 0; k < g0.y.Length; k++)
                    {
                        bool a = G[0].slot[k] >= 0, c = G[1].slot[k] >= 0;
                        if (a) pO++; if (c) pN++;
                        if (a && c)
                        {
                            float ddy = Mathf.Abs(G[0].y[k] - G[1].y[k]); dy = Mathf.Max(dy, ddy);
                            if (ddy > 0.02f) { string sn = ((CityMeshes.Slot)G[0].slot[k]).ToString() + ">" + ((CityMeshes.Slot)G[1].slot[k]).ToString() + " height"; onlySlots[sn] = onlySlots.TryGetValue(sn, out int cnt) ? cnt + 1 : 1; }
                            bool slotDiff = G[0].slot[k] != G[1].slot[k];
                            bool uvDiff = Wrap(G[0].u[k] - G[1].u[k]) > 5e-4f || Wrap(G[0].v[k] - G[1].v[k]) > 5e-4f;
                            if (slotDiff) sd++; if (uvDiff) ud++;
                            if ((slotDiff || uvDiff) && CityMeshes.RoadSlot(G[0].slot[k], out int prof, out _) && prof != CityMeshes.JunctionProfile) paintd++;
                        }
                        else if (a || c)
                        {
                            if (a) oO++; else oN++;
                            { string sn = ((CityMeshes.Slot)(a ? G[0].slot[k] : G[1].slot[k])).ToString() + (a ? " OFF-only" : " ON-only"); onlySlots[sn] = onlySlots.TryGetValue(sn, out int cnt) ? cnt + 1 : 1; }
                            // distance to the other side's paving (searched to 3 m)
                            var other = a ? G[1] : G[0]; int i = k % nx, j = k / nx; float d = 3.01f;
                            for (int r = 1; r <= 15 && d > 3f; r++)
                                for (int t = -r; t <= r && d > 3f; t++)
                                    foreach (var (di, dj) in new[] { (t, -r), (t, r), (-r, t), (r, t) })
                                    {
                                        int ii = i + di, jj = j + dj; if (ii < 0 || jj < 0 || ii >= nx || jj >= nz) continue;
                                        if (other.slot[jj * nx + ii] >= 0) { d = Mathf.Sqrt(di * di + dj * dj) * Cell; break; }
                                    }
                            if (d > dmax) { dmax = d; }
                            if (d > 0.45f && worstAt.Count < 30) worstAt.Add(string.Format(inv, "  tile {0}_{1}: {2} only at ({3:0.0},{4:0.0}), {5:0.00} m from the other side's paving", tx, tz, a ? "OFF" : "ON", tms[0].origin.x + (i + g0.x0 + 0.5f) * Cell, tms[0].origin.z + (j + g0.z0 + 0.5f) * Cell, d));
                        }
                    }
                    int t0 = tms[0].roads.triangles.Length / 3, t1 = tms[1].roads.triangles.Length / 3;
                    float a2 = Cell * Cell;
                    log.AppendLine(string.Format(inv, "{0}_{1}\t{2}\t{3}\t{4:0.0}\t{5:0.0}\t{6:0.00}\t{7:0.00}\t{8:0.00}\t{9:0.000}\t{10}\t{11}\t{12}", tx, tz, t0, t1, pO * a2, pN * a2, oO * a2, oN * a2, dmax, dy, sd, ud, paintd));
                    sumOnlyO += oO * a2; sumOnlyN += oN * a2; sumSlot += sd; sumUv += ud; worstD = Mathf.Max(worstD, dmax); worstDy = Mathf.Max(worstDy, dy); trO += t0; trN += t1; tiles++;
                    foreach (var tm in tms) foreach (var f in typeof(CityMeshes.TileMeshes).GetFields()) if (f.FieldType == typeof(Mesh) && f.GetValue(tm) is Mesh mm && mm != null) UnityEngine.Object.DestroyImmediate(mm);
                }
                log.AppendLine(string.Format(inv, "TOTAL {0} tiles: roads triangles OFF {1} ON {2} ({3:+0;-0} a tile); paved on one side only OFF {4:0.00} m2, ON {5:0.00} m2; largest distance of such a cell to the other side's paving {6:0.00} m; largest height difference on shared paving {7:0.000} m; cells with another slot {8}, with another UV {9}",
                    tiles, trO, trN, tiles > 0 ? (double)(trN - trO) / tiles : 0, sumOnlyO, sumOnlyN, worstD, worstDy, sumSlot, sumUv));
                foreach (var kv in onlySlots) log.AppendLine(string.Format(inv, "  cells {0}: {1} ({2:0.00} m2)", kv.Key, kv.Value, kv.Value * Cell * Cell));
                foreach (var w in worstAt) log.AppendLine(w); }
                CityMeshes.SurveyDbg = 0;
                log.AppendLine("RI OK");
            }
            catch (Exception ex) { log.AppendLine("RI FAILED " + ex); code = 1; }
            finally { CityMeshes.SurveyWalksOn = was; CityMeshes.Curbs3Reset(); UnityEngine.Object.DestroyImmediate(go); }
            File.WriteAllText(outPath, log.ToString());
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
