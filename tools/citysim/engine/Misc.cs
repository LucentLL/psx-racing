// CITYSIM: logging, time, settings, physics (none), jobs (run at once), and the native maths a few props use.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.Collections;
using Unity.Jobs;

namespace CitySim
{
    /// <summary>What Unity does in native code, for the handful of calls that reach it. The relinker sends calls of
    /// UnityEngine.X.Y to the method marked [Native("UnityEngine.X", "Y")] with the same arguments (an instance method: ref this first).</summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public sealed class NativeAttribute : Attribute { public readonly string Type, Member; public NativeAttribute(string type, string member) { Type = type; Member = member; } }

    public static class Native
    {
        [Native("UnityEngine.Quaternion", "Euler")]
        public static UnityEngine.Quaternion Euler(float x, float y, float z)
        {
            const float D = 0.0174532924f; float hx = x * D * 0.5f, hy = y * D * 0.5f, hz = z * D * 0.5f;
            float sx = (float)Math.Sin(hx), cx = (float)Math.Cos(hx), sy = (float)Math.Sin(hy), cy = (float)Math.Cos(hy), sz = (float)Math.Sin(hz), cz = (float)Math.Cos(hz);
            return new UnityEngine.Quaternion(cy * sx * cz + sy * cx * sz, sy * cx * cz - cy * sx * sz, cy * cx * sz - sy * sx * cz, cy * cx * cz + sy * sx * sz);
        }
        [Native("UnityEngine.Quaternion", "Euler")] public static UnityEngine.Quaternion Euler(UnityEngine.Vector3 e) => Euler(e.x, e.y, e.z);
        [Native("UnityEngine.Quaternion", "get_eulerAngles")] public static UnityEngine.Vector3 EulerOf(ref UnityEngine.Quaternion q) => ToEuler(q);
        public static UnityEngine.Vector3 ToEuler(UnityEngine.Quaternion q)
        {
            double sinp = 2.0 * (q.w * q.x - q.y * q.z), x, y, z; const double R = 57.295779513082320876;
            if (Math.Abs(sinp) > 0.999999) { x = Math.Sign(sinp) * Math.PI / 2; y = 2.0 * Math.Atan2(q.y, q.w); z = 0; }
            else { x = Math.Asin(sinp); y = Math.Atan2(2.0 * (q.w * q.y + q.x * q.z), 1.0 - 2.0 * (q.x * q.x + q.y * q.y)); z = Math.Atan2(2.0 * (q.w * q.z + q.x * q.y), 1.0 - 2.0 * (q.x * q.x + q.z * q.z)); }
            float P(double a) { a *= R; a %= 360.0; return (float)(a < 0 ? a + 360.0 : a); }
            return new UnityEngine.Vector3(P(x), P(y), P(z));
        }
        [Native("UnityEngine.Quaternion", "AngleAxis")]
        public static UnityEngine.Quaternion AngleAxis(float deg, UnityEngine.Vector3 axis) { var a = axis.normalized; double h = deg * Math.PI / 360.0; float s = (float)Math.Sin(h); return new UnityEngine.Quaternion(a.x * s, a.y * s, a.z * s, (float)Math.Cos(h)); }
        [Native("UnityEngine.Quaternion", "Inverse")] public static UnityEngine.Quaternion Inverse(UnityEngine.Quaternion q) => new UnityEngine.Quaternion(-q.x, -q.y, -q.z, q.w);
        [Native("UnityEngine.Quaternion", "LookRotation")] public static UnityEngine.Quaternion LookRotation(UnityEngine.Vector3 f) => LookRotation(f, UnityEngine.Vector3.up);
        [Native("UnityEngine.Quaternion", "LookRotation")]
        public static UnityEngine.Quaternion LookRotation(UnityEngine.Vector3 fwd, UnityEngine.Vector3 up)
        {
            var z = fwd.normalized; if (z.sqrMagnitude < 0.5f) return UnityEngine.Quaternion.identity;
            var x = UnityEngine.Vector3.Cross(up, z); if (x.sqrMagnitude < 1e-12f) x = UnityEngine.Vector3.Cross(Math.Abs(z.y) > 0.9f ? UnityEngine.Vector3.forward : UnityEngine.Vector3.up, z); x = x.normalized; var y = UnityEngine.Vector3.Cross(z, x);
            double t = x.x + y.y + z.z, s;
            if (t > 0) { s = 0.5 / Math.Sqrt(t + 1.0); return new UnityEngine.Quaternion((float)((y.z - z.y) * s), (float)((z.x - x.z) * s), (float)((x.y - y.x) * s), (float)(0.25 / s)); }
            if (x.x > y.y && x.x > z.z) { s = 2.0 * Math.Sqrt(1.0 + x.x - y.y - z.z); return new UnityEngine.Quaternion((float)(0.25 * s), (float)((y.x + x.y) / s), (float)((z.x + x.z) / s), (float)((y.z - z.y) / s)); }
            if (y.y > z.z) { s = 2.0 * Math.Sqrt(1.0 + y.y - x.x - z.z); return new UnityEngine.Quaternion((float)((y.x + x.y) / s), (float)(0.25 * s), (float)((z.y + y.z) / s), (float)((z.x - x.z) / s)); }
            s = 2.0 * Math.Sqrt(1.0 + z.z - x.x - y.y); return new UnityEngine.Quaternion((float)((z.x + x.z) / s), (float)((z.y + y.z) / s), (float)(0.25 * s), (float)((x.y - y.x) / s));
        }
        [Native("UnityEngine.Quaternion", "Slerp")]
        public static UnityEngine.Quaternion Slerp(UnityEngine.Quaternion a, UnityEngine.Quaternion b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t)); double d = a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w, sg = 1; if (d < 0) { d = -d; sg = -1; }
            double wa, wb; if (d > 0.9995) { wa = 1 - t; wb = t; } else { double th = Math.Acos(d), s = Math.Sin(th); wa = Math.Sin((1 - t) * th) / s; wb = Math.Sin(t * th) / s; }
            wb *= sg; double x = wa * a.x + wb * b.x, y = wa * a.y + wb * b.y, z = wa * a.z + wb * b.z, w = wa * a.w + wb * b.w, n = 1.0 / Math.Sqrt(x * x + y * y + z * z + w * w);
            return new UnityEngine.Quaternion((float)(x * n), (float)(y * n), (float)(z * n), (float)(w * n));
        }
        [Native("UnityEngine.Quaternion", "Lerp")] public static UnityEngine.Quaternion Lerp(UnityEngine.Quaternion a, UnityEngine.Quaternion b, float t) => Slerp(a, b, t);
        [Native("UnityEngine.Quaternion", "FromToRotation")]
        public static UnityEngine.Quaternion FromToRotation(UnityEngine.Vector3 a, UnityEngine.Vector3 b) { var u = a.normalized; var v = b.normalized; var c = UnityEngine.Vector3.Cross(u, v); float w = 1f + UnityEngine.Vector3.Dot(u, v); if (w < 1e-6f) return AngleAxis(180f, Math.Abs(u.x) > 0.9f ? UnityEngine.Vector3.up : UnityEngine.Vector3.right); double n = 1.0 / Math.Sqrt(c.x * c.x + c.y * c.y + c.z * c.z + w * w); return new UnityEngine.Quaternion((float)(c.x * n), (float)(c.y * n), (float)(c.z * n), (float)(w * n)); }
        [Native("UnityEngine.Vector3", "Slerp")]
        public static UnityEngine.Vector3 Slerp(UnityEngine.Vector3 a, UnityEngine.Vector3 b, float t) { float la = a.magnitude, lb = b.magnitude; if (la < 1e-6f || lb < 1e-6f) return UnityEngine.Vector3.Lerp(a, b, t); t = Math.Max(0f, Math.Min(1f, t)); double d = Math.Max(-1.0, Math.Min(1.0, UnityEngine.Vector3.Dot(a, b) / (la * lb))), th = Math.Acos(d), s = Math.Sin(th); float l = la + (lb - la) * t; if (s < 1e-6) return UnityEngine.Vector3.Lerp(a, b, t); return (a / la) * (float)(Math.Sin((1 - t) * th) / s * l) + (b / lb) * (float)(Math.Sin(t * th) / s * l); }

        [Native("UnityEngine.Matrix4x4", "TRS")]
        public static UnityEngine.Matrix4x4 TRS(UnityEngine.Vector3 p, UnityEngine.Quaternion q, UnityEngine.Vector3 s)
        {
            float x = q.x * 2f, y = q.y * 2f, z = q.z * 2f, xx = q.x * x, yy = q.y * y, zz = q.z * z, xy = q.x * y, xz = q.x * z, yz = q.y * z, wx = q.w * x, wy = q.w * y, wz = q.w * z;
            var m = default(UnityEngine.Matrix4x4);
            m.m00 = (1f - (yy + zz)) * s.x; m.m10 = (xy + wz) * s.x; m.m20 = (xz - wy) * s.x; m.m01 = (xy - wz) * s.y; m.m11 = (1f - (xx + zz)) * s.y; m.m21 = (yz + wx) * s.y; m.m02 = (xz + wy) * s.z; m.m12 = (yz - wx) * s.z; m.m22 = (1f - (xx + yy)) * s.z; m.m03 = p.x; m.m13 = p.y; m.m23 = p.z; m.m33 = 1f; return m;
        }
        [Native("UnityEngine.Matrix4x4", "get_inverse")] public static UnityEngine.Matrix4x4 Inv(ref UnityEngine.Matrix4x4 m) => InverseMatrix(m);
        [Native("UnityEngine.Matrix4x4", "GetRotation")] public static UnityEngine.Quaternion GetRotation(ref UnityEngine.Matrix4x4 m) => LookRotation(new UnityEngine.Vector3(m.m02, m.m12, m.m22), new UnityEngine.Vector3(m.m01, m.m11, m.m21));
        [Native("UnityEngine.Matrix4x4", "get_rotation")] public static UnityEngine.Quaternion Rotation(ref UnityEngine.Matrix4x4 m) => GetRotation(ref m);
        [Native("UnityEngine.Matrix4x4", "get_lossyScale")] public static UnityEngine.Vector3 LossyScale(ref UnityEngine.Matrix4x4 m) => GetLossyScale(ref m);
        [Native("UnityEngine.Matrix4x4", "GetLossyScale")] public static UnityEngine.Vector3 GetLossyScale(ref UnityEngine.Matrix4x4 m) => new UnityEngine.Vector3(new UnityEngine.Vector3(m.m00, m.m10, m.m20).magnitude, new UnityEngine.Vector3(m.m01, m.m11, m.m21).magnitude, new UnityEngine.Vector3(m.m02, m.m12, m.m22).magnitude);
        [Native("UnityEngine.Matrix4x4", "Inverse")]
        public static UnityEngine.Matrix4x4 InverseMatrix(UnityEngine.Matrix4x4 m)
        {
            var a = new double[4, 8]; for (int r = 0; r < 4; r++) { for (int c = 0; c < 4; c++) a[r, c] = m[r, c]; a[r, 4 + r] = 1; }
            for (int c = 0; c < 4; c++) { int p = c; for (int r = c + 1; r < 4; r++) if (Math.Abs(a[r, c]) > Math.Abs(a[p, c])) p = r; if (Math.Abs(a[p, c]) < 1e-20) return default; for (int k = 0; k < 8; k++) { var t = a[p, k]; a[p, k] = a[c, k]; a[c, k] = t; } double d = a[c, c]; for (int k = 0; k < 8; k++) a[c, k] /= d; for (int r = 0; r < 4; r++) if (r != c) { double f = a[r, c]; for (int k = 0; k < 8; k++) a[r, k] -= f * a[c, k]; } }
            var o = default(UnityEngine.Matrix4x4); for (int r = 0; r < 4; r++) for (int c = 0; c < 4; c++) o[r, c] = (float)a[r, 4 + c]; return o;
        }
        [Native("UnityEngine.Matrix4x4", "Ortho")]
        public static UnityEngine.Matrix4x4 Ortho(float l, float r, float b, float t, float n, float f) { var m = UnityEngine.Matrix4x4.identity; m.m00 = 2f / (r - l); m.m11 = 2f / (t - b); m.m22 = -2f / (f - n); m.m03 = -(r + l) / (r - l); m.m13 = -(t + b) / (t - b); m.m23 = -(f + n) / (f - n); return m; }

        [Native("UnityEngine.Mathf", "NextPowerOfTwo")] public static int NextPowerOfTwo(int v) { v--; v |= v >> 16; v |= v >> 8; v |= v >> 4; v |= v >> 2; v |= v >> 1; return v + 1; }
        [Native("UnityEngine.Mathf", "ClosestPowerOfTwo")] public static int ClosestPowerOfTwo(int v) { int n = NextPowerOfTwo(v), p = n >> 1; return v - p < n - v ? p : n; }
        [Native("UnityEngine.Mathf", "IsPowerOfTwo")] public static bool IsPowerOfTwo(int v) => (v & (v - 1)) == 0;
        [Native("UnityEngine.Mathf", "GammaToLinearSpace")] public static float GammaToLinearSpace(float v) => v <= 0f ? 0f : v <= 0.04045f ? v / 12.92f : v < 1f ? (float)Math.Pow((v + 0.055f) / 1.055f, 2.4f) : (float)Math.Pow(v, 2.2f);
        [Native("UnityEngine.Mathf", "LinearToGammaSpace")] public static float LinearToGammaSpace(float v) => v <= 0f ? 0f : v <= 0.0031308f ? 12.92f * v : v < 1f ? 1.055f * (float)Math.Pow(v, 0.4166667f) - 0.055f : (float)Math.Pow(v, 0.45454545f);
        [Native("UnityEngine.Color", "get_linear")] public static UnityEngine.Color Linear(ref UnityEngine.Color c) => new UnityEngine.Color(GammaToLinearSpace(c.r), GammaToLinearSpace(c.g), GammaToLinearSpace(c.b), c.a);
        [Native("UnityEngine.Color", "get_gamma")] public static UnityEngine.Color Gamma(ref UnityEngine.Color c) => new UnityEngine.Color(LinearToGammaSpace(c.r), LinearToGammaSpace(c.g), LinearToGammaSpace(c.b), c.a);
        [Native("UnityEngine.Mathf", "FloatToHalf")]
        public static ushort FloatToHalf(float f)
        {
            uint x = BitConverter.ToUInt32(BitConverter.GetBytes(f), 0), s = (x >> 16) & 0x8000; int e = (int)((x >> 23) & 0xFF) - 112; uint m = x & 0x7FFFFF;
            if (((x >> 23) & 0xFF) == 255) return (ushort)(s | 0x7C00 | (m != 0 ? 0x200u : 0u)); if (e >= 31) return (ushort)(s | 0x7C00); if (e <= 0) { if (e < -10) return (ushort)s; m |= 0x800000; int sh = 14 - e; uint h = m >> sh; if (((m >> (sh - 1)) & 1) != 0 && ((m & ((1u << (sh - 1)) - 1)) != 0 || (h & 1) != 0)) h++; return (ushort)(s | h); }
            uint r = s | (uint)e << 10 | m >> 13; if ((m & 0x1000) != 0 && ((m & 0xFFF) != 0 || (r & 1) != 0)) r++; return (ushort)r;
        }
        [Native("UnityEngine.Mathf", "HalfToFloat")]
        public static float HalfToFloat(ushort h) { int s = h >> 15, e = (h >> 10) & 31, m = h & 1023; double v = e == 0 ? m * Math.Pow(2, -24) : e == 31 ? (m == 0 ? double.PositiveInfinity : double.NaN) : (1 + m / 1024.0) * Math.Pow(2, e - 15); return (float)(s == 1 ? -v : v); }

        static readonly int[] perm = { 151, 160, 137, 91, 90, 15, 131, 13, 201, 95, 96, 53, 194, 233, 7, 225, 140, 36, 103, 30, 69, 142, 8, 99, 37, 240, 21, 10, 23, 190, 6, 148, 247, 120, 234, 75, 0, 26, 197, 62, 94, 252, 219, 203, 117, 35, 11, 32, 57, 177, 33, 88, 237, 149, 56, 87, 174, 20, 125, 136, 171, 168, 68, 175, 74, 165, 71, 134, 139, 48, 27, 166, 77, 146, 158, 231, 83, 111, 229, 122, 60, 211, 133, 230, 220, 105, 92, 41, 55, 46, 245, 40, 244, 102, 143, 54, 65, 25, 63, 161, 1, 216, 80, 73, 209, 76, 132, 187, 208, 89, 18, 169, 200, 196, 135, 130, 116, 188, 159, 86, 164, 100, 109, 198, 173, 186, 3, 64, 52, 217, 226, 250, 124, 123, 5, 202, 38, 147, 118, 126, 255, 82, 85, 212, 207, 206, 59, 227, 47, 16, 58, 17, 182, 189, 28, 42, 223, 183, 170, 213, 119, 248, 152, 2, 44, 154, 163, 70, 221, 153, 101, 155, 167, 43, 172, 9, 129, 22, 39, 253, 19, 98, 108, 110, 79, 113, 224, 232, 178, 185, 112, 104, 218, 246, 97, 228, 251, 34, 242, 193, 238, 210, 144, 12, 191, 179, 162, 241, 81, 51, 145, 235, 249, 14, 239, 107, 49, 192, 214, 31, 181, 199, 106, 157, 184, 84, 204, 176, 115, 121, 50, 45, 127, 4, 150, 254, 138, 236, 205, 93, 222, 114, 67, 29, 24, 72, 243, 141, 128, 195, 78, 66, 215, 61, 156, 180 };
        static float Grad(int h, float x, float y) { h &= 15; float u = h < 8 ? x : y, v = h < 4 ? y : h == 12 || h == 14 ? x : 0f; return ((h & 1) == 0 ? u : -u) + ((h & 2) == 0 ? v : -v); }
        static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);
        /// <summary>Ken Perlin's improved noise as Unity folds it (|x|, |y|, z = 0, (n + 0.69) / 1.483). Not checked against the
        /// editor: nothing the tile builder runs calls it.</summary>
        [Native("UnityEngine.Mathf", "PerlinNoise")]
        public static float PerlinNoise(float x, float y)
        {
            x = Math.Abs(x); y = Math.Abs(y); int X = (int)x & 255, Y = (int)y & 255; x -= (int)x; y -= (int)y; float u = Fade(Math.Min(x, 1f)), v = Fade(Math.Min(y, 1f));
            int A = perm[X] + Y, AA = perm[perm[A & 255]], AB = perm[perm[(A + 1) & 255]], B = perm[(X + 1) & 255] + Y, BA = perm[perm[B & 255]], BB = perm[perm[(B + 1) & 255]];
            float L(float t, float a, float b) => a + t * (b - a);
            return (L(v, L(u, Grad(AA, x, y), Grad(BA, x - 1, y)), L(u, Grad(AB, x, y - 1), Grad(BB, x - 1, y - 1))) + 0.69f) / 1.483f;
        }
        [Native("UnityEngine.Bounds", "Contains")] public static bool Contains(ref UnityEngine.Bounds b, UnityEngine.Vector3 p) { var a = b.min; var c = b.max; return p.x >= a.x && p.y >= a.y && p.z >= a.z && p.x <= c.x && p.y <= c.y && p.z <= c.z; }
        [Native("UnityEngine.Bounds", "ClosestPoint")] public static UnityEngine.Vector3 ClosestPoint(ref UnityEngine.Bounds b, UnityEngine.Vector3 p) => UnityEngine.Vector3.Max(b.min, UnityEngine.Vector3.Min(b.max, p));
        [Native("UnityEngine.Bounds", "SqrDistance")] public static float SqrDistance(ref UnityEngine.Bounds b, UnityEngine.Vector3 p) => (ClosestPoint(ref b, p) - p).sqrMagnitude;
        internal static UnityEngine.Bounds Move(UnityEngine.Bounds b, UnityEngine.Transform t)
        {
            var c = b.center; var e = b.extents; var o = new UnityEngine.Bounds(t.TransformPoint(c), UnityEngine.Vector3.zero);
            for (int i = 0; i < 8; i++) o.Encapsulate(t.TransformPoint(c + new UnityEngine.Vector3((i & 1) == 0 ? e.x : -e.x, (i & 2) == 0 ? e.y : -e.y, (i & 4) == 0 ? e.z : -e.z)));
            return o;
        }
    }

    /// <summary>The run's log: errors and warnings are counted; CITYSIM_LOG names a file for all of it.</summary>
    public static class Log
    {
        static readonly object gate = new object(); static StreamWriter w; public static int Errors, Warnings; public static Action<string, string> Tap;
        public static void Open(string f) { lock (gate) { w?.Dispose(); w = f == null ? null : new StreamWriter(f, false) { AutoFlush = true }; } }
        public static void Put(string kind, object o)
        {
            lock (gate)
            {
                if (kind == "E") Errors++; else if (kind == "W") Warnings++; var s = o?.ToString() ?? "Null"; Tap?.Invoke(kind, s);
                if (w != null) w.WriteLine(kind + " " + s); else if (kind == "E") Console.Error.WriteLine("[error] " + (s.Length > 1500 ? s.Substring(0, 1500) : s));
            }
        }
    }
}

