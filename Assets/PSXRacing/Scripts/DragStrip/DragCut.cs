using System;
using System.Buffers;
using System.Collections.Generic;
using System.Threading;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE CITY CLEARED FOR THE DRAG STRIP (dragstrip-1225). On the tiles the strip stands on (DragSite.Tiles, 18 of 39,124) a read
    /// tile's plain arrays are changed before any mesh is made of them, so the drawn ground, its collider, the trees and the houses
    /// change together:
    ///  - the lawn goes a metre down under the paving and, round it, takes the site's own height: a level shoulder of 5 m, then a
    ///    bank no steeper than 1 in 3.5 to the ground the city had. The shoulder's surface itself (4 m cells) is added to the same
    ///    mesh: the same grass, the same sun, no edge.
    ///  - parking lots, aisles and walks end in a clean line where the site's paving begins, level with it.
    ///  - houses, drives, parked cars, lamps and trees standing on it go, with their colliders.
    ///  - two poles of the boulevard's line step out of the mouths of the drives, their wires with them.
    ///
    /// <see cref="Hook"/> is CityTileCache.Edit: called on any thread, several at once. It works on new arrays and hands them over at
    /// the end, so an exception leaves the tile as it was read (logged once; the strip then stays closed: <see cref="Failed"/>).
    /// </summary>
    public static class DragCut
    {
        sealed class Plan
        {
            public DragSite site;
            public Lazy<List<Vector2[]>> built;         // the footprints and lots standing on the site, map metres
            public int gen;
        }
        static volatile Plan plan;
        static int gens;
        static int failed; static string failWhy;
        /// <summary>A tile of this load could not be cut: the strip stays closed.</summary>
        public static bool Failed => Volatile.Read(ref failed) != 0;
        public static string FailWhy => failWhy;
        /// <summary>For the tools and the log: the last cut's time on its worker, and the longest, ms.</summary>
        public static double LastMs, WorstMs;
        public static int Cuts;
        static readonly object said = new object();
        static readonly HashSet<long> done = new HashSet<long>();

        /// <summary>From now on read tiles are cut (null: not). Called while no city stands (DragStrip).</summary>
        public static void Arm(DragSite site)
        {
            lock (said) { done.Clear(); failWhy = null; }
            Volatile.Write(ref failed, 0);
            plan = site == null ? null : new Plan { site = site, gen = ++gens, built = new Lazy<List<Vector2[]>>(() => Standing(site), LazyThreadSafetyMode.ExecutionAndPublication) };
            // (only its own hook, and first: until PC152 this put away whatever else reads a tile - KnockWorld's signs, CityTileFixes)
            Action<CityTileCache.Decoded> mine = Hook;
            CityTileCache.Edit -= mine; if (site != null) CityTileCache.Edit = mine + CityTileCache.Edit;
        }
        public static bool Armed => plan != null;
        /// <summary>The list of what stands on the site is made now, from the map as it is (DragStrip then thins the map's lists).</summary>
        internal static void Settle() { var p = plan; if (p != null) _ = p.built.Value; }
        /// <summary>A tile was cut since <see cref="Arm"/>.</summary>
        public static bool AnyCut { get { lock (said) return done.Count > 0; } }
        public static bool IsCut(int tx, int tz) { lock (said) return done.Contains(((long)tx << 24) ^ (tz & 0xFFFFFF)); }

        static void Hook(CityTileCache.Decoded d)
        {
            var p = plan;
            if (p == null || !p.site.Touches(d.tx, d.tz) || Failed) return;
            if (d.error != null || d.tm == null || d.meshes[0] == null) { Fail($"tile {d.tx},{d.tz} could not be read", null); return; }   // (the city builds it live, houses and all)
            Cut(d, p);
        }

        /// <summary>A tile of the site stands (or will stand) as the city has it: nothing more is cut, and DragStrip closes the strip.</summary>
        internal static void Fail(string why, Exception e)
        {
            if (Interlocked.Exchange(ref failed, 1) != 0) return;
            failWhy = why; Debug.LogError("[DragStrip] the strip stays closed, a city tile could not be cleared: " + why + (e != null ? "\n" + e.StackTrace : ""));
        }

        internal static bool Cut(CityTileCache.Decoded d) { var p = plan; return p != null && Cut(d, p); }

        static bool Cut(CityTileCache.Decoded d, Plan p)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            Work w;
            try { w = new Work(d, p.site, p.built.Value); w.Prepare(); }
            catch (Exception e)   // (nothing of the tile was touched yet: it stands as it was read)
            {
                Fail($"tile {d.tx},{d.tz}: {e.GetType().Name}: {e.Message}", e);
                return false;
            }
            w.Commit();
            double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            lock (said) { done.Add(((long)d.tx << 24) ^ (d.tz & 0xFFFFFF)); LastMs = ms; if (ms > WorstMs) WorstMs = ms; Cuts++; }
            return true;
        }

        // ---- what stands on the site ------------------------------------------------------------------------------
        const float BuiltM = 3f;      // a building this near the paving goes
        const float WallM = 2.6f;     // what hangs on its walls, stands at its door

        static bool OnSite(DragSite g, Vector2[] poly)
        {
            for (int i = 0; i < poly.Length; i++)
            {
                Vector2 a = poly[i], b = poly[(i + 1) % poly.Length]; int n = Mathf.Max(1, (int)((b - a).magnitude / 4f));
                for (int k = 0; k < n; k++) { var q = Vector2.Lerp(a, b, k / (float)n); var st = g.Strip(q.x, q.y); if (g.Dist(st.x, st.y) < BuiltM && st.x > g.RoadEdge(st.y)) return true; }
            }
            return false;
        }
        static bool Near(DragSite g, Vector2 c, float r) { var st = g.Strip(c.x, c.y); return g.Dist(st.x, st.y) < r; }
        public static Vector2[] BoxOf(Vector2 c, Vector2 u, float hu, float hv)
        {
            var n = new Vector2(-u.y, u.x);
            return new[] { c - u * hu - n * hv, c + u * hu - n * hv, c + u * hu + n * hv, c - u * hu + n * hv };
        }
        static Vector2[] LotOf(in CityBuildings.B b) => BoxOf(b.pos, new Vector2(Mathf.Cos(b.yaw), -Mathf.Sin(b.yaw)), b.w * 0.5f, b.d * 0.5f);

        /// <summary>The city's lots (a tool without a city gives its own).</summary>
        internal static Func<Dictionary<long, List<CityBuildings.B>>> Lots = () => CityWorld.SharedBuildings;

        /// <summary>The map's footprints and lots on the site (the map is whole before the first tile is read).</summary>
        static List<Vector2[]> Standing(DragSite g)
        {
            var l = new List<Vector2[]>();
            var map = CityMap.Loaded;
            if (map != null && map.footprints != null)
                foreach (var f in map.footprints)
                    if (f.pts != null && f.pts.Length > 2 && Near(g, f.centre, 42f) && OnSite(g, f.pts)) l.Add(f.pts);
            var lots = Lots();
            if (lots != null)
                foreach (var kv in lots)
                    foreach (var b in kv.Value)
                        if (Near(g, b.pos, 42f)) { var q = LotOf(b); if (OnSite(g, q)) l.Add(q); }
            return l;
        }
        public static bool FootprintOnSite(DragSite g, CityMap.Footprint f) => f.pts != null && f.pts.Length > 2 && Near(g, f.centre, 42f) && OnSite(g, f.pts);
        public static bool LotOnSite(DragSite g, in CityBuildings.B b) => Near(g, b.pos, 42f) && OnSite(g, LotOf(b));

        static float PolyDist(Vector2[] P, Vector2 q)
        {
            bool inn = false; float best = float.MaxValue;
            for (int i = 0, j = P.Length - 1; i < P.Length; j = i++)
            {
                Vector2 a = P[j], b = P[i], ab = b - a; float k = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                best = Mathf.Min(best, (a + ab * k - q).sqrMagnitude);
                if ((b.y > q.y) != (a.y > q.y) && q.x < (a.x - b.x) * (q.y - b.y) / (a.y - b.y) + b.x) inn = !inn;
            }
            return inn ? 0f : Mathf.Sqrt(best);
        }

        // ---- the heights --------------------------------------------------------------------------------------------
        const float Reach = 34f, HardUp = 0.045f;
        static float Sm(float a, float b, float x) { float u = Mathf.Clamp01((x - a) / (b - a)); return u * u * (3f - 2f * u); }

        /// <summary>The cars parked in the pits, for the frame-cost probe: false = tiles read from now on have none.</summary>
        public static bool Parked = System.Environment.GetEnvironmentVariable("PSX_DRAGPARK") != "0";
        /// <summary>Is this one of the pits' rows of parked cars?</summary>
        public static bool ParkRow(float s, float t) => Work.InRow(s, t);
        /// <summary>The stalls along the main aisle, taken or not.</summary>
        internal static List<(float s, float t, int nose)> AisleStalls() => Work.AisleStalls();
        internal static List<(byte car, byte paint, Vector3 at, float yaw)> AllParked(DragSite g) => Parked ? Work.AllParked(g) : new List<(byte, byte, Vector3, float)>();
        sealed class Work
        {
            readonly CityTileCache.Decoded d; readonly DragSite g; readonly Vector3 o;
            readonly List<Vector2[]> gone = new List<Vector2[]>();
            readonly Edit[] edits = new Edit[CityTileCache.MeshCount];
            Edit poles, under, signs; Edit cards;
            List<CityTrees.Tree> trees;
            readonly List<CityMeshes.Lamp> lampsGone = new List<CityMeshes.Lamp>();

            public Work(CityTileCache.Decoded dec, DragSite site, List<Vector2[]> built)
            {
                d = dec; g = site; o = dec.tm.origin;
                var c = new Vector2(o.x + 128f, o.z + 128f);
                foreach (var p in built) if ((p[0] - c).sqrMagnitude < 400f * 400f) gone.Add(p);
                foreach (var h in d.tm.houseSeats) { var q = BoxOf(h.c, h.u, h.hu, h.hv); if (OnSite(g, q)) gone.Add(q); }
            }

            Vector2 At(Vector3 local) => g.Strip((double)o.x + local.x, (double)o.z + local.z);
            bool Built(Vector3 local)
            {
                var st = At(local); if (st.x < g.RoadEdge(st.y)) return false;
                if (g.Dist(st.x, st.y) < 1f) return true;
                var q = new Vector2(o.x + local.x, o.z + local.z);
                foreach (var p in gone) if (PolyDist(p, q) < WallM) return true;
                return false;
            }

            /// <summary>How far from the paving the new shoulder reaches, m: less along the road, whose verge is the city's.</summary>
            static float Rim(float off) => 7f + 7f * Sm(3f, 14f, off);

            /// <summary>The height a point of the city's lawn takes; false: it keeps its own.</summary>
            bool LawnAt(Vector3 local, ref float y, ref Vector3 n)
            {
                var st = At(local); if (st.x < g.RoadEdge(st.y) + 0.15f) return false;   // (the road's own shoulder meets it as before)
                float ds = g.Dist(st.x, st.y); if (ds >= Reach) return false;
                // (along the road, away from the mouths, the city's own verge stays: its shoulder, its drives' flares)
                float off = st.x - g.RoadEdge(st.y), w = Rim(off) / 14f;
                float keep = Mathf.Max(Sm(16f, Reach, ds), (1f - Sm(0.4f, 9f, off)) * Sm(4f, 9f, ds));
                float sink = 0.94f * (1f - Sm(5f * w, 9f * w, ds)) + 0.06f * (1f - Sm(9f * w, 14f * w, ds));
                y = Mathf.Lerp(g.Lawn(st.x, st.y), y + o.y, keep) - sink - o.y;
                n = Vector3.Lerp(g.LawnNormal(st.x, st.y), n, keep).normalized;
                return true;
            }
            /// <summary>How far what stands on the city's surface moves with it (a lot, its curbs, a lamp, a parked car), m. Beside the site's
            /// paving a lot ends up level with it; its curbs keep their height over it.</summary>
            float Lift(Vector3 local, out float hidden)
            {
                hidden = 0f;
                var st = At(local); if (st.x < g.RoadEdge(st.y) + 0.4f) return 0f;
                float ds = g.Dist(st.x, st.y); if (ds >= Reach) return 0f;
                // (the road a lot opens on keeps its own height, and so does the lot's end there)
                float keep = Mathf.Max(Sm(16f, Reach, ds), 1f - Sm(0.4f, 9f, st.x - g.RoadEdge(st.y)));
                if (!was.At(local.x, local.z, out float y, out bool lawn)) y = g.CityGround(st.x, st.y) - o.y;
                if (lawn && local.y < y - 0.03f) hidden = 0.2f * (1f - Sm(18f, 24f, ds));   // (a footing under the lawn stays under the new shoulder)
                return (g.Lawn(st.x, st.y) - o.y + HardUp - y) * (1f - keep);
            }
            bool HardAt(Vector3 local, ref float y)
            {
                float was0 = y; y += Lift(local, out float hid) - hid;
                // (a curb that meets the site's paving comes down to it, as at any driveway: its end at the edge line was a 14 cm step under a wheel)
                var st = At(local); float off = st.x - g.RoadEdge(st.y); if (off > 4f && g.Dist(st.x, st.y) is float ds && ds < DropM) { float low = g.Lawn(st.x, st.y) - o.y + HardUp; if (y > low) y = Mathf.Lerp(y, low + (y - low) * Sm(0.2f, DropM, ds), Sm(4f, 9f, off)); }
                return y != was0;
            }
            const float DropM = 3.5f;

            /// <summary>The tile's surface as it was read: lawn and lots, by triangle.</summary>
            sealed class Was
            {
                const float Cell = 4f; const int N = 66;
                readonly List<int>[] bins = new List<int>[N * N]; readonly List<(Vector3 a, Vector3 b, Vector3 c, bool lawn)> tris = new List<(Vector3, Vector3, Vector3, bool)>();
                static int B(float v) => Mathf.Clamp((int)(v / Cell) + 1, 0, N - 1);
                public void Add(CityTileCache.MeshArrays m, int sub, bool lawn, Func<Vector3, bool> want)
                {
                    var I = m.idx[sub]; int n = m.idxN[sub];
                    for (int k = 0; k + 2 < n; k += 3)
                    {
                        Vector3 a = m.v[I[k]], b = m.v[I[k + 1]], c = m.v[I[k + 2]];
                        if ((b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z) > -1e-5f || !want((a + b + c) / 3f)) continue;   // (upward faces)
                        int x0 = B(Mathf.Min(a.x, Mathf.Min(b.x, c.x))), x1 = B(Mathf.Max(a.x, Mathf.Max(b.x, c.x))), z0 = B(Mathf.Min(a.z, Mathf.Min(b.z, c.z))), z1 = B(Mathf.Max(a.z, Mathf.Max(b.z, c.z)));
                        for (int j = z0; j <= z1; j++) for (int i = x0; i <= x1; i++) (bins[j * N + i] ??= new List<int>(8)).Add(tris.Count);
                        tris.Add((a, b, c, lawn));
                    }
                }
                public bool One(float x, float z, out float y, out bool lawn)
                {
                    y = float.MinValue; lawn = false; var l = bins[B(z) * N + B(x)]; if (l == null) return false;
                    foreach (int k in l)
                    {
                        var (a, b, c, g) = tris[k]; float d = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
                        float u = ((x - a.x) * (c.z - a.z) - (c.x - a.x) * (z - a.z)) / d, v = ((b.x - a.x) * (z - a.z) - (x - a.x) * (b.z - a.z)) / d;
                        if (u < -2e-3f || v < -2e-3f || u + v > 1.002f) continue;
                        float h = a.y + u * (b.y - a.y) + v * (c.y - a.y); if (h > y) { y = h; lawn = g; }
                    }
                    return y > float.MinValue;
                }
                public bool At(float x, float z, out float y, out bool lawn)
                {
                    if (One(x, z, out y, out lawn)) return true;
                    // (a curb's own strip lies between the lot and the lawn: the surface either side of it)
                    float sum = 0f; int n = 0; lawn = false;
                    for (float r = 0.3f; r < 1.3f && n == 0; r += 0.45f)
                        for (int k = 0; k < 8; k++) { float a = k * Mathf.PI / 4f; if (One(x + r * Mathf.Cos(a), z + r * Mathf.Sin(a), out float h, out _)) { sum += h; n++; } }
                    y = n > 0 ? sum / n : 0f; return n > 0;
                }
                public bool Paved(float x, float z) => One(x, z, out _, out bool lawn) && !lawn;
            }
            readonly Was was = new Was();

            public void Prepare()
            {
                bool Close(Vector3 p) { var st = At(p); return st.x > g.RoadEdge(st.y) - 1f && g.Dist(st.x, st.y) < Reach + 8f; }
                int lawnSub = Array.IndexOf(d.tm.groundSlots, CityMeshes.Slot.Ground); if (lawnSub >= 0) was.Add(d.meshes[0], lawnSub, true, Close);
                if (d.meshes[1] != null) for (int s = 0; s < d.meshes[1].subs; s++) was.Add(d.meshes[1], s, false, p => { var st = At(p); return st.x > g.RoadEdge(st.y) + 0.4f && Close(p); });
                Ground(); Roads(); Kerbs(); Lamps();
                Walls(6); Walls(7);
                foreach (int i in new[] { 5, 9, 10, 11, 12, 13 }) OffSite(i);
                Trees(); Poles();
            }

            // the lawn, the walks and the lots' aprons, and the shoulder
            void Ground()
            {
                var m = d.meshes[0]; var e = edits[0] = new Edit(m);
                int lawnSub = Array.IndexOf(d.tm.groundSlots, CityMeshes.Slot.Ground);
                for (int s = 0; s < e.subs; s++) if (s != lawnSub) Hard(e, s, 0.02f, false);
                if (lawnSub < 0) return;
                var hard = new HashSet<int>();
                for (int s = 0; s < e.subs; s++) if (s != lawnSub) foreach (int i in e.idx[s]) hard.Add(i);
                var seen = new Dictionary<int, int>(); var L = e.idx[lawnSub];
                for (int k = 0; k < L.Count; k++)
                {
                    int i = L[k];
                    if (!seen.TryGetValue(i, out int j))
                    {
                        float y = e.v[i].y; var n = e.nrm.Count > i ? e.nrm[i] : Vector3.up; j = i;
                        if (LawnAt(e.v[i], ref y, ref n))
                        {
                            if (hard.Contains(i)) j = e.Copy(i);   // (a corner the lawn shares with a walk: each its own height)
                            var p = e.v[j]; p.y = y; e.v[j] = p; if (e.nrm.Count > j) e.nrm[j] = n;
                        }
                        seen[i] = j;
                    }
                    L[k] = j;
                }
                // the shoulder: 4 m cells round the paving, those whose middle is on this tile
                int ns = g.GridS, nt = g.GridT; var at = new Dictionary<int, int>(); float ts = CityMeshes.TileSize;
                var near = L.Count > 0 ? L[0] : 0;
                int Node(int i, int j)
                {
                    int key = j * ns + i; if (at.TryGetValue(key, out int q)) return q;
                    var st = g.Node(i, j); float ds = g.Dist(st.x, st.y), y = g.Lawn(st.x, st.y) - 0.5f * Mathf.Clamp01((ds - Rim(st.x - g.RoadEdge(st.y))) / 4f);
                    var w = g.World(st.x, st.y, y); var here = new Vector3(w.x - o.x, 0f, w.z - o.z);
                    if (was.One(here.x, here.z, out float on, out bool grass) && !grass) { here.y = on; w.y = Mathf.Min(w.y, on + Lift(here, out _) + o.y - 0.06f); }   // (under a lot)
                    q = e.Copy(near);                       // (any other stream: as the lawn's here)
                    e.v[q] = new Vector3(w.x - o.x, w.y - o.y, w.z - o.z);
                    if (e.nrm.Count > q) e.nrm[q] = g.LawnNormal(st.x, st.y);
                    if (e.uv[0].Count > q) e.uv[0][q] = new Vector4(w.x / LawnTile, w.z / LawnTile, 0f, 0f);
                    at[key] = q; return q;
                }
                for (int j = 0; j < nt - 1; j++)
                    for (int i = 0; i < ns - 1; i++)
                    {
                        var c = g.Node(i, j) + new Vector2(g.Step * 0.5f, g.Step * 0.5f); var w = g.World(c.x, c.y, 0f);
                        if (w.x < o.x || w.z < o.z || w.x >= o.x + ts || w.z >= o.z + ts) continue;
                        float lo = float.MaxValue, hi = float.MinValue; bool site = false, curb = false;
                        for (int a = 0; a < 4; a++) { var st = g.Node(i + (a & 1), j + (a >> 1)); float ds = g.Dist(st.x, st.y); lo = Mathf.Min(lo, ds); hi = Mathf.Max(hi, ds); float off = st.x - g.RoadEdge(st.y); site |= off > 0f; curb |= off < 4f; }
                        if (lo >= (curb ? 11f : 17.9f) || hi <= -4f || !site) continue;
                        if (lo > 0.5f)      // (all of it under a lot: the lot is the ground there)
                        {
                            bool lot = true;
                            for (int a = 0; a < 9 && lot; a++) { var st = g.Node(i, j) + new Vector2(g.Step * 0.5f * (a % 3), g.Step * 0.5f * (a / 3)); var q = g.World(st.x, st.y, 0f); lot = was.Paved(q.x - o.x, q.z - o.z); }
                            if (lot) continue;
                        }
                        int p00 = Node(i, j), p10 = Node(i + 1, j), p01 = Node(i, j + 1), p11 = Node(i + 1, j + 1);
                        L.Add(p00); L.Add(p10); L.Add(p11); L.Add(p00); L.Add(p11); L.Add(p01);
                    }
            }
            /// <summary>The lawn's picture: metres a turn (CityMeshes lays it by the world).</summary>
            const float LawnTile = 24f;

            void Roads()
            {
                var m = d.meshes[1]; if (m == null) return;
                var e = edits[1] = new Edit(m);
                for (int s = 0; s < e.subs; s++) Hard(e, s, 0.02f, true);
            }

            /// <summary>The walk round a building that is gone (the lawn has a hole under it: only where the new shoulder lies).</summary>
            bool Skirt(Vector3 a, Vector3 b, Vector3 c)
            {
                var m = (a + b + c) / 3f; foreach (var q in new[] { a, b, c }) { var st = At(q); if (g.Dist(st.x, st.y) > Rim(st.x - g.RoadEdge(st.y)) + 0.8f) return false; }
                foreach (var p in gone) if (PolyDist(p, new Vector2(o.x + m.x, o.z + m.z)) < 11f) return true;
                return false;
            }

            /// <summary>A paved submesh: ends at the site's paving, lies level with it beside it.</summary>
            void Hard(Edit e, int sub, float from, bool road)
            {
                var I = e.idx[sub]; var o2 = new List<int>(I.Count); var todo = new Stack<(int, int, int)>(); var moved = new Dictionary<int, int>(); bool any = false;
                float D(int i) { var st = At(e.v[i]); return st.x < g.RoadEdge(st.y) + 0.4f ? 99f : g.Dist(st.x, st.y); }
                int Move(int i)
                {
                    if (moved.TryGetValue(i, out int j)) return j;
                    float y = e.v[i].y; j = i;
                    if (HardAt(e.v[i], ref y)) { j = e.Copy(i); var p = e.v[j]; p.y = y; e.v[j] = p; }
                    return moved[i] = j;
                }
                var mids = new Dictionary<long, int>();
                int Mid(int a, int b) { long k = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a; if (!mids.TryGetValue(k, out int q)) mids[k] = q = e.Mix(a, b, 0.5f); return q; }
                var cuts = new Dictionary<long, int>();
                int CutAt(int a, int b, float da, float db)
                {
                    if (a > b) { (a, b) = (b, a); (da, db) = (db, da); }
                    long k = ((long)a << 32) | (uint)b; if (!cuts.TryGetValue(k, out int q)) cuts[k] = q = e.Mix(a, b, Mathf.Clamp01((from - da) / (db - da))); return q;
                }
                bool walk = !road && gone.Count > 0 && d.tm.groundSlots[sub] == CityMeshes.Slot.Pavement;
                for (int k = 0; k + 2 < I.Count; k += 3)
                {
                    float da = D(I[k]), db = D(I[k + 1]), dc = D(I[k + 2]);
                    if (walk && da < 60f && Skirt(e.v[I[k]], e.v[I[k + 1]], e.v[I[k + 2]])) { any = true; continue; }
                    if (Mathf.Min(da, Mathf.Min(db, dc)) > 43f - 1f && !Long(e, I[k], I[k + 1], I[k + 2])) { o2.Add(I[k]); o2.Add(I[k + 1]); o2.Add(I[k + 2]); continue; }
                    any = true; todo.Push((I[k], I[k + 1], I[k + 2]));
                    while (todo.Count > 0)
                    {
                        var (a, b, c) = todo.Pop(); da = D(a); db = D(b); dc = D(c);
                        if (Mathf.Min(da, Mathf.Min(db, dc)) < 42f)
                        {
                            float ab = Flat(e, a, b), bc = Flat(e, b, c), ca = Flat(e, c, a); const float Max2 = 6f * 6f;
                            if (ab > Max2 && ab >= bc && ab >= ca) { int q = Mid(a, b); todo.Push((a, q, c)); todo.Push((q, b, c)); continue; }
                            if (bc > Max2 && bc >= ca) { int q = Mid(b, c); todo.Push((a, b, q)); todo.Push((a, q, c)); continue; }
                            if (ca > Max2) { int q = Mid(c, a); todo.Push((a, b, q)); todo.Push((q, b, c)); continue; }
                        }
                        bool ia = da > from, ib = db > from, ic = dc > from; int n = (ia ? 1 : 0) + (ib ? 1 : 0) + (ic ? 1 : 0);
                        if (n == 0) continue;
                        if (n == 3) { o2.Add(Move(a)); o2.Add(Move(b)); o2.Add(Move(c)); continue; }
                        while (!(n == 1 ? ia : !ia)) { (a, b, c) = (b, c, a); (da, db, dc) = (db, dc, da); (ia, ib, ic) = (ib, ic, ia); }   // (a is the one alone)
                        int u = CutAt(a, b, da, db), v = CutAt(a, c, da, dc);
                        if (n == 1) { o2.Add(Move(a)); o2.Add(Move(u)); o2.Add(Move(v)); }
                        else { o2.Add(Move(u)); o2.Add(Move(b)); o2.Add(Move(c)); o2.Add(Move(u)); o2.Add(Move(c)); o2.Add(Move(v)); }
                    }
                }
                if (any) e.idx[sub] = o2;
            }
            static float Flat(Edit e, int a, int b) { float x = e.v[a].x - e.v[b].x, z = e.v[a].z - e.v[b].z; return x * x + z * z; }
            static bool Long(Edit e, int a, int b, int c) => Flat(e, a, b) > 900f || Flat(e, b, c) > 900f || Flat(e, c, a) > 900f;   // (a big one may have the site in its middle)

            // the faces under the pavings' edges: with their upper corner
            void Kerbs()
            {
                var m = d.meshes[3]; if (m == null) return;
                var e = edits[3] = new Edit(m); var top = new Dictionary<long, float>();
                long Key(Vector3 p) => ((long)Mathf.RoundToInt(p.x * 50f) << 32) ^ (uint)Mathf.RoundToInt(p.z * 50f);
                for (int i = 0; i < e.v.Count; i++) { long k = Key(e.v[i]); if (!top.TryGetValue(k, out float y) || y < e.v[i].y) top[k] = e.v[i].y; }
                Filter(e, p => { var st = At(p); return st.x > g.RoadEdge(st.y) + 0.4f && g.Dist(st.x, st.y) < 0.3f; });
                for (int i = 0; i < e.v.Count; i++)
                {
                    var p = e.v[i]; float y0 = top[Key(p)], y = y0;
                    if (HardAt(p, ref y)) { p.y += y - y0; e.v[i] = p; }
                }
            }

            void Lamps()
            {
                var keep = new List<CityMeshes.Lamp>(); var lift = new List<(Vector2 at, float by)>();
                foreach (var l in d.tm.lamps)
                {
                    var st = At(l.foot); float ds = g.Dist(st.x, st.y);
                    if (st.x > g.RoadEdge(st.y) && (ds < 1.2f || Built(l.foot))) { lampsGone.Add(l); continue; }
                    var q = l; float y = q.foot.y;
                    if (HardAt(q.foot, ref y)) { float by = y - q.foot.y; q.foot.y += by; q.head.y += by; lift.Add((new Vector2(l.foot.x, l.foot.z), by)); }
                    keep.Add(q);
                }
                lamps = keep;
                var m = d.meshes[8]; if (m == null || (lampsGone.Count == 0 && lift.Count == 0)) return;
                var e = edits[8] = new Edit(m);
                Filter(e, p => { foreach (var l in lampsGone) if (NearLamp(l, p)) return true; return false; });
                for (int i = 0; i < e.v.Count; i++)
                {
                    var p = e.v[i]; float best = 9f, by = 0f;
                    foreach (var l in lift) { float r = (new Vector2(p.x, p.z) - l.at).sqrMagnitude; if (r < best) { best = r; by = l.by; } }
                    if (by != 0f) { p.y += by; e.v[i] = p; }
                }
            }
            List<CityMeshes.Lamp> lamps;
            static bool NearLamp(in CityMeshes.Lamp l, Vector3 p)
            {
                Vector2 a = new Vector2(l.foot.x, l.foot.z), ab = new Vector2(l.head.x, l.head.z) - a, q = new Vector2(p.x, p.z);
                float k = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f)); return (a + ab * k - q).sqrMagnitude < 1.4f * 1.4f;
            }

            void Walls(int i)
            {
                var m = d.meshes[i]; if (m == null || gone.Count == 0) return;
                Filter(edits[i] = new Edit(m), Built);
            }
            void OffSite(int i)
            {
                var m = d.meshes[i]; if (m == null) return;
                bool On(Vector3 p) { var st = At(p); return st.x > g.RoadEdge(st.y) + 0.4f && g.Dist(st.x, st.y) < 0.5f; }
                bool any = false; for (int k = 0; k < m.n && !any; k++) any = On(m.v[k]);
                if (any) Filter(edits[i] = new Edit(m), On);
            }
            static void Filter(Edit e, Func<Vector3, bool> gone)
            {
                for (int s = 0; s < e.subs; s++)
                {
                    var I = e.idx[s]; int w = 0;
                    for (int k = 0; k + 2 < I.Count; k += 3)
                    {
                        int a = I[k], b = I[k + 1], c = I[k + 2];
                        if (gone((e.v[a] + e.v[b] + e.v[c]) / 3f)) continue;
                        I[w++] = a; I[w++] = b; I[w++] = c;
                    }
                    I.RemoveRange(w, I.Count - w);
                }
            }

            void Trees()
            {
                var tt = d.trees != null ? d.trees.tt : null; if (tt == null) return;
                if (tt.trees.Count > 0)
                {
                    trees = new List<CityTrees.Tree>(tt.trees.Count); bool any = false;
                    foreach (var t in tt.trees)
                    {
                        var p = t.foot - o; var st = At(p); float ds = g.Dist(st.x, st.y);
                        if (st.x > g.RoadEdge(st.y) && (ds < 4.5f || Built(p) || DragStrip.HidesSign(st) || DragStrip.OnFence(st))) { any = true; continue; }
                        var q = t;
                        if (ds < Reach && st.x > g.RoadEdge(st.y)) { q.foot.y += Lift(p, out _) - HardUp; any = true; }
                        trees.Add(q);
                    }
                    if (!any) trees = null;
                    else
                    {
                        var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var ix = new List<int>();
                        if (trees.Count > 0) CityTrees.CardData(trees, tt.tx, tt.tz, v, n, uv, ix);
                        cards = new Edit(1); cards.v.AddRange(v); cards.nrm.AddRange(n); foreach (var a in uv) cards.uv[0].Add(a); cards.dim[0] = 2; cards.idx[0].AddRange(ix);
                    }
                }
                if (d.trees.under != null)
                {
                    under = new Edit(d.trees.under);
                    Filter(under, p => { var st = At(p); return st.x > g.RoadEdge(st.y) && g.Dist(st.x, st.y) < 3f; });
                    for (int i = 0; i < under.v.Count; i++)
                    {
                        var p = under.v[i]; var st = At(p); float ds = g.Dist(st.x, st.y); if (ds >= Reach || st.x < g.RoadEdge(st.y)) continue;
                        p.y += Lift(p, out _); under.v[i] = p;
                    }
                }
            }

            // two poles of the boulevard's line step out of the drives' mouths
            float Along(Vector3 local)
            {
                var st = At(local); float off = st.x - g.RoadEdge(st.y); if (off < -14f || off > 16f) return 0f;
                float by = 0f;
                foreach (var m in g.Poles)
                {
                    float u = st.y - m.t; if (Mathf.Abs(u) < 4f) { by += m.by; continue; }
                    if (u < 0 && st.y > m.from + 3f) by += m.by * Mathf.InverseLerp(m.from + 3f, m.t - 4f, st.y);
                    else if (u > 0 && st.y < m.to - 3f) by += m.by * Mathf.InverseLerp(m.to - 3f, m.t + 4f, st.y);
                }
                return by;
            }
            Vector3 Slide(Vector3 local) { float by = Along(local); return by == 0f ? local : local + g.Right * by; }
            void Poles()
            {
                if (d.trees == null || d.trees.tt == null || d.trees.tt.poles == null || d.trees.poles == null) return;
                bool any = false; var m = d.trees.poles;
                for (int i = 0; i < m.n && !any; i++) any = Along(m.v[i]) != 0f;
                if (!any) return;
                poles = new Edit(m); for (int i = 0; i < poles.v.Count; i++) poles.v[i] = Slide(poles.v[i]);
            }

            /// <summary>Everything is worked out: hand it over. Nothing here can fail.</summary>
            public void Commit()
            {
                for (int i = 0; i < edits.Length; i++) edits[i]?.Into(d.meshes[i]);
                var tm = d.tm;
                tm.lamps.Clear(); tm.lamps.AddRange(lamps);
                tm.solids.RemoveAll(b => Built(b.center));
                tm.houseSeats.RemoveAll(h => { var c = new Vector3(h.c.x - o.x, 0f, h.c.y - o.z); return Built(c); });
                tm.houseBoxes.RemoveAll(h => { var c = new Vector3(h.c.x - o.x, 0f, h.c.y - o.z); return Built(c); });
                Things(tm.props);
                Park(tm.props);
                var tt = d.trees != null ? d.trees.tt : null; if (tt == null) return;
                if (trees != null)
                {
                    tt.trees.Clear(); tt.trees.AddRange(trees);
                    if (trees.Count == 0) { d.trees.trees?.Release(); d.trees.trees = null; }
                    else if (d.trees.trees != null) cards.Into(d.trees.trees);
                }
                if (under != null) under.Into(d.trees.under);
                if (tt.poles != null)
                {
                    if (poles != null)
                    {
                        poles.Into(d.trees.poles);
                        for (int i = 0; i < tt.poles.poles.Count; i++) { var p = tt.poles.poles[i]; float by = Along(p.foot - o); if (by != 0f) { p.foot += g.Right * by; p.lens += g.Right * by; tt.poles.poles[i] = p; } }
                        for (int i = 0; i < tt.poles.heads.Count; i++) tt.poles.heads[i] = Slide(tt.poles.heads[i] - o) + o;
                    }
                    Things(tt.poles.props);
                }
            }
            // ---- the pits: cars of the evening's other drivers -----------------------------------------------------------
            // (rows nose to nose with an aisle between them: t of the row, which way the noses point, from s to s, how full it is at its near end)
            static readonly (float t, int nose, float a, float b, float full)[] Rows =
            {
                (-133.2f, -1, 22f, 640f, 0.72f), (-138.7f, 1, 22f, 640f, 0.60f), (-155.2f, -1, 22f, 600f, 0.66f), (-160.7f, 1, 22f, 600f, 0.52f),
                (-173.2f, -1, 30f, 470f, 0.42f), (-178.7f, 1, 30f, 470f, 0.34f), (-76.2f, -1, 300f, 560f, 0.24f), (-81.7f, 1, 300f, 560f, 0.20f),
            };
            const float StallM = 3.15f;
            // (the city's twelve places hold nine models: a place twice in that list is the same car)
            static readonly int[] Model = { 0, 1, 2, 3, 4, 5, 6, 0, 4, 2, 7, 8 };
            internal static bool InRow(float s, float t) { foreach (var r in Rows) if (s > r.a - 1f && s < r.b + 1f && Mathf.Abs(t - r.t) < 3.4f) return true; for (int i = 0; i < Waits; i++) { WaitsAt(i, out float s1, out float t1); if (Mathf.Abs(s - s1) < 1.6f && Mathf.Abs(t - t1) < 3.9f) return true; } return false; }
            /// <summary>Who waits for a later class: three in the row on the left of the line, the others in the two outer rows of the block behind, where nobody drives. (12-30: four
            /// stood in the third row from the left; that one is the other car's now, beside the player, DragRival.Beside.)</summary>
            const int Waits = 9;
            static void WaitsAt(int i, out float s, out float t)
            {
                if (i < 3) { s = -47.05f; t = -65f - 6.2f * i; return; }
                t = -130f - 6.2f * ((i - 3) / 2); int row = (i - 3) & 1; float u = (-105f - t) / 84f; s = Mathf.Lerp(-61f + 3.2f * (row + 0.5f), -57f + 2.75f * (row + 0.5f), u);   // (tools/dragstrip/layout.py, row)
            }
            /// <summary>Parked cars like those of the city's lots (CityPropKit draws them and gives each a box; nothing of it is baked). The ways through
            /// the pits, the masts and the place he is set down on stay free.</summary>
            void Park(List<CityPropKit.Placement> l)
            {
                if (!DragCut.Parked) return; float ts = CityMeshes.TileSize;
                foreach (var c in AllParked(g))
                    if (Mathf.FloorToInt(c.at.x / ts) == d.tx && Mathf.FloorToInt(c.at.z / ts) == d.tz)
                        // (as CityPropKit.ParkCar writes it, twelve cars in four paints, level; written here because that class starts up with calls no worker should make)
                        l.Add(new CityPropKit.Placement { kind = (byte)(CityPropKit.ParkedFirst + c.car), pos = c.at - o, yaw = c.yaw, length = 0f, tint = new Color32(128, 128, c.paint, 255) });
            }
            /// <summary>The way back to the line crosses here; and his own place.</summary>
            static bool KeptFree(float s, float t) => s > 258f && s < 280f || (new Vector2(s, t) - new Vector2(150f, -158f)).sqrMagnitude < 121f;
            internal static List<(float s, float t, int nose)> AisleStalls()
            {
                var l = new List<(float, float, int)>(); for (int r = 1; r <= 2; r++) { var q = Rows[r]; int n = (int)((q.b - q.a) / StallM); for (int i = 0; i < n; i++) { float s = q.a + (i + 0.5f) * StallM; if (!KeptFree(s, q.t)) l.Add((s, q.t, q.nose)); } } return l;
            }
            /// <summary>Every parked car of the site, the same list each time it is asked for.</summary>
            internal static List<(byte car, byte paint, Vector3 at, float yaw)> AllParked(DragSite g)
            {
                var l = new List<(byte, byte, Vector3, float)>(400); int[] over = null; var right = new Vector2(g.Right.x, g.Right.z);
                for (int r = 0; r < Rows.Length; r++)
                {
                    var q = Rows[r]; int n = (int)((q.b - q.a) / StallM); var row = new int[n]; for (int i = 0; i < n; i++) row[i] = -1; if (r % 2 == 0) over = null;   // (over: the row nose to nose with this one)
                    for (int i = 0; i < n; i++)
                    {
                        float s = q.a + (i + 0.5f) * StallM; uint h = Mix((uint)(r * 7919 + i)), club = Mix((uint)(r * 104729 + i / 6 + 77));
                        if (KeptFree(s, q.t)) continue;
                        float full = q.full * Mathf.Lerp(1f, 0.18f, Mathf.Clamp01((s - 180f) / 330f)) * (0.35f + 1.3f * (club & 255) / 255f);
                        if ((h & 1023) / 1023f > full) continue;
                        // the car: none like the two before it in the row, nor like the three across. Worked out for the whole row in every tile, so that two tiles agree
                        uint pick = Mix(h) % 48u; int car = 0;
                        for (uint k = 0; k < 24u; k++, pick = (pick + 5u) % 48u)
                        {
                            car = Model[pick % 12u]; bool seen = i > 0 && row[i - 1] == car || i > 1 && row[i - 2] == car; for (int j = i - 1; over != null && j <= i + 1 && !seen; j++) seen = j >= 0 && j < over.Length && over[j] == car; if (!seen) break;
                        }
                        row[i] = car;
                        float along = s + ((h >> 10 & 63) / 63f - 0.5f) * 0.34f, across = q.t + ((h >> 16 & 63) / 63f - 0.5f) * 0.5f;
                        var w = g.World(along, across, 0f); w.y = DragTree.Foot(g, along, across); var dir = right * q.nose; float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg + ((h >> 22 & 63) / 63f - 0.5f) * 3.4f;
                        l.Add(((byte)(pick % 12u), (byte)(pick / 12u), w, yaw));
                    }
                    over = row;
                }
                // the painted rows nobody drives in: cars of the classes that are called later, nose to the track
                int[] last = { -1, -1 };
                for (int i = 0; i < Waits; i++)
                {
                    uint h = Mix((uint)(i * 6151 + 409)), pick = Mix(h) % 48u; int car = 0;
                    for (uint k = 0; k < 24u; k++, pick = (pick + 5u) % 48u) { car = Model[pick % 12u]; if (car != last[0] && car != last[1] && car != 5) break; }   // (5: the off-roader stays in the pits)
                    last[1] = last[0]; last[0] = car;
                    WaitsAt(i, out float s, out float t); t -= (h & 63) / 63f * 0.7f;
                    var w = g.World(s + ((h >> 6 & 63) / 63f - 0.5f) * 0.3f, t, 0f); w.y = DragTree.Foot(g, s, t);
                    l.Add(((byte)(pick % 12u), (byte)(pick / 12u), w, Mathf.Atan2(right.x, right.y) * Mathf.Rad2Deg + ((h >> 12 & 63) / 63f - 0.5f) * 2f));
                }
                return l;
            }
            static uint Mix(uint x) { x ^= x >> 16; x *= 0x7feb352du; x ^= x >> 15; x *= 0x846ca68bu; return x ^ x >> 16; }

            void Things(List<CityPropKit.Placement> l)
            {
                l.RemoveAll(p => { var st = At(p.pos); return st.x > g.RoadEdge(st.y) && (g.Dist(st.x, st.y) < 2.2f || Built(p.pos)); });
                for (int i = 0; i < l.Count; i++)
                {
                    var p = l[i]; var st = At(p.pos);
                    if (!was.At(p.pos.x, p.pos.z, out float on, out _) || Mathf.Abs(p.pos.y - on) > 0.5f) continue;   // (on a wall, on a roof, out of reach)
                    float y = p.pos.y; if (HardAt(p.pos, ref y)) { p.pos.y = y; l[i] = p; }
                }
            }
        }

        /// <summary>A mesh's arrays as lists that can grow, and back into the pool's arrays.</summary>
        sealed class Edit
        {
            public readonly List<Vector3> v = new List<Vector3>(), nrm = new List<Vector3>();
            readonly List<Vector4> tan = new List<Vector4>(); readonly List<Color32> col = new List<Color32>();
            public readonly List<Vector4>[] uv = { new List<Vector4>(), new List<Vector4>(), new List<Vector4>(), new List<Vector4>() };
            public readonly byte[] dim = new byte[4];
            public readonly int subs; public readonly List<int>[] idx;

            public Edit(int n) { subs = n; idx = new List<int>[n]; for (int i = 0; i < n; i++) idx[i] = new List<int>(); }
            public Edit(CityTileCache.MeshArrays m) : this(m.subs)
            {
                int n = m.n;
                v.AddRange(new ArraySegment<Vector3>(m.v, 0, n));
                if (m.nrm != null) nrm.AddRange(new ArraySegment<Vector3>(m.nrm, 0, n));
                if (m.tan != null) tan.AddRange(new ArraySegment<Vector4>(m.tan, 0, n));
                if (m.col != null) col.AddRange(new ArraySegment<Color32>(m.col, 0, n));
                for (int c = 0; c < 4; c++)
                {
                    dim[c] = m.uvDim[c]; var l = uv[c]; if (m.uv[c] != null) l.Capacity = n + 256;
                    if (m.uv[c] is Vector2[] a2) for (int i = 0; i < n; i++) l.Add(a2[i]);
                    else if (m.uv[c] is Vector3[] a3) for (int i = 0; i < n; i++) l.Add(a3[i]);
                    else if (m.uv[c] is Vector4[] a4) for (int i = 0; i < n; i++) l.Add(a4[i]);
                }
                for (int s = 0; s < subs; s++) idx[s].AddRange(new ArraySegment<int>(m.idx[s], 0, m.idxN[s]));
            }
            public int Copy(int i)
            {
                v.Add(v[i]); if (nrm.Count > 0) nrm.Add(nrm[i]); if (tan.Count > 0) tan.Add(tan[i]); if (col.Count > 0) col.Add(col[i]);
                for (int c = 0; c < 4; c++) if (uv[c].Count > 0) uv[c].Add(uv[c][i]);
                return v.Count - 1;
            }
            public int Mix(int a, int b, float k)
            {
                v.Add(Vector3.LerpUnclamped(v[a], v[b], k)); if (nrm.Count > 0) nrm.Add(Vector3.LerpUnclamped(nrm[a], nrm[b], k).normalized);
                if (tan.Count > 0) tan.Add(tan[a]); if (col.Count > 0) col.Add(Color32.LerpUnclamped(col[a], col[b], k));
                for (int c = 0; c < 4; c++) if (uv[c].Count > 0) uv[c].Add(Vector4.LerpUnclamped(uv[c][a], uv[c][b], k));
                return v.Count - 1;
            }
            static T[] Rent<T>(List<T> l) { if (l.Count == 0) return null; var a = ArrayPool<T>.Shared.Rent(l.Count); l.CopyTo(a); return a; }
            public void Into(CityTileCache.MeshArrays m)
            {
                bool grown = v.Count > 0 && m.hasBounds; var b = m.bounds;
                if (grown) for (int i = 0; i < v.Count; i++) b.Encapsulate(v[i]);
                m.Release();
                m.n = v.Count; m.u32 = v.Count > 65535; m.subs = subs; m.v = Rent(v) ?? ArrayPool<Vector3>.Shared.Rent(1); m.nrm = Rent(nrm); m.tan = Rent(tan); m.col = Rent(col); if (grown) m.bounds = b;
                for (int c = 0; c < 4; c++)
                {
                    int n = uv[c].Count; m.uvDim[c] = n > 0 ? dim[c] : (byte)0; if (n == 0) continue;
                    if (dim[c] == 2) { var a = ArrayPool<Vector2>.Shared.Rent(n); for (int i = 0; i < n; i++) a[i] = uv[c][i]; m.uv[c] = a; }
                    else if (dim[c] == 3) { var a = ArrayPool<Vector3>.Shared.Rent(n); for (int i = 0; i < n; i++) a[i] = uv[c][i]; m.uv[c] = a; }
                    else { var a = ArrayPool<Vector4>.Shared.Rent(n); uv[c].CopyTo(a); m.uv[c] = a; }
                }
                m.idx = new int[subs][]; m.idxN = new int[subs];
                for (int s = 0; s < subs; s++) { m.idxN[s] = idx[s].Count; m.idx[s] = ArrayPool<int>.Shared.Rent(Math.Max(1, idx[s].Count)); idx[s].CopyTo(m.idx[s]); }
            }
        }
    }
}
