using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  STREET MOUTHS (12-25; PSX_CITY_STREETMOUTH = 1 / 0: it shapes baked tiles).
    //  1. A street that ends at a car park ended in a strip of lawn 1 to 3 m wide: the verge across a dead end (EmitDeadEnd) never asked what
    //     lies beyond it. Over a lot's asphalt the street now runs out as asphalt, on to it.
    //  2. A street that the map lets end a few feet before the MIDDLE of the next one, where the photo shows plain asphalt (photo_lots.json,
    //     "as": "mouth"; a junction in the street data would cut the next street in two and move every street number). One sheet of asphalt
    //     from the end's edge to the next street's edge, on both their heights; what stood there (walk, curb, apron, lawn) is cut out by the
    //     lane clip; a strip of walk with its curb on either side leads round to the next street's walk.
    // ======================================================================
    public static partial class CityMeshes
    {
        public static readonly bool StreetMouthOn = System.Environment.GetEnvironmentVariable("PSX_CITY_STREETMOUTH") != "0";
        public static int DeadEndsPaved, StreetMouthsLaid;
        /// <summary>Tools: a line per end that runs out on to a car park (edge, middle of the end, its step, the sheet's length).</summary>
        public static List<string> DeadEndLog;
        const byte SvMouthStreet = 8;   // SurveyMouth.flags: a street's end, not a driveway
        const float SmSideM = 1.6f, SmCurbM = 0.15f, SmCutM = 0.12f;

        // ---------------------------------------------------------------- 1. an end at a car park
        /// <summary>The end of a street, a to b (world, as EmitDeadEnd orders them): where a lot's asphalt lies before it the end runs out on to it, a sheet
        /// one in ten and 10 m at most, as far as the asphalt goes, never under the ground; where none does, the verge as before. False: no asphalt (the caller's verge).</summary>
        static bool PaveDeadEnd(CityMap map, Trims trims, TileMeshes tm, int node, Vector3 a, Vector3 b, Vector2 outw)
        {
            if (!StreetMouthOn) return false;
            if (StreetMouthAt(map, node) >= 0) return true;   // (2: laid after the lane clip)
            int n = Mathf.Clamp(Mathf.CeilToInt(new Vector2(b.x - a.x, b.z - a.z).magnitude / 0.8f), 1, 40); var on = new bool[n]; int c = 0; float free = 10f;
            for (int k = 0; k < n; k++)
            {
                var p = Vector3.Lerp(a, b, (k + 0.5f) / n); bool at(float d) => StripLotAt(map, new Vector2(p.x + outw.x * d, p.z + outw.y * d)) == 1;
                if (!(on[k] = at(0.4f) && at(1.2f))) continue;
                c++; float d2 = 2f; while (d2 < free && at(d2)) d2 += 0.5f; free = Mathf.Min(free, Mathf.Max(3f, d2));
            }
            if (c * 3 < n) return false;   // (less than a third of the end: the corner of a lot, not the way on)
            var o = tm.origin; var bk = buckets[(int)SlotOf(JunctionProfile, Surface.AsphaltOld)];
            Vector2 U(Vector3 p) => new Vector2((p.x + o.x) / 12f, (p.z + o.z) / 12f);
            float drop = 0f; for (int k = 0; k <= n; k++) { var e = Vector3.Lerp(a, b, (float)k / n); drop = Mathf.Max(drop, Mathf.Abs(e.y - LatticeY(map, e.x + outw.x * 3f, e.z + outw.y * 3f))); }
            float run = Mathf.Clamp(10f * drop, 1.2f, free); int rows = Mathf.Max(3, Mathf.CeilToInt(run / 0.9f));
            // one column of the sheet: from the end's height down (or up) to the ground
            void Column(Vector3 e, Vector3[] col)
            {
                float foot = LatticeY(map, e.x + outw.x * run, e.z + outw.y * run) - 0.01f;
                for (int r = 0; r <= rows; r++)
                {
                    float t = (float)r / rows, x = e.x + outw.x * run * t, z = e.z + outw.y * run * t, y = Mathf.Lerp(e.y, foot, t);
                    if (r > 0 && r < rows) y = Mathf.Max(y, LatticeY(map, x, z) + 0.004f);
                    col[r] = new Vector3(x, y, z) - o;
                }
            }
            void Side(Vector3[] col, Vector2 facing)
            {
                for (int r = 0; r < rows; r++)
                {
                    Vector3 p = col[r], q = col[r + 1]; float yp = LatticeY(map, p.x + o.x, p.z + o.z) - o.y - 0.03f, yq = LatticeY(map, q.x + o.x, q.z + o.z) - o.y - 0.03f;
                    if (yp >= p.y && yq >= q.y) continue;
                    Vector3 p1 = new Vector3(p.x, Mathf.Min(yp, p.y), p.z), q1 = new Vector3(q.x, Mathf.Min(yq, q.y), q.z); bk.Face(p1, p, q, q1, Flat(facing), U(p), U(p), U(q), U(q));
                }
            }
            var along = new Vector2(b.x - a.x, b.z - a.z).normalized; var c0 = new Vector3[rows + 1]; var c1 = new Vector3[rows + 1];
            for (int k = 0; k < n;)
            {
                int m = k; while (m < n && on[m] == on[k]) m++;
                Vector3 A = Vector3.Lerp(a, b, (float)k / n), B = Vector3.Lerp(a, b, (float)m / n);
                if (!on[k]) EmitVergeLine(map, trims, tm, A - o, B - o, outw, outw, VergeShoulderM);
                else
                    for (int q = k; q < m; q++)
                    {
                        Column(Vector3.Lerp(a, b, (float)q / n), c0); Column(Vector3.Lerp(a, b, (float)(q + 1) / n), c1); if (q == k) Side(c0, -along); if (q == m - 1) Side(c1, along);
                        for (int r = 0; r < rows; r++) bk.Up(c0[r], c1[r], c1[r + 1], c0[r + 1], U(c0[r]), U(c1[r]), U(c1[r + 1]), U(c0[r + 1]));
                    }
                k = m;
            }
            DeadEndsPaved++; DeadEndLog?.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}\t{1:0.0}\t{2:0.0}\t{3:0.0}\t{4:0.0}\t{5:0.00}\t{6:0.0}\t{7}/{8}\t{9}", map.nodeEdges[node][0], (a.x + b.x) / 2f, (a.z + b.z) / 2f, outw.x, outw.y, drop, run, c, n, map.edges[map.nodeEdges[node][0]].name)); return true;
        }

        // ---------------------------------------------------------------- 2. the last feet before the next street
        static CityMap smFor; static readonly Dictionary<int, int> smAt = new Dictionary<int, int>();   // the free end's node -> its mouth
        static int StreetMouthAt(CityMap map, int node) { SmBind(map); return smAt.TryGetValue(node, out int i) ? i : -1; }
        static void SmBind(CityMap map)
        {
            if (smFor == map) return; smFor = map; smAt.Clear(); if (!StreetMouthOn || !SurveyLotsOn || svMouths == null || surveyMapFor != map) return;
            for (int i = 0; i < svMouths.Length; i++)
            {
                if ((svMouths[i].flags & SvMouthStreet) == 0) continue; var ring = map.lots[svMouths[i].poly].ring; var c = Vector2.zero; foreach (var p in ring) c += p; c /= ring.Length; int best = -1; float bd = 14f;
                for (int n = 0; n < map.nodes.Length; n++) { float d = (map.nodes[n] - c).magnitude; if (d < bd && map.nodeEdges[n].Count == 1 && map.nodeEdges[n][0] != svMouths[i].edge) { bd = d; best = n; } }
                if (best >= 0) smAt[best] = i;
            }
        }

        /// <summary>The sheet of the mouth at a street's end: per column (0.8 m apart, from one corner of the end to the other) the point on the end's edge and the one straight
        /// ahead on the next street's drawn edge (no farther than 15 m; the end's own point where the street already lies in the other). World heights as drawn.</summary>
        static bool SmColumns(CityMap map, Trims trims, int node, int mi, out Vector3[] near, out Vector3[] far, out Vector2 outw)
        {
            near = far = null; outw = default; var e = map.edges[map.nodeEdges[node][0]]; bool atA = e.a == node; var ol = OutlineOf(map, trims, e.index); var M = svMouths[mi]; var ho = OutlineOf(map, trims, M.edge);
            if (ol.L == null || ol.L.Length < 2 || ho.L == null || ho.L.Length < 2) return false;
            int i = atA ? 0 : ol.L.Length - 1; Vector3 a = ol.L[i], b = ol.R[i]; outw = atA ? -e.TangentAt(0f) : e.TangentAt(e.length);
            int n = Mathf.Clamp(Mathf.CeilToInt(new Vector2(b.x - a.x, b.z - a.z).magnitude / 0.8f), 2, 40); near = new Vector3[n + 1]; far = new Vector3[n + 1]; int met = 0; var got = new bool[n + 1];
            for (int k = 0; k <= n; k++)
            {
                var p = near[k] = Vector3.Lerp(a, b, (float)k / n); var o2 = new Vector2(p.x, p.z) - outw * 8f; float best = float.MaxValue; far[k] = p;
                foreach (var H in new[] { ho.L, ho.R })   // (either side of it: the nearer one is met first)
                for (int j = 0; j + 1 < H.Length; j++)
                {
                    Vector2 q = new Vector2(H[j].x, H[j].z), d = new Vector2(H[j + 1].x, H[j + 1].z) - q, w = q - o2; float den = outw.x * d.y - outw.y * d.x; if (Mathf.Abs(den) < 1e-6f) continue;
                    float t = (w.x * d.y - w.y * d.x) / den, s = (w.x * outw.y - w.y * outw.x) / den; if (s < -0.001f || s > 1.001f || t < 0f || t > 23f || t >= best) continue;
                    float y = Mathf.Lerp(H[j].y, H[j + 1].y, s); if (Mathf.Abs(y - p.y) > 1.2f) continue;
                    best = t; got[k] = true; far[k] = t > 8f ? new Vector3(o2.x + outw.x * t, y, o2.y + outw.y * t) : p;
                }
                if (got[k]) met++;
            }
            if (met * 2 < n + 1) { near = null; return false; }
            for (int k = 0; k <= n; k++) if (!got[k])   // (past the end of the drawn edge, where a junction's own surface begins: as long as the nearest column that met it)
                {
                    int g = -1; for (int d = 1; d <= n && g < 0; d++) { if (k - d >= 0 && got[k - d]) g = k - d; else if (k + d <= n && got[k + d]) g = k + d; }
                    var v = far[g] - near[g]; far[k] = near[k] + v;
                }
            return true;
        }

        /// <summary>How far beside the mouth (from its corner c, along the end's line) the drawn road of a THIRD street begins, the other half of a divided street: 0 where none
        /// does within 7 m. What stands between (a scrap of the next street's walk) is no island in the photo: the sheet runs on to that road.</summary>
        static float SmBeside(CityMap map, Trims trims, int own, int host, Vector2 c, Vector2 al)
        {
            for (float d = 0.4f; d <= 7f; d += 0.4f)
            {
                var p = c + al * d;
                foreach (int ei in lEdges)
                {
                    if (ei == own || ei == host) continue; var ol = OutlineOf(map, trims, ei); if (ol.L == null || p.x < ol.minX || p.x > ol.maxX || p.y < ol.minZ || p.y > ol.maxZ) continue;
                    for (int i = 0; i + 1 < ol.L.Length; i++) if (InQuad(p, ol.L[i], ol.L[i + 1], ol.R[i + 1], ol.R[i])) return d + 0.3f;
                }
            }
            return 0f;
            bool InQuad(Vector2 p, Vector3 a, Vector3 b, Vector3 q, Vector3 e)
            {
                float S(Vector3 u, Vector3 v) => (v.x - u.x) * (p.y - u.z) - (v.z - u.z) * (p.x - u.x); float s0 = S(a, b), s1 = S(b, q), s2 = S(q, e), s3 = S(e, a);
                return (s0 >= 0f && s1 >= 0f && s2 >= 0f && s3 >= 0f) || (s0 <= 0f && s1 <= 0f && s2 <= 0f && s3 <= 0f);
            }
        }
        static readonly Dictionary<int, (float a, float b)> smWide = new Dictionary<int, (float a, float b)>();   // per mouth of the tile in work: the sheet's reach past either corner
        const float SmBackM = 2.2f;

        static void StreetMouthBands(CityMap map, Trims trims, Vector2 min, Vector2 max)
        {
            smWide.Clear(); if (!StreetMouthOn) return; SmBind(map);
            foreach (var kv in smAt)
            {
                var c = map.nodes[kv.Key]; if (c.x < min.x - 30f || c.x > max.x + 30f || c.y < min.y - 30f || c.y > max.y + 30f) continue; if (!SmColumns(map, trims, kv.Key, kv.Value, out var N, out var F, out var outw)) continue;
                int n = N.Length - 1; var al = new Vector2(N[n].x - N[0].x, N[n].z - N[0].z).normalized; Vector2 P(Vector3 v) => new Vector2(v.x, v.z);
                for (int k = 0; k < n; k++) Row(P(N[k]), P(N[k + 1]), P(F[k + 1]), P(F[k]), N[k], N[k + 1], F[k + 1], F[k]);
                int own = map.nodeEdges[kv.Key][0], host = svMouths[kv.Value].edge; float wa = SmBeside(map, trims, own, host, (P(N[0]) + P(F[0])) * 0.5f, -al), wb = SmBeside(map, trims, own, host, (P(N[n]) + P(F[n])) * 0.5f, al); smWide[kv.Key] = (wa, wb);
                Beside(N[0], F[0], -al, wa); Beside(N[n], F[n], al, wb);
                void Beside(Vector3 a, Vector3 f, Vector2 side, float w)
                {
                    var bk = w > 0f ? outw * SmBackM : Vector2.zero; float r = w > 0f ? w : SmSideM; Vector2 a0 = P(a) - bk, f0 = P(f);
                    if (Vector2.Dot(side, al) > 0f) Row(a0, a0 + side * r, f0 + side * r, f0, a, a, f, f); else Row(a0 + side * r, a0, f0, f0 + side * r, a, a, f, f);
                }
            }
            void Row(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Vector3 A, Vector3 B, Vector3 C, Vector3 D)
            {
                const int R = 4; for (int r = 0; r < R; r++)
                {
                    float t0 = (float)r / R, t1 = (float)(r + 1) / R; float y = Mathf.Min(Mathf.Min(Mathf.Lerp(A.y, D.y, t0), Mathf.Lerp(A.y, D.y, t1)), Mathf.Min(Mathf.Lerp(B.y, C.y, t0), Mathf.Lerp(B.y, C.y, t1)));
                    AddBand(Vector2.Lerp(a, d, t0), Vector2.Lerp(b, c, t0), Vector2.Lerp(b, c, t1), Vector2.Lerp(a, d, t1), y - SmCutM, min, max);
                }
            }
        }

        static void StreetMouths(CityMap map, Trims trims, TileMeshes tm, Vector2 min, Vector2 max)
        {
            if (!StreetMouthOn) return; SmBind(map); var o = tm.origin; var bk = buckets[(int)SlotOf(JunctionProfile, Surface.AsphaltOld)]; Vector2 U(Vector3 p) => new Vector2((p.x + o.x) / 12f, (p.z + o.z) / 12f);
            foreach (var kv in smAt)
            {
                var c = map.nodes[kv.Key]; if (c.x < min.x || c.x >= max.x || c.y < min.y || c.y >= max.y || !SmColumns(map, trims, kv.Key, kv.Value, out var N, out var F, out var outw)) continue;
                int n = N.Length - 1; var lip = Flat(outw) * 0.25f; Vector3 dn = Vector3.down * 0.012f;
                for (int k = 0; k < n; k++)
                {
                    Vector3 a = N[k] - o, b = N[k + 1] - o, d = F[k] - o, e = F[k + 1] - o; float len = 0.5f * ((d - a).magnitude + (e - b).magnitude); int R = Mathf.Clamp(Mathf.CeilToInt(len / 1.5f), 1, 12);
                    // (a hand's breadth under either street, 1 cm down: no hairline)
                    Up(a - lip + dn, b - lip + dn, b, a);
                    for (int r = 0; r < R; r++) { float t0 = (float)r / R, t1 = (float)(r + 1) / R; Up(Vector3.Lerp(a, d, t0), Vector3.Lerp(b, e, t0), Vector3.Lerp(b, e, t1), Vector3.Lerp(a, d, t1)); }
                    if (len > 0.05f) Up(d, e, e + lip + dn, d + lip + dn);
                }
                var al = Flat(new Vector2(N[n].x - N[0].x, N[n].z - N[0].z).normalized); smWide.TryGetValue(kv.Key, out var w);
                if (w.a > 0f) Beside(N[0] - o, F[0] - o, -al, w.a); else SideWalk(N[0] - o, F[0] - o, -al);
                if (w.b > 0f) Beside(N[n] - o, F[n] - o, al, w.b); else SideWalk(N[n] - o, F[n] - o, al);
                StreetMouthsLaid++;
                // (on to the other half's road: 1.2 cm down, so either street's own surface lies over it)
                void Beside(Vector3 a, Vector3 f, Vector3 side, float r)
                {
                    a += dn - Flat(outw) * SmBackM; f += dn; var s = side * r; int R = Mathf.Clamp(Mathf.CeilToInt((f - a).magnitude / 1.5f), 1, 12);
                    for (int q = 0; q < R; q++)
                    {
                        Vector3 p0 = Vector3.Lerp(a, f, (float)q / R), p1 = Vector3.Lerp(a, f, (float)(q + 1) / R);
                        if (Vector3.Dot(side, al) > 0f) Up(p0, p0 + s, p1 + s, p1); else Up(p0 + s, p0, p1, p1 + s);
                    }
                }
            }
            void Up(Vector3 a, Vector3 b, Vector3 c, Vector3 d) => bk.Up(a, b, c, d, U(a), U(b), U(c), U(d));
            // the walk's strip beside the sheet: its curb's face, its top, its outer side down to the ground
            void SideWalk(Vector3 a, Vector3 d, Vector3 side)
            {
                if ((d - a).magnitude < 0.3f) return; var w = WalkBucket; var h = Vector3.up * SmCurbM; Vector3 a1 = a + h, d1 = d + h, a2 = a1 + side * SmSideM, d2 = d1 + side * SmSideM; Vector2 G(Vector3 p) => GroundUV(true, p.x + o.x, p.z + o.z);
                float yb(Vector3 p) => Mathf.Min(p.y - 0.02f, LatticeY(map, p.x + o.x, p.z + o.z) - o.y - 0.05f); Vector3 a3 = new Vector3(a2.x, yb(a2), a2.z), d3 = new Vector3(d2.x, yb(d2), d2.z);
                w.Up(a1, d1, d2, a2, G(a1), G(d1), G(d2), G(a2)); w.Face(a - h * 0.2f, a1, d1, d - h * 0.2f, -side, G(a), G(a1), G(d1), G(d)); w.Face(a3, a2, d2, d3, side, G(a3), G(a2), G(d2), G(d3));
                var ou = (d - a).normalized; ou.y = 0f; Vector3 a4 = new Vector3(a1.x, a3.y, a1.z), d4 = new Vector3(d1.x, d3.y, d1.z); w.Face(a4, a1, a2, a3, -ou, G(a4), G(a1), G(a2), G(a3)); w.Face(d4, d1, d2, d3, ou, G(d4), G(d1), G(d2), G(d3));
            }
        }
    }
}
