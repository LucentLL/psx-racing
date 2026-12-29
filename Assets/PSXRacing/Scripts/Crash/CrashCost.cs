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

        /// <summary>How often the workers had to be lifted to the game's priority since <see cref="Reset"/>.</summary>
        public static int Late => CrashWorker.Raised;
        /// <summary>With <see cref="Cpu"/> set: how long after the blow each car stood there bent.</summary>
        public static readonly System.Collections.Generic.List<string> Shown = new System.Collections.Generic.List<string>();

        /// <summary>For a bench: when a worker took the last hit up, and when it had bent it (Stopwatch ticks).</summary>
        public static long Began, Bent;
        public static void Reset() { Shown.Clear(); CrashWorker.Raised = 0; Total = Worst = WorstCpu = inFrame = cpuFrame = Waited = 0; Frames = 0; frame = -1; depth = 0; Slow.Clear(); }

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

        /// <summary>This frame has given crashes enough: what only shows the damage waits for the next one (at most two frames
        /// on end; <paramref name="since"/> is the asker's own note, 0 = not waiting).</summary>
        public static bool Full(ref int since)
        {
            int f = UnityEngine.Time.frameCount;
            if (Spent <= CrashBody.FrameMs || since != 0 && f - since >= 2) { since = 0; return false; }
            if (since == 0) since = f;
            return true;
        }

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
    /// THE CRASH CODE'S OWN WORKERS: three threads BELOW the game's priority, one of them for hits only (a hit in the first corner stood
    /// in one line with every shell of the grid that was still being prepared, 12-29). (12-25, real crashes on a full machine: handing a
    /// shape to the thread pool cost the main thread 7 to 15 ms by the clock and 0.02 ms of its own time. The pool's threads
    /// have the main thread's own priority, so a woken one can take its core for a whole time slice.)
    /// </summary>
    static class CrashWorker
    {
        /// <summary>Who goes first: a hit, then the shell the player sits in, the grid's, the traffic's.</summary>
        public const int Hit = 0, Player = 1, Grid = 2, Traffic = 3;
        // (one line for each: no lock, or the main thread could stand waiting for a thread below it that holds the lock)
        static readonly System.Collections.Concurrent.ConcurrentQueue<System.Action>[] jobs =
        {
            new System.Collections.Concurrent.ConcurrentQueue<System.Action>(), new System.Collections.Concurrent.ConcurrentQueue<System.Action>(),
            new System.Collections.Concurrent.ConcurrentQueue<System.Action>(), new System.Collections.Concurrent.ConcurrentQueue<System.Action>(),
        };
        static readonly System.Threading.Semaphore some = new System.Threading.Semaphore(0, int.MaxValue), hits = new System.Threading.Semaphore(0, int.MaxValue);
        static System.Threading.Thread[] hands;
        static int open;                     // jobs given and not yet done
        static long since;                   // when the last one was finished (or the first one given), 0 = nothing to do
        static bool waited, late, starved;   // the main thread's own notes
        static volatile int level;

        /// <summary>So long may the workers finish nothing before they get the game's priority, ms.</summary>
        const double Patience = 100.0;
        /// <summary>...and so long until they go before the game: on a full machine a loose hood was drawn 5.8 s after the crash (12-28).</summary>
        const double Limit = 400.0;
        /// <summary>How often they were late, for a bench.</summary>
        public static int Raised;

        /// <summary>Main thread. The job catches its own errors.</summary>
        public static void Do(System.Action job, int rank = Hit)
        {
            Look();
            if (System.Threading.Interlocked.Increment(ref open) == 1) System.Threading.Interlocked.Exchange(ref since, Stopwatch.GetTimestamp());
            jobs[rank].Enqueue(job);
            if (hands == null)
            {
                hands = new System.Threading.Thread[3]; CrashSplit.Lend = Lent;
                for (int i = 0; i < hands.Length; i++)
                {
                    int me = i;
                    hands[i] = new System.Threading.Thread(() => Run(me)) { IsBackground = true, Name = "Crash worker " + i, Priority = System.Threading.ThreadPriority.BelowNormal };
                    hands[i].Start();
                }
                level = 0;
                Set();
            }
            if (rank == Hit) hits.Release();
            some.Release();
        }

        /// <summary>The main thread stands waiting: then they run at its own priority, or a full machine would let it wait on
        /// for whoever else is at work.</summary>
        public static void Hurry(bool on) { waited = on; Set(); }

        /// <summary>Every frame a car waits for its shape (main thread). On a machine with every core taken a thread below
        /// the rest may not run for seconds, and the car stood there unbent. (12-25: two shapes of 24 never came in the two
        /// seconds of the bench, beside a city bake.) Late, they get the game's own priority until there is nothing left.</summary>
        public static void Look()
        {
            long t = System.Threading.Interlocked.Read(ref since);
            bool busy = System.Threading.Volatile.Read(ref open) > 0 && t != 0;
            double quiet = busy ? (Stopwatch.GetTimestamp() - t) * 1000.0 / Stopwatch.Frequency : 0.0;
            bool l = busy && (late || quiet > Patience);
            if (l && !late) Raised++;
            late = l;
            starved = busy && (starved || quiet > Limit);
            Set();
        }

        static void Set()
        {
            int h = starved ? 2 : waited || late ? 1 : 0;
            if (hands == null || h == level) return;
            level = h;
            for (int i = 0; i < hands.Length; i++) hands[i].Priority = Due(i);
        }

        /// <summary>(above the game only the hand that has a hit, or waits for one: what the others do is preparation, and that is never worth a frame)</summary>
        static System.Threading.ThreadPriority Due(int i) =>
            level == 2 && (i == 0 || doing[i] == Hit) ? System.Threading.ThreadPriority.AboveNormal : level > 0 ? System.Threading.ThreadPriority.Normal : System.Threading.ThreadPriority.BelowNormal;

        /// <summary>A hand sets its own: what it has in it changed.</summary>
        static void Own(int i)
        {
            int l;
            do { l = level; System.Threading.Thread.CurrentThread.Priority = Due(i); } while (l != level);
        }

        static readonly int[] doing = { -1, -1, -1 };
        static readonly System.Collections.Concurrent.ConcurrentQueue<System.Action> pieces = new System.Collections.Concurrent.ConcurrentQueue<System.Action>();

        /// <summary>A hit's loop is shared out (<see cref="CrashSplit"/>): any hand that is free takes a piece.</summary>
        static void Lent(System.Action part) { pieces.Enqueue(part); some.Release(); }

        static void Run(int me)
        {
            bool hitsOnly = me == 0;
            while (true)
            {
                (hitsOnly ? hits : some).WaitOne();
                if (!hitsOnly && pieces.TryDequeue(out var piece))
                {
                    // (while it has a piece nobody of the game's rank may keep it from its work: the hit would stand waiting for a piece in the hand of a sleeper)
                    if (level == 0) System.Threading.Thread.CurrentThread.Priority = System.Threading.ThreadPriority.Normal;
                    try { piece(); } catch (System.Threading.ThreadAbortException) { throw; } catch (System.Exception e) { UnityEngine.Debug.LogWarning("[CrashWorker] " + e); }
                    Own(me);
                    continue;
                }
                System.Action job = null; int r = 0;
                for (; r < (hitsOnly ? 1 : jobs.Length); r++) if (jobs[r].TryDequeue(out job)) break;
                if (job == null) continue;
                doing[me] = r; if (level == 2) Own(me);
                try { job(); }
                catch (System.Threading.ThreadAbortException) { throw; }
                catch (System.Exception e) { UnityEngine.Debug.LogWarning("[CrashWorker] " + e); }
                doing[me] = -1; if (level == 2) Own(me);
                System.Threading.Interlocked.Exchange(ref since, Stopwatch.GetTimestamp());
                System.Threading.Interlocked.Decrement(ref open);
            }
        }
    }
}
