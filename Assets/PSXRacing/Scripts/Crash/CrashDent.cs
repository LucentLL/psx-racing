using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// DAMAGE-1224 (owner, slide deck 12-24: "code handling damage for vehicles, including getting crushed").
    /// ONE BLOW'S SHAPE, carried by the Incident that made it (DamageLedger): where it met the body, which way it
    /// pushed, how deep, how wide. Box frame: the body box's centre is the origin, x right, y up, z to the nose,
    /// metres. The same list gives the same body on every machine and in every view (the garage, the replay, the
    /// drive), and it is saved with the incident; nothing else about the shape is.
    /// </summary>
    [Serializable]
    public struct Dent
    {
        /// <summary>The contact patch's middle, and the push into the car (unit).</summary>
        public Vector3 p, d;
        /// <summary>How far the metal went back; the patch's half width and half height.</summary>
        public float depth, a, b;
        /// <summary>How far into the body the crush runs (0: 2.4 x the depth). A squeeze runs to the middle.</summary>
        public float reach;
        /// <summary>The folds' own numbers.</summary>
        public float seed;
        /// <summary>1 = one side of a squeeze (its folds run deeper); 2 = the groove of a scrape (none, bare metal all along).</summary>
        public int kind;
        /// <summary>The colour of what it was struck by, 0x1RRGGBB; 0 = not known (a save from before 12-25).</summary>
        public int tint;

        public bool Solid => depth > 0.004f;
    }

    /// <summary>
    /// What a blow does to a point of the body. Pure arithmetic on the rest shape, safe off the main thread.
    ///
    /// Metal in front of the contact goes back to it; behind it the panel is compressed over 2.4 x the depth
    /// (u = depth x (1 - s/L)^2: at s = 0 the face lies flat against what it met, at s = L it has not moved).
    /// Sheet metal does not shorten: the length it lost stands up in folds across the push - more of them where the
    /// compression is higher, out of the panel rather than into it (the bonnet rises, the wings spread). A panel the
    /// push meets square on (a door) has no length to lose: it goes in as a dish with creases.
    /// </summary>
    public struct DentField
    {
        public Vector3 P, D, U, V;
        public float d, a, b, fa, fb, L, s0, seed, fold, foldM, wear;
        public bool groove, crush;
        /// <summary>A nose or tail hit (<see cref="Fold"/>) and a car on its roof (<see cref="Lean"/>).</summary>
        public bool ends, roof;
        /// <summary>Struck from behind: the sheet that folds is the trunk's lid, whatever this car's mesh says of its bonnet.</summary>
        public bool tail;
        /// <summary>...how high that lid lies (box frame).</summary>
        public float deck;
        /// <summary>The kind of skin a place counts as in this blow (<see cref="CrashSource.part"/>).</summary>
        public int Kind(int part, Vector3 x, int trunk = 0) => !tail ? part : trunk == 1 ? 1 : 2;
        /// <summary>The trunk's lid is a sheet of its own here (<see cref="TrunkLine"/>); a hatch: its glass keeps it straight, it springs open in one piece.</summary>
        public bool cutLid, hatch;
        /// <summary>The skin of the tail is a piece of its own as well (<see cref="TrunkLine.seam"/>): its struck end comes off its clips.</summary>
        public bool cutCover;
        float asked;      // (the blow's own depth, before this car's tail had its say)
        /// <summary>How much of the last push was the lid's own way, off the body under it.</summary>
        public Vector3 rose;
        /// <summary>By PLACE, not by which way a face looks (that jumps from corner to corner, and the lid was crumpled paper): 1 on
        /// the lid between the feet of a wing, 0 beside it and a hand below its edge: the lid stands up off the panel with the
        /// lamps, which are hard plastic and do not stretch.</summary>
        float TrunkLid(Vector3 x) => (1f - Mathf.Clamp01((Mathf.Abs(x.x) - 0.50f) / 0.16f)) * Mathf.Clamp01((x.y - deck + 0.10f) / 0.09f);
        /// <summary>Whether the point just pushed lies on a fold line (0..1).</summary>
        public float line;
        /// <summary>...how far behind the first metal it lies, and that line.</summary>
        public float sat, lineS;
        // the fold lines, metres behind the first metal: the end of the bumper's own depth, first ridge, valley, second ridge; how high each stands;
        // how far the car is shortened at the first, the middle and the last of it
        float sE, s1, sV, s2, sK, sH, hE, h1, hV, h2, dE, dK, sL, slantF, slantR, sB, hB, hL;
        float topY, beltY;
        /// <summary>How much harder the blow was than this nose lets in (<see cref="CrashWork.BoxIn"/>): its bonnet folds by the blow, or it
        /// would stay shut at any speed (the car with lamp boxes just ahead of its wheels, 12-26).</summary>
        public float more;
        // a struck tail: how far one end of its bumper hangs, how much further the middle goes in than the ends
        float sag, bow, aside;

        /// <summary>
        /// HOW MUCH OF ITS RISE A BONNET HAS THERE, across the car (coordinator, 12-25: struck beside its middle it stood up as a
        /// pointed cone, at a pole as a peak). It is one stiff sheet: struck at one side it tilts, straight from that edge down to
        /// the far one; struck in its middle by something narrow it still comes up over its whole width.
        /// </summary>
        float Sheet(Vector3 x, float u)
        {
            float mid = 1f - 0.35f * Mathf.Clamp01((Mathf.Abs(u) - a) / 0.75f);
            return Mathf.Lerp(mid, Mathf.Clamp01((x.x * Mathf.Sign(P.x) + 0.66f) / 1.30f), aside);
        }

        public const float ReachPerDepth = 2.4f;
        /// <summary>One fold, metres of panel (rest shape): bonnets and wings buckle a hand or two apart.</summary>
        public const float FoldM = 0.31f;

        public static DentField Of(Dent k)
        {
            var f = new DentField { P = k.p, D = k.d.normalized, d = k.depth, asked = k.depth, a = k.a, b = k.b, seed = k.seed, more = 1f };
            // across = level where the push is level; a push from above has the car's own sides
            Vector3 up = Mathf.Abs(f.D.y) < 0.8f ? Vector3.up : Vector3.forward;
            f.U = Vector3.Cross(up, f.D).normalized;
            f.V = Vector3.Cross(f.D, f.U);
            f.L = k.reach > 0f ? Mathf.Max(k.reach, 1.3f * k.depth) : ReachPerDepth * k.depth;
            f.fa = 0.14f + 1.1f * k.depth;
            f.fb = 0.12f + 0.9f * k.depth;
            f.crush = k.kind == 1;
            f.fold = Mathf.Clamp01((k.depth - 0.015f) / 0.10f) * (k.kind == 1 ? 0.85f : 1f);
            f.foldM = k.kind == 1 ? 2.1f * FoldM : FoldM;      // a squeezed roof bows in one or two long humps, not in scallops
            // (pressed, not dragged: it scuffs less than a scrape does, and the deeper the more)
            f.wear = Mathf.Clamp(k.depth / 0.40f + 0.18f, 0f, 0.58f);
            // (two cars that only brushed leave each other's paint in a few lines; bare metal takes the push of a wall)
            if (k.kind == 2) { f.groove = true; f.fold = 0f; f.fa = 0.22f; f.fb = 0.10f; f.wear = Mathf.Lerp(0.52f, 1f, (k.depth - DentRules.GrazeDepth) / 0.010f); }
            f.ends = Mathf.Abs(f.D.z) > 0.7f && k.kind == 0;
            f.roof = f.D.y < -0.7f && k.kind == 0;
            f.tail = f.ends && f.D.z > 0f;
            f.Fit(f.D.z < 0f ? 1.20f : 0.75f, 0.55f, 0.10f);
            return f;
        }

        /// <summary>
        /// STEEL BUCKLES, IT DOES NOT CRUMPLE LIKE CLOTH (coordinator, 12-25: 30 mph looked almost as bad as 45, both in soft waves).
        /// A bonnet is a flat sheet held at its far edge: pushed on its near edge it stays flat until it gives along ONE line
        /// straight across, and only a much harder hit makes a second. By depth: up to 0.37 m (25 mph into a wall) it stays shut and
        /// goes back with the nose, a shallow buckle across it (coordinator, 12-26: "a fender bender must not open the hood"); from there to 0.45 m (31) one
        /// fold comes up across the lid; at 0.54 m (45) there are two with a valley between them.
        /// <paramref name="lid"/>: from the first metal to the window's foot, measured on this car; <paramref name="top"/> and
        /// <paramref name="belt"/>: the roof's and the belt line's height (box frame).
        /// </summary>
        public void Fit(float lid, float top, float belt, float axle = 0f)
        {
            topY = top; beltY = belt;
            sH = Mathf.Clamp(lid, 0.25f, 1.5f);
            // (a trunk's lid is thin and has nothing behind it: it buckles in a hit from behind at half the depth, 12-25: a car
            // struck at 40 mph stood there with a straight tail)
            float q = sH / 1.2f, blow = d * more, one = Smooth(0.37f, 0.45f, blow); two = Smooth(0.44f, 0.53f, blow);
            // (the first guess, before the car was measured, took every tail for one without a lid: 35 and 45 mph were the same 14 inches)
            if (tail && cutCover) d = asked;
            float raw = d;
            if (tail && cutLid && !hatch) d = Mathf.Min(d, (cutCover ? 0.70f : 0.62f) * sH);      // (a short trunk: past that its lid would lie on itself)
            // (no lid to spring open: past 30 mph the frame horns take the rest, the glass behind stays where it was)
            if (tail && !cutLid && d > 0.30f) d = 0.30f + 0.35f * (d - 0.30f);
            if (tail) { one = Smooth(0.14f, 0.28f, d); two = 0f; }      // (one fold across a trunk's lid, there is no room for a second)
            if (tail) q = Mathf.Max(q, 0.62f);
            sE = 0.22f * q; s2 = Mathf.Lerp(0.64f, 0.88f, two) * q;
            s1 = 0.36f * s2; sV = 0.68f * s2;
            // (never past its own end: on a car with a short tail the push broke off to nothing there and tore the hatch open, 12-25)
            sL = Mathf.Max(sH, 2.2f * d); sK = Mathf.Min(Mathf.Lerp(s2, sV, two) * sL / sH, 0.70f * sL);
            dE = d - Mathf.Min(0.75f * sE, 0.55f * d); dK = 0.36f * dE;
            hE = (0.010f * Mathf.Clamp01((d - 0.05f) / 0.15f) + 0.040f * Smooth(0.35f, 0.45f, blow)) * q;
            h2 = Mathf.Lerp(0.026f * Smooth(0.14f, 0.28f, d), Mathf.Lerp(0.155f, 0.175f, two), one) * q;
            sag = bow = roll = 0f;
            // (55 mph, 12-29: it was the 45 mph nose to the last point. The two folds stand up steeper, the front edge comes up with them)
            float three = !tail && CrashShape.Front ? Smooth(0.66f, 0.82f, blow) : 0f;
            if (three > 0f) { hE += 0.030f * q * three; h2 += 0.075f * q * three; }
            if (tail)
            {
                // struck from behind: the latch is torn out, the lid's rear edge stands up, more on one side, and from about 35 mph
                // the sheet folds in its middle; the bumper hangs down at one end
                float hard = Smooth(0.26f, 0.44f, raw);
                hE = 0.034f * one + 0.045f * hard; h2 = (cutLid ? 0.045f : 0.11f) * one + 0.105f * hard;
                sag = 0.060f * one + 0.045f * hard; bow = Mathf.Min(0.3f * d, 0.10f) * one;
                roll = (Noise(seed * 9.1f, 0.5f, 5f) > 0.5f ? 0.55f : -0.55f) * one;
                if (hatch) { hE = 0.045f * one + 0.060f * hard; h2 = hE * (1f - s2 / sH); }
                // (a lid nobody has cut out of this car's body is held all round: it bulges a little, it does not stand up. 12-25:
                // the Charger's deck was a rubber hump, the Civic's roof tore along the hatch)
                if (!cutLid) { hE *= 0.16f; h2 *= 0.16f; }
            }
            h1 = Mathf.Lerp(Mathf.Lerp(hE, h2, 0.36f), (0.145f + 0.060f * three) * q, two); hV = Mathf.Lerp(Mathf.Lerp(hE, h2, 0.68f), 0.035f * q, two);
            if (tail) { h1 = Mathf.Lerp(hE, h2, 0.36f); hV = Mathf.Lerp(hE, h2, 0.68f); }
            if (nose && !tail) { float q2 = Mathf.Lerp(liftK.x, liftK.y, two); hE *= q2; h1 *= q2; hV *= q2; h2 *= q2; }
            sB = Mathf.Clamp(axle > 0f ? axle - 0.05f : 0.62f * sH, 0.35f, sH - 0.15f);
            hB = tail ? 0.055f * Smooth(0.24f, 0.44f, d) + (cutCover ? 0.045f * Smooth(0.42f, 0.58f, d) : 0f) : 0.050f * two; hL = 0.035f * Mathf.Clamp01((d - 0.12f) / 0.30f);
            slantF = 0.10f * (Noise(seed * 3.1f, 0.5f, 7f) - 0.5f); slantR = -slantF + 0.08f * (Noise(seed * 5.3f, 0.5f, 3f) - 0.5f);
            // (and its fold runs from far back at the struck side out to the front corner on the other)
            aside = tail ? 0f : Smooth(0.15f, 0.45f, Mathf.Abs(P.x)) * Smooth(0.85f, 0.60f, a);
            slantF += 0.06f * aside * Mathf.Sign(P.x); slantR += 0.34f * aside * Mathf.Sign(P.x);
        }

        static float Smooth(float a, float b, float x) { x = Mathf.Clamp01((x - a) / (b - a)); return x * x * (3f - 2f * x); }
        static float Leg(float x, float x0, float x1, float y0, float y1) => x1 - x0 < 1e-5f ? y1 : y0 + (y1 - y0) * Mathf.Clamp01((x - x0) / (x1 - x0));

        /// <summary>How far back the car goes at this distance from the first metal: most of it in front of the axle.</summary>
        /// <paramref name="soft"/>: rounded where it bends (a bumper's skin is plastic over foam: with a hard corner there its edge
        /// was a row of teeth, one for each triangle the corner cut through).
        float Back(float s, bool soft)
        {
            float h = soft ? Mathf.Min(0.75f * sE, 0.8f * (sK - sE)) : 0f, at = s - sE + h;
            if (at <= 0f || at >= 2f * h) return Back(s);
            float m1 = (dE - d) / sE, m2 = (dK - dE) / (sK - sE);
            return d + m1 * s + (m2 - m1) * at * at / (4f * h);
        }
        float Back(float s) => s < sE ? Leg(s, 0f, sE, d, dE) : s < sK ? Leg(s, sE, sK, dE, dK) : Leg(s, sK, sL, dK, 0f);
        /// <summary>How high the lid stands there: straight from line to line.</summary>
        float High(float s) => s < s1 ? Leg(s, 0f, s1, hE, h1) : s < sV ? Leg(s, s1, sV, h1, hV)
                             : s < s2 ? Leg(s, sV, s2, hV, h2) : Leg(s, s2, sH, h2, 0f);

        /// <summary>Where a rest point lies across this blow's fold lines (<see cref="Lines"/>), metres.</summary>
        public float Lay(Vector3 x, int part = 0)
        {
            if (part == 4) return x.y - cY - cK * x.x;
            if (roof)
            {
                float sd = Mathf.Abs(P.x) > 0.25f ? Mathf.Sign(P.x) : 0f;
                return (sd == 0f ? 0f : 0.55f - x.x * sd) - (0.42f + 0.10f * (Noise(seed * 2.3f, 0.5f, 1f) - 0.5f) + 0.10f * x.z);
            }
            float s = Vector3.Dot(x - P, D) - s0;
            return s - Mathf.Lerp(slantF, slantR, s / sH) * x.x;
        }

        /// <summary>
        /// The lines this blow folds a kind of skin along (<see cref="CrashSource.part"/>). A corner of the mesh every 7 cm draws a
        /// line across as a saw's edge, the torn paper of 12-25: <see cref="CrashWork"/> moves the corners nearest to a line onto
        /// it, along the sheet they are part of, and the fold is hard and straight.
        /// </summary>
        public int Lines(int part, float[] l)
        {
            int n = 0;
            if (roof) { l[n++] = 0f; return n; }
            if (!ends || hatch && part == 1) return 0;
            if (part == 4) { if (cD > 0.004f) { l[n++] = 0f; l[n++] = BrowM; l[n++] = -ChinM; } return n; }
            if (part == 2) { if (hB > 0.004f) l[n++] = sB; return n; }      // (a wing has one buckle of its own, over the wheel)
            if (h2 > 0.02f) l[n++] = s2;
            if (h1 - Mathf.Lerp(hE, h2, 0.36f) > 0.01f) { l[n++] = s1; l[n++] = sV; }
            if (hE > 0.004f && !tail) l[n++] = sE;      // (a trunk's lid ends in its own edge there)
            return n;
        }

        /// <summary>Is this point on one of them? (1: there the two sides keep their own light)</summary>
        float OnLine(float s, int part)
        {
            const float r = 0.003f;
            if (part == 2) { if (hB > 0.004f && Mathf.Abs(s - sB) < r) { lineS = sB; return 1f; } return 0f; }
            if (hatch) return 0f;
            if (h2 > 0.02f && Mathf.Abs(s - s2) < r) { lineS = s2; return 1f; }
            if (h1 - Mathf.Lerp(hE, h2, 0.36f) > 0.01f) { if (Mathf.Abs(s - s1) < r) { lineS = s1; return 1f; } if (Mathf.Abs(s - sV) < r) { lineS = sV; return 1f; } }
            if ((part & 1) != 0 && !tail && hE > 0.004f && Mathf.Abs(s - sE) < r) { lineS = sE; return 1f; }      // (a bonnet's own front edge: bent along one line too)
            return 0f;      // (part 0: where the nose's own depth ends is no fold)
        }

        /// <summary>THE BUMPER'S SKIN breaks in along one line across it, from about 35 mph into a wall (box frame: how high in the
        /// middle, how much it climbs to the right).</summary>
        public void Break(float y, float climb) { cY = y; cK = climb; cD = 0.042f * Smooth(0.34f, 0.50f, d); }
        float cY, cK, cD, two, roll;

        /// <summary>
        /// THE BUMPER OF A NOSE (coordinator, 12-25: at 45 mph it was nearly as good as new while the hood stood open). The bar
        /// behind it gives where it was struck: one broad flat-bottomed dent with an edge on either side, and one corner off its
        /// clips, so its lower edge is two straight lines with a kink between them. <paramref name="y"/>: under this it is bumper
        /// (box frame). <paramref name="lift"/>: how much of the usual height a bonnet as big as a car's whole nose stands up
        /// (x at one fold, y at two; 1: all).
        /// </summary>
        public void Nose(float y, Vector2 lift, bool stiffBar = false)
        {
            nose = true; bY = y; liftK = lift;
            bX = Mathf.Abs(P.x) > 0.2f ? Mathf.Clamp(P.x, -0.40f, 0.40f) : Noise(seed * 6.7f, 0.5f, 11f) > 0.5f ? 0.17f : -0.17f;
            bD = 0.052f * Smooth(0.13f, 0.28f, d) + 0.044f * Smooth(0.41f, 0.54f, d);
            bS = 0.030f * Smooth(0.16f, 0.32f, d) + 0.040f * Smooth(0.41f, 0.54f, d);
            if (stiffBar) bD = 0f;
        }
        /// <summary>...and of a tail (coordinator, 12-25: struck at 30 mph the Silvia, the FD looked as good as new, only shorter):
        /// the bar gives a hand's breadth where the chaser's nose came in, with an edge on either side.</summary>
        public void Rear(float y, bool stiffBar)
        {
            rear = true; bY = y;
            bX = Mathf.Abs(P.x) > 0.2f ? Mathf.Clamp(P.x, -0.40f, 0.40f) : Noise(seed * 6.7f, 0.5f, 11f) > 0.5f ? 0.20f : -0.20f;
            bD = stiffBar ? 0f : 0.085f * Smooth(0.13f, 0.27f, d) + 0.030f * Smooth(0.27f, 0.34f, d);      // (a chrome bar on its own horns goes in as a whole)
        }
        bool nose, rear; float bY, bX, bD, bS; Vector2 liftK;
        /// <summary>
        /// THE FRONT WHEELS STOP THE CORNERS of the bumper (12-25: on a short nose a crush as deep as the car is long there wrapped
        /// the corner round the tyre and tore it open): what lies before the tread piles up in front of it, closer the nearer it
        /// was, and between the wheels the bar bows further back. How far behind the first metal the tread begins, and how high
        /// it stands (box frame).
        /// </summary>
        public void Tread(float behind, float top) { treadS = behind; treadY = top; }
        float treadS, treadY;
        const float MidM = 0.12f;
        /// <summary>How much further than the crush a lamp may go in there: what is left before the tread (none asked for between the wheels).</summary>
        public float Room(Vector3 x, float outer)
        {
            float s = Vector3.Dot(x - P, D) - s0; if (treadS <= 0f || tail || s >= treadS || x.y > treadY + 0.10f) return 1f;
            return Mathf.Lerp(1f, 0.04f * (treadS - s), Smooth(0.45f, 0.62f, outer));
        }
        /// <summary>...how far in the bar gave there, and how far down its loose corner hangs (parts of the whole).</summary>
        float BarIn(Vector3 x) => (1f - Mathf.Clamp01((Mathf.Abs(x.x - bX) - 0.17f) / 0.40f)) * Mathf.Lerp(1f, 0.30f, (x.y - bY - 0.02f) / 0.14f);
        float BarDown(Vector3 x) { float q = (x.x * Mathf.Sign(bX) + 0.12f) / 0.95f; return Mathf.Clamp01(q) * Mathf.Clamp01((bY - x.y) / 0.10f); }

        /// <summary>How broken a headlamp there is, 0..1: the side that was struck more goes first.</summary>
        public float Shatter(Vector3 at)
        {
            float worse = Mathf.Abs(P.x) > 0.2f ? Mathf.Sign(P.x) : Noise(seed * 4.7f, 0.5f, 9f) > 0.5f ? 1f : -1f;
            return Smooth(0.38f, 0.54f, d * Mathf.Clamp01(1.5f * Across(at)) + (at.x * worse > 0f ? 0.05f : -0.05f));
        }

        /// <summary>A POP-UP LAMP IS A TIN BOX WITH A LID: behind a crushed bumper it goes back with the crash bar, and its front
        /// sinks (12-25: at 45 mph the lids stood out in front of nothing). <paramref name="front"/>: how far ahead of the
        /// box's rear edge, <paramref name="up"/>: 0 its floor, 1 its lid.</summary>
        public Vector3 PopUp(Vector3 at, float front, float up)
        {
            if (!ends || tail || at.z * D.z > 0f) return Vector3.zero;
            float t = Smooth(0.38f, 0.54f, d) * Across(at);
            return D * (0.10f * t) - Vector3.up * (0.13f * t * front * up);
        }

        /// <summary>How far the trunk's lid stands off the body here (a wing, a brake light goes up with it).</summary>
        public Vector3 Lift(Vector3 x)
        {
            float s = Vector3.Dot(x - P, D) - s0; s -= Mathf.Lerp(slantF, slantR, s / sH) * x.x;
            if (s >= sH) return Vector3.zero;
            s = Mathf.Max(0f, s);
            float rise = High(s) * (1f + roll * x.x);
            // (its rear panel turns with its rear edge as one piece: out where that slopes up, in no further than there is room
            // before the trunk)
            float turned = Mathf.Max(-0.12f, (High(0f) - High(0.10f)) / 0.10f) * (1f - Smooth(0.10f, 0.25f, s));
            return Vector3.up * rise - D * (turned * Mathf.Clamp(deck - x.y, -0.3f, 0.5f)) + Vector3.right * (roll * 0.03f * (1f - s / sH));
        }
        /// <summary>THE STRUCK END OF THE TAIL'S SKIN HANGS (coordinator, 12-28: "cover torn or hanging at one end"): a bumper's skin is held by
        /// clips along the quarter panels. From about 30 mph those of the struck corner are gone and it drops there and stands off, more
        /// at 45; the far end holds. It turns as one piece, so nothing on it is drawn out.</summary>
        public Vector3 Hang(Vector3 x)
        {
            if (!tail || !cutCover) return Vector3.zero;
            float one = Smooth(0.27f, 0.42f, asked), two = Smooth(0.44f, 0.58f, asked);
            if (one <= 0f) return Vector3.zero;
            float t = Mathf.Clamp01((x.x * Struck + 0.35f) / 1.2f);
            return new Vector3(Struck * (0.020f * one + 0.020f * two), -(0.070f * one + 0.060f * two), 0f) * t - D * ((0.030f * one + 0.045f * two) * t);
        }
        /// <summary>...how far out that end of the nose's skin comes to stand (<see cref="HangNose"/>).</summary>
        public float NoseOut => nose ? 0.020f * Smooth(0.28f, 0.44f, d) + 0.030f * Smooth(0.50f, 0.72f, d) : 0f;
        /// <summary>...and that of the nose (12-29): the corner with the loose lower edge is the one that is off its clips. The wall pressed it on, so
        /// under 30 mph it only gapes; harder, it drops and stands out beside the wheel.</summary>
        public Vector3 HangNose(Vector3 x)
        {
            float one = Smooth(0.28f, 0.44f, d), two = Smooth(0.50f, 0.72f, d), side = Mathf.Sign(bX);
            if (!nose || one <= 0f) return Vector3.zero;
            float t = Mathf.Clamp01((x.x * side + 0.35f) / 1.2f);
            return new Vector3(side * NoseOut, -(0.055f * one + 0.065f * two), 0f) * t - D * ((0.020f * one + 0.035f * two) * t);
        }
        float Struck => Mathf.Abs(P.x) > 0.15f ? Mathf.Sign(P.x) : Noise(seed * 9.1f, 0.5f, 5f) > 0.5f ? -1f : 1f;

        /// <summary>Where the bonnet's own front edge lies at the place being pushed, across the fold lines (set before each <see cref="Push"/>; -10: not the bonnet).</summary>
        public float tip;
        /// <summary>Ahead of this (along the blow) the bonnet's front edge is pressed back as one hand-wide strip; 0: a tail.</summary>
        public float Strip => ends && !tail ? sE : 0f;
        /// <summary>How far above that line, and below it, the skin still stands where it was: straight lines as well.</summary>
        public const float BrowM = 0.042f, ChinM = 0.125f;

        void Fold(Vector3 x, Vector3 n, Vector3 own, float calm, int part, ref Vector3 disp, ref float scrape)
        {
            bool cover = cD > 0.004f && (part & 1) == 0, skin4 = part == 4;
            if (part == 4) part = 2;
            Vector3 r = x - P;
            float s = Vector3.Dot(r, D) - s0;
            line = 0f; sat = s; lineS = 0f; rose = Vector3.zero;      // (before anything returns: a place out of reach kept the lift of the one before it, and the box under the lid sank there, 12-28)
            if (s >= sL || s < -1.2f) return;
            float w = Across(x), u = Vector3.Dot(r, U);
            bool inner = calm < 0f, skin = n != Vector3.zero;
            calm = Mathf.Max(0f, calm);
            // the lid is one stiff sheet: it folds over its whole width, and away beside what struck it
            // (part 1: this IS the bonnet, to its own cut line; 2: it is not, and does not rise with it. 0: a car whose line nobody knows)
            float beside = 1f - Mathf.Clamp01((Mathf.Abs(u) - a) / 0.55f), ax = Mathf.Abs(x.x), lid = 0f, wing = 0f, edge = 0f;
            rose = Vector3.zero;
            if (skin && tail && !cutLid) lid = beside * TrunkLid(x) * (1f - calm);
            if (tail && part == 1) lid = 0f;      // (Lift, below)
            else if (skin && (part & 1) != 0) lid = (tail ? beside : Sheet(x, u)) * Smooth(0.10f, 0.35f, Mathf.Abs(n.y));
            else if (skin && (part == 2 || tail))
            {
                // (the buckle takes the turned-in edge of the arch along, whichever way that looks)
                edge = beside * Smooth(0.60f, 0.68f, ax) * (1f - calm);
                wing = beside * Smooth(0.35f, 0.70f, Mathf.Max(n.y, Mathf.Abs(n.x))) * Smooth(0.42f, 0.60f, ax) * (1f - calm);
            }
            else if (skin)
            {
                lid = Sheet(x, u) * Smooth(0.45f, 0.75f, n.y) * (1f - Mathf.Clamp01((ax - 0.56f) / 0.18f));
                wing = beside * Smooth(0.45f, 0.75f, Mathf.Abs(n.x)) * (1f - calm);
            }
            if (w <= 0f && lid <= 0f && !(tail && part == 1)) return;
            float on = s - Mathf.Lerp(slantF, slantR, s / sH) * x.x, hard = OnLine(on, part);
            float hold = tail && part == 1 ? 1f : Mathf.Clamp01(4f * Mathf.Max(lid, wing)) * ((part & 1) != 0 ? 1f : Mathf.Clamp01(4f * w));
            line = hard * hold; sat = on;
            // (the panel with the lamps stands upright, and the line at the end of the bumper's depth ran through it beside the third
            // brake light: single corners with an edge of their own, and it mirrored the sky in rags, 12-28)
            if (tail && part != 1 && skin && Mathf.Abs(n.y) < 0.70f) line = 0f;
            float full = Back(on, (part & 1) == 0) * w;
            {
                // the face that met it: flat, a rib or two behind it hold a little (a lamp or a badge that moves as one piece
                // goes exactly as far as the skin it sits on)
                float nd = !skin ? 0.7f * calm : Vector3.Dot(n, D), v = Vector3.Dot(r, V);
                if (!skin) calm = 0f;
                float rib = 0.5f + 0.5f * (0.6f * Tri(v * 1.5f + u * 0.25f + seed) + 0.4f * Tri(u * 0.8f - v * 0.7f + seed * 1.7f));
                full -= Mathf.Min(0.18f * full, cover ? 0.006f : (part & 1) != 0 ? 0.008f : 0.011f) * (1f - rib) * nd * nd * (1f - calm);
            }
            // (a tail's bumper is held by two short horns: between them it goes in further, and the chaser sees it from above)
            if (bow > 0f) full += (rear ? 0.45f : 1f) * bow * w * Mathf.Max(0f, 1f - ax * ax / 0.62f) * (1f - Mathf.Clamp01(s / sK));
            if ((rear || nose && !tail) && (part & 1) == 0) full += bD * BarIn(x) * w * (1f - Mathf.Clamp01(s / sK));
            // (behind the skin the two rails hold the ends of the crash bar and its middle goes further, the radiator with it: it bows)
            if (inner && d > 0.12f && !tail) full += Mathf.Min(0.95f * (d - 0.12f), 0.16f) * w * Mathf.Max(0f, 1f - ax * ax / 0.40f) * (1f - Mathf.Clamp01((s - sK) / (sL - sK)));
            if (treadS > 0f && !tail && (part & 1) == 0 && s < treadS)
            {
                // (and the middle no more than a hand and a half behind the corners: on a nose as short as the mid-engined coupe's the
                // bar went in past the metal the tyre held, and one looked through the torn end of it)
                float room = 0.88f * (treadS - s), low = Mathf.Clamp01((treadY + 0.10f - x.y) / 0.15f), k = Smooth(0.30f, 0.66f, ax), most = Mathf.Lerp(room + MidM, room, k);
                if (full > most) full = Mathf.Lerp(full, most, low);
            }
            float had = Mathf.Max(0f, Vector3.Dot(disp, D)), add = Mathf.Max(0f, full - had);
            float before = Vector3.Dot(x, D);
            if (before < 0f) add = Mathf.Min(add, Mathf.Max(0f, -0.10f - before - had));
            float share = full > 1e-5f ? add / full : 0f;
            disp += D * add;
            if (cover)
            {
                // (everything there goes in with it, the grille and the edge of the mouth too: by place, not by what it is)
                float q = Lay(x, 4), o = Mathf.Max(0f, 1f - Mathf.Abs(q) / (q > 0f ? BrowM : ChinM));
                disp += D * (cD * share * Mathf.Clamp01(3f * w) * o * (1f - Smooth(0.25f, 0.45f, s)));
                if (skin4)
                {
                    if (Mathf.Abs(q) < 0.003f) { line = 1f; lineS = 0f; } else if (Mathf.Abs(q - BrowM) < 0.003f) { line = 1f; lineS = BrowM; } else if (Mathf.Abs(q + ChinM) < 0.003f) { line = 1f; lineS = -ChinM; }
                    sat = q;
                }
            }
            float high = High(on);
            // (a corner of the lid that ends just past the valley, behind a pop-up lamp, is too short to be bent up again: it
            // lies level there; bent up with the rest it hung in the air as a lip)
            // (its own front edge too, or the last strip alone stood on end and showed its black underside, 12-26)
            if ((part & 1) != 0 && !tail && tip > -5f && two > 0.01f && on < sV)
            {
                float flat = Smooth(s1 - 0.12f, s1 + 0.02f, tip) * two;
                if (flat > 0f) high = Mathf.Lerp(high, hV - 0.25f * (h1 - hV) * (sV - on) / (sV - s1), 0.9f * flat);
            }
            // (and out there it is a tongue held at one end only: it stays down by the fender and bends up toward the middle; as high
            // as the rest it stood out over the fender like a plank, coordinator 12-26)
            if ((part & 1) != 0 && !tail && tip > 0.25f) high *= 1f - 0.72f * Smooth(0.25f, 0.33f, tip) * Smooth(0.47f, 0.70f, ax);
            if (sag > 0f && !inner && !cutCover)
            {
                // one end of the bumper knocked off its clips: its lines slant (the lid stands up over the end that stayed)
                float sd = Noise(seed * 9.1f, 0.5f, 5f) > 0.5f ? -1f : 1f;
                disp.y -= sag * w * Mathf.Clamp01((deck - 0.30f - x.y) / 0.07f) * Mathf.Clamp01((x.x * sd + 0.45f) / 1.1f) * (1f - Mathf.Clamp01(s / (0.75f * sB)));
            }
            if (nose && !tail && bS > 0f && !inner && (part & 1) == 0) disp.y -= bS * share * BarDown(x) * w * (1f - Mathf.Clamp01(s / (0.75f * sB)));
            if (tail && part == 1)
            {
                Vector3 l = Lift(x); float have = Mathf.Max(0f, disp.y);
                if (l.y > have) { rose = l - Vector3.up * have; disp += rose; }
            }
            if (lid > 0f) { float up = high * lid, have = Mathf.Max(0f, disp.y); if (up > have) disp.y += up - have; }
            if (wing > 0f || edge > 0f)
            {
                float side = Mathf.Sign(x.x), have = Mathf.Max(0f, disp.x * side), o;
                if (part == 2)
                {
                    // pushed back with the nose, a little out beside the lamp; a hard hit buckles it over the wheel
                    float bump = hB * Mathf.Max(0f, 1f - Mathf.Abs(on - sB) / 0.24f);
                    o = (hL * (1f - Mathf.Clamp01(on / (0.55f * sH))) * wing + bump * edge) * w;
                    float up = tail ? 0f : 0.6f * bump * edge * w, got = Mathf.Max(0f, disp.y);      // (not at the tail: its lamps sit there)
                    if (up > got) disp.y += up - got;
                }
                else o = 0.32f * high * wing * w;      // (the wings give along the same lines, out past the wheel)
                if (o > have) disp.x += (o - have) * side;
            }
            float near = 1f - Mathf.Clamp01((s - 0.4f * d) / (0.08f + 0.5f * d));
            scrape = Mathf.Max(scrape, w * near * ((part & 1) != 0 ? Mathf.Clamp01(-Vector3.Dot(own, D) * 2.5f - 1.1f) : Mathf.Clamp01(-Vector3.Dot(own, D) * 1.7f - 0.15f)) * wear);      // (the top of the hood never touched it)
        }

        /// <summary>
        /// ON ITS ROOF: the roof's edge that came down goes in and the pillars under it lean, everything straight from the belt line
        /// up (glass stays flat, nothing ripples); the far edge holds. The skin between the two buckles along one line.
        /// </summary>
        void Lean(Vector3 x, Vector3 n, Vector3 own, float calm, ref Vector3 disp, ref float scrape)
        {
            float t = Mathf.Clamp01((x.y - beltY) / Mathf.Max(0.1f, topY - beltY));
            line = 0f;
            if (t <= 0f) return;
            float sd = Mathf.Abs(P.x) > 0.25f ? Mathf.Sign(P.x) : 0f;
            float q = sd == 0f ? 0f : 0.55f - x.x * sd;      // 0 at the struck edge of the roof, 1.1 at the far one
            float wide = sd == 0f ? 1f - 0.5f * Mathf.Clamp01(Mathf.Abs(x.x) / 0.55f) : 1f - Mathf.Clamp01(q / 1.15f);
            float along = Mathf.Clamp(0.86f + 0.24f * (x.z - Mathf.Clamp(P.z, -0.5f, 0.5f)), 0.45f, 1f);
            float full = d * t * wide * along;
            float had = Mathf.Max(0f, -disp.y), add = Mathf.Max(0f, full - had);
            float share = full > 1e-5f ? add / full : 0f;
            disp += new Vector3(-0.42f * sd, -1f, 0f) * add;
            float lay = n == Vector3.zero ? 0f : Mathf.Clamp01(1f - 2f * calm) * Smooth(0.84f, 0.97f, t) * Smooth(0.70f, 0.92f, n.y);
            if (lay > 0f)
            {
                // the skin: a hand's breadth inside the edge it lies in a crease as long as the roof
                float off = Lay(x);
                if (Mathf.Abs(off) < 0.003f) { line = share; lineS = 0f; }
                float sag = 0.36f * d * Mathf.Max(0f, 1f - Mathf.Abs(off) / (off < 0f ? 0.34f : 0.55f)) * along * lay;
                disp.y -= sag * share;
            }
            float face = Mathf.Clamp01(own.y * 1.7f - 0.15f), near = 1f - Mathf.Clamp01(q / 0.5f);
            if (sd == 0f) near = 0.6f;
            scrape = Mathf.Max(scrape, t * near * face * wear);
        }

        /// <summary>How much of the blow reaches here across the push: 1 in the patch, 0 past its skirt.</summary>
        public float Across(Vector3 x)
        {
            Vector3 r = x - P;
            float ou = Mathf.Max(Mathf.Abs(Vector3.Dot(r, U)) - a, 0f) / fa, ov = Mathf.Max(Mathf.Abs(Vector3.Dot(r, V)) - b, 0f) / fb;
            float q = ou * ou + ov * ov;
            if (q >= 1f) return 0f;
            float w = 1f - Mathf.Sqrt(q);
            return Mathf.Lerp(w, w * w, 0.35f);
        }

        /// <summary>Move one rest point (<paramref name="n"/>: which way the skin faces round it, <paramref name="own"/>: its own face; zero for a loose
        /// shell that moves as one piece; <paramref name="calm"/> 1: a window, which breaks but does not fold, -1: a shell behind the skin; <paramref name="part"/>: <see cref="CrashSource.part"/>). Adds to <paramref name="disp"/> what earlier blows have not already done.</summary>
        public void Push(Vector3 x, Vector3 n, Vector3 own, float calm, ref Vector3 disp, ref float scrape, int part = 0)
        {
            if (ends) { Fold(x, n, own, calm, part, ref disp, ref scrape); return; }
            if (roof) { Lean(x, n, own, calm, ref disp, ref scrape); return; }
            Vector3 r = x - P;
            float s = Vector3.Dot(r, D) - s0;
            if (groove)
            {
                // it follows the side as it curves: whatever faces the thing it rubbed, a few centimetres in, in long streaks
                if (s > 0.20f || own == Vector3.zero) return;      // (not the wheel wells behind it)
                float meets = Mathf.Clamp01((-Vector3.Dot(own, D) - 0.35f) * 2.2f), on = meets * Across(x);
                if (on <= 0f) return;
                float gu = Vector3.Dot(r, U), gv = Vector3.Dot(r, V);
                float deep = d * on * (0.55f + 0.45f * (0.5f + 0.5f * Tri(gv * 3.1f + 0.22f * gu + seed + Noise(gu * 1.3f, seed, 0.5f))));
                disp += D * Mathf.Max(0f, deep - Mathf.Max(0f, Vector3.Dot(disp, D)));
                // (how hard, in long soft stretches; the lines themselves are the paint shader's, a corner of the mesh is far too coarse)
                scrape = Mathf.Max(scrape, on * wear * Mathf.Clamp01(0.55f + 0.45f * Noise(gu * 0.9f + seed, gv * 2.5f, seed * 2.1f)));
                return;
            }
            if (s >= L || s < -1.2f) return;
            float w = Across(x);
            if (w <= 0f) return;
            float u = Vector3.Dot(r, U), v = Vector3.Dot(r, V);
            float t = Mathf.Clamp01(s / L), q = 1f - t;
            float full = d * w * q * q;
            float nd = Vector3.Dot(n, D), par = n == Vector3.zero ? 0f : 1f - nd * nd;
            if (n != Vector3.zero)
            {
                // struck metal is not even: ribs behind it hold, the skin between them gives
                // (a sheet gives in flats and creases, never in bubbles: long ones along the car, a few slanting)
                float dr = Noise(u * 0.9f + seed, v * 0.9f, seed) * 1.7f, dr2 = Noise(u * 1.9f, v * 1.7f + seed, seed * 1.3f);
                float rib = 0.5f + 0.5f * (0.58f * Tri(v * 1.7f + u * 0.45f + dr + seed) + 0.42f * Tri(u * 1.15f - v * 1.1f - dr + seed * 1.7f));
                // (a few centimetres whatever the depth: what met it was flat)
                full -= Mathf.Min(0.30f * full, 0.050f) * (1f - rib) * (0.35f + dr2) * (1f - calm);
            }
            // what an earlier blow has already pushed this way is not pushed twice
            float had = Mathf.Max(0f, Vector3.Dot(disp, D));
            float add = Mathf.Max(0f, full - had);
            // the crush cannot pass the car's own middle
            float before = Vector3.Dot(x, D);
            if (before < 0f) add = Mathf.Min(add, Mathf.Max(0f, -0.10f - before - had));
            if (add > 0f) disp += D * add;
            float share = full > 1e-5f ? add / full : 0f;
            if (fold > 0f && par > 0.02f && share > 0.05f && calm < 0.95f)
            {
                float c = 2f * d * w / L * q;                                    // the compression along the push
                float amp = FoldM * 0.21f * Mathf.Sqrt(Mathf.Min(c, 0.9f)) * fold * par * (1f - calm);
                float drift = Noise(u * 1.3f + seed, v * 1.5f, seed) * 1.5f + 0.16f * Tri(u * 1.6f + v * 1.1f + seed);
                float ph = s / foldM + drift + seed;
                float tri = Tri(ph);                                             // a sheet folds to an edge, not to a wave
                float some = 0.6f + 0.8f * Noise(u * 1.4f, s * 1.9f + seed, v * 1.4f);
                // (no smaller creases between them: a hand's width is two edges of the mesh, and read as torn paper)
                disp += n * ((tri * 0.64f + 0.30f) * amp * some * share * Mathf.Min(1f, w * 1.6f));
            }
            // SCRAPED where it rubbed: the faces that met it, near the contact
            float near = 1f - Mathf.Clamp01((s - 0.4f * d) / (0.08f + 0.5f * d));
            float face = Mathf.Clamp01(-Vector3.Dot(own, D) * 1.7f - 0.15f);
            scrape = Mathf.Max(scrape, w * near * face * wear);
        }

        /// <summary>A crease line: -1 .. 1 .. -1 in straight flanks, once per unit.</summary>
        static float Tri(float x) => 1f - 4f * Mathf.Abs(x - Mathf.Floor(x) - 0.5f);

        static float Hash(int x, int y, int z)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + z * 1274126177);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xffffff) / 16777215f;
            }
        }

        /// <summary>Value noise, 0..1.</summary>
        public static float Noise(float x, float y, float z)
        {
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y), iz = Mathf.FloorToInt(z);
            float fx = x - ix, fy = y - iy, fz = z - iz;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy); fz = fz * fz * (3f - 2f * fz);
            float a = Mathf.Lerp(Hash(ix, iy, iz), Hash(ix + 1, iy, iz), fx), b = Mathf.Lerp(Hash(ix, iy + 1, iz), Hash(ix + 1, iy + 1, iz), fx);
            float c = Mathf.Lerp(Hash(ix, iy, iz + 1), Hash(ix + 1, iy, iz + 1), fx), e = Mathf.Lerp(Hash(ix, iy + 1, iz + 1), Hash(ix + 1, iy + 1, iz + 1), fx);
            return Mathf.Lerp(Mathf.Lerp(a, b, fy), Mathf.Lerp(c, e, fy), fz);
        }
    }

    /// <summary>Force into depth. Crash tests put residual crush at about 2.5 cm per mph over the speed the bumper
    /// takes; the game's delta-V is read the same way, a little softer so that a race is not over at every touch.</summary>
    public static class DentRules
    {
        public const float FrontPerMps = 0.037f, FrontFrom = 2.0f, FrontMax = 0.54f, FrontDeep = 0.84f, FrontPole = 0.92f;      // (deep: with the wheels giving way, LAB "frontpush": 55 mph; FrontPole: round a tree)
        /// <summary>A tail has no engine in it, only an empty trunk: the same push goes much deeper (12-25: struck at 40 mph both cars
        /// looked almost new from the chase camera).</summary>
        public const float RearPerMps = 0.062f, RearFrom = 1.6f, RearMax = 0.60f;
        public const float SidePerMps = 0.027f, SideFrom = 1.2f, SideMax = 0.34f;
        public const float RoofPerMps = 0.045f, RoofFrom = 1.2f, RoofMax = 0.40f;

        public static float Depth(int zone, float dv, bool narrow, bool glancing)
        {
            float d = zone == DamageModel.ZFront ? Mathf.Min(CrashShape.Front ? FrontDeep : FrontMax, FrontPerMps * (dv - FrontFrom))
                    : zone == DamageModel.ZRear ? Mathf.Min(RearMax, RearPerMps * (dv - RearFrom))
                    : zone == DamageModel.ZRoof ? Mathf.Min(RoofMax, RoofPerMps * (dv - RoofFrom))
                    : zone == DamageModel.ZSide || zone == DamageModel.ZCorner ? Mathf.Min(SideMax, SidePerMps * (dv - SideFrom)) : 0f;
            if (narrow) d *= 1.35f;
            if (zone == DamageModel.ZFront && CrashShape.Front) d = Mathf.Min(d, FrontPole);
            if (glancing) d *= 0.45f;
            return Mathf.Max(0f, d);
        }

        /// <summary>
        /// A BLOW GOES INTO THE CAR (owner, 12-28, "unrealistic stretching": the second blow of his crash lay under the tail and pushed
        /// down and sideways, 60 cm out of the car, and drew the corner's lamps out with it). Two boxes that have sunk into each other
        /// are pushed apart by the shortest way, which can be any way at all. Where there is less than an arm's length of car ahead of
        /// the push it came from the nearest side instead. Done where the shape is worked out, so a car banked before is right too.
        /// <paramref name="half"/>: half the body, box frame. The list that came in is not touched.
        /// </summary>
        public static Dent[] Inward(Dent[] l, Vector3 half)
        {
            Dent[] o = null;
            for (int i = 0; i < l.Length; i++)
            {
                if (l[i].kind == 2) continue;
                Vector3 p = l[i].p, d = l[i].d.normalized;
                p = new Vector3(Mathf.Clamp(p.x, -half.x, half.x), Mathf.Clamp(p.y, -half.y, half.y), Mathf.Clamp(p.z, -half.z, half.z));
                float way = float.MaxValue;
                for (int k = 0; k < 3; k++) if (Mathf.Abs(d[k]) > 1e-4f) way = Mathf.Min(way, ((d[k] > 0f ? half[k] : -half[k]) - p[k]) / d[k]);
                if (way >= Mathf.Min(0.6f, half.y)) continue;
                if (o == null) o = (Dent[])l.Clone();
                float x = Mathf.Abs(l[i].p.x) / half.x, y = l[i].p.y / half.y, z = Mathf.Abs(l[i].p.z) / half.z;
                // (from below nothing is drawn: a low contact belongs to the end or the side it is nearest)
                o[i].d = y > x && y > z ? Vector3.down : z >= x ? new Vector3(0f, 0f, -Mathf.Sign(l[i].p.z)) : new Vector3(-Mathf.Sign(l[i].p.x), 0f, 0f);
                // (what pushed it to the left came from the right: that end was struck more)
                if (z >= x && Mathf.Abs(d.x) > 0.5f) o[i].p.x = Mathf.Clamp(l[i].p.x - Mathf.Sign(d.x) * 0.35f * half.x, -0.8f * half.x, 0.8f * half.x);
            }
            return o ?? l;
        }

        /// <summary>RUBBED ALONG something (a car's side, a wall, a rail): <paramref name="rub"/> = the push of each contact step
        /// (m/s of this car's mass) times how fast the two slid past each other, added up. Friction's work on the metal, of
        /// which about a quarter bends this car, given as the hit that does as much. A touch at walking pace is nothing; a
        /// car's side brushed at 2 m/s while it slides past at 16 is scuffed and creased.</summary>
        public static float RubDv(float rub) => Mathf.Min(RubMax, 0.474f * Mathf.Sqrt(Mathf.Max(0f, rub)));
        /// <summary>0 a brush, 1 a car leaning on a wall at speed.</summary>
        public static float RubHard(float rub) => Mathf.InverseLerp(RubFrom, RubMax, RubDv(rub));
        /// <summary>From here it is damage; and a scrape alone is never more than the lightest band (3 m/s).</summary>
        public const float RubFrom = 1.5f, RubMax = 2.9f, RubSlip = 3f;

        /// <summary>
        /// A GRAZE (12-25, measured: two cars met at 36 mph and 7 degrees, touched for ONE step with a push of 0.15 m/s and
        /// were apart again; nothing by push alone, and in life a door's length of paint). Two boxes part at once, two bodies
        /// give a little and stay together some hundredths of a second: how far one went along the other in that time is what
        /// it marks. Under 11 mph along the surface, or a hand's length, it is nothing.
        /// </summary>
        public const float GrazeSlip = 5f, GrazeStays = 0.06f, GrazeFrom = 0.28f, GrazeDepth = 0.009f;
        public static float GrazePath(float slip, float seconds) => slip * (GrazeStays + seconds);
        public static float GrazeDv(float path) => path < GrazeFrom ? 0f : Mathf.Min(RubMax, RubFrom + 0.02f + 0.35f * (path - GrazeFrom));

        /// <summary>A squeeze: <paramref name="sq"/> = the smaller of the two pushes (m/s of this car's mass),
        /// <paramref name="held"/> = seconds it has been held.</summary>
        public static float SqueezeDepth(float along, float sq, float held)
        {
            float max = along > 2.6f ? 0.60f : along > 1.5f ? 0.42f : 0.38f;    // end to end, side to side, roof to floor
            // (the work done on the metal grows with the square of the push it took, the depth with its root: a car's nose
            // at 13 m/s makes about 0.3 m, a truck goes to the limit)
            return Mathf.Clamp(0.085f * Mathf.Sqrt(Mathf.Max(0f, sq - SqueezeFrom)) + 0.08f * held, 0f, max);
        }
        /// <summary>The hit that would have gone as deep, m/s: what a squeeze is booked and priced as. (Its impulse is no
        /// delta-V: a truck leaning on a car that cannot move passes 40 m/s of its mass through it. A tail's as before: its price stays.)</summary>
        public static float DvFor(int zone, float depth) =>
            zone == DamageModel.ZFront || zone == DamageModel.ZRear ? FrontFrom + depth / FrontPerMps
            : zone == DamageModel.ZRoof ? RoofFrom + depth / RoofPerMps : SideFrom + depth / SidePerMps;
        /// <summary>The side against a wall: flat and wide, it gives less than the side the other thing came in at.</summary>
        public const float AgainstWall = 0.72f;
        /// <summary>Under this both pushes together are a bump, not a crush.</summary>
        public const float SqueezeFrom = 1.4f;
    }
}
