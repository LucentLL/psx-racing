// CITYSIM: materials, shaders and textures as named bags of values; nothing is ever drawn.
using System;
using System.Collections.Generic;
using UnityEngine.Rendering;

namespace UnityEngine
{
    public sealed class Shader : Object
    {
        static readonly Dictionary<string, int> ids = new Dictionary<string, int>();
        static readonly List<string> names = new List<string> { "" };
        static readonly Dictionary<int, object> globals = new Dictionary<int, object>();
        static readonly Dictionary<string, Shader> found = new Dictionary<string, Shader>();
        static readonly HashSet<string> kw = new HashSet<string>();
        internal HashSet<string> simProps;
        public static int PropertyToID(string n) { lock (ids) { if (!ids.TryGetValue(n, out int i)) { i = names.Count; ids[n] = i; names.Add(n); } return i; } }
        internal static string SimProp(int id) { lock (ids) return names[id]; }
        public static Shader Find(string n) { lock (found) { if (!found.TryGetValue(n, out var s)) found[n] = s = CitySim.Assets.ShaderNamed(n) ?? new Shader { simName = n }; return s; } }
        internal static Shader SimNew(string n, HashSet<string> props) => new Shader { simName = n, simProps = props, simPersistent = true };
        public bool isSupported => true;
        public int renderQueue => 2000;
        public int passCount => 1;
        internal bool SimHas(string p) => simProps == null || simProps.Contains(p);
        static T G<T>(int id) { lock (globals) return globals.TryGetValue(id, out var o) && o is T t ? t : default; }
        static void S(int id, object o) { lock (globals) globals[id] = o; }
        public static void SetGlobalFloat(string n, float v) => S(PropertyToID(n), v);
        public static void SetGlobalFloat(int n, float v) => S(n, v);
        public static void SetGlobalInt(string n, int v) => S(PropertyToID(n), (float)v);
        public static void SetGlobalInt(int n, int v) => S(n, (float)v);
        public static void SetGlobalInteger(string n, int v) => S(PropertyToID(n), (float)v);
        public static void SetGlobalInteger(int n, int v) => S(n, (float)v);
        public static void SetGlobalColor(string n, Color v) => S(PropertyToID(n), (Vector4)v);
        public static void SetGlobalColor(int n, Color v) => S(n, (Vector4)v);
        public static void SetGlobalVector(string n, Vector4 v) => S(PropertyToID(n), v);
        public static void SetGlobalVector(int n, Vector4 v) => S(n, v);
        public static void SetGlobalTexture(string n, Texture v) => S(PropertyToID(n), v);
        public static void SetGlobalTexture(int n, Texture v) => S(n, v);
        public static void SetGlobalMatrix(string n, Matrix4x4 v) => S(PropertyToID(n), v);
        public static void SetGlobalMatrix(int n, Matrix4x4 v) => S(n, v);
        public static void SetGlobalVectorArray(string n, Vector4[] v) => S(PropertyToID(n), v.Clone());
        public static void SetGlobalVectorArray(int n, Vector4[] v) => S(n, v.Clone());
        public static void SetGlobalFloatArray(string n, float[] v) => S(PropertyToID(n), v.Clone());
        public static void SetGlobalFloatArray(int n, float[] v) => S(n, v.Clone());
        public static void SetGlobalBuffer(string n, GraphicsBuffer b) { }
        public static void SetGlobalBuffer(int n, GraphicsBuffer b) { }
        public static float GetGlobalFloat(string n) => G<float>(PropertyToID(n));
        public static float GetGlobalFloat(int n) => G<float>(n);
        public static Vector4 GetGlobalVector(string n) => G<Vector4>(PropertyToID(n));
        public static Vector4 GetGlobalVector(int n) => G<Vector4>(n);
        public static Color GetGlobalColor(string n) => (Color)G<Vector4>(PropertyToID(n));
        public static Texture GetGlobalTexture(string n) => G<Texture>(PropertyToID(n));
        public static Texture GetGlobalTexture(int n) => G<Texture>(n);
        public static void EnableKeyword(string k) { lock (kw) kw.Add(k); }
        public static void DisableKeyword(string k) { lock (kw) kw.Remove(k); }
        public static bool IsKeywordEnabled(string k) { lock (kw) return kw.Contains(k); }
        public static void WarmupAllShaders() { }
    }

