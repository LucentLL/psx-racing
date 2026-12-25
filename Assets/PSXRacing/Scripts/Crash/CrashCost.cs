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
            cpuFrame += cpu;
            if (cpuFrame > WorstCpu) WorstCpu = cpuFrame;
            if (ms > 0.5 && Slow.Count < 40) Slow.Add($"{door} {ms:0.00} ms (own {cpu:0.00}, waited for the worker {Waited - wait0:0.00}{(System.GC.CollectionCount(0) > gc0 ? ", garbage run" : "")}) in frame {f}");
        }
    }
}
