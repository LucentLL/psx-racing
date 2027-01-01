using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace PSXRacing.People
{
    /// <summary>
    /// THE INSIDE OF A SHOP as one picture (owner, 2026-12-31: a clothing shop and a wheel shop): a slat wall with its rails, a wooden floor, track lights,
    /// far below everything, drawn with its own shader (PSX/ShopRoom) and only when something in it has changed. Who uses it puts the goods in and asks
    /// where a thing lies on the page (<see cref="OnPage"/>). The wall is z = 0, the viewer is at -z, x = 0 is the middle, y = 0 the floor.
    /// </summary>
    public sealed class ShopRoom : MonoBehaviour
    {
        public const int Garment = 0, Slats = 1, Boards = 2, Painted = 3, Chrome = 4, Lamp = 5, Wheel = 6;
        const float DeepM = -2600f, Fov = 22f, Ceiling = 3.62f; const int MaxPx = 3840;
        static readonly int AtId = Shader.PropertyToID("_ShopAt"), BoxId = Shader.PropertyToID("_ShopBox"), BoxesId = Shader.PropertyToID("_ShopBoxes");

        static int rooms; RawImage view; RenderTexture shown, big; GameObject rig; Camera cam; Mesh cube; Shader paint; float wide, high, low; readonly List<Material> mats = new List<Material>();
        readonly Vector4[] boxes = new Vector4[64]; int boxCount;
        /// <summary>Something has changed: the next LateUpdate draws it.</summary>
        public bool Dirty; public RenderTexture Picture => shown; public bool Works => paint != null;

        /// <summary>The room; <paramref name="showWide"/> by <paramref name="showHigh"/> metres of the wall are always in the picture, from <paramref name="under"/> up.</summary>
        public void Open(float showWide, float showHigh, float under, Color wood, Color floor, Color walls)
        {
            view = GetComponent<RawImage>(); view.color = Color.black; wide = showWide; high = showHigh; low = under; paint = Shader.Find("PSX/ShopRoom"); if (paint == null || !paint.isSupported) { paint = null; return; }
            rig = new GameObject("ShopRoomRig") { hideFlags = HideFlags.DontSave }; rig.transform.position = new Vector3(0f, DeepM - 12f * (rooms++ % 16), 0f);   // (two rooms at once never stand in each other)
            var c = new GameObject("Eye"); c.transform.SetParent(rig.transform, false); cam = c.AddComponent<Camera>(); cam.enabled = false; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black; cam.fieldOfView = Fov; cam.nearClipPlane = 0.5f; cam.farClipPlane = 60f;
            const float Side = 5.6f, Front = -9f;
            Box(new Vector3(0f, Ceiling * 0.5f, 0.05f), new Vector3(Side * 2f, Ceiling, 0.1f), Slats, wood); Box(new Vector3(0f, -0.05f, Front * 0.5f), new Vector3(Side * 2f, 0.1f, -Front), Boards, floor, 0.45f);
            Box(new Vector3(0f, 0.07f, -0.012f), new Vector3(Side * 2f, 0.14f, 0.024f), Painted, walls * 0.8f); Box(new Vector3(0f, Ceiling + 0.05f, Front * 0.5f), new Vector3(Side * 2f, 0.1f, -Front), Painted, new Color(0.62f, 0.60f, 0.57f));
            foreach (float s in new[] { -1f, 1f }) Box(new Vector3(s * (Side + 0.05f), Ceiling * 0.5f, Front * 0.5f), new Vector3(0.1f, Ceiling, -Front), Painted, walls);
            var black = new Color(0.05f, 0.05f, 0.055f); Box(new Vector3(0f, Ceiling - 0.05f, -1.95f), new Vector3(8.2f, 0.035f, 0.05f), Painted, black, 0.5f);
            for (int i = 0; i < 7; i++)
            {
                var at = new Vector3(-3.3f + i * 1.1f, Ceiling - 0.17f, -1.95f); var turn = Quaternion.LookRotation(new Vector3(0f, -2.05f, 1.95f)); Box(at, new Vector3(0.10f, 0.10f, 0.20f), Painted, black, 0.5f).transform.localRotation = turn;
                var g = Box(at + turn * new Vector3(0f, 0f, 0.101f), new Vector3(0.078f, 0.078f, 0.006f), Lamp, new Color(1f, 0.95f, 0.84f)); g.transform.localRotation = turn;
            }
            Dirty = true;
        }

        public Material Stuff(int kind, Color c, float gloss = 0.2f) { var m = new Material(paint) { hideFlags = HideFlags.DontSave, color = c }; m.SetFloat("_Kind", kind); m.SetFloat("_Gloss", gloss); mats.Add(m); return m; }

        public GameObject Put(string name, Mesh mesh, Material m, Vector3 at, Quaternion turn)
        {
            var g = new GameObject(name); g.transform.SetParent(rig.transform, false); g.transform.localPosition = at; g.transform.localRotation = turn; g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off; Dirty = true; return g;
        }

        readonly Dictionary<(int, Color, float), Material> plain = new Dictionary<(int, Color, float), Material>();
        public GameObject Box(Vector3 middle, Vector3 size, int kind, Color c, float gloss = 0.2f)
        {
            if (cube == null) cube = Cube(); if (!plain.TryGetValue((kind, c, gloss), out var m)) plain[(kind, c, gloss)] = m = Stuff(kind, c, gloss);
            var g = Put("Box", cube, m, middle, Quaternion.identity); g.transform.localScale = size; return g;
        }
        static Mesh Cube()
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            foreach (var d in new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back })
            {
                var a = Mathf.Abs(d.y) > 0.5f ? Vector3.right : Vector3.up; var b = Vector3.Cross(d, a); int k = v.Count;
                foreach (var q in new[] { new Vector2(-1f, -1f), new Vector2(-1f, 1f), new Vector2(1f, 1f), new Vector2(1f, -1f) }) { v.Add((d + a * q.x + b * q.y) * 0.5f); n.Add(d); uv.Add(q * 0.5f + Vector2.one * 0.5f); }
                t.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
            }
            var m = new Mesh { name = "Shop box", hideFlags = HideFlags.DontSave }; m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateBounds(); return m;
        }

        /// <summary>What hangs before the wall and shades it: middle and half size, metres.</summary>
        public void Shades(List<Vector4> l) { boxCount = Mathf.Min(l.Count, boxes.Length); for (int i = 0; i < boxCount; i++) boxes[i] = l[i]; Dirty = true; }

        /// <summary>How many metres of the wall this view shows across.</summary>
        public float Shows => Mathf.Max(wide, high * Aspect);
        float Aspect { get { var r = ((RectTransform)transform).rect; return r.height > 1f ? r.width / r.height : 2f; } }
        void Aim(float aspect)
        {
            float half = Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad), away = Mathf.Max(high * 0.5f / half, wide * 0.5f / (half * aspect)), shows = away * half * 2f;
            // (a narrow screen shows more above and below: two thirds of it go to the floor, which has something to show)
            float mid = low + high * 0.5f - (shows - high) * 0.10f; cam.aspect = aspect; cam.transform.localPosition = new Vector3(0f, mid, -away); cam.transform.localRotation = Quaternion.identity;
        }
        /// <summary>Where this box of the room lies on the view, in the view's own units from its lower left corner.</summary>
        public Rect OnPage(Vector3 lo, Vector3 hi)
        {
            var r = ((RectTransform)transform).rect; if (cam == null) return new Rect(0f, 0f, 10f, 10f); Aim(Aspect); Vector2 a = Vector2.one * 9f, b = -a;
            for (int i = 0; i < 8; i++) { Vector2 q = cam.WorldToViewportPoint(rig.transform.position + new Vector3((i & 1) == 0 ? lo.x : hi.x, (i & 2) == 0 ? lo.y : hi.y, (i & 4) == 0 ? lo.z : hi.z)); a = Vector2.Min(a, q); b = Vector2.Max(b, q); }
            return Rect.MinMaxRect(a.x * r.width, a.y * r.height, b.x * r.width, b.y * r.height);
        }

        void LateUpdate() { if (Dirty || shown == null || !shown.IsCreated()) Draw(); }

        public void Draw()
        {
            if (cam == null) return; var r = view.rectTransform.rect; float s = PersonStage.ToolScale > 0f ? PersonStage.ToolScale : view.canvas != null ? view.canvas.rootCanvas.scaleFactor : 1f; if (r.width < 4f || r.height < 4f) return; Dirty = false;
            float k = Mathf.Min(s, MaxPx / Mathf.Max(r.width, r.height)); Targets(Mathf.RoundToInt(r.width * k), Mathf.RoundToInt(r.height * k)); Aim((float)shown.width / shown.height);
            Shader.SetGlobalVector(AtId, rig.transform.position); Shader.SetGlobalVectorArray(BoxId, boxes); Shader.SetGlobalFloat(BoxesId, boxCount);
            var req = new RenderPipeline.StandardRequest { destination = big }; if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req); else { cam.targetTexture = big; cam.Render(); cam.targetTexture = null; }
            Graphics.Blit(big, shown); view.texture = shown; view.color = Color.white;
        }

        void Targets(int w, int h)
        {
            if (shown != null && shown.width == w && shown.height == h) { if (!shown.IsCreated()) shown.Create(); return; }
            foreach (var t in new[] { shown, big }) if (t != null) { t.Release(); Kill(t); } shown = big = null; if (w < 1 || h < 1) return; float up = !PlatformProfile.PC && !Application.isEditor ? 1.4f : w > 2700 ? 1.5f : 2f;
            shown = new RenderTexture(w, h, 0, RenderTextureFormat.Default) { name = "ShopRoom", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp }; big = new RenderTexture(Mathf.RoundToInt(w * up), Mathf.RoundToInt(h * up), 24, RenderTextureFormat.Default) { name = "ShopRoom big", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            shown.Create(); big.Create();
        }

        static void Kill(Object o) { if (o == null) return; if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
        void OnEnable() { if (rig != null) rig.SetActive(true); Dirty = true; }
        void OnDisable() { if (rig != null) rig.SetActive(false); }
        void OnDestroy() { Kill(rig); Kill(cube); foreach (var m in mats) Kill(m); Targets(0, 0); }
    }
}
