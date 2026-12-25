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

        public static void Reset() { Total = Worst = inFrame = 0; Frames = 0; frame = -1; depth = 0; }

        public static void In()
        {
            int f = UnityEngine.Time.frameCount;
            if (f != at) { at = f; depth = 0; }      // (a door left open by an error does not count on)
            if (depth++ == 0) t0 = Stopwatch.GetTimestamp();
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
            if (f != frame) { frame = f; inFrame = 0; Frames++; }
            inFrame += ms;
            if (inFrame > Worst) Worst = inFrame;
        }
    }
}
