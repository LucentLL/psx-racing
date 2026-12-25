using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// SOUND MIX 2 (12-25): WHAT A TYRE SAYS, by how it slips. The owner: "tire screech was under utilized unless I heavily
    /// brake". One voice for the whole car began at 85 % of the grip and stayed small in a corner. Now each axle speaks for
    /// itself, with one of four recordings for each way a tyre lets go, and they add up:
    ///   scrub  the tyre nears its limit in a corner, still rolling: soft at first, from 70 % of its grip
    ///   slide  it goes sideways: louder the faster the rubber moves over the road
    ///   lock   it stands still under the brake or the handbrake: lower, and it falls with the speed
    ///   spin   it turns faster than the road: higher
    /// Louder with the load on the wheel and with speed, far quieter in the wet, silent on grass and earth.
    /// The levels are LUFS as heard from close behind (<see cref="SoundTable"/> has the cameras). Pure arithmetic, no scene:
    /// the car, its rivals and tools/sound-mix-report.mjs use the same.
    /// </summary>
    public struct Screech
    {
        public const float OnsetStreet = 0.70f, OnsetSlick = 0.80f;
        public const float ScrubFrom = -36f, ScrubFull = -20f;
        public const float SlideFrom = -23f, SlideFull = -13f, SlideAt = 7f;
        public const float LockFrom = -20f, LockFull = -10.5f, LockAt = 16f;
        public const float SpinFrom = -22f, SpinFull = -10f, SpinAt = 9f;
        /// <summary>A wet road keeps this much of it.</summary>
        public const float WetDb = -13f;

        /// <summary>Loudness as amplitude (0 = silent) and pitch of the four.</summary>
        public float scrub, slide, lockUp, spin;
        public float scrubP, slideP, lockP, spinP;
        /// <summary>-1 = all of it on the left wheel, 1 = on the right.</summary>
        public float side;

        /// <summary>One tyre on the ground.</summary>
        public struct Tyre
        {
            /// <summary>Share of its grip used, 0..1; rubber over the road along the wheel and across it, m/s; load over what
            /// the wheel carries at rest.</summary>
            public float use, along, across, load, wet;
            /// <summary>On something hard; stands still or turns too fast (else its rubber moves along by braking).</summary>
            public bool hard, spins;
        }

        static float Lin(float db) => Mathf.Pow(10f, db * 0.05f);
        /// <summary>From nothing at a standstill of the rubber to a level that rises with its speed.</summary>
        static float Moving(float mps, float from, float full, float at) =>
            mps < 0.05f ? 0f : Lin(Mathf.Lerp(from, full, Mathf.Sqrt(Mathf.Clamp01(mps / at)))) * Mathf.Clamp01((mps - 0.05f) / 1.2f);

        /// <summary>The two tyres of an axle together. <paramref name="turn"/> 0..1: how much of a corner this is (a tyre near its limit
        /// under brakes alone only hisses).</summary>
        public static Screech Axle(in Tyre l, in Tyre r, float speed, float turn, float onset)
        {
            var a = One(l, speed, turn, onset); var b = One(r, speed, turn, onset);
            float la = a.scrub + a.slide + a.lockUp + a.spin, lb = b.scrub + b.slide + b.lockUp + b.spin, all = la + lb;
            Screech s = la >= lb ? a : b;
            s.scrub = Mathf.Max(a.scrub, b.scrub); s.slide = Mathf.Max(a.slide, b.slide);
            s.lockUp = Mathf.Max(a.lockUp, b.lockUp); s.spin = Mathf.Max(a.spin, b.spin);
            s.side = all > 1e-5f ? (lb - la) / all : 0f;
            return s;
        }

        static Screech One(in Tyre t, float speed, float turn, float onset)
        {
            var s = new Screech { scrubP = 1f, slideP = 1f, lockP = 1f, spinP = 1f };
            // parking is silent (a wheel that spins is not parking)
            float goes = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2.5f, 6.5f, speed));
            if (!t.hard) return s;
            float all = Lin(Mathf.Clamp(6f * Mathf.Log10(Mathf.Max(t.load, 0.05f)), -9f, 2f)
                            + Mathf.Clamp(7f * Mathf.Log10(Mathf.Max(t.spins ? Mathf.Max(speed, Mathf.Abs(t.along)) : speed, 1f) / 20f), -5f, 2f) + WetDb * Mathf.Clamp01(t.wet));
            float q = Mathf.Clamp01((t.use - onset) / (1f - onset));
            if (q > 0f)
            {
                s.scrub = Lin(Mathf.Lerp(ScrubFrom, ScrubFull, Mathf.Pow(q, 0.8f))) * Mathf.Clamp01(q * 12f) * Mathf.Lerp(0.45f, 1f, turn) * all * goes;
                s.scrubP = 0.90f + 0.12f * q + 0.04f * Mathf.Clamp01(speed / 50f);
            }
            float across = Mathf.Abs(t.across), along = Mathf.Abs(t.along);
            s.slide = Moving(across, SlideFrom, SlideFull, SlideAt) * all * goes;
            s.slideP = 0.93f + 0.17f * Mathf.Clamp01(across / 9f);
            if (t.spins)
            {
                // (a burnout on the spot is heard: the wheel's own speed counts, not the car's)
                s.spin = Moving(along, SpinFrom, SpinFull, SpinAt) * all * Mathf.Max(goes, Mathf.Clamp01(along / 3f));
                s.spinP = 0.98f + 0.24f * Mathf.Clamp01(along / 14f);
            }
            else
            {
                s.lockUp = Moving(along, LockFrom, LockFull, LockAt) * all * goes;
                s.lockP = 0.84f + 0.20f * Mathf.Clamp01(speed / 36f);
            }
            return s;
        }

        /// <summary>Toward the level now: quick to come (a flick is heard), slower to go: no chatter on a rough road.</summary>
        public void Ease(in Screech to, float dt)
        {
            float up = 1f - Mathf.Exp(-dt / 0.045f), down = 1f - Mathf.Exp(-dt / 0.16f), p = 1f - Mathf.Exp(-dt / 0.09f);
            scrub += (to.scrub - scrub) * (to.scrub > scrub ? up : down);
            slide += (to.slide - slide) * (to.slide > slide ? up : down);
            lockUp += (to.lockUp - lockUp) * (to.lockUp > lockUp ? up : down);
            spin += (to.spin - spin) * (to.spin > spin ? up : down);
            if (scrubP == 0f) { scrubP = to.scrubP; slideP = to.slideP; lockP = to.lockP; spinP = to.spinP; }
            if (to.scrub > 0f) scrubP += (to.scrubP - scrubP) * p;
            if (to.slide > 0f) slideP += (to.slideP - slideP) * p;
            if (to.lockUp > 0f) lockP += (to.lockP - lockP) * p;
            if (to.spin > 0f) spinP += (to.spinP - spinP) * p;
            side += (to.side - side) * p;
        }

        public float Sum => Mathf.Sqrt(scrub * scrub + slide * slide + lockUp * lockUp + spin * spin);
    }
}
