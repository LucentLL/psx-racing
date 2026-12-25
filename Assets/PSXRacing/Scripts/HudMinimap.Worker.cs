using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using UnityEngine.UI;
using PSXRacing.City;

namespace PSXRacing
{
    /// <summary>
    /// perf3-1225 (owner 12-24: "Charlotte FPS bogged occasionally"): THE MAP'S STREETS BUILT ON A WORKER.
    ///
    /// The map's road mesh is rebuilt about 13 times a second while the car moves, and in Charlotte that is every
    /// street within 300 m and more, each cut to the circle and faded: 2 to 4 ms of the main thread in a quarter of
    /// all frames at 40 m/s (three hidden Uptown drives, 23,209 frames: 3,337 of them; the second largest part of the
    /// long frames after the tiles' stand-up). The same lines are made here from a copy of the pose on a pool thread;
    /// the main thread only hands the finished list to the canvas and lays the route over it as before.
    ///
    /// THE PICTURE: the same lines in the same order from the same numbers. They are those of a pose one to three
    /// frames old, which <see cref="Compensate"/> carries to the live one, as it always has between two builds.
    /// The first build, a jump of the car (urgent), a map without streets and the tools go the old way.
    ///
    /// LAB "mapworker", default OFF. PSX_MAPWORKER=1.
    /// </summary>
    public partial class HudMinimap
    {
        /// <summary>The streets built on a worker (OFF: on the main thread, as shipped).</summary>
        public static bool Worker = System.Environment.GetEnvironmentVariable("PSX_MAPWORKER") == "1";
        /// <summary>Street meshes the worker has made since the start (tools).</summary>
        public static int WorkerBuilds { get; private set; }
        static bool workerFailed;

        /// <summary>What a build of the streets needs and nothing else: copied on the main thread, read by the worker.</summary>
        struct Pose
        {
            public Vector2 bc; public float bYaw, bScale, bcs, bsn, half, rc, rIn, pxu, reach;
            public Vector2 centreW;
            public int version;
            public Vector2 Local(Vector2 w)
            {
                float dx = w.x - bc.x, dz = w.y - bc.y;
                return new Vector2((dx * bcs - dz * bsn) * bScale, (dx * bsn + dz * bcs) * bScale - half * ArrowDrop);
            }
        }

        sealed class StreetJob
        {
            public CityMap streets;
            public Pose pose;
            public readonly List<UIVertex> v = new List<UIVertex>(8192);
            public readonly List<int> t = new List<int>(12288);
            readonly HashSet<int> segs = new HashSet<int>();
            public System.Exception error;
            /// <summary>0 idle, 1 with the worker, 2 done (written by the worker last, read by the main thread first).</summary>
            public int state;
            public readonly WaitCallback call;
            public StreetJob() { call = Run; }

            void Run(object _)
            {
                try { Build(); }
                catch (System.Exception e) { error = e; }
                Volatile.Write(ref state, 2);
            }

            // PopulateRoads' street loop, line for line, into lists of its own
            void Build()
            {
                v.Clear(); t.Clear(); segs.Clear();
                var p = pose;
                streets.EdgeSegsInRect(p.centreW - Vector2.one * p.reach, p.centreW + Vector2.one * p.reach, segs);
                for (int pass = 0; pass < 4; pass++)
                {
                    foreach (var packed in segs)
                    {
                        int ei = packed >> 12, si = packed & 0xFFF;
                        var e = streets.edges[ei];
                        int rank = e.link || e.cls >= 5 ? 3 : e.cls >= 3 ? 2 : e.cls >= 1 ? 1 : 0;
                        if (rank != pass || si + 1 >= e.pts.Length) continue;
                        Color32 col; float wd;
                        if (rank == 3) { col = ColFwy; wd = e.link ? 1.6f : 2.6f; }
                        else if (rank == 2) { col = ColMajor; wd = 2.0f; }
                        else if (rank == 1) { col = ColMinor; wd = 1.6f; }
                        else { col = ColLocal; wd = 1.25f; }
                        Line(p, p.Local(e.pts[si]), p.Local(e.pts[si + 1]), wd * p.pxu, col);
                        if (v.Count > MaxVerts) break;
                    }
                }
            }

            // FadedLine with no overlap (the streets are translucent: none of them overlaps its neighbour)
            void Line(in Pose p, Vector2 a, Vector2 b, float width, Color32 col)
            {
                Vector2 d = b - a;
                float A = Vector2.Dot(d, d);
                if (A < 1e-6f) return;
                float B = 2f * Vector2.Dot(a, d), C = Vector2.Dot(a, a) - p.rc * p.rc;
                float disc = B * B - 4f * A * C;
                if (disc <= 0f) return;
                float sq = Mathf.Sqrt(disc);
                float t0 = Mathf.Max(0f, (-B - sq) / (2f * A)), t1 = Mathf.Min(1f, (-B + sq) / (2f * A));
                if (t1 <= t0) return;
                Vector2 p0 = a + d * t0, p1 = a + d * t1;
                float r0 = p0.magnitude, r1 = p1.magnitude;
                int n = 1;
                if (r0 > p.rIn || r1 > p.rIn)
                    n = Mathf.Clamp(Mathf.CeilToInt(Mathf.Sqrt(A) * (t1 - t0) / (p.rc * 0.08f)), 1, 12);
                Vector2 prev = p0; byte pa = Alpha(p, r0, col.a);
                for (int i = 1; i <= n; i++)
                {
                    Vector2 q = i == n ? p1 : Vector2.Lerp(p0, p1, i / (float)n);
                    byte qa = Alpha(p, q.magnitude, col.a);
                    if (pa > 0 || qa > 0) Strip(prev, q, width, col, pa, qa);
                    prev = q; pa = qa;
                }
            }

