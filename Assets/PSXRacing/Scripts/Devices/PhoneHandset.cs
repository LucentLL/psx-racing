using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.Devices
{
    /// <summary>
    /// THE PLAYER'S PHONE (owner, 2026-12-25: "one phone, nokia that has a charging base"): one handset everywhere, in its base at
    /// home and in his hand anywhere. Origin: the center of its foot; Y up, the keys toward -Z, meters.
    ///
    /// WHICH MODEL, the first that is there:
    ///   Resources/Devices/Phone/handset                  the finished model (HANDSET_FOR_CODEX.md), with handset_color, _normal, _metalsmooth, _ao, _glow
    ///   Resources/Devices/PhoneKit/handset_placeholder   the owner's placeholder, reduced; never in the repository (tools/phone-kit.ps1)
    ///   a plain handset of ours, made here
    /// All three have the same parts by name: Body, Screen, Keys/Key_0..Key_9, Key_Star, Key_Pound, Key_Talk, Key_End, Key_Up, Key_Down, Lamp.
    /// </summary>
    public sealed class PhoneHandset : MonoBehaviour
    {
        const string Finished = "Devices/Phone/handset", Kit = "Devices/PhoneKit/handset_placeholder", Plain = "Devices/Phone/phone";
        /// <summary>Tools: 1 = the placeholder even beside the finished model, 2 = the plain one.</summary>
        public static int Force;

        public string Model { get; private set; }
        /// <summary>Foot to top, meters.</summary>
        public float Height { get; private set; }

        Transform lampPart;
        Renderer screen;
        readonly Dictionary<char, Transform> keys = new Dictionary<char, Transform>();
        readonly Dictionary<Transform, Vector3> rest = new Dictionary<Transform, Vector3>();
        readonly Dictionary<Transform, float> down = new Dictionary<Transform, float>();
        readonly List<Transform> moving = new List<Transform>();
        readonly List<Object> made = new List<Object>();
        readonly List<Material> glowing = new List<Material>();
        Material lampMat, screenMat;
        bool lampOn, lit = true;

        /// <summary>The handset, its foot at <paramref name="parent"/>'s place.</summary>
        public static PhoneHandset Make(Transform parent)
        {
            var go = new GameObject("PhoneHandset");
            go.transform.SetParent(parent, false);
            var h = go.AddComponent<PhoneHandset>();
            h.Build();
            return h;
        }

        // ------------------------------------------------------------------

        void Build()
        {
            var finished = Force == 0 ? Resources.Load<GameObject>(Finished) : null;
            var kit = finished == null && Force != 2 ? Resources.Load<GameObject>(Kit) : null;
            var mat = Resources.Load<Material>(Plain);
            if (finished != null || kit != null) Wear(finished != null ? finished : kit, finished != null ? Finished : Kit, mat);
            else MakePlain(mat);
            Model = finished != null ? "handset" : kit != null ? "placeholder" : "plain";
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name.StartsWith("Key_", System.StringComparison.Ordinal))
                {
                    string k = t.name.Substring(4);
                    char c = k == "Star" ? '*' : k == "Pound" ? '#' : k == "Talk" ? 'T' : k == "End" ? 'E' : k == "Up" ? 'U' : k == "Down" ? 'D' : k[0];
                    keys[c] = t; rest[t] = t.localPosition; down[t] = 0f;
                }
                if (t.name == "Lamp") lampPart = t;
                if (t.name == "Screen") screen = t.GetComponent<Renderer>();
            }
            var b = new Bounds();
            bool any = false;
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                var l = r.localBounds;
                for (int i = 0; i < 8; i++)
                {
                    var p = transform.InverseTransformPoint(r.transform.TransformPoint(l.center + Vector3.Scale(l.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1))));
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                }
            }
            Height = b.max.y;
            if (lampPart != null) { var r = lampPart.GetComponent<Renderer>(); lampMat = Own(r != null ? r.sharedMaterial : mat); if (r != null) r.sharedMaterial = lampMat; }
            if (screen != null) { screenMat = Own(mat); screenMat.SetFloat("_Smooth", 0.86f); screenMat.SetColor("_Color", new Color(0.62f, 0.62f, 0.62f, 1f)); screen.sharedMaterial = screenMat; }
            Lamp(false); Backlight(true);
        }

        Material Own(Material from) { var m = new Material(from) { hideFlags = HideFlags.DontSave }; made.Add(m); return m; }

        /// <summary>A delivered model: its parts as they are, one material for all of it with its own maps.</summary>
        void Wear(GameObject prefab, string at, Material mat)
        {
            var go = Instantiate(prefab, transform, false);
            go.name = prefab.name;
            // (its own root's turn and scale stay: that is how the file says which way is up)
            var m = Own(mat);
            Texture2D T(string what) => Resources.Load<Texture2D>(at + "_" + what);
            if (T("color") != null) m.SetTexture("_MainTex", T("color"));
            if (T("normal") != null) m.SetTexture("_BumpMap", T("normal"));
            if (T("metalsmooth") != null) { m.SetTexture("_MetalSmooth", T("metalsmooth")); m.SetFloat("_Metal", 1f); m.SetFloat("_Smooth", 1f); }
            if (T("ao") != null) m.SetTexture("_AoMap", T("ao"));
            if (T("glow") != null) m.SetTexture("_GlowMap", T("glow"));
            glowing.Add(m);
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                var all = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < all.Length; i++) all[i] = m;
                r.sharedMaterials = all;
            }
        }

        // ------------------------------------------------------------------
        //  what it does
        // ------------------------------------------------------------------

        public bool HasKey(char c) => keys.ContainsKey(c);
        /// <summary>'0'..'9', '*', '#', 'T' talk, 'E' end: down for a moment, then back up.</summary>
        public void Press(char c, float seconds = 0.09f)
        {
            if (!keys.TryGetValue(c, out var t)) return;
            down[t] = Time.unscaledTime + seconds;
            if (!moving.Contains(t)) moving.Add(t);
        }

        /// <summary>The key's place, for whatever points at it.</summary>
        public Transform Key(char c) => keys.TryGetValue(c, out var t) ? t : null;

        /// <summary>A key is on its way down or up.</summary>
        public bool Moving => moving.Count > 0;

        /// <summary>The key under a ray (a pointer's), or 0.</summary>
        public char KeyAt(Ray world)
        {
            char best = '\0';
            float near = float.MaxValue;
            foreach (var k in keys)
            {
                var r = k.Value.GetComponent<Renderer>();
                if (r == null) continue;
                var t = k.Value;
                var ray = new Ray(t.InverseTransformPoint(world.origin), t.InverseTransformDirection(world.direction));
                var b = r.localBounds;
                b.Expand(b.size.magnitude * 0.10f);   // (a finger is wider than a key)
                if (b.IntersectRay(ray, out float d) && d < near) { near = d; best = k.Key; }
            }
            return best;
        }

        /// <summary>For the phone on the desk: it rings (true) - the lamp, the keys and the screen are lit - or it stands there, dark.</summary>
        public void SetLit(bool on) { Lamp(on); Backlight(on); }

        /// <summary>It rings: the lamp.</summary>
        public void Lamp(bool on)
        {
            lampOn = on;
            if (lampMat != null) lampMat.SetColor("_Glow", on ? new Color(1.6f, 1.15f, 0.35f, 1f) : Color.black);
            if (lampMat != null && on) lampMat.SetTexture("_GlowMap", Texture2D.whiteTexture);
        }
        public bool LampOn => lampOn;

        /// <summary>The green light behind the keys and the screen.</summary>
        public void Backlight(bool on)
        {
            lit = on;
            foreach (var m in glowing) m.SetColor("_Glow", on ? new Color(0.20f, 0.30f, 0.13f, 1f) : Color.black);
            if (screenMat != null) screenMat.SetColor("_Glow", on ? new Color(0.72f, 0.78f, 0.62f, 1f) : new Color(0.12f, 0.13f, 0.10f, 1f));
        }

        public void SetScreen(Texture picture)
        {
            if (screenMat == null) return;
            screenMat.SetTexture("_MainTex", picture);
            screenMat.SetTexture("_GlowMap", picture);
            Backlight(lit);
        }

        void LateUpdate()
        {
            for (int i = moving.Count - 1; i >= 0; i--)
            {
                var t = moving[i];
                bool held = Time.unscaledTime < down[t];
                var way = t.parent.InverseTransformVector(transform.forward) * 0.001f;   // 1 mm into the housing
                var to = rest[t] + (held ? way : Vector3.zero);
                t.localPosition = Vector3.MoveTowards(t.localPosition, to, way.magnitude * Time.unscaledDeltaTime / 0.03f);
                if (!held && t.localPosition == rest[t]) moving.RemoveAt(i);
            }
        }

        void OnDestroy()
        {
            foreach (var o in made) if (o != null) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
        }

        // ------------------------------------------------------------------
        //  the plain one
        // ------------------------------------------------------------------

        void MakePlain(Material mat)
        {
            Material M(Color c, float smooth, float metal = 0f) { var m = Own(mat); m.SetColor("_Color", c); m.SetFloat("_Smooth", smooth); m.SetFloat("_Metal", metal); return m; }
            var shell = M(new Color(0.035f, 0.040f, 0.052f), 0.50f); var rim = M(new Color(0.48f, 0.49f, 0.51f), 0.62f, 0.8f); var black = M(new Color(0.010f, 0.010f, 0.012f), 0.45f);
            var rubber = M(Color.white, 0.42f);
            var sheet = KeySheet();
            rubber.SetTexture("_MainTex", sheet); rubber.SetTexture("_GlowMap", sheet);
            glowing.Add(rubber);

            // (z: 0 is the middle of the housing, the face is toward -Z)
            Part("Body", transform, Pill(0.048f, 0.113f, 0.016f, -0.0110f, 0.0110f, 0.0042f, 0.10f), new Vector3(0f, 0.0565f, 0f), shell);
            var body = transform.Find("Body");
            Part("Rim", body, Pill(0.0400f, 0.0480f, 0.012f, -0.0004f, 0.0004f, 0.0003f, 0f), new Vector3(0f, 0.0215f, -0.01115f), rim);
            Part("Glass", body, Pill(0.0372f, 0.0452f, 0.011f, -0.0004f, 0.0004f, 0.0003f, 0f), new Vector3(0f, 0.0215f, -0.01145f), black);
            for (int i = 0; i < 5; i++) Part("Ear" + i, body, Pill(0.0012f, 0.0044f, 0.0006f, -0.0002f, 0.0002f, 0.0001f, 0f), new Vector3((i - 2) * 0.0026f, 0.0400f, -0.01190f), rim);
            Part("Mic", body, Pill(0.0050f, 0.0010f, 0.0005f, -0.0002f, 0.0002f, 0.0001f, 0f), new Vector3(0f, -0.0520f, -0.01085f), black);
            Part("Screen", transform, Face(0.0320f, 0.0240f), new Vector3(0f, 0.0740f, -0.01195f), black);
            Part("Lamp", transform, Pill(0.0060f, 0.0018f, 0.0008f, -0.0004f, 0.0004f, 0.0003f, 0f), new Vector3(0f, 0.1085f, -0.0112f), M(new Color(0.55f, 0.52f, 0.40f), 0.6f));

            var pad = new GameObject("Keys").transform;
            pad.SetParent(transform, false);
            string[] names = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "Star", "0", "Pound" };
            for (int i = 0; i < names.Length; i++)
                Part("Key_" + names[i], pad, Pill(0.0110f, 0.0064f, 0.0030f, -0.0013f, 0.0013f, 0.0009f, 0f, Cell(i)), new Vector3((i % 3 - 1) * 0.0134f, 0.0345f - i / 3 * 0.0086f, -0.0113f), rubber);
            Part("Key_Talk", pad, Pill(0.0110f, 0.0056f, 0.0026f, -0.0013f, 0.0013f, 0.0009f, 0f), new Vector3(-0.0134f, 0.0432f, -0.0113f), M(new Color(0.06f, 0.24f, 0.09f), 0.45f));
            Part("Key_End", pad, Pill(0.0110f, 0.0056f, 0.0026f, -0.0013f, 0.0013f, 0.0009f, 0f), new Vector3(0.0134f, 0.0432f, -0.0113f), M(new Color(0.33f, 0.05f, 0.04f), 0.45f));
            Part("Key_Up", pad, Pill(0.0100f, 0.0024f, 0.0011f, -0.0013f, 0.0013f, 0.0009f, 0f), new Vector3(0f, 0.0449f, -0.0113f), rim);
            Part("Key_Down", pad, Pill(0.0100f, 0.0024f, 0.0011f, -0.0013f, 0.0013f, 0.0009f, 0f), new Vector3(0f, 0.0416f, -0.0113f), rim);
        }

        void Part(string name, Transform parent, Mesh mesh, Vector3 at, Material m)
        {
            made.Add(mesh);
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = m;
        }

        // the key labels: 4 x 4 cells of 64 x 40, the digit and its letters
        const int CellW = 64, CellH = 40;
        static Rect Cell(int i) => new Rect(i % 4 * 0.25f, 1f - (i / 4 + 1) * 0.25f, 0.25f, 0.25f);

        Texture2D KeySheet()
        {
            string[] digit = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "*", "0", "#" };
            string[] letters = { "", "ABC", "DEF", "GHI", "JKL", "MNO", "PQRS", "TUV", "WXYZ", "", "", "" };
            const int W = CellW * 4, H = CellH * 4;
            var f = new bool[W * H];
            for (int i = 0; i < 12; i++)
            {
                int x = i % 4 * CellW, y = i / 4 * CellH, wide = letters[i].Length * 6;
                PhoneLcd.Letter(f, W, H, digit[i][0], x + (wide == 0 ? 25 : 9), y + 10, 3);
                for (int k = 0; k < letters[i].Length; k++) PhoneLcd.Letter(f, W, H, letters[i][k], x + 30 + k * 7, y + 18, 1);
            }
            var px = new Color32[W * H];
            var keyC = new Color32(196, 199, 198, 255); var ink = new Color32(20, 22, 28, 255);
            for (int j = 0; j < H; j++) for (int i = 0; i < W; i++) px[(H - 1 - j) * W + i] = f[j * W + i] ? ink : keyC;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = "PhoneKeys", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp, anisoLevel = 4 };
            t.SetPixels32(px); t.Apply(true);
            made.Add(t);
            return t;
        }

        /// <summary>The flat screen, its picture upright from the front.</summary>
        static Mesh Face(float w, float h)
        {
            var m = new Mesh { name = "PhoneScreen", hideFlags = HideFlags.DontSave };
            m.vertices = new[] { new Vector3(-w / 2, -h / 2), new Vector3(-w / 2, h / 2), new Vector3(w / 2, h / 2), new Vector3(w / 2, -h / 2) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
            m.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            m.RecalculateBounds();
            return m;
        }

        /// <summary>
        /// A slab with round corners (radius r) and round edges (bevel b), from z0 (the face) to z1. <paramref name="waist"/>: how much
        /// narrower it is toward the foot. <paramref name="uv"/>: the part of the sheet its face shows.
        /// </summary>
        static Mesh Pill(float w, float h, float r, float z0, float z1, float b, float waist, Rect? uv = null)
        {
            const int Corner = 7, Edge = 5;
            r = Mathf.Min(r, Mathf.Min(w, h) * 0.5f);
            var way = new List<Vector2>(); var mid = new List<Vector2>();
            for (int c = 0; c < 4; c++)
                for (int k = 0; k <= Corner; k++)
                {
                    float a = (c + k / (float)Corner) * Mathf.PI * 0.5f;
                    way.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)));
                    mid.Add(new Vector2((c == 0 || c == 3 ? 1f : -1f) * (w * 0.5f - r), (c < 2 ? 1f : -1f) * (h * 0.5f - r)));
                }
            int n = way.Count;
            var v = new List<Vector3>(); var nn = new List<Vector3>(); var t = new List<Vector2>(); var tri = new List<int>();
            var cell = uv ?? new Rect(0f, 0f, 1f, 1f);
            void Ring(float z, float inset, float up)   // up: -1 faces the front, 0 the side, 1 the back
            {
                for (int i = 0; i < n; i++)
                {
                    var p = mid[i] + way[i] * (r - inset);
                    var side = new Vector3(way[i].x, way[i].y, 0f) * Mathf.Sqrt(Mathf.Max(0f, 1f - up * up)) + Vector3.forward * up;
                    float k = 1f - waist * Mathf.SmoothStep(0f, 1f, 0.5f - p.y / h);
                    v.Add(new Vector3(p.x * k, p.y, z)); nn.Add(side.normalized);
                    t.Add(new Vector2(cell.x + cell.width * (p.x / w + 0.5f), cell.y + cell.height * (p.y / h + 0.5f)));
                }
            }
            for (int e = 0; e <= Edge; e++) { float a = (1f - e / (float)Edge) * Mathf.PI * 0.5f; Ring(z0 + b * (1f - Mathf.Sin(a)), b * (1f - Mathf.Cos(a)), -Mathf.Sin(a)); }
            for (int e = 0; e <= Edge; e++) { float a = e / (float)Edge * Mathf.PI * 0.5f; Ring(z1 - b * (1f - Mathf.Sin(a)), b * (1f - Mathf.Cos(a)), Mathf.Sin(a)); }
            int rings = v.Count / n;
            for (int g = 0; g < rings - 1; g++)
                for (int i = 0; i < n; i++)
                {
                    int a = g * n + i, c = g * n + (i + 1) % n;
                    tri.Add(a); tri.Add(c); tri.Add(a + n); tri.Add(c); tri.Add(c + n); tri.Add(a + n);
                }
            for (int s = 0; s < 2; s++)
            {
                int first = s == 0 ? 0 : (rings - 1) * n, at = v.Count;
                v.Add(new Vector3(0f, 0f, s == 0 ? z0 : z1)); nn.Add(s == 0 ? Vector3.back : Vector3.forward); t.Add(cell.center);
                for (int i = 0; i < n; i++)
                {
                    int a = first + i, c = first + (i + 1) % n;
                    if (s == 0) { tri.Add(at); tri.Add(c); tri.Add(a); } else { tri.Add(at); tri.Add(a); tri.Add(c); }
                }
            }
            var m = new Mesh { name = "PhonePill", hideFlags = HideFlags.DontSave };
            m.SetVertices(v); m.SetNormals(nn); m.SetUVs(0, t); m.SetTriangles(tri, 0);
            m.RecalculateBounds();
            return m;
        }
    }
}
