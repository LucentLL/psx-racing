using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (rockbeds-1223) THE SHAPE OF THE ROAD CUTS' ROCK (PSX_ROCKBEDS; PSXRacingBuilder.RockRelief draws it, BankSolid builds
    /// the cut's solid from the very same rows).
    /// The first relief was a field of blocks sampled on a regular 0.7 x 0.5 m grid: where a block ended the field jumped up to
    /// a metre inside one grid cell, so every edge came out as square stairs, a fifth of the rock faced down, and the taper to
    /// the crest hung a roof over the last 0.7 m of it (the black band under the forest floor).
    /// Here the rows ARE the beds: each bed of the gneiss has a foot and a top edge, both on its own line, dipping one way the
    /// length of the cut; between two beds the face steps back as a ledge. A bed is broken into blocks 2-5 m long, each at its own
    /// depth and lean, with a crack at the joint. No row stands further back than the rock over it by more than a hand's
    /// breadth, and none behind the crest: no roof anywhere. The rows are as many as the grid had.
    /// Pure numbers, no scene: tools can run it without the editor.
    /// </summary>
    internal static class RockBeds
    {
        /// <summary>A bed's mean thickness, how deep a block stands back at most, its thickness from which it has a middle row.</summary>
        internal static float Thick = 0.95f, Recess = 1.5f, MidFrom = 1.5f;
        /// <summary>How far a bed's face leans back over a metre of height: from, and this much more at most.</summary>
        internal static float Lean = -0.05f, LeanMore = 0.35f;
        /// <summary>The joint's crack, and the bays along the cut.</summary>
        internal static float Crack = 0.3f, Bays = 0.3f;
        /// <summary>The share of a block's depth that is its bed's own (the ledge runs on past the joint), and how far a block turns.</summary>
        internal static float BedShare = 0.5f, Turn = 0.7f;
        /// <summary>Over 1: a block either stands out or stands back, few in between (the ledges read from the road).</summary>
        internal static float Contrast = 3f;
        /// <summary>The sod overhangs the rock by this much at most, here and there.</summary>
        internal static float Sod = 0.45f;
        /// <summary>Over the road edge's height (the toe is 0.5 m under it).</summary>
        const float ToeUnder = 0.5f;
        /// <summary>In front of the smooth face at most; in the contact band (a car's height) at most this much in front and behind.</summary>
        const float Proud = 0.15f, ContactOut = 0.12f, ContactIn = 0.35f, DeepMost = 2.2f;
        /// <summary>A row under the next one stands back behind it at most this far (an undercut).</summary>
        const float Undercut = 0.28f;
        internal const float ToeKey = -1e9f, CrestKey = 1e9f;

        internal static float Hash(int a, int b, int c)
        {
            uint h = (uint)a * 73856093u ^ (uint)b * 19349663u ^ (uint)c * 83492791u;
            h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;
            return (h & 0xFFFFu) / 65535f;
        }

        internal static float Noise(float x, float y, int seed)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            float a = Hash(xi, yi, seed), b = Hash(xi + 1, yi, seed);
            float c = Hash(xi, yi + 1, seed), d = Hash(xi + 1, yi + 1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        /// <summary>One upright column of the face, toe to crest. <paramref name="a"/>: metres along the cut;
        /// <paramref name="inward"/>: level, into the hill; <paramref name="endW"/>: 0 where the relief ends.
        /// Out: the row's place on the smooth face, how far it is pushed into the hill, and its bed's number (the zip between two
        /// columns joins the same rows of the same beds).</summary>
        internal static void Column(float a, Vector3 toe, Vector3 plinth, Vector3 crest, Vector3 inward, int seed, float endW,
                                    List<Vector3> smooth, List<float> depth, List<float> key)
        {
            smooth.Clear(); depth.Clear(); key.Clear();
            float y0 = toe.y, y1 = Mathf.Max(crest.y, toe.y + 0.02f), yP = Mathf.Min(plinth.y, y1), top = y1 - y0;
            Vector3 At(float y)
            {
                Vector3 p = y <= yP ? Vector3.Lerp(toe, plinth, Mathf.InverseLerp(y0, yP, y)) : Vector3.Lerp(plinth, crest, Mathf.InverseLerp(yP, y1, y));
                p.y = y; return p;
            }
            float Xs(float y) => Vector3.Dot(At(y0 + y) - toe, inward);       // the smooth face's own way into the hill
            float xc = Xs(top);
            // THE BEDS: their lines dip one way, 6-23 degrees, the length of the cut
            float dip = (0.10f + Hash(seed, 3, 7) * 0.30f) * (Hash(seed, 5, 7) < 0.5f ? -1f : 1f);
            float cs = Mathf.Cos(dip), sn = Mathf.Sin(dip);
            float Foot(int j) => (j * Thick + (Hash(j, 1, seed + 41) - 0.5f) * 0.75f * Thick
                                  + (Noise(a / 7f, j * 3.7f, seed + 43) - 0.5f) * 0.55f + a * sn) / cs - y0;
            var X = new List<float>(); var Y = new List<float>(); var K = new List<float>();
            int j0 = Mathf.FloorToInt((y0 * cs - a * sn) / Thick) - 3;
            float yb = Foot(j0);
            for (int j = j0; yb <= top; j++)
            {
                float yt = Mathf.Max(Foot(j + 1), yb + 0.35f);
                if (yt >= 0.05f)
                {
                    // the block of this bed here: how far back it stands, how it turns, the crack at its ends
                    float w = 2.2f + 2.6f * Hash(j, 2, seed + 11);
                    float u = a * cs / w + Hash(j, 4, seed + 13) * 9f;
                    int b = Mathf.FloorToInt(u);
                    float f = u - b;
                    float r = Hash(b, j, seed + 23);
                    r = r > 0.9f ? -0.12f : Recess * Mathf.Clamp01((Mathf.Lerp(r, Hash(j, 9, seed + 27), BedShare) - 0.45f) * Contrast + 0.45f);
                    r += (Hash(b, j, seed + 29) - 0.5f) * Turn * (f - 0.5f) * w;
                    r += Noise(a / 15f, 0.37f, seed + 5) * Bays;             // bays, ~15 m apart
                    float g = Mathf.Min(f, 1f - f) * w;
                    if (Hash(b + (f > 0.5f ? 1 : 0), j, seed + 31) > 0.35f) r += Crack * Mathf.Max(0f, 1f - g / 0.45f);
                    float lean = Lean + LeanMore * Hash(b, j, seed + 37);
                    float ym = (yb + yt) * 0.5f, e = 0.05f + 0.10f * Hash(j, 6, seed + 51), xm = Xs(Mathf.Clamp(ym, 0f, top)) + r;
                    void Row(float y, float k, float more)
                    {
                        if (y <= 0.12f || y >= top - 0.12f) return;
                        Y.Add(y); X.Add(xm + lean * (y - ym) + more); K.Add(k);
                    }
                    Row(yb + e, 2 * j + 1, 0f);
                    if (yt - yb > MidFrom)
                        Row(ym + (Hash(j, 8, seed + 53) - 0.5f) * 0.3f * (yt - yb), 2 * j + 1.5f, (Noise(a * 0.9f, j * 1.3f, seed + 57) - 0.5f) * 0.30f);
                    Row(yt - e * 0.7f, 2 * j + 2, 0f);
                }
                yb = yt;
            }
            int n = Y.Count;
            // where the relief ends the face meets a plain neighbour: a row on the plinth's edge, so both bend at the same line
            if (endW < 0.001f && n > 0 && yP - y0 > 0.2f && top - (yP - y0) > 0.2f)
            {
                int q = 0;
                for (int i = 1; i < n; i++) if (Mathf.Abs(Y[i] - (yP - y0)) < Mathf.Abs(Y[q] - (yP - y0))) q = i;
                Y[q] = yP - y0;
            }
            float x0 = n > 0 ? X[0] : 0.2f;
            Y.Insert(0, 0f); X.Insert(0, x0); K.Insert(0, ToeKey);
            Y.Add(top); X.Add(xc); K.Add(CrestKey);
            n += 2;
            // NO ROOF: never behind the crest over it, and behind the next row up by a hand's breadth at most
            float rim = 0.06f + 0.22f * Noise(a / 3.1f, 0.4f, seed + 47);
            float sod = Sod * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.75f, Noise(a / 5.3f, 0.6f, seed + 59)));
            for (int i = 0; i < n; i++) X[i] = Mathf.Min(X[i], xc - rim * (top - Y[i]) + sod * Mathf.Clamp01((top - Y[i]) / 0.5f));
            for (int i = n - 2; i >= 0; i--) X[i] = Mathf.Min(X[i], X[i + 1] + Undercut);
            // THE CONTACT BAND, as the first relief had it: at a car's height the rock keeps within a hand's breadth of the face
            float bandH = 0.4f + Noise(a / 4.5f, 0.71f, seed + 9) * 2.1f, bandW = 0.4f + Noise(a / 3f, 0.3f, seed + 13) * 0.8f;
            for (int i = 0; i < n; i++)
            {
                float d = Mathf.Clamp(X[i] - Xs(Y[i]), -Proud, DeepMost) * endW;
                float near = Mathf.Clamp(d * 0.32f, -ContactOut, ContactIn);
                d = Mathf.Lerp(near, d, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(bandH, bandH + bandW, Y[i] - ToeUnder)));
                smooth.Add(At(y0 + Y[i]));
                depth.Add(i == n - 1 ? 0f : d);
                key.Add(K[i]);
            }
        }

        /// <summary>The next step of the zip between two neighbouring columns: true = the left one's next row. The lower bed first;
        /// the same row of the same bed: the lower point (so the join never runs back up a bed's line).</summary>
        internal static bool StepLeft(float[] kl, Vector3[] pl, int i, float[] kr, Vector3[] pr, int j)
        {
            if (j >= kr.Length - 1) return true;
            if (i >= kl.Length - 1) return false;
            float a = kl[i + 1], b = kr[j + 1];
            return a < b || (a == b && pl[i + 1].y <= pr[j + 1].y);
        }
    }
}
