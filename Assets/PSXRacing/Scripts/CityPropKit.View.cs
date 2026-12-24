using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.City
{
    // ======================================================================
    //  PARKED CARS AND BUILDING PIECES, EACH VIEW ITS OWN (perfbox-1224, 2026-12-24)
    //
    //  CityPropKit.Bldg and .Parked queue one instanced draw a mesh and material over everything within reach, in a box
    //  of 640 m and 9 km round the eye: no camera could ever leave one out, so the main view, every paint face and every
    //  mirror drew every car and every porch post behind it. Counted from PC140's own tiles at eleven of his places: 73 to
    //  181 lists of 579 to 3,259 instances into every view, of which the main view held 30 to 1,331 and a paint face 51 to 406.
    //
    //  Here a list goes to a camera at that camera's own render (beginCameraRendering, as MeshForest serves the mirrors),
    //  with the instances that can touch its frustum; an empty list is no draw. What a view can show is the same: a ball holds
    //  its whole mesh, and the ranges, levels and shadow flags are the old lists'. The gather sorts every list by direction from
    //  the eye (32 directions, nearer and farther than 200 m), so a view asks its planes once for the directions and hands each
    //  list's run on as it stands; only the instances within 40 m are asked one by one. (Asking all of them for every view made
    //  the main thread dearer than the draws it saved.)
    //  A car within 28 m (its own paint, its glass) is queued as before, by DrawParked itself: it always had its own box.
    //
    //  THE FILE STANDS OUTSIDE Scripts/City ON PURPOSE: every file in there is part of the baked city's stamp, and nothing
    //  here shapes a tile. So the tiles' own driver (BldgTileDraw.LateUpdate: "the first live tile draws") is not edited but
    //  finds an empty first place in its list while this draws.
    //
    //  LAB row "propview", OFF until a player has shown that it gains (PSX_PROPVIEW=1: on), live both ways. An exception puts the old path back and says so.
    // ======================================================================
    public static partial class CityPropKit
    {
        /// <summary>Each camera takes only the parked cars and building pieces it can see.</summary>
        public static bool PerView = System.Environment.GetEnvironmentVariable("PSX_PROPVIEW") == "1";

        /// <summary>The frame's draws, instances and triangles of the cameras that are not the main one (faces, mirrors).
        /// The main view's stand in BldgDraws, BldgTris, ParkedDraws and ParkedTris.</summary>
        public static int OtherViewDraws, OtherViewInstances, OtherViewTris;

        const int ViewChunk = 480;                   // (the old draws' own)
        const int ViewDirs = 32, ViewSecs = 64;      // (directions round the eye; each nearer and farther than ViewBandM)
        const float ViewNearM = 40f, ViewBandM = 200f;

        /// <summary>The directions round one gather's eye: what stands in each, and which of them a view can see. (Plain numbers here
        /// and in the lists: a player's Mono makes calls of the vectors' operators.)</summary>
        sealed class ViewRing
        {
            public float ex, ey, ez;
            readonly int[] n = new int[ViewSecs];
            readonly float[] lo = new float[ViewSecs], hi = new float[ViewSecs], r0 = new float[ViewSecs], r1 = new float[ViewSecs], big = new float[ViewSecs];
            public readonly int[] run = new int[ViewSecs * 2 + 2]; public int runs;     // (the seen ones, first and behind the last)
            static readonly float[] dirX = new float[ViewDirs + 1], dirZ = new float[ViewDirs + 1];
            static ViewRing()
            {
                for (int i = 0; i <= ViewDirs; i++)
                {
                    float t = i % ViewDirs * 4f / ViewDirs, f = t - (int)t; int q = (int)t;
                    float x = q == 0 ? 1f - f : q == 1 ? -f : q == 2 ? f - 1f : f, z = q == 0 ? f : q == 1 ? 1f - f : q == 2 ? -f : f - 1f, l = Mathf.Sqrt(x * x + z * z);
                    dirX[i] = x / l; dirZ[i] = z / l;
                }
            }
            public void Clear(Vector3 eye)
            {
                ex = eye.x; ey = eye.y; ez = eye.z;
                for (int i = 0; i < ViewSecs; i++) { n[i] = 0; lo[i] = r0[i] = float.PositiveInfinity; hi[i] = float.NegativeInfinity; r1[i] = big[i] = 0f; }
            }
            /// <summary>The direction of a ball's middle (from the eye: dx, dz, hh = their squares' sum) - and the direction grows to hold it.</summary>
            public int Put(float dx, float y, float dz, float hh, float r)
            {
                float ax = dx < 0f ? -dx : dx, az = dz < 0f ? -dz : dz, l = ax + az;
                float t = dx > 0f && dz >= 0f ? az / l : dx <= 0f && dz > 0f ? 1f + ax / l : dx < 0f ? 2f + az / l : 3f + ax / l;
                int s = (int)(t * (ViewDirs / 4)); if (s >= ViewDirs) s = ViewDirs - 1;
                if (hh > ViewBandM * ViewBandM) s += ViewDirs;
                n[s]++;
                if (y < lo[s]) lo[s] = y; if (y > hi[s]) hi[s] = y;
                if (hh < r0[s]) r0[s] = hh; if (hh > r1[s]) r1[s] = hh;
                if (r > big[s]) big[s] = r;
                return s;
            }
            public void Close() { for (int i = 0; i < ViewSecs; i++) if (n[i] > 0) { r0[i] = Mathf.Sqrt(r0[i]) * 0.999f; r1[i] = Mathf.Sqrt(r1[i]) * 1.01f; } }   // (1.01: the arc bulges past its corners' chord by 0.8 % at most)
            public void See(float[] pl)
            {
                runs = 0; bool open = false;
                for (int s = 0; s < ViewSecs; s++)
                {
                    if (n[s] == 0) continue;                                    // (an empty one parts no run)
                    int d = s & (ViewDirs - 1); float xa = dirX[d], za = dirZ[d], xb = dirX[d + 1], zb = dirZ[d + 1], near = r0[s], far = r1[s], b = -big[s], ya = lo[s] - ey, yb = hi[s] - ey;
                    bool seen = true;
                    for (int p = 0; p < 24; p += 4)
                    {
                        float nx = pl[p], ny = pl[p + 1], nz = pl[p + 2];
                        float u = nx * xa + nz * za, v = nx * xb + nz * zb;
                        u *= u > 0f ? far : near; v *= v > 0f ? far : near;
                        if (pl[p + 3] + nx * ex + ny * ey + nz * ez + (u > v ? u : v) + ny * (ny > 0f ? yb : ya) < b) { seen = false; break; }
                    }
                    if (!seen) { open = false; continue; }
                    if (!open) { run[runs * 2] = s; runs++; open = true; }
                    run[runs * 2 - 1] = s + 1;
                }
            }
        }

        /// <summary>One mesh and level (or one car part): where its instances stand, the near ones first, then direction by direction.</summary>
        sealed class ViewList
        {
            public readonly Material[] mats; public readonly bool[] emit; public readonly bool tube, car;
            public readonly Mesh mesh; public readonly int sub, subs; public readonly int[] tris; public readonly RenderParams[] rp;
            public Matrix4x4[] m = new Matrix4x4[32]; Matrix4x4[][] src = new Matrix4x4[32][]; int[] idx = new int[32]; byte[] sec = new byte[32];
            public Vector4[] ball = new Vector4[16]; public int n, near;      // (balls: the near ones' alone)
            public readonly int[] start = new int[ViewSecs + 1]; readonly int[] put = new int[ViewSecs];
            float x0, y0, z0, x1, y1, z1;                                     // (round all the balls)

            public ViewList(Mesh mesh, Material[] mats, bool[] emit, bool tube, bool shadows, int sub = -1)
            {
                this.mesh = mesh; this.mats = mats; this.emit = emit; this.tube = tube; this.sub = sub < 0 ? 0 : sub; car = sub >= 0;
                subs = car ? 1 : Mathf.Min(mesh.subMeshCount, mats.Length);
                tris = new int[subs]; rp = new RenderParams[subs];
                for (int s = 0; s < subs; s++)
                {
                    tris[s] = (int)(mesh.GetIndexCount(this.sub + s) / 3);
                    rp[s] = new RenderParams(mats[s]) { receiveShadows = true, shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off };
                }
                Clear();
            }
            public void Clear() { n = near = 0; x0 = y0 = z0 = float.PositiveInfinity; x1 = y1 = z1 = float.NegativeInfinity; System.Array.Clear(put, 0, ViewSecs); }
            /// <summary>The instance whose matrix stands at <paramref name="at"/> in <paramref name="from"/>, and its ball (ViewBall).</summary>
            public void Add(Matrix4x4[] from, int at, in Vector4 q, ViewRing ring)
            {
                if (n == src.Length) { System.Array.Resize(ref src, n * 2); System.Array.Resize(ref idx, n * 2); System.Array.Resize(ref sec, n * 2); }
                src[n] = from; idx[n] = at;
                float x = q.x, y = q.y, z = q.z, r = q.w;
                if (x - r < x0) x0 = x - r; if (y - r < y0) y0 = y - r; if (z - r < z0) z0 = z - r;
                if (x + r > x1) x1 = x + r; if (y + r > y1) y1 = y + r; if (z + r > z1) z1 = z + r;
                float hx = x - ring.ex, hz = z - ring.ez, hh = hx * hx + hz * hz;
                if (hh < ViewNearM * ViewNearM)
                {
                    if (near == ball.Length) System.Array.Resize(ref ball, near * 2);
                    ball[near++] = q; sec[n++] = 255;
                }
                else { int s = ring.Put(hx, y, hz, hh, r); sec[n++] = (byte)s; put[s]++; }
            }
            /// <summary>The gather is done: the instances in their order, the box round them.</summary>
            public void Close()
            {
                if (m.Length < n) m = new Matrix4x4[src.Length];
                int at = near;
                for (int s = 0; s < ViewSecs; s++) { start[s] = at; int c = put[s]; put[s] = at; at += c; }
                start[ViewSecs] = at;
                for (int i = 0, k = 0; i < n; i++) { int s = sec[i]; m[s == 255 ? k++ : put[s]++] = src[i][idx[i]]; }
                var box = new Bounds(new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f), new Vector3(x1 - x0, y1 - y0, z1 - z0));
                for (int s = 0; s < subs; s++) rp[s].worldBounds = box;
            }
        }

        /// <summary>The ball that holds a mesh's box where the matrix puts it - leaned, stretched or sheared (its farthest corner, 2 % and 15 cm).</summary>
        static Vector4 ViewBall(in Matrix4x4 q, in Bounds box)
        {
            Vector3 c = q.MultiplyPoint3x4(box.center), e = box.extents, a = q.MultiplyVector(new Vector3(e.x, 0f, 0f)), b = q.MultiplyVector(new Vector3(0f, e.y, 0f)), d = q.MultiplyVector(new Vector3(0f, 0f, e.z));
            float rr = a.sqrMagnitude + b.sqrMagnitude + d.sqrMagnitude + 2f * (Mathf.Abs(Vector3.Dot(a, b)) + Mathf.Abs(Vector3.Dot(a, d)) + Mathf.Abs(Vector3.Dot(b, d)));
            return new Vector4(c.x, c.y, c.z, Mathf.Sqrt(rr) * 1.02f + 0.15f);
        }

        /// <summary>What a tile's pieces and parked cars are to every gather: nothing of it moves, so it is worked out when the tile comes
        /// (the balls, the cars' parts where they stand) and a gather only asks distances.</summary>
        sealed class ViewTile
        {
            public struct Piece { public float x, y, z; public int k; }
            public struct Car { public float x, y, z; public int first, count; }          // (count 0: a livery without an instanced twin: always a close one)
            public struct Part { public ViewList list; public bool wheel; }
            public int pieces, autos;                                                      // (the tile's counts when this was made)
            public Piece[] piece; public Matrix4x4[] m; public Vector4[] ball;            // (three balls a piece, one a level)
            public Car[] car; public Part[] part; public Matrix4x4[] pm; public Vector4[] pball;
        }
        static readonly Dictionary<BldgTileDraw, ViewTile> viewTiles = new Dictionary<BldgTileDraw, ViewTile>();
        static readonly List<BldgTileDraw> viewGone = new List<BldgTileDraw>();
        static readonly Bounds[] viewBox = new Bounds[BldgKinds * 3]; static readonly bool[] viewBoxed = new bool[BldgKinds];

        static ViewTile ViewTileOf(BldgTileDraw t)
        {
            if (viewTiles.TryGetValue(t, out var v) && v.pieces == t.inst.Count && v.autos == t.cars.Count) return v;
            viewTiles[t] = v = new ViewTile { pieces = t.inst.Count, autos = t.cars.Count };
            v.piece = new ViewTile.Piece[v.pieces]; v.m = new Matrix4x4[v.pieces]; v.ball = new Vector4[v.pieces * 3];
            for (int i = 0; i < v.pieces; i++)
            {
                var q = t.inst[i]; int k = q.kind - BldgFirst; var kit = kits[q.kind];
                v.piece[i] = new ViewTile.Piece { x = q.at.x, y = q.at.y, z = q.at.z, k = kit != null ? k : -1 };
                v.m[i] = q.m;
                if (kit == null) continue;
                if (!viewBoxed[k]) { viewBoxed[k] = true; for (int l = 0; l < 3; l++) viewBox[k * 3 + l] = kit.lod[l].bounds; }
                for (int l = 0; l < 3; l++) v.ball[i * 3 + l] = ViewBall(q.m, viewBox[k * 3 + l]);
            }
            var part = new List<ViewTile.Part>(); var pm = new List<Matrix4x4>(); var pball = new List<Vector4>();
            v.car = new ViewTile.Car[v.autos];
            for (int i = 0; i < v.autos; i++)
            {
                var c = t.cars[i]; int first = part.Count;
                ViewParts(c, part, pm, pball);
                v.car[i] = new ViewTile.Car { x = c.at.x, y = c.at.y, z = c.at.z, first = first, count = part.Count - first };
            }
            v.part = part.ToArray(); v.pm = pm.ToArray(); v.pball = pball.ToArray();
            return v;
        }

        /// <summary>One parked car beyond ParkedPaintM as the instanced draws take it. THE SAME RULE AS ParkedGather: its far mesh where it
        /// has one, else the body, and the wheels within ParkedWheelM; none at all if a body livery has no instanced twin.</summary>
        static void ViewParts(in ParkedInst c, List<ViewTile.Part> part, List<Matrix4x4> pm, List<Vector4> pball)
        {
            var model = ParkedModel(c.car, c.paint); bool one = false;
            foreach (var p in model) { one |= p.far; if (p.body && p.mats.Length > 0 && ParkedFlat(p.mats[0]) == null) return; }
            foreach (var p in model)
            {
                if (one ? !p.far : !p.body && !p.wheel) continue;
                for (int s = 0; s < p.mesh.subMeshCount && s < p.mats.Length; s++)
                {
                    var mat = ParkedFlat(p.mats[s]);
                    if (mat == null) continue;
                    // (nearer and farther than 60 m are one draw here: they differ by the shadow flag alone, and PSX/Lit has no caster pass that would read it)
                    if (!viewCars.TryGetValue((p.mesh, s, mat), out var l)) viewCars[(p.mesh, s, mat)] = l = new ViewList(p.mesh, new[] { mat }, null, false, true, s);
                    var m = c.m * p.m;
                    part.Add(new ViewTile.Part { list = l, wheel = !one && !p.body }); pm.Add(m); pball.Add(ViewBall(m, p.mesh.bounds));
                }
            }
        }

        static ViewList[] viewBldg = new ViewList[BldgKinds * 3], viewNext = new ViewList[BldgKinds * 3];       // (what draws, and what a gather is filling)
        static List<ViewList> viewPieces = new List<ViewList>(128), viewPiecesNext = new List<ViewList>(128);   // (the lists that hold anything)
        static ViewRing viewRing = new ViewRing(), viewRingNext = new ViewRing();
        static readonly ViewRing viewAutoRing = new ViewRing();
        static readonly List<ViewList> viewAutos = new List<ViewList>(64);
        static readonly Dictionary<(Mesh, int, Material), ViewList> viewCars = new Dictionary<(Mesh, int, Material), ViewList>();
        static readonly List<BldgTileDraw> viewWork = new List<BldgTileDraw>(64);   // (the tiles of the gather under way)
        static int viewAt, viewShare, viewCount;
        static bool viewAgain, viewWaited;
        static Matrix4x4[] viewSeen = new Matrix4x4[ViewChunk];
        static readonly Plane[] viewPlanes = new Plane[6];
        static readonly float[] viewPlane = new float[24];   // (the view's six, normal and distance)
        static MaterialPropertyBlock viewGlow, viewTube;     // (the lit parts' two colours, set once a frame)
        static Vector3 viewEye = new Vector3(float.NaN, 0f, 0f), viewNextEye;
        static Camera viewMain;
        static int viewFrame = -1;
        static bool viewTook, viewNow, viewHooked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ViewStart()
        {
            if (!viewHooked) RenderPipelineManager.beginCameraRendering += ViewCamera;
            viewHooked = true; viewFrame = -1;
            if (PerView) ViewTake(true);
        }

        /// <summary>The tiles' own driver stands down (true) or draws again.</summary>
        static void ViewTake(bool take)
        {
            if (take == viewTook) return;
            viewTook = take;
            if (take) bldgLive.Insert(0, null); else bldgLive.Remove(null);
            bldgDirty = true; ViewForget();
        }

        /// <summary>The next gather is a whole one.</summary>
        static void ViewForget() { viewEye = new Vector3(float.NaN, 0f, 0f); viewWork.Clear(); }

        static void ViewCamera(ScriptableRenderContext ctx, Camera cam) => EmitView(cam, 0);

        /// <summary>Queue the parked cars and building pieces <paramref name="cam"/> can see, for its render alone. Every camera of the
        /// pipeline asks by itself; a view drawn inside another camera's render (the direct paint faces, the direct mirrors) has no such
        /// moment and calls this, a face with the <paramref name="layer"/> that is its own.</summary>
        public static void EmitView(Camera cam, int layer)
        {
            if (!viewHooked || cam == null) return;
            try
            {
                if (viewFrame != Time.frameCount) ViewFrame();
                if (!viewNow || viewPieces.Count + viewAutos.Count == 0 || (cam.cullingMask & 1) == 0) return;
                ViewEmit(cam, layer);
            }
            catch (System.Exception e)
            {
                PerView = false; viewNow = false;
                ViewTake(false);
                Debug.LogError("[CityPropKit] a list for each view failed, the old draws are back: " + e);
            }
        }

        /// <summary>Once a frame, at its first camera: who draws, the lists round the eye, the cars close by.</summary>
        static void ViewFrame()
        {
            viewFrame = Time.frameCount;
            viewNow = viewTook && ViewLists();              // (what the tiles' own driver found this frame: it drew if this had not taken over)
            if (PerView != viewTook) ViewTake(PerView);     // the switch: whoever draws from the next frame on gathers afresh
        }

        static bool ViewLists()
        {
            viewMain = Camera.main;
            if (viewMain == null || kits == null || bldgLive.Count < 2) { ViewForget(); return false; }
            BldgDraws = BldgTris = ParkedDraws = ParkedTris = OtherViewDraws = OtherViewInstances = OtherViewTris = 0;
            var eye = viewMain.transform.position;
            viewAgain |= bldgDirty;
            bool cars = bldgDirty || !((eye - parkedEye).sqrMagnitude < 1.5f * 1.5f);
            bldgDirty = false;
            if (!((eye - viewEye).sqrMagnitude < 12f * 12f)) ViewGather(eye);      // (a load, a new place, a frame far too long: all at once)
            else
            {
                // the old gather did all of it in one frame of every few: the cars have a frame of their own here, the pieces take three
                if (cars) ViewAutos(eye);
                if (cars && !viewWaited) viewWaited = true;
                else { viewWaited = false; if (viewWork.Count > 0 || ViewBegin(eye, false)) ViewSome(viewShare); }
            }
            float glow = 1.6f * Glow;     // (as DrawBldg: the covered walk's tubes, and the rest)
            viewGlow ??= new MaterialPropertyBlock(); viewGlow.SetColor(BldgEmitId, new Color(1.0f, 0.82f, 0.55f) * glow);
            viewTube ??= new MaterialPropertyBlock(); viewTube.SetColor(BldgEmitId, new Color(0.76f, 0.88f, 1.0f) * glow);
            DrawParked(eye);              // (the cars within 28 m alone, for every camera: ViewAutos took the others out of its lists)
            return true;
        }

        static void ViewGather(Vector3 eye) { ViewAutos(eye); if (ViewBegin(eye, true)) ViewSome(int.MaxValue); }

        /// <summary>A new gather of the pieces, if one is due: the lists that draw stay whole until it is done.</summary>
        static bool ViewBegin(Vector3 eye, bool all)
        {
            if (!all && !viewAgain && (eye - viewEye).sqrMagnitude < 1.5f * 1.5f) return false;
            viewAgain = false; viewNextEye = eye; viewCount = viewAt = 0;
            for (int b = 0; b < viewNext.Length; b++) viewNext[b]?.Clear();
            viewRingNext.Clear(eye); viewPiecesNext.Clear(); viewWork.Clear();
            foreach (var t in viewTiles.Keys) if (t == null || !t.isActiveAndEnabled) viewGone.Add(t);
            foreach (var t in viewGone) viewTiles.Remove(t);
            viewGone.Clear();
            int sum = 0;
            foreach (var t in bldgLive)
            {
                if (t == null || t.inst.Count == 0 || t.box.SqrDistance(eye) > t.reach * t.reach) continue;
                viewWork.Add(t); sum += t.inst.Count;
            }
            viewShare = Mathf.Max(400, (sum + 2) / 3);
            if (viewWork.Count == 0) ViewSwap();
            return viewWork.Count > 0;
        }

        /// <summary>The next tiles' pieces, about <paramref name="share"/> of them; after the last tile the new lists take over.</summary>
        static void ViewSome(int share)
        {
            Vector3 eye = viewNextEye; float px = eye.x, py = eye.y, pz = eye.z;
            while (viewAt < viewWork.Count && share > 0)
            {
                var t = viewWork[viewAt++];
                if (t == null || !t.isActiveAndEnabled) continue;    // (it left meanwhile)
                share -= t.inst.Count;
                var own = ViewTileOf(t); var piece = own.piece;
                for (int i = 0; i < piece.Length; i++)
                {
                    ref var q = ref piece[i]; int k = q.k;
                    if (k < 0) continue;
                    float ax = q.x - px, ay = q.y - py, az = q.z - pz, dd = ax * ax + ay * ay + az * az;
                    var rg = RangeOf(k);
                    if (dd > rg.z * rg.z) continue;
                    int lod = dd < rg.x * rg.x ? 0 : dd < rg.y * rg.y ? 1 : 2;
                    var v = viewNext[k * 3 + lod];
                    if (v == null)
                    {
                        var kit = kits[BldgFirst + k];
                        v = viewNext[k * 3 + lod] = new ViewList(kit.lod[lod], kit.mats[lod], kit.emit[lod], k == StripCanopy - BldgFirst, lod < 2 && k < 27 + StripSigns);
                    }
                    if (v.n == 0) viewPiecesNext.Add(v);
                    v.Add(own.m, i, own.ball[i * 3 + lod], viewRingNext);
                    viewCount++;
                }
            }
            if (viewAt >= viewWork.Count) ViewSwap();
        }

        static void ViewSwap()
        {
            viewRingNext.Close(); for (int i = 0; i < viewPiecesNext.Count; i++) viewPiecesNext[i].Close();
            var a = viewBldg; viewBldg = viewNext; viewNext = a;
            var l = viewPieces; viewPieces = viewPiecesNext; viewPiecesNext = l;
            var g = viewRing; viewRing = viewRingNext; viewRingNext = g;
            viewEye = viewNextEye; viewWork.Clear(); BldgInstances = viewCount;
        }

        /// <summary>The parked cars beyond 28 m, all in one go: the nearer ones change hands with DrawParked in the same frame.</summary>
        static void ViewAutos(Vector3 eye)
        {
            for (int i = 0; i < viewAutos.Count; i++) viewAutos[i].Clear();
            viewAutos.Clear(); viewAutoRing.Clear(eye);
            foreach (var b in parkedBatches.Values) { b.near.Clear(); b.far.Clear(); }    // (DrawParked, which still draws the close ones, finds none here)
            parkedClose.Clear(); parkedFarCars = 0;
            parkedEye = eye;              // (DrawParked asks the same 1.5 m from the same place: it never gathers again by itself)
            float px = eye.x, py = eye.y, pz = eye.z;
            foreach (var t in bldgLive)
            {
                if (t == null || t.cars.Count == 0 || t.box.SqrDistance(eye) > ParkedFarM * ParkedFarM) continue;
                var own = ViewTileOf(t); var car = own.car; var part = own.part;
                for (int i = 0; i < car.Length; i++)
                {
                    ref var c = ref car[i];
                    float ax = c.x - px, ay = c.y - py, az = c.z - pz, dd = ax * ax + ay * ay + az * az;
                    if (dd > ParkedFarM * ParkedFarM) continue;
                    if (dd <= ParkedPaintM * ParkedPaintM || c.count == 0) { parkedClose.Add(t.cars[i]); continue; }
                    parkedFarCars++;
                    bool wheels = dd < ParkedWheelM * ParkedWheelM;
                    for (int p = c.first, end = c.first + c.count; p < end; p++)
                    {
                        if (part[p].wheel && !wheels) continue;
                        var l = part[p].list;
                        if (l.n == 0) viewAutos.Add(l);
                        l.Add(own.pm, p, own.pball[p], viewAutoRing);
                    }
                }
            }
            for (int i = 0; i < viewAutos.Count; i++) viewAutos[i].Close();
            viewAutoRing.Close();
        }

        static void ViewEmit(Camera cam, int layer)
        {
            GeometryUtility.CalculateFrustumPlanes(cam, viewPlanes);
            var pl = viewPlane;
            for (int p = 0; p < 6; p++) { var nn = viewPlanes[p].normal; pl[p * 4] = nn.x; pl[p * 4 + 1] = nn.y; pl[p * 4 + 2] = nn.z; pl[p * 4 + 3] = viewPlanes[p].distance; }
            bool main = cam == viewMain;
            viewRing.See(pl); ViewLists(viewPieces, viewRing, cam, layer, main);
            viewAutoRing.See(pl); ViewLists(viewAutos, viewAutoRing, cam, layer, main);
        }

        static void ViewLists(List<ViewList> lists, ViewRing ring, Camera cam, int layer, bool main)
        {
            var run = ring.run; int runs = ring.runs * 2; var pl = viewPlane;
            for (int a = 0; a < lists.Count; a++)
            {
                var v = lists[a]; var st = v.start;
                int n = 0, parts = 0, at = 0;
                for (int k = 0; k < runs; k += 2) { int from = st[run[k]], c = st[run[k + 1]] - from; if (c > 0) { n += c; parts++; at = from; } }
                if (v.near == 0 && parts <= 1) { if (n > 0) ViewDraw(v, v.m, at, n, cam, layer, main); continue; }
                if (viewSeen.Length < v.n) viewSeen = new Matrix4x4[v.m.Length];
                var seen = viewSeen; var m = v.m; var ball = v.ball; int near = 0;
                for (int i = 0; i < v.near; i++)
                {
                    ref Vector4 q = ref ball[i];
                    float x = q.x, y = q.y, z = q.z, r = -q.w; bool ok = true;
                    for (int p = 0; p < 24 && ok; p += 4) ok = pl[p] * x + pl[p + 1] * y + pl[p + 2] * z + pl[p + 3] >= r;
                    if (ok) seen[near++] = m[i];
                }
                if (near == 0 && parts <= 1) { if (n > 0) ViewDraw(v, m, at, n, cam, layer, main); continue; }
                if (parts > 0) for (int k = 0, to = near; k < runs; k += 2) { int from = st[run[k]], c = st[run[k + 1]] - from; if (c > 0) { System.Array.Copy(m, from, seen, to, c); to += c; } }
                ViewDraw(v, seen, 0, near + n, cam, layer, main);
            }
        }

#if UNITY_EDITOR
        /// <summary>The check: of all instances the last gather holds, how many has this view in its planes by their own mesh box's eight
        /// corners (<paramref name="asked"/>), how many of those did the directions leave out (must be none), how many go to it.</summary>
        public static int ViewMissed(Camera cam, out int asked, out int given)
        {
            GeometryUtility.CalculateFrustumPlanes(cam, viewPlanes);
            for (int p = 0; p < 6; p++) { var nn = viewPlanes[p].normal; viewPlane[p * 4] = nn.x; viewPlane[p * 4 + 1] = nn.y; viewPlane[p * 4 + 2] = nn.z; viewPlane[p * 4 + 3] = viewPlanes[p].distance; }
            int missed = 0; asked = given = 0;
            for (int w = 0; w < 2; w++)
            {
                var ring = w == 0 ? viewRing : viewAutoRing; ring.See(viewPlane);
                foreach (var v in w == 0 ? viewPieces : viewAutos)
                    for (int i = 0; i < v.n; i++)
                    {
                        bool has = false;
                        if (i < v.near) { has = true; for (int p = 0; p < 6; p++) has &= viewPlanes[p].GetDistanceToPoint(v.ball[i]) >= -v.ball[i].w; }
                        else for (int k = 0; k < ring.runs; k++) has |= i >= v.start[ring.run[k * 2]] && i < v.start[ring.run[k * 2 + 1]];
                        bool wants = true; var b = v.mesh.bounds;
                        for (int p = 0; p < 6 && wants; p++)
                        {
                            float best = float.NegativeInfinity;
                            for (int c = 0; c < 8; c++) best = Mathf.Max(best, viewPlanes[p].GetDistanceToPoint(v.m[i].MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((c & 1) * 2 - 1, (c & 2) - 1, (c >> 2) * 2 - 1)))));
                            wants = best >= 0f;
                        }
                        if (has) given++; if (wants) { asked++; if (!has) missed++; }
                    }
            }
            return missed;
        }
#endif

        static void ViewDraw(ViewList v, Matrix4x4[] m, int first, int count, Camera cam, int layer, bool main)
        {
            for (int s = 0; s < v.subs; s++)
            {
                var mat = v.mats[s];
                if (mat == null) continue;
                ref var rp = ref v.rp[s];
                rp.material = mat; rp.camera = cam; rp.layer = layer;
                if (v.emit != null && v.emit[s]) rp.matProps = v.tube ? viewTube : viewGlow;
                for (int done = 0; done < count; done += ViewChunk)
                {
                    int n = count - done < ViewChunk ? count - done : ViewChunk, tris = v.tris[s] * n;
                    Graphics.RenderMeshInstanced(rp, v.mesh, v.sub + s, m, n, first + done);
                    if (!main) { OtherViewDraws++; OtherViewInstances += n; OtherViewTris += tris; }
                    else if (v.car) { ParkedDraws++; ParkedTris += tris; }
                    else { BldgDraws++; BldgTris += tris; }
                }
            }
        }
    }
}
