using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// HOW LARGE THE FAR BUILDINGS' MESH CAN GET (farroom144-1225, 12-25): every 512 m square of the far city made as the game
    /// makes it (City/CityProxies) and counted, for the whole of Charlotte, then every race's road driven over that table: both
    /// directions, a loop twice (a square shows within the radius and stays 400 m longer, CityProxies.StartRebuild; all of
    /// them taken as built, the most there can be). FAILS when a race's room (CityStandUp.FarNeeds and a tenth) is smaller
    /// than its need, or when a race has none: run it whenever the far buildings, the map or the races change.
    ///   PSX_FR_OUT   the text; beside it OUT.squares = "cx cz vertices indices"
    /// Reads the map only; no scene, no card (tools/citysim runs it without Unity).
    /// </summary>
    public static class FarRoomCheck
    {
        public static void Run()
        {
            string to = Environment.GetEnvironmentVariable("PSX_FR_OUT"); if (string.IsNullOrEmpty(to)) to = Path.Combine(Path.GetTempPath(), "farroom.txt");
            int code = 1;
            try { string s = Text(to + ".squares", out bool ok); File.WriteAllText(to, s); Debug.Log("[FARROOM] " + s); code = ok ? 0 : 1; }
            catch (Exception e) { File.WriteAllText(to, "FAIL " + e); Debug.LogException(e); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static string Text(string squares, out bool ok)
        {
            const BindingFlags Own = BindingFlags.Instance | BindingFlags.NonPublic;
            CityMeshes.PlayerViewForTools = true; ok = true;
            var map = CityMap.Get(); CityTracks.Register(map); var trims = CityWorld.TrimsFor(map); var lots = CityBuildings.Precompute(map);
            var root = new GameObject("FarRoomCheck"); Material plain = null; Func<CityMeshes.Slot, Material> mat = s => plain;
            // (which buildings the skyline draws, picked as it picks them; its mesh and materials are not needed)
            var pick = typeof(CitySkyline).GetNestedType("Made", BindingFlags.NonPublic); var sky = (HashSet<int>)pick.GetField("outlines").GetValue(Activator.CreateInstance(pick, map, trims));
            var far = CityProxies.Create(root.transform, map, trims, mat, sky, lots);
            var byChunk = (Dictionary<long, List<int>>)typeof(CityProxies).GetField("byChunk", Own).GetValue(far);
            var byLot = (Dictionary<long, List<CityBuildings.B>>)typeof(CityProxies).GetField("lotsByChunk", Own).GetValue(far);
            var sb = new StringBuilder(); var cells = new List<(float x, float z, int v, int i)>(); var o = new CityMeshes.ProxyOut(); long V = 0, I = 0; int n = 0;
            sb.AppendLine($"# {far.Footprints} footprints, {far.Lots} lots, {sky.Count} picked by the skyline; radius {CityProxies.RadiusM:0} m; {System.Runtime.InteropServices.Marshal.SizeOf(typeof(CityMeshes.ProxyVert))} bytes a vertex");
            foreach (var kv in byChunk)
            {
                o.Clear();
                foreach (int fi in kv.Value) CityMeshes.EmitProxy(map, trims, fi, o, default);
                if (byLot.TryGetValue(kv.Key, out var bs)) foreach (var b in bs) CityMeshes.EmitProxyLot(map, trims, b, o, default);
                int i = 0; foreach (var t in o.t) if (t != null) i += t.Count;
                int cx = (int)(kv.Key >> 24), cz = (int)((kv.Key << 40) >> 40); cells.Add((cx * CityProxies.ChunkM, cz * CityProxies.ChunkM, o.v.Count, i)); sb.AppendLine($"{cx} {cz} {o.v.Count} {i}"); V += o.v.Count; I += i; n++;
            }
            sb.AppendLine($"# {n} squares, {V} vertices, {I} indices");
            UnityEngine.Object.DestroyImmediate(root);
            File.WriteAllText(squares, sb.ToString());
            var tell = new StringBuilder($"{n} squares, {V} vertices, {I} indices in all\n");
            // every race of the catalog, every road of the map, and every race that has a file or a room (the simulator lists no folder: by name)
            var races = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var t in TrackCatalog.All) if (t.IsCityRace && !t.IsDeckRun) races.Add(t.cityRoute);
            foreach (var t in map.routes) races.Add(t.id);
            foreach (var t in CityStandUp.FarNeeds) races.Add(t.route);
            foreach (var f in Directory.GetFiles(Application.dataPath + "/PSXRacing/Resources/" + CityTracks.Folder, "*.json")) races.Add(Path.GetFileNameWithoutExtension(f));
            foreach (string id in races)
            {
                var way = Way(map, id, out bool loop); if (way == null) { ok = false; tell.AppendLine($"FAIL {id}: no such road on this map and no file"); continue; }
                Need(way, loop, cells, out int nv, out int ni);
                int k = Array.FindIndex(CityStandUp.FarNeeds, q => q.route == CheckpointFile.FileId(id));
                if (k < 0) { ok = false; tell.AppendLine($"FAIL {id}: needs {nv} and {ni}, has no room of its own"); continue; }
                var has = CityStandUp.FarNeeds[k]; int rv = has.verts + has.verts / 10, ri = has.indices + has.indices / 10; bool fits = nv <= rv && ni <= ri; ok &= fits;
                tell.AppendLine(FormattableString.Invariant($"{(fits ? "OK  " : "FAIL")} {id}: needs {nv} and {ni}, the table says {has.verts} and {has.indices}, room {rv} and {ri} = {(rv * 52L + ri * 4L) / 1048576.0:0.0} MB a mesh; as before {(Mathf.NextPowerOfTwo(nv) * 52L + Mathf.NextPowerOfTwo(ni) * 4L) / 1048576.0:0.0} MB"));
            }
            tell.AppendLine(ok ? "OK every race has its room" : "FAIL");
            return tell.ToString();
        }

        /// <summary>A race's road, a point every 32 m at most: from the map, else from its own file (null: neither).</summary>
        static List<Vector2> Way(CityMap map, string id, out bool loop)
        {
            const float Step = 32f; var way = new List<Vector2>(); var line = new List<Vector2>(); var route = map.RouteById(id); loop = false;
            if (route != null)
            {
                loop = route.loop;
                for (int e = 0; e < route.edges.Length; e++)
                {
                    var pts = map.edges[route.edges[e]].pts; bool back = route.dirs != null && route.dirs[e] < 0;
                    for (int j = 0; j < pts.Length; j++) line.Add(back ? pts[pts.Length - 1 - j] : pts[j]);
                }
            }
            else
            {
                string file = Application.dataPath + "/PSXRacing/Resources/" + CityTracks.Folder + "/" + id + ".json"; if (!File.Exists(file)) return null;
                var r = JsonUtility.FromJson<CityTracks.TrackFile>(File.ReadAllText(file)).route; loop = r.loop != 0;
                for (int j = 0; j + 1 < r.pts.Length; j += 2) line.Add(new Vector2(r.pts[j], r.pts[j + 1]));
            }
            if (line.Count < 2) return null;
            if (loop) line.Add(line[0]);
            for (int j = 0; j + 1 < line.Count; j++) { int m = Mathf.Max(1, Mathf.CeilToInt((line[j + 1] - line[j]).magnitude / Step)); for (int q = 0; q < m; q++) way.Add(Vector2.Lerp(line[j], line[j + 1], q / (float)m)); }
            return way;
        }

        /// <summary>The most a drive along the road shows at once.</summary>
        static void Need(List<Vector2> way, bool loop, List<(float x, float z, int v, int i)> cells, out int verts, out int indices)
        {
            const float Keep = 400f; float R = CityProxies.RadiusM; verts = indices = 0;
            var shown = new bool[cells.Count];
            for (int dir = 0; dir < 2; dir++, way.Reverse())
            {
                Array.Clear(shown, 0, shown.Length);
                for (int lap = 0; lap < (loop ? 2 : 1); lap++)
                    foreach (var p in way)
                    {
                        int v = 0, i = 0;
                        for (int c = 0; c < shown.Length; c++)
                        {
                            float dx = Mathf.Max(0f, Mathf.Max(cells[c].x - p.x, p.x - cells[c].x - CityProxies.ChunkM)), dz = Mathf.Max(0f, Mathf.Max(cells[c].z - p.y, p.y - cells[c].z - CityProxies.ChunkM)), d = dx * dx + dz * dz;
                            shown[c] = d <= R * R || shown[c] && d <= (R + Keep) * (R + Keep); if (shown[c]) { v += cells[c].v; i += cells[c].i; }
                        }
                        if (v > verts) verts = v; if (i > indices) indices = i;
                    }
            }
        }
    }
}