    public class Material : Object
    {
        internal readonly Dictionary<string, object> p = new Dictionary<string, object>();
        internal readonly HashSet<string> kws = new HashSet<string>();
        public Material(Shader s) { if (s is null) throw new ArgumentNullException("shader"); shader = s; simName = s.name; }
        public Material(Material m) { if (m is null) throw new ArgumentNullException("source"); shader = m.shader; simName = m.simName; Take(m); }
        void Take(Material m) { foreach (var k in m.p) p[k.Key] = k.Value; foreach (var k in m.kws) kws.Add(k); renderQueue = m.renderQueue; enableInstancing = m.enableInstancing; }
        public Shader shader { get; set; }
        public int renderQueue { get; set; } = 2000;
        public bool enableInstancing { get; set; }
        public bool doubleSidedGI { get; set; }
        public MaterialGlobalIlluminationFlags globalIlluminationFlags { get; set; }
        public int passCount => 1;
        public void CopyPropertiesFromMaterial(Material m) { p.Clear(); kws.Clear(); Take(m); }
        static string N(int id) => Shader.SimProp(id);
        T G<T>(string n) => p.TryGetValue(n, out var o) && o is T t ? t : default;
        public bool HasProperty(string n) => p.ContainsKey(n) || shader.SimHas(n);
        public bool HasProperty(int n) => HasProperty(N(n));
        public bool HasTexture(string n) => HasProperty(n);
        public bool HasFloat(string n) => HasProperty(n);
        public bool HasColor(string n) => HasProperty(n);
        public bool HasVector(string n) => HasProperty(n);
        public float GetFloat(string n) => G<float>(n);
        public float GetFloat(int n) => G<float>(N(n));
        public void SetFloat(string n, float v) => p[n] = v;
        public void SetFloat(int n, float v) => p[N(n)] = v;
        public int GetInt(string n) => (int)G<float>(n);
        public int GetInt(int n) => GetInt(N(n));
        public void SetInt(string n, int v) => p[n] = (float)v;
        public void SetInt(int n, int v) => p[N(n)] = (float)v;
        public int GetInteger(string n) => GetInt(n);
        public void SetInteger(string n, int v) => SetInt(n, v);
        public Color GetColor(string n) => p.TryGetValue(n, out var o) ? o is Color c ? c : o is Vector4 v ? (Color)v : Color.white : Color.white;
        public Color GetColor(int n) => GetColor(N(n));
        public void SetColor(string n, Color v) => p[n] = v;
        public void SetColor(int n, Color v) => p[N(n)] = v;
        public Vector4 GetVector(string n) => p.TryGetValue(n, out var o) ? o is Vector4 v ? v : o is Color c ? (Vector4)c : Vector4.zero : Vector4.zero;
        public Vector4 GetVector(int n) => GetVector(N(n));
        public void SetVector(string n, Vector4 v) => p[n] = v;
        public void SetVector(int n, Vector4 v) => p[N(n)] = v;
        public Texture GetTexture(string n) => G<Texture>(n);
        public Texture GetTexture(int n) => G<Texture>(N(n));
        public void SetTexture(string n, Texture v) => p[n] = v;
        public void SetTexture(int n, Texture v) => p[N(n)] = v;
        public void SetMatrix(string n, Matrix4x4 v) => p[n] = v;
        public void SetMatrix(int n, Matrix4x4 v) => p[N(n)] = v;
        public void SetFloatArray(string n, float[] v) => p[n] = v;
        public void SetFloatArray(int n, float[] v) => p[N(n)] = v;
        public void SetVectorArray(string n, Vector4[] v) => p[n] = v;
        public void SetVectorArray(int n, Vector4[] v) => p[N(n)] = v;
        public Vector4[] GetVectorArray(int n) => G<Vector4[]>(N(n));
        public Vector4[] GetVectorArray(string n) => G<Vector4[]>(n);
        public Vector2 GetTextureScale(string n) => p.TryGetValue(n + "__ST", out var o) && o is Vector4 v ? new Vector2(v.x, v.y) : Vector2.one;
        public Vector2 GetTextureOffset(string n) => p.TryGetValue(n + "__ST", out var o) && o is Vector4 v ? new Vector2(v.z, v.w) : Vector2.zero;
        public Vector2 GetTextureScale(int n) => GetTextureScale(N(n));
        public Vector2 GetTextureOffset(int n) => GetTextureOffset(N(n));
        public void SetTextureScale(string n, Vector2 s) { var o = GetTextureOffset(n); p[n + "__ST"] = new Vector4(s.x, s.y, o.x, o.y); }
        public void SetTextureOffset(string n, Vector2 o) { var s = GetTextureScale(n); p[n + "__ST"] = new Vector4(s.x, s.y, o.x, o.y); }
        public void SetTextureScale(int n, Vector2 s) => SetTextureScale(N(n), s);
        public void SetTextureOffset(int n, Vector2 s) => SetTextureOffset(N(n), s);
        public Texture mainTexture { get => GetTexture("_MainTex"); set => SetTexture("_MainTex", value); }
        public Vector2 mainTextureScale { get => GetTextureScale("_MainTex"); set => SetTextureScale("_MainTex", value); }
        public Vector2 mainTextureOffset { get => GetTextureOffset("_MainTex"); set => SetTextureOffset("_MainTex", value); }
        public Color color { get => GetColor("_Color"); set => SetColor("_Color", value); }
        public void EnableKeyword(string k) => kws.Add(k);
        public void DisableKeyword(string k) => kws.Remove(k);
        public bool IsKeywordEnabled(string k) => kws.Contains(k);
        public string[] shaderKeywords { get => new List<string>(kws).ToArray(); set { kws.Clear(); if (value != null) foreach (var k in value) kws.Add(k); } }
        public void GetTexturePropertyNameIDs(List<int> l) { l.Clear(); foreach (var k in p) if (k.Value is Texture) l.Add(Shader.PropertyToID(k.Key)); }
        public int[] GetTexturePropertyNameIDs() { var l = new List<int>(); GetTexturePropertyNameIDs(l); return l.ToArray(); }
        public string[] GetTexturePropertyNames() { var l = new List<string>(); foreach (var k in p) if (k.Value is Texture) l.Add(k.Key); return l.ToArray(); }
        public void SetOverrideTag(string t, string v) { }
        public string GetTag(string t, bool f, string d) => d;
        public string GetTag(string t, bool f) => "";
        public void SetShaderPassEnabled(string n, bool e) { }
        public bool SetPass(int i) => false;
        public void SetBuffer(string n, GraphicsBuffer b) { }
        public void SetBuffer(int n, GraphicsBuffer b) { }
    }

