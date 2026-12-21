// CITYSIM relinker: points the compiled game at the stand-in engine.
//   relink <engine.dll> <outDir> <in.dll> [<in.dll> ...] [-search dir]... [-stub Type::Method]... [-report file]
// Every reference to a UnityEngine / UnityEditor / Unity type that CitySim.Engine defines is sent to CitySim.Engine; every other
// one (Vector3, Mathf, Color, enums, attributes ...) stays on Unity's own assembly. Calls into native maths go to the methods
// marked [Native]. -report lists each member the game names on a stand-in type that the stand-in has not got (fatal only when run).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

static class Relink
{
    static int Main(string[] a)
    {
        string engine = a[0], outDir = a[1], report = null; var ins = new List<string>(); var stubs = new HashSet<string>(); var res = new DefaultAssemblyResolver();
        for (int i = 2; i < a.Length; i++) { if (a[i] == "-search") res.AddSearchDirectory(a[++i]); else if (a[i] == "-stub") stubs.Add(a[++i]); else if (a[i] == "-report") report = a[++i]; else ins.Add(a[i]); }
        res.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(engine)));
        var em = ModuleDefinition.ReadModule(engine, new ReaderParameters { AssemblyResolver = res });
        var types = new Dictionary<string, TypeDefinition>(); foreach (var t in em.GetTypes()) if (t.Namespace != "CitySim" && !(t.DeclaringType?.Namespace == "CitySim")) types[t.FullName] = t;
        // the native redirects: "Type::Member(params)" -> method
        var native = new Dictionary<string, List<MethodDefinition>>();
        foreach (var t in em.Types) foreach (var m in t.Methods) foreach (var at in m.CustomAttributes)
            if (at.AttributeType.Name == "NativeAttribute") { var k = (string)at.ConstructorArguments[0].Value + "::" + (string)at.ConstructorArguments[1].Value; if (!native.TryGetValue(k, out var l)) native[k] = l = new List<MethodDefinition>(); l.Add(m); }
        var missing = new SortedDictionary<string, string>(StringComparer.Ordinal); int nt = 0, nm = 0;
        foreach (var f in ins)
        {
            var mod = ModuleDefinition.ReadModule(f, new ReaderParameters { AssemblyResolver = res, ReadingMode = ReadingMode.Immediate });
            var er = new AssemblyNameReference(em.Assembly.Name.Name, em.Assembly.Name.Version); mod.AssemblyReferences.Add(er);
            foreach (var tr in mod.GetTypeReferences().ToList())
                if (tr.DeclaringType == null && tr.Scope is AssemblyNameReference an && (an.Name.StartsWith("Unity") || an.Name == "UnityEngine" || an.Name == "UnityEditor") && types.ContainsKey(tr.FullName)) { tr.Scope = er; nt++; }
            // (a constructor sent to a factory: newobj becomes call)
            var made = new Dictionary<MethodReference, MethodReference>();
            foreach (var mr in mod.GetMemberReferences().ToList())
                if (mr is MethodReference mc && mc.Name == ".ctor" && native.TryGetValue(mc.DeclaringType.FullName + "::.ctor", out var makers))
                    foreach (var c in makers)
                    {
                        if (c.Parameters.Count != mc.Parameters.Count) continue; bool ok = true; for (int i = 0; i < c.Parameters.Count; i++) if (c.Parameters[i].ParameterType.FullName != mc.Parameters[i].ParameterType.FullName) ok = false; if (!ok) continue;
                        var to = new MethodReference(c.Name, mc.DeclaringType, new TypeReference(c.DeclaringType.Namespace, c.DeclaringType.Name, mod, er)) { HasThis = false }; foreach (var p in mc.Parameters) to.Parameters.Add(new ParameterDefinition(p.ParameterType)); made[mc] = to; break;
                    }
            if (made.Count > 0) foreach (var t in mod.GetTypes()) foreach (var m in t.Methods) if (m.HasBody) foreach (var ins in m.Body.Instructions) if (ins.OpCode.Code == Code.Newobj && ins.Operand is MethodReference nr && made.TryGetValue(nr, out var fac)) { ins.OpCode = OpCodes.Call; ins.Operand = fac; nm++; }
            foreach (var mr in mod.GetMemberReferences().ToList())
            {
                if (mr is MethodReference me && me.Name != ".ctor" && native.TryGetValue(me.DeclaringType.FullName + "::" + me.Name, out var cands))
                {
                    foreach (var c in cands)
                    {
                        int off = me.HasThis ? 1 : 0; if (c.Parameters.Count != me.Parameters.Count + off) continue; bool ok = true;
                        for (int i = 0; i < me.Parameters.Count; i++) if (c.Parameters[i + off].ParameterType.FullName != me.Parameters[i].ParameterType.FullName) ok = false;
                        if (!ok || me.HasGenericParameters) continue;
                        var self = me.DeclaringType; if (off == 1) { me.HasThis = false; me.Parameters.Insert(0, new ParameterDefinition(new ByReferenceType(self))); }
                        me.DeclaringType = new TypeReference(c.DeclaringType.Namespace, c.DeclaringType.Name, mod, er); me.Name = c.Name; nm++; break;
                    }
                    continue;
                }
                var dt = mr.DeclaringType?.GetElementType(); if (dt == null || !types.TryGetValue(dt.FullName, out var td)) continue;
                if (mr is MethodReference q && !Has(types, td, q)) missing[Path.GetFileName(f) + "\t" + q.FullName] = "";
                else if (mr is FieldReference fr && !td.Fields.Any(x => x.Name == fr.Name)) missing[Path.GetFileName(f) + "\tFIELD " + fr.FullName] = "";
            }
            if (Path.GetFileName(f).StartsWith("Assembly-CSharp-Editor")) Console.WriteLine($"  {TileHook(mod, er, em)} tile requests of the editor tools go through the hook");
            foreach (var s in stubs)
            {
                int k = s.LastIndexOf("::", StringComparison.Ordinal); var t = mod.GetType(s.Substring(0, k)); if (t == null) continue;
                foreach (var m in t.Methods.Where(x => x.Name == s.Substring(k + 2) && x.HasBody))
                {
                    m.Body = new MethodBody(m); var il = m.Body.GetILProcessor();
                    if (m.ReturnType.FullName != "System.Void") { if (m.ReturnType.IsValueType) { m.Body.InitLocals = true; var v = new VariableDefinition(m.ReturnType); m.Body.Variables.Add(v); il.Emit(OpCodes.Ldloc, v); } else il.Emit(OpCodes.Ldnull); }
                    il.Emit(OpCodes.Ret); Console.WriteLine("  stubbed " + m.FullName);
                }
            }
            mod.Write(Path.Combine(outDir, Path.GetFileName(f)));
        }
        Console.WriteLine($"  relinked {ins.Count} assemblies: {nt} type and {nm} native-call references moved; {missing.Count} members the stand-in has not got");
        if (report != null) File.WriteAllLines(report, missing.Keys);
        return 0;
    }
    /// <summary>static TileMeshes CitySimGen::Build(same five) { return Hook.On ? (TileMeshes)Hook.Tile(...) : CityMeshes.Build(...); }</summary>
    static int TileHook(ModuleDefinition mod, AssemblyNameReference er, ModuleDefinition em)
    {
        var build = mod.GetMemberReferences().OfType<MethodReference>().FirstOrDefault(x => x.DeclaringType.FullName == "PSXRacing.City.CityMeshes" && x.Name == "Build" && x.Parameters.Count == 5); if (build == null) return 0;
        var hook = em.GetType("CitySim.Hook"); var hr = new TypeReference("CitySim", "Hook", mod, er); var ts = mod.TypeSystem;
        var on = new MethodReference("get_On", ts.Boolean, hr) { HasThis = false }; var tile = new MethodReference("Tile", ts.Object, hr) { HasThis = false }; foreach (var p in hook.Methods.First(x => x.Name == "Tile").Parameters) tile.Parameters.Add(new ParameterDefinition(p.ParameterType.FullName == "System.Int32" ? ts.Int32 : ts.Object));
        var gen = new TypeDefinition("", "CitySimGen", TypeAttributes.Abstract | TypeAttributes.Sealed | TypeAttributes.NotPublic, ts.Object); mod.Types.Add(gen);
        var m = new MethodDefinition("Build", MethodAttributes.Public | MethodAttributes.Static, build.ReturnType); foreach (var p in build.Parameters) m.Parameters.Add(new ParameterDefinition(p.ParameterType)); gen.Methods.Add(m);
        var il = m.Body.GetILProcessor(); var local = il.Create(OpCodes.Ldarg_0); il.Emit(OpCodes.Call, on); il.Emit(OpCodes.Brfalse, local);
        for (int i = 0; i < 5; i++) il.Emit(OpCodes.Ldarg, m.Parameters[i]); il.Emit(OpCodes.Call, tile); il.Emit(OpCodes.Castclass, build.ReturnType); il.Emit(OpCodes.Ret);
        il.Append(local); for (int i = 1; i < 5; i++) il.Emit(OpCodes.Ldarg, m.Parameters[i]); il.Emit(OpCodes.Call, build); il.Emit(OpCodes.Ret);
        int n = 0; foreach (var t in mod.GetTypes()) if (t != gen) foreach (var q in t.Methods) if (q.HasBody) foreach (var ins in q.Body.Instructions) if (ins.OpCode.Code == Code.Call && ReferenceEquals(ins.Operand, build)) { ins.Operand = m; n++; }
        return n;
    }
    static bool Has(Dictionary<string, TypeDefinition> types, TypeDefinition td, MethodReference q)
    {
        for (var t = td; t != null;)
        {
            foreach (var m in t.Methods)
            {
                if (m.Name != q.Name || m.Parameters.Count != q.Parameters.Count || m.GenericParameters.Count != q.GenericParameters.Count || m.HasThis != q.HasThis) continue; bool ok = Same(m.ReturnType, q.ReturnType);
                for (int i = 0; ok && i < m.Parameters.Count; i++) ok = Same(m.Parameters[i].ParameterType, q.Parameters[i].ParameterType);
                if (ok) return true;
            }
            // (a member found on a base type is reached through the base: the JIT looks up the chain)
            t = t.BaseType != null && types.TryGetValue(t.BaseType.FullName, out var b) ? b : null;
        }
        return false;
    }
    static bool Same(TypeReference x, TypeReference y) => Norm(x) == Norm(y);
    static string Norm(TypeReference t)
    {
        if (t is GenericParameter g) return (g.Type == GenericParameterType.Method ? "!!" : "!") + g.Position;
        if (t is GenericInstanceType gi) return gi.ElementType.FullName + "<" + string.Join(",", gi.GenericArguments.Select(Norm)) + ">";
        if (t is ArrayType ar) return Norm(ar.ElementType) + "[]"; if (t is ByReferenceType br) return Norm(br.ElementType) + "&"; if (t is RequiredModifierType rm) return Norm(rm.ElementType);
        return t.FullName;
    }
}
