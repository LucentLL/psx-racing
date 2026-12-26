using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // BARE CROSSING (LANES-144, 12-25). Between the crosswalks of a signal the pavement is bare: no lane line and no center line runs across it (South Tryon Street at West Boulevard and at West Park
    // Avenue, NC OneMap 2023; so at nearly every signal in the city). The surveyed junctions carry each road's own lines on over their paving up to where the road ended in the first map, which at a
    // crossing at an angle lies far inside. Seen before as loose dashes in the middle of the junction, and as a yellow line under both crosswalks since those stand at the corner.
    public static partial class CitySignals
    {
        /// <summary>One road out of a signal: from its node to the far edge of its crosswalk along the road's own line (no crosswalk: to where the road is clear of every other), and how much farther per metre to the left of a->b.</summary>
        public sealed class BoxArm { public CityMap.Edge e; public bool atA; public float d, k; }
        static object bbFor; static readonly Dictionary<int, List<BoxArm>> bbAt = new Dictionary<int, List<BoxArm>>();
        /// <summary>The arms of the signal this node belongs to (null: no signal here).</summary>
        public static List<BoxArm> BoxAt(CityMap map, CityMeshes.Trims trims, int node)
        {
            Ensure(map, trims);
            if (!ReferenceEquals(bbFor, crosswalks))
            {
                bbFor = crosswalks; bbAt.Clear(); var cw = new Dictionary<long, Crosswalk>(); foreach (var c in crosswalks) cw[((long)c.edge << 1) | (map.edges[c.edge].a == c.node ? 0L : 1L)] = c;
                foreach (var j in junctions)
                {
                    if (!j.signal || j.nodes == null) continue; var ns = new List<int>(j.nodes); var L = new List<BoxArm>();
                    foreach (int n in ns)
                        foreach (int ei in map.nodeEdges[n])
                        {
                            var e = map.edges[ei]; if (e.a == e.b || e.tunnel) continue; bool atA = e.a == n; bool walk = cw.TryGetValue(((long)ei << 1) | (atA ? 0L : 1L), out var c); if (!walk && ns.Contains(atA ? e.b : e.a)) continue;
                            if (walk) { float far = atA ? Mathf.Max(c.sNear, c.sFar) : e.length - Mathf.Min(c.sNear, c.sFar); L.Add(new BoxArm { e = e, atA = atA, d = Mathf.Min(far, BbBar(map, j, e, n)), k = atA ? c.k : -c.k }); continue; }
                            float m = CpClear(map, ns, new CpArm { e = e, node = n, atA = atA }, 0.5f); L.Add(new BoxArm { e = e, atA = atA, d = Mathf.Min(m < 0f ? trims.TrimAt(e, n) : m, BbBar(map, j, e, n)) });
                        }
                    if (L.Count > 0) foreach (int n in ns) bbAt[n] = L;
                }
            }
            return bbAt.TryGetValue(node, out var r) ? r : null;
        }
        /// <summary>A road's own lines are never taken from the ground before its stop line: how far out that stands (a half that leaves: level with the other half's); without one no bound.</summary>
        static float BbBar(CityMap map, Junction j, CityMap.Edge e, int n)
        {
            foreach (var a in j.approaches) if (a.edge == e.index && a.node == n) return e.a == n ? a.sStop : e.length - a.sStop;
            return e.oneway && e.a == n && CpTwinBar(map, j, e, n, out float d) ? d : 1e9f;
        }
        /// <summary>Does this place lie inside the signal's crosswalks (or under one)?</summary>
        public static bool InBox(List<BoxArm> L, Vector2 p)
        {
            foreach (var a in L)
            {
                CityElevation.ProjectOn(a.e, p, out float s); float d = a.atA ? s : a.e.length - s; if (d < 0.05f) continue; var t = a.e.TangentAt(s); var w = p - a.e.PointAt(s); float lat = -t.y * w.x + t.x * w.y;
                LineModel.Extents(a.e, s, out float em, out float ep); if (lat > ep + 0.5f || lat < -em - 0.5f) continue; if (d > a.d + a.k * lat) return false;
            }
            return true;
        }
    }
}
