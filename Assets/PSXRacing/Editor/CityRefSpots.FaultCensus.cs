using System;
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
    /// ROADS-1220, stage 1: THE FAULT CENSUS (the yardstick of the junction overhaul). The owner on PC133: "Where roads
    /// meet, merge, or branch off, something needs to be fundamentally overhauled" and "I still see MANY areas that have
    /// overlapping lines, dashes, or slight gaps in roads or road material types".
    ///
    /// PLACES (from the map alone, so the list never moves with the builder): every node where two or more roads meet
    /// (kinds: crossing, T, branch, merge, split, ramp nose, lane drop, joint) and every point where a road crosses a tile
    /// border (kind: tile border) that no node place covers.
    ///
    /// WHAT IS READ: the meshes CityMeshes.Build makes (tm.roads' driving-surface submeshes with their UVs and the
    /// material's own texture; tm.ground's walk / paver / bed / paving submeshes and tm.kerbs as "raised"), never a
    /// picture. Round each place a disc (r by the widest arm) is sampled on a 5 cm lattice (cell centres: the top driving
    /// sheet, a second sheet within 5 cm of it, the paint the sheet's texture has at that UV, the raised top), and every
    /// edge one pavement triangle uses (vertices welded at 0.5 mm, all tiles of the disc together) is walked every 0.25 m.
    ///
    /// CLASSES (the brief's letters):
    ///   a  GAP        an open pavement edge with no pavement 6-11 cm past it but pavement again within 31 cm, nothing
    ///                 raised between (metres, both sides halved)
    ///   b  OVERLAP    two driving sheets within 5 cm of each other at a cell (m2); STEP: pavement past an open edge
    ///                 stands 1-30 cm higher or lower (metres, halved)
    ///   c  PAINT/PAINT  c1 a painted sheet over or under another sheet with other paint there (metres of line);
    ///                 c2 a white mark touching a yellow one; c3 two line pieces closer than 12 cm side by side over
    ///                 0.5 m that are not both yellow
    ///   d  LINE END   a line piece (under 0.26 m wide) that ends inside the disc, OUTSIDE the junction area (the map's own
    ///                 ribbon trims + 2 m; 3 m round a joint's node), with nothing there: no pavement edge within 1 m, no
    ///                 other paint within 0.45 m, not a dash of a broken line with its next dash in line. (The first
    ///                 version of 12-20 16:30 took a change of sheet ahead or beside as a mouth: that reads the builder,
    ///                 not the road, and is gone; rows of that version are not comparable in d.)
    ///   e  DASHES     e1 the cycle from one dash to the next is not 12.19 / 3.66 / 2.44 / 1.83 m (8 %); e2 a dash cut
    ///                 short in open pavement; e3 two line pieces side by side (within 3 degrees, 8-60 cm apart, 0.5 m
    ///                 together) that are not both yellow
    ///   f  SURFACE    f1 asphalt age / concrete changes between two neighbouring cells off a line square to an arm, or
    ///                 across the through road inside a junction (metres); f2 the texture's along-road axis turns more
    ///                 than 12 degrees or changes scale by a quarter between neighbouring unpainted cells (metres)
    ///   g  RAISED     a walk, kerb top, bed or island slab 4-60 cm over a driving sheet, 15 cm or more inside it (m2)
    ///   h  SEAM       an open pavement edge with pavement level with it (1 cm) past it and no sheet lapping under it:
    ///                 two sheets that meet without shared vertices, tile borders included (metres, halved)
    ///   i  GHOST LINE a cell of plain pavement whose texel blend (bilinear, the full-size texture) is 12 % paint or more
    ///                 and that lies more than 10 cm from any painted cell: pavement drawn from the texels beside a
    ///                 paint column (cells x 5 cm: a sampled length, about a quarter of the line's own)
    ///
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunFaultCensus
    ///     PSX_FC_DIR (out), PSX_FC_TAG (OLD / NEW), PSX_FC_PART=k/n (stripes of four tile rows, stripe % n == k; unset:
    ///     the whole city), PSX_FC_ONLY=file (place ids, one a line or first column), PSX_FC_NEAR=x,z,r, PSX_FC_LIST=1
    ///     (also write every place: fc_places_all.tsv), PSX_FC_MAX=n (stop after n places).
    ///   Out: fc_TAG[_pK].tsv (one row a place), fc_TAG[_pK].txt (the run's log). tools\city\fault_census_report.py sums.
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunFaultShots
    ///     PSX_FC_SAMPLE=file (the fixed sample: id kind node x z r), PSX_FC_DIR, PSX_FC_TAG; PSX_FC_AB=1 shoots the
    ///     places with PSX_CITY_ONEPAVE on (TAG_new) and off (TAG_old) in one editor; PSX_FC_NIGHT=id,id also at night.
    /// </summary>
    public static partial class CityRefSpots
    {
        public sealed class FcArm { public int edge; public bool fromA, through; public Vector2 dir; public float half; }
        public sealed class FcPlace
        {
            public string id, kind; public int node = -1, edge = -1; public Vector2 p; public float r, y, s;
            public List<FcArm> arms = new List<FcArm>();
        }
        sealed class FcTile
        {
            public Vector3 origin;
            public Vector3[] rv; public Vector2[] ruv; public int[] rt; public ushort[] rslot;   // lying pavement triangles
            public Vector3[] gv; public int[] gt;                                              // lying raised triangles
            public Vector3[] xv, sv, wv; public ushort[] ss;                                       // (ROADSALL) the other ground, lying and steep (CityRefSpots.SeatCensus)
        }
        struct FcTri { public Vector3 a, b, c; public Vector2 ua, ub, uc; public int slot; public byte surf; public float ang, scl; public bool frame, narrow; public FcTex tex; public int tile; }
        sealed class FcTex { public int w = 1, h = 1; public byte[] cls = new byte[1]; public int white, yellow; }
        public sealed class FcRes
        {
            public float gapM, overM2, stepM, c1M, f1M, f2M, raisedM2, seamM, bleedM; public int c2, c3, d, e1, e2, e3, tris, comps;
            public int islN, arrows; public float islM2, medM2, walkM2; public StringBuilder islAt = new StringBuilder();   // (ROADSALL) what must still be there: CityRefSpots.Keep
            public StringBuilder at = new StringBuilder();
            public float Score => Mathf.Min(gapM / 0.25f, 6f) + Mathf.Min(overM2 / 0.5f, 6f) + Mathf.Min(stepM / 0.5f, 6f) + Mathf.Min(c1M / 0.5f, 6f) + Mathf.Min(c2 * 2f, 6f)
                + Mathf.Min(c3 * 2f, 6f) + Mathf.Min(d * 1.5f, 6f) + Mathf.Min((e1 + e2 + e3) * 1.5f, 6f) + Mathf.Min(f1M / 2f, 4f) + Mathf.Min(raisedM2 / 0.25f, 6f) + Mathf.Min(seamM / 2f, 4f);
        }

        const float FcCell = 0.05f; const int FcNMax = 1204;
        // (PATCH-4) bleed cells by the slot that shows them; f1 cell borders by slot pair (all places of a run)
        static string FcSlotLabel(int s) => CityMeshes.RoadSlot(s, out int pr, out int su) ? ("road p" + pr + " s" + su) : ("slot " + s + " " + ((CityMeshes.Slot)s).ToString());
        static StringBuilder fcBleedDump = System.Environment.GetEnvironmentVariable("PSX_FC_BLEEDDUMP") == "1" ? new StringBuilder() : null;
        static readonly Dictionary<int, int> fcBleedSlot = new Dictionary<int, int>(); static readonly Dictionary<long, int> fcF1Pair = new Dictionary<long, int>();
        static float[] fcTop, fcRaised; static int[] fcTriAt, fcComp, fcStack; static byte[] fcLay, fcPaint, fcPaintLow, fcBleed;
        static readonly List<FcTri> fcTris = new List<FcTri>(8192);
        static readonly Dictionary<int, FcTex> fcTex = new Dictionary<int, FcTex>();
        static readonly Dictionary<long, int> fcVid = new Dictionary<long, int>(16384), fcEdge = new Dictionary<long, int>(32768);
        static readonly List<Vector3> fcVpos = new List<Vector3>(16384); static readonly List<int> fcVnext = new List<int>(16384);
        /// <summary>(ROADSALL-14) A dump also lists the road triangles the census leaves out (face down, or steep), as "OUT" rows.</summary>
        static void FcDumpLeftOut(FcTile t, Vector3 a, Vector3 b, Vector3 c, int slot)
        {
            float x = t.origin.x, z = t.origin.z; var m = new Vector2((a.x + b.x + c.x) / 3f + x, (a.z + b.z + c.z) / 3f + z); if ((m - fcDumpAt).magnitude > fcDumpR) return;
            fcDump.Append(string.Format(CultureInfo.InvariantCulture, "OUT\tslot {0}\tny {1:0.00000}\t({2:0.000},{3:0.000},{4:0.000})\t({5:0.000},{6:0.000},{7:0.000})\t({8:0.000},{9:0.000},{10:0.000})\n", slot, Vector3.Cross(b - a, c - a).y, a.x + x, a.y, a.z + z, b.x + x, b.y, b.z + z, c.x + x, c.y, c.z + z));
        }
        static StringBuilder fcDump, fcOpen; static Vector2 fcDumpAt; static float fcDumpR; static CityMeshes.Trims fcTrims;
        static string FcEnv(string k) { var v = Environment.GetEnvironmentVariable(k); return string.IsNullOrWhiteSpace(v) ? null : v; }

        // ------------------------------------------------------------------ the places
        static FcArm FcArmOf(CityMap map, CityMap.Edge e, bool fromA, int n)
        {
            float d = Mathf.Min(6f, e.length * 0.5f);
            var q = e.PointAt(fromA ? d : e.length - d) - map.nodes[n];
            return new FcArm { edge = e.index, fromA = fromA, dir = q.sqrMagnitude > 1e-6f ? q.normalized : Vector2.up, half = Mathf.Max(e.HalfMax, e.width * 0.5f) };
        }

        public static List<FcPlace> FcPlaces(CityMap map)
        {
            var list = new List<FcPlace>(); float T = CityMeshes.TileSize;
            var isPlace = new bool[map.nodes.Length];
            for (int n = 0; n < map.nodes.Length; n++)
            {
                var es = map.nodeEdges[n]; if (es == null) continue;
                var pl = new FcPlace { id = "n" + n, node = n, p = map.nodes[n] };
                foreach (int ei in es)
                {
                    var e = map.edges[ei]; if (e.a == e.b || e.length < 1f) continue;
                    if (e.a == n) pl.arms.Add(FcArmOf(map, e, true, n)); else if (e.b == n) pl.arms.Add(FcArmOf(map, e, false, n));
                }
                int na = pl.arms.Count; if (na < 2) continue;
                var e0 = map.edges[pl.arms[0].edge]; pl.y = e0.YAt(pl.arms[0].fromA ? 0f : e0.length);
                float maxW = 0f; bool allOne = true, anyLink = false; int ins = 0, outs = 0;
                foreach (var a in pl.arms)
                {
                    var e = map.edges[a.edge]; maxW = Mathf.Max(maxW, a.half * 2f); allOne &= e.oneway; anyLink |= e.link;
                    if (a.fromA) outs++; else ins++;
                }
                // the through pair: the two arms most nearly opposite (150 degrees or more)
                int ta = -1, tb = -1; float best = -0.866f;
                for (int i = 0; i < na; i++) for (int j = i + 1; j < na; j++)
                {
                    float dt = Vector2.Dot(pl.arms[i].dir, pl.arms[j].dir);
                    float sc = dt - 0.002f * (pl.arms[i].half + pl.arms[j].half);   // of two opposite pairs, the wider
                    if (dt < -0.866f && sc < best) { best = sc; ta = i; tb = j; }
                }
                if (ta >= 0) { pl.arms[ta].through = true; pl.arms[tb].through = true; }
                if (na == 2)
                {
                    var A = map.edges[pl.arms[0].edge]; var B = map.edges[pl.arms[1].edge];
                    pl.kind = A.lanes != B.lanes || Mathf.Abs(A.width - B.width) > 0.4f || A.oneway != B.oneway ? "lane drop" : "joint";
                    pl.arms[0].through = pl.arms[1].through = true;
                    pl.r = Mathf.Clamp(maxW * 0.5f + 4f, 6f, 14f);
                }
                else
                {
                    if (anyLink && allOne) pl.kind = "ramp nose";
                    else if (allOne && na == 3 && ins == 1 && outs == 2) pl.kind = "split";
                    else if (allOne && na == 3 && ins == 2 && outs == 1) pl.kind = "merge";
                    else if (na == 3)
                    {
                        pl.kind = "T";
                        if (ta >= 0)
                        {
                            int side = 3 - ta - tb;
                            float c = Mathf.Max(Vector2.Dot(pl.arms[side].dir, pl.arms[ta].dir), Vector2.Dot(pl.arms[side].dir, pl.arms[tb].dir));
                            if (c > 0.766f) pl.kind = "branch";   // the side road leaves within 40 degrees of the through road
                        }
                    }
                    else pl.kind = "crossing";
                    pl.r = Mathf.Clamp(maxW + 8f, 14f, 30f);
                }
                isPlace[n] = true; list.Add(pl);
            }
            // tile borders no node place covers
            foreach (var e in map.edges)
            {
                if (e.a == e.b || e.length < 2f) continue;
                var p0 = e.PointAt(0f); int k = 0;
                for (float s = 2f; ; s += 2f)
                {
                    float sc = Mathf.Min(s, e.length); var p1 = e.PointAt(sc);
                    if (Mathf.FloorToInt(p0.x / T) != Mathf.FloorToInt(p1.x / T) || Mathf.FloorToInt(p0.y / T) != Mathf.FloorToInt(p1.y / T))
                    {
                        float sm = sc - 1f; k++;
                        bool nearNode = (sm < 14f && isPlace[e.a]) || (e.length - sm < 14f && isPlace[e.b]);
                        if (!nearNode)
                        {
                            var pl = new FcPlace { id = "b" + e.index + "_" + k, kind = "tile border", edge = e.index, p = e.PointAt(sm), s = sm, y = e.YAt(sm) };
                            var tg = e.TangentAt(sm); float half = Mathf.Max(e.HalfMax, e.width * 0.5f);
                            pl.arms.Add(new FcArm { edge = e.index, fromA = true, through = true, dir = tg, half = half });
                            pl.arms.Add(new FcArm { edge = e.index, fromA = false, through = true, dir = -tg, half = half });
                            pl.r = Mathf.Clamp(half + 3f, 6f, 14f);
                            list.Add(pl);
                        }
                    }
                    p0 = p1;
                    if (s >= e.length) break;
                }
            }
            // (LANES-5) PSX_FC_AT = file (id, edge, metres from its node a, radius): places anywhere along a road, judged like a tile border
            // (the raster under an aerial photograph that shows a stretch of road and no junction)
            if (FcEnv("PSX_FC_AT") != null)
                foreach (var ln in File.ReadAllLines(FcEnv("PSX_FC_AT")))
                {
                    var q = ln.Split('\t'); if (q.Length < 4 || !int.TryParse(q[1], out int ei) || ei < 0 || ei >= map.edges.Length) continue;
                    var e = map.edges[ei]; float sm = Mathf.Clamp(float.Parse(q[2], CultureInfo.InvariantCulture), 1f, e.length - 1f);
                    var pl = new FcPlace { id = q[0], kind = "tile border", edge = ei, p = e.PointAt(sm), s = sm, y = e.YAt(sm), r = float.Parse(q[3], CultureInfo.InvariantCulture) };
                    var tg = e.TangentAt(sm); float half = Mathf.Max(e.HalfMax, e.width * 0.5f);
                    pl.arms.Add(new FcArm { edge = ei, fromA = true, through = true, dir = tg, half = half }); pl.arms.Add(new FcArm { edge = ei, fromA = false, through = true, dir = -tg, half = half });
                    list.Add(pl);
                }
            // (ROADSALL) seen from the driver's seat: the whole of a junction, the same circle in every state
            ScPans(); if (scOn) foreach (var pl in list) if (pl.node >= 0 && pl.arms.Count >= 3) pl.r = Mathf.Clamp(pl.r + 10f, 26f, 30f);
            // (LANES-4) PSX_FC_RADII = "a.tsv|b.tsv" (earlier runs' rows): each place is judged in the LARGEST circle any of them used.
            // The circle comes from the arms' width, so a switch that widens roads was judged over more ground than its OFF.
            if (FcEnv("PSX_FC_RADII") != null)
            {
                var rad = new Dictionary<string, float>();
                foreach (var f in FcEnv("PSX_FC_RADII").Split('|'))
                {
                    var rows = File.ReadAllLines(f); var hd = rows[0].TrimStart('\uFEFF').Split('\t'); int ci = Array.IndexOf(hd, "id"), cr = Array.IndexOf(hd, "r");
                    for (int i = 1; i < rows.Length; i++) { var c = rows[i].Split('\t'); if (c.Length <= cr) continue; float v = float.Parse(c[cr], CultureInfo.InvariantCulture); rad[c[ci]] = rad.TryGetValue(c[ci], out float w) ? Mathf.Max(w, v) : v; }
                }
                foreach (var pl in list) if (rad.TryGetValue(pl.id, out float r)) pl.r = r;
            }
            return list;
        }

        // ------------------------------------------------------------------ a tile's lying triangles
        static FcTile FcRead(CityMeshes.TileMeshes tm)
        {
            var t = new FcTile { origin = tm.origin };
            var rtl = new List<int>(); var rsl = new List<ushort>();
            if (tm.roads != null && tm.roadSlots != null)
            {
                t.rv = tm.roads.vertices; t.ruv = tm.roads.uv;
                bool hasUv = t.ruv != null && t.ruv.Length == t.rv.Length;
                if (!hasUv) t.ruv = new Vector2[t.rv.Length];
                int subs = Mathf.Min(tm.roads.subMeshCount, tm.roadSlots.Length);
                for (int sub = 0; sub < subs; sub++)
                {
                    int slot = (int)tm.roadSlots[sub];
                    if (!CityMeshes.RoadSlot(slot, out _, out _)) continue;
                    var tr = tm.roads.GetTriangles(sub);
                    for (int i = 0; i + 2 < tr.Length; i += 3)
                    {
                        var a = t.rv[tr[i]]; var n = Vector3.Cross(t.rv[tr[i + 1]] - a, t.rv[tr[i + 2]] - a);
                        if (fcDump != null && n.sqrMagnitude > 0f && (n.y <= 0f || n.y * n.y < 0.25f * n.sqrMagnitude)) FcDumpLeftOut(t, a, t.rv[tr[i + 1]], t.rv[tr[i + 2]], slot);
                        if (n.y <= 0f || n.y * n.y < 0.25f * n.sqrMagnitude) continue;   // lying, face up
                        rtl.Add(tr[i]); rtl.Add(tr[i + 1]); rtl.Add(tr[i + 2]); rsl.Add((ushort)slot);
                    }
                }
            }
            else { t.rv = new Vector3[0]; t.ruv = new Vector2[0]; }
            t.rt = rtl.ToArray(); t.rslot = rsl.ToArray();
            var gv = new List<Vector3>(); var gt = new List<int>();
            void Take(Mesh m, Func<int, bool> want)
            {
                if (m == null) return;
                var v = m.vertices;
                for (int sub = 0; sub < m.subMeshCount; sub++)
                {
                    if (!want(sub)) continue;
                    var tr = m.GetTriangles(sub);
                    for (int i = 0; i + 2 < tr.Length; i += 3)
                    {
                        var a = v[tr[i]]; var b = v[tr[i + 1]]; var c = v[tr[i + 2]]; var n = Vector3.Cross(b - a, c - a);
                        if (n.y <= 0f || n.y * n.y < 0.25f * n.sqrMagnitude) continue;
                        gt.Add(gv.Count); gt.Add(gv.Count + 1); gt.Add(gv.Count + 2); gv.Add(a); gv.Add(b); gv.Add(c);
                    }
                }
            }
            Take(tm.ground, sub =>
            {
                if (tm.groundSlots == null || sub >= tm.groundSlots.Length) return false;
                var s = tm.groundSlots[sub];
                return s == CityMeshes.Slot.Sidewalk || s == CityMeshes.Slot.WalkPaver || s == CityMeshes.Slot.MedianBed || s == CityMeshes.Slot.Pavement;
            });
            Take(tm.kerbs, sub => true);
            t.gv = gv.ToArray(); t.gt = gt.ToArray();
            return t;
        }

        static FcTex FcTexOf(int slot)
        {
            if (fcTex.TryGetValue(slot, out var t)) return t;
            t = new FcTex();
            try
            {
                var kit = CityKit.Get(); Material m = kit != null && kit.slots != null && slot < kit.slots.Length ? kit.slots[slot] : null;
                var tex = m != null && m.HasProperty("_MainTex") ? m.mainTexture : null;
                if (tex != null)
                {
                    int w = tex.width, h = tex.height;
                    var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                    Graphics.Blit(tex, rt);
                    var prev = RenderTexture.active; RenderTexture.active = rt;
                    var cpu = new Texture2D(w, h, TextureFormat.RGBA32, false);
                    cpu.ReadPixels(new Rect(0, 0, w, h), 0, 0); cpu.Apply();
                    RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
                    var px = cpu.GetPixels32(); UnityEngine.Object.DestroyImmediate(cpu);
                    var hist = new int[256];
                    foreach (var q in px) hist[(q.r * 54 + q.g * 183 + q.b * 19) >> 8]++;
                    int med = 0; for (int acc = 0; med < 255; med++) { acc += hist[med]; if (acc * 2 >= px.Length) break; }
                    int thr = Mathf.Max(med + 45, med + (int)(0.45f * (255 - med)));
                    var raw = new byte[px.Length];
                    for (int i = 0; i < px.Length; i++)
                    {
                        var q = px[i]; int lum = (q.r * 54 + q.g * 183 + q.b * 19) >> 8; int mx = Mathf.Max(q.r, Mathf.Max(q.g, q.b)), mn = Mathf.Min(q.r, Mathf.Min(q.g, q.b));
                        if (q.r - q.b > 60 && q.r > 120 && q.g > q.r / 2 && q.g < q.r + 10) raw[i] = 2;
                        else if (lum > thr && mx - mn < 45) raw[i] = 1;
                    }
                    t.w = w; t.h = h; t.cls = new byte[px.Length];
                    for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                    {
                        byte c = raw[y * w + x]; if (c == 0) continue;
                        int same = 0;
                        for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) if (raw[((y + dy + h) % h) * w + (x + dx + w) % w] == c) same++;
                        if (same >= 3) { t.cls[y * w + x] = c; if (c == 1) t.white++; else t.yellow++; }
                    }
                }
            }
            catch (Exception ex) { Debug.LogWarning("[FC] texture of slot " + slot + ": " + ex.Message); }
            fcTex[slot] = t; return t;
        }

        static float FcYOn(in FcTri t, float px, float pz)
        {
            double area = (double)(t.b.x - t.a.x) * (t.c.z - t.a.z) - (double)(t.c.x - t.a.x) * (t.b.z - t.a.z);
            if (Math.Abs(area) < 1e-12) return t.a.y;
            double wa = ((double)(t.b.x - px) * (t.c.z - pz) - (double)(t.c.x - px) * (t.b.z - pz)) / area;
            double wb = ((double)(t.c.x - px) * (t.a.z - pz) - (double)(t.a.x - px) * (t.c.z - pz)) / area;
            return (float)(wa * t.a.y + wb * t.b.y + (1.0 - wa - wb) * t.c.y);
        }

        // ------------------------------------------------------------------ one place
        static FcRes FcAnalyze(CityMap map, FcPlace pl, Func<int, int, FcTile> tileAt)
        {
            var res = new FcRes(); var inv = CultureInfo.InvariantCulture;
            float R = pl.r, c = FcCell; int N = Mathf.Min(FcNMax, Mathf.CeilToInt(2f * R / c)); int NN = N * N; float half = N * c * 0.5f;
            const float jx = 0.0137f, jz = 0.0071f;   // the lattice stands off round numbers: a cell centre never lies on a seam
            if (fcTop == null)
            {
                int m = FcNMax * FcNMax;
                fcTop = new float[m]; fcRaised = new float[m]; fcTriAt = new int[m]; fcComp = new int[m]; fcStack = new int[m]; fcLay = new byte[m]; fcPaint = new byte[m]; fcPaintLow = new byte[m]; fcBleed = new byte[m];
            }
            Array.Clear(fcLay, 0, NN); Array.Clear(fcBleed, 0, NN); Array.Clear(fcPaint, 0, NN); Array.Clear(fcPaintLow, 0, NN); Array.Clear(fcComp, 0, NN);
            for (int i = 0; i < NN; i++) fcRaised[i] = float.NaN;
            fcTris.Clear(); fcMapMarks.Clear();
            float T = CityMeshes.TileSize;
            int tx0 = Mathf.FloorToInt((pl.p.x - R) / T), tx1 = Mathf.FloorToInt((pl.p.x + R) / T), tz0 = Mathf.FloorToInt((pl.p.y - R) / T), tz1 = Mathf.FloorToInt((pl.p.y + R) / T);
            // (LANES-9) a junction's sheet lies in the tile of its node, whole: one that reaches into the circle from a tile outside it
            // is read too (Beatties Ford Road at e726: 34 m of road read as missing that were there, 16 m of "gap")
            var tset = new List<(int x, int z)>(); for (int tz = tz0; tz <= tz1; tz++) for (int tx = tx0; tx <= tx1; tx++) tset.Add((tx, tz));
            foreach (var jb in JunctionSurfaces.All)
            {
                if (!jb.Solved || jb.res == null || jb.res.outline == null || jb.ownerNode < 0 || jb.ownerNode >= map.nodes.Length) continue;
                if (jb.origin.x + jb.max.x < pl.p.x - R || jb.origin.x + jb.min.x > pl.p.x + R || jb.origin.y + jb.max.y < pl.p.y - R || jb.origin.y + jb.min.y > pl.p.y + R) continue;
                var on = map.nodes[jb.ownerNode]; var ot = (Mathf.FloorToInt(on.x / T), Mathf.FloorToInt(on.y / T)); if (!tset.Contains(ot)) tset.Add(ot);
            }
            foreach (var (tx, tz) in tset)
            {
                var tl = tileAt(tx, tz); if (tl == null) continue;
                float ox = (float)((double)tl.origin.x - pl.p.x), oz = (float)((double)tl.origin.z - pl.p.y);
                for (int t = 0, q = 0; t + 2 < tl.rt.Length; t += 3, q++)
                {
                    var A = tl.rv[tl.rt[t]]; var B = tl.rv[tl.rt[t + 1]]; var C = tl.rv[tl.rt[t + 2]];
                    A.x += ox; A.z += oz; B.x += ox; B.z += oz; C.x += ox; C.z += oz;
                    if ((A.x < -half && B.x < -half && C.x < -half) || (A.x > half && B.x > half && C.x > half) || (A.z < -half && B.z < -half && C.z < -half) || (A.z > half && B.z > half && C.z > half)) continue;
                    if (Mathf.Abs(A.y - pl.y) > 4f) continue;
                    int slot = tl.rslot[q]; CityMeshes.RoadSlot(slot, out _, out int surf);
                    var ft = new FcTri { a = A, b = B, c = C, ua = tl.ruv[tl.rt[t]], ub = tl.ruv[tl.rt[t + 1]], uc = tl.ruv[tl.rt[t + 2]], slot = slot, surf = (byte)surf, tex = FcTexOf(slot), tile = tx * 4096 + tz };
                    {
                        // a strip under 25 cm wide (a painted line's own column) is not judged for grain
                        float e0 = (new Vector2(B.x - A.x, B.z - A.z)).magnitude, e1 = (new Vector2(C.x - B.x, C.z - B.z)).magnitude, e2 = (new Vector2(A.x - C.x, A.z - C.z)).magnitude;
                        float ar = Mathf.Abs((B.x - A.x) * (C.z - A.z) - (C.x - A.x) * (B.z - A.z));
                        ft.narrow = ar / Mathf.Max(1e-4f, Mathf.Max(e0, Mathf.Max(e1, e2))) < 0.25f;
                    }
                    float du1 = ft.ub.x - ft.ua.x, dv1 = ft.ub.y - ft.ua.y, du2 = ft.uc.x - ft.ua.x, dv2 = ft.uc.y - ft.ua.y, det = du1 * dv2 - du2 * dv1;
                    if (Mathf.Abs(det) > 1e-9f)
                    {
                        var dp = (new Vector2(C.x - A.x, C.z - A.z) * du1 - new Vector2(B.x - A.x, B.z - A.z) * du2) / det;
                        ft.scl = dp.magnitude; float an = Mathf.Atan2(dp.y, dp.x); if (an < 0f) an += Mathf.PI; ft.ang = an; ft.frame = ft.scl > 0.5f && ft.scl < 200f;
                    }
                    fcTris.Add(ft);
                }
                for (int t = 0; t + 2 < tl.gt.Length; t += 3)
                {
                    var A = tl.gv[tl.gt[t]]; var B = tl.gv[tl.gt[t + 1]]; var C = tl.gv[tl.gt[t + 2]];
                    A.x += ox; A.z += oz; B.x += ox; B.z += oz; C.x += ox; C.z += oz;
                    if ((A.x < -half && B.x < -half && C.x < -half) || (A.x > half && B.x > half && C.x > half) || (A.z < -half && B.z < -half && C.z < -half) || (A.z > half && B.z > half && C.z > half)) continue;
                    if (Mathf.Abs(A.y - pl.y) > 4f) continue;
                    FcRaster(A, B, C, N, half, jx, jz, (idx, wa, wb, wc) => { float y = wa * A.y + wb * B.y + wc * C.y; if (float.IsNaN(fcRaised[idx]) || y > fcRaised[idx]) fcRaised[idx] = y; });
                }
            }
            res.tris = fcTris.Count;
            if (fcDump != null && (pl.p - fcDumpAt).magnitude < pl.r)
            {
                var dq = fcDumpAt - pl.p;
                foreach (var t in fcTris)
                {
                    var cen = new Vector2((t.a.x + t.b.x + t.c.x) / 3f, (t.a.z + t.b.z + t.c.z) / 3f);
                    if ((cen - dq).magnitude > fcDumpR) continue;
                    fcDump.Append(string.Format(inv, "{0}\tslot {1}\tsurf {2}\t({3:0.000},{4:0.000},{5:0.000})\t({6:0.000},{7:0.000},{8:0.000})\t({9:0.000},{10:0.000},{11:0.000})\tuv ({12:0.0000},{13:0.0000}) ({14:0.0000},{15:0.0000}) ({16:0.0000},{17:0.0000})\n", pl.id, t.slot, t.surf,
                        t.a.x + pl.p.x, t.a.y, t.a.z + pl.p.y, t.b.x + pl.p.x, t.b.y, t.b.z + pl.p.y, t.c.x + pl.p.x, t.c.y, t.c.z + pl.p.y, t.ua.x, t.ua.y, t.ub.x, t.ub.y, t.uc.x, t.uc.y));
                }
            }
            if (fcTris.Count == 0) return res;
            for (int k = 0; k < fcTris.Count; k++)
            {
                var t = fcTris[k]; int kk = k;
                FcRaster(t.a, t.b, t.c, N, half, jx, jz, (idx, wa, wb, wc) =>
                {
                    float y = wa * t.a.y + wb * t.b.y + wc * t.c.y;
                    float u = wa * t.ua.x + wb * t.ub.x + wc * t.uc.x, v = wa * t.ua.y + wb * t.ub.y + wc * t.uc.y;
                    u -= Mathf.Floor(u); v -= Mathf.Floor(v);
                    byte pcl = t.tex.cls[Mathf.Min(t.tex.h - 1, (int)(v * t.tex.h)) * t.tex.w + Mathf.Min(t.tex.w - 1, (int)(u * t.tex.w))];
                    byte bl = 0;
                    if (pcl == 0 && t.tex.w > 1)
                    {
                        float tu = u * t.tex.w - 0.5f, tv = v * t.tex.h - 0.5f; int x0 = Mathf.FloorToInt(tu), y0 = Mathf.FloorToInt(tv); float fx = tu - x0, fy = tv - y0; float pw = 0f;
                        for (int dy = 0; dy <= 1; dy++) for (int dx = 0; dx <= 1; dx++)
                            if (t.tex.cls[((y0 + dy) % t.tex.h + t.tex.h) % t.tex.h * t.tex.w + ((x0 + dx) % t.tex.w + t.tex.w) % t.tex.w] != 0) pw += (dx == 0 ? 1f - fx : fx) * (dy == 0 ? 1f - fy : fy);
                        if (pw >= 0.12f) bl = 1;
                    }
                    if (fcLay[idx] == 0) { fcLay[idx] = 1; fcTop[idx] = y; fcTriAt[idx] = kk; fcPaint[idx] = pcl; fcBleed[idx] = bl; }
                    else
                    {
                        float dy = y - fcTop[idx];
                        if (Mathf.Abs(dy) < 0.05f)
                        {
                            fcLay[idx] = 2;
                            if (dy > 0f) { fcPaintLow[idx] = fcPaint[idx]; fcTop[idx] = y; fcTriAt[idx] = kk; fcPaint[idx] = pcl; fcBleed[idx] = bl; } else fcPaintLow[idx] = pcl;
                        }
                        else if (dy > 0f) { fcLay[idx] = 1; fcTop[idx] = y; fcTriAt[idx] = kk; fcPaint[idx] = pcl; fcBleed[idx] = bl; }
                    }
                });
            }
            int h2 = N / 2; long rc2 = (long)(h2 - 3) * (h2 - 3);
            bool In(int i, int j) => i >= 0 && j >= 0 && i < N && j < N && (long)(i - h2) * (i - h2) + (long)(j - h2) * (j - h2) <= rc2;
            float Cx(int i) => -half + (i + 0.5f) * c + jx; float Cz(int j) => -half + (j + 0.5f) * c + jz;
            int Ci(float x) => Mathf.FloorToInt((x - jx + half) / c); int Cj(float z) => Mathf.FloorToInt((z - jz + half) / c);
            void Where(string cls, float x, float z) { if (res.at.Length < 200) res.at.Append(cls).Append(':').Append((pl.p.x + x).ToString("0.0", inv)).Append(',').Append((pl.p.y + z).ToString("0.0", inv)).Append(' '); }

            // ---- b overlap, c1 stacked paint, g raised, f surface ----
            if (scOn) { ScPlace(map, pl, tileAt, N, half, c, jx, jz); if (scOnly) return res; }
            int over = 0, c1 = 0, raised = 0, f2 = 0, bleed = 0; bool wOver = false, wC1 = false, wG = false, wF2 = false, wI = false;
            var f1pts = new List<Vector2>(); var medianAt = new Dictionary<long, bool>();
            for (int j = 1; j < N - 1; j++) for (int i = 1; i < N - 1; i++)
            {
                int idx = j * N + i; if (fcLay[idx] == 0 || !In(i, j)) continue;
                if (fcLay[idx] == 2)
                {
                    over++; if (!wOver) { wOver = true; Where("b", Cx(i), Cz(j)); }
                    if (fcPaint[idx] != fcPaintLow[idx]) { c1++; if (!wC1) { wC1 = true; Where("c1", Cx(i), Cz(j)); } }
                }
                if (fcBleed[idx] != 0 && fcPaint[idx] == 0 && i >= 2 && j >= 2 && i < N - 2 && j < N - 2)
                {
                    bool nearPaint = false;
                    for (int dj = -2; dj <= 2 && !nearPaint; dj++) for (int di = -2; di <= 2; di++) if (fcPaint[idx + dj * N + di] != 0) { nearPaint = true; break; }
                    if (!nearPaint) { bleed++; if (!wI) { wI = true; Where("i", Cx(i), Cz(j)); } int bs0 = fcTris[fcTriAt[idx]].slot; fcBleedSlot.TryGetValue(bs0, out int bc0); fcBleedSlot[bs0] = bc0 + 1;
                        if (fcBleedDump != null && bleed <= 400) { var bt = fcTris[fcTriAt[idx]]; fcBleedDump.Append(string.Format(CultureInfo.InvariantCulture, "{0}\t{1:0.00}\t{2:0.00}\t{3}\t{4:0.000}\t{5:0.000}\t{6:0.000}\t{7:0.000}\t{8:0.000}\t{9:0.000}\t{10:0.00}\n", pl.id, Cx(i) + pl.p.x, Cz(j) + pl.p.y, bs0, bt.ua.x, bt.ua.y, bt.ub.x, bt.ub.y, bt.uc.x, bt.uc.y, Mathf.Max((bt.a - bt.b).magnitude, Mathf.Max((bt.b - bt.c).magnitude, (bt.c - bt.a).magnitude)))); } }
                }
                float rz = fcRaised[idx];
                if (!float.IsNaN(rz) && rz - fcTop[idx] >= 0.04f && rz - fcTop[idx] <= 0.6f && i >= 3 && j >= 3 && i < N - 3 && j < N - 3
                    && fcLay[idx - 3] != 0 && fcLay[idx + 3] != 0 && fcLay[idx - 3 * N] != 0 && fcLay[idx + 3 * N] != 0)
                {
                    // (ROADS-1B) a median between a divided street's twin carriageways is the map's own island (read on a 1 m grid)
                    long mk = ((long)Mathf.FloorToInt(Cx(i)) << 32) ^ (uint)Mathf.FloorToInt(Cz(j));
                    if (!medianAt.TryGetValue(mk, out bool inMed)) medianAt[mk] = inMed = FcInMedian(map, pl.p + new Vector2(Mathf.Floor(Cx(i)) + 0.5f, Mathf.Floor(Cz(j)) + 0.5f));
                    if (inMed) fcMedianCells++;
                    else { raised++; if (!wG) { wG = true; Where("g", Cx(i), Cz(j)); } }
                }
                for (int nb = 0; nb < 2; nb++)
                {
                    int id2 = nb == 0 ? idx + 1 : idx + N; if (fcLay[id2] == 0) continue;
                    int ka = fcTriAt[idx], kb = fcTriAt[id2]; if (ka == kb) continue;
                    var ta = fcTris[ka]; var tb = fcTris[kb];
                    if (ta.surf != tb.surf && !ta.narrow && !tb.narrow) { long fk = ((long)Mathf.Min(ta.slot, tb.slot) << 32) | (uint)Mathf.Max(ta.slot, tb.slot); fcF1Pair.TryGetValue(fk, out int fc0); fcF1Pair[fk] = fc0 + 1; }
                    if (ta.surf != tb.surf && !ta.narrow && !tb.narrow) f1pts.Add(new Vector2(Cx(i) + (nb == 0 ? c * 0.5f : 0f), Cz(j) + (nb == 1 ? c * 0.5f : 0f)));
                    if (fcPaint[idx] == 0 && fcPaint[id2] == 0 && ta.frame && tb.frame && ta.slot != tb.slot && !ta.narrow && !tb.narrow)
                    {
                        float da = Mathf.Abs(ta.ang - tb.ang); if (da > Mathf.PI * 0.5f) da = Mathf.PI - da;
                        float rs = ta.scl > tb.scl ? ta.scl / tb.scl : tb.scl / ta.scl;
                        if (da > 0.2094f || rs > 1.25f) { f2++; if (!wF2) { wF2 = true; Where("f2", Cx(i), Cz(j)); } }
                    }
                }
            }
            res.overM2 = over * c * c; res.c1M = c1 * c * c / 0.12f; res.raisedM2 = raised * c * c; res.f2M = f2 * c; res.bleedM = bleed * c;
            // f1: a change of asphalt age / concrete off a line square to an arm, or across the through road inside a junction
            if (f1pts.Count > 0)
            {
                bool junction = pl.kind != "joint" && pl.kind != "lane drop" && pl.kind != "tile border";
                var per = new List<float>[pl.arms.Count]; int loose = 0; Vector2 firstBad = default; bool anyBad = false;
                foreach (var q in f1pts)
                {
                    int bestArm = -1; float bl = float.MaxValue, bs = 0f;
                    for (int a = 0; a < pl.arms.Count; a++)
                    {
                        var d = pl.arms[a].dir; float s = Vector2.Dot(q, d); if (s <= 0f) continue;
                        float lat = Mathf.Abs(d.x * q.y - d.y * q.x); if (lat > pl.arms[a].half + 1.5f || lat >= bl) continue;
                        bl = lat; bestArm = a; bs = s;
                    }
                    if (bestArm < 0) { loose++; if (!anyBad) { anyBad = true; firstBad = q; } continue; }
                    (per[bestArm] ??= new List<float>()).Add(bs);
                }
                int bad = loose;
                for (int a = 0; a < per.Length; a++)
                {
                    var l = per[a]; if (l == null) continue; l.Sort();
                    int from = 0;
                    for (int k = 1; k <= l.Count; k++)
                    {
                        if (k < l.Count && l[k] - l[k - 1] <= 0.6f) continue;
                        float spread = l[k - 1] - l[from]; int cnt = k - from;
                        bool square = spread <= 0.3f;
                        if (!square || (junction && pl.arms[a].through && l[from] < R * 0.7f))
                        {
                            bad += cnt;
                            if (!anyBad) { anyBad = true; var d = pl.arms[a].dir; firstBad = d * l[from]; }
                        }
                        from = k;
                    }
                }
                res.f1M = bad * c;
                if (anyBad) Where("f1", firstBad.x, firstBad.y);
            }

            if (fcRows != null) FcRowOverlaps(map, pl, N, half, c, jx, jz, In);   // (LINEFIX-4) a row a patch of doubled pavement

            FcKeep(map, pl, N, half, c, jx, jz, res);   // (ROADSALL) islands, medians, kerbs and arrows still there
            FcPlanPicture(pl, N, half, c);   // (LANES) PSX_FC_PLAN: the raster itself, for sheets old against new

            // ---- paint pieces ----
            var cN = new List<int>(); var cCol = new List<byte>(); var cStart = new List<int>(); var cells = new List<int>();
            var contact = new HashSet<long>();
            for (int j = 0; j < N; j++) for (int i = 0; i < N; i++)
            {
                int idx = j * N + i; if (fcPaint[idx] == 0 || fcLay[idx] == 0 || fcComp[idx] != 0 || !In(i, j)) continue;
                byte col = fcPaint[idx]; int id = cN.Count + 1; int sp = 0; fcStack[sp++] = idx; fcComp[idx] = id; int start = cells.Count;
                while (sp > 0)
                {
                    int cur = fcStack[--sp]; cells.Add(cur); int ci = cur % N, cj = cur / N;
                    for (int dj = -1; dj <= 1; dj++) for (int di = -1; di <= 1; di++)
                    {
                        if (di == 0 && dj == 0) continue; int ni = ci + di, nj = cj + dj; if (!In(ni, nj)) continue;
                        int nid = nj * N + ni; if (fcLay[nid] == 0 || fcPaint[nid] == 0) continue;
                        if (fcPaint[nid] != col) { if (fcComp[nid] != 0) contact.Add(((long)Mathf.Min(id, fcComp[nid]) << 32) | (uint)Mathf.Max(id, fcComp[nid])); continue; }
                        if (fcComp[nid] != 0) continue;
                        fcComp[nid] = id; fcStack[sp++] = nid;
                    }
                }
                cN.Add(cells.Count - start); cCol.Add(col); cStart.Add(start);
            }
            // a white piece touching a yellow one (found from whichever was filled second)
            for (int j = 1; j < N - 1; j++) for (int i = 1; i < N - 1; i++)
            {
                int idx = j * N + i; int id = fcComp[idx]; if (id == 0) continue;
                for (int nb = 0; nb < 4; nb++)
                {
                    int id2 = fcComp[nb == 0 ? idx + 1 : nb == 1 ? idx + N : nb == 2 ? idx + N + 1 : idx + N - 1];
                    if (id2 != 0 && id2 != id && cCol[id - 1] != cCol[id2 - 1] && contact.Add(((long)Mathf.Min(id, id2) << 32) | (uint)Mathf.Max(id, id2)) && res.c2 == 0) Where("c2", Cx(i), Cz(j));
                }
            }
            res.c2 = contact.Count; res.comps = cN.Count;
            int K = cN.Count;
            var pc = new Vector2[K]; var pax = new Vector2[K]; var pt0 = new float[K]; var pt1 = new float[K]; var pw = new float[K]; var pline = new bool[K]; var pedge = new bool[K];
            for (int k = 0; k < K; k++)
            {
                int n = cN[k], st = cStart[k]; if (n < 4) continue;
                double sx = 0, sz = 0, sxx = 0, szz = 0, sxz = 0;
                for (int q = 0; q < n; q++) { int cur = cells[st + q]; double x = Cx(cur % N), z = Cz(cur / N); sx += x; sz += z; sxx += x * x; szz += z * z; sxz += x * z; }
                double mx = sx / n, mz = sz / n; double vxx = sxx / n - mx * mx, vzz = szz / n - mz * mz, vxz = sxz / n - mx * mz;
                double th = 0.5 * Math.Atan2(2 * vxz, vxx - vzz); var ax = new Vector2((float)Math.Cos(th), (float)Math.Sin(th));
                float t0 = float.MaxValue, t1 = float.MinValue; bool edge = false; float rEdge = (h2 - 12) * c;
                for (int q = 0; q < n; q++)
                {
                    int cur = cells[st + q]; float x = Cx(cur % N), z = Cz(cur / N); float tt = (x - (float)mx) * ax.x + (z - (float)mz) * ax.y;
                    if (tt < t0) t0 = tt; if (tt > t1) t1 = tt; if (x * x + z * z > rEdge * rEdge) edge = true;
                }
                float L = t1 - t0 + c; float W = n * c * c / L;
                pc[k] = new Vector2((float)mx, (float)mz); pax[k] = ax; pt0[k] = t0; pt1[k] = t1; pw[k] = W; pedge[k] = edge;
                pline[k] = L >= 0.5f && W <= 0.26f && L / W >= 2.5f;
            }
            bool Paved(int i, int j) => In(i, j) && fcLay[j * N + i] != 0;
            // THE JUNCTION AREA, from the map alone (never from which sheet lies where: the builder may change): out to the
            // longest ribbon trim of the place's arms plus 2 m; at a joint of two roads, 3 m round the node; none at a tile border
            float fcMouthR = 0f;
            if (pl.node >= 0)
            {
                fcMouthR = 3f;
                if (pl.arms.Count >= 3 && fcTrims != null) foreach (var a in pl.arms) fcMouthR = Mathf.Max(fcMouthR, (a.fromA ? fcTrims.atA[a.edge] : fcTrims.atB[a.edge]) + 2f);
            }
            // d line ends, e dashes
            for (int k = 0; k < K; k++)
            {
                if (!pline[k]) continue;
                float L = pt1[k] - pt0[k] + c; bool dash = L <= 3.5f; int openEnds = 0; float cycle = 0f; bool wholeNext = false;
                for (int end = 0; end < 2; end++)
                {
                    float sg = end == 0 ? -1f : 1f; var ax = pax[k] * sg; var E = pc[k] + pax[k] * (end == 0 ? pt0[k] : pt1[k]);
                    if (E.magnitude > (h2 - 14) * c) continue;   // goes on past the disc
                    var nrm = new Vector2(-ax.y, ax.x);
                    int ei = Ci(E.x - ax.x * 0.12f), ej = Cj(E.y - ax.y * 0.12f); if (!Paved(ei, ej)) continue;
                    bool reason = E.magnitude <= fcMouthR;   // inside the junction area (the map's own trims): a mouth, a stop line's place
                    // other paint within 0.45 m
                    int ci0 = Ci(E.x), cj0 = Cj(E.y);
                    for (int dj = -9; dj <= 9 && !reason; dj++) for (int di = -9; di <= 9; di++)
                    {
                        if (di * di + dj * dj > 81 || !In(ci0 + di, cj0 + dj)) continue;
                        int o = fcComp[(cj0 + dj) * N + ci0 + di]; if (o != 0 && o != k + 1) { reason = true; break; }
                    }
                    // pavement ends, or the sheet changes, within 1 m ahead
                    for (int q = 0; q < 5 && !reason; q++)
                    {
                        float d = q == 0 ? 0.15f : q == 1 ? 0.3f : q == 2 ? 0.5f : q == 3 ? 0.75f : 1f;
                        for (int lt = -1; lt <= 1 && !reason; lt++)
                        {
                            var P = E + ax * d + nrm * (lt * 0.2f); int i = Ci(P.x), j = Cj(P.y);
                            if (!In(i, j)) { reason = true; break; }
                            int id2 = j * N + i;
                            if (fcLay[id2] == 0) reason = true;
                            else if (!float.IsNaN(fcRaised[id2]) && fcRaised[id2] - fcTop[id2] > 0.04f) reason = true;
                        }
                    }
                    // (ROADS-1B) a kerb that BEGINS BESIDE the line's end (a curbed side paints no edge line: Curbs2 CurbNoEdgeLines):
                    // raised 4 cm or more within 0.8 m to either side, from 0.5 m behind the end to 1.5 m past it
                    for (float d = -0.5f; d <= 1.5f && !reason; d += 0.25f)
                        for (float lt = -0.8f; lt <= 0.81f && !reason; lt += 0.2f)
                        {
                            var P = E + ax * d + nrm * lt; int i = Ci(P.x), j = Cj(P.y);
                            if (!In(i, j)) continue;
                            int id2 = j * N + i;
                            if (float.IsNaN(fcRaised[id2]) || (fcLay[id2] != 0 && fcRaised[id2] - fcTop[id2] <= 0.04f)) continue;
                            // ...and BEGINS there: nothing raised at that side 2 m back along the line (a walk all along is no reason)
                            var Pb = E - ax * 2f + nrm * lt; int ib = Ci(Pb.x), jb = Cj(Pb.y);
                            if (In(ib, jb) && !float.IsNaN(fcRaised[jb * N + ib])) continue;
                            reason = true; fcKerbReasons++;
                        }
                    // a broken line: its next dash in line within 13 m
                    float gap = 0f; int nextK = -1; bool ranOut = false;
                    if (!reason || dash)
                    {
                        for (float d = 0.3f; d <= 13f && nextK < 0; d += 0.1f)
                            for (int lt = -1; lt <= 1; lt++)
                            {
                                var P = E + ax * d + nrm * (lt * 0.12f); int i = Ci(P.x), j = Cj(P.y);
                                if (!In(i, j)) { ranOut = true; break; }
                                int o = fcComp[j * N + i];
                                if (o != 0 && o != k + 1 && cCol[o - 1] == cCol[k] && pline[o - 1]) { nextK = o - 1; gap = d; break; }
                            }
                    }
                    if (dash && nextK >= 0)
                    {
                        if (end == 1 && !pedge[k]) { cycle = L + gap; wholeNext = !pedge[nextK]; }
                        if (!reason) { reason = true; openEnds++; }
                    }
                    else if (dash && ranOut && !reason) reason = true;
                    if (!reason) { res.d++; if (res.d <= 2) Where("d", E.x, E.y); if (fcEnds != null) FcEndNote(pl, E, ax, nrm, cCol[k], L, N, half, c, jx, jz); if (fcMapIds != null) FcMapMark(E.x, E.y, 1); if (fcRows != null) FcRowEnd(map, pl, E, ax, cCol[k], L, pw[k], N, half, c, jx, jz); }
                }
                if (dash && !pedge[k])
                {
                    if (cycle > 0f && wholeNext)
                    {
                        bool ok = false; foreach (float want in new[] { 12.192f, 3.6576f, 2.4384f, 1.8288f }) ok |= Mathf.Abs(cycle - want) <= 0.08f * want;
                        if (!ok) { res.e1++; if (res.e1 <= 2) Where("e1", pc[k].x, pc[k].y); if (fcRows != null) FcRowPair(map, pl, "e1", pc[k], pax[k], L, cycle, pw[k], cCol[k], cCol[k], N, half, c, jx, jz, pc[k] + pax[k] * (cycle * 0.5f)); }
                    }
                    if (openEnds == 2 && (L < 0.45f || (L > 1.15f && L < 2.55f))) { res.e2++; if (res.e2 <= 2) Where("e2", pc[k].x, pc[k].y); }
                }
            }
            // c3 two pieces closer than a line's width; e3 two pieces side by side
            for (int a = 0; a < K; a++)
            {
                if (!pline[a]) continue;
                for (int b = a + 1; b < K; b++)
                {
                    if (!pline[b]) continue;
                    float dt = Mathf.Abs(Vector2.Dot(pax[a], pax[b])); if (dt < 0.978f) continue;   // within 12 degrees
                    bool bothYellow = cCol[a] == 2 && cCol[b] == 2;
                    // b's centre and ends in a's frame
                    var rel = pc[b] - pc[a]; float sgn = Vector2.Dot(pax[a], pax[b]) >= 0f ? 1f : -1f;
                    float tb0 = Vector2.Dot(rel, pax[a]) + sgn * pt0[b], tb1 = Vector2.Dot(rel, pax[a]) + sgn * pt1[b]; if (tb0 > tb1) { float w = tb0; tb0 = tb1; tb1 = w; }
                    float lo = Mathf.Max(tb0, pt0[a]), hi = Mathf.Min(tb1, pt1[a]); if (hi - lo < 0.5f) continue;
                    float tm = 0.5f * (lo + hi); var onA = pc[a] + pax[a] * tm; var na = new Vector2(-pax[a].y, pax[a].x);
                    float tOnB = Vector2.Dot(onA - pc[b], pax[b]); var onB = pc[b] + pax[b] * tOnB;
                    float off = Mathf.Abs(Vector2.Dot(onB - onA, na)); if (off < 0.04f || off > 0.6f) continue;
                    float gapE = off - 0.5f * (pw[a] + pw[b]);
                    if (bothYellow) continue;
                    if (fcRows != null && (gapE < 0.12f || dt > 0.9986f)) FcRowPair(map, pl, gapE < 0.12f ? "c3" : "e3", onA, pax[a], hi - lo, off, gapE, cCol[a], cCol[b], N, half, c, jx, jz, onB);
                    if (gapE < 0.12f) { res.c3++; if (res.c3 <= 2) Where("c3", onA.x, onA.y); }
                    else if (dt > 0.9986f) { res.e3++; if (res.e3 <= 2) Where("e3", onA.x, onA.y); }
                }
            }

            // ---- open pavement edges: a gap, b step, h seam ----
            fcVid.Clear(); fcEdge.Clear(); fcVpos.Clear(); fcVnext.Clear();
            // (LANES-4) PSX_FC_OPEN=1: every open edge counted as a seam or a step, with the materials on both sides (fc_open_TAG.txt)
            void FcOpen(char kind, FcPlace pc, FcTri tin, FcTri tout, float ox, float oy, float oz, float ow, float ody, float olen)
            {
                if (fcOpen == null) return;
                float slope = 0f; { var nn = Vector3.Cross(tin.b - tin.a, tin.c - tin.a); if (Mathf.Abs(nn.y) > 1e-9f) slope = new Vector2(nn.x, nn.z).magnitude / Mathf.Abs(nn.y); }
                fcOpen.Append(string.Format(CultureInfo.InvariantCulture, "{0}\t{1}\t{2:0.000}\t{3:0.000}\t{4:0.000}\t{5:0.000}\t{6:0.0000}\t{7}\t{8}\t{9}\t{10}\t{11:0.000}\t{12:0.000}\t{13}\n", kind, pc.id, ox + pc.p.x, oy, oz + pc.p.y, ow, ody, tin.slot, tin.surf, tout.slot, tout.surf, olen, slope, tin.tile == tout.tile ? 0 : 1));
            }
            int Vid(Vector3 p)
            {
                double fx = p.x / 0.001, fz = p.z / 0.001; int cx0 = (int)Math.Floor(fx - 0.5), cz0 = (int)Math.Floor(fz - 0.5);
                for (int dx = 0; dx <= 1; dx++) for (int dz = 0; dz <= 1; dz++)
                {
                    long key = ((long)(cx0 + dx + (1 << 20)) << 22) | (uint)(cz0 + dz + (1 << 20));
                    if (!fcVid.TryGetValue(key, out int id)) continue;
                    for (; id >= 0; id = fcVnext[id]) { var q = fcVpos[id]; if (Mathf.Abs(q.x - p.x) <= 0.0005f && Mathf.Abs(q.z - p.z) <= 0.0005f && Mathf.Abs(q.y - p.y) <= 0.005f) return id; }
                }
                long k0 = ((long)((int)Math.Floor(fx) + (1 << 20)) << 22) | (uint)((int)Math.Floor(fz) + (1 << 20));
                int nid = fcVpos.Count; fcVpos.Add(p); fcVnext.Add(fcVid.TryGetValue(k0, out int old) ? old : -1); fcVid[k0] = nid;
                return nid;
            }
            for (int k = 0; k < fcTris.Count; k++)
            {
                var t = fcTris[k]; int i0 = Vid(t.a), i1 = Vid(t.b), i2 = Vid(t.c); if (i0 == i1 || i1 == i2 || i0 == i2) continue;
                for (int e = 0; e < 3; e++)
                {
                    int u = e == 0 ? i0 : e == 1 ? i1 : i2, v = e == 0 ? i1 : e == 1 ? i2 : i0;
                    long key = ((long)Mathf.Min(u, v) << 32) | (uint)Mathf.Max(u, v);
                    fcEdge[key] = fcEdge.ContainsKey(key) ? -1 : k * 4 + e;
                }
            }
            float gap2 = 0f, step2 = 0f, seam2 = 0f; bool wA = false, wS = false, wH = false; float rIn = (h2 - 8) * c;
            foreach (var kv in fcEdge)
            {
                if (kv.Value < 0) continue;
                var t = fcTris[kv.Value >> 2]; int e = kv.Value & 3;
                Vector3 A = e == 0 ? t.a : e == 1 ? t.b : t.c, B = e == 0 ? t.b : e == 1 ? t.c : t.a, C = e == 0 ? t.c : e == 1 ? t.a : t.b;
                var ab = new Vector2(B.x - A.x, B.z - A.z); float len = ab.magnitude; if (len < 0.02f) continue;
                var n = new Vector2(ab.y, -ab.x) / len; if (Vector2.Dot(n, new Vector2(C.x - A.x, C.z - A.z)) > 0f) n = -n;
                int ns = Mathf.Max(1, Mathf.RoundToInt(len / 0.25f)); float w = len / ns; float rowSeam = 0f, rowDy = 0f; int rowOut = -1;
                for (int q = 0; q < ns; q++)
                {
                    float f = (q + 0.5f) / ns; float px = A.x + (B.x - A.x) * f, pz = A.z + (B.z - A.z) * f, h0 = A.y + (B.y - A.y) * f;
                    if (px * px + pz * pz > rIn * rIn) continue;
                    int ii = Ci(px - n.x * 0.06f), ij = Cj(pz - n.y * 0.06f);
                    bool lapped = Paved(ii, ij) && fcLay[ij * N + ii] == 2;
                    bool found = false;
                    for (int pass = 0; pass < 2 && !found; pass++)
                    {
                        float d = pass == 0 ? 0.06f : 0.11f; float qx = px + n.x * d, qz = pz + n.y * d; int i = Ci(qx), j = Cj(qz);
                        if (!Paved(i, j)) continue;
                        found = true;
                        var tOut = fcTris[fcTriAt[j * N + i]];
                        float dy = FcYOn(tOut, qx, qz) - h0;
                        // (ROADS-1B) a sheet that reaches 1 mm or more UNDER this edge is a lap (no crack to see through), not a seam:
                        // the 5 cm lattice cannot see a 2 mm lap, so the edge's own point 1 mm inside is tested against that sheet
                        if (!lapped && Mathf.Abs(dy) <= 0.01f && FcInTri(tOut, px - n.x * 0.001f, pz - n.y * 0.001f)) { lapped = true; fcLapReads++; }
                        if (Mathf.Abs(dy) <= 0.01f) { if (!lapped) { FcOpen('h', pl, t, tOut, px, h0, pz, w, dy, len); seam2 += w; rowSeam += w; if (fcMapIds != null) FcMapMark(px, pz, 3); rowDy = dy; rowOut = fcTriAt[j * N + i]; if (!wH) { wH = true; Where("h", px, pz); } if (fcDump != null) fcDump.Append(string.Format(CultureInfo.InvariantCulture, "SEAM\t{0:0.000}\t{1:0.000}\tedge ({2:0.000},{3:0.000})-({4:0.000},{5:0.000}) slot {6} | other slot {7}\n", px + pl.p.x, pz + pl.p.y, A.x + pl.p.x, A.z + pl.p.y, B.x + pl.p.x, B.z + pl.p.y, t.slot, tOut.slot)); } }
                        else if (Mathf.Abs(dy) <= 0.30f) { FcOpen('b', pl, t, tOut, px, h0, pz, w, dy, len); step2 += w; if (!wS) { wS = true; Where("bs", px, pz); } }
                    }
                    if (found || lapped) continue;
                    for (float d = 0.16f; d <= 0.315f; d += 0.05f)
                    {
                        float qx = px + n.x * d, qz = pz + n.y * d; int i = Ci(qx), j = Cj(qz); if (!In(i, j)) break;
                        int id2 = j * N + i;
                        if (!float.IsNaN(fcRaised[id2]) && fcRaised[id2] > h0 + 0.04f) break;
                        if (fcLay[id2] != 0 && Mathf.Abs(fcTop[id2] - h0) < 0.3f) { gap2 += w; if (fcMapIds != null) FcMapMark(px, pz, 2); if (fcRows != null && (q & 3) == 0) FcRowGap(map, pl, t, px, pz, n, w, d, fcTriAt[id2], fcTop[id2] - h0); if (!wA) { wA = true; Where("a", px, pz); } break; }
                    }
                }
                if (fcRows != null && rowOut >= 0) FcRowSeam(map, pl, t, A, B, n, rowSeam, rowOut, rowDy);
            }
            res.gapM = gap2 * 0.5f; res.stepM = step2 * 0.5f; res.seamM = seam2 * 0.5f;
            if (fcMapIds != null && fcMapIds.Contains(pl.id)) FcMapOut(pl, N);
            return res;
        }

        /// <summary>(ROADS-1B) Since the editor started: open-edge samples read as a lap (a sheet reaching under the edge), line
        /// ends given a kerb beginning beside them as their reason, raised cells excused as a median between twin carriageways.</summary>
        public static long fcLapReads, fcKerbReasons, fcMedianCells;
        static bool FcInTri(in FcTri t, float x, float z)
        {
            double area = (double)(t.b.x - t.a.x) * (t.c.z - t.a.z) - (double)(t.c.x - t.a.x) * (t.b.z - t.a.z);
            if (Math.Abs(area) < 1e-12) return false;
            double wa = ((t.b.x - x) * (t.c.z - z) - (t.c.x - x) * (t.b.z - z)) / area;
            double wb = ((t.c.x - x) * (t.a.z - z) - (t.a.x - x) * (t.c.z - z)) / area;
            return wa >= 0.0 && wb >= 0.0 && 1.0 - wa - wb >= 0.0;
        }
        static readonly HashSet<int> fcSegScratch = new HashSet<int>();
        /// <summary>(ROADS-1B) Is world point p in a MEDIAN: outside every carriageway's paved half width, between two one-way
        /// carriageways that run opposite ways within 30 m on its two sides (a divided street's twins)? A raised island there is
        /// the median the map has, not a slab laid inside a road.</summary>
        static bool FcInMedian(CityMap map, Vector2 p)
        {
            const float R = 30f;
            fcSegScratch.Clear();
            map.EdgeSegsInRect(p - new Vector2(R, R), p + new Vector2(R, R), fcSegScratch);
            int e1 = -1, e2 = -1; float d1 = R, d2 = R; Vector2 q1 = default, q2 = default, t1 = default, t2 = default;
            var best = new Dictionary<int, (float d, Vector2 q, Vector2 t)>();
            foreach (var packed in fcSegScratch)
            {
                int ei = packed >> 12, si = packed & 0xFFF; var e = map.edges[ei];
                Vector2 a = e.pts[si], b = e.pts[si + 1], dd = b - a; float L2 = dd.sqrMagnitude;
                float tt = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, dd) / L2) : 0f; var q = a + dd * tt; float d = (p - q).magnitude;
                if (d <= e.HalfMax + 0.05f) return false;   // inside a carriageway: a raised slab here is in the road
                if (!best.TryGetValue(ei, out var bb) || d < bb.d) best[ei] = (d, q, L2 > 1e-8f ? dd / Mathf.Sqrt(L2) : Vector2.zero);
            }
            foreach (var kv in best)
            {
                var e = map.edges[kv.Key]; if (!e.oneway || e.link) continue;
                if (kv.Value.d < d1) { e2 = e1; d2 = d1; q2 = q1; t2 = t1; e1 = kv.Key; d1 = kv.Value.d; q1 = kv.Value.q; t1 = kv.Value.t; }
                else if (kv.Value.d < d2) { e2 = kv.Key; d2 = kv.Value.d; q2 = kv.Value.q; t2 = kv.Value.t; }
            }
            if (e1 < 0 || e2 < 0) return false;
            return Vector2.Dot(t1, t2) < -0.7f && Vector2.Dot(q1 - p, q2 - p) < 0f;
        }

        static void FcRaster(Vector3 a, Vector3 b, Vector3 c3, int N, float half, float jx, float jz, Action<int, float, float, float> hit)
        {
            const float c = FcCell;
            double area = (double)(b.x - a.x) * (c3.z - a.z) - (double)(c3.x - a.x) * (b.z - a.z);
            if (Math.Abs(area) < 1e-9) return;
            float minx = Mathf.Min(a.x, Mathf.Min(b.x, c3.x)), maxx = Mathf.Max(a.x, Mathf.Max(b.x, c3.x)), minz = Mathf.Min(a.z, Mathf.Min(b.z, c3.z)), maxz = Mathf.Max(a.z, Mathf.Max(b.z, c3.z));
            int i0 = Mathf.Max(0, Mathf.FloorToInt((minx - jx + half) / c - 0.5f)), i1 = Mathf.Min(N - 1, Mathf.CeilToInt((maxx - jx + half) / c - 0.5f));
            int j0 = Mathf.Max(0, Mathf.FloorToInt((minz - jz + half) / c - 0.5f)), j1 = Mathf.Min(N - 1, Mathf.CeilToInt((maxz - jz + half) / c - 0.5f));
            double inva = 1.0 / area;
            for (int j = j0; j <= j1; j++)
            {
                double pz = -half + (j + 0.5) * c + jz;
                for (int i = i0; i <= i1; i++)
                {
                    double px = -half + (i + 0.5) * c + jx;
                    double wa = ((b.x - px) * (c3.z - pz) - (c3.x - px) * (b.z - pz)) * inva; if (wa < 0.0) continue;
                    double wb = ((c3.x - px) * (a.z - pz) - (a.x - px) * (c3.z - pz)) * inva; if (wb < 0.0) continue;
                    double wc = 1.0 - wa - wb; if (wc < 0.0) continue;
                    hit(j * N + i, (float)wa, (float)wb, (float)wc);
                }
            }
        }

        // ------------------------------------------------------------------ the run
        static readonly string FcHeader = "id\tkind\tnode\tx\tz\tr\tscore\ta_gap_m\tb_over_m2\tb_step_m\tc1_stack_m\tc2_wy\tc3_close\td_ends\te1_cycle\te2_cut\te3_double\tf1_surf_m\tf2_grain_m\tg_raised_m2\th_seam_m\ti_bleed_m\ttris\tpieces\twhere\tisl_n\tisl_m2\tmed_m2\twalk_m2\tarrows\tisl_at\n";

        public static void RunFaultCensus()
        {
            if (FcEnv("PSX_FC_CURBS") == "1") CityMeshes.lotCurbLog = new List<(int lot, int piece, Vector2 at, float len, int why)>();
            if (FcEnv("PSX_FC_WHY") == "1") CityMeshes.groupWhy = new List<(int edge, bool fwd, float s, string why, float a, float b)>();
            // (ROADS-1B) PSX_FC_AB=1: OLD (PSX_CITY_ONEPAVE off) then NEW (on) in one editor, the same tool and places
            int code;
            if (FcEnv("PSX_FC_AB") == "1")
            {
                bool was = CityMeshes.OnePaveOn;
                CityMeshes.OnePaveOn = false; CityMeshes.OnePaveReset(); code = FcCensusOnce("OLD");
                CityMeshes.OnePaveOn = true; CityMeshes.OnePaveReset(); code |= FcCensusOnce("NEW");
                CityMeshes.OnePaveOn = was; CityMeshes.OnePaveReset();
            }
            else if (FcEnv("PSX_FC_AB") == "linefix")
            {
                // (LINEFIX-1221) PSX_FC_AB=linefix: OLD (PSX_CITY_LINEFIX off) then NEW (on) in one editor
                bool was = CityMeshes.LineFixOn;
                CityMeshes.LineFixOn = false; CityMeshes.OnePaveReset(); code = FcCensusOnce("OLD");
                CityMeshes.LineFixOn = true; CityMeshes.OnePaveReset(); code |= FcCensusOnce("NEW");
                CityMeshes.LineFixOn = was; CityMeshes.OnePaveReset();
            }
            else if (FcEnv("PSX_FC_AB") == "surveypatch")   // (PATCH-1) OLD = PSX_CITY_SURVEYPATCH off, NEW = on
            {
                bool was = CityMeshes.SurveyPatchOn;
                CityMeshes.SurveyPatchOn = false; CityMeshes.OnePaveReset(); code = FcCensusOnce("OLD");
                CityMeshes.SurveyPatchOn = true; CityMeshes.OnePaveReset(); code |= FcCensusOnce("NEW");
                CityMeshes.SurveyPatchOn = was; CityMeshes.OnePaveReset();
            }
            else code = FcCensusOnce(null);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static int FcCensusOnce(string tagOverride)
        {
            int code = 0; var inv = CultureInfo.InvariantCulture; var log = new StringBuilder();
            fcLapReads = fcKerbReasons = fcMedianCells = 0; fcTriSum = fcCacheBytes = 0; fcCacheFail = 0; long yard0 = CityMeshes.OpYardKeptTris;
            string dir = FcEnv("PSX_FC_DIR") ?? "fc", tag = tagOverride ?? FcEnv("PSX_FC_TAG") ?? "RUN", part = FcEnv("PSX_FC_PART");
            string sfx = part != null ? "_p" + part.Replace("/", "of") : "";
            Directory.CreateDirectory(dir);
            var go = new GameObject("~cityFC"); var clock = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures();
                var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll();
                var trims = world.NodeTrims; var noBld = new Dictionary<long, List<CityBuildings.B>>();
                fcTrims = trims;
                var places = FcPlaces(map); float T = CityMeshes.TileSize;
                // (ROADS-1C) PSX_FC_JCHECK = "old.tsv|new.tsv": the joints with f2 (grain) in NEW and not in OLD - is one of the
                // two roads at the node a deck / concrete and the other not (a real asphalt-to-concrete joint), or not?
                string jc = FcEnv("PSX_FC_JCHECK");
                if (jc != null)
                {
                    var two = jc.Split('|', ';'); var byId = places.ToDictionary(p => p.id);
                    Dictionary<string, float> F2(string path) { var d = new Dictionary<string, float>(); foreach (var ln in File.ReadAllLines(path).Skip(1)) { var c = ln.Split('\t'); if (c.Length > 18 && c[1] == "joint") d[c[0]] = float.Parse(c[18], inv); } return d; }
                    var fo = F2(two[0]); var fn = F2(two[1]); int nNew = 0, conc = 0, deck = 0, neither = 0; var sb = new StringBuilder();
                    foreach (var kv in fn)
                    {
                        if (kv.Value < 0.5f || !fo.TryGetValue(kv.Key, out float o) || o >= 0.5f || !byId.TryGetValue(kv.Key, out var pl)) continue;
                        nNew++; bool anyConc = false, anyAsph = false, anyBridge = false, anyGround = false;
                        foreach (var a in pl.arms) { var e = map.edges[a.edge]; var s = CityMeshes.SurfaceOf(e, false); bool c = s >= CityMeshes.Surface.ConcreteNew; if (c) anyConc = true; else anyAsph = true; if (e.bridge) anyBridge = true; else anyGround = true; }
                        if (anyConc && anyAsph) conc++; else if (anyBridge && anyGround) deck++; else { neither++; if (neither <= 15) sb.Append(string.Format(inv, " {0} ({1:0},{2:0})", pl.id, pl.p.x, pl.p.y)); }
                    }
                    log.AppendLine(string.Format(inv, "  JOINT CHECK: {0} joints with f2 in NEW and not in OLD: {1} where an asphalt road meets a concrete one, {2} more where a deck meets the ground, {3} neither:{4}", nNew, conc, deck, neither, sb));
                }
                log.AppendLine($"FAULT CENSUS {DateTime.Now:yyyy-MM-dd HH:mm} tag {tag}{sfx}; PSX_CITY_ONEPAVE {(CityMeshes.OnePaveOn ? "ON" : "OFF")}; PSX_CITY_LINEFIX {(CityMeshes.LineFixOn ? "ON" : "OFF")}; graph {map.graphHash:x8}; {places.Count} places: " + string.Join(", ", places.GroupBy(p => p.kind).OrderByDescending(g => g.Count()).Select(g => g.Count() + " " + g.Key)));
                if (FcEnv("PSX_FC_LIST") != null)
                {
                    var sb = new StringBuilder("id\tkind\tnode\tx\tz\tr\tarms\n");
                    foreach (var p in places) sb.Append(string.Format(inv, "{0}\t{1}\t{2}\t{3:0.0}\t{4:0.0}\t{5:0.0}\t{6}\n", p.id, p.kind, p.node, p.p.x, p.p.y, p.r, p.arms.Count));
                    File.WriteAllText(Path.Combine(dir, "fc_places_all.tsv"), sb.ToString());
                }
                int tzMin = int.MaxValue; foreach (var p in places) tzMin = Mathf.Min(tzMin, Mathf.FloorToInt(p.p.y / T));
                if (part != null)
                {
                    // (ROADS-1B) k may be a list: "1,2,3/4" = three parts in one run
                    var q = part.Split('/'); int n = int.Parse(q[1], inv); var ks = new HashSet<int>(q[0].Split(',').Select(s => int.Parse(s, inv)));
                    places.RemoveAll(p => !ks.Contains(((Mathf.FloorToInt(p.p.y / T) - tzMin) / 4) % n));
                }
                string only = FcEnv("PSX_FC_ONLY");
                if (only != null)
                {
                    var ids = new HashSet<string>(File.ReadAllLines(only).Select(l => l.Split('\t', ' ', ',')[0].Trim()).Where(s => s.Length > 0));
                    places.RemoveAll(p => !ids.Contains(p.id));
                }
                string dumpAt = FcEnv("PSX_FC_DUMP");
                if (dumpAt != null) { var q = dumpAt.Split(','); fcDumpAt = new Vector2(float.Parse(q[0], inv), float.Parse(q[1], inv)); fcDumpR = float.Parse(q[2], inv); fcDump = new StringBuilder(); }
                fcOpen = FcEnv("PSX_FC_OPEN") != null ? new StringBuilder() : null;
                string near = FcEnv("PSX_FC_NEAR");
                if (near != null)
                {
                    var q = near.Split(','); var np = new Vector2(float.Parse(q[0], inv), float.Parse(q[1], inv)); float nr = float.Parse(q[2], inv);
                    places.RemoveAll(p => (p.p - np).magnitude > nr);
                }
                places.Sort((a, b) =>
                {
                    int az = Mathf.FloorToInt(a.p.y / T), bz = Mathf.FloorToInt(b.p.y / T); if (az != bz) return az.CompareTo(bz);
                    int ax = Mathf.FloorToInt(a.p.x / T), bx = Mathf.FloorToInt(b.p.x / T); if (ax != bx) return ax.CompareTo(bx);
                    return string.CompareOrdinal(a.id, b.id);
                });
                int max = FcEnv("PSX_FC_MAX") != null ? int.Parse(FcEnv("PSX_FC_MAX"), inv) : int.MaxValue;
                if (places.Count > max) places.RemoveRange(max, places.Count - max);
                log.AppendLine($"  in this run: {places.Count} places");
                var cache = new Dictionary<long, FcTile>(); int built = 0; double buildMs = 0, judgeMs = 0; var sw = new System.Diagnostics.Stopwatch(); var swB = new System.Diagnostics.Stopwatch();
                FcTile TileAt(int tx, int tz)
                {
                    long key = ((long)tx << 32) ^ (uint)tz;
                    if (cache.TryGetValue(key, out var t)) return t;
                    swB.Restart();
                    EmBegin(tx, tz);   // (LINEFIX-4) who lays each sheet (only while rows are written)
                    var tm = CityMeshes.Build(map, trims, noBld, tx, tz);
                    EmEnd(tx, tz, tm);
                    if (tm != null)
                    {
                        t = FcRead(tm); ScRead(tm, t);
                        // (ROADS-1B) cost: the whole tile's roads mesh (= its collider) and its tile-cache record
                        if (tm.roads != null) fcTriSum += tm.roads.triangles.Length / 3;
                        try { fcCacheBytes += CityTileCache.Encode(tm).Length; } catch (Exception) { fcCacheFail++; }
                        foreach (var m in new[] { tm.ground, tm.roads, tm.barriers, tm.kerbs, tm.water, tm.banks, tm.buildings, tm.buildingCollider, tm.lampPosts })
                            if (m != null) UnityEngine.Object.DestroyImmediate(m);
                    }
                    cache[key] = t; built++; buildMs += swB.Elapsed.TotalMilliseconds;
                    return t;
                }
                var tsv = new StringBuilder(FcHeader); int done = 0, rowNow = int.MinValue; CityMeshes.SpMarkTrace = FcEnv("PSX_FC_LINES") != null ? new StringBuilder() : null;
                if (FcEnv("PSX_FC_AT") != null && FcEnv("PSX_FC_LINES") != null)
                {
                    // (LANES-6) the line model of a road read out every 5 m: the lines' places, the shift, the pavement's edges
                    var at = new List<LineModel.LineAt>(16);
                    foreach (var pl in places)
                    {
                        if (pl.kind != "tile border" || pl.edge < 0) continue; var e = map.edges[pl.edge]; var lay = LineModel.LayoutOf(e);
                        log.AppendLine($"LINES {pl.id} e{e.index} '{e.name}' profile {e.profile} off {e.lmOff:0.00} set {e.lsNF}|{e.lsNB} centre {e.lsCentre} turn {e.lsTurnOnly:x} flags {e.lsFlags}");
                        if (e.lmEase != null) foreach (var z in e.lmEase) log.AppendLine($"    ease side {z.side} fromA {z.fromA} shift {z.shift} relay {z.relay} aux {z.aux} widen {z.widen} centreOnly {z.centreOnly} dw {z.dw:0.00} len {z.len:0.0} d0 {z.d0:0.0} two {z.twoRole} tag {z.tag}");
                        for (float s = Mathf.Max(0f, pl.s - pl.r); s <= Mathf.Min(e.length, pl.s + pl.r); s += 5f)
                        {
                            LineModel.LinesAt(e, s, at); LineModel.Extents(e, s, out float mM, out float mP);
                            log.AppendLine($"    s {s:0} edges {-mM:0.00} {mP:0.00} shift {LineModel.ShiftAt(e, s):0.00} plan {LineModel.PlanShift(e, s):0.00} | " + string.Join(" ", at.Select(q => $"{q.lat:0.00}:{lay.kind[q.k]}")));
                        }
                        var mk = CityMeshes.MarksOf(e.index); if (mk != null) foreach (var m in mk) log.AppendLine($"    mark {m.style} k {m.k} {m.s0:0.0}-{m.s1:0.0} {m.what}");
                    }
                }
                foreach (var pl in places)
                {
                    int tz = Mathf.FloorToInt(pl.p.y / T);
                    if (tz != rowNow)
                    {
                        rowNow = tz;
                        foreach (long key in cache.Keys.ToList()) if ((int)(uint)(key & 0xffffffff) < tz - 1) cache.Remove(key);
                        EmDropBelow(tz);
                    }
                    FcRes r;
                    try { sw.Restart(); r = FcAnalyze(map, pl, TileAt); }
                    catch (Exception ex) { log.AppendLine($"  {pl.id}: FAILED {ex.GetType().Name} {ex.Message}" + string.Join(" |", (ex.StackTrace ?? "").Split('\n').Take(6))); r = new FcRes(); }
                    judgeMs += sw.Elapsed.TotalMilliseconds;
                    tsv.Append(string.Format(inv, "{0}\t{1}\t{2}\t{3:0.0}\t{4:0.0}\t{5:0.0}\t{6:0.00}\t{7:0.00}\t{8:0.000}\t{9:0.00}\t{10:0.00}\t{11}\t{12}\t{13}\t{14}\t{15}\t{16}\t{17:0.00}\t{18:0.00}\t{19:0.000}\t{20:0.00}\t{24:0.00}\t{21}\t{22}\t{23}\t{25}\t{26:0.0}\t{27:0.0}\t{28:0.0}\t{29}\t{30}\n",
                        pl.id, pl.kind, pl.node, pl.p.x, pl.p.y, pl.r, r.Score, r.gapM, r.overM2, r.stepM, r.c1M, r.c2, r.c3, r.d, r.e1, r.e2, r.e3, r.f1M, r.f2M, r.raisedM2, r.seamM, r.tris, r.comps, r.at.ToString().Trim(), r.bleedM, r.islN, r.islM2, r.medM2, r.walkM2, r.arrows, r.islAt.ToString().Trim()));
                    if (++done % 500 == 0)
                    {
                        Debug.Log($"[FC] {done} of {places.Count} places, {built} tiles, {clock.Elapsed.TotalSeconds:0} s");
                        File.WriteAllText(Path.Combine(dir, "fc_" + tag + sfx + ".tsv"), tsv.ToString());
                    }
                }
                File.WriteAllText(Path.Combine(dir, "fc_" + tag + sfx + ".tsv"), tsv.ToString());
                log.AppendLine(string.Format(inv, "  {0} places judged, {1} tiles built ({2:0} s building, {3:0} s judging; whole pass judged {4:0.0} ms a place), total {5:0} s", done, built, buildMs / 1000.0, (judgeMs - buildMs) / 1000.0, done > 0 ? (judgeMs - buildMs) / done : 0.0, clock.Elapsed.TotalSeconds));
                foreach (var kv in fcTex.OrderBy(k => k.Key)) if (kv.Value.white + kv.Value.yellow > 0 || kv.Value.w > 1) log.AppendLine($"  slot {kv.Key}: texture {kv.Value.w}x{kv.Value.h}, {kv.Value.white} white and {kv.Value.yellow} yellow texels");
                log.AppendLine(string.Format(inv, "  the seam weld (PSX_CITY_ONEPAVE): {0} tiles, {1} vertices moved onto another, {2} triangles split, {3} vertices added, {4:0.0} ms a tile", CityMeshes.OpTiles, CityMeshes.OpTotalSnapped, CityMeshes.OpTotalSplits, CityMeshes.OpTotalNewVerts, CityMeshes.OpTiles > 0 ? CityMeshes.OpTotalMs / CityMeshes.OpTiles : 0.0) + string.Format(inv, "; clipped-branch spans in their host's surface {0}, sections of a clipped two-way branch left unpainted {1}", CityMeshes.OpBranchSpans, CityMeshes.OpBranchNoLines));
                log.AppendLine(string.Format(inv, "  (LINEFIX) pavement bands mapped clear of paint {0}, identity runs held clear {1} (since the editor started); edges whose asphalt age the joint rule changed {2}; edges the marking-run rule paints {3}, leaves unpainted {4}; strips given the widest band {5}; identity-run ends cut off a paint column {6}; country-section edge lines kept {7}; spans whose edge line runs on to the curb {8}; (LINEFIX4 {9}) rows of the next tile read {10}, open edges drawn to a corner facing them {11}, paving not laid twice {12}, slots between two sheets filled {13} ({14:0.0} m2)", CityMeshes.LineFixBands, CityMeshes.LineFixIdent, CityMeshes.LineFixAgeEdges, CityMeshes.LineFixMarkOn1, CityMeshes.LineFixMarkOff1, CityMeshes.LineFixWide, CityMeshes.LineFixIdentEnds, CityMeshes.LineFixRuralEdges, CityMeshes.LineFixCurbStart, CityMeshes.LineFix4On ? "ON" : "off", CityMeshes.LineFixGhosts, CityMeshes.LineFixZips, CityMeshes.LineFixDotTwice, CityMeshes.LineFixFills, CityMeshes.LineFixFillM2));
                if (fcOpen != null) File.WriteAllText(Path.Combine(dir, "fc_open_" + tag + sfx + ".txt"), fcOpen.ToString());
                if (fcDump != null) File.WriteAllText(Path.Combine(dir, "fc_dump_" + tag + sfx + ".txt"), fcDump.ToString());
            {
                var bsb = new StringBuilder("bleed cells by slot\n"); foreach (var kv in fcBleedSlot.OrderByDescending(k => k.Value)) bsb.Append(kv.Key).Append('\t').Append(FcSlotLabel(kv.Key)).Append('\t').Append(kv.Value).Append('\n');
                bsb.Append("f1 cell borders by slot pair\n"); foreach (var kv in fcF1Pair.OrderByDescending(k => k.Value).Take(30)) bsb.Append(FcSlotLabel((int)(kv.Key >> 32))).Append(" | ").Append(FcSlotLabel((int)(kv.Key & 0xffffffff))).Append('\t').Append(kv.Value).Append('\n');
                if (CityMeshes.SpMarkTrace != null) { File.WriteAllText(Path.Combine(dir, "fc_marks_" + tag + sfx + ".txt"), CityMeshes.SpMarkTrace.ToString()); CityMeshes.SpMarkTrace = null; }
                File.WriteAllText(Path.Combine(dir, "fc_slots_" + tag + sfx + ".txt"), bsb.ToString()); fcBleedSlot.Clear(); fcF1Pair.Clear();
                if (fcBleedDump != null) { File.WriteAllText(Path.Combine(dir, "fc_bleed_" + tag + sfx + ".tsv"), fcBleedDump.ToString()); fcBleedDump.Clear(); }
            }
                log.AppendLine(string.Format(inv, "  (ROADS-1B reading) open-edge samples read as a lap, not a seam: {0}; line ends whose reason is a kerb beginning beside them: {1}; raised cells excused as a median between twin carriageways: {2}; rail-yard cut: junction-slab triangles kept inside the roads' plan: {3}",
                    fcLapReads, fcKerbReasons, fcMedianCells, CityMeshes.OpYardKeptTris - yard0));
                log.AppendLine(string.Format(inv, "  cost: {1} tiles built: roads mesh (render + collider) {0} triangles, tile-cache records {2:0.0} MB ({3} not encoded)", fcTriSum, built, fcCacheBytes / 1048576.0, fcCacheFail));
                log.AppendLine("  rail yards met (x z kept-triangles): " + string.Join(" | ", CityMeshes.OpYardSpots.Select(v => string.Format(inv, "{0:0} {1:0} {2:0}", v.x, v.y, v.z))));
                log.AppendLine("  level crossings met (x z): " + string.Join(" | ", CityMeshes.OpCrossSpots.Select(v => string.Format(inv, "{0:0} {1:0}", v.x, v.y))));
                log.AppendLine("  " + CityMeshes.RaStitchReport());
                log.AppendLine(FcArrowsOfCity(map, Path.Combine(dir, "fc_arrows_" + tag + sfx + ".tsv")));
                if (CityMeshes.lotCurbLog != null) FcLotCurbs(Path.Combine(dir, "fc_lotcurbs_" + tag + sfx + ".tsv"));
                ScWrite(dir, tag + sfx, log); log.AppendLine("FC OK");
            }
            catch (Exception ex) { log.AppendLine("FC FAILED " + ex); Debug.LogException(ex); code = 1; }
            finally { UnityEngine.Object.DestroyImmediate(go); }
            File.WriteAllText(Path.Combine(dir, "fc_" + tag + sfx + ".txt"), log.ToString());
            Debug.Log("[FC]\n" + log);
            return code;
        }
        static long fcTriSum, fcCacheBytes; static int fcCacheFail;

        // ------------------------------------------------------------------ the fixed sample's pictures
        public static void RunFaultShots()
        {
            int code = 0; var inv = CultureInfo.InvariantCulture; var log = new StringBuilder();
            string dir = FcEnv("PSX_FC_DIR") ?? "fc", tag = FcEnv("PSX_FC_TAG") ?? "RUN", sample = FcEnv("PSX_FC_SAMPLE");
            Directory.CreateDirectory(dir);
            var go = new GameObject("~cityFCshots"); GameObject sunGo = null;
            bool was = CityMeshes.OnePaveOn, wasJo = CityMeshes.JOutlineOn, wasLf = CityMeshes.LineFixOn; bool abJo = FcEnv("PSX_FC_AB") == "joutline", abLf = FcEnv("PSX_FC_AB") == "linefix";   // (ROADS-2) PSX_FC_AB=joutline: A/B of PSX_CITY_JOUTLINE
            try
            {
                var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures();
                // (LINEFIX-1221) PSX_FC_HD=1: the PC picture (the HD sets imported as the PC build does, the road base and its paint
                // mask on the city's road materials), stamped after every ring is built
                bool hd = FcEnv("PSX_FC_HD") == "1";
                // (LINEFIX-4; PC LOOK) the PC tier: HD road sets, the PC profile and content, 1920x1080 (PSX_FC_SIZE=1280x720: the old size)
                int shW = 1280, shH = 720; { var sz = (FcEnv("PSX_FC_SIZE") ?? (hd ? "1920x1080" : "1280x720")).Split('x'); shW = int.Parse(sz[0], inv); shH = int.Parse(sz[1], inv); }
                if (hd)
                {
                    Environment.SetEnvironmentVariable("PSX_PROFILE", "PC"); Environment.SetEnvironmentVariable("PSX_PC_CONTENT", "1");
                    Environment.SetEnvironmentVariable("PSX_HD", "1"); TexturePrefs.Enhanced = true;
                    string herr = TextureHDTool.Import(out int hsets); TextureHD.ResetMap();
                    log.AppendLine("HD import: " + (herr ?? hsets + " sets"));
                }
                var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll();
                var byId = FcPlaces(map).ToDictionary(p => p.id);
                var want = new List<FcPlace>();
                foreach (var ln in File.ReadAllLines(sample)) { string id = ln.Split('\t', ' ', ',')[0].Trim(); if (byId.TryGetValue(id, out var p)) want.Add(p); }
                // (ROADS-1B) "@name x z r": a plan view only, anywhere (rail yards, level crossings)
                foreach (var ln in File.ReadAllLines(sample)) { if (!ln.StartsWith("@")) continue; var q = ln.Substring(1).Split(new[] { '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries); var pp = new FcPlace { id = q[0], kind = "plan", p = new Vector2(float.Parse(q[1], inv), float.Parse(q[2], inv)), r = float.Parse(q[3], inv) }; pp.y = map.NearestRoadPoint(pp.p, 300f, false, out int ye, out float ys, out _) ? map.edges[ye].YAt(ys) : 220f; want.Add(pp); }
                var nightIds = new HashSet<string>((FcEnv("PSX_FC_NIGHT") ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
                bool ab = FcEnv("PSX_FC_AB") != null;
                var states = ab ? new[] { true, false } : new[] { was };
                // every noon frame of both states first, the night frames after (the night's lamps and globals stay set)
                for (int pass = 0; pass < (FcEnv("PSX_FC_RAIN") == "1" ? 3 : 2); pass++)   // (ROADS-1B) pass 2: the night frames again in RAIN (PSX_FC_RAIN=1: wetness, the patch mask, standing water)
                {
                if (pass >= 1 && nightIds.Count == 0) break;
                if (pass == 2 && sunGo != null) { var g2 = sunGo.GetComponent<PSXGlobals>(); g2.wetness = 1f; g2.wetPatchOn = 1f; g2.wetWater = 1f; g2.wetDamp = 1f; g2.Apply(); }
                foreach (bool on in states)
                {
                    if (ab) { if (abLf) CityMeshes.LineFixOn = on; else if (abJo) CityMeshes.JOutlineOn = on; else CityMeshes.OnePaveOn = on; CityMeshes.OnePaveReset(); }
                    string st = ab ? (on ? "_new" : "_old") : "";
                    {
                        if (pass == 1 && sunGo == null)
                        {
                            sunGo = new GameObject("~fcSun"); var sun = sunGo.AddComponent<Light>(); sun.type = LightType.Directional;
                            var globals = sunGo.AddComponent<PSXGlobals>(); globals.sun = sun; TimeOfDay.Apply(TimeOfDay.Night, sun); globals.Apply(); nightSky = globals.fogColor;
                        }
                        else if (pass == 0) Noon();
                        foreach (var pl in want)
                        {
                            if (pass >= 1 && !nightIds.Contains(pl.id)) continue;
                            // the eye: on the widest arm (the through road first), 22 m before the place, in the lane that drives to it
                            if (pl.arms.Count == 0) { if (pass == 0) { world.EnsureRing(new Vector3(pl.p.x, 0f, pl.p.y), 1); Shoot(dir, pl.id + st + "_top", new Vector3(pl.p.x, pl.y + 150f, pl.p.y), Quaternion.Euler(90f, 0f, 0f), pl.r, shW, shH); if (map.NearestRoadPoint(pl.p, 30f, false, out int pe, out float ps, out _)) { var ee = map.edges[pe]; float es = ps > 20f ? ps - 20f : Mathf.Min(ee.length, ps + 20f); var ep2 = ee.PointAt(es); var eye2 = new Vector3(ep2.x, ee.YAt(es) + 1.15f, ep2.y); var look2 = new Vector3(pl.p.x, ee.YAt(ps) + 0.1f, pl.p.y); Shoot(dir, pl.id + st + "_eye", eye2, Quaternion.LookRotation(look2 - eye2), 0f, shW, shH); } world.DropAll(); } continue; }   // (ROADS-1C) and a driver's eye 20 m back along the road
                            FcArm arm = null; foreach (var a in pl.arms) if (arm == null || (a.through && !arm.through) || (a.through == arm.through && a.half > arm.half + 0.01f)) arm = a;
                            var e = map.edges[arm.edge]; float sAt, back;
                            if (pl.node >= 0) { back = Mathf.Min(22f, e.length - 1f); sAt = arm.fromA ? back : e.length - back; }
                            else { back = 15f; sAt = Mathf.Clamp(pl.s + (arm.fromA ? back : -back), 0f, e.length); }
                            var ep = e.PointAt(sAt); var toward = (pl.p - ep).sqrMagnitude > 1e-4f ? (pl.p - ep).normalized : -arm.dir;
                            var right = new Vector2(toward.y, -toward.x);
                            ep += right * (e.oneway ? 0f : arm.half * 0.45f);
                            var eye = new Vector3(ep.x, e.YAt(sAt) + 1.15f, ep.y); var look = new Vector3(pl.p.x, pl.y + 0.2f, pl.p.y);
                            world.EnsureRing(new Vector3(pl.p.x, 0f, pl.p.y), 1);
                            if (hd) log.AppendLine("  HD stamped " + PSXTexDecode.StampAll() + " materials, HD live " + TextureHD.Applied);
                            if (pass >= 1) { NightGlow.PreviewAll(true); sunGo.GetComponent<PSXGlobals>().Apply(); }
                            string stem = pl.id + st + (pass == 1 ? "_night" : pass == 2 ? "_rain" : "");
                            Shoot(dir, stem + "_eye", eye, Quaternion.LookRotation(look - eye), 0f, shW, shH);
                            if (pass == 0) Shoot(dir, stem + "_top", new Vector3(pl.p.x, pl.y + 150f, pl.p.y), Quaternion.Euler(90f, 0f, 0f), pl.r * 1.05f, shW, shH);
                            world.DropAll();
                            if (on == states[0] && pass == 0) log.AppendLine(string.Format(inv, "{0}\t{1}\t{2:0.0}\t{3:0.0}\t{4:0.0}\teye {5:0.0},{6:0.00},{7:0.0}\t{8}", pl.id, pl.kind, pl.p.x, pl.p.y, pl.r, eye.x, eye.y, eye.z, e.name));
                        }
                    }
                }
                if (pass == (FcEnv("PSX_FC_RAIN") == "1" ? 2 : 1)) { NightGlow.PreviewAll(false); nightSky = null; UnityEngine.Object.DestroyImmediate(sunGo); sunGo = null; }
                }
                log.AppendLine("FCSHOTS OK");
            }
            catch (Exception ex) { log.AppendLine("FCSHOTS FAILED " + ex); Debug.LogException(ex); code = 1; }
            finally
            {
                nightSky = null; if (sunGo != null) UnityEngine.Object.DestroyImmediate(sunGo);
                if (CityMeshes.OnePaveOn != was || CityMeshes.JOutlineOn != wasJo || CityMeshes.LineFixOn != wasLf) { CityMeshes.OnePaveOn = was; CityMeshes.JOutlineOn = wasJo; CityMeshes.LineFixOn = wasLf; CityMeshes.OnePaveReset(); }
                UnityEngine.Object.DestroyImmediate(go);
            }
            File.WriteAllText(Path.Combine(dir, "fcshots_" + tag + ".txt"), log.ToString());
            Debug.Log("[FCSHOTS]\n" + log);
            if (Application.isBatchMode && !fcNoExit) EditorApplication.Exit(code);
        }
    }
}
