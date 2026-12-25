using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// ONE NUMBER FOR EVERYTHING A FIELD OF THE CITY HOLDS (loadheights, 2026-12-24): every value in it by its bits, and
    /// which objects in it are the same one. Two loads with the same number for every root of
    /// <see cref="CityStateFormat.Roots"/> are the same city to every reader. Slow (seconds): for the bake, the proof and
    /// PSX_ROADHEIGHTS=check, never in a normal load.
    ///
    /// Left out by kind: Unity's objects and delegates (that one is there, not which).
    /// </summary>
    public sealed class CityStateHash
    {
        const ulong Fnv0 = 14695981039346656037UL, FnvP = 1099511628211UL;

        sealed class RefEq : IEqualityComparer<object>
        {
            bool IEqualityComparer<object>.Equals(object a, object b) => ReferenceEquals(a, b);
            int IEqualityComparer<object>.GetHashCode(object o) => RuntimeHelpers.GetHashCode(o);
        }
        public static IEqualityComparer<object> ByReference { get; } = new RefEq();

        readonly CityMap map;
        readonly Dictionary<object, long> known = new Dictionary<object, long>(ByReference);
        Dictionary<object, int> seen;
        ulong h; long n;

        public CityStateHash(CityMap map)
        {
            this.map = map;
            if (map == null) return;
            known[map] = 0;
            foreach (var e in map.edges) known[e] = 1000000 + e.index;
            if (map.waters != null) for (int i = 0; i < map.waters.Length; i++) known[map.waters[i]] = 2000000 + i;
            if (map.footprints != null) for (int i = 0; i < map.footprints.Length; i++) known[map.footprints[i]] = 3000000 + i;
        }

        /// <summary>The hash of a root's whole state, and how many values it held.</summary>
        public ulong Of(CityStateFormat.Root r, out long values)
        {
            h = Fnv0; n = 0; seen = new Dictionary<object, int>(ByReference);
            var items = r.Items(map);
            if (items != null) foreach (var it in items) Add(r.f.GetValue(it), 1);
            else if (r.kind == 'S' || r.kind == 'M') Add(r.f.GetValue(r.Target(map)), 1);
            values = n;
            return h;
        }

        void Mix(ulong v) { unchecked { h = (h ^ v) * FnvP; h ^= h >> 29; } }

        void Add(object o, int depth)
        {
            if (o == null) { Mix(0x9E37UL); return; }
            var t = o.GetType();
            if (t.IsPrimitive || t.IsEnum) { Prim(o, t); n++; return; }
            if (o is string s) { Mix((ulong)s.Length); foreach (char c in s) Mix(c); n++; return; }
            if (o is StringBuilder sb) { Add(sb.ToString(), depth); return; }
            if (o is Delegate) { Mix(0xDE1EUL); return; }
            if (o is Type ty) { Add(ty.FullName, depth); return; }
            if (o is UnityEngine.Object) { Mix(0x0B9EC7UL); return; }
            if (!t.IsValueType)
            {
                if (known.TryGetValue(o, out long al)) { Mix(0xA11A5UL); Mix((ulong)al); return; }
                if (seen.TryGetValue(o, out int id)) { Mix(0x5EE7UL); Mix((ulong)id); return; }
                seen[o] = seen.Count;
            }
            if (depth > 200) { Mix(0xDEE9UL); return; }
            if (o is Array arr) { Arr(arr, t.GetElementType(), depth); return; }
            if (o is IDictionary dict)
            {
                Mix((ulong)dict.Count); n++;
                var e = dict.GetEnumerator();
                while (e.MoveNext()) { Add(e.Key, depth + 1); Add(e.Value, depth + 1); }
                return;
            }
            if (o is ICollection || (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(HashSet<>)))
            {
                int c = 0;
                foreach (var x in (IEnumerable)o) { Add(x, depth + 1); c++; }
                Mix((ulong)c); return;
            }
            if (t.Namespace != null && t.Namespace.StartsWith("System") && !t.FullName.StartsWith("System.ValueTuple") && !t.FullName.StartsWith("System.Tuple") && !t.FullName.StartsWith("System.Collections.Generic.KeyValuePair")) { Add("opaque " + t.Name, depth); return; }
            foreach (var f in Fields(t)) Add(f.GetValue(o), depth + 1);
        }

        static readonly Dictionary<Type, FieldInfo[]> fields = new Dictionary<Type, FieldInfo[]>();
        static FieldInfo[] Fields(Type t) => fields.TryGetValue(t, out var f) ? f : fields[t] = CityStateFormat.FieldsOf(t);

        void Prim(object o, Type t)
        {
            if (t == typeof(float)) Mix((uint)BitConverter.SingleToInt32Bits((float)o));
            else if (t == typeof(double)) Mix((ulong)BitConverter.DoubleToInt64Bits((double)o));
            else if (t == typeof(bool)) Mix((bool)o ? 1UL : 2UL);
            else if (t == typeof(char)) Mix((char)o);
            else if (t == typeof(ulong)) Mix((ulong)o);
            else if (t == typeof(IntPtr) || t == typeof(UIntPtr)) Mix(3);
            else Mix(unchecked((ulong)Convert.ToInt64(o)));
        }

        void Arr(Array a, Type et, int depth)
        {
            Mix((ulong)a.Length);
            if (a.Rank == 1 && (et == typeof(float) || et == typeof(int) || et == typeof(byte)))
            {
                n += a.Length;
                var b = new byte[Buffer.ByteLength(a)];
                Buffer.BlockCopy(a, 0, b, 0, b.Length);
                int i = 0;
                for (; i + 8 <= b.Length; i += 8) Mix(BitConverter.ToUInt64(b, i));
                for (; i < b.Length; i++) Mix(b[i]);
                return;
            }
            if (a is bool[] bl) { n += bl.Length; foreach (bool v in bl) Mix(v ? 1UL : 2UL); return; }
            if (a is Vector2[] v2) { n += v2.Length * 2; foreach (var v in v2) { Mix((uint)BitConverter.SingleToInt32Bits(v.x)); Mix((uint)BitConverter.SingleToInt32Bits(v.y)); } return; }
            foreach (var x in a) Add(x, depth + 1);
        }

        /// <summary>Every root's line, "name TAB hash TAB values", in the roots' order.</summary>
        public static List<string> Dump(CityMap map)
        {
            var w = new CityStateHash(map);
            var l = new List<string>();
            foreach (var r in CityStateFormat.Roots()) { ulong v = w.Of(r, out long c); l.Add(r.Name + "\t" + v.ToString("x16") + "\t" + c); }
            return l;
        }
    }
}
