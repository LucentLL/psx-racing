using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PSXRacing.City;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PSXRacing
{
    /// <summary>
    /// perf3-1225 (owner 12-24: "Charlotte FPS bogged occasionally", "it ran very poorly"): THE GAME WRITES ITS OWN
    /// LONG FRAMES DOWN. Until now Player.log said nothing about a stall while driving, so every guess at one was made
    /// from hidden test drives. With this row on, each long frame gets one line in Player.log: the clock, where on the
    /// map, how long, and what the main thread spent it on (<see cref="PerfClock"/>, the clock of the test drives, so
    /// the two can be laid side by side); every minute a sum by cause.
    ///
    ///   [LongFrame] 21:25:48.31 UptownLoop -1192,4042 47 m/s: 74 ms (usual 18) | card 3, update 15.5, late 25, canvases 4.4 | tile_stand-up 12.6 proxy_step 2.1 (-10:17 attach 9.1 of it cook 0.4, models 1.0 for 3, rest 1.1, 240 colliders) (after them 1.4) | GC 1
    ///
    /// "card" is the wait for the graphics card's last picture: long there with short work elsewhere is the card, ours
    /// or another program's (Blender on the same card looks like that).
    ///
    /// COST: a time stamp before and after each of the frame's systems (about 200, a few millionths of a second
    /// together) while the row is on; nothing while it is off. It measures only; the picture and the drive are untouched.
    /// LAB "longframes", default OFF. PSX_LONGFRAMES=1.
    /// </summary>
    public static class LongFrames
    {
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_LONGFRAMES") == "1";

        /// <summary>A long frame: this much over the usual one, and over a 30 fps frame's half again.</summary>
        const double OverMs = 10.0, OverShare = 1.6;
        const int LinesPerSecond = 3, LinesAtMost = 1500;
        const double SumEveryS = 60.0;

        static bool armed;
        static double usual = 16.0;
        static int lines, lineSecond, linesNow;
        static int gcWas; static double trafficWas;
        static Vector3 posWas; static bool posOk;
        static string scene = "";
        static readonly StringBuilder sb = new StringBuilder(512);
        static readonly List<CityWorld.TileTiming> tiles = new List<CityWorld.TileTiming>(4);

        // the minute's sums
        static double sumT, sumMs, lostMs; static int sumN, longN, longGc;
        static readonly double[] slotLost = new double[(int)PerfClock.Slot.COUNT];
        static double[] sysLost;
        static double[] sysUsual;
        static readonly double[] slotUsual = new double[(int)PerfClock.Slot.COUNT];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            SceneManager.sceneLoaded -= Loaded;
            SceneManager.sceneLoaded += Loaded;
            Loaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }

        static void Loaded(Scene s, LoadSceneMode m)
        {
            if (m == LoadSceneMode.Single) { Sum(); scene = s.name; posOk = false; }
            Apply();
        }

        /// <summary>The LAB row's flip: the clock's markers are put in the first time and stay (they cost what they
        /// cost only while a frame is being timed by someone); the lines stop at once.</summary>
        public static void Apply()
        {
            if (On == armed || !Application.isPlaying) return;
            if (On)
            {
                PerfClock.Install();
                if (!PerfClock.On) return;
                sysLost = new double[PerfClock.SystemMs.Length];
                sysUsual = new double[PerfClock.SystemMs.Length];
                gcWas = System.GC.CollectionCount(0);
                PerfClock.FrameDone += Frame;
                CityWorld.TileBuilt += Tile;
                Write("[LongFrame] on: every frame 10 ms and 1.6 times over the usual one is written down");
            }
            else
            {
                Sum();
                PerfClock.FrameDone -= Frame;
                CityWorld.TileBuilt -= Tile;
            }
            armed = On;
        }

        static void Tile(CityWorld.TileTiming t) { if (tiles.Count < 6) tiles.Add(t); }

        static void Write(string s) => Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "{0}", s);

        static string N(double v) => v.ToString(v < 9.95 ? "0.0" : "0", CultureInfo.InvariantCulture);

        // (called by PerfClock at the start of a frame, with the frame before it still in its tables)
        static void Frame(double ms, double outside)
        {
            int gc = System.GC.CollectionCount(0), gcs = gc - gcWas; gcWas = gc;
            MachineLoad.Tick();
            var cam = Camera.main;
            Vector3 pos = cam != null ? cam.transform.position : Vector3.zero;
            double speed = posOk && ms > 0.0 ? (pos - posWas).magnitude * 1000.0 / ms : 0.0;
            posWas = pos; posOk = cam != null;
            if (RaceFlow.Covering || cam == null) { tiles.Clear(); return; }   // (behind the loading screen; a menu)
            var sys = PerfClock.SystemMs; var slots = PerfClock.Slots;
            var ct = CityTraffic.Instance;   // (the traffic's physics steps time themselves)
            if (ct != null)
            {
                double st = ct.StepMsSum;
                if (st >= trafficWas && trafficWas > 0.0) slots[(int)PerfClock.Slot.TrafficFixed] = st - trafficWas;
                trafficWas = st;
            }
            sumN++; sumMs += ms; sumT += ms * 0.001;
            bool isLong = ms > usual + OverMs && ms > usual * OverShare;
            if (!isLong)
            {
                usual += (ms - usual) * 0.02;
                for (int i = 0; i < sys.Length; i++) sysUsual[i] += (sys[i] - sysUsual[i]) * 0.02;
                for (int i = 0; i < slots.Length; i++) slotUsual[i] += (slots[i] - slotUsual[i]) * 0.02;
            }
            else
            {
                usual += (System.Math.Min(ms, usual * 2.0) - usual) * 0.005;   // (a lasting change becomes the usual frame in time)
                longN++; lostMs += ms - usual; if (gcs > 0) longGc++;
                for (int i = 0; i < sys.Length; i++) if (sys[i] > sysUsual[i]) sysLost[i] += sys[i] - sysUsual[i];
                for (int i = 0; i < slots.Length; i++) if (slots[i] > slotUsual[i]) slotLost[i] += slots[i] - slotUsual[i];
                int now = (int)Time.realtimeSinceStartup;
                if (now != lineSecond) { lineSecond = now; linesNow = 0; }
                if (linesNow++ < LinesPerSecond && lines < LinesAtMost) { lines++; Write(Line(ms, outside, gcs, pos, speed)); }
            }
            tiles.Clear();
            if (sumT >= SumEveryS) Sum();
        }

        static string Line(double ms, double outside, int gcs, Vector3 pos, double speed)
        {
            sb.Length = 0;
            sb.Append("[LongFrame] ").Append(System.DateTime.Now.ToString("HH:mm:ss.ff", CultureInfo.InvariantCulture)).Append(' ').Append(scene).Append(' ')
              .Append(Mathf.RoundToInt(pos.x)).Append(',').Append(Mathf.RoundToInt(pos.z)).Append(' ').Append((int)System.Math.Min(speed, 999.0)).Append(" m/s: ")
              .Append(ms.ToString("0", CultureInfo.InvariantCulture)).Append(" ms (usual ").Append(usual.ToString("0", CultureInfo.InvariantCulture)).Append(") |");
            var sys = PerfClock.SystemMs;
            for (int i = 0; i < sys.Length; i++) if (sys[i] >= 1.0 && sys[i] > sysUsual[i] + 0.7) sb.Append(' ').Append(Short(PerfClock.SystemNames[i])).Append(' ').Append(N(sys[i]));
            if (outside >= 1.0) sb.Append(" outside ").Append(N(outside));
            sb.Append(" |");
            var slots = PerfClock.Slots;
            for (int i = 0; i < slots.Length; i++)
                if (i != (int)PerfClock.Slot.TrafficSwept && slots[i] >= 0.5 && slots[i] > slotUsual[i] + 0.3)
                    sb.Append(' ').Append(PerfClock.SlotNames[i].Replace(' ', '_')).Append(' ').Append(N(slots[i]));
            double inTile = 0.0;
            foreach (var t in tiles) if (!t.treeFrame) inTile += t.standUpMs;
            double after = slots[(int)PerfClock.Slot.TileStandUp] - inTile;   // (who hangs on a tile's arrival: road ages, signal heads)
            foreach (var t in tiles)
            {
                sb.Append(" (").Append(t.tx).Append(':').Append(t.tz);
                if (t.treeFrame) sb.Append(" trees ").Append(t.treeStep).Append(' ').Append(N(t.treeStepMs)).Append(')');
                else
                    sb.Append(" attach ").Append(N(t.attachMs)).Append(" of it cook ").Append(N(t.cookMs)).Append(", models ").Append(N(t.propsMs)).Append(" for ").Append(t.props)
                      .Append(", rest ").Append(N(System.Math.Max(0f, t.standUpMs - t.attachMs - t.propsMs))).Append(", ").Append(t.colliders).Append(" colliders)");
            }
            if (inTile > 0.0 && after >= 0.5) sb.Append(" (after them ").Append(N(after)).Append(')');
            if (gcs > 0) sb.Append(" | GC ").Append(gcs);
            // (the processors in the last second, and the cycles this thread got in the frame: few in a long frame = it was not let run, or it waited)
            sb.Append(" | processors ").Append(MachineLoad.AllPct.ToString("0", CultureInfo.InvariantCulture)).Append(" %, ours ").Append(MachineLoad.OwnPct.ToString("0", CultureInfo.InvariantCulture))
              .Append(" %, main thread ").Append(MachineLoad.MainMcycles.ToString("0", CultureInfo.InvariantCulture)).Append(" Mcycles");
            return sb.ToString();
        }

        /// <summary>"PostLateUpdate.PlayerUpdateCanvases" as a word he can read.</summary>
        static string Short(string n)
        {
            switch (n)
            {
                case "TimeUpdate.WaitForLastPresentationAndUpdateTime": return "card";
                case "Update.ScriptRunBehaviourUpdate": return "update";
                case "PreLateUpdate.ScriptRunBehaviourLateUpdate": return "late";
                case "FixedUpdate.ScriptRunBehaviourFixedUpdate": return "fixed";
                case "FixedUpdate.PhysicsFixedUpdate": return "physics";
                case "PostLateUpdate.PlayerUpdateCanvases": return "canvases";
                case "PostLateUpdate.FinishFrameRendering": return "render";
                case "PostLateUpdate.PresentAfterDraw": return "present";
                case "EarlyUpdate.UpdatePreloading": return "loading";
                default: int d = n.IndexOf('.'); return d >= 0 ? n.Substring(d + 1) : n;
            }
        }

        /// <summary>The minute's sum: how many, how much was lost, and to what (over each one's own usual).</summary>
        static void Sum()
        {
            if (armed && sumN > 0 && sumT > 5.0)
            {
                sb.Length = 0;
                sb.Append("[LongFrame] SUM ").Append(scene).Append(' ').Append(sumT.ToString("0", CultureInfo.InvariantCulture)).Append(" s, ").Append(sumN).Append(" frames, mean ")
                  .Append((sumMs / sumN).ToString("0.0", CultureInfo.InvariantCulture)).Append(" ms, usual ").Append(usual.ToString("0.0", CultureInfo.InvariantCulture)).Append("; long ")
                  .Append(longN).Append(", lost ").Append(lostMs.ToString("0", CultureInfo.InvariantCulture)).Append(" ms, with a memory clean-up ").Append(longGc).Append(" | by system:");
                Top(sysLost, i => Short(PerfClock.SystemNames[i]), 6);
                sb.Append(" | by job:");
                Top(slotLost, i => i == (int)PerfClock.Slot.TrafficSwept ? null : PerfClock.SlotNames[i].Replace(' ', '_'), 8);
                Write(sb.ToString());
            }
            sumT = sumMs = lostMs = 0.0; sumN = longN = longGc = 0;
            System.Array.Clear(slotLost, 0, slotLost.Length);
            if (sysLost != null) System.Array.Clear(sysLost, 0, sysLost.Length);
        }

        static void Top(double[] a, System.Func<int, string> name, int n)
        {
            var used = new HashSet<int>();
            for (int k = 0; k < n; k++)
            {
                int bi = -1;
                for (int i = 0; i < a.Length; i++) if (!used.Contains(i) && a[i] >= 1.0 && (bi < 0 || a[i] > a[bi])) bi = i;
                if (bi < 0) return;
                used.Add(bi);
                string s = name(bi);
                if (s == null) { n++; continue; }
                sb.Append(' ').Append(s).Append(' ').Append(a[bi].ToString("0", CultureInfo.InvariantCulture));
            }
        }
    }
}