    public sealed class MaterialPropertyBlock
    {
        Dictionary<int, object> p = new Dictionary<int, object>();
        static int I(string n) => Shader.PropertyToID(n);
        internal MaterialPropertyBlock SimCopy() => new MaterialPropertyBlock { p = new Dictionary<int, object>(p) };
        internal void SimTake(MaterialPropertyBlock b) { p = b == null ? new Dictionary<int, object>() : new Dictionary<int, object>(b.p); }
        public bool isEmpty => p.Count == 0;
        public void Clear() => p.Clear();
        public void SetFloat(string n, float v) => p[I(n)] = v;
        public void SetFloat(int n, float v) => p[n] = v;
        public float GetFloat(int n) => p.TryGetValue(n, out var o) && o is float f ? f : 0f;
        public float GetFloat(string n) => GetFloat(I(n));
        public void SetInt(string n, int v) => p[I(n)] = (float)v;
        public void SetInt(int n, int v) => p[n] = (float)v;
        public void SetColor(string n, Color v) => p[I(n)] = v;
        public void SetColor(int n, Color v) => p[n] = v;
        public void SetVector(string n, Vector4 v) => p[I(n)] = v;
        public void SetVector(int n, Vector4 v) => p[n] = v;
        public Vector4 GetVector(int n) => p.TryGetValue(n, out var o) && o is Vector4 v ? v : Vector4.zero;
        public void SetTexture(string n, Texture v) => p[I(n)] = v;
        public void SetTexture(int n, Texture v) => p[n] = v;
        public Texture GetTexture(int n) => p.TryGetValue(n, out var o) ? o as Texture : null;
        public void SetMatrix(string n, Matrix4x4 v) => p[I(n)] = v;
        public void SetMatrix(int n, Matrix4x4 v) => p[n] = v;
        public void SetVectorArray(int n, Vector4[] v) => p[n] = v;
        public void SetVectorArray(string n, Vector4[] v) => p[I(n)] = v;
        public void SetFloatArray(int n, float[] v) => p[n] = v;
        public void SetFloatArray(string n, float[] v) => p[I(n)] = v;
    }