namespace UnityEngine
{
    public static class Debug
    {
        public static void Log(object m) => CitySim.Log.Put("I", m);
        public static void Log(object m, Object c) => CitySim.Log.Put("I", m);
        public static void LogWarning(object m) { CitySim.Log.Put("W", m); Application.Heard(m, LogType.Warning); }
        public static void LogWarning(object m, Object c) { CitySim.Log.Put("W", m); Application.Heard(m, LogType.Warning); }
        public static void LogError(object m) { CitySim.Log.Put("E", m); Application.Heard(m, LogType.Error); }
        public static void LogError(object m, Object c) { CitySim.Log.Put("E", m); Application.Heard(m, LogType.Error); }
        public static void LogException(Exception e) => CitySim.Log.Put("E", e);
        public static void LogException(Exception e, Object c) => CitySim.Log.Put("E", e);
        public static void LogFormat(string f, params object[] a) => CitySim.Log.Put("I", string.Format(f, a));
        public static void Assert(bool c) { if (!c) CitySim.Log.Put("E", "Assertion failed"); }
        public static void Assert(bool c, string m) { if (!c) CitySim.Log.Put("E", m); }
        public static void DrawLine(Vector3 a, Vector3 b, Color c, float d) { }
        public static bool isDebugBuild => true;
    }
    public enum LogType { Error, Assert, Warning, Log, Exception }
    public static class Application
    {
        /// <summary>Warnings and errors only (12-30: the bake listens for plans made for another street file).</summary>
        public delegate void LogCallback(string condition, string stackTrace, LogType type);
        public static event LogCallback logMessageReceived;
        internal static void Heard(object m, LogType t) => logMessageReceived?.Invoke(m == null ? "" : m.ToString(), "", t);
        public static string dataPath => CitySim.Assets.DataPath;
        public static string persistentDataPath => CitySim.Assets.CacheDir.Replace('\\', '/');
        public static string temporaryCachePath => CitySim.Assets.CacheDir.Replace('\\', '/');
        public static string streamingAssetsPath => dataPath + "/StreamingAssets";
        public static bool isPlaying { get; set; }
        /// <summary>CITYSIM_PLAYER=1: the game code's "not the editor" branches (loadheights 12-24: the player's own load, proven without an exe).</summary>
        public static bool isEditor => !player;
        static readonly bool player = Environment.GetEnvironmentVariable("CITYSIM_PLAYER") == "1";
        public static bool isBatchMode => true;
        public static bool isMobilePlatform => false;
        public static bool isFocused => true;
        public static RuntimePlatform platform => RuntimePlatform.WindowsEditor;
        public static string unityVersion => "6000.5.5f1";
        public static string version => "citysim";
        public static string productName => "PSX Racing";
        public static int targetFrameRate { get; set; } = -1;
        public static bool runInBackground { get; set; }
        public static string absoluteURL => "";
        public static event Action quitting { add { } remove { } }
        public static event Action<bool> focusChanged { add { } remove { } }
        public static event Action lowMemory { add { } remove { } }
        public static void Quit() { }
        public static void Quit(int c) { }
        public static void OpenURL(string u) { }
    }
    public static class Time
    {
        static readonly System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew();
        public static float time => 0f; public static double timeAsDouble => 0.0; public static float unscaledTime => 0f; public static float deltaTime => 0f; public static float unscaledDeltaTime => 0f; public static float fixedDeltaTime { get; set; } = 0.02f; public static float fixedTime => 0f; public static float timeSinceLevelLoad => 0f;
        public static float timeScale { get; set; } = 1f; public static int frameCount => 1; public static int renderedFrameCount => 1; public static float realtimeSinceStartup => (float)w.Elapsed.TotalSeconds; public static double realtimeSinceStartupAsDouble => w.Elapsed.TotalSeconds; public static float maximumDeltaTime { get; set; } = 0.33f; public static float smoothDeltaTime => 0f; public static bool inFixedTimeStep => false;
    }
    public static class SystemInfo
    {
        public static bool supports2DArrayTextures => false; public static int processorCount => Environment.ProcessorCount; public static bool SupportsRenderTextureFormat(RenderTextureFormat f) => false; public static bool SupportsBlendingOnRenderTextureFormat(RenderTextureFormat f) => false; public static bool SupportsTextureFormat(TextureFormat f) => true; public static Rendering.GraphicsDeviceType graphicsDeviceType => Rendering.GraphicsDeviceType.Null; public static bool supportsComputeShaders => false; public static bool supportsInstancing => false; public static int graphicsMemorySize => 8000; public static int systemMemorySize => 64000; public static string deviceModel => "citysim"; public static string graphicsDeviceName => "none"; public static int maxTextureSize => 16384; public static bool supportsAsyncGPUReadback => false; public static DeviceType deviceType => DeviceType.Desktop; public static string operatingSystem => "Windows";
    }
    public static class PlayerPrefs { static readonly Dictionary<string, object> d = new Dictionary<string, object>(); static T G<T>(string k, T v) => d.TryGetValue(k, out var o) && o is T t ? t : v; public static int GetInt(string k, int v) => G(k, v); public static int GetInt(string k) => G(k, 0); public static float GetFloat(string k, float v) => G(k, v); public static float GetFloat(string k) => G(k, 0f); public static string GetString(string k, string v) => G(k, v); public static string GetString(string k) => G(k, ""); public static void SetInt(string k, int v) => d[k] = v; public static void SetFloat(string k, float v) => d[k] = v; public static void SetString(string k, string v) => d[k] = v; public static bool HasKey(string k) => d.ContainsKey(k); public static void DeleteKey(string k) => d.Remove(k); public static void DeleteAll() => d.Clear(); public static void Save() { } }
    public static class JsonUtility
    {
        public static T FromJson<T>(string s) => (T)FromJson(s, typeof(T));
        public static object FromJson(string s, Type t) { if (string.IsNullOrEmpty(s)) return null; var o = Activator.CreateInstance(t, true); FromJsonOverwrite(s, o); return o; }
        public static void FromJsonOverwrite(string s, object o) { if (CitySim.Tree.Json(s) is Dictionary<string, object> d) CitySim.Tree.Fill(o, d); }
        public static string ToJson(object o) => ToJson(o, false);
        public static string ToJson(object o, bool pretty) => throw new NotSupportedException("citysim: JsonUtility.ToJson");
    }
    public static class Random
    {
        // Unity's generator: xorshift128, seeded by the Mersenne initialiser
        static uint a = 1, b = 1812433254, c = 3713160357, d = 3109174145;
        [System.Serializable] public struct State { internal uint a, b, c, d; }   // (PictureClock keeps the generator's place)
        public static State state { get => new State { a = a, b = b, c = c, d = d }; set { a = value.a; b = value.b; c = value.c; d = value.d; } }
        public static void InitState(int s) { a = (uint)s; b = a * 1812433253u + 1; c = b * 1812433253u + 1; d = c * 1812433253u + 1; }
        static uint Next() { uint t = a ^ (a << 11); a = b; b = c; c = d; return d = d ^ (d >> 19) ^ t ^ (t >> 8); }
        public static float value => (Next() & 0x7FFFFF) / 8388607f;
        public static float Range(float lo, float hi) { float t = (Next() & 0x7FFFFF) / 8388607f; return t * lo + (1f - t) * hi; }
        public static int Range(int lo, int hi) => lo == hi ? lo : lo < hi ? (int)(Next() % (uint)(hi - lo)) + lo : lo - (int)(Next() % (uint)(lo - hi));
        public static Vector3 onUnitSphere { get { float z = Range(-1f, 1f), t = Range(0f, 6.2831855f), r = (float)Math.Sqrt(1f - z * z); return new Vector3(r * (float)Math.Cos(t), r * (float)Math.Sin(t), z); } }
        public static Vector3 insideUnitSphere => onUnitSphere * (float)Math.Pow(value, 1.0 / 3.0);
        public static Vector2 insideUnitCircle { get { float t = Range(0f, 6.2831855f), r = (float)Math.Sqrt(value); return new Vector2((float)Math.Cos(t) * r, (float)Math.Sin(t) * r); } }
    }

