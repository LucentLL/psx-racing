using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PSXRacing.City;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (MEDIANS-1222, the owner's yellow squares on slide 20 of PC136) THE KERB RETURN CENSUS: every free side of every junction on the
    /// ground, read off the built tile.
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunCornerCensus
    ///     PSX_MC_DIR (out), PSX_MC_TAG, PSX_MC_PART=k/n (tile rows in stripes of three), PSX_MC_NEAR=x,z,r
    /// Every half metre along the pavement's edge from one arm to the next (the side the builder itself reports) the land beside it is
    /// read every 0.1 m out to 3 m:
    ///   NOKERB  no kerb (nothing 0.08 m or more over the pavement within 0.45 m) though the arm's own side at one end has one
    ///   TORN    the kind of land 0.6 m out changes back and forth along the side (each change past the first)
    ///   HOLE    nothing within 0.3 m under the pavement's level somewhere in the first 1.5 m
    ///   ONROAD  land, kerb or paving standing on the pavement 0.3 to 1.5 m in from the edge
    /// Out: kc_TAG[_pK].tsv (a row a side) and .txt (sums, and by the builder's own reason).
    /// </summary>
    public static partial class CityRefSpots
    {
        static readonly string[] KcWhy = { "walked", "shape", "arm without a walk", "narrow", "acute", "strip turns back", "P", "pavement in it", "kerb in a lane", "median" };

        /// <summary>The corner census' sums, fed tile by tile (RunCornerCensus alone, or RunMedianCensus on the tiles it builds anyway).</summary>
        sealed class KcAcc
        {
            public readonly List<CityMeshes.KrRec> recs = new List<CityMeshes.KrRec>(); public CityMap map; public Vector3 near;
            readonly List<(float score, string line)> tsv = new List<(float score, string line)>(); readonly SortedDictionary<int, (int n, int bad, float nokerb, int torn, float hole, float onroad)> byWhy = new SortedDictionary<int, (int n, int bad, float nokerb, int torn, float hole, float onroad)>(); readonly HashSet<long> done = new HashSet<long>();
            float mAll = 0f, mNo = 0f, mHole = 0f, mOn = 0f; int nTorn = 0, nAll = 0, nBad = 0, nBig = 0;
            readonly StringBuilder all = new StringBuilder();
            public string Now => $"{nAll} sides, {nBad} bad";
            public void Tile(McTile t)
            {
                var inv = CultureInfo.InvariantCulture; float T = CityMeshes.TileSize;
                    foreach (var r in recs)
                    {
                        if (near.z > 0f && (map.nodes[r.node] - new Vector2(near.x, near.y)).magnitude > near.z) continue;
                        if (r.why == 20 && r.kind == 0) continue;   // (a fan on a structure has its rails)
                        if (!done.Add(((long)r.node << 32) ^ ((long)r.e0 << 16) ^ r.e1 ^ ((long)(r.s0 + 2) << 60))) continue;
                        float len = 0f; for (int i = 1; i < r.pts.Length; i++) len += Vector2.Distance(new Vector2(r.pts[i - 1].x, r.pts[i - 1].z), new Vector2(r.pts[i].x, r.pts[i].z)); if (len < 1f || len > 150f) continue;
                        int st = 0, no = 0, hole = 0, on = 0, flips = 0; short last = 0; var sb = new StringBuilder(); bool endK = KcArmKerb(map, t, r.e0, r.s0, r.node) | KcArmKerb(map, t, r.e1, r.s1, r.node);
                        for (int i = 1; i < r.pts.Length; i++)
                        {
                            Vector3 a = r.pts[i - 1], b = r.pts[i]; var d = new Vector2(b.x - a.x, b.z - a.z); float L = d.magnitude; if (L < 0.05f) continue; d /= L; var o = new Vector2(d.y, -d.x); int k = Mathf.Max(1, Mathf.RoundToInt(L / 0.5f));
                            for (int q = 0; q < k; q++)
                            {
                                var p = Vector3.Lerp(a, b, (q + 0.5f) / k); bool kerb = false, hol = false, onr = false, known = true; short cls = 0; bool raised = false;
                                for (int c = -12; c <= 15; c++)
                                {
                                    float dd = c * 0.1f + 0.05f; if (c < 0 && c > -3) continue; float x = p.x + o.x * dd, z = p.z + o.y * dd; float lx = x - t.o.x, lz = z - t.o.z; if (lx < 0f || lz < 0f || lx >= T || lz >= T) { known = false; break; }
                                    bool has = McTop(t, x, z, p.y - 0.8f, p.y + 1.2f, out float y, out var tri); float h = has ? y - p.y : -9f;
                                    if (c < 0) { if (has && tri.cls != McAsphalt && h > -0.03f) onr = true; continue; }
                                    if (h < -0.3f) hol = true; if (c <= 4 && h > 0.08f) kerb = true; if (c == 6) { cls = has ? tri.cls == McWalk || tri.cls == McPaved || tri.cls == McConc ? McWalk : tri.cls : (short)0; raised = h > 0.08f; }
                                }
                                if (!known) continue; st++; bool asph = cls == McAsphalt; if (!kerb && !asph) no++; if (hol) hole++; if (onr) on++;
                                if (st > 1 && cls != last) flips++; last = cls; sb.Append(hol ? '!' : asph ? '-' : cls == McGrass ? (kerb ? 'G' : 'g') : (kerb ? 'W' : 'w'));
                            }
                        }
                        if (st < 2) continue; float mk = len / st; int torn = Mathf.Max(0, flips - 1); float nokerb = endK ? no * mk : 0f; nAll++; mAll += len; mNo += nokerb; mHole += hole * mk; mOn += on * mk; nTorn += torn;
                        float score = nokerb + 3f * torn + 2f * hole * mk + 4f * on * mk; bool bad = nokerb > 1f || torn > 0 || hole * mk > 0.6f || on * mk > 0.6f; if (bad) nBad++; if (score >= 10f) nBig++;
                        int w = r.kind != 0 ? 0 : r.why; byWhy.TryGetValue(w, out var g); g.n++; if (bad) g.bad++; g.nokerb += nokerb; g.torn += torn; g.hole += hole * mk; g.onroad += on * mk; byWhy[w] = g;
                        var pm = r.pts[r.pts.Length / 2]; if (r.pts.Length == 2) pm = 0.5f * (r.pts[0] + r.pts[1]);
                        if (FcEnv("PSX_MC_DUMP") == "1") all.Append(string.Format(inv, "n{0} e{1} e{2} kind {3} why {4} at {5:0.0},{6:0.0} len {7:0.0} score {8:0.0} read {9} | {10} pts {11}\n", r.node, r.e0, r.e1, r.kind, r.why, pm.x, pm.z, len, score, sb, r.note, string.Join(" ", r.pts.Take(24).Select(q => string.Format(inv, "{0:0.0},{1:0.0},{2:0.00}", q.x, q.z, q.y)))));
                        if (bad) tsv.Add((score, string.Format(inv, "{0:0.0}\tn{1}\te{2}\te{3}\t{4}\t{5}\t{6}\t{7}\t{8:0.0}\t{9:0.0}\t{10:0.0}\t{11}\t{12:0.0}\t{13:0.0}\t{14:0.0}\t{15}\t{16}", score, r.node, r.e0, r.e1, r.kind, w < KcWhy.Length ? KcWhy[w] : w == 21 ? "cluster" : w == 22 ? "bulb" : "deck", r.walk0 ? 1 : 0, r.walk1 ? 1 : 0, pm.x, pm.z, len, torn, nokerb, hole * mk, on * mk, sb, r.e0 >= 0 ? map.edges[r.e0].name + " / " + (r.e1 >= 0 ? map.edges[r.e1].name : "") : "")));
                    }
                recs.Clear();
            }
            public string Write(string dir, string tag, string sfx, int built, double seconds)
            {
                var inv = CultureInfo.InvariantCulture;
                if (all.Length > 0) File.WriteAllText(Path.Combine(dir, $"kc_{tag}{sfx}_all.txt"), all.ToString());
                File.WriteAllText(Path.Combine(dir, $"kc_{tag}{sfx}.tsv"), "score\tnode\te0\te1\tkind\twhy\twalk0\twalk1\tx\tz\tlen\ttorn\tnokerb_m\thole_m\tonroad_m\tread\troads\n" + string.Join("\n", tsv.OrderByDescending(q => q.score).Select(q => q.line)) + "\n");
                var s = new StringBuilder(); s.Append(string.Format(inv, "KERB RETURN CENSUS {0} {1}\nsides read\t{2} ({3:0} m)\nbad\t{4}\nscore 10 and more\t{5}\nno kerb m\t{6:0}\ntorn\t{7}\nhole m\t{8:0}\non the road m\t{9:0}\ntiles {10}, {11:0} s\nby the builder's reason: reason, sides, bad, no kerb m, torn, hole m, on road m\n", tag, DateTime.Now.ToString("yyyy-MM-dd HH:mm"), nAll, mAll, nBad, nBig, mNo, nTorn, mHole, mOn, built, seconds));
                foreach (var kv in byWhy) s.Append(string.Format(inv, "  {0}\t{1}\t{2}\t{3:0}\t{4}\t{5:0}\t{6:0}\n", kv.Key < KcWhy.Length ? KcWhy[kv.Key] : kv.Key == 21 ? "cluster" : kv.Key == 22 ? "bulb" : "deck", kv.Value.n, kv.Value.bad, kv.Value.nokerb, kv.Value.torn, kv.Value.hole, kv.Value.onroad));
                File.WriteAllText(Path.Combine(dir, $"kc_{tag}{sfx}.txt"), s.ToString()); return s.ToString();
            }
        }

        static HashSet<(int tz, int tx)> KcTiles(CityMap map, Vector3 near, int pk, int pn)
        {
            var tiles = new HashSet<(int tz, int tx)>(); float T = CityMeshes.TileSize;
            for (int n = 0; n < map.nodes.Length; n++)
            {
                if (map.nodeEdges[n] == null || map.nodeEdges[n].Count < 3) continue; var p = map.nodes[n]; if (near.z > 0f && (p - new Vector2(near.x, near.y)).magnitude > near.z) continue;
                int tz = Mathf.FloorToInt(p.y / T), tx = Mathf.FloorToInt(p.x / T); if (((tz / 3) % pn + pn) % pn != pk) continue; tiles.Add((tz, tx));
            }
            return tiles;
        }
        static void McDrop(CityMeshes.TileMeshes tm)
        {
            foreach (var m in new[] { tm.ground, tm.roads, tm.barriers, tm.kerbs, tm.water, tm.banks, tm.buildings, tm.buildingCollider, tm.lampPosts, tm.guardrails, tm.structure, tm.medianPlants, tm.noiseWalls, tm.rail }) if (m != null) UnityEngine.Object.DestroyImmediate(m);
        }

        /// <summary>Tools: what the walk plan says of the edges in PSX_KR_EDGES=e,e,e: their trims, and per side the walk's width along them.</summary>
        static void WalkProbe(CityMap map, CityMeshes.Trims tr, string dir)
        {
            var list = FcEnv("PSX_KR_EDGES"); if (list == null) return; var sb = new StringBuilder();
            foreach (var q in list.Split(','))
            {
                var e = map.edges[int.Parse(q)]; sb.Append($"e{e.index} {e.name} n{e.a} ({map.nodes[e.a].x:0.0},{map.nodes[e.a].y:0.0}) -> n{e.b} ({map.nodes[e.b].x:0.0},{map.nodes[e.b].y:0.0}) len {e.length:0.0} atA {tr.atA[e.index]:0.0} atB {tr.atB[e.index]:0.0} cls {e.cls} rural {CityMeshes.SurveyRuralForTools(map, e)}");
                for (int side = -1; side <= 1; side += 2) { sb.Append($" | side {side}:"); for (float s = 0f; s <= e.length + 0.01f; s += Mathf.Max(1.5f, e.length / 12f)) sb.Append($" {CityMeshes.PlannedWalkW(map, e, side, s):0.0}"); }
                sb.Append('\n');
            }
            // PSX_KR_AT=x,z;x,z: a plan of 30 m round each point, half a metre a letter: A an apron's quad, L a lot's asphalt, B both
            foreach (var at in (FcEnv("PSX_KR_AT") ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var v = at.Split(','); var c = new Vector2(float.Parse(v[0], CultureInfo.InvariantCulture), float.Parse(v[1], CultureInfo.InvariantCulture)); int en = CityMeshes.LotEntranceNear(map, c, out float far);
                sb.Append($"at {c}: nearest entrance {en} at {far:0.0} m"); if (en >= 0) { CityMeshes.LotEntranceFrame(map, en, out var m, out var nn, out var tt); int lot = CityMeshes.LotOfEntrance(map, en, out float gap); sb.Append($", e{map.lotEntrances[en].edge} s {map.lotEntrances[en].s:0.0} side {map.lotEntrances[en].side} half {map.lotEntrances[en].half:0.0}, mouth {m}, in {nn}, lot {lot} from {gap:0.0} m"); } sb.Append('\n');
                for (int z = 30; z >= -30; z--) { for (int x = -30; x <= 30; x++) { var q = c + new Vector2(x, z) * 0.5f; bool a = CityMeshes.ApronAtForTools(map, q.x, q.y), l = CityMeshes.LotPavedForTools(map, q) >= 0; sb.Append(a ? l ? 'B' : 'A' : l ? 'L' : '.'); } sb.Append('\n'); }
            }
            File.WriteAllText(Path.Combine(dir, "walkprobe.txt"), sb.ToString());
        }

        public static void RunCornerCensus()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0; string dir = FcEnv("PSX_MC_DIR") ?? "Screenshots/City/medians", tag = FcEnv("PSX_MC_TAG") ?? "x"; Directory.CreateDirectory(dir);
            var go = new GameObject("~corners"); var acc = new KcAcc(); CityMeshes.KrTrace = r => acc.recs.Add(r);
            try
            {
                var map = CityMap.Get(); var world = go.AddComponent<CityWorld>(); world.EnsureRing(new Vector3(0f, 0f, 0f), 0); world.DropAll(); var trims = world.NodeTrims; var noBld = new Dictionary<long, List<CityBuildings.B>>();  WalkProbe(map, trims, dir);
                string part = FcEnv("PSX_MC_PART"); int pk = 0, pn = 1; if (part != null) { var q = part.Split('/'); pk = int.Parse(q[0]); pn = int.Parse(q[1]); }
                Vector3 near = Vector3.zero; if (FcEnv("PSX_MC_NEAR") != null) { var q = FcEnv("PSX_MC_NEAR").Split(','); near = new Vector3(float.Parse(q[0], inv), float.Parse(q[1], inv), float.Parse(q[2], inv)); }
                acc.map = map; acc.near = near; var tiles = KcTiles(map, near, pk, pn);
                var clock = System.Diagnostics.Stopwatch.StartNew(); int built = 0;
                foreach (var (tz, tx) in tiles.OrderBy(t => t.tz).ThenBy(t => t.tx))
                {
                    acc.recs.Clear(); var tm = CityMeshes.Build(map, trims, noBld, tx, tz); built++; if (tm == null) continue; var t = McRead(tm); McDrop(tm);
                    if (built % 25 == 0) Debug.Log($"[KC] {built} of {tiles.Count} tiles, {acc.Now}, {clock.Elapsed.TotalSeconds:0} s");
                    acc.Tile(t);
                }
                var sum = acc.Write(dir, tag, part != null ? "_p" + pk : "", built, clock.Elapsed.TotalSeconds); Debug.Log(sum); Console.WriteLine(sum);
            }
            catch (Exception e) { Debug.LogError(e.ToString()); Console.WriteLine(e.ToString()); code = 1; }
            finally { CityMeshes.KrTrace = null; UnityEngine.Object.DestroyImmediate(go); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>Does the arm's own side have a kerb within 12 m of the junction (read off the tile)?</summary>
        static bool KcArmKerb(CityMap map, McTile t, int ei, int side, int node)
        {
            if (ei < 0) return false; var e = map.edges[ei]; float T = CityMeshes.TileSize;
            for (float d = 4f; d <= 26f; d += 2f)
            {
                if (d > e.length) break; float s = e.a == node ? d : e.length - d; var p = e.PointAt(s); var tg = e.TangentAt(s); var o = new Vector2(-tg.y, tg.x) * side; LineModel.Extents(e, s, out float em, out float ep); float w = side > 0 ? ep : em, y0 = e.YAt(s);
                for (int c = 0; c <= 5; c++) { float x = p.x + o.x * (w + 0.1f * c), z = p.y + o.y * (w + 0.1f * c); if (x - t.o.x < 0f || z - t.o.z < 0f || x - t.o.x >= T || z - t.o.z >= T) break; if (McTop(t, x, z, y0 - 0.5f, y0 + 0.6f, out float y, out var tri) && tri.cls != McAsphalt && y - y0 > 0.06f && y - y0 < 0.3f) return true; }
            }
            return false;
        }
    }
}
