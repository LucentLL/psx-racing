// CITYSIM: any object with everything it holds, as bytes and back (field by field, one copy of a shared object). Used to hand built
// tiles from the worker processes to the one that judges them. Both ends run the same assemblies.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;

namespace CitySim
{
    sealed class RefEq : IEqualityComparer<object> { bool IEqualityComparer<object>.Equals(object a, object b) => ReferenceEquals(a, b); int IEqualityComparer<object>.GetHashCode(object o) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o); }

    static class Graph
    {
        static readonly Dictionary<Type, FieldInfo[]> fields = new Dictionary<Type, FieldInfo[]>();
        static readonly Dictionary<Type, bool> flat = new Dictionary<Type, bool>();
        static FieldInfo[] Fields(Type t)
        {
            if (fields.TryGetValue(t, out var f)) return f; var l = new List<FieldInfo>();
            for (var b = t; b != null && b != typeof(object); b = b.BaseType) l.AddRange(b.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).OrderBy(x => x.MetadataToken));
            return fields[t] = l.ToArray();
        }
        /// <summary>A value with no references in it whose bytes are its fields: an array of them is copied whole.</summary>
        static bool Flat(Type t)
        {
            if (flat.TryGetValue(t, out bool b)) return b;
            // (Color32 lays its four bytes over one int: whole copies are right for it too)
            b = t.IsPrimitive ? t != typeof(bool) && t != typeof(char) && t != typeof(IntPtr) && t != typeof(UIntPtr) : t.FullName == "UnityEngine.Color32" || (t.IsValueType && !t.IsEnum && !t.IsGenericType && t.IsLayoutSequential && Fields(t).Length > 0 && Fields(t).All(f => Flat(f.FieldType)));
            return flat[t] = b;
        }
        static int SizeOf(Type t) => Marshal.SizeOf(t);

        public sealed class Writer
        {
            readonly BinaryWriter w; readonly Dictionary<object, int> seen = new Dictionary<object, int>(new RefEq()); readonly Dictionary<Type, int> types = new Dictionary<Type, int>();
            public Writer(BinaryWriter w) { this.w = w; }
            /// <summary>One object: the table of shared objects starts again (types are kept for the stream).</summary>
            public void Put(object o) { seen.Clear(); Ref(o); }
            void Type_(Type t) { if (types.TryGetValue(t, out int i)) { w.Write(i); return; } i = types.Count + 1; types[t] = i; w.Write(-i); w.Write(t.AssemblyQualifiedName); }
            void Ref(object o)
            {
                if (o == null) { w.Write((byte)0); return; }
                if (!o.GetType().IsValueType) { if (seen.TryGetValue(o, out int id)) { w.Write((byte)1); w.Write(id); return; } seen[o] = seen.Count; }
                var t = o.GetType();
                if (typeof(Delegate).IsAssignableFrom(t) || typeof(MemberInfo).IsAssignableFrom(t) || t.IsPointer || typeof(System.Threading.Thread).IsAssignableFrom(t)) throw new NotSupportedException("citysim: a " + t + " cannot be handed to another process");
                w.Write((byte)2); Type_(t); if (o is string s) { w.Write(s); return; }
                if (o is Array a) { Arr(a, t.GetElementType()); return; }
                Body(o, t);
            }
            void Arr(Array a, Type e)
            {
                if (a.Rank != 1) throw new NotSupportedException("citysim: arrays of several dimensions"); w.Write(a.Length); if (a.Length == 0) return;
                if (Flat(e)) { var b = new byte[a.Length * SizeOf(e)]; var h = GCHandle.Alloc(a, GCHandleType.Pinned); try { Marshal.Copy(h.AddrOfPinnedObject(), b, 0, b.Length); } finally { h.Free(); } w.Write(b); return; }
                for (int i = 0; i < a.Length; i++) Val(a.GetValue(i), e);
            }
            void Body(object o, Type t) { if (t.IsPrimitive || t.IsEnum) { Prim(o, t); return; } foreach (var f in Fields(t)) Val(f.GetValue(o), f.FieldType); }
            void Val(object v, Type t) { if (!t.IsValueType) Ref(v); else if (Nullable.GetUnderlyingType(t) is Type u) { w.Write(v != null); if (v != null) Body(v, u); } else Body(v, t); }
            void Prim(object o, Type t)
            {
                if (t.IsEnum) { t = Enum.GetUnderlyingType(t); o = Convert.ChangeType(o, t); }
                switch (Type.GetTypeCode(t))
                {
                    case TypeCode.Boolean: w.Write((bool)o); break; case TypeCode.Char: w.Write((ushort)(char)o); break; case TypeCode.Byte: w.Write((byte)o); break; case TypeCode.SByte: w.Write((sbyte)o); break;
                    case TypeCode.Int16: w.Write((short)o); break; case TypeCode.UInt16: w.Write((ushort)o); break; case TypeCode.Int32: w.Write((int)o); break; case TypeCode.UInt32: w.Write((uint)o); break;
                    case TypeCode.Int64: w.Write((long)o); break; case TypeCode.UInt64: w.Write((ulong)o); break; case TypeCode.Single: w.Write((float)o); break; case TypeCode.Double: w.Write((double)o); break;
                    default: throw new NotSupportedException("citysim: a field of " + t);
                }
            }
        }

        public sealed class Reader
        {
            readonly BinaryReader r; readonly List<object> seen = new List<object>(); readonly List<Type> types = new List<Type> { null };
            public Reader(BinaryReader r) { this.r = r; }
            public object Get() { seen.Clear(); return Ref(); }
            Type Type_() { int i = r.ReadInt32(); if (i > 0) return types[i]; var t = Type.GetType(r.ReadString(), true); types.Add(t); return t; }
            object Ref()
            {
                byte k = r.ReadByte(); if (k == 0) return null; if (k == 1) return seen[r.ReadInt32()]; if (k != 2) throw new InvalidDataException("citysim: a tile's bytes are broken");
                var t = Type_(); int at = seen.Count; bool val = t.IsValueType; if (!val) seen.Add(null);
                if (t == typeof(string)) return seen[at] = r.ReadString();
                if (t.IsArray) return Arr(t.GetElementType(), at);
                if (t.IsPrimitive || t.IsEnum) return Prim(t);
                var o = FormatterServices.GetUninitializedObject(t); if (!val) seen[at] = o; Body(o, t); return o;
            }
            Array Arr(Type e, int at)
            {
                int n = r.ReadInt32(); var a = Array.CreateInstance(e, n); seen[at] = a; if (n == 0) return a;
                if (Flat(e)) { int len = n * SizeOf(e); var b = r.ReadBytes(len); if (b.Length != len) throw new EndOfStreamException(); var h = GCHandle.Alloc(a, GCHandleType.Pinned); try { Marshal.Copy(b, 0, h.AddrOfPinnedObject(), len); } finally { h.Free(); } return a; }
                for (int i = 0; i < n; i++) a.SetValue(Val(e), i); return a;
            }
            void Body(object o, Type t) { foreach (var f in Fields(t)) f.SetValue(o, Val(f.FieldType)); }
            object Val(Type t)
            {
                if (!t.IsValueType) return Ref(); if (Nullable.GetUnderlyingType(t) is Type u) return r.ReadBoolean() ? Val(u) : null;
                if (t.IsPrimitive || t.IsEnum) return Prim(t); var o = FormatterServices.GetUninitializedObject(t); Body(o, t); return o;
            }
            object Prim(Type t)
            {
                var u = t.IsEnum ? Enum.GetUnderlyingType(t) : t; object v;
                switch (Type.GetTypeCode(u))
                {
                    case TypeCode.Boolean: v = r.ReadBoolean(); break; case TypeCode.Char: v = (char)r.ReadUInt16(); break; case TypeCode.Byte: v = r.ReadByte(); break; case TypeCode.SByte: v = r.ReadSByte(); break;
                    case TypeCode.Int16: v = r.ReadInt16(); break; case TypeCode.UInt16: v = r.ReadUInt16(); break; case TypeCode.Int32: v = r.ReadInt32(); break; case TypeCode.UInt32: v = r.ReadUInt32(); break;
                    case TypeCode.Int64: v = r.ReadInt64(); break; case TypeCode.UInt64: v = r.ReadUInt64(); break; case TypeCode.Single: v = r.ReadSingle(); break; case TypeCode.Double: v = r.ReadDouble(); break;
                    default: throw new NotSupportedException("citysim: a field of " + u);
                }
                return t.IsEnum ? Enum.ToObject(t, v) : v;
            }
        }
    }
}