    // ---- physics: shapes are kept, nothing is hit
    public struct RaycastHit { public Vector3 point { get; set; } public Vector3 normal { get; set; } public float distance { get; set; } public Collider collider => null; public EntityId colliderEntityId => default; public Transform transform => null; public Rigidbody rigidbody => null; public int triangleIndex => -1; public Vector2 textureCoord => default; }
    public struct QueryParameters { public QueryParameters(int m, bool a, QueryTriggerInteraction t, bool b) { layerMask = m; hitMultipleFaces = a; hitTriggers = t; hitBackfaces = b; } public int layerMask; public bool hitMultipleFaces; public QueryTriggerInteraction hitTriggers; public bool hitBackfaces; }
    public struct RaycastCommand { public Vector3 from { get; set; } public Vector3 direction { get; set; } public float distance { get; set; } public QueryParameters queryParameters; public RaycastCommand(Vector3 f, Vector3 d, QueryParameters q, float l) { this = default; from = f; direction = d; distance = l; queryParameters = q; } public static JobHandle ScheduleBatch(NativeArray<RaycastCommand> c, NativeArray<RaycastHit> r, int min, int max, JobHandle dep) => default; public static JobHandle ScheduleBatch(NativeArray<RaycastCommand> c, NativeArray<RaycastHit> r, int min, JobHandle dep) => default; }
    public static class Physics
    {
        public static bool Raycast(Vector3 o, Vector3 d, out RaycastHit h, float l, int m, QueryTriggerInteraction q) { h = default; return false; }
        public static bool Raycast(Vector3 o, Vector3 d, out RaycastHit h, float l, int m) { h = default; return false; }
        public static bool Raycast(Vector3 o, Vector3 d, out RaycastHit h, float l) { h = default; return false; }
        public static bool Raycast(Vector3 o, Vector3 d, float l, int m, QueryTriggerInteraction q) => false;
        public static bool Raycast(Vector3 o, Vector3 d, float l, int m) => false;
        public static bool Raycast(Ray r, out RaycastHit h, float l, int m) { h = default; return false; }
        public static bool SphereCast(Vector3 o, float r, Vector3 d, out RaycastHit h, float l, int m, QueryTriggerInteraction q) { h = default; return false; }
        public static RaycastHit[] RaycastAll(Vector3 o, Vector3 d, float l, int m, QueryTriggerInteraction q) => new RaycastHit[0];
        public static RaycastHit[] RaycastAll(Vector3 o, Vector3 d, float l, int m) => new RaycastHit[0];
        public static int RaycastNonAlloc(Vector3 o, Vector3 d, RaycastHit[] h, float l, int m, QueryTriggerInteraction q) => 0;
        public static bool CheckBox(Vector3 c, Vector3 e, Quaternion q, int m, QueryTriggerInteraction t) => false;
        public static bool CheckSphere(Vector3 c, float r, int m, QueryTriggerInteraction t) => false;
        public static Collider[] OverlapSphere(Vector3 c, float r, int m, QueryTriggerInteraction t) => new Collider[0];
        public static Collider[] OverlapBox(Vector3 c, Vector3 e, Quaternion q, int m, QueryTriggerInteraction t) => new Collider[0];
        public static int OverlapBoxNonAlloc(Vector3 c, Vector3 e, Collider[] r, Quaternion q, int m, QueryTriggerInteraction t) => 0;
        public static void SyncTransforms() { }
        public static void IgnoreLayerCollision(int a, int b, bool c) { }
        public static void BakeMesh(EntityId m, bool convex, MeshColliderCookingOptions o) { }
        public static void BakeMesh(EntityId m, bool convex) { }
        public static Vector3 gravity { get; set; } = new Vector3(0f, -9.81f, 0f);
    }
    public class Collider : Component { public bool enabled { get; set; } = true; public bool isTrigger { get; set; } public Rigidbody attachedRigidbody => null; public virtual Bounds bounds => new Bounds(transform.position, Vector3.zero); public PhysicsMaterial sharedMaterial { get; set; } public PhysicsMaterial material { get; set; } public int layerOverridePriority { get; set; } }
    public class BoxCollider : Collider { public Vector3 center { get; set; } public Vector3 size { get; set; } = Vector3.one; public override Bounds bounds => CitySim.Native.Move(new Bounds(center, size), transform); }
    public class SphereCollider : Collider { public Vector3 center { get; set; } public float radius { get; set; } = 0.5f; }
    public class CapsuleCollider : Collider { public Vector3 center { get; set; } public float radius { get; set; } = 0.5f; public float height { get; set; } = 2f; public int direction { get; set; } = 1; }
    public class MeshCollider : Collider { public Mesh sharedMesh { get; set; } public bool convex { get; set; } public MeshColliderCookingOptions cookingOptions { get; set; } = MeshColliderCookingOptions.CookForFasterSimulation | MeshColliderCookingOptions.EnableMeshCleaning | MeshColliderCookingOptions.WeldColocatedVertices | MeshColliderCookingOptions.UseFastMidphase; public override Bounds bounds => sharedMesh == null ? base.bounds : CitySim.Native.Move(sharedMesh.bounds, transform); }
    public class PhysicsMaterial : Object { public float dynamicFriction { get; set; } public float staticFriction { get; set; } public float bounciness { get; set; } public PhysicsMaterialCombine frictionCombine { get; set; } public PhysicsMaterialCombine bounceCombine { get; set; } public PhysicsMaterial() { } public PhysicsMaterial(string n) { simName = n; } }
    public class Rigidbody : Component { public float mass { get; set; } = 1f; public bool isKinematic { get; set; } public bool useGravity { get; set; } = true; public Vector3 linearVelocity { get; set; } public Vector3 angularVelocity { get; set; } public Vector3 position { get => transform.position; set => transform.position = value; } public Quaternion rotation { get => transform.rotation; set => transform.rotation = value; } public Vector3 centerOfMass { get; set; } public RigidbodyInterpolation interpolation { get; set; } public CollisionDetectionMode collisionDetectionMode { get; set; } public RigidbodyConstraints constraints { get; set; } public bool detectCollisions { get; set; } = true; }
}
namespace UnityEngine.SceneManagement
{
    public struct Scene : IEquatable<Scene> { public bool IsValid() => true; public bool isLoaded => true; public string name => "citysim"; public string path => "citysim.unity"; public int buildIndex => 0; public int handle => 1; public bool isDirty => false; public int rootCount => 0; public GameObject[] GetRootGameObjects() => SimScene.roots.ToArray(); public static bool operator ==(Scene a, Scene b) => true; public static bool operator !=(Scene a, Scene b) => false; public bool Equals(Scene o) => true; public override bool Equals(object o) => o is Scene; public override int GetHashCode() => 1; }
    public static class SceneManager { public static Scene GetActiveScene() => default; public static Scene GetSceneAt(int i) => default; public static int sceneCount => 1; public static int sceneCountInBuildSettings => 0; public static Scene GetSceneByName(string n) => default; public static event UnityEngine.Events.UnityAction<Scene, LoadSceneMode> sceneLoaded { add { } remove { } } public static event UnityEngine.Events.UnityAction<Scene> sceneUnloaded { add { } remove { } } public static void MoveGameObjectToScene(GameObject g, Scene s) { } public static void LoadScene(int i) { } public static void LoadScene(string s) { } }
}
namespace Unity.Profiling
{
    public struct ProfilerMarker { public ProfilerMarker(string n) { } public AutoScope Auto() => default; public void Begin() { } public void End() { } public struct AutoScope : IDisposable { public void Dispose() { } } }
}
namespace Unity.Collections
{
    public struct NativeArray<T> : IDisposable, IEnumerable<T> where T : struct
    {
        T[] a; int s, n;
        public NativeArray(int c, Allocator l, NativeArrayOptions o = NativeArrayOptions.ClearMemory) { a = new T[c]; s = 0; n = c; }
        public NativeArray(T[] x, Allocator l) { a = (T[])x.Clone(); s = 0; n = x.Length; }
        public T this[int i] { get => a[s + i]; set => a[s + i] = value; }
        public int Length => n; public bool IsCreated => a != null; public void Dispose() { a = null; n = 0; }
        public void Dispose(JobHandle h) => Dispose();
        public NativeArray<T> GetSubArray(int st, int c) => new NativeArray<T> { a = a, s = s + st, n = c };
        public T[] ToArray() { var r = new T[n]; if (n > 0) Array.Copy(a, s, r, 0, n); return r; }
        public void CopyFrom(T[] x) => Array.Copy(x, 0, a, s, x.Length); public void CopyTo(T[] x) => Array.Copy(a, s, x, 0, x.Length);
        public IEnumerator<T> GetEnumerator() { for (int i = 0; i < n; i++) yield return a[s + i]; }
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
namespace Unity.Jobs
{
    public struct JobHandle { public void Complete() { } public bool IsCompleted => true; public static void ScheduleBatchedJobs() { } public static JobHandle CombineDependencies(JobHandle a, JobHandle b) => default; }
    public static class IJobParallelForExtensions { public static JobHandle Schedule<T>(this T j, int n, int batch, JobHandle dep) where T : struct, IJobParallelFor { for (int i = 0; i < n; i++) j.Execute(i); return default; } public static void Run<T>(this T j, int n) where T : struct, IJobParallelFor { for (int i = 0; i < n; i++) j.Execute(i); } }
    public static class IJobExtensions { public static JobHandle Schedule<T>(this T j, JobHandle dep) where T : struct, IJob { j.Execute(); return default; } public static void Run<T>(this T j) where T : struct, IJob => j.Execute(); }
}
namespace UnityEditor
{
    public static class EditorApplication
    {
        public static int SimExit = -1; public static void Exit(int c) => SimExit = c;
        public delegate void CallbackFunction();
        public static CallbackFunction update, delayCall; public static bool isPlaying { get; set; } public static bool isCompiling => false; public static bool isUpdating => false; public static bool isPlayingOrWillChangePlaymode => false; public static double timeSinceStartup => UnityEngine.Time.realtimeSinceStartupAsDouble; public static string applicationPath => ""; public static string applicationContentsPath => "";
        public static void EnterPlaymode() => throw new NotSupportedException("citysim: no play mode"); public static void ExitPlaymode() { } public static void QueuePlayerLoopUpdate() { }
    }
    public static class EditorUtility { public static bool IsPersistent(UnityEngine.Object o) => !(o is null) && o.simPersistent; public static void SetDirty(UnityEngine.Object o) { } public static void ClearDirty(UnityEngine.Object o) { } public static bool IsDirty(UnityEngine.Object o) => false; public static void DisplayProgressBar(string a, string b, float c) { } public static void ClearProgressBar() { } public static void UnloadUnusedAssetsImmediate() { } public static bool DisplayDialog(string a, string b, string c) => true; }
    public static class AssetDatabase
    {
        static string F(string p) { foreach (var r in CitySim.Assets.Roots) { var f = Path.Combine(r, p.Replace('/', '\\')); if (File.Exists(f)) return f; } return null; }
        public static T LoadAssetAtPath<T>(string p) where T : UnityEngine.Object { var f = F(p); return f == null ? null : CitySim.Assets.ByFile(f, typeof(T)) as T; }
        public static UnityEngine.Object LoadAssetAtPath(string p, Type t) { var f = F(p); return f == null ? null : CitySim.Assets.ByFile(f, t); }
        public static UnityEngine.Object[] LoadAllAssetsAtPath(string p) => new UnityEngine.Object[0]; public static string GetAssetPath(UnityEngine.Object o) => ""; public static string AssetPathToGUID(string p) => ""; public static string GUIDToAssetPath(string g) => ""; public static string[] FindAssets(string f) => new string[0]; public static string[] FindAssets(string f, string[] d) => new string[0]; public static bool IsValidFolder(string p) => Directory.Exists(Path.Combine(CitySim.Assets.Roots[0], p)); public static void Refresh() { } public static void Refresh(ImportAssetOptions o) { } public static void SaveAssets() { } public static void ImportAsset(string p) { } public static void ImportAsset(string p, ImportAssetOptions o) { } public static void StartAssetEditing() { } public static void StopAssetEditing() { } public static bool Contains(UnityEngine.Object o) => !(o is null) && o.simPersistent;
        public static void CreateAsset(UnityEngine.Object o, string p) => throw new NotSupportedException("citysim: AssetDatabase.CreateAsset " + p); public static bool DeleteAsset(string p) => false;
    }
    public static class SessionState { static readonly Dictionary<string, object> d = new Dictionary<string, object>(); public static int GetInt(string k, int v) => d.TryGetValue(k, out var o) && o is int i ? i : v; public static void SetInt(string k, int v) => d[k] = v; public static string GetString(string k, string v) => d.TryGetValue(k, out var o) && o is string i ? i : v; public static void SetString(string k, string v) => d[k] = v; public static bool GetBool(string k, bool v) => d.TryGetValue(k, out var o) && o is bool i ? i : v; public static void SetBool(string k, bool v) => d[k] = v; public static void EraseString(string k) => d.Remove(k); }
}
