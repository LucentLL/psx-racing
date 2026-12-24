using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;
using PSXRacing.City;
using K = PSXRacing.City.CityStateFormat.K;
using T = PSXRacing.City.CityStateFormat.T;
using Root = PSXRacing.City.CityStateFormat.Root;

namespace PSXRacing.EditorTools
{
    /// <summary>The writing half of <see cref="CityStateFormat"/> (loadheights, 2026-12-24): what a set of roots holds, as
    /// the bytes CityStateFormat.Reader reads. Refuses (by <see cref="problems"/>) what a file cannot carry truly: a
    /// table with a comparer of its own, an object of Unity's, an object that something outside the set also holds.</summary>
    public sealed class CityStateWriter
    {
        readonly CityMap map;
        readonly MemoryStream ms = new MemoryStream(1 << 26);
        readonly BinaryWriter w;
        readonly CityStateFormat.Table table = new CityStateFormat.Table();
        readonly Dictionary<string, int> texts = new Dictionary<string, int>();
        readonly List<string> textList = new List<string>();
        readonly Dictionary<object, int> ids = new Dictionary<object, int>(CityStateHash.ByReference);
        readonly Dictionary<object, (byte tag, int i)> mapObj = new Dictionary<object, (byte, int)>(CityStateHash.ByReference);
        /// <summary>Objects the city had before and the file leaves alone, that it can name: a field of a road, a water, a footprint, the map.</summary>
        readonly Dictionary<object, (char k, int i, string field)> kept = new Dictionary<object, (char, int, string)>(CityStateHash.ByReference);
        readonly HashSet<object> outside;
        public readonly List<string> problems = new List<string>();
        public readonly List<string> sizes = new List<string>();
        public int keptRefs;
        string at = "";

        public CityStateWriter(CityMap map, HashSet<object> outside, HashSet<string> changed)
        {
            this.map = map; this.outside = outside;
            w = new BinaryWriter(ms, Encoding.UTF8);
            mapObj[map] = (CityStateFormat.RefMap, 0);
            for (int i = 0; i < map.edges.Length; i++) mapObj[map.edges[i]] = (CityStateFormat.RefEdge, i);
            for (int i = 0; i < map.waters.Length; i++) mapObj[map.waters[i]] = (CityStateFormat.RefWater, i);
            for (int i = 0; i < map.footprints.Length; i++) mapObj[map.footprints[i]] = (CityStateFormat.RefFoot, i);
            foreach (char k in "MEWF")
                foreach (var f in CityStateFormat.FieldsOf(CityStateFormat.TypeOf(k)))
                {
                    if (f.FieldType.IsValueType || f.FieldType == typeof(string) || changed.Contains(k + " " + f.Name)) continue;
                    var items = new Root { kind = k, f = f }.Items(map);
                    if (items == null) { var v = f.GetValue(map); if (v != null && !mapObj.ContainsKey(v)) kept[v] = (k, 0, f.Name); continue; }
                    for (int i = 0; i < items.Length; i++) { var v = f.GetValue(items.GetValue(i)); if (v != null && !kept.ContainsKey(v)) kept[v] = (k, i, f.Name); }
                }
        }

        int TextId(string s) { if (!texts.TryGetValue(s, out int i)) { texts[s] = i = textList.Count; textList.Add(s); } return i; }

        /// <summary>The whole body: readonly roots first (each keeps its own object, so it must meet that object first).</summary>
        public byte[] Write(List<Root> roots, Func<Root, ulong> hash)
        {
            var order = new List<Root>();
            foreach (var r in roots) if (r.f.IsInitOnly) order.Add(r);
            foreach (var r in roots) if (!r.f.IsInitOnly) order.Add(r);
            foreach (var r in order)
            {
                long from = ms.Length; at = r.Name;
                if (r.f.IsInitOnly && r.Items(map) == null)
                {
                    var o = r.f.GetValue(r.Target(map));
                    if (r.f.FieldType.IsValueType) problems.Add(at + ": a readonly value that changed");
                    else if (o != null && (ids.ContainsKey(o) || mapObj.ContainsKey(o) || kept.ContainsKey(o))) problems.Add(at + ": a readonly field's object is held by another root before it");
                }
                w.Write((byte)r.kind); w.Write(TextId(r.kind == 'S' ? CityStateFormat.Name(r.f.DeclaringType) : "")); w.Write(TextId(r.f.Name));
                T t;
                try { t = table.Of(r.f.FieldType); }
                catch (Exception e) { problems.Add(at + ": " + e.Message); continue; }
                w.Write(t.index); w.Write(hash(r));
                var items = r.Items(map);
                if (items != null)
                {
                    w.Write(items.Length);
                    var col = Array.CreateInstance(r.f.FieldType, items.Length);
                    for (int i = 0; i < items.Length; i++) col.SetValue(r.f.GetValue(items.GetValue(i)), i);
                    Elements(t, col);
                }
                else Value(t, r.f.GetValue(r.Target(map)));
                sizes.Add((ms.Length - from).ToString().PadLeft(10) + "  " + at);
            }
            w.Flush();
            var body = ms.ToArray();
            var head = new MemoryStream();
            var hw = new BinaryWriter(head, Encoding.UTF8);
            var tl = new List<int>();
            foreach (var t in table.all) tl.Add(TextId(table.Line(t)));
            hw.Write(textList.Count);
            foreach (var s in textList) { var b = Encoding.UTF8.GetBytes(s); hw.Write(b.Length); hw.Write(b); }
            hw.Write(tl.Count); foreach (int i in tl) hw.Write(i);
            hw.Write(order.Count);
            hw.Flush();
            head.Write(body, 0, body.Length);
            return head.ToArray();
        }

