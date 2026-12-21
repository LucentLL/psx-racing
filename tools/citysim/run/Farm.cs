// CITYSIM: one editor job, its tiles built by several processes.
//   main:    citysim run -method X.Run -workers n     first pass: the job asks for its tiles and gets none (the list is written down);
//            then n workers build them, tile i by worker (i / 8) % n, and the job runs again on the tiles in its own order.
//   worker:  citysim tiles -list file -part k/n -tap 0|1     writes each tile to its standard output
// Only for a job that skips a tile it gets as null and starts from nothing when run again (the line gate does both), and that builds
// without buildings (the gate's own empty table).
extern alias unity;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using PSXRacing.City;

namespace CitySim
{
    static class Farm
    {
        const int Block = 8, Ahead = 24;

        public static int Main(int workers, Func<int> job)
        {
            var want = new List<(int x, int z)>(); int withBuildings = 0;
            Hook.Serve = (m, t, b, x, z) => { want.Add((x, z)); if (b is System.Collections.IDictionary d && d.Count > 0) withBuildings++; return null; };
            int code = job(); Hook.Serve = null;
            if (want.Count == 0) { Console.WriteLine("  this job asked for no tile: run without -workers"); return code; }
            if (withBuildings > 0) { Console.Error.WriteLine("  this job builds its tiles with buildings: not supported with -workers"); return 2; }
            var list = Path.Combine(Files.OutRoot, "tiles_" + Process.GetCurrentProcess().Id + ".txt");
            using (var w = new StreamWriter(list)) foreach (var t in want) w.WriteLine(t.x + " " + t.z);
            workers = Math.Max(1, Math.Min(workers, (want.Count + Block - 1) / Block)); Console.WriteLine($"  {want.Count} tiles over {workers} workers");
            var clock = Stopwatch.StartNew(); var queues = new BlockingCollection<object>[workers]; var procs = new Process[workers]; string broken = null;
            var me = Process.GetCurrentProcess().MainModule.FileName; var exe = typeof(Farm).Assembly.Location; bool mono = Type.GetType("Mono.Runtime") != null;
            try
            {
                for (int k = 0; k < workers; k++)
                {
                    var si = new ProcessStartInfo(me, (mono ? "" : "exec ") + $"\"{exe}\" tiles -list \"{list}\" -part {k}/{workers} -tap {(CityMeshes.RecordTap || TapWanted ? 1 : 0)}") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                    var p = Process.Start(si); procs[k] = p; try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch (Exception) { }
                    int kk = k; p.ErrorDataReceived += (s, e) => { if (!string.IsNullOrEmpty(e.Data)) Log.Put("I", "[worker " + kk + "] " + e.Data); }; p.BeginErrorReadLine();
                    var q = queues[k] = new BlockingCollection<object>(Ahead);
                    new Thread(() =>
                    {
                        try { var r = new BinaryReader(new BufferedStream(p.StandardOutput.BaseStream, 1 << 20)); var g = new Graph.Reader(r); while (true) { int i = r.ReadInt32(); if (i < 0) break; q.Add(new KeyValuePair<int, object>(i, g.Get())); } }
                        catch (Exception e) { Interlocked.CompareExchange(ref broken, "worker " + kk + ": " + e.Message, null); }
                        q.CompleteAdding();
                    }, 64 * 1024 * 1024) { IsBackground = true }.Start();
                }
                int at = 0;
                Hook.Serve = (m, t, b, x, z) =>
                {
                    int i = at++; if (i >= want.Count || want[i].x != x || want[i].z != z) throw new InvalidOperationException($"citysim: the job asked for tile {x},{z} out of its first order");
                    if (!queues[i / Block % workers].TryTake(out var o, Timeout.Infinite)) throw new InvalidOperationException("citysim: a worker stopped before tile " + i + (broken != null ? " (" + broken + ")" : ""));
                    var kv = (KeyValuePair<int, object>)o; if (kv.Key != i) throw new InvalidOperationException($"citysim: tile {kv.Key} came for {i}"); return kv.Value;
                };
                code = job(); Console.WriteLine($"  tiles built and judged in {clock.Elapsed.TotalSeconds:0} s, {at} of {want.Count} tiles used");
                if (at != want.Count) { Console.Error.WriteLine("  the job did not take every tile: its result is not whole"); return 1; }
                return code;
            }
            finally
            {
                Hook.Serve = null; foreach (var p in procs) if (p != null) { try { if (!p.HasExited) p.Kill(); } catch (Exception) { } p.Dispose(); }   // (only the workers started above)
                try { File.Delete(list); } catch (Exception) { }
            }
        }
        /// <summary>The first pass has put the job's own switches back by the time the workers start: the line gate always records the tap.</summary>
        public static bool TapWanted;

        public static int Worker(string listFile, string part, bool tap)
        {
            var raw = Console.OpenStandardOutput(); Console.SetOut(Console.Error);   // (nothing but tiles may go to standard output)
            var q = part.Split('/'); int pk = int.Parse(q[0]), pn = int.Parse(q[1]); var map = CityMap.Get(); if (map == null) return 1;
            var trims = CityMeshes.ComputeTrims(map); var none = new Dictionary<long, List<CityBuildings.B>>(); CityMeshes.RecordTap = tap;
            using (var w = new BinaryWriter(new BufferedStream(raw, 1 << 20)))
            {
                var g = new Graph.Writer(w); int i = -1;
                foreach (var ln in File.ReadLines(listFile))
                {
                    i++; if (i / Block % pn != pk) continue; var t = ln.Split(' '); var tm = CityMeshes.Build(map, trims, none, int.Parse(t[0]), int.Parse(t[1]));
                    w.Write(i); g.Put(tm);
                    if (tm != null) foreach (var m in new[] { tm.ground, tm.roads, tm.barriers, tm.kerbs, tm.water, tm.banks, tm.buildings, tm.buildingCollider, tm.lampPosts }) if (m != null) UnityEngine.Object.DestroyImmediate(m);
                }
                w.Write(-1); w.Flush();
            }
            return 0;
        }
    }
}
