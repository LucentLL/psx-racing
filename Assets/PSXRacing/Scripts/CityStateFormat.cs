using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Text;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// A PART OF THE CITY'S STATE IN A FILE (loadheights, 2026-12-24): static fields of the city's classes and fields of
    /// the map, its roads, waters and footprints, each with everything it holds - arrays, lists, tables, objects, and
    /// which of them are one and the same object. Used by <see cref="CityHeights"/> for what the elevation solve and the
    /// junction trims leave behind; written by Editor/CityHeightsBake.cs.
    ///
    /// The file describes its own types (every field's name and type, every plain struct's layout). Reading refuses a
    /// file whose types are not this program's exactly, and puts nothing into the city until the whole file is read:
    /// a refused file leaves the city as it was.
    /// </summary>
    public static class CityStateFormat
    {
        public enum K : byte { Blit, Text, Array, List, HashSet, Dict, Queue, Stack, Builder, Struct, Class, NullOnly, Sorted, Grid }

        /// <summary>A type as the file knows it.</summary>
        public sealed class T
        {
            public K kind; public Type type; public int index;
            public T elem, val;
            public FieldInfo[] fields; public T[] fieldTypes;
            public Raw raw; public Coll coll; public Pairs pairs;
            public string layout = "";
        }

        public const BindingFlags Inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        /// <summary>Every instance field, base classes' too, in an order that does not depend on the compiler.</summary>
        public static FieldInfo[] FieldsOf(Type t)
        {
            if (fieldsOf.TryGetValue(t, out var got)) return got;
            var l = new List<FieldInfo>();
            for (var b = t; b != null && b != typeof(object) && b != typeof(ValueType); b = b.BaseType) l.AddRange(b.GetFields(Inst));
            l.Sort((x, y) => string.CompareOrdinal(x.DeclaringType.FullName + "." + x.Name, y.DeclaringType.FullName + "." + y.Name));
            return fieldsOf[t] = l.ToArray();
        }
        static readonly Dictionary<Type, FieldInfo[]> fieldsOf = new Dictionary<Type, FieldInfo[]>();

        static readonly Dictionary<Type, bool> plain = new Dictionary<Type, bool>();
        /// <summary>A value with no reference in it: its bytes are the value.</summary>
        public static bool IsPlain(Type t)
        {
            if (t.IsPrimitive) return t != typeof(IntPtr) && t != typeof(UIntPtr);
            if (t.IsEnum) return true;
            if (!t.IsValueType || t.IsPointer || t.IsByRef) return false;
            if (plain.TryGetValue(t, out bool p)) return p;
            p = true;
            foreach (var f in t.GetFields(Inst)) if (!IsPlain(f.FieldType)) { p = false; break; }
            return plain[t] = p;
        }

        // ---- the typed work, one small class a type (no boxing in the long arrays) ----
        public abstract class Raw
        {
            public int size;
            public abstract Array New(int n);
            public abstract void Read(Array a, byte[] b, int at);
            public abstract void Write(Array a, Stream s);
            public abstract object One(byte[] b, int at);
            public abstract byte[] Bytes(object v);
        }
        public sealed class Raw<V> : Raw where V : struct
        {
            public Raw() { size = MemoryMarshal.AsBytes(new V[1].AsSpan()).Length; }
            public override Array New(int n) => new V[n];
            public override void Read(Array a, byte[] b, int at) { var d = MemoryMarshal.AsBytes(((V[])a).AsSpan()); new ReadOnlySpan<byte>(b, at, d.Length).CopyTo(d); }
            public override void Write(Array a, Stream s) { s.Write(MemoryMarshal.AsBytes(new ReadOnlySpan<V>((V[])a))); }
            public override object One(byte[] b, int at) => MemoryMarshal.Read<V>(new ReadOnlySpan<byte>(b, at, size));
            public override byte[] Bytes(object v) => MemoryMarshal.AsBytes(new[] { (V)v }.AsSpan()).ToArray();
        }
        public abstract class Coll
        {
            public abstract Array NewArray(int n);
            public abstract object New(K kind, int n);
            public abstract void Fill(K kind, object c, Array a);
            public abstract Array ToArray(K kind, object c);
            public abstract bool PlainComparer(object c);
        }
        public sealed class Coll<V> : Coll
        {
            public override Array NewArray(int n) => new V[n];
            public override object New(K kind, int n) => kind == K.List ? new List<V>(n) : kind == K.HashSet ? new HashSet<V>() : kind == K.Queue ? new Queue<V>(n) : (object)new Stack<V>(n);
            public override void Fill(K kind, object c, Array a)
            {
                var v = (V[])a;
                if (kind == K.List) { var l = (List<V>)c; l.Clear(); l.AddRange(v); }
                else if (kind == K.HashSet) { var h = (HashSet<V>)c; h.Clear(); foreach (var x in v) h.Add(x); }
                else if (kind == K.Queue) { var q = (Queue<V>)c; q.Clear(); foreach (var x in v) q.Enqueue(x); }
                else { var s = (Stack<V>)c; s.Clear(); for (int i = v.Length - 1; i >= 0; i--) s.Push(v[i]); }
            }
            public override Array ToArray(K kind, object c)
            {
                if (kind == K.List) return ((List<V>)c).ToArray();
                if (kind == K.Queue) return ((Queue<V>)c).ToArray();
                if (kind == K.Stack) return ((Stack<V>)c).ToArray();
                var h = (HashSet<V>)c; var a = new V[h.Count]; h.CopyTo(a); return a;
            }
            public override bool PlainComparer(object c) => !(c is HashSet<V> h) || h.Comparer == EqualityComparer<V>.Default;
        }
        public abstract class Pairs
        {
            public abstract object New(int n);
            public abstract void Fill(object d, Array k, Array v);
            public abstract void Split(object d, out Array k, out Array v);
            public abstract bool PlainComparer(object d);
        }
        public sealed class Pairs<A, B> : Pairs
        {
            public override object New(int n) => new Dictionary<A, B>(n);
            public override void Fill(object d, Array k, Array v) { var m = (Dictionary<A, B>)d; var a = (A[])k; var b = (B[])v; m.Clear(); for (int i = 0; i < a.Length; i++) m.Add(a[i], b[i]); }
            public override void Split(object d, out Array k, out Array v)
            {
                var m = (Dictionary<A, B>)d; var a = new A[m.Count]; var b = new B[m.Count]; int i = 0;
                foreach (var kv in m) { a[i] = kv.Key; b[i++] = kv.Value; }
                k = a; v = b;
            }
            public override bool PlainComparer(object d) => ((Dictionary<A, B>)d).Comparer == EqualityComparer<A>.Default;
        }
        public sealed class SortedPairs<A, B> : Pairs
        {
            public override object New(int n) => new SortedDictionary<A, B>();
            public override void Fill(object d, Array k, Array v) { var m = (SortedDictionary<A, B>)d; var a = (A[])k; var b = (B[])v; m.Clear(); for (int i = 0; i < a.Length; i++) m.Add(a[i], b[i]); }
            public override void Split(object d, out Array k, out Array v)
            {
                var m = (SortedDictionary<A, B>)d; var a = new A[m.Count]; var b = new B[m.Count];
                m.Keys.CopyTo(a, 0); m.Values.CopyTo(b, 0);
                k = a; v = b;
            }
            public override bool PlainComparer(object d) => ((SortedDictionary<A, B>)d).Comparer == Comparer<A>.Default;
        }

        static object Make(Type open, params Type[] args) => Activator.CreateInstance(open.MakeGenericType(args));

        /// <summary>The program's types, described once each.</summary>
        public sealed class Table
        {
            public readonly List<T> all = new List<T>();
            readonly Dictionary<Type, T> of = new Dictionary<Type, T>();

            public T Of(Type t)
            {
                if (of.TryGetValue(t, out var d)) return d;
                d = new T { type = t, index = all.Count };
                of[t] = d; all.Add(d);
                try { Describe(d, t); } catch { of.Remove(t); throw; }   // (a type it cannot carry is refused at every use, not only the first)
                return d;
            }

            void Describe(T d, Type t)
            {
                if (IsPlain(t)) { d.kind = K.Blit; d.raw = (Raw)Make(typeof(Raw<>), t); d.layout = LayoutOf(t, d.raw); }
                else if (t == typeof(string)) d.kind = K.Text;
                else if (t == typeof(StringBuilder)) d.kind = K.Builder;
                else if (t.IsArray && t.GetArrayRank() == 2 && t.GetElementType().IsPrimitive) { d.kind = K.Grid; d.elem = Of(t.GetElementType()); }
                else if (t.IsArray) { if (t.GetArrayRank() != 1) throw new NotSupportedException("array of rank " + t.GetArrayRank() + ": " + t); d.kind = K.Array; d.elem = Of(t.GetElementType()); }
                else if (typeof(Delegate).IsAssignableFrom(t) || typeof(UnityEngine.Object).IsAssignableFrom(t)) d.kind = K.NullOnly;
                else if (t.IsGenericType && Known(t.GetGenericTypeDefinition(), out var k))
                {
                    d.kind = k;
                    var a = t.GetGenericArguments();
                    d.elem = Of(a[0]);
                    if (k == K.Dict || k == K.Sorted) { d.val = Of(a[1]); d.pairs = (Pairs)Make(k == K.Dict ? typeof(Pairs<,>) : typeof(SortedPairs<,>), a); }
                }
                else if (t == typeof(object) || t.IsInterface) { d.kind = K.Class; d.fields = new FieldInfo[0]; d.fieldTypes = new T[0]; }
                else if (t.Namespace != null && t.Namespace.StartsWith("System") && !t.FullName.StartsWith("System.ValueTuple") && !t.FullName.StartsWith("System.Tuple") && !t.FullName.StartsWith("System.Nullable") && !t.FullName.StartsWith("System.Collections.Generic.KeyValuePair"))
                    throw new NotSupportedException("a type this file does not carry: " + t);
                else
                {
                    d.kind = t.IsValueType ? K.Struct : K.Class;
                    d.fields = FieldsOf(t);
                    d.fieldTypes = new T[d.fields.Length];
                    for (int i = 0; i < d.fields.Length; i++) d.fieldTypes[i] = Of(d.fields[i].FieldType);
                }
                if (d.kind != K.NullOnly && !t.IsByRef) d.coll = (Coll)Make(typeof(Coll<>), t);
            }

            static bool Known(Type g, out K k)
            {
                k = K.Class;
                if (g == typeof(List<>)) k = K.List;
                else if (g == typeof(HashSet<>)) k = K.HashSet;
                else if (g == typeof(Dictionary<,>)) k = K.Dict;
                else if (g == typeof(SortedDictionary<,>)) k = K.Sorted;
                else if (g == typeof(Queue<>)) k = K.Queue;
                else if (g == typeof(Stack<>)) k = K.Stack;
                else return false;
                return true;
            }

            /// <summary>One line a type: what a reader must find the same.</summary>
            public string Line(T d)
            {
                var sb = new StringBuilder();
                sb.Append((int)d.kind).Append(' ').Append(Name(d.type));
                if (d.kind == K.Blit) sb.Append(" [").Append(d.layout).Append(']');
                if (d.fields != null) for (int i = 0; i < d.fields.Length; i++) sb.Append(" | ").Append(d.fields[i].Name).Append(':').Append(d.fieldTypes[i].index);
                return sb.ToString();
            }
        }

        /// <summary>The size, and where each field's first byte lies (a ValueTuple's order is the runtime's to choose).</summary>
        static string LayoutOf(Type t, Raw raw)
        {
            var sb = new StringBuilder(raw.size.ToString());
            if (t.IsPrimitive || t.IsEnum || (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(Nullable<>))) return sb.ToString();
            foreach (var f in FieldsOf(t))
            {
                object box = Activator.CreateInstance(t);
                f.SetValue(box, Filled(f.FieldType));
                var b = raw.Bytes(box);
                int at = 0; while (at < b.Length && b[at] == 0) at++;
                sb.Append(' ').Append(f.Name).Append('@').Append(at);
            }
            return sb.ToString();
        }
        static object Filled(Type t)
        {
            if (t == typeof(bool)) return true;
            if (t == typeof(char)) return (char)0x0101;
            if (t == typeof(float)) return BitConverter.ToSingle(BitConverter.GetBytes(0x01010101), 0);
            if (t == typeof(double)) return BitConverter.Int64BitsToDouble(0x0101010101010101L);
            if (t.IsEnum) return Enum.ToObject(t, Filled(Enum.GetUnderlyingType(t)));
            if (t.IsPrimitive) return Convert.ChangeType(1, t);
            object box = Activator.CreateInstance(t);
            foreach (var f in FieldsOf(t)) f.SetValue(box, Filled(f.FieldType));
            return box;
        }

        // ---- type names, without assembly versions ----
        public static string Name(Type t)
        {
            if (t.IsArray) return Name(t.GetElementType()) + (t.GetArrayRank() == 2 ? "[,]" : "[]");
            if (!t.IsGenericType) return t.FullName;
            var sb = new StringBuilder(t.GetGenericTypeDefinition().FullName).Append('<');
            var a = t.GetGenericArguments();
            for (int i = 0; i < a.Length; i++) { if (i > 0) sb.Append(','); sb.Append(Name(a[i])); }
            return sb.Append('>').ToString();
        }
        static readonly Assembly[] homes = { typeof(CityMap).Assembly, typeof(object).Assembly, typeof(HashSet<int>).Assembly, typeof(Queue<int>).Assembly, typeof(SortedDictionary<int, int>).Assembly, typeof(Vector2).Assembly };
        public static Type Find(string name)
        {
            int at = 0; var t = Find(name, ref at);
            if (at != name.Length) throw new FormatException("type name " + name);
            return t;
        }
        static Type Find(string s, ref int at)
        {
            int from = at;
            while (at < s.Length && s[at] != '<' && s[at] != '>' && s[at] != ',' && s[at] != '[') at++;
            string n = s.Substring(from, at - from);
            Type t = null;
            foreach (var a in homes) { t = a.GetType(n); if (t != null) break; }
            if (t == null) throw new TypeLoadException("no type " + n + " in this program");
            if (at < s.Length && s[at] == '<')
            {
                var args = new List<Type>();
                do { at++; args.Add(Find(s, ref at)); } while (at < s.Length && s[at] == ',');
                if (at >= s.Length || s[at] != '>') throw new FormatException("type name " + s);
                at++;
                t = t.MakeGenericType(args.ToArray());
            }
            while (at + 1 < s.Length && s[at] == '[')
            {
                if (s[at + 1] == ']') { at += 2; t = t.MakeArrayType(); }
                else if (at + 2 < s.Length && s[at + 1] == ',' && s[at + 2] == ']') { at += 3; t = t.MakeArrayType(2); }
                else throw new FormatException("type name " + s);
            }
            return t;
        }

        // ---- the roots: where the state hangs ----
        /// <summary>One field: S a static, M the map's, E W F one of every road, water, footprint (a column).</summary>
        public sealed class Root
        {
            public char kind; public FieldInfo f;
            public string Name => kind + " " + (kind == 'S' ? CityStateFormat.Name(f.DeclaringType) + "." : "") + f.Name;
            public Array Items(CityMap map) => kind == 'E' ? map.edges : kind == 'W' ? map.waters : kind == 'F' ? map.footprints : (Array)null;
            public object Target(CityMap map) => kind == 'M' ? map : null;
        }

        /// <summary>Clocks: what a load took. Not kept, not compared (a value read from a file would be another day's).</summary>
        public static readonly HashSet<string> Clocks = new HashSet<string>
        {
            "S PSXRacing.City.CityElevation.<LastSolvePhases>k__BackingField", "S PSXRacing.City.CityElevation.<SeatPrepMs>k__BackingField",
            "S PSXRacing.City.CityElevation.<VSmoothMs>k__BackingField", "S PSXRacing.City.CityMap.<LastParseMs>k__BackingField",
            "S PSXRacing.City.CityMap.<LastSolveMs>k__BackingField", "S PSXRacing.City.CityMeshes+LotEntStats.ms",
            "S PSXRacing.City.CityMeshes.<LastUnionMs>k__BackingField", "S PSXRacing.City.CityMeshes.BuildMs", "S PSXRacing.City.CityMeshes.BuildMsAgain",
            "S PSXRacing.City.CityMeshes.BuildMsFind", "S PSXRacing.City.CityMeshes.MaMs", "S PSXRacing.City.CityMeshes.SlMs", "S PSXRacing.City.CityMeshes.SjMs",
            "S PSXRacing.City.CityMeshes.sectionMissTicks", "S PSXRacing.City.CityMeshes.DividerGateMsTotal", "S PSXRacing.City.CityMeshes.DividerPlanMsTotal",
            "S PSXRacing.City.CityMeshes.divColdGcs", "S PSXRacing.City.CityMeshes.divGateMs", "S PSXRacing.City.CityMeshes.divSect",
            "S PSXRacing.City.DeckPairs.<LastBuildMs>k__BackingField", "S PSXRacing.City.DeckPairs.<LastCompleteMs>k__BackingField",
            "S PSXRacing.City.LineModel.BuildEasesMs", "S PSXRacing.City.LineModel.GoreBuildMs", "S PSXRacing.City.LineModel.PartJoinsMs",
            "S PSXRacing.City.LineModel.PartMeetingsMs", "S PSXRacing.City.LineModel.PartRefugesMs", "S PSXRacing.City.LineModel.PartSplitsMs",
            "S PSXRacing.City.LineModel.PartTwinsMs", "S PSXRacing.City.LineModel.RefugeBuildMs", "S PSXRacing.City.LineModel.RefugePlanMs",
            "S PSXRacing.City.LineModel.RefugeTicks",
        };
        /// <summary>Texts and tallies with a clock's reading written into them: kept (they say what was done), not compared.</summary>
        public static readonly HashSet<string> Reports = new HashSet<string>
        {
            "S PSXRacing.City.CityElevation.<VSmoothReport>k__BackingField", "S PSXRacing.City.CityElevation.<VcurveReport>k__BackingField",
            "S PSXRacing.City.CityElevation.JlReport", "S PSXRacing.City.CityMeshes.<LastUnionReport>k__BackingField", "S PSXRacing.City.CityMeshes.MarkStats",
            "S PSXRacing.City.CityMeshes.divCacheReport", "S PSXRacing.City.CityMeshes.divReportT",
            "S PSXRacing.City.CityMeshes.divCacheGate", "S PSXRacing.City.CityMeshes.divGateT", "S PSXRacing.City.CityMeshes.DividerGateDeckLapKm",   // (the planning gate's text: made when an audit or the editor's log reads it)
            "S PSXRacing.City.CityMeshes.LowRiseReportText",
            "S PSXRacing.City.CityStations.<LastReport>k__BackingField", "S PSXRacing.City.DeckPairs.<LastReport>k__BackingField", "S PSXRacing.City.LineModel.mergeReport",
        };
        /// <summary>Never the file's: the map's own handle (null until its first load is over).</summary>
        static readonly HashSet<string> NotState = new HashSet<string> { "S PSXRacing.City.CityMap.loaded", "S PSXRacing.City.CityMap.loading" };

        /// <summary>Every field the city's state hangs on, in one fixed order. Not in it: what the compiler makes for
        /// itself (kept lambdas), delegates, Unity's own objects, this file's classes, clocks.</summary>
        public static List<Root> Roots()
        {
            var l = new List<Root>();
            foreach (var t in typeof(CityMap).Assembly.GetTypes())
            {
                if (t.Namespace != "PSXRacing.City" || t.ContainsGenericParameters) continue;
                if (t.FullName.IndexOf('<') >= 0 || t.FullName.StartsWith("PSXRacing.City.CityState") || t.FullName.StartsWith("PSXRacing.City.CityHeights")) continue;
                foreach (var f in t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (f.IsLiteral || typeof(Delegate).IsAssignableFrom(f.FieldType) || typeof(UnityEngine.Object).IsAssignableFrom(f.FieldType)) continue;
                    if (f.Name.StartsWith("<>")) continue;
                    Add(l, 'S', f);
                }
            }
            foreach (var f in FieldsOf(typeof(CityMap))) Add(l, 'M', f);
            foreach (var f in FieldsOf(typeof(CityMap.Edge))) Add(l, 'E', f);
            foreach (var f in FieldsOf(typeof(CityMap.Water))) Add(l, 'W', f);
            foreach (var f in FieldsOf(typeof(CityMap.Footprint))) Add(l, 'F', f);
            l.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            return l;
        }
        static void Add(List<Root> l, char kind, FieldInfo f)
        {
            var r = new Root { kind = kind, f = f };
            if (!NotState.Contains(r.Name) && !Clocks.Contains(r.Name)) l.Add(r);
        }
        public static Type TypeOf(char kind) => kind == 'M' ? typeof(CityMap) : kind == 'E' ? typeof(CityMap.Edge) : kind == 'W' ? typeof(CityMap.Water) : typeof(CityMap.Footprint);

        // ---- reading ----
        public const byte RefNull = 0, RefBack = 1, RefNew = 2, RefMap = 3, RefEdge = 4, RefWater = 5, RefFoot = 6, RefField = 7;

        /// <summary>The file's body read into objects, a root at a time (<see cref="Next"/>), then put into the city at once
        /// (<see cref="Apply"/>).</summary>
        public sealed class Reader
        {
            readonly byte[] b; int p;
            readonly CityMap map;
            readonly List<T> types = new List<T>();
            readonly List<object> objs = new List<object>(1 << 18);
            readonly string[] texts;
            readonly List<Action> apply = new List<Action>();
            public readonly int roots;
            public int done;
            /// <summary>For the check: each root and its state's hash as the bake saw it.</summary>
            public readonly List<(Root r, ulong hash)> read = new List<(Root, ulong)>();
            public int Unknown;

            public Reader(byte[] body, CityMap map)
            {
                b = body; this.map = map;
                texts = new string[I()];
                for (int i = 0; i < texts.Length; i++) { int n = I(); texts[i] = Encoding.UTF8.GetString(b, p, n); p += n; }
                // the types: described again from this program's own, and every line the same
                int nt = I();
                var lines = new string[nt];
                for (int i = 0; i < nt; i++) lines[i] = texts[I()];
                var table = new Table();
                for (int i = 0; i < nt; i++)
                {
                    string ln = lines[i]; int sp = ln.IndexOf(' '), e = ln.IndexOf(" [", sp + 1, StringComparison.Ordinal), e2 = ln.IndexOf(" | ", sp + 1, StringComparison.Ordinal);
                    int end = e >= 0 && (e2 < 0 || e < e2) ? e : e2 >= 0 ? e2 : ln.Length;
                    var d = table.Of(Find(ln.Substring(sp + 1, end - sp - 1)));
                    if (d.index != i || i >= table.all.Count) throw new FormatException("type " + i + " " + ln + ": described in another order here");
                    string mine = table.Line(d);
                    if (mine != ln) throw new FormatException("type differs: file '" + Short(ln) + "', this program '" + Short(mine) + "'");
                    types.Add(d);
                }
                roots = I();
            }
            static string Short(string s) => s.Length > 200 ? s.Substring(0, 200) + "..." : s;

            int I() { int v = MemoryMarshal.Read<int>(new ReadOnlySpan<byte>(b, p, 4)); p += 4; return v; }

            /// <summary>Read the next root; false when there is none left.</summary>
            public bool Next()
            {
                if (done >= roots) return false;
                done++;
                char kind = (char)b[p++];
                string owner = texts[I()], field = texts[I()];
                var t = types[I()];
                ulong hash = MemoryMarshal.Read<ulong>(new ReadOnlySpan<byte>(b, p, 8)); p += 8;
                var ot = kind == 'S' ? Find(owner) : TypeOf(kind);
                FieldInfo f = null;
                foreach (var q in kind == 'S' ? ot.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) : FieldsOf(ot)) if (q.Name == field) { f = q; break; }
                // a static only the editor has (#if UNITY_EDITOR) is read past; nothing in this program can ask for it
                if (f == null && kind != 'S') throw new FormatException("no field " + field + " on " + ot.Name);
                if (f != null && f.FieldType != t.type) throw new FormatException(field + " is a " + f.FieldType + " here, a " + t.type + " in the file");
                if (f != null) read.Add((new Root { kind = kind, f = f }, hash)); else Unknown++;
                if (kind == 'E' || kind == 'W' || kind == 'F')
                {
                    var items = new Root { kind = kind, f = f }.Items(map);
                    var a = Elements(t, I());
                    if (a.Length != items.Length) throw new FormatException(field + ": " + a.Length + " in the file, " + items.Length + " in the map");
                    apply.Add(() => { for (int i = 0; i < a.Length; i++) f.SetValue(items.GetValue(i), a.GetValue(i)); });
                    return true;
                }
                object target = kind == 'M' ? map : null;
                if (f != null && f.IsInitOnly && !t.type.IsValueType)
                {
                    // a readonly field keeps its object: the file's content goes into that one
                    var own = f.GetValue(target);
                    byte tag = b[p];
                    if ((own == null) != (tag == RefNull)) throw new FormatException(field + " is readonly and " + (own == null ? "null here" : "null in the file"));
                    into = own;
                    var v0 = Ref(t);
                    into = null;
                    if (!ReferenceEquals(v0, own)) throw new FormatException(field + " is readonly and the file has another object for it");
                    return true;
                }
                if (f != null && f.IsInitOnly) throw new FormatException(field + " is a readonly value");
                var v = Value(t);
                if (f != null) apply.Add(() => f.SetValue(target, v));
                return true;
            }

            /// <summary>Everything read goes into the city (main thread; nothing here can fail halfway but the runtime itself).</summary>
            public void Apply() { foreach (var a in apply) a(); }

            object into;

            object Value(T t)
            {
                if (t.kind == K.Blit) { var o = t.raw.One(b, p); p += t.raw.size; return o; }
                if (t.kind == K.Struct)
                {
                    object box = Activator.CreateInstance(t.type);
                    for (int i = 0; i < t.fields.Length; i++) t.fields[i].SetValue(box, Value(t.fieldTypes[i]));
                    return box;
                }
                return Ref(t);
            }

            Array Elements(T e, int n)
            {
                if (n < 0 || n > b.Length) throw new FormatException("a length of " + n);
                if (e.kind == K.Blit) { var a = e.raw.New(n); long len = (long)n * e.raw.size; if (p + len > b.Length) throw new EndOfStreamException(); e.raw.Read(a, b, p); p += (int)len; return a; }
                if (e.kind == K.NullOnly) { for (int i = 0; i < n; i++) if (b[p++] != RefNull) throw new FormatException("an object of Unity's or a delegate"); return Array.CreateInstance(e.type, n); }
                var arr = e.coll.NewArray(n);
                ElementsInto(e, arr);
                return arr;
            }
            void ElementsInto(T e, Array arr)
            {
                if (e.kind == K.Blit) { e.raw.Read(arr, b, p); p += arr.Length * e.raw.size; }
                else if (arr is object[] oa) for (int i = 0; i < oa.Length; i++) oa[i] = Ref(e);
                else for (int i = 0; i < arr.Length; i++) arr.SetValue(Value(e), i);
            }

            object Ref(T stat)
            {
                byte tag = b[p++];
                switch (tag)
                {
                    case RefNull: return null;
                    case RefBack: return objs[I()];
                    case RefMap: return map;
                    case RefEdge: return map.edges[I()];
                    case RefWater: return map.waters[I()];
                    case RefFoot: return map.footprints[I()];
                    case RefField:
                    {
                        // an object the city had before: a field of a road, a water, a footprint or the map that the file does not change
                        char k = (char)b[p++]; int i = I(); string fn = texts[I()];
                        foreach (var q in FieldsOf(TypeOf(k)))
                            if (q.Name == fn) return q.GetValue(k == 'M' ? map : k == 'E' ? map.edges[i] : k == 'W' ? map.waters[i] : (object)map.footprints[i]);
                        throw new FormatException("no field " + fn);
                    }
                    case RefNew: break;
                    default: throw new FormatException("tag " + tag);
                }
                var t = types[I()];
                var own = into; into = null;
                if (own != null && own.GetType() != t.type) throw new FormatException("a readonly " + own.GetType() + ", in the file " + t.type);
                int id = objs.Count; objs.Add(null);
                switch (t.kind)
                {
                    case K.Text: { var s = texts[I()]; objs[id] = s; return s; }
                    case K.Builder:
                    {
                        string s = texts[I()];
                        if (own == null) { var sb = new StringBuilder(s); objs[id] = sb; return sb; }
                        objs[id] = own; apply.Add(() => { var sb = (StringBuilder)own; sb.Length = 0; sb.Append(s); }); return own;
                    }
                    case K.Array:
                    {
                        int n = I();
                        if (n < 0 || n > b.Length) throw new FormatException("a length of " + n);
                        var a = Array.CreateInstance(t.elem.type, n);
                        if (own != null && ((Array)own).Length != n) throw new FormatException("a readonly array of " + ((Array)own).Length + ", in the file " + n);
                        objs[id] = own ?? a;
                        ElementsInto(t.elem, a);
                        if (own != null) apply.Add(() => Array.Copy(a, (Array)own, n));
                        return own ?? a;
                    }
                    case K.Grid:
                    {
                        int n0 = I(), n1 = I(), len = checked(n0 * n1 * t.elem.raw.size);
                        if (own != null) throw new FormatException("a readonly grid");
                        var a = Array.CreateInstance(t.elem.type, n0, n1);
                        objs[id] = a; Buffer.BlockCopy(b, p, a, 0, len); p += len;
                        return a;
                    }
                    case K.List: case K.HashSet: case K.Queue: case K.Stack:
                    {
                        int n = I();
                        var c = own ?? t.elem.coll.New(t.kind, n);
                        objs[id] = c;
                        var a = Elements(t.elem, n);
                        // (a set hashes its elements: filled last, once every object in it is whole)
                        if (own == null && t.kind != K.HashSet) t.elem.coll.Fill(t.kind, c, a); else apply.Add(() => t.elem.coll.Fill(t.kind, c, a));
                        return c;
                    }
                    case K.Dict: case K.Sorted:
                    {
                        int n = I();
                        var c = own ?? t.pairs.New(n);
                        objs[id] = c;
                        var k = Elements(t.elem, n); var v = Elements(t.val, n);
                        apply.Add(() => t.pairs.Fill(c, k, v));
                        return c;
                    }
                    case K.Class:
                    {
                        var o = own ?? FormatterServices.GetUninitializedObject(t.type);
                        objs[id] = o;
                        if (own == null) { for (int i = 0; i < t.fields.Length; i++) t.fields[i].SetValue(o, Value(t.fieldTypes[i])); return o; }
                        var vals = new object[t.fields.Length];
                        for (int i = 0; i < vals.Length; i++) vals[i] = Value(t.fieldTypes[i]);
                        apply.Add(() => { for (int i = 0; i < vals.Length; i++) t.fields[i].SetValue(own, vals[i]); });
                        return own;
                    }
                    default: throw new FormatException("a new " + t.kind);
                }
            }
        }
    }
}
