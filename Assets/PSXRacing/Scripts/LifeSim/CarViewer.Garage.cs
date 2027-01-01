using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE GARAGE AS THE PAGE'S PICTURE (garage153): his own garage from the drive with the door up, the car backed in, and round it what
    /// the page's buttons are (GarageRoom.Things). One of them picked, the camera goes there and the thing stands left of the page; the
    /// tool chest's drawer runs out. The rest is the room stage of CarViewer.Room.cs.
    /// </summary>
    public partial class CarViewer
    {
        /// <summary>The whole room: from the drive, right of the car, so that nothing he can pick stands behind it. Degrees across, down.</summary>
        static readonly Vector3 GarageEye = new Vector3(2.30f, 1.74f, -6.90f);
        const float GarageYaw = -16.5f, GaragePitch = 9f, GarageWide = 75f, GarageLow = 35.5f;
        const float GlideSeconds = 0.45f, DrawerOut = 0.37f;

        /// <summary>Where he stands to look at one thing, what he looks at, and how big it is (half width, half height).</summary>
        static bool Stand(string id, out Vector3 from, out Vector3 at, out Vector2 half)
        {
            switch (id)
            {
                case "box": from = new Vector3(-1.55f, 1.62f, -2.75f); at = new Vector3(-3.62f, 0.72f, -1.30f); half = new Vector2(0.78f, 0.70f); return true;
                case "rack": from = new Vector3(-1.50f, 1.55f, -3.10f); at = new Vector3(-3.80f, 1.02f, 0.45f); half = new Vector2(1.00f, 1.15f); return true;
                case "parts": from = new Vector3(2.15f, 1.60f, -1.35f); at = new Vector3(3.56f, 0.34f, 1.02f); half = new Vector2(0.72f, 0.55f); return true;
                case "jack": from = new Vector3(2.20f, 1.45f, -3.95f); at = new Vector3(2.74f, 0.44f, -1.48f); half = new Vector2(0.58f, 0.66f); return true;
                case "gas": from = new Vector3(3.38f, 1.25f, -2.55f); at = new Vector3(3.90f, 0.28f, -0.55f); half = new Vector2(0.42f, 0.42f); return true;
            }
            from = at = Vector3.zero; half = Vector2.one; return false;
        }

        struct GaragePose { public Vector3 at; public Quaternion turn; public float fov; }

        bool garage, carGone;
        string garagePick = "", garageLit = "";
        float garageFree = 1f;
        /// <summary>Does he own what that thing is? (LifeHomeScreen.Rooms.cs; asked when a page of this room is drawn.)</summary>
        public System.Func<string, bool> GarageHas;
        EnvRoom garageDressed;
        GaragePose poseNow, poseFrom, poseTo;
        float glide = 1f, drawerAt;
        int garageSeen = -10;
        readonly Dictionary<string, Transform> garageThings = new Dictionary<string, Transform>();

        /// <summary>The camera is on its way.</summary>
        public bool GarageMoving => garage && glide < 1f;

        /// <summary>
        /// The garage fills <paramref name="panel"/>. <paramref name="pick"/>: the thing the page is about ("" = the whole room), which then
        /// stands in the left <paramref name="free"/> (0..1) of the picture. <paramref name="car"/>: the car last shown stands there.
        /// </summary>
        public RawImage AttachGarage(RectTransform panel, string pick, float free, bool car)
        {
            bool stay = Application.isPlaying && Time.frameCount - garageSeen <= 3 && room != null;   // (the page was drawn again: go on from where he looks)
            garage = true; carGone = !car; garageFree = Mathf.Clamp(free, 0.15f, 1f);
            if (!stay) glide = 1f; else if (pick != garagePick) { poseFrom = poseNow; glide = 0f; }
            garagePick = pick ?? "";
            var raw = AttachStudio(panel);
            raw.raycastTarget = false;   // (here the car is a button and does not turn)
            var drag = raw.GetComponent<CarViewerDrag>();
            if (drag != null) { if (Application.isPlaying) Destroy(drag); else DestroyImmediate(drag); }
            return raw;
        }

        void LeaveGarage()
        {
            if (!garage) return;
            garage = false; LightThing("");
            if (rig != null && !rig.gameObject.activeSelf) rig.gameObject.SetActive(true);
        }

        /// <summary>What he has bought stands in the room, on every page that shows it; the lift's posts only where the car does not turn.</summary>
        void DressGarage()
        {
            if (garageDressed != room)
            {
                garageDressed = room; garageThings.Clear(); garageLit = "";
                foreach (Transform t in room.transform) if (t.name.StartsWith("Thing_")) garageThings[t.name.Substring(6)] = t;
                if (garageThings.TryGetValue("scope", out var scope) && garageThings.TryGetValue("drawer", out var dr)) scope.SetParent(dr, false);
                foreach (var (id, x, z, w, l) in SoftUnder) if (garageThings.TryGetValue(id, out var t)) Soft(t, x, z, w, l);
            }
            foreach (var t in garageThings)
            {
                string tool = GarageRoom.Needs(t.Key); if (tool == null || t.Value == null) continue;
                bool on = GarageHas != null && GarageHas(tool) && (t.Key != "lift" || garage && garagePick == "" || UpInGarage(Toolbox.Raise.Lift)) && (t.Key != "stands" || !UpInGarage(Toolbox.Raise.Stands));
                if (t.Value.gameObject.activeSelf != on) t.Value.gameObject.SetActive(on);
            }
            DressRaise();
        }

        /// <summary>What is bought is not in the room's baked light (the floor without it must be clean), so a soft shadow lies under each: where, and how big.</summary>
        static readonly (string id, float x, float z, float w, float l)[] SoftUnder =
        {
            ("jack", 3.00f, -1.45f, 0.60f, 1.05f), ("stands", 2.38f, -1.75f, 0.55f, 0.55f), ("stands", 2.48f, -1.32f, 0.55f, 0.55f),
            ("lift", -1.64f, 0f, 0.95f, 1.05f), ("lift", 1.64f, 0f, 0.95f, 1.05f), ("impact", 1.47f, 3.50f, 0.85f, 1.35f),
        };
        const string SoftName = "Soft";

        static void Soft(Transform t, float x, float z, float w, float l)
        {
            if (ShadowMat == null) return;
            var go = new GameObject(SoftName); go.layer = t.gameObject.layer;
            go.transform.SetParent(t, false); go.transform.localPosition = new Vector3(x, 0.006f, z);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); go.transform.localScale = new Vector3(w, l, 1f);
            go.AddComponent<MeshFilter>().sharedMesh = ShadowQuad;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = ShadowMat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>The drawer and the camera: before each frame of the room.</summary>
        void PoseGarage(float aspect)
        {
            garageSeen = Time.frameCount;
            if (rig.gameObject.activeSelf == carGone) rig.gameObject.SetActive(!carGone);
            poseTo = PoseFor(garagePick, aspect);
            if (glide < 1f)
            {
                float k = glide * glide * (3f - 2f * glide);
                poseNow.at = Vector3.Lerp(poseFrom.at, poseTo.at, k); poseNow.turn = Quaternion.Slerp(poseFrom.turn, poseTo.turn, k); poseNow.fov = Mathf.Lerp(poseFrom.fov, poseTo.fov, k);
            }
            else poseNow = poseTo;
            float want = garagePick == "box" ? DrawerOut : 0f;
            drawerAt = Application.isPlaying ? Mathf.MoveTowards(drawerAt, want, Time.unscaledDeltaTime * 0.9f) : want;
            if (garageThings.TryGetValue("drawer", out var drawer)) drawer.localPosition = new Vector3(drawerAt, 0f, 0f);
            cam.fieldOfView = poseNow.fov / Mathf.Max(1f, PreviewZoom);
            cam.transform.SetPositionAndRotation(room.transform.TransformPoint(poseNow.at), room.transform.rotation * poseNow.turn);
            cam.nearClipPlane = 0.1f; cam.farClipPlane = 260f;
        }

        void TickGarage(float dt) { if (glide < 1f) glide = Mathf.Min(1f, glide + dt / GlideSeconds); }

        GaragePose PoseFor(string id, float aspect)
        {
            if (!Stand(id, out var from, out var at, out var half))
            {
                float v = 2f * Mathf.Atan(Mathf.Tan(GarageWide * 0.5f * Mathf.Deg2Rad) / aspect) * Mathf.Rad2Deg;
                return new GaragePose { at = GarageEye, turn = Quaternion.Euler(GaragePitch, GarageYaw, 0f), fov = Mathf.Clamp(v, GarageLow, 60f) };
            }
            // the thing fills its part of the picture, in the middle of it
            var to = at - from; float d = to.magnitude;
            float tanH = Mathf.Max(half.x / (d * garageFree), aspect * half.y / d) * 1.18f, tanV = Mathf.Clamp(tanH / aspect, Mathf.Tan(9f * Mathf.Deg2Rad), Mathf.Tan(33f * Mathf.Deg2Rad));
            float aside = Mathf.Atan((garageFree - 1f) * tanV * aspect) * Mathf.Rad2Deg;
            var look = Quaternion.LookRotation(to);
            return new GaragePose { at = from, turn = Quaternion.Euler(look.eulerAngles.x, look.eulerAngles.y - aside, 0f), fov = 2f * Mathf.Atan(tanV) * Mathf.Rad2Deg };
        }

        /// <summary>One thing brighter, with a little amber on it ("" = none).</summary>
        public void LightThing(string id)
        {
            id ??= "";
            if (id == garageLit) return;
            Tint(garageLit, false); garageLit = id; Tint(id, true);
        }

        MaterialPropertyBlock thingLight;

        void Tint(string id, bool on)
        {
            foreach (var part in id == "box" ? new[] { "box", "drawer" } : new[] { id })
            {
                if (!garageThings.TryGetValue(part, out var t) || t == null) continue;
                foreach (var r in t.GetComponentsInChildren<MeshRenderer>())
                {
                    if (r.name == SoftName) continue;
                    if (!on) { r.SetPropertyBlock(null); continue; }
                    thingLight ??= new MaterialPropertyBlock();
                    var c = r.sharedMaterial.GetColor("_Color") * 1.45f; c.a = 1f;
                    thingLight.SetColor("_Color", c); thingLight.SetVector("_EmitColor", new Vector4(0.075f, 0.050f, 0.010f, 1f));
                    r.SetPropertyBlock(thingLight);
                }
            }
        }

        readonly List<Vector3> spotPoints = new List<Vector3>();

        /// <summary>Where a thing ("car" = the car) lies in the picture once the camera has come to rest: 0..1 from the bottom left, and how far
        /// off it stands. False: it is not there.</summary>
        public bool GarageSpot(string id, out Rect at, out float far)
        {
            at = default; far = 0f;
            if (!garage || room == null || studioRt == null) return false;
            spotPoints.Clear();
            if (id == "car")
            {
                if (carGone) return false;
                float w = carWidth * 0.5f, l = carLength * 0.5f;
                foreach (float x in new[] { -w, w }) foreach (float z in new[] { -l, l }) { spotPoints.Add(new Vector3(x, 0.05f, z * 0.96f)); spotPoints.Add(new Vector3(x * 0.72f, carHeight, z * 0.45f)); spotPoints.Add(new Vector3(x, carHeight * 0.55f, z)); }
                for (int i = 0; i < spotPoints.Count; i++) spotPoints[i] += Vector3.up * raisedBy;
            }
            else
            {
                if (!garageThings.TryGetValue(id, out var t) || t == null || !t.gameObject.activeSelf) return false;
                foreach (var f in t.GetComponentsInChildren<MeshFilter>())
                {
                    var m = f.sharedMesh; if (m == null || f.name == SoftName) continue;
                    var M = room.transform.worldToLocalMatrix * f.transform.localToWorldMatrix;
                    if (m.isReadable) { var v = m.vertices; for (int i = 0; i < v.Length; i += 3) spotPoints.Add(M.MultiplyPoint3x4(v[i])); }
                    else for (int i = 0; i < 8; i++) spotPoints.Add(M.MultiplyPoint3x4(m.bounds.center + Vector3.Scale(m.bounds.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f))));
                }
            }
            // (the wrench lies on the tool chest and its compressor stands at the back wall: a frame round both would lie over half the room)
            if (id == "impact") spotPoints.RemoveAll(p => p.x < 0f);
            float aspect = (float)studioRt.width / Mathf.Max(1, studioRt.height);
            var pose = PoseFor(garagePick, aspect); var inv = Quaternion.Inverse(pose.turn); float ty = Mathf.Tan(pose.fov * 0.5f * Mathf.Deg2Rad), tx = ty * aspect;
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue, sum = 0f; int n = 0;
            foreach (var p in spotPoints)
            {
                var q = inv * (p - pose.at); if (q.z < 0.1f) continue;
                float u = 0.5f + 0.5f * q.x / q.z / tx, v = 0.5f + 0.5f * q.y / q.z / ty;
                x0 = Mathf.Min(x0, u); x1 = Mathf.Max(x1, u); y0 = Mathf.Min(y0, v); y1 = Mathf.Max(y1, v); sum += q.z; n++;
            }
            if (n == 0) return false;
            at = Rect.MinMaxRect(x0, y0, x1, y1); far = sum / n;
            return x1 > 0.01f && x0 < 0.99f && y1 > 0.01f && y0 < 0.99f;
        }
    }
}
