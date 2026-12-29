using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// (MEDIANS 12-26, with PSX_CITY_PAINTPLAN; off: nothing) ONE ASPHALT AT A PLACE READ OFF THE PHOTO. Every street draws its age, new and black or old and brown, from its own chain, so a black
    /// South Tryon stood in brown Camden Road and brown West Summit with a hard edge at the crosswalks; the photo shows one gray. At every traced place the streets take the age of its main road, each with
    /// its whole chain, so that no new edge comes further out; of a chain of more than PtLongChain pieces (Medical Plaza Drive hangs on one of 870) only the street itself. A chain that is the main road of any place keeps its own; freeways and bridges are left alone. A ramp read at the place goes with it (W.T. Harris at I-85: a black ramp met the gray crossing in a hard edge 100 ft out).
    /// </summary>
    public static partial class CityMeshes
    {
        public static int PtPlaces, PtEdges; const int PtLongChain = 60;
        static void PlaceAges(CityMap map)
        {
            PtPlaces = PtEdges = 0; if (!PaintPlanOn || !PpLoad()) return;
            int n = ppZones.Count; var g = new int[n]; for (int i = 0; i < n; i++) g[i] = i;
            int Find(int i) { while (g[i] != i) i = g[i] = g[g[i]]; return i; }
            for (int i = 0; i < n; i++) for (int k = i + 1; k < n; k++)
                { var a = ppZones[i]; var b = ppZones[k]; if (a.x0 < b.x1 + 20f && b.x0 < a.x1 + 20f && a.z0 < b.z1 + 20f && b.z0 < a.z1 + 20f) { int p = Find(i), q = Find(k); if (p != q) g[Mathf.Max(p, q)] = Mathf.Min(p, q); } }
            var places = new SortedDictionary<int, List<PpShape>>(); for (int i = 0; i < n; i++) { int p = Find(i); if (!places.TryGetValue(p, out var l)) places[p] = l = new List<PpShape>(); l.Add(ppZones[i]); }
            var ramps = RoundaboutOn ? RingRamps(map) : null;   // (GROUND 145) a ramp that ends at a ring is of the ring's asphalt: the photo shows one gray up to the freeway
            // the streets of every place: at least 25 ft of them, a point every 2 m, in its areas
            var at = new List<(float x0, float z0, float x1, float z1, List<(CityMap.Edge e, float m)> es)>();
            foreach (var l in places.Values) { float x0 = float.MaxValue, z0 = x0, x1 = float.MinValue, z1 = x1; foreach (var z in l) { x0 = Mathf.Min(x0, z.x0); z0 = Mathf.Min(z0, z.z0); x1 = Mathf.Max(x1, z.x1); z1 = Mathf.Max(z1, z.z1); } at.Add((x0, z0, x1, z1, new List<(CityMap.Edge, float)>())); }
            foreach (var e in map.edges)
            {
                if (e.cls >= 5 && !e.link && !(ramps != null && ramps.Contains(e.index)) || e.tunnel || e.bridge || e.a == e.b || e.pts == null || e.pts.Length < 2) continue; float ex0 = float.MaxValue, ez0 = ex0, ex1 = float.MinValue, ez1 = ex1; foreach (var p in e.pts) { ex0 = Mathf.Min(ex0, p.x); ex1 = Mathf.Max(ex1, p.x); ez0 = Mathf.Min(ez0, p.y); ez1 = Mathf.Max(ez1, p.y); }
                foreach (var q in at) { if (ex0 > q.x1 || ex1 < q.x0 || ez0 > q.z1 || ez1 < q.z0) continue; float m = 0f; for (float s = 1f; s < e.length; s += 2f) if (PpZoneAt(e.PointAt(s))) m += 2f; if (m >= 8f) q.es.Add((e, m)); }
            }
            float Rank((CityMap.Edge e, float m) v) => (v.e.link ? -1e4f : 0f) + ArmRank(v.e) * 10f + Mathf.Min(v.m, 200f) * 0.01f;
            var main = new CityMap.Edge[at.Count]; var keep = new HashSet<Vector2>();
            for (int i = 0; i < at.Count; i++) { foreach (var v in at[i].es) if (main[i] == null || Rank(v) > Rank((main[i], 0f))) main[i] = v.e; if (main[i] != null) keep.Add(AgeSeedOf(main[i])); }
            var many = new Dictionary<Vector2, int>(); foreach (var e in map.edges) { var h = mergeAgeHost.TryGetValue(e.index, out var mh) ? mh : e; var s = AgeSeedOf(h); many.TryGetValue(s, out int c); many[s] = c + 1; }
            var to = new Dictionary<Vector2, CityMap.Edge>(); var log = new System.Text.StringBuilder();
            for (int i = 0; i < at.Count; i++)
            {
                if (main[i] == null) continue; PtPlaces++; bool f = IsFresh(AgeSeedOf(main[i])); log.Append($"\n  ({0.5f * (at[i].x0 + at[i].x1):0}, {0.5f * (at[i].z0 + at[i].z1):0}) {main[i].name}, {(f ? "new" : "old")}:");
                foreach (var (e, m) in at[i].es)
                {
                    var h = mergeAgeHost.TryGetValue(e.index, out var mh) ? mh : e; var s = AgeSeedOf(h); if (IsFresh(s) == f) continue; string nm = string.IsNullOrEmpty(e.name) ? "e" + e.index : e.name;
                    if (keep.Contains(s)) { if (e.link || h != e) { mergeAgeHost[e.index] = main[i]; PtEdges++; } else log.Append($" [{nm} e{e.index} stays, it is a main road elsewhere]"); continue; }
                    if (many.TryGetValue(s, out int all) && all > PtLongChain)
                    {
                        int own = 0; foreach (var o in map.edges) { var oh = mergeAgeHost.TryGetValue(o.index, out var mo) ? mo : o; if (o != e && (string.IsNullOrEmpty(e.name) || o.name != e.name || AgeSeedOf(oh) != s)) continue; mergeAgeHost[o.index] = main[i]; PtEdges++; own++; }
                        log.Append($" {nm} ({own} of a chain of {all})"); continue;
                    }
                    if (!to.ContainsKey(s)) { to[s] = main[i]; log.Append(" " + nm); }
                }
            }
            if (to.Count > 0)
            {
                foreach (var k in new List<int>(mergeAgeHost.Keys)) if (to.TryGetValue(AgeSeedOf(mergeAgeHost[k]), out var h)) { mergeAgeHost[k] = h; PtEdges++; }
                foreach (var e in map.edges) if (!mergeAgeHost.ContainsKey(e.index) && to.TryGetValue(AgeSeedOf(e), out var h)) { mergeAgeHost[e.index] = h; PtEdges++; }
            }
            Debug.Log($"[PlaceTone] {PtPlaces} traced places, {PtEdges} streets take the asphalt of the place's main road:{log}");
        }
    }
}
