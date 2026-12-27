// CITYSIM: Resources.Load and the few assets the city needs, read straight from the project folders on disk.
// Two folders: Source (the checkout: code's own data, first) and Project (a Unity sandbox: the generated materials and textures).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace CitySim
{
    /// <summary>A small YAML / JSON tree (Dictionary, List, string) and its way into a serializable class.</summary>
    static class Tree
    {
        static readonly CultureInfo inv = CultureInfo.InvariantCulture;
        struct Ln { public int ind; public string s; }
        public static Dictionary<string, object> Yaml(string file, out string head)
        {
            head = null; var ls = new List<Ln>(); int docs = 0;
            foreach (var raw in File.ReadLines(file))
            {
                if (raw.StartsWith("%") || raw.Length == 0) continue;
                if (raw.StartsWith("---")) { if (docs++ > 0) break; head = raw; continue; }
                int i = 0; while (i < raw.Length && raw[i] == ' ') i++;
                // (a wrapped plain scalar: Unity breaks long flow maps and strings; join them to the line before)
                var t = raw.Substring(i);
                if (ls.Count > 0 && Open(ls[ls.Count - 1].s)) { var p = ls[ls.Count - 1]; p.s += " " + t; ls[ls.Count - 1] = p; continue; }
                ls.Add(new Ln { ind = i, s = t });
            }
            int at = 0; return Map(ls, ref at, 0);
        }
        static bool Open(string s) { int d = 0; bool q = false; foreach (char c in s) { if (c == '\'' || c == '"') q = !q; if (q) continue; if (c == '{') d++; else if (c == '}') d--; } return d > 0; }
        static Dictionary<string, object> Map(List<Ln> ls, ref int at, int ind)
        {
            var d = new Dictionary<string, object>();
            while (at < ls.Count && ls[at].ind == ind && !ls[at].s.StartsWith("- ") && ls[at].s != "-")
            {
                var s = ls[at].s; int c = Colon(s); if (c < 0) { at++; continue; }
                string k = s.Substring(0, c), v = s.Substring(c + 1).Trim(); at++;
                if (v.Length > 0) { d[k] = Flow(v); while (at < ls.Count && ls[at].ind > ind && !(ls[at].s.StartsWith("- "))) { if (d[k] is string x) d[k] = x + " " + ls[at].s; at++; } }
                else if (at < ls.Count && (ls[at].s.StartsWith("- ") || ls[at].s == "-") && ls[at].ind >= ind) d[k] = Seq(ls, ref at, ls[at].ind);
                else if (at < ls.Count && ls[at].ind > ind) d[k] = Map(ls, ref at, ls[at].ind);
                else d[k] = "";
            }
            return d;
        }
        static List<object> Seq(List<Ln> ls, ref int at, int ind)
        {
            var l = new List<object>();
            while (at < ls.Count && ls[at].ind == ind && (ls[at].s.StartsWith("- ") || ls[at].s == "-"))
            {
                var s = ls[at].s.Length > 2 ? ls[at].s.Substring(2) : "";
                if (s.StartsWith("{") || Colon(s) < 0) { l.Add(Flow(s)); at++; continue; }
                ls[at] = new Ln { ind = ind + 2, s = s }; l.Add(Map(ls, ref at, ind + 2));
            }
            return l;
        }
        static int Colon(string s) { if (s.StartsWith("'") || s.StartsWith("\"")) return -1; for (int i = 0; i < s.Length; i++) if (s[i] == ':' && (i + 1 == s.Length || s[i + 1] == ' ')) return i; return -1; }
        static object Flow(string v)
        {
            if (v.StartsWith("{"))
            {
                var d = new Dictionary<string, object>(); var b = v.Trim('{', '}', ' ');
                foreach (var part in b.Split(',')) { int c = part.IndexOf(':'); if (c > 0) d[part.Substring(0, c).Trim()] = part.Substring(c + 1).Trim(); }
                return d;
            }
            if (v == "[]") return new List<object>();
            if (v.Length > 1 && v[0] == '\'' && v[v.Length - 1] == '\'') return v.Substring(1, v.Length - 2).Replace("''", "'");
            if (v.Length > 1 && v[0] == '"' && v[v.Length - 1] == '"') return v.Substring(1, v.Length - 2).Replace("\\\"", "\"").Replace("\\n", "\n").Replace("\\\\", "\\");
            return v;
        }

        public static object Json(string s) { int i = 0; return Val(s, ref i); }
        static void Ws(string s, ref int i) { while (i < s.Length && (s[i] <= ' ' || s[i] == '\uFEFF')) i++; }
        static object Val(string s, ref int i)
        {
            Ws(s, ref i); char c = s[i];
            if (c == '{') { var d = new Dictionary<string, object>(); i++; Ws(s, ref i); if (s[i] == '}') { i++; return d; } while (true) { Ws(s, ref i); var k = Str(s, ref i); Ws(s, ref i); i++; d[k] = Val(s, ref i); Ws(s, ref i); if (s[i++] == '}') return d; } }
            if (c == '[') { var l = new List<object>(); i++; Ws(s, ref i); if (s[i] == ']') { i++; return l; } while (true) { l.Add(Val(s, ref i)); Ws(s, ref i); if (s[i++] == ']') return l; } }
            if (c == '"') return Str(s, ref i);
            int a = i; while (i < s.Length && ",]} \t\r\n".IndexOf(s[i]) < 0) i++; var w = s.Substring(a, i - a); return w == "null" ? null : w;
        }
        static string Str(string s, ref int i)
        {
            var b = new StringBuilder(); i++;
            while (s[i] != '"')
            {
                if (s[i] != '\\') { b.Append(s[i++]); continue; }
                char e = s[i + 1]; i += 2;
                switch (e) { case 'n': b.Append('\n'); break; case 't': b.Append('\t'); break; case 'r': b.Append('\r'); break; case 'b': b.Append('\b'); break; case 'f': b.Append('\f'); break; case 'u': b.Append((char)Convert.ToInt32(s.Substring(i, 4), 16)); i += 4; break; default: b.Append(e); break; }
            }
            i++; return b.ToString();
        }

        /// <summary>The tree's values put into an object's serialized fields (Unity's rules: public or [SerializeField]).</summary>
        public static void Fill(object o, Dictionary<string, object> d)
        {
            for (var t = o.GetType(); t != null && t != typeof(object) && t != typeof(ScriptableObject) && t != typeof(MonoBehaviour); t = t.BaseType)
                foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (f.IsNotSerialized || (!f.IsPublic && !Attribute.IsDefined(f, typeof(SerializeField)))) continue;
                    if (!d.TryGetValue(f.Name, out var v)) continue;
                    try { f.SetValue(o, To(v, f.FieldType)); } catch (Exception e) { UnityEngine.Debug.LogWarning("citysim: field " + t.Name + "." + f.Name + ": " + e.Message); }
                }
        }
        static object To(object v, Type t)
        {
            if (typeof(UnityEngine.Object).IsAssignableFrom(t)) return v is Dictionary<string, object> r && r.TryGetValue("guid", out var g) ? Assets.ByGuid((string)g, t) : null;
            if (t == typeof(string)) return v as string ?? "";
            if (t.IsArray || (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>)))
            {
                var et = t.IsArray ? t.GetElementType() : t.GetGenericArguments()[0]; var l = new List<object>();
                if (v is List<object> src) foreach (var x in src) l.Add(To(x, et));
                else if (v is string hex && hex.Length > 0 && (et.IsPrimitive || et.IsEnum)) l = Packed(hex, et);
                if (t.IsArray) { var a = Array.CreateInstance(et, l.Count); for (int i = 0; i < l.Count; i++) a.SetValue(l[i], i); return a; }
                var li = (IList)Activator.CreateInstance(t); foreach (var x in l) li.Add(x); return li;
            }
            if (t.IsEnum) return v == null ? Activator.CreateInstance(t) : Enum.ToObject(t, long.Parse((string)v, inv));
            if (t.IsPrimitive) { var s = (string)v ?? "0"; if (t == typeof(bool)) return s == "1" || s == "true"; if (t == typeof(float)) return float.Parse(s, NumberStyles.Float, inv); if (t == typeof(double)) return double.Parse(s, NumberStyles.Float, inv); return Convert.ChangeType(decimal.Parse(s, NumberStyles.Float, inv), t, inv); }
            if (v is Dictionary<string, object> d)
            {
                var o = Activator.CreateInstance(t, true);
                if (t.Namespace == "UnityEngine" && t.IsValueType) { foreach (var kv in d) { var f = t.GetField(kv.Key, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic); if (f != null) f.SetValue(o, To(kv.Value, f.FieldType)); } return o; }
                Fill(o, d); return o;
            }
            return t.IsValueType ? Activator.CreateInstance(t) : null;
        }
        /// <summary>Unity writes an array of a primitive in an asset as one hex string.</summary>
        static List<object> Packed(string hex, Type et)
        {
            var b = new byte[hex.Length / 2]; for (int i = 0; i < b.Length; i++) b[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
            var l = new List<object>(); var u = et.IsEnum ? Enum.GetUnderlyingType(et) : et; int n = u == typeof(bool) || u == typeof(byte) || u == typeof(sbyte) ? 1 : u == typeof(short) || u == typeof(ushort) ? 2 : u == typeof(long) || u == typeof(ulong) || u == typeof(double) ? 8 : 4;
            for (int i = 0; i + n <= b.Length; i += n)
            {
                object x = u == typeof(float) ? BitConverter.ToSingle(b, i) : u == typeof(int) ? BitConverter.ToInt32(b, i) : u == typeof(uint) ? BitConverter.ToUInt32(b, i) : u == typeof(short) ? BitConverter.ToInt16(b, i) : u == typeof(ushort) ? BitConverter.ToUInt16(b, i) : u == typeof(byte) ? b[i] : u == typeof(bool) ? b[i] != 0 : u == typeof(double) ? BitConverter.ToDouble(b, i) : (object)BitConverter.ToInt64(b, i);
                l.Add(et.IsEnum ? Enum.ToObject(et, x) : x);
            }
            return l;
        }
    }

    public static class Assets
    {
        /// <summary>Project roots, searched in order.</summary>
        public static string[] Roots = new string[0];
        public static string CacheDir = Path.GetTempPath();
        public static string DataPath => Roots.Length > 0 ? Roots[0].Replace('\\', '/') + "/Assets" : "Assets";
        static readonly object gate = new object();
        static readonly Dictionary<string, UnityEngine.Object> loaded = new Dictionary<string, UnityEngine.Object>(StringComparer.OrdinalIgnoreCase);
        static Dictionary<string, string> guids; static List<string>[] resDirs; static Dictionary<string, string> shaderFiles;
        public static readonly SortedSet<string> Missing = new SortedSet<string>(StringComparer.Ordinal);

        static IEnumerable<string> ResDirs(int r)
        {
            if (resDirs == null) resDirs = new List<string>[Roots.Length];
            if (resDirs[r] == null) { var l = new List<string>(); var a = Path.Combine(Roots[r], "Assets"); if (Directory.Exists(a)) { foreach (var top in Directory.GetDirectories(a)) { var d = Path.Combine(top, "Resources"); if (Directory.Exists(d)) l.Add(d); } var d0 = Path.Combine(a, "Resources"); if (Directory.Exists(d0)) l.Add(d0); } resDirs[r] = l; }
            return resDirs[r];
        }
        static readonly string[] TexExt = { ".png", ".jpg", ".tga" }, TextExt = { ".bytes", ".txt", ".json", ".csv", ".xml", ".tsv" };
        static string[] Exts(Type t) => typeof(TextAsset).IsAssignableFrom(t) ? TextExt : typeof(Texture).IsAssignableFrom(t) ? TexExt : typeof(Material).IsAssignableFrom(t) ? new[] { ".mat" } : t == typeof(Mesh) ? new[] { ".asset", ".mesh" } : t == typeof(GameObject) ? new[] { ".prefab", ".fbx", ".glb", ".obj" } : t == typeof(Shader) ? new[] { ".shader" } : new[] { ".asset" };
        public static UnityEngine.Object Load(string path, Type t)
        {
            lock (gate)
            {
                for (int r = 0; r < Roots.Length; r++)
                    foreach (var dir in ResDirs(r))
                        foreach (var x in Exts(t))
                        {
                            var f = Path.Combine(dir, path.Replace('/', '\\') + x);
                            if (File.Exists(f)) { var o = ByFile(f, t); if (!(o is null)) return o; }
                        }
                if (Missing.Add(t.Name + " " + path) && Environment.GetEnvironmentVariable("CITYSIM_VERBOSE") == "1") Console.Error.WriteLine("[citysim] no resource: " + t.Name + " " + path);
                return null;
            }
        }
        public static UnityEngine.Object ByFile(string f, Type t)
        {
            lock (gate)
            {
                f = Path.GetFullPath(f); var key = t.FullName + "|" + f; if (loaded.TryGetValue(key, out var o) && !o.simDead) return o;
                o = Make(f, t); if (!(o is null)) { o.simPersistent = true; loaded[key] = o; }
                return o;
            }
        }
        static UnityEngine.Object Make(string f, Type t)
        {
            string name = Path.GetFileNameWithoutExtension(f), x = Path.GetExtension(f).ToLowerInvariant();
            if (typeof(TextAsset).IsAssignableFrom(t)) return new TextAsset(f, name);
            if (x == ".mat") return Mat(f, name);
            if (x == ".png" || x == ".jpg" || x == ".tga") return t.IsAssignableFrom(typeof(Texture2D)) ? Texture2D.SimFile(f, name) : null;
            if (x == ".shader") return ShaderFile(f);
            if (x == ".asset" && typeof(ScriptableObject).IsAssignableFrom(t) && !t.IsAbstract)
            {
                var d = Tree.Yaml(f, out _); if (!d.TryGetValue("MonoBehaviour", out var mb)) return null;
                var o = ScriptableObject.CreateInstance(t); o.name = name; Tree.Fill(o, (Dictionary<string, object>)mb); return o;
            }
            return null;   // (a prefab, a model, a baked mesh: not read - the caller gets null, as for an asset the project has not got)
        }
        static float Fl(object o) => float.Parse((string)o, NumberStyles.Float, CultureInfo.InvariantCulture);
        static Material Mat(string f, string name)
        {
            var d = Tree.Yaml(f, out _); if (!d.TryGetValue("Material", out var mo)) return null; var m = (Dictionary<string, object>)mo;
            Shader sh = null; if (m.TryGetValue("m_Shader", out var so) && so is Dictionary<string, object> sr && sr.TryGetValue("guid", out var sg)) sh = ByGuid((string)sg, typeof(Shader)) as Shader;
            var mat = new Material(sh ?? Shader.SimNew("(unknown)", null)) { name = m.TryGetValue("m_Name", out var nm) && nm is string ns && ns.Length > 0 ? ns : name };
            if (m.TryGetValue("m_CustomRenderQueue", out var rq) && rq is string rs && int.TryParse(rs, out int rqi) && rqi >= 0) mat.renderQueue = rqi;
            if (m.TryGetValue("m_ValidKeywords", out var vk) && vk is List<object> vl) foreach (var k in vl) if (k is string ks) mat.EnableKeyword(ks);
            if (!(m.TryGetValue("m_SavedProperties", out var spo) && spo is Dictionary<string, object> sp)) return mat;
            foreach (var kv in Entries(sp, "m_TexEnvs"))
            {
                if (!(kv.Value is Dictionary<string, object> te)) continue;
                if (te.TryGetValue("m_Texture", out var tr) && tr is Dictionary<string, object> trd && trd.TryGetValue("guid", out var tg)) { var tex = ByGuid((string)tg, typeof(Texture2D)) as Texture; if (!(tex is null)) mat.SetTexture(kv.Key, tex); }
                if (te.TryGetValue("m_Scale", out var sc) && sc is Dictionary<string, object> s && te.TryGetValue("m_Offset", out var of) && of is Dictionary<string, object> q) { float sx = Fl(s["x"]), sy = Fl(s["y"]), ox = Fl(q["x"]), oy = Fl(q["y"]); if (sx != 1f || sy != 1f || ox != 0f || oy != 0f) { mat.SetTextureScale(kv.Key, new Vector2(sx, sy)); mat.SetTextureOffset(kv.Key, new Vector2(ox, oy)); } }
            }
            foreach (var kv in Entries(sp, "m_Floats")) if (kv.Value is string v) mat.SetFloat(kv.Key, Fl(v));
            foreach (var kv in Entries(sp, "m_Ints")) if (kv.Value is string v) mat.SetFloat(kv.Key, Fl(v));
            foreach (var kv in Entries(sp, "m_Colors")) if (kv.Value is Dictionary<string, object> c) mat.SetColor(kv.Key, new Color(Fl(c["r"]), Fl(c["g"]), Fl(c["b"]), Fl(c["a"])));
            return mat;
        }
        static IEnumerable<KeyValuePair<string, object>> Entries(Dictionary<string, object> d, string k)
        {
            if (d.TryGetValue(k, out var o) && o is List<object> l) foreach (var e in l) if (e is Dictionary<string, object> m) foreach (var kv in m) yield return kv;
        }

        // ---- shaders: the name and the property names, from the source text
        static Shader ShaderFile(string f)
        {
            var s = File.ReadAllText(f); int a = s.IndexOf("Shader \"", StringComparison.Ordinal); if (a < 0) return null; a += 8; int b = s.IndexOf('"', a); var props = new HashSet<string>();
            int p = s.IndexOf("Properties", b, StringComparison.Ordinal), q = p < 0 ? -1 : s.IndexOf("SubShader", p, StringComparison.Ordinal);
            if (p > 0 && q > p) foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(s.Substring(p, q - p), @"(_\w+)\s*\(\s*""")) props.Add(m.Groups[1].Value);
            return Shader.SimNew(s.Substring(a, b - a), props);
        }
        internal static Shader ShaderNamed(string n)
        {
            lock (gate)
            {
                if (shaderFiles == null)
                {
                    shaderFiles = new Dictionary<string, string>();
                    foreach (var r in Roots) { var d = Path.Combine(r, "Assets\\PSXRacing\\Shaders"); if (Directory.Exists(d)) foreach (var f in Directory.GetFiles(d, "*.shader", SearchOption.AllDirectories)) foreach (var l in File.ReadLines(f)) { int a = l.IndexOf("Shader \"", StringComparison.Ordinal); if (a < 0) continue; int b = l.IndexOf('"', a + 8); var k = l.Substring(a + 8, b - a - 8); if (!shaderFiles.ContainsKey(k)) shaderFiles[k] = f; break; } }
                }
                return shaderFiles.TryGetValue(n, out var sf) ? ByFile(sf, typeof(Shader)) as Shader : null;
            }
        }

        // ---- GUIDs: every .meta of the art folders, read once and kept in a cache file
        public static UnityEngine.Object ByGuid(string g, Type t) { lock (gate) { if (guids == null) Index(); return guids.TryGetValue(g, out var f) && File.Exists(f) ? ByFile(f, t) : null; } }
        static void Index()
        {
            guids = new Dictionary<string, string>();
            for (int r = Roots.Length - 1; r >= 0; r--)
            {
                var root = Path.Combine(Roots[r], "Assets"); if (!Directory.Exists(root)) continue;
                var cache = Path.Combine(CacheDir, "guids_" + Roots[r].ToLowerInvariant().Replace(':', '_').Replace('\\', '_').Replace('/', '_').Replace(' ', '_') + ".tsv");
                var all = new Dictionary<string, string>(); long stamp = 0;
                foreach (var sub in new[] { "PSXRacing\\Materials", "PSXRacing\\Art", "PSXRacing\\Shaders", "PSXRacing\\Resources", "PSXRacing\\Generated" })
                {
                    var d = Path.Combine(root, sub); if (!Directory.Exists(d)) continue;
                    stamp = Math.Max(stamp, Directory.GetLastWriteTimeUtc(d).Ticks); foreach (var q in Directory.GetDirectories(d, "*", SearchOption.AllDirectories)) stamp = Math.Max(stamp, Directory.GetLastWriteTimeUtc(q).Ticks);
                }
                if (File.Exists(cache) && File.GetLastWriteTimeUtc(cache).Ticks > stamp) foreach (var l in File.ReadLines(cache)) { int k = l.IndexOf('\t'); if (k > 0) all[l.Substring(0, k)] = l.Substring(k + 1); }
                else
                {
                    foreach (var sub in new[] { "PSXRacing\\Materials", "PSXRacing\\Art", "PSXRacing\\Shaders", "PSXRacing\\Resources", "PSXRacing\\Generated" })
                    {
                        var d = Path.Combine(root, sub); if (!Directory.Exists(d)) continue;
                        foreach (var f in Directory.EnumerateFiles(d, "*.meta", SearchOption.AllDirectories))
                            using (var rd = new StreamReader(f)) for (int i = 0; i < 4; i++) { var l = rd.ReadLine(); if (l == null) break; if (l.StartsWith("guid:")) { all[l.Substring(5).Trim()] = f.Substring(0, f.Length - 5); break; } }
                    }
                    try { var sb = new StringBuilder(); foreach (var kv in all) sb.Append(kv.Key).Append('\t').Append(kv.Value).Append('\n'); var tmp = cache + "." + System.Diagnostics.Process.GetCurrentProcess().Id; File.WriteAllText(tmp, sb.ToString()); if (File.Exists(cache)) File.Delete(cache); File.Move(tmp, cache); } catch (Exception) { }
                }
                foreach (var kv in all) guids[kv.Key] = kv.Value;
            }
        }

        // ---- pictures: PNG only (8 bit; what the generated city textures are)
        public static void ImageSize(string f, out int w, out int h)
        {
            w = h = 1;
            using (var s = File.OpenRead(f))
            {
                var b = new byte[24]; if (s.Read(b, 0, 24) < 24) return;
                if (b[0] == 0x89 && b[1] == 'P') { w = b[16] << 24 | b[17] << 16 | b[18] << 8 | b[19]; h = b[20] << 24 | b[21] << 16 | b[22] << 8 | b[23]; return; }
                if (b[0] == 0xFF && b[1] == 0xD8)
                {
                    s.Position = 2;
                    while (s.Position < s.Length)
                    {
                        if (s.ReadByte() != 0xFF) continue; int m = s.ReadByte(); while (m == 0xFF) m = s.ReadByte(); if (m < 0) return;
                        if (m == 0xD8 || (m >= 0xD0 && m <= 0xD7)) continue;
                        int n = s.ReadByte() << 8 | s.ReadByte();
                        if (m >= 0xC0 && m <= 0xCF && m != 0xC4 && m != 0xC8 && m != 0xCC) { s.ReadByte(); h = s.ReadByte() << 8 | s.ReadByte(); w = s.ReadByte() << 8 | s.ReadByte(); return; }
                        s.Position += n - 2;
                    }
                }
            }
        }
        public static Color32[] Pixels(string f, out int w, out int h)
        {
            ImageSize(f, out w, out h);
            if (!f.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) throw new NotSupportedException("citysim: only PNG pictures can be read: " + f);
            var d = File.ReadAllBytes(f); int bit = d[24], ct = d[25], il = d[28]; if (bit != 8 || il != 0) throw new NotSupportedException("citysim: PNG of " + bit + " bits / interlaced: " + f);
            int ch = ct == 0 ? 1 : ct == 2 ? 3 : ct == 3 ? 1 : ct == 4 ? 2 : 4; byte[] pal = null, trns = null; var z = new MemoryStream();
            for (int p = 8; p + 8 <= d.Length;)
            {
                int n = d[p] << 24 | d[p + 1] << 16 | d[p + 2] << 8 | d[p + 3]; string id = Encoding.ASCII.GetString(d, p + 4, 4); int q = p + 8;
                if (id == "IDAT") z.Write(d, q, n); else if (id == "PLTE") { pal = new byte[n]; Array.Copy(d, q, pal, 0, n); } else if (id == "tRNS") { trns = new byte[n]; Array.Copy(d, q, trns, 0, n); } else if (id == "IEND") break;
                p = q + n + 4;
            }
            z.Position = 2; int stride = w * ch; var raw = new byte[(stride + 1) * h];
            using (var df = new DeflateStream(z, CompressionMode.Decompress)) { int at = 0, got; while (at < raw.Length && (got = df.Read(raw, at, raw.Length - at)) > 0) at += got; }
            var prev = new byte[stride]; var cur = new byte[stride]; var o = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                int r = y * (stride + 1), ft = raw[r++];
                for (int i = 0; i < stride; i++)
                {
                    int a = i >= ch ? cur[i - ch] : 0, b = prev[i], c = i >= ch ? prev[i - ch] : 0, x = raw[r + i];
                    if (ft == 1) x += a; else if (ft == 2) x += b; else if (ft == 3) x += (a + b) >> 1;
                    else if (ft == 4) { int pp = a + b - c, pa = Math.Abs(pp - a), pb = Math.Abs(pp - b), pc = Math.Abs(pp - c); x += pa <= pb && pa <= pc ? a : pb <= pc ? b : c; }
                    cur[i] = (byte)x;
                }
                int row = (h - 1 - y) * w;   // Unity's pixel rows run from the bottom
                for (int x = 0; x < w; x++)
                {
                    int i = x * ch;
                    o[row + x] = ct == 0 ? new Color32(cur[i], cur[i], cur[i], 255) : ct == 2 ? new Color32(cur[i], cur[i + 1], cur[i + 2], 255) : ct == 4 ? new Color32(cur[i], cur[i], cur[i], cur[i + 1]) : ct == 6 ? new Color32(cur[i], cur[i + 1], cur[i + 2], cur[i + 3]) : new Color32(pal[cur[i] * 3], pal[cur[i] * 3 + 1], pal[cur[i] * 3 + 2], trns != null && cur[i] < trns.Length ? trns[cur[i]] : (byte)255);
                }
                var s = prev; prev = cur; cur = s;
            }
            return o;
        }
    }
}

