using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (rockbeds-1223) THE SHAPE OF THE ROAD CUTS' ROCK (PSX_ROCKBEDS; PSXRacingBuilder.RockRelief draws it, BankSolid builds
    /// the cut's solid from the very same rows).
    /// The first relief was a field of blocks pushed INTO a leaning face. With nothing allowed to hang over, all its depth had to come
    /// out of the face's own lean, spread over many small steps: 0.4 m of it, and from the driver's seat, looking along the cut,
    /// none of it stepped out against the sky.
    /// Here a cut is a row of ROCK MASSES 2-7 m long with upright joints between them. One stands forward to nearly its full height,
    /// the next stands back over a ledge at bumper to roof height; each is stepped at its own beds. All of the room between the foot
    /// and the top edge goes to those ledges, the rock between them stands nearly upright, and the top edge itself is set back
    /// into the hill by up to 1.7 m (SetBack, MoveEdge), so there is room for ledges and set-backs of 0.6-1 m on a low cut too.
    /// Every row stands behind the one under it: nothing faces down. Pure numbers, no scene: tools can run it without the editor.
    /// </summary>
    internal static class RockBeds
    {
        /// <summary>Mean length of a mass; mean thickness of a bed; the top edge is set back by at most this much.</summary>
        internal static float Cell = 5.2f, Thick = 1.05f, BackMost = 1.7f;
        /// <summary>A bed's own lean over a metre of height (from, and this much more at most), how far a mass turns per metre along the
        /// cut, and how far a block of a bed turns besides: little. A steep face turned away from a low sun is a hard black patch
        /// in the default light; one that leans back catches the sky. So the relief leans and steps, it does not turn.</summary>
        internal static float Lean = 0.03f, LeanMore = 0.35f, Turn = 0.12f, BlockTurn = 0.26f;
        /// <summary>A ledge is a slab: it climbs into the hill by this much per metre (from, and this much more at most). A level shelf over the
        /// eye's height is never seen from the road; a slab catches the light.</summary>
        internal static float Slab = 0.45f, SlabMore = 0.55f;
        /// <summary>The beds' dip along the cut (from, more at most), and how far the joints lean along it, both per metre.</summary>
        internal static float Dip = 0.15f, DipMore = 0.23f, JointLean = 0.30f;
        /// <summary>The share of the masses that break the forward / back order. Half the length a joint's side takes along the cut.</summary>
        internal static float Flip = 0.25f, Side = 0.27f;
        /// <summary>The share of the beds that hang together with the one below on a high cut (over 5.5 m; none under 3 m).</summary>
        internal static float Weld = 0.2f;
        /// <summary>How far the soil on a forward mass falls from the hill's edge to the rock's, per metre.</summary>
        internal static float Fall = 0.62f;
        /// <summary>The toe is this far under the road edge; a cut's own slope over its plinth (level per metre of height).</summary>
        const float ToeUnder = 0.5f, Batter = 0.5f;
        /// <summary>At a car's height: this much in front of the smooth face at most, and behind it. The first ledge lies over LedgeFrom.</summary>
        const float ContactOut = 0f, ContactIn = 0.40f, LedgeFrom = 0.55f;
        /// <summary>How far the foot of a mass stands behind the smooth face at least, on average.</summary>
        internal static float FootIn = 0.14f;
        internal const float ToeKey = -1e9f, ShoulderKey = 1e8f, CrestKey = 1e9f;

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

        static float Soft(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        /// <summary>The joint before mass <paramref name="m"/>, metres along the cut.</summary>
        static float Joint(int m, int seed) => (m + (Hash(m, 11, seed + 3) - 0.5f) * 0.86f) * Cell;

        static int MassAt(float a, int seed, out float f, out float len)
        {
            int m = Mathf.FloorToInt(a / Cell);
            if (a < Joint(m, seed)) m--; else if (a >= Joint(m + 1, seed)) m++;
            float j0 = Joint(m, seed), j1 = Joint(m + 1, seed);
            len = j1 - j0; f = (a - j0) / len;
            return m;
        }

        /// <summary>The columns between two stations stand even; the two beside a joint move up to it, so its side is a side and not a
        /// slope over a whole step of the grid. The stations' own columns never move.</summary>
        internal static float[] Columns(float a0, float a1, int na, int seed)
        {
            var t = new float[na + 1];
            for (int i = 0; i <= na; i++) t[i] = i / (float)na;
            float len = a1 - a0;
            if (len < 0.5f) return t;
            for (int m = Mathf.FloorToInt(a0 / Cell) - 1; m <= Mathf.FloorToInt(a1 / Cell) + 2; m++)
            {
                float u = (Joint(m, seed) - a0) / len;
                if (u <= 0f || u >= 1f) continue;
                int i = Mathf.Min(Mathf.FloorToInt(u * na), na - 1);
                float e = Side / len;
                if (i >= 1) t[i] = Mathf.Max(u - e, t[i - 1] + 0.02f / na);
                if (i + 1 < na) t[i + 1] = Mathf.Min(u + e, (i + 2f) / na - 0.02f / na);
            }
            return t;
        }

        /// <summary>How far the top edge goes back at this station: <paramref name="h"/> = the cut's height over the road.</summary>
        internal static float SetBack(float a, float h, int seed) =>
            BackMost * Mathf.Lerp(0.55f, 1f, Noise(a / 9f, 0.23f, seed + 5)) * Soft(Mathf.InverseLerp(1.2f, 2.6f, h));

        /// <summary>Slides the ground's inner edge back along the ground that lies there (ring: x = metres out from the road, y = height).
        /// Never onto a steep fall behind the edge; the points after it keep their order. Returns how far it went.</summary>
        internal static float MoveEdge(Vector2[] ring, float want)
        {
            int n = ring.Length;
            var old = (Vector2[])ring.Clone();
            float room = 0f;
            for (int j = 1; j < n; j++)
            {
                float run = old[j].x - old[j - 1].x;
                if (run < 0.05f || Mathf.Abs(old[j].y - old[j - 1].y) > run * 1.2f) break;
                room = old[j].x - old[0].x;
            }
            float d = Mathf.Min(want, room - 0.35f);
            if (d < 0.05f) return 0f;
            float Y(float x)
            {
                for (int j = 1; j < n; j++)
                    if (x <= old[j].x) return Mathf.Lerp(old[j - 1].y, old[j].y, Mathf.InverseLerp(old[j - 1].x, old[j].x, x));
                return old[n - 1].y;
            }
            float at = old[0].x + d;
            ring[0] = new Vector2(at, Y(at));
            for (int j = 1; j < n && ring[j].x < ring[j - 1].x + 0.15f; j++) { at = ring[j - 1].x + 0.15f; if (at > old[n - 1].x) at = old[n - 1].x; ring[j] = new Vector2(at, Y(at)); }
            return d;
        }

        /// <summary>One upright column of the face, toe to crest. <paramref name="a"/>: metres along the cut;
        /// <paramref name="inward"/>: level, into the hill; <paramref name="endW"/>: 0 where the relief ends.
        /// Out: the row's place on the straight lines toe - plinth - crest, how far it is pushed into the hill from there, and its bed's
        /// number (the zip between two columns joins the same rows of the same beds).</summary>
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
            float Xl(float y) => Vector3.Dot(At(y0 + y) - toe, inward);
            float xc = Xl(top);

            // THE MASS here: how far it stands back, 0-1, near and far by turns, a few out of turn
            int m = MassAt(a, seed, out float f, out float len);
            float b = Hash(m, 21, seed + 17);
            b = (((m & 1) == 1) ^ (Hash(m, 22, seed + 7) < Flip)) ? 0.5f + 0.5f * b : 0.38f * b;
            float turn = (Hash(m, 23, seed + 9) - 0.5f) * 2f * Turn * (f - 0.5f) * len;
            // (the foot as far from the road as the relief it replaces, metre for metre: a car must not meet the rock earlier)
            float x0 = Mathf.Clamp(FootIn + 0.20f * b + (Hash(m, 27, seed + 13) - 0.5f) * 0.14f + turn * 0.4f, -ContactOut, ContactIn);
            float yL = ToeUnder + LedgeFrom;

            // THE BEDS: their lines dip one way, 9-21 degrees, the length of the cut; each mass has slipped a little against the next
            float side = Hash(seed, 5, 7) < 0.5f ? -1f : 1f, dip = (Dip + Hash(seed, 3, 7) * DipMore) * side;
            float Foot(int j) => (j + (Hash(j, 1, seed + 41) - 0.5f) * 0.8f) * Thick + (Hash(j, m, seed + 43) - 0.5f) * 0.5f * Thick
                                 + (Noise(a / 2.7f, j * 3.7f, seed + 45) - 0.5f) * 0.25f + a * dip - y0;
            // a bed's blocks, 1.5-3.5 m long: each its own turn and its own place
            float Block(int j)
            {
                float w = 1.5f + 2.0f * Hash(j, m, seed + 61), u = a / w + Hash(j, 4, seed + 63) * 9f;
                int q = Mathf.FloorToInt(u);
                return (Hash(q, j, seed + 65) - 0.5f) * 0.16f + (Hash(q, j, seed + 67) - 0.5f) * 2f * BlockTurn * (u - q - 0.5f) * Mathf.Min(w, 2.6f);
            }
            var yb = new List<float>(); var wb = new List<float>(); var lb = new List<float>(); var kb = new List<int>();
            // (no bed close under the edge: a hand of rock between its leaves and the soil read as a loose flake)
            float yTop = top - Mathf.Lerp(0.35f, 0.8f, Mathf.InverseLerp(1.7f, 3f, top)), shoulder = (1f - b) * (0.5f + 1.1f * Hash(m, 29, seed + 15)) + 0.08f;
            int j0 = Mathf.FloorToInt((y0 - a * dip) / Thick) - 2, below = j0;
            for (int j = j0; ; j++)
            {
                float y = Foot(j);
                if (y > yTop) break;
                if (y < yL) { below = j; continue; }
                if (yb.Count > 0 && y < yb[yb.Count - 1] + 0.3f) continue;
                // on a high cut beds hang together, two and two: few wide ledges, not many narrow ones
                float own = Soft((Hash(j, 9, seed + 53) - Mathf.Lerp(-0.12f, Weld, Mathf.InverseLerp(3f, 5.5f, top - ToeUnder))) / 0.12f);
                if (own < 0.001f) continue;
                // the ledge on this bed's foot: a few wide ones, the others a hand's breadth; a mass that stands back does so low down
                float h = Hash(j, m, seed + 47); h *= h;
                float w = 2.0f * b * b * Mathf.Exp(-(y - yL) / 0.8f) + (0.12f + 0.75f * h * h) * (0.5f + b);
                w *= own * Soft((y - yL) / 0.3f) * Soft((yTop - y) / 0.3f);
                yb.Add(y); wb.Add(w); kb.Add(j);
            }
            // the room from the foot to the edge goes to the ledges, the beds' lean and the shoulder on top
            float room = Mathf.Max(0f, xc - x0), all = shoulder;
            for (int i = -1; i < yb.Count; i++)
            {
                float h = Hash(i < 0 ? below : kb[i], m, seed + 49), y = i < 0 ? yL : yb[i], to = i + 1 < yb.Count ? yb[i + 1] : top - 0.3f;
                lb.Add((Lean + LeanMore * h * h) * Mathf.Max(0f, to - y));
                all += lb[i + 1] + (i < 0 ? 0f : wb[i]);
            }
            float s = Mathf.Min(1.6f, room / Mathf.Max(all, 0.3f));                                      // (a low cut with little room: all of it smaller alike)

            var X = new List<float>(); var Y = new List<float>(); var K = new List<float>();
            void Row(float y, float x, float k) { Y.Add(y); X.Add(x); K.Add(k); }
            // what lies on top of that: the mass turned, the bed's block, a little of no order. None of it below a car's height but a third
            float On(int j, float y) { float up = Soft((y - yL) / 0.9f); return turn * 0.6f * up + Block(j) * Mathf.Lerp(0.33f, 1f, up) * Mathf.Min(1f, room) + (Noise(a / 1.3f, y / 0.9f, seed + 57) - 0.5f) * 0.12f; }
            float at = x0, last = 0f; int bed = below;
            Row(0f, x0 + On(below, 0f), ToeKey);
            for (int i = 0; i <= yb.Count; i++)
            {
                float next = i < yb.Count ? yb[i] : top - 0.3f, rise = lb[i] * s;
                if (next - last > 1.0f)
                {
                    float ym = i == 0 ? Mathf.Clamp(yL, last + 0.3f, next - 0.3f) : (last + next) * 0.5f;
                    Row(ym, at + (i == 0 ? 0f : rise * 0.5f) + On(bed, ym), 2 * bed + 2.5f);
                }
                at += rise;
                if (i == yb.Count) break;
                float wide = wb[i] * s;
                Row(yb[i] - 0.03f, at + On(bed, yb[i]), 2 * kb[i] + 1);
                at += wide; bed = kb[i];
                float to = i + 1 < yb.Count ? yb[i + 1] : top - 0.3f;
                last = yb[i] + 0.04f + Mathf.Min(wide * (Slab + SlabMore * Hash(bed, m, seed + 71)), 0.72f * Mathf.Max(0f, to - yb[i]));
                Row(last, at + On(bed, last), 2 * kb[i] + 2);
            }
            float sh = shoulder * s, ys = Mathf.Max(top - (0.10f + Fall * Mathf.Min(sh, 1.4f)), Y[Y.Count - 1] + 0.04f);
            if (ys < top - 0.03f) Row(ys, at + On(bed, ys), ShoulderKey);
            // (its last row goes in under the soil that lies on the shoulder: level with it, the rock came up through it between two columns)
            Row(top - endW * Mathf.Min(0.25f, 0.6f * (top - Y[Y.Count - 1])), xc, CrestKey);

            int n = Y.Count;
            // where the relief ends the face meets a plain neighbour: a row on the plinth's edge, so both bend at the same line
            if (endW < 0.001f && n > 2 && yP - y0 > 0.2f && top - (yP - y0) > 0.2f)
            {
                int q = 1;
                for (int i = 1; i < n - 1; i++) if (Mathf.Abs(Y[i] - (yP - y0)) < Mathf.Abs(Y[q] - (yP - y0))) q = i;
                Y[q] = yP - y0;
            }
            // NOTHING HANGS: no row behind the crest or behind the row over it (a hand's breadth on a metre, so the rock is not ruled)
            for (int i = n - 2; i >= 0; i--) X[i] = Mathf.Min(X[i], X[i + 1] + 0.10f * (Y[i + 1] - Y[i]));
            // the joints lean with the beds: every column leans along the cut from its foot to its shoulder; foot and edge stay in their place
            Vector3 along = Vector3.Cross(Vector3.up, inward) * (-side * JointLean * (0.5f + Noise(a / 6f, 0.9f, seed + 73)) * endW * Mathf.Min(1f, Mathf.Max(0f, xc)));
            for (int i = 0; i < n; i++)
            {
                float x = Y[i] <= yL ? Mathf.Clamp(X[i], -ContactOut, ContactIn) : Mathf.Max(X[i], -ContactOut);
                smooth.Add(At(y0 + Y[i]) + (i == n - 1 ? Vector3.zero : along * Mathf.Max(0f, Y[i] - 0.3f)));
                depth.Add(((i == n - 1 ? xc : x) - Xl(Y[i])) * endW);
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
