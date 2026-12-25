#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
#define COUNTS
#endif
using System.Runtime.InteropServices;

namespace PSXRacing
{
    /// <summary>
    /// HOW BUSY THE MACHINE IS BESIDE THE GAME (perf3-1225, 12-25). Of the long frames of three hidden Charlotte drives 55
    /// had no cause in our code and did not come back at the same place in the next drive: other programs, or not? Two
    /// numbers answer it: the processors' load, all programs and ours, once a second; and for every frame the processor
    /// cycles the main thread really got. A long frame with few cycles is a thread that was not let run (or that waited).
    /// It only reads counters; without Windows everything is 0.
    /// </summary>
    public static class MachineLoad
    {
        /// <summary>Share of all processors in the last full second, percent: every program, and this one.</summary>
        public static float AllPct { get; private set; }
        public static float OwnPct { get; private set; }
        /// <summary>The main thread's processor cycles since the last <see cref="Tick"/>, millions.</summary>
        public static float MainMcycles { get; private set; }

#if COUNTS
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("kernel32.dll")] static extern System.IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(System.IntPtr p, out long made, out long gone, out long kernel, out long user);
        [DllImport("kernel32.dll")] static extern System.IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")] static extern bool QueryThreadCycleTime(System.IntPtr t, out ulong cycles);
        static long idleWas, allWas, ownWas, next; static ulong cycWas; static bool dead;
#endif

        /// <summary>Once a frame, on the main thread.</summary>
        public static void Tick()
        {
#if COUNTS
            if (dead) return;
            try
            {
                if (QueryThreadCycleTime(GetCurrentThread(), out ulong c)) { MainMcycles = cycWas > 0 && c > cycWas ? (c - cycWas) / 1e6f : 0f; cycWas = c; }
                long now = System.Diagnostics.Stopwatch.GetTimestamp();
                if (now < next) return;
                next = now + System.Diagnostics.Stopwatch.Frequency;
                // (the kernel's time holds the idle time)
                if (!GetSystemTimes(out long idle, out long kernel, out long user) || !GetProcessTimes(GetCurrentProcess(), out _, out _, out long pk, out long pu)) return;
                long all = kernel + user, own = pk + pu;
                if (allWas > 0 && all > allWas) { AllPct = 100f * (1f - (idle - idleWas) / (float)(all - allWas)); OwnPct = 100f * (own - ownWas) / (all - allWas); }
                idleWas = idle; allWas = all; ownWas = own;
            }
            catch (System.Exception) { dead = true; }
#endif
        }
    }
}