namespace UnityEngine
{
    public class TextAsset : Object
    {
        readonly string file; byte[] b; string s;
        public TextAsset() { b = new byte[0]; }
        public TextAsset(string text) { s = text; b = Encoding.UTF8.GetBytes(text ?? ""); }
        internal TextAsset(string f, string n) { file = f; simName = n; }
        public byte[] bytes { get { if (b == null) b = File.ReadAllBytes(file); return (byte[])b.Clone(); } }
        public string text { get { if (s == null) { if (b == null) b = File.ReadAllBytes(file); int o = b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF ? 3 : 0; s = Encoding.UTF8.GetString(b, o, b.Length - o); } return s; } }
        public long dataSize => bytes.Length;
        public Unity.Collections.NativeArray<T> GetData<T>() where T : struct { var q = bytes; if (typeof(T) != typeof(byte)) throw new NotSupportedException("citysim: TextAsset.GetData<" + typeof(T) + ">"); return new Unity.Collections.NativeArray<T>((T[])(object)q, Unity.Collections.Allocator.Persistent); }
        public override string ToString() => text;
    }
    public static class Resources
    {
        public static T Load<T>(string path) where T : Object => (T)CitySim.Assets.Load(path, typeof(T));
        public static Object Load(string path) => CitySim.Assets.Load(path, typeof(TextAsset)) ?? CitySim.Assets.Load(path, typeof(Texture2D));
        public static Object Load(string path, Type t) => CitySim.Assets.Load(path, t);
        /// <summary>Text files of a folder in every root (CityTracks, CityCheckpoints), only with CITYSIM_LOADALL=1: the tiles were proven without it.</summary>
        public static T[] LoadAll<T>(string path) where T : Object
        {
            if (typeof(T) != typeof(TextAsset) || Environment.GetEnvironmentVariable("CITYSIM_LOADALL") != "1") return new T[0];
            var names = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var r in CitySim.Assets.Roots)
            {
                string d = Path.Combine(r, "Assets/PSXRacing/Resources", path); if (!Directory.Exists(d)) continue;
                foreach (var f in Directory.GetFiles(d)) { string e = Path.GetExtension(f); if (e == ".json" || e == ".txt" || e == ".bytes" || e == ".csv") names.Add(Path.GetFileNameWithoutExtension(f)); }
            }
            var o = new List<T>(); foreach (var n in names) { var a = CitySim.Assets.Load(path + "/" + n, typeof(T)); if (a != null) o.Add((T)a); }
            return o.ToArray();
        }
        public static Object[] LoadAll(string path) => new Object[0];
        public static Object[] LoadAll(string path, Type t) => new Object[0];
        public static T[] FindObjectsOfTypeAll<T>() where T : Object => Object.FindObjectsByType<T>(FindObjectsInactive.Include);
        public static Object[] FindObjectsOfTypeAll(Type t) => new Object[0];
        public static void UnloadAsset(Object o) { }
        public static AsyncOperation UnloadUnusedAssets() => new AsyncOperation();
        public static ResourceRequest LoadAsync<T>(string path) where T : Object => new ResourceRequest { simAsset = Load<T>(path) };
        public static T GetBuiltinResource<T>(string path) where T : Object => null;
    }
    public class AsyncOperation : YieldInstruction { public bool isDone => true; public float progress => 1f; public int priority { get; set; } public bool allowSceneActivation { get; set; } public event Action<AsyncOperation> completed { add { value?.Invoke(this); } remove { } } }
    public class ResourceRequest : AsyncOperation { internal Object simAsset; public Object asset => simAsset; }
    public class AssetBundle : Object { public T LoadAsset<T>(string n) where T : Object => null; public void Unload(bool all) { } public static AssetBundle LoadFromFile(string p) => null; }
}
