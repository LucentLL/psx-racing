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
    //  with the instances whose ball touches its frustum and the true box round them; an empty list is no draw. What a view
    //  can show is the same: a ball holds its whole mesh, and the ranges, levels and shadow flags are the old lists'.
    //  A car within 28 m (its own paint, its glass) is queued as before, by DrawParked itself: it always had its own box.
    //
    //  THE FILE STANDS OUTSIDE Scripts/City ON PURPOSE: every file in there is part of the baked city's stamp, and nothing
    //  here shapes a tile. So the tiles' own driver (BldgTileDraw.LateUpdate: "the first live tile draws") is not edited but
    //  finds an empty first place in its list while this draws.
    //
    //  LAB row "propview" (PSX_PROPVIEW=0: as before), live both ways. An exception puts the old path back and says so.
    // ======================================================================
    public static partial class CityPropKit
    {
        /// <summary>Each camera takes only the parked cars and building pieces it can see.</summary>
        public static bool PerView = System.Environment.GetEnvironmentVariable("PSX_PROPVIEW") != "0";

        /// <summary>The frame's draws, instances and triangles of the cameras that are not the main one (faces, mirrors).
        /// The main view's stand in BldgDraws, BldgTris, ParkedDraws and ParkedTris.</summary>
        public static int OtherViewDraws, OtherViewInstances, OtherViewTris;

        /// <summary>One mesh and level (or one car part): where its instances stand, and the ball round each.</summary>
        sealed class ViewList
        {
            public Mesh mesh; public Material[] mats; public bool[] emit; public Color glow;
            public int sub = -1;                     // (a car's part is one submesh; a piece draws all of its own)
            public bool shadows, car;
            public Matrix4x4[] m = new Matrix4x4[32]; public Vector4[] ball = new Vector4[32]; public int n;
            public float x0, y0, z0, x1, y1, z1;     // (the box round all the balls)

            // (plain numbers, no Vector3 in between, here and in ViewEmit: a player's Mono makes calls of its operators, and this
            // runs over up to three thousand instances)
            public void Clear() { n = 0; x0 = y0 = z0 = float.PositiveInfinity; x1 = y1 = z1 = float.NegativeInfinity; }
            public void Box(in Bounds b) { Vector3 c = b.center, e = b.extents; cx = c.x; cy = c.y; cz = c.z; ex = e.x; ey = e.y; ez = e.z; }
            float cx, cy, cz, ex, ey, ez;            // (the mesh's own box)
            public void Add(in Matrix4x4 q)
            {
                if (n == m.Length) { System.Array.Resize(ref m, n * 2); System.Array.Resize(ref ball, n * 2); }
                m[n] = q;
                // the box's half edges as the matrix leaves them, and the farthest corner they reach - leaned, stretched or sheared
                float ax = q.m00 * ex, ay = q.m10 * ex, az = q.m20 * ex, bx = q.m01 * ey, by = q.m11 * ey, bz = q.m21 * ey, dx = q.m02 * ez, dy = q.m12 * ez, dz = q.m22 * ez;
                float ab = ax * bx + ay * by + az * bz, ad = ax * dx + ay * dy + az * dz, bd = bx * dx + by * dy + bz * dz;
                float rr = ax * ax + ay * ay + az * az + bx * bx + by * by + bz * bz + dx * dx + dy * dy + dz * dz
                         + 2f * ((ab < 0f ? -ab : ab) + (ad < 0f ? -ad : ad) + (bd < 0f ? -bd : bd));
                float r = (float)System.Math.Sqrt(rr) * 1.02f + 0.15f;
                float x = q.m00 * cx + q.m01 * cy + q.m02 * cz + q.m03, y = q.m10 * cx + q.m11 * cy + q.m12 * cz + q.m13, z = q.m20 * cx + q.m21 * cy + q.m22 * cz + q.m23;
                ball[n].x = x; ball[n].y = y; ball[n].z = z; ball[n].w = r; n++;
                if (x - r < x0) x0 = x - r; if (y - r < y0) y0 = y - r; if (z - r < z0) z0 = z - r;
                if (x + r > x1) x1 = x + r; if (y + r > y1) y1 = y + r; if (z + r > z1) z1 = z + r;
            }
        }

        const int ViewChunk = 480;   // (the old draws' own)
        static readonly ViewList[] viewBldg = new ViewList[BldgKinds * 3];
        static readonly Dictionary<ParkedBatch, (ViewList near, ViewList far)> viewCars = new Dictionary<ParkedBatch, (ViewList, ViewList)>();
        static readonly List<ViewList> viewAll = new List<ViewList>(128);   // (the lists that hold anything since the last gather)
        static readonly Matrix4x4[] viewSeen = new Matrix4x4[ViewChunk];
        static readonly Plane[] viewPlanes = new Plane[6];
        static readonly float[] viewPlane = new float[24];   // (the view's six, normal and distance)
        static Vector3 viewEye = new Vector3(float.NaN, 0f, 0f);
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
            bldgDirty = true;
        }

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
                if (!viewNow || viewAll.Count == 0 || (cam.cullingMask & 1) == 0) return;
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
            if (viewMain == null || kits == null || bldgLive.Count < 2) return false;
            BldgDraws = BldgTris = ParkedDraws = ParkedTris = OtherViewDraws = OtherViewInstances = OtherViewTris = 0;
            var eye = viewMain.transform.position;
            if (bldgDirty || !((eye - viewEye).sqrMagnitude < 1.5f * 1.5f)) { viewEye = eye; ViewGather(eye); bldgDirty = false; }
            DrawParked(eye);              // (the cars within 28 m alone, for every camera: ViewGather took the others out of its lists)
            return true;
        }

        static void ViewGather(Vector3 eye)
        {
            for (int b = 0; b < viewBldg.Length; b++) viewBldg[b]?.Clear();
            viewAll.Clear();
            BldgInstances = 0;
            foreach (var t in bldgLive)
            {
                if (t == null || t.inst.Count == 0 || t.box.SqrDistance(eye) > t.reach * t.reach) continue;
                foreach (var i in t.inst)
                {
                    int k = i.kind - BldgFirst;
                    var rg = RangeOf(k);
                    float dd = (i.at - eye).sqrMagnitude;
                    if (dd > rg.z * rg.z) continue;
                    int lod = dd < rg.x * rg.x ? 0 : dd < rg.y * rg.y ? 1 : 2;
                    var v = viewBldg[k * 3 + lod];
                    if (v == null)
                    {
                        var kit = kits[i.kind];
                        if (kit == null) continue;
                        v = viewBldg[k * 3 + lod] = new ViewList
                        {
                            mesh = kit.lod[lod], mats = kit.mats[lod], emit = kit.emit[lod], shadows = lod < 2 && k < 27 + StripSigns,
                            glow = k == StripCanopy - BldgFirst ? new Color(0.76f, 0.88f, 1.0f) : new Color(1.0f, 0.82f, 0.55f),   // (as DrawBldg)
                        };
                        v.Box(v.mesh.bounds);
                        v.Clear();
                    }
                    if (v.n == 0) viewAll.Add(v);
                    v.Add(i.m);
                    BldgInstances++;
                }
            }
            parkedEye = eye;              // (DrawParked asks the same 1.5 m from the same place: it never gathers again by itself)
            ParkedGather(eye);
            foreach (var kv in parkedBatches)
            {
                var b = kv.Value;
                if (b.near.Count + b.far.Count == 0) continue;
                if (!viewCars.TryGetValue(b, out var l))
                {
                    var mats = new[] { b.mat };
                    viewCars[b] = l = (new ViewList { mesh = b.mesh, sub = b.sub, mats = mats, car = true, shadows = true }, new ViewList { mesh = b.mesh, sub = b.sub, mats = mats, car = true });
                }
                ViewCars(l.near, b.near); ViewCars(l.far, b.far);
                b.near.Clear(); b.far.Clear();   // (so that DrawParked, which still draws the close ones, finds none here)
            }
        }

        static void ViewCars(ViewList v, List<Matrix4x4> from)
        {
            v.Clear();
            if (from.Count == 0) return;
            v.Box(v.mesh.bounds);
            for (int i = 0; i < from.Count; i++) v.Add(from[i]);
            viewAll.Add(v);
        }

        static void ViewEmit(Camera cam, int layer)
        {
            GeometryUtility.CalculateFrustumPlanes(cam, viewPlanes);
            var pl = viewPlane;
            for (int p = 0; p < 6; p++) { var nn = viewPlanes[p].normal; pl[p * 4] = nn.x; pl[p * 4 + 1] = nn.y; pl[p * 4 + 2] = nn.z; pl[p * 4 + 3] = viewPlanes[p].distance; }
            float glow = Glow;
            bool main = cam == viewMain;
            var seen = viewSeen;
            for (int a = 0; a < viewAll.Count; a++)
            {
                var v = viewAll[a];
                // the list's own box first: out of the view, all of it in the view, or only these planes to ask
                float cx = (v.x0 + v.x1) * 0.5f, cy = (v.y0 + v.y1) * 0.5f, cz = (v.z0 + v.z1) * 0.5f, ex = (v.x1 - v.x0) * 0.5f, ey = (v.y1 - v.y0) * 0.5f, ez = (v.z1 - v.z0) * 0.5f;
                int cross = 0, c0 = 0, c1 = 0, c2 = 0, more = 0; bool some = true;
                for (int p = 0; p < 24; p += 4)
                {
                    float nx = pl[p], ny = pl[p + 1], nz = pl[p + 2];
                    float d = nx * cx + ny * cy + nz * cz + pl[p + 3];
                    float r = (nx < 0f ? -nx : nx) * ex + (ny < 0f ? -ny : ny) * ey + (nz < 0f ? -nz : nz) * ez;
                    if (d < -r) { some = false; break; }
                    if (d >= r) continue;
                    if (cross == 0) c0 = p; else if (cross == 1) c1 = p; else if (cross == 2) c2 = p; else more |= 1 << (p >> 2);
                    cross++;
                }
                if (!some) continue;
                if (cross == 0)
                {
                    var whole = new Bounds(new Vector3(cx, cy, cz), new Vector3(ex * 2f, ey * 2f, ez * 2f));
                    for (int at = 0; at < v.n; at += ViewChunk) ViewDraw(v, v.m, at, Mathf.Min(ViewChunk, v.n - at), whole, cam, layer, glow, main);
                    continue;
                }
                // (three planes by hand, a plane not needed asks nothing; a fourth and more cross only the widest lists)
                float ax = pl[c0], ay = pl[c0 + 1], az = pl[c0 + 2], aw = pl[c0 + 3];
                float bx = 0f, by = 0f, bz = 0f, bw = 0f, dx = 0f, dy = 0f, dz = 0f, dw = 0f;
                if (cross > 1) { bx = pl[c1]; by = pl[c1 + 1]; bz = pl[c1 + 2]; bw = pl[c1 + 3]; }
                if (cross > 2) { dx = pl[c2]; dy = pl[c2 + 1]; dz = pl[c2 + 2]; dw = pl[c2 + 3]; }
                int n = 0, count = v.n; var ball = v.ball; var m = v.m;
                float x0 = float.PositiveInfinity, y0 = x0, z0 = x0, x1 = float.NegativeInfinity, y1 = x1, z1 = x1;
                for (int i = 0; i < count; i++)
                {
                    ref Vector4 q = ref ball[i];
                    float x = q.x, y = q.y, z = q.z, r = q.w;
                    if (ax * x + ay * y + az * z + aw < -r || bx * x + by * y + bz * z + bw < -r || dx * x + dy * y + dz * z + dw < -r) continue;
                    if (more != 0)
                    {
                        bool ok = true;
                        for (int p = 0; p < 6 && ok; p++) if ((more >> p & 1) != 0) ok = pl[p * 4] * x + pl[p * 4 + 1] * y + pl[p * 4 + 2] * z + pl[p * 4 + 3] >= -r;
                        if (!ok) continue;
                    }
                    seen[n++] = m[i];
                    if (x - r < x0) x0 = x - r; if (y - r < y0) y0 = y - r; if (z - r < z0) z0 = z - r;
                    if (x + r > x1) x1 = x + r; if (y + r > y1) y1 = y + r; if (z + r > z1) z1 = z + r;
                    if (n < ViewChunk) continue;
                    ViewDraw(v, seen, 0, n, ViewBox(x0, y0, z0, x1, y1, z1), cam, layer, glow, main);
                    n = 0; x0 = y0 = z0 = float.PositiveInfinity; x1 = y1 = z1 = float.NegativeInfinity;
                }
                if (n > 0) ViewDraw(v, seen, 0, n, ViewBox(x0, y0, z0, x1, y1, z1), cam, layer, glow, main);
            }
        }

        static Bounds ViewBox(float x0, float y0, float z0, float x1, float y1, float z1) =>
            new Bounds(new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f), new Vector3(x1 - x0, y1 - y0, z1 - z0));

        static void ViewDraw(ViewList v, Matrix4x4[] m, int at, int n, in Bounds box, Camera cam, int layer, float glow, bool main)
        {
            int s0 = v.sub >= 0 ? v.sub : 0, s1 = v.sub >= 0 ? v.sub + 1 : Mathf.Min(v.mesh.subMeshCount, v.mats.Length);
            for (int s = s0; s < s1; s++)
            {
                var mat = v.mats[s - (v.sub >= 0 ? v.sub : 0)];
                if (mat == null) continue;
                var rp = new RenderParams(mat)
                {
                    camera = cam, layer = layer, worldBounds = box, receiveShadows = true,
                    shadowCastingMode = v.shadows ? ShadowCastingMode.On : ShadowCastingMode.Off,
                };
                if (v.emit != null && v.emit[s])
                {
                    bldgGlow ??= new MaterialPropertyBlock();
                    bldgGlow.Clear(); bldgGlow.SetColor(BldgEmitId, v.glow * (1.6f * glow));
                    rp.matProps = bldgGlow;
                }
                Graphics.RenderMeshInstanced(rp, v.mesh, s, m, n, at);
                int tris = (int)(v.mesh.GetIndexCount(s) / 3) * n;
                if (!main) { OtherViewDraws++; OtherViewInstances += n; OtherViewTris += tris; }
                else if (v.car) { ParkedDraws++; ParkedTris += tris; }
                else { BldgDraws++; BldgTris += tris; }
            }
        }
    }
}
