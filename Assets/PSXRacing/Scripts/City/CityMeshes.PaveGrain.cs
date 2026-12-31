using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  THE ASPHALT'S GRAIN RUNS WITH THE STREET (12-31, Albemarle Road).
    //  The one surface (CityMeshes.OnePave.cs) lies on the map's north and east: on a street that runs at a slant its grain runs at a slant over the
    //  lanes, and no paver lays it so. Each triangle of the plain asphalt takes the street it belongs to (at a crossing the bigger one, whose paving
    //  runs through) and gets its texture along and across that street, measured on from piece to piece where the street goes straight on.
    //  Only the texture's place changes: no vertex moves, a corner between two streets gets a second copy. Asphalt over 20 ft from any street's edge stays.
    //  PSX_CITY_PAVEGRAIN=1 (anything else: OFF, nothing here runs).
    // ======================================================================
    public static partial class CityMeshes
    {
        public static readonly bool PaveGrainOn = System.Environment.GetEnvironmentVariable("PSX_CITY_PAVEGRAIN") == "1";
        const float PgReachM = 6f, PgStraight = -0.9f, PgSameUv = 0.003f;
        static CityMap pgMap; static float[] pgOff; static sbyte[] pgDir;

        /// <summary>Where each piece begins on its street and which way it is counted: pieces that go straight on into each other are one line.</summary>
        static void PgChains(CityMap map)
        {
            if (pgMap == map) return; int n = map.edges.Length; var next = new int[n * 2]; for (int i = 0; i < next.Length; i++) next[i] = -1;
            Vector2 Out(int h) { var e = map.edges[h >> 1]; return (h & 1) == 0 ? e.TangentAt(0f) : -e.TangentAt(e.length); }
            for (int nd = 0; nd < map.nodeEdges.Length; nd++)
            {
                var l = map.nodeEdges[nd]; if (l == null || l.Count < 2) continue; var hs = new List<int>(l.Count);
                foreach (int i in l) { var e = map.edges[i]; if (e.pts == null || e.pts.Length < 2 || e.length <= 0f) continue; int h = e.a == nd ? i * 2 : i * 2 + 1; if (!hs.Contains(h)) hs.Add(h); if (e.a == e.b && !hs.Contains(i * 2 + 1)) hs.Add(i * 2 + 1); }
                while (true)
                {
                    int ba = -1, bb = -1; float best = float.MaxValue;
                    for (int a = 0; a < hs.Count; a++)
                        for (int b = a + 1; b < hs.Count; b++)
                        {
                            if (next[hs[a]] >= 0 || next[hs[b]] >= 0 || hs[a] >> 1 == hs[b] >> 1) continue; float d = Vector2.Dot(Out(hs[a]), Out(hs[b])); if (d > PgStraight) continue;
                            var ea = map.edges[hs[a] >> 1]; var eb = map.edges[hs[b] >> 1]; float sc = d + (ea.name == eb.name ? 0f : 1f) + (ea.oneway == eb.oneway ? 0f : 0.5f); if (sc < best) { best = sc; ba = hs[a]; bb = hs[b]; }
                        }
                    if (ba < 0) break; next[ba] = bb; next[bb] = ba;
                }
            }
            var off = new float[n]; var dir = new sbyte[n];
            for (int i = 0; i < n; i++)
            {
                if (dir[i] != 0) continue; int h = i * 2;   // back to the beginning of the line, then along it
                for (int g = 0; g < n && next[h] >= 0; g++) { int o = next[h]; h = o ^ 1; if (h >> 1 == i) break; }
                float s = 0f;
                for (int g = 0; g < n; g++)
                {
                    int e = h >> 1; if (dir[e] != 0) break; float L = map.edges[e].length; bool fwd = (h & 1) == 0; dir[e] = (sbyte)(fwd ? 1 : -1); off[e] = fwd ? s : s + L; s += L;
                    int o = next[h ^ 1]; if (o < 0) break; h = o;
                }
            }
            pgOff = off; pgDir = dir; pgMap = map;
        }

        /// <summary>Along and across the street of piece e at p, in meters.</summary>
        static Vector2 PgAt(CityMap.Edge e, Vector2 p)
        {
            float best = float.MaxValue, s = 0f; Vector2 r = Vector2.zero; int n = e.pts.Length;
            for (int k = 0; k + 1 < n; k++)
            {
                Vector2 a = e.pts[k], d = e.pts[k + 1] - a; float L = d.magnitude; if (L < 1e-4f) continue; d /= L; float t = Vector2.Dot(p - a, d); float c = Mathf.Clamp(t, 0f, L); float q = (p - a - d * c).sqrMagnitude;
                if (q < best) { best = q; if (!(k == 0 && t < 0f) && !(k + 2 == n && t > L)) t = c; r = new Vector2((p.x - a.x) * d.y - (p.y - a.y) * d.x, s + t); }
                s += L;
            }
            int i = e.index; return new Vector2(r.x * pgDir[i], pgOff[i] + pgDir[i] * r.y);
        }

        static void PaveGrain(CityMap map, Vector3 origin, Vector2 min, Vector2 max)
        {
            PgChains(map); const float Cell = 16f; const float Pad = 40f; int N = Mathf.CeilToInt((TileSize + 2f * Pad) / Cell); var grid = new List<int>[N * N]; var segs = new HashSet<int>(); map.EdgeSegsInRect(min - Vector2.one * Pad, max + Vector2.one * Pad, segs);
            foreach (int q in segs)
            {
                var e = map.edges[q >> 12]; int k = q & 4095; if (e.tunnel || k + 1 >= e.pts.Length) continue; float w = e.HalfMax + PgReachM; Vector2 a = Vector2.Min(e.pts[k], e.pts[k + 1]) - Vector2.one * w - min + Vector2.one * Pad, b = Vector2.Max(e.pts[k], e.pts[k + 1]) + Vector2.one * w - min + Vector2.one * Pad;
                for (int z = Mathf.Max(0, (int)(a.y / Cell)); z <= Mathf.Min(N - 1, (int)(b.y / Cell)); z++) for (int x = Mathf.Max(0, (int)(a.x / Cell)); x <= Mathf.Min(N - 1, (int)(b.x / Cell)); x++) (grid[z * N + x] ??= new List<int>(8)).Add(q);
            }
            for (int sf = (int)Surface.AsphaltNew; sf <= (int)Surface.AsphaltOld; sf++)
            {
                var bk = buckets[(int)SlotOf(JunctionProfile, (Surface)sf)]; int nv = bk.v.Count; if (bk.t.Count == 0) continue; var made = new bool[nv]; var more = new Dictionary<int, List<int>>(); var wasUv = bk.uv.ToArray();
                for (int t = 0; t + 2 < bk.t.Count; t += 3)
                {
                    Vector3 c = (bk.v[bk.t[t]] + bk.v[bk.t[t + 1]] + bk.v[bk.t[t + 2]]) / 3f + origin; var p = new Vector2(c.x, c.z); int gx = (int)((p.x - min.x + Pad) / Cell), gz = (int)((p.y - min.y + Pad) / Cell); CityMap.Edge at = null;
                    if (gx >= 0 && gz >= 0 && gx < N && gz < N && grid[gz * N + gx] is List<int> l)
                    {
                        float best = float.MaxValue;
                        foreach (int q in l)
                        {
                            var e = map.edges[q >> 12]; int k = q & 4095; Vector2 a = e.pts[k], d = e.pts[k + 1] - a; float L2 = d.sqrMagnitude; if (L2 < 1e-6f) continue; float u = Mathf.Clamp01(Vector2.Dot(p - a, d) / L2), y = (p - a - d * u).magnitude - e.HalfMax; if (y > PgReachM) continue;
                            float sc = y > 0f ? 1000f + y : -20f * e.cls + (e.link ? 10f : 0f) + 0.01f * y; if (sc < best) { best = sc; at = e; }
                        }
                    }
                    for (int j = 0; j < 3; j++)
                    {
                        int vi = bk.t[t + j]; Vector2 w; if (at == null) w = wasUv[vi]; else { var o = bk.v[vi] + origin; w = PgAt(at, new Vector2(o.x, o.z)) / 12f; }
                        if (!made[vi]) { made[vi] = true; bk.uv[vi] = w; continue; }
                        if ((bk.uv[vi] - w).sqrMagnitude < PgSameUv * PgSameUv) continue; if (!more.TryGetValue(vi, out var m)) more[vi] = m = new List<int>(2); int got = -1;
                        foreach (int z in m) if ((bk.uv[z] - w).sqrMagnitude < PgSameUv * PgSameUv) { got = z; break; }
                        if (got < 0) { got = bk.v.Count; bk.v.Add(bk.v[vi]); bk.uv.Add(w); if (bk.col != null && bk.col.Count > vi) bk.col.Add(bk.col[vi]); m.Add(got); }
                        bk.t[t + j] = got;
                    }
                }
            }
        }
    }
}
