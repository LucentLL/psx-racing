using System;
using System.Threading;

namespace PSXRacing
{
    /// <summary>
    /// ONE LOOP OVER MANY POINTS, SHARED OUT (coordinator, 12-29: a hit's shape under 0.2 s): the thread that has it takes a lot after the other, and
    /// so do the crash code's other hands if they have nothing better to do. Whoever comes late finds nothing left; nobody is waited for who has not
    /// begun. The points do not ask each other, so it does not matter who did which.
    /// </summary>
    static class CrashSplit
    {
        /// <summary>Asks another hand for help (CrashWorker's; null: the loop runs where it was called).</summary>
        internal static Action<Action> Lend;

        sealed class Loop
        {
            public Action<int, int> body; public int n, lot, next, open; public Exception wrong;
            public void Work()
            {
                while (true)
                {
                    Interlocked.Increment(ref open);
                    try
                    {
                        int from = Interlocked.Add(ref next, lot) - lot;
                        if (from >= n) return;
                        body(from, Math.Min(n, from + lot));
                    }
                    catch (Exception e) { wrong = e; Interlocked.Exchange(ref next, n); }
                    finally { Interlocked.Decrement(ref open); }
                }
            }
        }

        /// <summary><paramref name="body"/>(from, to) over 0..n in lots.</summary>
        public static void Run(int n, int lot, Action<int, int> body)
        {
            var lend = Lend;
            if (lend == null || n <= 2 * lot) { if (n > 0) body(0, n); return; }
            var l = new Loop { body = body, n = n, lot = lot };
            lend(l.Work); lend(l.Work);
            l.Work();
            var wait = new SpinWait(); while (Volatile.Read(ref l.open) > 0) wait.SpinOnce();
            if (l.wrong != null) throw new InvalidOperationException("a shared loop of the crash code", l.wrong);
        }
    }
}
