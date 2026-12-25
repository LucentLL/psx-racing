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
        public float d, a, b, fa, fb, L, s0, seed, fold, foldM, wear, tent, tentM;
        public bool groove;

        public const float ReachPerDepth = 2.4f;
        /// <summary>One fold, metres of panel (rest shape): bonnets and wings buckle a hand or two apart.</summary>
        public const float FoldM = 0.31f;

        public static DentField Of(Dent k)
        {
            var f = new DentField { P = k.p, D = k.d.normalized, d = k.depth, a = k.a, b = k.b, seed = k.seed };
            // across = level where the push is level; a push from above has the car's own sides
            Vector3 up = Mathf.Abs(f.D.y) < 0.8f ? Vector3.up : Vector3.forward;
            f.U = Vector3.Cross(up, f.D).normalized;
            f.V = Vector3.Cross(f.D, f.U);
            f.L = k.reach > 0f ? Mathf.Max(k.reach, 1.3f * k.depth) : ReachPerDepth * k.depth;
            f.fa = 0.14f + 1.1f * k.depth;
            f.fb = 0.12f + 0.9f * k.depth;
            f.fold = Mathf.Clamp01((k.depth - 0.015f) / 0.10f) * (k.kind == 1 ? 0.85f : 1f);
            f.foldM = k.kind == 1 ? 2.1f * FoldM : FoldM;      // a squeezed roof bows in one or two long humps, not in scallops
            // (pressed, not dragged: it scuffs less than a scrape does, and the deeper the more)
            f.wear = Mathf.Clamp(k.depth / 0.40f + 0.18f, 0f, 0.58f);
            // (two cars that only brushed leave each other's paint in a few lines; bare metal takes the push of a wall)
            if (k.kind == 2) { f.groove = true; f.fold = 0f; f.fa = 0.22f; f.fb = 0.10f; f.wear = Mathf.Lerp(0.52f, 1f, (k.depth - DentRules.GrazeDepth) / 0.010f); }
            // A LID STRUCK ON ITS EDGE STANDS UP IN THE MIDDLE: bonnet (1.2 m) and boot (0.75 m) are held at their far edge,
            // so the length the nose lost becomes one ridge across them - an old crash photograph's roof shape
            if (Mathf.Abs(f.D.z) > 0.7f && k.kind == 0)
            {
                f.tentM = f.D.z < 0f ? 1.20f : 0.75f;
                f.tent = 0.25f * Mathf.Sqrt(k.depth * f.tentM * 0.5f) * Mathf.Clamp01((k.depth - 0.05f) / 0.16f);
            }
            return f;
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
        /// shell that moves as one piece; <paramref name="calm"/> 1: a window, which breaks but does not fold). Adds to <paramref name="disp"/> what earlier blows have not already done.</summary>
        public void Push(Vector3 x, Vector3 n, Vector3 own, float calm, ref Vector3 disp, ref float scrape)
        {
            Vector3 r = x - P;
            float s = Vector3.Dot(r, D) - s0;
            if (tent > 0f && n.y > 0.55f && s < tentM && s > 0f)
            {
                // the ridge: near the middle, not straight, and level again at the wings and at the windscreen
                float ax = Mathf.Abs(x.x), side = 1f - Mathf.Clamp01((ax - 0.34f) / 0.38f);
                float bend = 0.10f * Tri(x.x * 0.55f + seed);
                float peak = 0.50f + bend, h = s / tentM;
                h = h < peak ? h / peak : (1f - h) / (1f - peak);
                float near2 = 1f - Mathf.Clamp01((Mathf.Abs(Vector3.Dot(r, U)) - a) / 0.55f);
                float up = tent * Mathf.Max(0f, h) * side * near2 * Mathf.InverseLerp(0.55f, 0.85f, n.y);
                float have = Mathf.Max(0f, disp.y);
                if (up > have) disp.y += up - have;
            }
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
        public const float FrontPerMps = 0.037f, FrontFrom = 2.0f, FrontMax = 0.54f;
        public const float SidePerMps = 0.027f, SideFrom = 1.2f, SideMax = 0.34f;
        public const float RoofPerMps = 0.045f, RoofFrom = 1.2f, RoofMax = 0.40f;

        public static float Depth(int zone, float dv, bool narrow, bool glancing)
        {
            float d = zone == DamageModel.ZFront || zone == DamageModel.ZRear ? Mathf.Min(FrontMax, FrontPerMps * (dv - FrontFrom))
                    : zone == DamageModel.ZRoof ? Mathf.Min(RoofMax, RoofPerMps * (dv - RoofFrom))
                    : zone == DamageModel.ZSide || zone == DamageModel.ZCorner ? Mathf.Min(SideMax, SidePerMps * (dv - SideFrom)) : 0f;
            if (narrow) d *= 1.35f;
            if (glancing) d *= 0.45f;
            return Mathf.Max(0f, d);
        }

        /// <summary>RUBBED ALONG something (a car's side, a wall, a rail): <paramref name="rub"/> = the push of each contact step
        /// (m/s of this car's mass) times how fast the two slid past each other, added up. Friction's work on the metal, of
        /// which about a quarter bends this car, given as the hit that does as much. A touch at walking pace is nothing; a
        /// car's side brushed at 2 m/s while it slides past at 16 is scuffed and creased.</summary>
        public static float RubDv(float rub) => Mathf.Min(RubMax, 0.474f * Mathf.Sqrt(Mathf.Max(0f, rub)));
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
        /// delta-V: a truck leaning on a car that cannot move passes 40 m/s of its mass through it.)</summary>
        public static float DvFor(int zone, float depth) =>
            zone == DamageModel.ZFront || zone == DamageModel.ZRear ? FrontFrom + depth / FrontPerMps
            : zone == DamageModel.ZRoof ? RoofFrom + depth / RoofPerMps : SideFrom + depth / SidePerMps;
        /// <summary>The side against a wall: flat and wide, it gives less than the side the other thing came in at.</summary>
        public const float AgainstWall = 0.72f;
        /// <summary>Under this both pushes together are a bump, not a crush.</summary>
        public const float SqueezeFrom = 1.4f;
    }
}