        void Problem(string s) { if (problems.Count < 200) problems.Add(at + ": " + s); }

        void Value(T t, object v)
        {
            if (t.kind == K.Blit) { w.Write(t.raw.Bytes(v)); return; }
            if (t.kind == K.Struct) { for (int i = 0; i < t.fields.Length; i++) Value(t.fieldTypes[i], t.fields[i].GetValue(v)); return; }
            Ref(v);
        }

        void Elements(T e, Array a)
        {
            if (e.kind == K.Blit) { w.Flush(); e.raw.Write(a, ms); return; }
            if (a is object[] oa) { foreach (var o in oa) Ref(o); return; }
            for (int i = 0; i < a.Length; i++) Value(e, a.GetValue(i));
        }

        void Ref(object o)
        {
            if (o == null) { w.Write(CityStateFormat.RefNull); return; }
            if (mapObj.TryGetValue(o, out var m)) { w.Write(m.tag); if (m.tag != CityStateFormat.RefMap) w.Write(m.i); return; }
            if (ids.TryGetValue(o, out int id)) { w.Write(CityStateFormat.RefBack); w.Write(id); return; }
            if (kept.TryGetValue(o, out var k)) { keptRefs++; w.Write(CityStateFormat.RefField); w.Write((byte)k.k); w.Write(k.i); w.Write(TextId(k.field)); return; }
            var ot = o.GetType();
            if (o is Delegate || o is UnityEngine.Object) { Problem("holds a " + ot.Name); w.Write(CityStateFormat.RefNull); return; }
            if (!(o is string) && outside != null && outside.Contains(o)) Problem("its " + CityStateFormat.Name(ot) + " is held outside the file too");
            var t = table.Of(ot);
            ids[o] = ids.Count;
            w.Write(CityStateFormat.RefNew); w.Write(t.index);
            switch (t.kind)
            {
                case K.Text: w.Write(TextId((string)o)); return;
                case K.Builder: w.Write(TextId(o.ToString())); return;
                case K.Array: { var a = (Array)o; w.Write(a.Length); Elements(t.elem, a); return; }
                case K.List: case K.HashSet: case K.Queue: case K.Stack:
                {
                    if (!t.elem.coll.PlainComparer(o)) Problem("a set with its own comparer");
                    var a = t.elem.coll.ToArray(t.kind, o); w.Write(a.Length); Elements(t.elem, a); return;
                }
                case K.Dict:
                {
                    if (!t.pairs.PlainComparer(o)) Problem("a table with its own comparer");
                    t.pairs.Split(o, out var ks, out var vs); w.Write(ks.Length); Elements(t.elem, ks); Elements(t.val, vs); return;
                }
                case K.Class: for (int i = 0; i < t.fields.Length; i++) Value(t.fieldTypes[i], t.fields[i].GetValue(o)); return;
                default: throw new NotSupportedException(at + ": a boxed " + ot);
            }
        }

        /// <summary>Every object some roots reach (the ones the file does not change): what a file must not make a second copy of.</summary>
        public static HashSet<object> Reach(CityMap map, IEnumerable<Root> roots)
        {
            var seen = new HashSet<object>(CityStateHash.ByReference);
            var stack = new Stack<object>();
            void Push(object o) { if (o != null && !(o is string) && !(o is Delegate) && !(o is UnityEngine.Object) && !(o is Type)) { if (o.GetType().IsValueType) stack.Push(o); else if (seen.Add(o)) stack.Push(o); } }
            // (the map's own tables of roads, waters and footprints are named by number, never copied: not walked through)
            seen.Add(map);
            foreach (var e in map.edges) seen.Add(e);
            foreach (var x in map.waters) seen.Add(x);
            foreach (var x in map.footprints) seen.Add(x);
            foreach (var r in roots)
            {
                var items = r.Items(map);
                if (r.f.FieldType.IsPrimitive || r.f.FieldType.IsEnum) continue;
                if (items != null) foreach (var it in items) Push(r.f.GetValue(it)); else Push(r.f.GetValue(r.Target(map)));
                while (stack.Count > 0)
                {
                    var o = stack.Pop(); var t = o.GetType();
                    if (t.IsPrimitive || t.IsEnum || CityStateFormat.IsPlain(t)) continue;
                    if (o is Array a) { if (!CityStateFormat.IsPlain(t.GetElementType())) foreach (var x in a) Push(x); continue; }
                    if (t.Namespace != null && (t.Namespace.StartsWith("System.Threading") || t.Namespace.StartsWith("System.IO") || t.Namespace.StartsWith("System.Reflection"))) continue;
                    if (o is System.Collections.IEnumerable en && t.Namespace != null && t.Namespace.StartsWith("System")) { foreach (var x in en) Push(x); continue; }
                    foreach (var f in CityStateFormat.FieldsOf(t)) if (!f.FieldType.IsPointer && !CityStateFormat.IsPlain(f.FieldType)) Push(f.GetValue(o));
                }
            }
            return seen;
        }
    }
}
