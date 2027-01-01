using UnityEngine;

namespace PSXRacing.People
{
    /// <summary>
    /// A FIGURE'S LIMBS MOVED BY THE GAME (owner, 2026-12-31, PC152 slide 14: "Their animations are very stiff and low frame rate"). The kit's loops give each
    /// bone its place and turn in the figure's own frame; these change them afterward: a part turned about its joint with all that hangs on it, an arm or a
    /// leg bent so that its end lies at a point. No Unity object in here.
    /// </summary>
    public static class Limbs
    {
        public const int Pelvis = 1, Spine = 2, Spine2 = 3, Chest = 4, Neck = 5, Head = 6, ArmL = 8, ForeL = 9, HandL = 10, ArmR = 12, ForeR = 13, HandR = 14, ThighL = 15, ShinL = 16, FootL = 17, ToeL = 18, ThighR = 19, ShinR = 20, FootR = 21, ToeR = 22, FingersL = 23, FingersR = 24, Count = 25;
        /// <summary>What each bone hangs on (the pack's 23, then our two for the fingers): every loop of the kit keeps to it, to a tenth of a millimeter.</summary>
        public static readonly int[] Parent = { -1, 0, 1, 2, 3, 4, 5, 4, 7, 8, 9, 4, 11, 12, 13, 1, 15, 16, 17, 1, 19, 20, 21, 10, 14 };
        static readonly uint[] under = Under();
        static uint[] Under() { var u = new uint[Count]; for (int i = 0; i < Count; i++) for (int j = i; j > 0; j = Parent[j]) u[j] |= 1u << i; return u; }

        /// <summary>Joint <paramref name="j"/> and all that hangs on it, turned by <paramref name="r"/> in the figure's frame.</summary>
        public static void Turn(int j, Quaternion r, Vector3[] p, Quaternion[] q)
        {
            var o = p[j]; uint m = under[j]; for (int i = j; i < Count; i++) if ((m & (1u << i)) != 0) { p[i] = o + r * (p[i] - o); q[i] = r * q[i]; }
        }
        /// <summary>The bone and all that hangs on it moved without a turn.</summary>
        public static void Move(int j, Vector3 by, Vector3[] p) { uint m = under[j]; for (int i = j; i < Count; i++) if ((m & (1u << i)) != 0) p[i] += by; }

        /// <summary>
        /// The end of a limb (hand or foot) goes to <paramref name="to"/> with the turn <paramref name="turn"/>; the joint between bends the way it is bent now, drawn
        /// toward <paramref name="pole"/> (a direction, may be zero). Out of reach it stretches as far as it is long. What hangs on the end goes along.
        /// </summary>
        public static void Reach(int up, int mid, int end, Vector3 to, Quaternion turn, Vector3 pole, Vector3[] p, Quaternion[] q)
        {
            Vector3 a = p[up], b = p[mid], c = p[end]; float l1 = (b - a).magnitude, l2 = (c - b).magnitude; Vector3 d = to - a; float far = d.magnitude; if (far < 1e-4f) return;
            Vector3 dir = d / far; far = Mathf.Clamp(far, Mathf.Abs(l1 - l2) + 0.02f, (l1 + l2) * 0.9995f); var at = a + dir * far;
            // the side it bends to: as it is now, about the new line
            Vector3 was = (c - a).normalized, bend = b - a; bend -= was * Vector3.Dot(bend, was); bend = Quaternion.FromToRotation(was, dir) * bend; if (bend.sqrMagnitude > 1e-8f) bend = bend.normalized * Mathf.Max(0.12f, bend.magnitude / l1);
            bend += pole; bend -= dir * Vector3.Dot(bend, dir); if (bend.sqrMagnitude < 1e-8f) bend = Vector3.Cross(dir, Vector3.right); bend.Normalize();
            float x = (l1 * l1 - l2 * l2 + far * far) / (2f * far), h = Mathf.Sqrt(Mathf.Max(0f, l1 * l1 - x * x)); var knee = a + dir * x + bend * h;
            q[up] = Quaternion.FromToRotation(b - a, knee - a) * q[up]; q[mid] = Quaternion.FromToRotation(c - b, at - knee) * q[mid]; p[mid] = knee;
            var r = turn * Quaternion.Inverse(q[end]); uint m = under[end]; for (int i = end; i < Count; i++) if ((m & (1u << i)) != 0) { p[i] = at + r * (p[i] - c); q[i] = r * q[i]; }
        }
    }
}
