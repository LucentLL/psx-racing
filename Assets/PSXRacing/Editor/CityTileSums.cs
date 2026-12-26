using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// SWITCHES OFF = THE SAME CITY (LANES-144, 12-25). One line per part of the city, each a sum over everything in it: every road's edges, lines and marks (the whole city, no tile is built), then every mesh of a
    /// fixed share of the tiles with its slots, and the signals' furniture on them. Run with two builds and compared line by line it says where they differ. Uses only what older versions of the game's code have too.
    /// PSX_TS_OUT=file, PSX_TS_PART=k/n (every n-th tile, from the k-th), PSX_TS_TILES="tx,tz;tx,tz" (these as well), PSX_TS_ROADS="e,e" (these roads' numbers in full).
    /// </summary>
    public static class CityTileSums
    {
        sealed class Sum
        {
            ulong h = 14695981039346656037UL; public int n;
            public StringBuilder tell;   // (PSX_TS_ROADS="8375,8620": every number of these roads as well)
            public void Add(int v) { unchecked { for (int i = 0; i < 4; i++) { h ^= (byte)(v >> (8 * i)); h *= 1099511628211UL; } n++; } }
            public void Add(float v) { tell?.Append(' ').Append(v.ToString("0.###", CultureInfo.InvariantCulture)); AddBits(v); }
            void AddBits(float v) => Add(BitConverter.ToInt32(BitConverter.GetBytes(v), 0));
            public void Add(Vector3 v) { Add(v.x); Add(v.y); Add(v.z); }
            public void Add(Vector2 v) { Add(v.x); Add(v.y); }
            public override string ToString() => n.ToString(CultureInfo.InvariantCulture) + " " + h.ToString("x16");
        }
        static Sum Of(Mesh m)
        {
            var s = new Sum(); foreach (var v in m.vertices) s.Add(v); foreach (var v in m.uv) s.Add(v); foreach (var c in m.colors32) s.Add(c.r | c.g << 8 | c.b << 16 | c.a << 24);
            for (int i = 0; i < m.subMeshCount; i++) { s.Add(-1 - i); foreach (int t in m.GetTriangles(i)) s.Add(t); } return s;
        }
        public static void Run()
        {
            int code = 0; string f = Environment.GetEnvironmentVariable("PSX_TS_OUT") ?? "tilesums.txt"; var inv = CultureInfo.InvariantCulture;
            try
            {
                var map = CityMap.Get(); CityMeshes.SurveyPatchOn = true; CityMeshes.OnePaveReset(); var go = new GameObject("~sums"); var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll(); var trims = world.NodeTrims; var none = new Dictionary<long, List<CityBuildings.B>>();
                using (var w = new StreamWriter(f))
                {
                    var tell = new HashSet<int>(); foreach (var x in (Environment.GetEnvironmentVariable("PSX_TS_ROADS") ?? "").Split(',')) if (int.TryParse(x, out int xi)) tell.Add(xi);
                    CityMeshes.EnsureMarks(map, trims); var at = new List<LineModel.LineAt>(16);
                    foreach (var e in map.edges)
                    {
                        if (e.a == e.b) continue; var s = new Sum(); if (tell.Contains(e.index)) s.tell = new StringBuilder(); s.Add(trims.TrimAt(e, e.a)); s.Add(trims.TrimAt(e, e.b)); s.Add(e.profile);
                        for (float q = 0f; q <= e.length; q += 5f) { s.tell?.Append("\n  at ").Append(q); LineModel.Extents(e, q, out float a, out float b); s.Add(a); s.Add(b); LineModel.LinesAt(e, q, at); foreach (var l in at) { s.Add(l.k); s.Add(l.lat); } }
                        var ms = CityMeshes.MarksOf(e.index); if (ms != null) foreach (var m in ms) { s.tell?.Append("\n  mark ").Append(m.style); s.Add(m.style); s.Add(m.s0); s.Add(m.s1); s.Add(m.k); if (m.pieces != null) foreach (var p in m.pieces) foreach (var v in p) s.Add(v); }
                        w.WriteLine("road e" + e.index + " " + s); if (s.tell != null) w.WriteLine("  numbers of e" + e.index + s.tell);
                    }
                    var cs = new Sum(); foreach (var c in CitySignals.Crosswalks(map, trims)) { cs.Add(c.edge); cs.Add(c.node); cs.Add(c.sNear); cs.Add(c.sFar); cs.Add(c.sStop); cs.Add(c.k); } w.WriteLine("crosswalks " + cs); w.Flush();
                    var kn = (Environment.GetEnvironmentVariable("PSX_TS_PART") ?? "0/1").Split('/'); int k0 = int.Parse(kn[0], inv), n0 = int.Parse(kn[1], inv); var tiles = new SortedSet<(int z, int x)>(); float T = CityMeshes.TileSize;
                    foreach (var p in map.nodes) tiles.Add((Mathf.FloorToInt(p.y / T), Mathf.FloorToInt(p.x / T))); var go2 = new List<(int z, int x)>(); int i = 0; foreach (var t in tiles) if (i++ % n0 == k0) go2.Add(t);
                    foreach (var t in (Environment.GetEnvironmentVariable("PSX_TS_TILES") ?? "").Split(';')) { var v = t.Split(','); if (v.Length == 2) go2.Add((int.Parse(v[1], inv), int.Parse(v[0], inv))); }
                    Debug.Log($"[TileSums] roads done, {go2.Count} of {tiles.Count} tiles"); var fields = typeof(CityMeshes.TileMeshes).GetFields(BindingFlags.Public | BindingFlags.Instance);
                    foreach (var (tz, tx) in go2)
                    {
                        var tm = CityMeshes.Build(map, trims, none, tx, tz); if (tm == null) { w.WriteLine($"tile {tx},{tz} none"); continue; }
                        foreach (var fi in fields)
                        {
                            if (fi.GetValue(tm) is Mesh m && m != null) w.WriteLine($"tile {tx},{tz} {fi.Name} " + Of(m));
                            else if (fi.FieldType == typeof(CityMeshes.Slot[]) && fi.GetValue(tm) is CityMeshes.Slot[] sl) { var s = new Sum(); foreach (var q in sl) s.Add((int)q); w.WriteLine($"tile {tx},{tz} {fi.Name} " + s); }
                        }
                        var st = CitySignals.Build(map, trims, none, tm, null, tx, tz); if (st.mesh != null) w.WriteLine($"tile {tx},{tz} signals " + Of(st.mesh)); var ps = new Sum(); foreach (var (foot, top) in st.poles) { ps.Add(foot); ps.Add(top); } foreach (var h in st.heads) ps.Add(h.pos); w.WriteLine($"tile {tx},{tz} poles " + ps); w.Flush();
                    }
                    w.WriteLine("done");
                }
                UnityEngine.Object.DestroyImmediate(go); Debug.Log("[TileSums] OK");
            }
            catch (Exception ex) { Debug.LogError("[TileSums] FAILED " + ex); code = 1; }
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
    }
}