    public class Texture : Object
    {
        internal int simW = 1, simH = 1; internal string simFile; bool sized;
        void Size() { if (simFile != null && !sized) { sized = true; CitySim.Assets.ImageSize(simFile, out simW, out simH); } }
        public virtual int width { get { Size(); return simW; } set => simW = value; }
        public virtual int height { get { Size(); return simH; } set => simH = value; }
        public FilterMode filterMode { get; set; } = FilterMode.Bilinear;
        public int anisoLevel { get; set; } = 1;
        public TextureWrapMode wrapMode { get; set; }
        public TextureWrapMode wrapModeU { get; set; }
        public TextureWrapMode wrapModeV { get; set; }
        public float mipMapBias { get; set; }
        public int mipmapCount => 1;
        public bool isDataSRGB => true;
        public Vector2 texelSize => new Vector2(1f / width, 1f / height);
        public TextureDimension dimension { get; set; } = TextureDimension.Tex2D;
        public uint updateCount => 0;
        public IntPtr GetNativeTexturePtr() => IntPtr.Zero;
        public virtual bool isReadable => true;
    }

    public sealed class Texture2D : Texture
    {
        Color32[] px; byte[] raw;
        public Texture2D(int w, int h) : this(w, h, TextureFormat.RGBA32, true) { }
        public Texture2D(int w, int h, TextureFormat f, bool mip) { simW = w; simH = h; format = f; }
        public Texture2D(int w, int h, TextureFormat f, bool mip, bool linear) : this(w, h, f, mip) { }
        public Texture2D(int w, int h, TextureFormat f, bool mip, bool linear, bool createUninitialized) : this(w, h, f, mip) { }
        public Texture2D(int w, int h, TextureFormat f, int mips, bool linear) : this(w, h, f, mips > 1) { }
        internal static Texture2D SimFile(string file, string name) => new Texture2D(1, 1) { simFile = file, simName = name, simPersistent = true };
        public TextureFormat format { get; private set; } = TextureFormat.RGBA32;
        static Texture2D One(Color32 c) { var t = new Texture2D(1, 1); t.SetPixels32(new[] { c }); return t; }
        static Texture2D wt, bt;
        public static Texture2D whiteTexture => wt ?? (wt = One(new Color32(255, 255, 255, 255)));
        public static Texture2D blackTexture => bt ?? (bt = One(new Color32(0, 0, 0, 0)));
        internal Color32[] Px() { if (px == null) px = simFile != null ? CitySim.Assets.Pixels(simFile, out simW, out simH) : new Color32[simW * simH]; return px; }
        public Color32[] GetPixels32() => (Color32[])Px().Clone();
        public Color32[] GetPixels32(int m) => GetPixels32();
        public Color[] GetPixels() { var q = Px(); var r = new Color[q.Length]; for (int i = 0; i < r.Length; i++) r[i] = q[i]; return r; }
        public Color[] GetPixels(int m) => GetPixels();
        public Color[] GetPixels(int x, int y, int w, int h) { var q = Px(); var r = new Color[w * h]; for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) r[j * w + i] = q[(y + j) * simW + x + i]; return r; }
        public Color GetPixel(int x, int y) { var q = Px(); x = ((x % simW) + simW) % simW; y = ((y % simH) + simH) % simH; return q[y * simW + x]; }
        public Color GetPixelBilinear(float u, float v)
        {
            Px(); float x = u * simW - 0.5f, y = v * simH - 0.5f; int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            return Color.Lerp(Color.Lerp(GetPixel(x0, y0), GetPixel(x0 + 1, y0), x - x0), Color.Lerp(GetPixel(x0, y0 + 1), GetPixel(x0 + 1, y0 + 1), x - x0), y - y0);
        }
        public void SetPixel(int x, int y, Color c) { var q = Px(); if (x >= 0 && y >= 0 && x < simW && y < simH) q[y * simW + x] = c; }
        public void SetPixels32(Color32[] c) { px = (Color32[])c.Clone(); simFile = null; }
        public void SetPixels32(Color32[] c, int m) { if (m == 0) SetPixels32(c); }
        public void SetPixels32(int x, int y, int w, int h, Color32[] c) { var q = Px(); for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) q[(y + j) * simW + x + i] = c[j * w + i]; }
        public void SetPixels(Color[] c) { px = new Color32[c.Length]; for (int i = 0; i < c.Length; i++) px[i] = c[i]; simFile = null; }
        public void SetPixels(Color[] c, int m) { if (m == 0) SetPixels(c); }
        public void SetPixelData<T>(T[] d, int mip, int start) { }
        public void SetPixelData<T>(Unity.Collections.NativeArray<T> d, int mip, int start) where T : struct { }
        public void LoadRawTextureData(byte[] d) { raw = d; }
        public byte[] GetRawTextureData() => raw ?? new byte[0];
        public void Apply() { }
        public void Apply(bool m) { }
        public void Apply(bool m, bool n) { }
        public void ReadPixels(Rect r, int dx, int dy) => ReadPixels(r, dx, dy, false);
        public void ReadPixels(Rect r, int dx, int dy, bool mips)
        {
            var rt = RenderTexture.active; var q = Px(); if (rt?.simPx == null) return;
            for (int j = 0; j < (int)r.height; j++) for (int i = 0; i < (int)r.width; i++) q[(dy + j) * simW + dx + i] = rt.simPx[((int)r.y + j) * rt.simW + (int)r.x + i];
        }
        public bool Reinitialize(int w, int h) { simW = w; simH = h; px = null; simFile = null; return true; }
        public bool Resize(int w, int h) => Reinitialize(w, h);
        public void Compress(bool hq) { }
        public Rect[] PackTextures(Texture2D[] t, int pad, int max) => throw new NotSupportedException("citysim: PackTextures");
    }
    public sealed class Texture2DArray : Texture
    {
        public Texture2DArray(int w, int h, int d, TextureFormat f, bool mip) { simW = w; simH = h; depth = d; }
        public Texture2DArray(int w, int h, int d, TextureFormat f, bool mip, bool linear) : this(w, h, d, f, mip) { }
        public int depth { get; }
        public void Apply(bool a, bool b) { }
        public void SetPixels32(Color32[] c, int e) { }
        public void SetPixels32(Color32[] c, int e, int m) { }
    }
    public sealed class Texture3D : Texture
    {
        public Texture3D(int w, int h, int d, TextureFormat f, bool mip) { simW = w; simH = h; }
        public void Apply(bool a, bool b) { }
        public void SetPixelData<T>(Unity.Collections.NativeArray<T> d, int mip, int start) where T : struct { }
    }
    public sealed class Cubemap : Texture { public Cubemap(int w, TextureFormat f, bool mip) { simW = simH = w; } }
    public struct RenderTextureDescriptor
    {
        public int width { get; set; }
        public int height { get; set; }
        public bool useMipMap { get; set; }
        public bool autoGenerateMips { get; set; }
        public bool sRGB { get; set; }
        public int msaaSamples { get; set; }
        public int volumeDepth { get; set; }
        public int depthBufferBits { get; set; }
        public bool enableRandomWrite { get; set; }
        public RenderTextureFormat colorFormat { get; set; }
        public TextureDimension dimension { get; set; }
        public RenderTextureDescriptor(int w, int h, RenderTextureFormat f, int depth) { this = default; width = w; height = h; colorFormat = f; }
        public RenderTextureDescriptor(int w, int h) : this(w, h, RenderTextureFormat.Default, 0) { }
    }
    public class RenderTexture : Texture
    {
        internal Color32[] simPx;
        public static RenderTexture active { get; set; }
        public RenderTexture(int w, int h, int d) { simW = w; simH = h; }
        public RenderTexture(int w, int h, int d, RenderTextureFormat f) : this(w, h, d) { }
        public RenderTexture(int w, int h, int d, RenderTextureFormat f, RenderTextureReadWrite rw) : this(w, h, d) { }
        public RenderTexture(RenderTextureDescriptor d) : this(d.width, d.height, 0) { }
        public static RenderTexture GetTemporary(int w, int h) => new RenderTexture(w, h, 0);
        public static RenderTexture GetTemporary(int w, int h, int d) => new RenderTexture(w, h, d);
        public static RenderTexture GetTemporary(int w, int h, int d, RenderTextureFormat f) => new RenderTexture(w, h, d);
        public static RenderTexture GetTemporary(int w, int h, int d, RenderTextureFormat f, RenderTextureReadWrite rw) => new RenderTexture(w, h, d);
        public static RenderTexture GetTemporary(int w, int h, int d, RenderTextureFormat f, RenderTextureReadWrite rw, int aa) => new RenderTexture(w, h, d);
        public static RenderTexture GetTemporary(RenderTextureDescriptor d) => new RenderTexture(d);
        public static void ReleaseTemporary(RenderTexture t) { }
        public bool Create() => true;
        public bool IsCreated() => true;
        public void Release() { }
        public void GenerateMips() { }
        public void DiscardContents() { }
        public bool useMipMap { get; set; }
        public bool autoGenerateMips { get; set; }
        public int antiAliasing { get; set; } = 1;
        public bool enableRandomWrite { get; set; }
        public int volumeDepth { get; set; }
        public int depth { get; set; }
    }
    public static class Graphics
    {
        public static void Blit(Texture s, RenderTexture d)
        {
            if (d is null) return;
            if (s is Texture2D t)
            {
                var q = t.Px(); if (t.simW == d.simW && t.simH == d.simH) { d.simPx = (Color32[])q.Clone(); return; }
                d.simPx = new Color32[d.simW * d.simH];
                for (int y = 0; y < d.simH; y++) for (int x = 0; x < d.simW; x++) d.simPx[y * d.simW + x] = q[y * t.simH / d.simH * t.simW + x * t.simW / d.simW];
            }
            else if (s is RenderTexture r) d.simPx = (Color32[])r.simPx?.Clone();
        }
        public static void Blit(Texture s, RenderTexture d, Material m) => Blit(s, d);
        public static void Blit(Texture s, RenderTexture d, Material m, int p) => Blit(s, d);
        public static void CopyTexture(Texture a, Texture b) { }
        public static void CopyTexture(Texture a, int ae, int am, int ax, int ay, int w, int h, Texture b, int be, int bm, int bx, int by) { }
        public static void ExecuteCommandBuffer(CommandBuffer b) { }
        public static void DrawMesh(Mesh m, Matrix4x4 x, Material t, int l) { }
        public static void SetRenderTarget(RenderTexture t) { }
    }
    public sealed class ShaderVariantCollection : Object { public struct ShaderVariant { public ShaderVariant(Shader s, PassType p, params string[] k) { } } public bool Add(ShaderVariant v) => true; public void WarmUp() { } }
    public sealed class ComputeShader : Object { public int FindKernel(string n) => 0; public void Dispatch(int k, int x, int y, int z) { } public void SetBuffer(int k, int n, GraphicsBuffer b) { } public void SetBuffer(int k, string n, GraphicsBuffer b) { } }
    public sealed class GraphicsBuffer : IDisposable
    {
        [Flags] public enum Target { Vertex = 1, Index = 2, CopySource = 4, CopyDestination = 8, Structured = 16, Raw = 32, Append = 64, Counter = 128, IndirectArguments = 256, Constant = 512 }
        public GraphicsBuffer(Target t, int c, int s) { count = c; stride = s; }
        public int count { get; }
        public int stride { get; }
        public void Dispose() { }
        public void Release() { }
        public void SetData(Array a) { }
        public void SetData<T>(List<T> a) where T : struct { }
        public bool IsValid() => true;
    }
    public class Camera : Behaviour
    {
        public static Camera main => null;
        public static Camera current => null;
        public static int allCamerasCount => 0;
        public static Camera[] allCameras => new Camera[0];
        public static int GetAllCameras(Camera[] c) => 0;
        public CameraType cameraType { get; set; } = CameraType.Game;
        public int cullingMask { get; set; } = -1;
        public float depth { get; set; }
        public float farClipPlane { get; set; } = 1000f;
        public float nearClipPlane { get; set; } = 0.3f;
        public float fieldOfView { get; set; } = 60f;
        public float aspect { get; set; } = 16f / 9f;
        public RenderTexture targetTexture { get; set; }
        public Color backgroundColor { get; set; }
        public CameraClearFlags clearFlags { get; set; }
        public bool orthographic { get; set; }
        public float orthographicSize { get; set; }
        public bool allowHDR { get; set; }
        public bool allowMSAA { get; set; }
        public bool useOcclusionCulling { get; set; }
        public float[] layerCullDistances { get; set; } = new float[32];
        public bool layerCullSpherical { get; set; }
        public void Render() { }
        public int pixelWidth => 1920;
        public int pixelHeight => 1080;
    }
    public sealed class Light : Behaviour
    {
        public LightType type { get; set; }
        public Color color { get; set; } = Color.white;
        public float intensity { get; set; } = 1f;
        public float range { get; set; } = 10f;
        public float spotAngle { get; set; } = 30f;
        public LightShadows shadows { get; set; }
        public LightRenderMode renderMode { get; set; }
        public int cullingMask { get; set; } = -1;
        public float shadowStrength { get; set; } = 1f;
        public float shadowBias { get; set; }
        public float shadowNormalBias { get; set; }
        public float bounceIntensity { get; set; }
        public int renderingLayerMask { get; set; }
    }
    public static class GeometryUtility { public static void CalculateFrustumPlanes(Camera c, Plane[] p) { } public static Plane[] CalculateFrustumPlanes(Camera c) => new Plane[6]; public static bool TestPlanesAABB(Plane[] p, Bounds b) => true; }
}
namespace UnityEngine.Rendering
{
    public struct RenderTargetIdentifier { public static implicit operator RenderTargetIdentifier(Texture t) => default; public static implicit operator RenderTargetIdentifier(RenderTexture t) => default; public RenderTargetIdentifier(Texture t) { } }
    public class CommandBuffer : IDisposable
    {
        public string name { get; set; }
        public void Clear() { }
        public void Dispose() { }
        public void Release() { }
        public void ClearRenderTarget(bool d, bool c, Color b) { }
        public void DrawMesh(Mesh m, Matrix4x4 x, Material t, int s, int p) { }
        public void DrawMesh(Mesh m, Matrix4x4 x, Material t) { }
        public void SetRenderTarget(RenderTargetIdentifier t) { }
        public void SetViewProjectionMatrices(Matrix4x4 v, Matrix4x4 p) { }
        public void Blit(Texture a, RenderTargetIdentifier b) { }
        public void Blit(Texture a, RenderTargetIdentifier b, Material m) { }
    }
    public struct AsyncGPUReadbackRequest { public bool done => true; public bool hasError => true; public void WaitForCompletion() { } public Unity.Collections.NativeArray<T> GetData<T>(int layer) where T : struct => default; }
    public static class AsyncGPUReadback
    {
        public static AsyncGPUReadbackRequest Request(Texture t, int mip, int x, int w, int y, int h, int z, int d, TextureFormat f, Action<AsyncGPUReadbackRequest> cb) { cb?.Invoke(default); return default; }
        public static AsyncGPUReadbackRequest Request(Texture t, int mip, TextureFormat f, Action<AsyncGPUReadbackRequest> cb) { cb?.Invoke(default); return default; }
    }
    public static class RenderPipelineManager { public static event Action<ScriptableRenderContext, Camera> beginCameraRendering { add { } remove { } } public static event Action<ScriptableRenderContext, Camera> endCameraRendering { add { } remove { } } }
}
