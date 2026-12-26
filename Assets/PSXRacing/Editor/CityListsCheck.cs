using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// DO THE LISTS WITH STREET AND NODE NUMBERS HOLD ON THIS ROAD FILE (LANES-144, 12-25)? The hand lists in the code name streets and nodes by number; a road file that puts streets behind the old ones must keep every one of
    /// them alive (the fingerprint of the first 25,560 failed on one that also lengthened eight dead ends, and every list was dead without a word). Writes, for a comparison of two runs on two road files: every race route and
    /// every checkpoint race of the city with its length, start and finish on the ground; every static collection of numbers in the city code, before the city is built (the lists as written) and after (what they did).
    /// PSX_LC_OUT=file.
    /// </summary>
    public static class CityListsCheck
    {
        static readonly CultureInfo I = CultureInfo.InvariantCulture;
        static string F(float v) => v.ToString("0.00", I);
        static uint Hash(IEnumerable<string> l) { unchecked { uint h = 2166136261u; foreach (var s in l) { foreach (char c in s) h = (h ^ c) * 16777619u; h = (h ^ 10) * 16777619u; } return h; } }
        static bool Num(Type t) => t == typeof(int) || t == typeof(long) || t == typeof(uint) || t == typeof(string) || t.IsValueType && t.IsGenericType && t.FullName.StartsWith("System.ValueTuple");
        static string Say(object o) => o is IFormattable f ? f.ToString(null, I) : o is IEnumerable e && !(o is string) ? "[" + string.Join(" ", e.Cast<object>().Select(Say)) + "]" : o?.ToString() ?? "-";
        /// <summary>Every static collection keyed by or holding numbers, as sorted text lines.</summary>
        static SortedDictionary<string, List<string>> Collect()
        {
            var d = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var t in typeof(CityMap).Assembly.GetTypes())
            {
                if (t.Namespace != "PSXRacing.City" || t.ContainsGenericParameters) continue;
                foreach (var f in t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    var ft = f.FieldType; bool dict = ft.IsGenericType && ft.GetGenericTypeDefinition() == typeof(Dictionary<,>); Type el = ft.IsArray ? ft.GetElementType() : ft.IsGenericType ? ft.GetGenericArguments()[0] : null;
                    if (el == null || !typeof(IEnumerable).IsAssignableFrom(ft) || !Num(el)) continue; object v; try { v = f.GetValue(null); } catch { continue; }
                    if (!(v is IEnumerable en)) continue; var l = new List<string>(); try { foreach (var o in en) { if (dict) { var ot = o.GetType(); l.Add(Say(ot.GetProperty("Key").GetValue(o))); } else l.Add(Say(o)); if (l.Count > 400000) break; } } catch { continue; }
                    if (l.Count == 0) continue; if (!ft.IsArray) l.Sort(StringComparer.Ordinal); d[t.Name + "." + f.Name] = l;
                }
            }
            return d;
        }
        /// <summary>PSX_LC_ARMS=file: every approach the signals and stop signs serve, a row each, and for the streets of PSX_LC_EDGES (a,b) what decides whether they are one.</summary>
        public static void RunArms()
        {
            int code = 0;
            try
            {
                var map = CityMap.Get(); var go = new GameObject("~cityLC"); var w = go.AddComponent<CityWorld>(); w.EnsureRing(Vector3.zero, 0); w.DropAll(); var t = w.NodeTrims;
                var r = new List<string> { "edge\tnode\tjunction\tsignal\troad\tx\tz\tstop_s\tlength\tlanes" };
                foreach (var j in CitySignals.All(map, t)) foreach (var a in j.approaches) { var e = map.edges[a.edge]; r.Add(string.Join("\t", a.edge, a.node, j.id, j.signal ? 1 : 0, e.name, F(a.at.x), F(a.at.y), F(a.sStop), F(e.length), a.lanesIn)); }
                foreach (var q in (Environment.GetEnvironmentVariable("PSX_LC_EDGES") ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var e = map.edges[int.Parse(q)]; r.Add($"# e{e.index} '{e.name}' n{e.a}>n{e.b} {F(e.length)} m link {e.link} oneway {e.oneway} inside {t.Internal(e.index)} trims {F(t.TrimAt(e, e.a))} {F(t.TrimAt(e, e.b))} lanes {e.lanes}");
                }
                File.WriteAllLines(Environment.GetEnvironmentVariable("PSX_LC_ARMS"), r); string ends = Environment.GetEnvironmentVariable("PSX_LC_ENDS"); if (!string.IsNullOrEmpty(ends)) { string walks = Environment.GetEnvironmentVariable("PSX_LC_WALKS"); if (!string.IsNullOrEmpty(walks)) File.WriteAllText(walks, CityMeshes.WalkPaintList(map, t)); File.WriteAllText(ends, CityMeshes.LineEndList(map, t)); Debug.Log($"[ListsCheck] lines carried on to the stop line at {CityMeshes.LbArms} arms, {CityMeshes.LbMetres:0} m"); } UnityEngine.Object.DestroyImmediate(go); Debug.Log($"[ListsCheck] {r.Count} rows");
            }
            catch (Exception ex) { Debug.LogError("[ListsCheck] " + ex); code = 1; }
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }

        public static void Run()
        {
            int code = 0; string f = Environment.GetEnvironmentVariable("PSX_LC_OUT") ?? "lists.tsv";
            try
            {
                foreach (var t in typeof(CityMap).Assembly.GetTypes()) if (t.Namespace == "PSXRacing.City" && !t.ContainsGenericParameters) try { System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(t.TypeHandle); } catch { }
                var before = Collect(); var map = CityMap.Get(); CityTracks.Register(map);
                using (var w = new StreamWriter(f))
                {
                    w.WriteLine($"MAP\t{map.edges.Length}\t{map.nodes.Length}\t{map.graphHash:x8}\t{map.listHash:x8}\t{map.listEdges}\t{map.listNodes}");
                    Vector3 At(int[] es, Func<int, int> dir, float m) { float d = 0f; for (int i = 0; i < es.Length; i++) { var e = map.edges[es[i]]; if (d + e.length >= m || i == es.Length - 1) { float s = Mathf.Clamp(m - d, 0f, e.length); if (dir(i) < 0) s = e.length - s; var p = e.PointAt(s); return new Vector3(p.x, 0f, p.y); } d += e.length; } return default; }
                    foreach (var r in map.routes ?? new CityMap.Route[0]) { float L = r.edges.Sum(i => map.edges[i].length); var a = At(r.edges, i => r.dirs[i], r.startM); var b = At(r.edges, i => r.dirs[i], r.finishM); w.WriteLine(string.Join("\t", "ROUTE", r.id, r.name, r.edges.Length, F(r.lengthM), F(L), F(a.x), F(a.z), F(b.x), F(b.z), Hash(r.edges.Select(i => { var e = map.edges[i]; return i + " " + F(e.length); })))); }
                    foreach (var q in Resources.LoadAll<TextAsset>("CityCheckpoints"))
                    {
                        var d = CheckpointFile.Load(q.name); if (d == null) { w.WriteLine("RACE\t" + q.name + "\tnot read"); continue; } bool ok = CheckpointFile.Matches(d, map, out string why);
                        foreach (var c in d.chains) w.WriteLine(string.Join("\t", "RACE", q.name, c.dir, ok ? "raced" : "LEFT OUT: " + why, c.cps.Length, F(c.lengthM), Hash(c.cps.Select(g => { var e = map.edges[g.e]; var p = e.PointAt(Mathf.Min(g.s, e.length)); return F(p.x) + " " + F(p.y); }))));
                    }
                    for (int i = 0; i < map.edges.Length; i++) { var e = map.edges[i]; var p = e.PointAt(e.length * 0.5f); w.WriteLine($"E\t{i}\t{F(p.x)}\t{F(p.y)}\t{F(e.length)}\t{e.name}"); }
                    for (int i = 0; i < map.nodes.Length; i++) w.WriteLine($"N\t{i}\t{F(map.nodes[i].x)}\t{F(map.nodes[i].y)}");
                    foreach (var kv in before) w.WriteLine(string.Join("\t", "LIST", kv.Key, kv.Value.Count, Hash(kv.Value).ToString("x8"), kv.Value.Count <= 6000 ? string.Join("|", kv.Value) : ""));
                    w.Flush();
                    CityMeshes.SurveyPatchOn = true; CityMeshes.OnePaveReset(); var go = new GameObject("~lists"); var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll(); var trims = world.NodeTrims; CityMeshes.EnsureMarks(map, trims);
                    foreach (var kv in Collect()) w.WriteLine(string.Join("\t", "SET", kv.Key, kv.Value.Count, Hash(kv.Value).ToString("x8"), kv.Value.Count <= 60000 ? string.Join("|", kv.Value) : "")); UnityEngine.Object.DestroyImmediate(go);
                }
                Debug.Log("[ListsCheck] written " + f);
            }
            catch (Exception ex) { Debug.LogError("[ListsCheck] " + ex); code = 1; }
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
    }
}
