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
    //  A car within 28 m (its own paint, its glass) is queued as before: it always had its own box.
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
            public Bounds box;                       // (the mesh's own)
            public bool shadows, car;
            public Matrix4x4[] m = new Matrix4x4[32]; public Vector4[] ball = new Vector4[32]; public int n;
            public Vector3 lo, hi;

            public void Clear() { n = 0; lo = Vector3.positiveInfinity; hi = Vector3.negativeInfinity; }
            public void Add(in Matrix4x4 at)
            {
                if (n == m.Length) { System.Array.Resize(ref m, n * 2); System.Array.Resize(ref ball, n * 2); }
                m[n] = at;
                // the farthest corner of the mesh's own box (a stretched rail, a car leaning on its lot: whatever the matrix does)
                Vector3 c = at.MultiplyPoint3x4(box.center), e = box.extents;
                Vector3 x = at.MultiplyVector(new Vector3(e.x, 0f, 0f)), y = at.MultiplyVector(new Vector3(0f, e.y, 0f)), z = at.MultiplyVector(new Vector3(0f, 0f, e.z));
                float r = Mathf.Sqrt(Mathf.Max(Mathf.Max((x + y + z).sqrMagnitude, (x + y - z).sqrMagnitude), Mathf.Max((x - y + z).sqrMagnitude, (x - y - z).sqrMagnitude))) * 1.02f + 0.15f;
                ball[n++] = new Vector4(c.x, c.y, c.z, r);
                lo = Vector3.Min(lo, new Vector3(c.x - r, c.y - r, c.z - r));
                hi = Vector3.Max(hi, new Vector3(c.x + r, c.y + r, c.z + r));
            }
        }

        const int ViewChunk = 480;   // (the old draws' own)
        static readonly ViewList[] viewBldg = new ViewList[BldgKinds * 3];
        static readonly Dictionary<ParkedBatch, (ViewList near, ViewList far)> viewCars = new Dictionary<ParkedBatch, (ViewList, ViewList)>();
        static readonly List<ViewList> viewAll = new List<ViewList>(128);   // (the lists that hold anything since the last gather)
        static readonly Matrix4x4[] viewSeen = new Matrix4x4[ViewChunk];
        static readonly Plane[] viewPlanes = new Plane[6];
        static readonly Vector4[] viewCross = new Vector4[6];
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
            viewNow = viewTook;           // what the tiles' own driver found this frame: it drew if this had not taken over
            if (PerView != viewTook) ViewTake(PerView);
            if (!viewNow) return;
            viewMain = Camera.main;
            if (viewMain == null || kits == null || bldgLive.Count < 2) { viewNow = false; return; }
            BldgDraws = BldgTris = ParkedDraws = ParkedTris = OtherViewDraws = OtherViewInstances = OtherViewTris = 0;
            var eye = viewMain.transform.position;
            if (bldgDirty || !((eye - viewEye).sqrMagnitude < 1.5f * 1.5f)) { viewEye = eye; ViewGather(eye); bldgDirty = false; }
            ParkedCars = parkedFarCars + parkedClose.Count;
            ViewCloseCars(eye);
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
                        v.box = v.mesh.bounds;
                        v.Clear();
                    }
                    if (v.n == 0) viewAll.Add(v);
                    v.Add(i.m);
                    BldgInstances++;
                }
            }
            parkedEye = eye;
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
            }
        }

        static void ViewCars(ViewList v, List<Matrix4x4> from)
        {
            v.Clear();
            if (from.Count == 0) return;
            v.box = v.mesh.bounds;
            for (int i = 0; i < from.Count; i++) v.Add(from[i]);
            viewAll.Add(v);
        }

        /// <summary>The cars within 28 m, part by part with their own paint, for every camera (DrawParked's own first half).</summary>
        static void ViewCloseCars(Vector3 eye)
        {
            foreach (var i in parkedClose)
            {
                bool near = (i.at - eye).sqrMagnitude < ParkedNearM * ParkedNearM;
                var b = new Bounds(i.at + Vector3.up * 0.8f, new Vector3(6.5f, 3.5f, 6.5f));
                foreach (var p in ParkedModel(i.car, i.paint))
                {
                    if (!near && !p.body) continue;
                    for (int s = 0; s < p.mesh.subMeshCount && s < p.mats.Length; s++)
                    {
                        if (p.mats[s] == null) continue;
                        var rp = new RenderParams(p.mats[s]) { matProps = p.mpb, shadowCastingMode = near && p.body ? ShadowCastingMode.On : ShadowCastingMode.Off, receiveShadows = true, worldBounds = b };
                        Graphics.RenderMesh(rp, p.mesh, s, i.m * p.m);
                        ParkedDraws++; ParkedTris += (int)(p.mesh.GetIndexCount(s) / 3);
                    }
                }
            }
        }

        static void ViewEmit(Camera cam, int layer)
        {
            GeometryUtility.CalculateFrustumPlanes(cam, viewPlanes);
            float glow = Glow;
            bool main = cam == viewMain;
            for (int a = 0; a < viewAll.Count; a++)
            {
                var v = viewAll[a];
                // the list's own box first: out of the view, all of it in the view, or only these planes to ask
                Vector3 c = (v.lo + v.hi) * 0.5f, e = (v.hi - v.lo) * 0.5f;
                int cross = 0; bool some = true;
                for (int p = 0; p < 6; p++)
                {
                    var pn = viewPlanes[p].normal; float w = viewPlanes[p].distance;
                    float d = pn.x * c.x + pn.y * c.y + pn.z * c.z + w;
                    float r = Mathf.Abs(pn.x) * e.x + Mathf.Abs(pn.y) * e.y + Mathf.Abs(pn.z) * e.z;
                    if (d < -r) { some = false; break; }
                    if (d < r) viewCross[cross++] = new Vector4(pn.x, pn.y, pn.z, w);
                }
                if (!some) continue;
                if (cross == 0)
                {
                    var whole = new Bounds(c, e * 2f);
                    for (int at = 0; at < v.n; at += ViewChunk) ViewDraw(v, v.m, at, Mathf.Min(ViewChunk, v.n - at), whole, cam, layer, glow, main);
                    continue;
                }
                int n = 0; Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
                var ball = v.ball; var m = v.m;
                for (int i = 0; i < v.n; i++)
                {
                    float x = ball[i].x, y = ball[i].y, z = ball[i].z, r = ball[i].w;
                    bool seen = true;
                    for (int p = 0; p < cross && seen; p++) seen = viewCross[p].x * x + viewCross[p].y * y + viewCross[p].z * z + viewCross[p].w >= -r;
                    if (!seen) continue;
                    viewSeen[n++] = m[i];
                    if (x - r < lo.x) lo.x = x - r; if (y - r < lo.y) lo.y = y - r; if (z - r < lo.z) lo.z = z - r;
                    if (x + r > hi.x) hi.x = x + r; if (y + r > hi.y) hi.y = y + r; if (z + r > hi.z) hi.z = z + r;
                    if (n < ViewChunk) continue;
                    ViewDraw(v, viewSeen, 0, n, new Bounds((lo + hi) * 0.5f, hi - lo), cam, layer, glow, main);
                    n = 0; lo = Vector3.positiveInfinity; hi = Vector3.negativeInfinity;
                }
                if (n > 0) ViewDraw(v, viewSeen, 0, n, new Bounds((lo + hi) * 0.5f, hi - lo), cam, layer, glow, main);
            }
        }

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
