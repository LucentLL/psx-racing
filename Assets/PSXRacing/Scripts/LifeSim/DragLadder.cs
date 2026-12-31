using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE LADDER OF A DRAG EVENT (dragevent-1230; the owner, 2026-12-30: "It would be nice to see drag racing events included. They can have same
    /// categories."): eight cars, two at a time, the loser is out, three rounds. Same tree for both, the first at the line has won, no handicap.
    ///
    /// The pairs are set by what the cars promise over the quarter mile, as the strips do it: the quickest meets the slowest of the eight, and the two
    /// quickest can only meet in the last round. Everybody else's runs are worked out from the event and its running, so the ladder is the same however
    /// often it is drawn, and a saved career only has to know how far he has come (<see cref="EventEntry.dragWon"/>).
    /// Nothing of a scene in here: the pages, the strip and the tests all use this one.
    /// </summary>
    public sealed class DragLadder
    {
        public const int Cars = 8, Rounds = 3;

        /// <summary>One of the eight.</summary>
        public sealed class Racer
        {
            public CarSpec spec; public string name = ""; public bool you;
            /// <summary>0 = new here, 1 = the best at this strip (DragRival.skill).</summary>
            public float skill;
            /// <summary>What the car promises over the quarter mile, s.</summary>
            public float dial;
            /// <summary>His place among the eight by that, 1 = the quickest.</summary>
            public int seed;
        }
        /// <summary>One pair of a round: a in the upper line of the ladder, b in the lower one. won: 0 = a, 1 = b, -1 = not run yet.</summary>
        public sealed class Pair
        {
            public Racer a, b; public int won = -1;
            /// <summary>What they ran; 0 = no time (a red light, or it has not been run).</summary>
            public float etA, etB; public bool redA, redB;
            public Racer Winner => won == 0 ? a : won == 1 ? b : null;
            public bool Has(Racer r) => r != null && (a == r || b == r);
            public Racer Other(Racer r) => a == r ? b : a;
        }

        /// <summary>The eight, the quickest first.</summary>
        public readonly List<Racer> racers = new List<Racer>();
        /// <summary>The rounds: four pairs, two, one.</summary>
        public readonly Pair[][] round = { new Pair[4], new Pair[2], new Pair[1] };
        public Racer You { get; private set; }
        /// <summary>The round he runs next, 0 to 2; Rounds = he has won all of them; -1 = he is out.</summary>
        public int Now { get; private set; }
        /// <summary>His pair of a round, or null when he never came so far.</summary>
        public Pair His(int r) { if (r >= 0 && r < Rounds) foreach (var p in round[r]) if (p != null && p.Has(You)) return p; return null; }
        /// <summary>Whom he meets in the round he runs next; null: nobody, it is over.</summary>
        public Racer Next { get { var p = Now >= 0 && Now < Rounds ? His(Now) : null; return p != null ? p.Other(You) : null; } }
        /// <summary>Who won the event, as far as it is known.</summary>
        public Racer Champion => round[Rounds - 1][0]?.Winner;

        // (1 to 8 from the top of the ladder: the two quickest are at its two ends)
        static readonly int[] Slots = { 0, 7, 3, 4, 2, 5, 1, 6 };

        /// <summary>The ladder as it stands. his: the seconds his car promises; NaN = nobody of his is in it (the board, before he has gone there): eight others run.</summary>
        public static DragLadder Of(EventDef ev, int edition, EventEntry e, CarSpec car, float his)
        {
            var me = new DragLadder(); bool in8 = !float.IsNaN(his); var rng = new System.Random(Seed(ev.id, edition, 0)); var f = Events.FieldFor(ev, edition, 0); var names = Names(rng, Cars);
            for (int i = 0; i < f.cars.Count && me.racers.Count < Cars - 1; i++)
                me.racers.Add(new Racer { spec = f.cars[i], name = names[i], skill = SkillOf(f.skills[i]), dial = Quarter(f.cars[i].hp, f.cars[i].kg, f.cars[i].drv) });
            // (too few cars in the catalog for a rule, which no rule has: the last ones come twice, with other drivers)
            for (int i = 0; me.racers.Count > 0 && me.racers.Count < Cars - 1; i++) { var c = me.racers[i]; me.racers.Add(new Racer { spec = c.spec, name = names[me.racers.Count], skill = c.skill, dial = c.dial + 0.05f }); }
            me.racers.Sort((a, b) => a.dial != b.dial ? a.dial.CompareTo(b.dial) : string.CompareOrdinal(a.name, b.name));
            if (in8)
            {
                me.You = new Racer { spec = car, name = "YOU", you = true, dial = his }; int at = e != null && e.dragSeed > 0 ? e.dragSeed - 1 : me.racers.FindIndex(r => r.dial > his); if (at < 0) at = me.racers.Count;
                me.racers.Insert(Mathf.Min(at, me.racers.Count), me.You);
            }
            else if (f.cars.Count > 0) { var c = me.racers[me.racers.Count - 1]; me.racers.Add(new Racer { spec = c.spec, name = names[Cars - 1], skill = c.skill, dial = c.dial + 0.1f }); }
            for (int i = 0; i < me.racers.Count; i++) me.racers[i].seed = i + 1;
            me.Run(ev, edition, e); return me;
        }

        void Run(EventDef ev, int edition, EventEntry e)
        {
            if (racers.Count < Cars) return; int place = Events.PlaceOf(e, 0), won = e != null ? e.dragWon : 0; bool over = place != Events.Pending; Now = You == null || over && place != 1 ? -1 : Mathf.Min(won, Rounds);
            var line = new Racer[Cars]; for (int i = 0; i < Cars; i++) line[i] = racers[Slots[i]];
            for (int r = 0; r < Rounds; r++)
            {
                var next = new Racer[line.Length / 2];
                for (int i = 0; i < next.Length; i++)
                {
                    var p = round[r][i] = new Pair { a = line[2 * i], b = line[2 * i + 1] }; if (p.a == null || p.b == null) continue;
                    if (p.Has(You))
                    {
                        bool top = p.a == You; float et = Time(e?.dragEt, r), other = Time(e?.dragHis, r); p.etA = top ? et : other; p.etB = top ? other : et; bool gone = r < won || r == won && over && place != Events.NoShow;
                        if (gone) p.won = (r < won) == top ? 0 : 1;
                    }
                    else Race(p, new System.Random(Seed(ev.id, edition, 17 + r * 8 + i)));
                    next[i] = p.Winner;
                }
                line = next;
            }
        }
        static float Time(List<float> l, int r) => l != null && r < l.Count ? l[r] : 0f;

        /// <summary>Two of the others against each other, by the same tree and the same rule as his runs.</summary>
        internal static void Race(Pair p, System.Random rng)
        {
            float Roll(float a, float b) => a + (b - a) * (float)rng.NextDouble();
            bool Go(Racer x, out float et, out float at)
            {
                // (the same seven runs: the best driver 3 % under what his car promises, the worst 7 % over it)
                et = x.dial * (0.97f + (1f - x.skill) * 0.10f + Roll(-0.005f, 0.005f)); float reaction = Mathf.Clamp(Mathf.Lerp(0.74f, 0.46f, x.skill) + Roll(-0.04f, 0.04f), 0.45f, 0.75f); bool red = rng.NextDouble() < 0.04; if (red) reaction = -Roll(0.02f, 0.12f);
                at = red ? 1000f - reaction : reaction + et; return red;   // (a red light loses to anything but an earlier one)
            }
            p.redA = Go(p.a, out p.etA, out float a0); p.redB = Go(p.b, out p.etB, out float b0); p.won = a0 <= b0 ? 0 : 1;
        }

        // ---- what a car promises --------------------------------------------------------------------------------------------
        /// <summary>The quarter mile of a car on this track, s: what its driven tires hold, then what its engine gives (DragLine.Pull). How much of the
        /// engine reaches the road is measured, 12-31: rivals driven against him ran 0.9 to 2.5 s slower than the 0.76 of the line's own pairs had promised here, at
        /// the trap speeds of 0.5 to 0.55, and the sheet showed the other pairs too quick beside his slips. A number on paper: nobody drives by it.</summary>
        public static float Quarter(float hp, float kg, string drv)
        {
            const float Dt = 0.02f; float v = 0f, x = 0f, t = 0f; if (hp < 5f || kg < 100f) return 30f; var key = (hp, kg, drv); if (quarters.TryGetValue(key, out float known)) return known;
            while (x < DragSite.QuarterMile && t < 60f) { v = Mathf.Max(0.5f, v + DragLine.Pull(hp, kg, drv, v, 0.53f) * Dt); x += v * Dt; t += Dt; }
            if (quarters.Count > 4000) quarters.Clear(); return quarters[key] = t;
        }
        /// <summary>(worked out once a car: the board's page asks for whole fields of them)</summary>
        static readonly Dictionary<(float, float, string), float> quarters = new Dictionary<(float, float, string), float>();
        /// <summary>The road races' skill (0.80 to 1.05) as a driver's at the strip (0 to 1).</summary>
        public static float SkillOf(float race) => Mathf.Clamp01((race - 0.80f) / 0.20f);

        // ---- places ---------------------------------------------------------------------------------------------------------
        /// <summary>Out after so many rounds won: 1 = he has won it, 2 = lost the last run, 3 = both who lost a semifinal, 5 = out in the first round.</summary>
        public static int PlaceAfter(int won) => won >= 3 ? 1 : won == 2 ? 2 : won == 1 ? 3 : 5;
        /// <summary>"ROUND 1", "SEMIFINAL", "FINAL".</summary>
        public static string RoundWord(int r) => r <= 0 ? "ROUND 1" : r == 1 ? "SEMIFINAL" : "FINAL";
        /// <summary>What a place at the end is called.</summary>
        public static string PlaceWord(int place) => place == 1 ? "WINNER" : place == 2 ? "RUNNER-UP" : place == 3 ? "OUT IN THE SEMIFINAL" : "OUT IN ROUND 1";

        static int Seed(string id, int edition, int n)
        {
            unchecked { int h = (int)2166136261; foreach (char c in id ?? "") h = (h ^ c) * 16777619; h = (h ^ (edition + 101)) * 16777619; h = (h ^ (n + 31)) * 16777619; return h & 0x7fffffff; }
        }
        static List<string> Names(System.Random rng, int count)
        {
            var left = new List<string>(CarMeets.Aliases); var res = new List<string>(); while (res.Count < count && left.Count > 0) { int k = rng.Next(left.Count); res.Add(left[k]); left.RemoveAt(k); }
            return res;
        }
    }
}
