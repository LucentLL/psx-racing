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
        /// <summary>1 = one side of a squeeze (its folds run deeper).</summary>
        public int kind;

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
        public float d, a, b, fa, fb, L, s0, seed, fold, wear;

        public const float ReachPerDepth = 2.4f;
        /// <summary>One fold, metres of panel (rest shape): bonnets and wings buckle a hand or two apart.</summary>
        public const float FoldM = 0.27f;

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
            f.fold = Mathf.Clamp01((k.depth - 0.015f) / 0.10f) * (k.kind == 1 ? 1.35f : 1f);
            f.wear = Mathf.Clamp01(k.depth / 0.09f + 0.25f);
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

        /// <summary>Move one rest point (<paramref name="n"/>: the skin's outward normal there; zero for a loose
        /// shell that moves as one piece). Adds to <paramref name="disp"/> what earlier blows have not already done.</summary>
        public void Push(Vector3 x, Vector3 n, ref Vector3 disp, ref float scrape)
        {
            Vector3 r = x - P;
            float s = Vector3.Dot(r, D) - s0;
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
                float rib = 1f - Mathf.Abs(2f * Noise(u * 4.1f + seed, v * 5.3f, seed * 1.7f) - 1f);
                full *= 0.78f + 0.34f * rib;
            }
            // what an earlier blow has already pushed this way is not pushed twice
            float had = Mathf.Max(0f, Vector3.Dot(disp, D));
            float add = Mathf.Max(0f, full - had);
            // the crush cannot pass the car's own middle
            float before = Vector3.Dot(x, D);
            if (before < 0f) add = Mathf.Min(add, Mathf.Max(0f, -0.10f - before - had));
            if (add > 0f) disp += D * add;
            float share = full > 1e-5f ? add / full : 0f;
            if (fold > 0f && par > 0.02f && share > 0.05f)
            {
                float c = 2f * d * w / L * q;                                    // the compression along the push
                float amp = FoldM * 0.20f * Mathf.Sqrt(Mathf.Min(c, 0.9f)) * fold * par;
                float drift = Noise(u * 1.7f + seed, v * 1.9f, seed) * 1.7f + Noise(u * 4.3f, seed, v * 4.1f) * 0.35f;
                float ph = s / FoldM + drift + seed;
                float tri = 1f - 4f * Mathf.Abs(ph - Mathf.Floor(ph) - 0.5f);    // a sheet folds to an edge, not to a wave
                float some = 0.45f + 1.1f * Noise(u * 2.6f, s * 3.1f + seed, v * 2.6f);
                disp += n * ((tri * 0.62f + 0.38f) * amp * some * share * Mathf.Min(1f, w * 1.6f));
            }
            // SCRAPED where it rubbed: the faces that met it, near the contact
            float near = 1f - Mathf.Clamp01((s - 0.4f * d) / (0.08f + 0.5f * d));
            float face = Mathf.Clamp01(-nd * 1.7f - 0.15f);
            scrape = Mathf.Max(scrape, w * near * face * wear);
        }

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
        public const float FrontPerMps = 0.032f, FrontFrom = 2.0f, FrontMax = 0.50f;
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

        /// <summary>A squeeze: <paramref name="sq"/> = the smaller of the two pushes (m/s of this car's mass),
        /// <paramref name="held"/> = seconds it has been held.</summary>
        public static float SqueezeDepth(float along, float sq, float held)
        {
            float max = along > 1.6f ? 0.60f : along > 0.7f ? 0.44f : 0.42f;    // end to end, side to side, roof to floor
            return Mathf.Clamp(0.050f * (sq - SqueezeFrom) + 0.10f * held, 0f, max);
        }
        /// <summary>Under this both pushes together are a bump, not a crush.</summary>
        public const float SqueezeFrom = 1.4f;
    }
}
