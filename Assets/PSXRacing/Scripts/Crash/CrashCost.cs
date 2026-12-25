using System.Diagnostics;

namespace PSXRacing
{
    /// <summary>What the row "crashbody" took from the main thread (DAMAGE-1224): the sum since <see cref="Reset"/> and the
    /// worst single frame. Two clock readings around each door into the code; nothing in a frame without a hit.</summary>
    public static class CrashCost
    {
        static long t0;
        static int depth, frame = -1, at = -1;
        static double inFrame;
        public static double Total, Worst;
        public static int Frames;
        /// <summary>A bench's clock of the main thread's OWN processor time, ms (null in the game: nothing asks). On a full
        /// machine the wall clock also counts the time in which Windows ran somebody else.</summary>
        public static System.Func<double> Cpu;
        static double c0, cpuFrame;
        /// <summary>The worst frame by <see cref="Cpu"/>.</summary>
        public static double WorstCpu;
        static string door;
        static int gc0;
        static double wait0;
        /// <summary>How long the main thread stood waiting for a worker of the crash code, ms.</summary>
        public static double Waited;
        public static void Wait(double ms) => Waited += ms;
        /// <summary>A bench's: what the visit under way spent its time on, written beside it when it was slow.</summary>
        public static string Part;
        /// <summary>With <see cref="Cpu"/> set: every visit over 0.5 ms, by its door.</summary>
        public static readonly System.Collections.Generic.List<string> Slow = new System.Collections.Generic.List<string>();

        public static void Reset() { Total = Worst = WorstCpu = inFrame = cpuFrame = Waited = 0; Frames = 0; frame = -1; depth = 0; Slow.Clear(); }

        public static void In(string what = null)
        {
            int f = UnityEngine.Time.frameCount;
            if (f != at) { at = f; depth = 0; }      // (a door left open by an error does not count on)
            if (depth++ > 0) return;
            if (Cpu != null) { door = what; gc0 = System.GC.CollectionCount(0); wait0 = Waited; c0 = Cpu(); }
            t0 = Stopwatch.GetTimestamp();
        }

        /// <summary>What this frame has already given to crashes, ms (every car's together).</summary>
        public static double Spent =>
            (UnityEngine.Time.frameCount == frame ? inFrame : 0.0) + (depth > 0 ? (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency : 0.0);

        /// <summary>For a bench: what has just been done inside this visit, and how long it took since the last mark.</summary>
        public static void Mark(string what)
        {
            if (Cpu == null || depth == 0) return;
            long t = Stopwatch.GetTimestamp();
            double ms = (t - System.Math.Max(mark, t0)) * 1000.0 / Stopwatch.Frequency;
            mark = t;
            if (ms >= 0.2) Part = (Part != null ? Part + "; " : "") + what + " " + ms.ToString("0.0");
        }
        static long mark;

        public static void Out()
        {
            if (depth == 0 || --depth > 0) return;
            double ms = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
            Total += ms;
            int f = UnityEngine.Time.frameCount;
            if (f != frame) { frame = f; inFrame = cpuFrame = 0; Frames++; }
            inFrame += ms;
            if (inFrame > Worst) Worst = inFrame;
            if (Cpu == null) return;
            double cpu = Cpu() - c0;
            string note = Part; Part = null;
            cpuFrame += cpu;
            if (cpuFrame > WorstCpu) WorstCpu = cpuFrame;
            if (ms > 0.5 && Slow.Count < 40) Slow.Add((note != null ? "[" + note + "] " : "") + $"{door} {ms:0.00} ms (own {cpu:0.00}, waited for the worker {Waited - wait0:0.00}{(System.GC.CollectionCount(0) > gc0 ? ", garbage run" : "")}) in frame {f}");
        }
    }

    /// <summary>
    /// THE CRASH CODE'S OWN WORKERS: two threads BELOW the game's priority. (12-25, real crashes on a full machine: handing a
    /// shape to the thread pool cost the main thread 7 to 15 ms by the clock and 0.02 ms of its own time. The pool's threads
    /// have the main thread's own priority, so a woken one can take its core for a whole time slice.)
    /// </summary>
    static class CrashWorker
    {
        static readonly System.Collections.Generic.Queue<System.Action> jobs = new System.Collections.Generic.Queue<System.Action>();
        static readonly System.Threading.Semaphore some = new System.Threading.Semaphore(0, int.MaxValue);
        static System.Threading.Thread[] hands;

        /// <summary>Main thread. The job catches its own errors.</summary>
        public static void Do(System.Action job)
        {
            lock (jobs) jobs.Enqueue(job);
            if (hands == null)
            {
                hands = new System.Threading.Thread[2];
                for (int i = 0; i < hands.Length; i++)
                {
                    hands[i] = new System.Threading.Thread(Run) { IsBackground = true, Name = "Crash worker " + i, Priority = System.Threading.ThreadPriority.BelowNormal };
                    hands[i].Start();
                }
            }
            some.Release();
        }

        /// <summary>The main thread stands waiting: then they run at its own priority, or a full machine would let it wait on
        /// for whoever else is at work.</summary>
        public static void Hurry(bool on)
        {
            if (hands == null) return;
            foreach (var h in hands) h.Priority = on ? System.Threading.ThreadPriority.Normal : System.Threading.ThreadPriority.BelowNormal;
        }

        static void Run()
        {
            while (true)
            {
                some.WaitOne();
                System.Action job = null;
                lock (jobs) if (jobs.Count > 0) job = jobs.Dequeue();
                try { job?.Invoke(); }
                catch (System.Threading.ThreadAbortException) { throw; }
                catch (System.Exception e) { UnityEngine.Debug.LogWarning("[CrashWorker] " + e); }
            }
        }
    }

    /// <summary>THE FIRST CRASH COSTS NO MORE THAN THE SECOND: where the code is compiled as it is first used (the editor, a
    /// Mono build), that happens beside the loading screen and not at the first blow. Nothing to do in an IL2CPP build.</summary>
    public static class CrashWarm
    {
        static bool done;
        /// <summary>For a bench.</summary>
        public static string Told = "not run";
        public static void Once()
        {
            if (done) return;
            done = true;
#if ENABLE_MONO
            CrashWorker.Do(() =>
            {
                int n = 0; long t0 = Stopwatch.GetTimestamp();
                const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public |
                                                           System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;
                void Ready(System.Type t)
                {
                    foreach (var m in t.GetMethods(all))
                        if (!m.IsAbstract && !m.ContainsGenericParameters)
                            try { m.MethodHandle.GetFunctionPointer(); n++; } catch (System.Exception) { }      // (this one compiles it; the run with RuntimeHelpers.PrepareMethod, 12-25, saved nothing)
                    foreach (var q in t.GetNestedTypes(all)) if (!q.ContainsGenericParameters) Ready(q);
                }
                foreach (var t in new[] { typeof(CrashShape), typeof(CrashTraffic), typeof(CrashContact), typeof(CrashBody), typeof(CrashWork), typeof(DentField), typeof(DentRules),
                                          typeof(CrashDebris), typeof(CrashCost), typeof(CarParts), typeof(DamageLedger), typeof(DamageModel), typeof(DamageRules), typeof(DamageGlass), typeof(DamageLook),
                                          typeof(LifeSim.Paint), typeof(CarCovers) }) Ready(t);
                Told = $"{n} methods compiled in {(Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency:0} ms";
            });
#endif
        }
    }
}
