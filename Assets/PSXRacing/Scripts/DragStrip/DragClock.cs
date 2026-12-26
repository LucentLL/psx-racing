using System;

namespace PSXRacing
{
    /// <summary>
    /// THE STRIP'S TREE AND ITS CLOCK (dragtree-1225), for one pair of lanes. No Unity in here: the run (<see cref="DragRun"/>) tells
    /// it after every physics step where each car's front axle stands, and asks what the lamps show.
    ///
    /// As a strip times a run: a light beam across the lane at the start, 1.5 inches over the road, broken by the front tire. The
    /// clock of a lane starts when the tire LEAVES that beam, not at green, and every beam down the track stops it when the tire
    /// REACHES it; so a car has a foot of roll before its time starts. The reaction is counted apart, from green to that same moment:
    /// a tire that leaves before green lights the red lamp. Between two steps the crossing is read off the line between them, good
    /// to a thousandth of a second.
    /// </summary>
    public sealed class DragClock
    {
        public const float BeamHeight = 0.038f, PreStageBack = 0.178f, Foot = 0.3048f, MphPerMps = 2.2369363f;
        /// <summary>The beams down the track, feet. The two traps are the last 66 feet before the eighth and the quarter.</summary>
        public static readonly int[] Beams = { 60, 330, 594, 660, 1000, 1254, 1320 };
        public const int B60 = 0, B330 = 1, B594 = 2, B660 = 3, B1000 = 4, B1254 = 5, B1320 = 6;

        [Flags] public enum Lamp { None = 0, PreStage = 1, Stage = 2, Amber1 = 4, Amber2 = 8, Amber3 = 16, Green = 32, Red = 64 }
        public const int Lamps = 7;

        public sealed class Lane
        {
            internal double x = double.NaN, half = 0.15;
            public bool Pre { get; internal set; }
            public bool Staged { get; internal set; }
            /// <summary>When the tire left the start beam once the tree was running; NaN before.</summary>
            public double Left { get; internal set; } = double.NaN;
            public bool Red { get; internal set; }
            /// <summary>Out of the race for another reason (over the line, stopped).</summary>
            public string Out;
            readonly double[] at = new double[Beams.Length];
            internal void Clear() { Left = double.NaN; Red = false; Out = null; for (int i = 0; i < at.Length; i++) at[i] = double.NaN; }
            internal Lane() { Clear(); }
            internal double At(int beam) => at[beam];
            internal void Reached(int beam, double t) { if (double.IsNaN(at[beam])) at[beam] = t; }
            public bool Gone => !double.IsNaN(Left);
            public bool Finished => !double.IsNaN(at[B1320]);
            /// <summary>Seconds from leaving the start beam to a beam down the track; NaN until it was reached.</summary>
            public double Et(int beam) => at[beam] - Left;
            public double Mph(int from, int to) => (Beams[to] - Beams[from]) * Foot / (at[to] - at[from]) * MphPerMps;
            public double EighthMph => Mph(B594, B660);
            public double QuarterMph => Mph(B1254, B1320);
        }
        public readonly Lane[] lane = { new Lane(), new Lane() };

        /// <summary>The heads-up tree: the three ambers together and green 0.4 s later. The full tree: one after the other, half a second each.</summary>
        public bool HeadsUp;
        /// <summary>When the first amber lights (NaN: the tree is not running).</summary>
        public double FirstAmber { get; private set; } = double.NaN;
        public double Green => FirstAmber + (HeadsUp ? 0.4 : 1.5);
        public bool Running => !double.IsNaN(FirstAmber);

        /// <summary>Between two runs: lamps out, times gone.</summary>
        public void Reset() { FirstAmber = double.NaN; lane[0].Clear(); lane[1].Clear(); }
        /// <summary>The tree is let go; its first amber lights at this moment.</summary>
        public void Drop(double firstAmber) { FirstAmber = firstAmber; }

        /// <summary>Half the length of the tire at the beam's height, m.</summary>
        public static double HalfTire(double radius) => Math.Sqrt(Math.Max(1e-4, 2.0 * radius * BeamHeight - BeamHeight * BeamHeight));

        /// <summary>After a physics step. x: metres of the front axle past the start beam. A lane with nobody in it: NaN.</summary>
        public void Step(int which, double was, double now, double x, double radius)
        {
            var l = lane[which]; double x0 = l.x; l.x = x;
            if (double.IsNaN(x)) { l.Pre = l.Staged = false; return; }
            double h = l.half = HalfTire(radius);
            l.Pre = Math.Abs(x + PreStageBack) < h; bool inBeam = Math.Abs(x) < h;
            if (Running && !l.Gone && !double.IsNaN(x0) && x - h >= 0.0 && x0 - h < 0.0)
            {
                l.Left = was + (now - was) * Part(x0, x, h);
                l.Red = l.Left < Green;
            }
            l.Staged = inBeam;
            if (!l.Gone || double.IsNaN(x0)) return;
            for (int i = 0; i < Beams.Length; i++)
            {
                double d = Beams[i] * Foot - h;
                if (x >= d && x0 < d) l.Reached(i, was + (now - was) * Part(x0, x, d));
            }
        }
        static double Part(double a, double b, double at) => b - a < 1e-9 ? 1.0 : Math.Min(1.0, Math.Max(0.0, (at - a) / (b - a)));

        public double Reaction(int which) => lane[which].Left - Green;

        /// <summary>The lamps of one side of the tree. A lane that left too early has its red at once and gets no green.</summary>
        public Lamp Shown(int which, double now)
        {
            var l = lane[which]; var on = Lamp.None;
            if (l.Pre) on |= Lamp.PreStage;
            if (l.Staged) on |= Lamp.Stage;
            if (!Running) return on;
            if (l.Red && now >= l.Left) return on | Lamp.Red;
            double t = now - FirstAmber;
            if (t < 0.0) return on;
            if (now >= Green) return on | Lamp.Green;
            if (HeadsUp) return on | Lamp.Amber1 | Lamp.Amber2 | Lamp.Amber3;
            return on | (t < 0.5 ? Lamp.Amber1 : t < 1.0 ? Lamp.Amber2 : Lamp.Amber3);
        }

        /// <summary>0 or 1 = the lane that won, -1 = nobody, or not decided yet. The first to the finish wins; a red light loses
        /// to anything but an earlier red light.</summary>
        public int Winner
        {
            get
            {
                var a = lane[0]; var b = lane[1];
                bool foulA = a.Red || a.Out != null, foulB = b.Red || b.Out != null;
                if (foulA && foulB) return a.Red && b.Red ? (a.Left <= b.Left ? 1 : 0) : a.Red ? 1 : b.Red ? 0 : -1;
                if (foulA) return b.Finished ? 1 : -1;
                if (foulB) return a.Finished ? 0 : -1;
                if (a.Finished && b.Finished) return a.At(B1320) <= b.At(B1320) ? 0 : 1;
                return -1;
            }
        }
        /// <summary>Seconds between the two at the finish line, reaction and all.</summary>
        public double Margin => Math.Abs(lane[0].At(B1320) - lane[1].At(B1320));
        /// <summary>Nothing more will come of this run.</summary>
        public bool Over => (lane[0].Finished || lane[0].Out != null) && (lane[1].Finished || lane[1].Out != null);
    }
}
