using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// A JUNCTION'S CORNER BESIDE ANOTHER ROAD (CROSSING 144, 2026-12-25; PHYSICS' drive on the University City Circuit). A turn lane leaves a boulevard, runs along it and crosses the median to the other
    /// carriageway. The junction it ends in took the TURN LANE's own height for its corners, also for those that lie on the boulevard's edge or under its pavement: at (6085.5, 12010.5) 12 to 23 cm below
    /// the boulevard, a wedge with a sharp edge across its left lane. A corner on the edge of a road that is no arm of the junction has that road's height now, and the corners further into the opening take
    /// what is left of the difference, less with every foot, none at ClReachM.
    /// PSX_CITY_CORNERLEVEL=0: as before.
    ///
    /// A RAMP'S STRIP IN A PAVED MEDIAN (University City Boulevard at W T Harris, (6446, 13027)): the median's opening is paved as one sheet, on the height of the two pavements beside it
    /// (CityMeshes.MedianSolid.cs), and the strip between a turn lane and its road, laid before, stayed on top of it with its tip 10 cm in the air. The sheet clears everything else that lies in it; now
    /// the strip too. PSX_CITY_GOREMEDIAN=0: as before.
    /// </summary>
    public static partial class CityMeshes
    {
        public static bool CornerLevelOn = System.Environment.GetEnvironmentVariable("PSX_CITY_CORNERLEVEL") != "0";
        public static bool GoreMedianOn = System.Environment.GetEnvironmentVariable("PSX_CITY_GOREMEDIAN") != "0";
        const float ClEdgeM = 0.3f, ClReachM = 5f, ClMostM = 0.45f, ClLeastM = 0.02f;
        /// <summary>Node -> the largest lift of one of its corners (m), for the log.</summary>
        public static readonly System.Collections.Concurrent.ConcurrentDictionary<int, float> ClLifted = new System.Collections.Concurrent.ConcurrentDictionary<int, float>();
        static readonly HashSet<int> clShow = ClShowList();
        static HashSet<int> ClShowList()
        {
            var h = new HashSet<int>(); foreach (var t in (System.Environment.GetEnvironmentVariable("PSX_GM_RING") ?? "").Split(',')) if (int.TryParse(t, out int n)) h.Add(n); return h;
        }
        [System.ThreadStatic] static List<CityMap.Edge> clHosts;

        static void ClLevel(CityMap map, Trims trims, int n, List<FanArm> arms, Vector3 origin, List<FanCorner> ring)
        {
            if (map.nodeY == null || arms.Count < 2 || ring.Count < 3) return;
            var hosts = clHosts ??= new List<CityMap.Edge>(8); hosts.Clear();
            bool AtRing(int node) { foreach (var a in arms) if (a.node == node) return true; return false; }
            bool Arm(int e) { foreach (var a in arms) if (a.edge == e) return true; return false; }
            foreach (var A in arms)
            {
                var E = map.edges[A.edge]; int far = E.a == A.node ? E.b : E.a; var ne = map.nodeEdges[far]; if (ne == null) continue;
                foreach (int hi in ne)
                {
                    var H = map.edges[hi]; if (H.stY == null || H.stY.Length == 0 || Arm(hi) || AtRing(H.a) || AtRing(H.b) || hosts.Contains(H)) continue; hosts.Add(H);
                }
            }
            bool show = clShow.Count > 0 && clShow.Contains(n); System.Text.StringBuilder sb = null;
            if (show) { sb = new System.Text.StringBuilder("RING n" + n + " arms"); foreach (var a in arms) sb.Append($" e{a.edge} trim {a.trim:0.0} y {a.yArm:0.000} node {a.yNode:0.000};"); sb.Append(" hosts"); foreach (var h in hosts) sb.Append(" e" + h.index); }
            float most = 0f;
            for (int i = 0; i < ring.Count; i++)
            {
                var c = ring[i]; var q = new Vector2(c.pos.x + origin.x, c.pos.z + origin.z); float y = c.pos.y + origin.y - FanProudM, bestW = 0f, lift = 0f; int by = -1; float nearest = 99f;
                foreach (var H in hosts)
                {
                    CityElevation.ProjectOn(H, q, out float s); if (s <= trims.TrimAt(H, H.a) + 0.05f || s >= H.length - trims.TrimAt(H, H.b) - 0.05f) continue;
                    var nrm = RightAt(map, trims, H, s, out float widen); LineModel.Extents(H, s, out float eM, out float eP); float d = Vector2.Dot(q - H.PointAt(s), nrm), outM = Mathf.Max(d - eP * widen, -d - eM * widen);
                    if (outM > ClReachM) continue; float dy = H.YAt(s) - y; if (Mathf.Abs(dy) > ClMostM) continue; nearest = Mathf.Min(nearest, outM);
                    if (!c.extra && outM > ClEdgeM) continue;   // (a road's own mouth: its ribbon ends there at its own height)
                    float w = outM <= ClEdgeM ? 1f : 1f - (outM - ClEdgeM) / (ClReachM - ClEdgeM); if (w <= bestW) continue; bestW = w; by = H.index;
                    lift = w * dy - (outM < 0f ? 2f * FanProudM : FanProudM);   // (under that road's pavement: hidden by it, not in it)
                }
                if (show) sb.Append($"\n  {q.x:0.00},{q.y:0.00} y {y:0.000} e{c.edge} {(c.extra ? "extra" : "mouth")}{(c.arc ? " arc" : "")}{(c.mouthNext ? " |" : "")} host e{by} {nearest:0.00} m beyond its edge, lift {lift:0.000}");
                if (by < 0 || Mathf.Abs(lift) < ClLeastM) continue; if (!CornerLevelOn) continue;
                c.pos.y += lift; c.yArm += lift; ring[i] = c; most = Mathf.Abs(lift) > Mathf.Abs(most) ? lift : most;
            }
            if (most != 0f) ClLifted[n] = most; if (show) Debug.Log("[City] " + sb);
        }

        // ---- the ramp's strip in a paved median
        static readonly List<(Bucket b, int v0, int v1)> gmLaid = new List<(Bucket, int, int)>(256);
        /// <summary>For the count over the city (PSX_GM_GOREMED=1): world x, z and square metres of every piece of a strip taken out of a median's sheet.</summary>
        public static readonly System.Collections.Concurrent.ConcurrentQueue<Vector3> GmTaken = new System.Collections.Concurrent.ConcurrentQueue<Vector3>();
        static readonly bool gmTell = System.Environment.GetEnvironmentVariable("PSX_GM_GOREMED") == "1";
        /// <summary>Every gore strip of this tile less what lies in the medians' own sheets (the mask MedianSolids has just made).</summary>
        static void GmClear()
        {
            if (!GoreMedianOn || gmLaid.Count == 0) return; var done = new HashSet<Bucket>(); var of = new Dictionary<int, int>();
            foreach (var g in gmLaid)
            {
                var bk = g.b; if (!done.Add(bk)) continue; of.Clear();
                for (int q = 0; q < gmLaid.Count; q++) if (gmLaid[q].b == bk) for (int v = gmLaid[q].v0; v < gmLaid[q].v1; v++) of[v] = q;
                var piece = new SortedDictionary<int, List<int>>(); int w = 0;
                for (int i = 0; i + 2 < bk.t.Count; i += 3)
                {
                    int a = bk.t[i], b = bk.t[i + 1], c = bk.t[i + 2];
                    if (of.TryGetValue(a, out int p)) { if (!piece.TryGetValue(p, out var l)) piece[p] = l = new List<int>(6); l.Add(a); l.Add(b); l.Add(c); continue; }
                    bk.t[w++] = a; bk.t[w++] = b; bk.t[w++] = c;
                }
                bk.t.RemoveRange(w, bk.t.Count - w);
                foreach (var kv in piece)
                {
                    float had = GmArea(bk, kv.Value); var at = bk.v[kv.Value[0]] + tileOrigin; SpClearList(bk, kv.Value); float left = GmArea(bk, kv.Value); bk.t.AddRange(kv.Value);
                    if (gmTell && had - left > 0.02f) GmTaken.Enqueue(new Vector3(at.x, had - left, at.z));
                }
            }
        }
        static float GmArea(Bucket bk, List<int> t)
        {
            float s = 0f; for (int i = 0; i + 2 < t.Count; i += 3) { var u = bk.v[t[i + 1]] - bk.v[t[i]]; var w = bk.v[t[i + 2]] - bk.v[t[i]]; s += 0.5f * Mathf.Abs(u.x * w.z - u.z * w.x); } return s;
        }
    }
}
