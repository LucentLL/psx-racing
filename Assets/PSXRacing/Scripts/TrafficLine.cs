using System.Collections.Generic;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing
{
    /// <summary>
    /// THE LINE A CITY RACE'S TRAFFIC DRIVES (HISROWS 12-21, LAB row TRAFFIC BENDS, NOT KINKS; the owner, PC90, 12-01:
    /// "Traffic drives worse. They take turns at 90 degree angles.").
    ///
    /// The traffic's lanes hang off the race line, and the race line is the map's own polyline: at a junction it turns a
    /// 90 degree corner inside two 4 m waypoints, and at a one-way split it steps up to 6 m sideways and back. A car whose
    /// lane is that line plus an offset pivots at the corner. The row's first version only read the corner as gentler
    /// (the turn over 24 m: 15 m of radius where the line has 2.5), so the cars took the same pivot at 23 km/h instead
    /// of 13 - what he saw. Now the LINE itself is a road a car can drive:
    ///  - every cluster of waypoints that turn <see cref="SharpDeg"/> or more is laid again as the least-bending curve
    ///    that stays near the old line (the banded system in <see cref="Solve"/>; a length <c>L</c> says how near: at a
    ///    90 degree corner its tightest radius is about L), tried from short to long until the bend is one a car takes at
    ///    that kind of corner (<see cref="WantR"/>: 13 m at a right angle, 60-90 m where the road goes straight on);
    ///  - only as far as the pavement goes: every lane the road has there, sampled every 1.3 m, keeps
    ///    <see cref="KerbM"/> off the junction's drawn kerbs, crosses none, and stays on some road's pavement or in the
    ///    junction's box - or does no worse than the corner itself did;
    ///  - everywhere else the line is the race line, point for point.
    /// Waypoint i of this line belongs to waypoint i of the race line, so "metres along the race" means the same for the
    /// cars, the racers and the window. Per lane it also carries the speed the bend is taken at
    /// (<see cref="Speed"/>, eased back up the road so a car braking gently arrives at it) and the lane's own metres
    /// (<see cref="Metres"/>): an inside lane is shorter than the line and a car on it must not crawl or jump.
    /// Built once at race load (20-60 ms in all for a route), read in constant time. Null on stages and circuits, whose
    /// roads were built along their own line.
    /// </summary>
    public sealed class TrafficLine
    {
        /// <summary>A waypoint turning this much (degrees over about 8 m) is a corner of the map, not a bend of the road.</summary>
        public const float SharpDeg = 6f;
        /// <summary>Sharp waypoints closer than this are one corner.</summary>
        const float JoinM = 24f;
        /// <summary>How far off a kerb a lane's centre stays: half a car and a hand's width; and half a car.</summary>
        public const float KerbM = 1.15f, HalfCarM = 0.95f;
        /// <summary>The brake a driver uses for a bend he can see.</summary>
        public const float BrakeMps2 = 2.2f;
        const float MaxOffM = 9f;
        static readonly float[] Scales = { 4f, 5f, 6.5f, 8f, 10f, 12f, 14f, 17f, 20f, 24f, 29f, 35f };

        /// <summary>Per race waypoint: the line's point and its heading.</summary>
        public Vector3[] p, t;
        /// <summary>1/radius of the line at each waypoint, + turning right; metres of line from waypoint i to i+1.</summary>
        public float[] k, g;
        /// <summary>Per waypoint: 0 the race line, 1 a corner laid again, 2 a step evened out.</summary>
        public byte[] kind;
        /// <summary>The strip's lanes (m right of the line) and which way each runs (+1 with the race).</summary>
        public float[] lanes; public int[] dirs;
        readonly float[][] vDry, cum;
        readonly float h; readonly bool ends; readonly int n;

        /// <summary>One corner or step, for the log and the check.</summary>
        public struct Spot { public int a, b; public float net, L, minR, minR0, off, miss0, miss; public bool corner; public Vector2 at; }
        public readonly List<Spot> spots = new List<Spot>();
        public float BuildMs;

        TrafficLine(int n, float h, bool ends, float[] lanes, int[] dirs)
        {
            this.n = n; this.h = h; this.ends = ends; this.lanes = lanes; this.dirs = dirs;
            p = new Vector3[n]; t = new Vector3[n]; k = new float[n]; g = new float[n]; kind = new byte[n];
            vDry = new float[lanes.Length][]; cum = new float[lanes.Length][];
        }

        int W(int i) => ends ? Mathf.Clamp(i, 0, n - 1) : ((i % n) + n) % n;
        static Vector2 F(Vector3 q) => new Vector2(q.x, q.z);
        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
        /// <summary>Degrees from a to b, + to the right (x east, z north).</summary>
        static float RightDeg(Vector2 a, Vector2 b) => -Mathf.Atan2(Cross(a, b), Vector2.Dot(a, b)) * Mathf.Rad2Deg;

        /// <summary>The radius a driver makes of a turn of this many degrees.</summary>
        public static float WantR(float net)
        {
            net = Mathf.Abs(net);
            if (net < 20f) return Mathf.Lerp(90f, 60f, net / 20f);
            if (net < 45f) return Mathf.Lerp(60f, 26f, (net - 20f) / 25f);
            if (net < 60f) return Mathf.Lerp(26f, 18f, (net - 45f) / 15f);
            if (net < 90f) return Mathf.Lerp(18f, 13f, (net - 60f) / 30f);
            return Mathf.Lerp(13f, 10f, Mathf.Clamp01((net - 90f) / 45f));
        }

        // ------------------------------------------------------------------
        //  building
        // ------------------------------------------------------------------
        /// <summary>The line for this race path, or null when there is nothing to lay (no city map, too short).
        /// <paramref name="paveR"/> / <paramref name="paveL"/>: metres of pavement either side of the race line per
        /// waypoint (null: every lane counts everywhere). <paramref name="latAccel"/>: the bend's lateral grip, dry.</summary>
        public static TrafficLine Build(TrackPath path, CityMap map, List<float> fwd, List<float> back, float[] paveR, float[] paveL, float latAccel)
        {
            if (path == null || path.Count < 24) return null;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int nl = fwd.Count + back.Count;
            var lanes = new float[nl]; var dirs = new int[nl];
            for (int i = 0; i < fwd.Count; i++) { lanes[i] = fwd[i]; dirs[i] = 1; }
            for (int i = 0; i < back.Count; i++) { lanes[fwd.Count + i] = back[i]; dirs[fwd.Count + i] = -1; }
            var L = new TrafficLine(path.Count, path.spacing, path.HasEnds, lanes, dirs);
            L.Lay(path, map, paveR, paveL);
            L.Finish(latAccel);
            L.BuildMs = (float)sw.Elapsed.TotalMilliseconds;
            return L;
        }

        void Lay(TrackPath path, CityMap map, float[] paveR, float[] paveL)
        {
            var P0 = new Vector2[n]; var P = new Vector2[n];
            for (int i = 0; i < n; i++) { p[i] = path.GetPoint(i); P0[i] = P[i] = F(p[i]); }
            var turn = new float[n];
            for (int i = 0; i < n; i++)
            {
                if (ends && (i == 0 || i == n - 1)) continue;
                turn[i] = RightDeg(P0[i] - P0[W(i - 1)], P0[W(i + 1)] - P0[i]);
            }
            // a polyline's corner falls between two waypoints as often as on one: read over the two steps round it
            bool Sharp(int i) => Mathf.Abs(turn[W(i)]) >= SharpDeg || Mathf.Abs(turn[W(i)] + turn[W(i + 1)]) >= SharpDeg * 1.6f;
            // on a loop start where nothing is sharp, so no corner is cut in two by the list's seam
            int start = 0, join = Mathf.Max(1, Mathf.RoundToInt(JoinM / h));
            if (!ends)
                for (int i = 0, run = 0; i < n * 2; i++) { run = Sharp(i) ? 0 : run + 1; if (run > join) { start = W(i); break; } }
            var clusters = new List<(int a, int b)>();
            int last = int.MinValue;
            int lo = ends ? 3 : start, hi = ends ? n - 4 : start + n - 1;
            for (int i = lo; i <= hi; i++)
            {
                if (!Sharp(i)) continue;
                if (clusters.Count > 0 && i - last <= join) clusters[clusters.Count - 1] = (clusters[clusters.Count - 1].a, i);
                else clusters.Add((i, i));
                last = i;
            }
            var kerbs = new List<Vector2>(256); var near = new HashSet<int>();
            CityMeshes.Trims tr = map != null ? CityWorld.TrimsFor(map) : null;
            for (int c = 0; c < clusters.Count; c++)
            {
                int a = clusters[c].a, b = clusters[c].b;
                // the road each side of the corner that is this corner's to bend: half way to the next one
                int roomLo = c > 0 ? (clusters[c - 1].b + a) / 2 + 1 : ends ? 2 : a - n / 3;
                int roomHi = c + 1 < clusters.Count ? (clusters[c + 1].a + b) / 2 - 1 : ends ? n - 3 : b + n / 3;
                if (!ends && clusters.Count > 1)
                {
                    if (c == 0) roomLo = (clusters[clusters.Count - 1].b - n + a) / 2 + 1;
                    if (c == clusters.Count - 1) roomHi = (clusters[0].a + n + b) / 2 - 1;
                }
                Spot whole = LayOne(a, b, roomLo, roomHi, false, out bool laid, out bool wide);
                if (whole.minR0 <= 0f) continue;   // (no room)
                // (FIXNEXT 5, REVIEW136 12-21) nothing fits the whole of it: a ramp's long curve and the step at its end are one corner by
                // JoinM, and where one of the two cannot be laid better the other kept its kink too (I-485 West at 3.5 km: 5 m of radius in
                // the outer lane at the step). Its parts, parted by any waypoint that is not sharp, each alone and only those too tight; where
                // none can be laid it is the race line, as before.
                int parts = 0;
                if (!laid && !wide)
                {
                    var part = new List<(int a, int b)>(); int was = int.MinValue;
                    for (int i = a; i <= b; i++)
                    {
                        if (!Sharp(i)) continue;
                        if (part.Count > 0 && i - was <= 1) part[part.Count - 1] = (part[part.Count - 1].a, i); else part.Add((i, i));
                        was = i;
                    }
                    for (int q = 0; q < part.Count && part.Count > 1; q++)
                    {
                        // (into half of the parts beside it: a step 8 m past a ramp's bend has no other road to begin in)
                        int lo2 = q > 0 ? Mathf.Max(roomLo, (part[q - 1].a + part[q - 1].b) / 2 + 1) : roomLo;
                        int hi2 = q + 1 < part.Count ? Mathf.Min(roomHi, (part[q + 1].a + part[q + 1].b) / 2 - 1) : roomHi;
                        Spot one = LayOne(part[q].a, part[q].b, lo2, hi2, true, out bool ok, out _);
                        if (ok) { spots.Add(one); parts++; }
                    }
                }
                if (parts == 0) spots.Add(whole);
            }
            for (int i = 0; i < n; i++) p[i] = new Vector3(P[i].x, p[i].y, P[i].y);

            // one corner, a..b, bending the line between roomLo and roomHi; laid: a better line was found; wide: the race line's own bend is one a driver takes
            // (onlyTight: such a one is left alone)
            Spot LayOne(int a, int b, int roomLo, int roomHi, bool onlyTight, out bool laid, out bool wide)
            {
                laid = false; wide = true;
                if (roomHi - roomLo < 3) return default;
                Vector2 dIn = P0[W(a)] - P0[W(a - 3)], dOut = P0[W(b + 3)] - P0[W(b)];
                float net = RightDeg(dIn, dOut);
                float want = 1f / WantR(net);
                Near(map, tr, P0, a, b, kerbs, near);
                var X0 = new Vector2[roomHi - roomLo + 1]; for (int j = roomLo; j <= roomHi; j++) X0[j - roomLo] = P[W(j)];
                float kPk0 = Peak(X0, roomLo, P), miss0 = Miss(X0, roomLo, P0, map, tr, kerbs, paveR, paveL, a, b, false);
                wide = kPk0 <= want; if (onlyTight && wide) return default;
                Vector2[] best = null; float bestK = kPk0, bestMiss = miss0, bestL = 0f; int bestLo = roomLo;
                foreach (float len in Scales)
                {
                    int reach = Mathf.CeilToInt(3f * len / h);
                    int r0 = Mathf.Max(roomLo, a - reach), r1 = Mathf.Min(roomHi, b + reach);
                    if (r1 - r0 < 3) continue;
                    var X = Solve(P0, P, r0, r1, len);
                    float off = 0f; for (int j = r0; j <= r1; j++) off = Mathf.Max(off, (X[j - r0] - P0[W(j)]).magnitude);
                    if (off > MaxOffM) break;
                    float kp = Peak(X, r0, P);
                    float ms = Miss(X, r0, P0, map, tr, kerbs, paveR, paveL, a, b, true);
                    bool clean = ms <= miss0 + 0.02f;
                    // better: on the pavement and gentler; or, where the corner itself was off it, less far off
                    if (clean ? (best == null || bestMiss > miss0 + 0.02f || kp < bestK - 1e-4f) : (best == null && ms < miss0)) { best = X; bestK = kp; bestMiss = ms; bestL = len; bestLo = r0; }
                    if (clean && kp <= want) break;
                }
                bool corner = Mathf.Abs(net) >= 30f;
                float moved = 0f;
                if (best != null)
                    for (int j = 0; j < best.Length; j++)
                    {
                        int q = W(bestLo + j);
                        moved = Mathf.Max(moved, (best[j] - P0[q]).magnitude);
                        P[q] = best[j]; kind[q] = (byte)(corner ? 1 : 2);
                    }
                laid = best != null;
                return new Spot { a = W(a), b = W(b), net = net, L = bestL, minR0 = 1f / Mathf.Max(kPk0, 1e-4f), minR = 1f / Mathf.Max(bestK, 1e-4f), off = moved, miss0 = miss0, miss = bestMiss, corner = corner, at = P0[W((a + b) / 2)] };
                // (not at the wished radius: the tightest that fits, and its own radius says how slowly it is taken)
            }
        }

        /// <summary>Least bending, near the old line: minimise the sum of |second difference|^2 plus (h/L)^4 |x - old|^2 over
        /// waypoints r0..r1, the two points either side held where they are. Pentadiagonal, symmetric, positive: LDL'.</summary>
        Vector2[] Solve(Vector2[] want, Vector2[] now, int r0, int r1, float L)
        {
            // (REVIEW136 12-21) in double, from a point beside it: the system's condition is about 16 (L/h)^4, so in single precision at
            // Charlotte's coordinates a long curve came out up to half a metre off at L 20 and 3 m at L 35 (14 m out at I-485)
            int m = r1 - r0 + 1; double q = h / (double)L, mu = q * q * q * q;
            var rx = new double[m]; var ry = new double[m]; var d = new double[m]; var l1 = new double[m]; var l2 = new double[m];
            Vector2 o = now[W(r0 - 1)];
            for (int i = 0; i < m; i++) { Vector2 w = want[W(r0 + i)] - o; rx[i] = w.x * mu; ry[i] = w.y * mu; }
            Vector2 A2 = now[W(r0 - 2)] - o, B1 = now[W(r1 + 1)] - o, B2 = now[W(r1 + 2)] - o;   // (A1, the point before r0, is o itself: 0)
            rx[0] -= A2.x; ry[0] -= A2.y;
            rx[m - 1] += B1.x * 4.0 - B2.x; ry[m - 1] += B1.y * 4.0 - B2.y; if (m > 1) { rx[m - 2] -= B1.x; ry[m - 2] -= B1.y; }
            for (int i = 0; i < m; i++)
            {
                l2[i] = i >= 2 ? 1.0 / d[i - 2] : 0.0;
                l1[i] = i >= 1 ? (-4.0 - (i >= 2 ? l2[i] * d[i - 2] * l1[i - 1] : 0.0)) / d[i - 1] : 0.0;
                d[i] = 6.0 + mu - (i >= 1 ? l1[i] * l1[i] * d[i - 1] : 0.0) - (i >= 2 ? l2[i] * l2[i] * d[i - 2] : 0.0);
                if (i >= 1) { rx[i] -= rx[i - 1] * l1[i]; ry[i] -= ry[i - 1] * l1[i]; }
                if (i >= 2) { rx[i] -= rx[i - 2] * l2[i]; ry[i] -= ry[i - 2] * l2[i]; }
            }
            for (int i = 0; i < m; i++) { rx[i] /= d[i]; ry[i] /= d[i]; }
            var res = new Vector2[m];
            for (int i = m - 1; i >= 0; i--)
            {
                if (i + 1 < m) { rx[i] -= rx[i + 1] * l1[i + 1]; ry[i] -= ry[i + 1] * l1[i + 1]; }
                if (i + 2 < m) { rx[i] -= rx[i + 2] * l2[i + 2]; ry[i] -= ry[i + 2] * l2[i + 2]; }
                res[i] = o + new Vector2((float)rx[i], (float)ry[i]);
            }
            return res;
        }

        /// <summary>The tightest bend (1/m) of the points laid from waypoint r0, with the points beside them; an inside
        /// lane that would fold (its radius under a third of the line's) counts as tighter.</summary>
        float Peak(Vector2[] X, int r0, Vector2[] P)
        {
            Vector2 At(int j) => j < 0 || j >= X.Length ? P[W(r0 + j)] : X[j];
            float inR = 0f, inL = 0f; foreach (float l in lanes) { inR = Mathf.Max(inR, l); inL = Mathf.Max(inL, -l); }
            float pk = 0f;
            for (int j = -1; j <= X.Length; j++)
            {
                Vector2 a = At(j) - At(j - 1), b = At(j + 1) - At(j);
                float ln = 0.5f * (a.magnitude + b.magnitude); if (ln < 0.05f) continue;
                float kk = RightDeg(a, b) * Mathf.Deg2Rad / ln;
                float inside = kk > 0f ? inR : inL;
                float fold = Mathf.Max(0.33f, 1f - Mathf.Abs(kk) * inside);
                pk = Mathf.Max(pk, Mathf.Abs(kk) * (fold < 0.34f ? 1.5f : 1f));
            }
            return pk;
        }

        readonly HashSet<int> segScratch = new HashSet<int>();

        /// <summary>The drawn kerbs of every junction round waypoints a..b, at their road's height.</summary>
        void Near(CityMap map, CityMeshes.Trims tr, Vector2[] P0, int a, int b, List<Vector2> kerbs, HashSet<int> nodes)
        {
            kerbs.Clear(); nodes.Clear();
            if (map == null || tr == null) return;
            const float R = 45f;
            Vector2 mn = P0[W(a)], mx = mn; float y = 0f;
            for (int i = a; i <= b; i++) { mn = Vector2.Min(mn, P0[W(i)]); mx = Vector2.Max(mx, P0[W(i)]); y += p[W(i)].y; }
            y /= b - a + 1;
            segScratch.Clear();
            map.EdgeSegsNear(mn - Vector2.one * R, mx + Vector2.one * R, segScratch);
            foreach (int packed in segScratch)
            {
                var e = map.edges[packed >> 12];
                for (int side = 0; side < 2; side++)
                {
                    int nd = side == 0 ? e.a : e.b; if (nd < 0 || nodes.Contains(nd)) continue;
                    var q = map.nodes[nd];
                    if (q.x < mn.x - R || q.y < mn.y - R || q.x > mx.x + R || q.y > mx.y + R) continue;
                    // a junction over or under this road is another road's
                    if (Mathf.Abs(e.YAt(side == 0 ? 0f : e.length) - y) > 3.5f) continue;
                    nodes.Add(nd);
                }
            }
            foreach (int nd in nodes) { fan.Clear(); CityMeshes.FanKerbs(map, tr, nd, fan); kerbs.AddRange(fan); }
        }
        readonly List<Vector2> fan = new List<Vector2>(128);

        static bool Cut(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            float d1 = Cross(b - a, c - a), d2 = Cross(b - a, d - a), d3 = Cross(d - c, a - c), d4 = Cross(d - c, b - c);
            return ((d1 > 0f) != (d2 > 0f)) && ((d3 > 0f) != (d4 > 0f));
        }

        /// <summary>How far the lanes laid on these points are off the drawn pavement: per sample the square of the metres
        /// short of <see cref="KerbM"/> to a kerb, a kerb crossed as two metres, and the metres outside every road and
        /// junction box. Lanes the road does not have on both sides of the corner do not count.</summary>
        float Miss(Vector2[] X, int r0, Vector2[] P0, CityMap map, CityMeshes.Trims tr, List<Vector2> kerbs, float[] paveR, float[] paveL, int a, int b, bool roads)
        {
            if (map == null) return 0f;
            Vector2 At(int j) => j < 0 || j >= X.Length ? P0[W(r0 + j)] : X[j];
            Vector2 Tan(int j) { var v = At(j + 1) - At(j - 1); return v.sqrMagnitude > 1e-6f ? v.normalized : Vector2.up; }
            int before = W(a - 3), after = W(b + 3);
            float sum = 0f;
            float loLane = float.MaxValue, hiLane = float.MinValue; float inPos = float.MaxValue, inNeg = float.MinValue;
            foreach (float l in lanes)
            {
                if (paveR != null && (l + HalfCarM > Mathf.Min(paveR[before], paveR[after]) || -l + HalfCarM > Mathf.Min(paveL[before], paveL[after]))) continue;
                loLane = Mathf.Min(loLane, l); hiLane = Mathf.Max(hiLane, l);
                if (l > 0f) inPos = Mathf.Min(inPos, l); else inNeg = Mathf.Max(inNeg, l);
            }
            if (loLane > hiLane) return 0f;
            // the kerbs stand outside the outermost lanes, the islands inside the innermost: the lanes between are between
            var use = new List<float> { hiLane }; if (loLane < hiLane) use.Add(loLane);
            if (inPos < float.MaxValue && !use.Contains(inPos)) use.Add(inPos);
            if (inNeg > float.MinValue && !use.Contains(inNeg)) use.Add(inNeg);
            int j0 = Mathf.Max(0, W0(a, r0) - 6), j1 = Mathf.Min(X.Length - 1, W0(b, r0) + 6);
            foreach (float lat in use)
            {
                Vector2 prev = Vector2.zero; bool have = false;
                for (int j = j0; j < j1; j++)
                    for (int u = 0; u < 3; u++)
                    {
                        float f = u / 3f;
                        Vector2 c0 = Vector2.Lerp(At(j), At(j + 1), f), tn = Vector2.Lerp(Tan(j), Tan(j + 1), f).normalized;
                        Vector2 q = c0 + new Vector2(tn.y, -tn.x) * lat;
                        float worst = 0f;
                        for (int s = 0; s + 1 < kerbs.Count; s += 2)
                        {
                            Vector2 ka = kerbs[s], kb = kerbs[s + 1];
                            if (Mathf.Min(ka.x, kb.x) > q.x + 3f || Mathf.Max(ka.x, kb.x) < q.x - 3f || Mathf.Min(ka.y, kb.y) > q.y + 3f || Mathf.Max(ka.y, kb.y) < q.y - 3f) continue;
                            Vector2 ab = kb - ka; float L2 = ab.sqrMagnitude, tt = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(q - ka, ab) / L2) : 0f;
                            float d = (q - (ka + ab * tt)).magnitude;
                            if (d < KerbM) worst = Mathf.Max(worst, KerbM - d);
                            if (have && Cut(prev, q, ka, kb)) sum += 4f;
                        }
                        // off the kerbs' own stretch: on some road's pavement, or inside a junction's box
                        if (roads && (c0 - P0[W(r0 + j)]).sqrMagnitude > 0.09f) worst = Mathf.Max(worst, Mathf.Min(2f, OffRoad(map, tr, q)));
                        sum += worst * worst;
                        prev = q; have = true;
                    }
            }
            return sum;
        }
        static int W0(int i, int r0) => i - r0;

        /// <summary>Metres a car centred at q hangs outside every road's pavement (0: inside one, or in a junction's box).</summary>
        float OffRoad(CityMap map, CityMeshes.Trims tr, Vector2 q)
        {
            segScratch.Clear();
            map.EdgeSegsNear(q - Vector2.one * 16f, q + Vector2.one * 16f, segScratch);
            float best = 99f;
            foreach (int packed in segScratch)
            {
                var e = map.edges[packed >> 12]; int si = packed & 0xFFF;
                Vector2 a = e.pts[si], ab = e.pts[si + 1] - a; float L2 = ab.sqrMagnitude; if (L2 < 1e-8f) continue;
                float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / L2), at = e.s[si] + t * (e.s[si + 1] - e.s[si]);
                float d = (q - (a + ab * t)).magnitude;
                // the junction's box: as far from the node as this arm's ribbon starts
                if (tr != null && tr.atA != null && e.index < tr.atA.Length)
                {
                    if ((q - map.nodes[e.a]).magnitude < tr.atA[e.index] + 0.5f || (q - map.nodes[e.b]).magnitude < tr.atB[e.index] + 0.5f) return 0f;
                }
                float o = d + HalfCarM - e.PaveEdgeM(at, e.SideOf(si, q));
                if (o < best) best = o;
                if (best <= 0f) return 0f;
            }
            return Mathf.Max(0f, best);
        }

        void Finish(float latAccel)
        {
            for (int i = 0; i < n; i++)
            {
                Vector3 a = p[W(i - 1)], b = p[W(i + 1)];
                Vector3 d = b - a; t[i] = d.sqrMagnitude > 1e-8f ? d.normalized : Vector3.forward;
                g[i] = ends && i == n - 1 ? h : Mathf.Max(0.05f, (p[W(i + 1)] - p[i]).magnitude);
            }
            var raw = new float[n];
            for (int i = 0; i < n; i++)
            {
                if (ends && (i == 0 || i == n - 1)) continue;
                Vector2 a = F(p[i]) - F(p[W(i - 1)]), b = F(p[W(i + 1)]) - F(p[i]);
                float ln = 0.5f * (a.magnitude + b.magnitude);
                raw[i] = ln > 0.05f ? RightDeg(a, b) * Mathf.Deg2Rad / ln : 0f;
            }
            // (a waypoint's own turn is the chords' noise: three of them are the bend)
            for (int i = 0; i < n; i++) k[i] = 0.25f * raw[W(i - 1)] + 0.5f * raw[i] + 0.25f * raw[W(i + 1)];
            for (int l = 0; l < lanes.Length; l++)
            {
                var v = vDry[l] = new float[n]; var c = cum[l] = new float[n + 1];
                for (int i = 0; i < n; i++)
                {
                    float m = Mathf.Max(0.2f, 1f - k[i] * lanes[l]);
                    v[i] = Mathf.Min(60f, Mathf.Sqrt(latAccel / Mathf.Max(Mathf.Abs(k[i]) / m, 1e-4f)));
                    c[i + 1] = c[i] + Step(l, i);
                }
                // braked for in time: back up the road from every bend (twice round a loop)
                int turns = ends ? 1 : 2;
                if (dirs[l] > 0) { for (int q = n * turns - 1; q >= 0; q--) { int i = q % n; if (ends && i == n - 1) continue; float vn = v[W(i + 1)]; v[i] = Mathf.Min(v[i], Mathf.Sqrt(vn * vn + 2f * BrakeMps2 * Step(l, i))); } }
                else for (int q = 0; q < n * turns; q++) { int i = q % n; if (ends && i == 0) continue; float vn = v[W(i - 1)]; v[i] = Mathf.Min(v[i], Mathf.Sqrt(vn * vn + 2f * BrakeMps2 * Step(l, W(i - 1)))); }
            }
        }

        /// <summary>Metres of lane l from waypoint i to the next.</summary>
        float Step(int l, int i) => g[i] * Mathf.Max(0.2f, 1f - 0.5f * (k[i] + k[W(i + 1)]) * lanes[l]);

        // ------------------------------------------------------------------
        //  reading
        // ------------------------------------------------------------------
        /// <summary>The lane of this direction nearest this offset.</summary>
        public int LaneOf(float lat, int dir)
        {
            int best = 0; float bd = float.MaxValue;
            for (int l = 0; l < lanes.Length; l++) { if (dirs[l] != dir) continue; float d = Mathf.Abs(lanes[l] - lat); if (d < bd) { bd = d; best = l; } }
            return best;
        }

        void Find(float s, out int i, out float f)
        {
            float x = s / h; i = Mathf.FloorToInt(x); f = x - i;
            if (ends) { if (i < 0) { i = 0; f = 0f; } else if (i >= n - 1) { i = n - 2; f = 1f; } }
            else i = W(i);
        }

        /// <summary>The line at s race metres: a smooth curve through the waypoints (a chord of a 12 m bend is 17 cm off it,
        /// and a car on chords turns in jerks).</summary>
        public void Sample(float s, out Vector3 pos, out Vector3 tan)
        {
            Find(s, out int i, out float f); int j = W(i + 1);
            Vector3 a = p[i], b = p[j], ma = t[i] * g[i], mb = t[j] * g[i];
            float f2 = f * f, f3 = f2 * f;
            pos = a * (2f * f3 - 3f * f2 + 1f) + ma * (f3 - 2f * f2 + f) + b * (3f * f2 - 2f * f3) + mb * (f3 - f2);
            Vector3 d = a * (6f * f2 - 6f * f) + ma * (3f * f2 - 4f * f + 1f) + b * (6f * f - 6f * f2) + mb * (3f * f2 - 2f * f);
            tan = d.sqrMagnitude > 1e-8f ? d.normalized : t[i];
        }

        /// <summary>The bend's speed on this lane at s, dry road (m/s).</summary>
        public float Speed(int lane, float s) { Find(s, out int i, out float f); var v = vDry[lane]; return Mathf.Lerp(v[i], v[W(i + 1)], f); }

        /// <summary>How many metres a car at this offset covers per race metre at s (1 on a straight).</summary>
        public float Rate(float s, float lat)
        {
            Find(s, out int i, out float f);
            return Mathf.Max(0.12f, Mathf.Max(0.2f, 1f - Mathf.Lerp(k[i], k[W(i + 1)], f) * lat) * g[i] / h);
        }

        /// <summary>Metres along this lane from race metre s0 to s1, + with the race; the short way round on a loop.</summary>
        public float Metres(int lane, float s0, float s1)
        {
            float a = Cum(lane, s0), b = Cum(lane, s1), d = b - a;
            if (!ends) { float all = cum[lane][n]; if (d > all * 0.5f) d -= all; else if (d < -all * 0.5f) d += all; }
            return d;
        }
        float Cum(int lane, float s) { Find(s, out int i, out float f); var c = cum[lane]; return Mathf.Lerp(c[i], c[i + 1], f); }

        public string Describe()
        {
            int c = 0, j = 0, tight = 0; float r = float.MaxValue; string where = "";
            foreach (var q in spots) { if (q.corner) c++; else j++; if (q.corner && q.minR < 7f) { tight++; if (tight <= 6) where += $" ({q.at.x:0},{q.at.y:0}) {q.minR:0.0} m"; } if (q.L > 0f) r = Mathf.Min(r, q.minR); }
            return $"{c} corners and {j} steps of the race line laid again in {BuildMs:0} ms; tightest {(r < 1e6f ? r : 0f):0.0} m" + (tight > 0 ? $"; {tight} corners under 7 m:{where}" : "");
        }
    }
}