            static byte Alpha(in Pose p, float r, byte a)
            {
                if (r <= p.rIn) return a;
                float t = Mathf.Clamp01((r - p.rIn) / Mathf.Max(1e-3f, p.rc - p.rIn));
                return (byte)Mathf.RoundToInt(a * (1f - t * t * (3f - 2f * t)));
            }

            void Strip(Vector2 a, Vector2 b, float width, Color32 col, byte aa, byte ba)
            {
                var d = b - a;
                float m = d.magnitude;
                if (m < 1e-4f) return;
                d /= m;
                var n = new Vector2(-d.y, d.x) * (width * 0.5f);
                int i0 = v.Count;
                var u = UIVertex.simpleVert;
                u.color = col; u.color.a = aa;
                u.position = a - n; v.Add(u);
                u.position = a + n; v.Add(u);
                u.color.a = ba;
                u.position = b + n; v.Add(u);
                u.position = b - n; v.Add(u);
                t.Add(i0); t.Add(i0 + 1); t.Add(i0 + 2);   // (VertexHelper.AddUIVertexQuad's two triangles)
                t.Add(i0 + 2); t.Add(i0 + 3); t.Add(i0);
            }
        }

        StreetJob street;
        /// <summary>The next road mesh takes its streets from <see cref="street"/> (set for one build).</summary>
        bool streetsReady;
        /// <summary>The main thread has built a newer mesh by itself: what the worker brings is let go.</summary>
        bool streetsOld;

        void OwnBuild()
        {
            streetsReady = false;
            if (street == null) return;
            int s = Volatile.Read(ref street.state);
            if (s == 2) street.state = 0; else if (s == 1) streetsOld = true;
        }

        bool WorkerNow => Worker && !workerFailed && Application.isPlaying && streets != null && CityWorker.Threaded;

        /// <summary>A build is due: the streets of the live pose given to a worker. True when it was taken (or one is
        /// still out, which brings the next pose), so the caller leaves the old way alone.</summary>
        bool SendStreets()
        {
            if (!WorkerNow || !built || half < 8f) return false;
            if (street == null) street = new StreetJob();
            if (Volatile.Read(ref street.state) != 0) return true;
            street.streets = streets;
            street.error = null;
            street.pose = LivePose();
            streetsOld = false;
            street.state = 1;
            if (!ThreadPool.UnsafeQueueUserWorkItem(street.call, null)) { street.state = 0; return false; }
            return true;
        }

        /// <summary>The live pose, as a build on the main thread would take it (CapturePose, PopulateRoads).</summary>
        Pose LivePose()
        {
            float r = half * CircleFrac;
            float reach = r / Mathf.Max(1e-6f, lScale) * 1.06f;
            return new Pose
            {
                bc = lc, bYaw = lYaw, bScale = lScale, bcs = lcs, bsn = lsn, half = half,
                rc = r, rIn = r * FadeInFrac, pxu = half / 72f, reach = reach,
                centreW = lc + new Vector2(lsn, lcs) * (half * ArrowDrop / Mathf.Max(1e-6f, lScale)),
                version = dataVersion,
            };
        }

        /// <summary>The worker's streets, once done: the pose they were made at becomes the mesh's, and the canvas
        /// rebuilds this graphic from the finished lists.</summary>
        void TakeStreets()
        {
            if (street == null || streetsReady || Volatile.Read(ref street.state) != 2) return;   // (streetsReady: taken, the canvas has not asked for it yet)
            if (street.error != null || !WorkerNow || street.streets != streets || streetsOld)
            {
                streetsOld = false;
                if (street.error != null)
                {
                    workerFailed = true;   // the old way from here on
                    Debug.LogError("[HudMinimap] the streets' worker failed, the map is built on the main thread again: " + street.error);
                }
                street.state = 0;
                return;
            }
            var p = street.pose;
            bc = p.bc; bYaw = p.bYaw; bScale = p.bScale; bcs = p.bcs; bsn = p.bsn;
            builtVersion = p.version;
            built = true;
            streetsReady = true;
            WorkerBuilds++;
            SetVerticesDirty();
        }

        /// <summary>The street part of a road mesh from the worker's lists. False: the caller makes it.</summary>
        bool PutStreets(VertexHelper vh)
        {
            if (!streetsReady) return false;
            streetsReady = false;
            vh.AddUIVertexStream(street.v, street.t);
            street.state = 0;   // (its lists are free for the next build)
            return true;
        }
    }
}
