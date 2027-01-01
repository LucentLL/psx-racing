using UnityEngine;

namespace PSXRacing.People
{
    /// <summary>
    /// WHAT A PERSON DOES BESIDE HIS LOOP (owner, 2026-12-31, PC152 slide 14; LAB "peoplemove"). FEET: whoever is moved over the ground, or turns on the spot, takes steps:
    /// a foot that is down stays where it is, the other goes to where he will be; one rule for a step back, a walk and a jog (the run that was drawn for this
    /// looked like a cartoon). LIFE: the chest breathes, the weight goes from one foot to the other, the head looks about.
    /// </summary>
    public sealed partial class Person
    {
        struct Sole { public Vector3 at, from, to; public float yaw, yawFrom, yawTo, u, dur; public bool up; }
        Sole footL, footR; bool stepping; float gait, still, groundY; Vector3 lastPos, vel; float lastYaw, turnRate; bool placed; Vector3? glance; float glanceUntil, nod, wander, wanderTo, wanderAt;
        /// <summary>For the checks: he is taking steps now, and how fast he goes.</summary>
        public bool Stepping => stepping; public float Speed => vel.magnitude;
        /// <summary>He looks there for a moment (a car that comes).</summary>
        internal void Glance(Vector3 at, float seconds) { glance = at; glanceUntil = Time.time + seconds; }

        void Life(float now)
        {
            int k = Doing; float a = phase * 1.7f + now;
            // breath: chest and shoulders, 15 a minute
            float br = Mathf.Sin(a * 1.6f); Limbs.Turn(Limbs.Chest, Quaternion.Euler(-0.9f * br, 0f, 0f), p, q); Limbs.Turn(Limbs.Neck, Quaternion.Euler(0.8f * br, 0f, 0f), p, q);
            if (stepping) return;
            // weight: the hips go over one foot, stay, and go over the other; the feet stay (the four idle loops of the kit have it already)
            if (k >= PeopleKit.Signal)
            {
                float s = Mathf.Clamp(Mathf.PerlinNoise(a * 0.16f, fig.id * 3.7f) * 5f - 2.5f, -1f, 1f), z = Mathf.PerlinNoise(a * 0.23f, fig.id * 1.3f + 40f) - 0.5f; Vector3 fl = p[Limbs.FootL], fr = p[Limbs.FootR]; Quaternion tl = q[Limbs.FootL], tr = q[Limbs.FootR];
                Limbs.Move(Limbs.Pelvis, new Vector3(0.024f * s, -0.006f, 0.014f * z), p); Limbs.Turn(Limbs.Pelvis, Quaternion.Euler(0f, 0f, -1.4f * s), p, q); Limbs.Turn(Limbs.Spine, Quaternion.Euler(0f, 0f, 1.6f * s), p, q); Legs(fl, tl, fr, tr);
            }
        }

        void Legs(Vector3 l, Quaternion tl, Vector3 r, Quaternion tr)
        {
            Limbs.Reach(Limbs.ThighL, Limbs.ShinL, Limbs.FootL, l, tl, new Vector3(0f, 0f, 0.05f), p, q); Limbs.Reach(Limbs.ThighR, Limbs.ShinR, Limbs.FootR, r, tr, new Vector3(0f, 0f, 0.05f), p, q);
        }

        /// <summary>A small look about of his own now and then (nobody who films or gives the start).</summary>
        float Wander(float now)
        {
            int k = Doing; if (k == PeopleKit.Film || k == PeopleKit.Signal || k == PeopleKit.Clap) return 0f;
            if (now > wanderAt) { uint h = (uint)(fig.id * 73856093) ^ (uint)(int)(now * 10f) * 19349663u; h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15; wanderAt = now + 1.8f + (h & 255) / 255f * 4.5f; wanderTo = ((h >> 8) & 255) / 255f * 34f - 17f; nod = ((h >> 16) & 255) / 255f * 9f - 3f; }
            return wanderTo;
        }

        /// <summary>His feet for this frame, after the loop is laid out: <paramref name="dt"/> 0 = put him down as he stands.</summary>
        void Feet(float dt)
        {
            Vector3 pos = transform.position; float yawNow = transform.eulerAngles.y; if (!placed || dt <= 0f || (pos - lastPos).sqrMagnitude > 1.2f * 1.2f || dt > 0.3f) { placed = true; stepping = false; gait = 0f; vel = Vector3.zero; lastPos = pos; lastYaw = yawNow; return; }
            Vector3 v = (pos - lastPos) / dt; v.y = 0f; vel += (v - vel) * (1f - Mathf.Exp(-14f * dt)); if (v.sqrMagnitude < 1e-6f && vel.sqrMagnitude < 0.0025f) vel = Vector3.zero; turnRate = Mathf.DeltaAngle(lastYaw, yawNow) / dt; lastPos = pos; lastYaw = yawNow;
            Vector3 homeL = p[Limbs.FootL], homeR = p[Limbs.FootR]; float speed = vel.magnitude; var rot = Quaternion.Euler(0f, yawNow, 0f); var back = Quaternion.Inverse(rot);
            Vector3 wl = pos + rot * new Vector3(homeL.x, 0f, homeL.z), wr = pos + rot * new Vector3(homeR.x, 0f, homeR.z);
            if (!stepping)
            {
                if (speed < 0.12f && Mathf.Abs(turnRate) < 4f) { gait = Mathf.MoveTowards(gait, 0f, dt * 5f); if (gait <= 0f) return; }
                else { if (gait <= 0f) { footL = new Sole { at = wl, yaw = yawNow }; footR = new Sole { at = wr, yaw = yawNow }; } stepping = true; still = 0f; }
            }
            if (stepping)
            {
                gait = Mathf.MoveTowards(gait, 1f, dt * 8f); bool moves = speed > 0.12f;
                // a walk: one foot goes when the other is down. A jog: three steps a second, and the second foot leaves the ground before the first is back on it
                float jog = Mathf.Clamp01((speed - 1.6f) / 0.7f), dur = Mathf.Lerp(Mathf.Lerp(0.42f, 0.33f, speed / 1.6f), 0.45f, jog), next = Mathf.Lerp(1f, 0.74f, jog);
                // (where a foot comes down goes by how fast he is now, not when it left the ground: he starts and stops in the middle of a step)
                if (footL.up) footL.to = wl + vel * (footL.dur * (0.5f - footL.u + next)); if (footR.up) footR.to = wr + vel * (footR.dur * (0.5f - footR.u + next));
                Swing(ref footL, dt); Swing(ref footR, dt);
                if (!footL.up && !footR.up)
                {
                    // the one that is farther behind goes next
                    Vector3 lead = vel * (dur + dur * (next - 0.5f)); float el = Behind(footL, wl, yawNow), er = Behind(footR, wr, yawNow), least = moves ? 0.02f : 0.045f;
                    if (Mathf.Max(el, er) > least) { if (el >= er) Lift(ref footL, wl + lead, yawNow + turnRate * dur * 0.6f, dur); else Lift(ref footR, wr + lead, yawNow + turnRate * dur * 0.6f, dur); still = 0f; }
                    else if (!moves) { still += dt; if (still > 0.12f) stepping = false; }
                }
                else if (footL.up != footR.up && (jog > 0f && (footL.up ? footL.u : footR.u) >= next || speed > 1f && (footL.up ? footL.u : footR.u) > 0.5f && Mathf.Max(footL.up ? 0f : Behind(footL, wl, yawNow), footR.up ? 0f : Behind(footR, wr, yawNow)) > 0.40f))
                {
                    Vector3 lead = vel * (dur + dur * (next - 0.5f)); if (footL.up) { if (Behind(footR, wr, yawNow) > 0.08f) Lift(ref footR, wr + lead, yawNow + turnRate * dur * 0.6f, dur); } else if (Behind(footL, wl, yawNow) > 0.08f) Lift(ref footL, wl + lead, yawNow + turnRate * dur * 0.6f, dur);
                }
            }
            // ---- the body over them
            float run = Mathf.Clamp01(speed / 3f) * gait; Vector3 lv = back * vel; float stance = (footL.up ? 0f : 1f) - (footR.up ? 0f : 1f);
            Limbs.Move(Limbs.Pelvis, new Vector3(-Mathf.Sign(homeR.x) * 0.018f * stance * gait * Lifted(), -(0.012f + 0.045f * run) * gait + 0.022f * run * Mathf.Abs(Lifted() - 0.5f), 0f), p);
            Limbs.Turn(Limbs.Spine, Quaternion.Euler(Mathf.Clamp(lv.z * 2.6f + (lv.z < 0f ? 1.5f : 0f), -3f, 8f) * gait, 0f, Mathf.Clamp(-lv.x * 2f, -4f, 4f) * gait), p, q);
            Vector3 fl = Local(footL, homeL, pos, back, lv, out var tl), fr = Local(footR, homeR, pos, back, lv, out var tr); fl = Vector3.Lerp(homeL, fl, gait); fr = Vector3.Lerp(homeR, fr, gait);
            Quaternion ql = Quaternion.Slerp(q[Limbs.FootL], tl * q[Limbs.FootL], gait), qr = Quaternion.Slerp(q[Limbs.FootR], tr * q[Limbs.FootR], gait);
            // arms against the legs, bent when he hurries; not when they hold a camera or a flag
            int k = Doing; if (k == PeopleKit.Stand || k == PeopleKit.Hips || k == PeopleKit.Fold || k == PeopleKit.Talk)
            {
                float s = Mathf.Clamp((fl.z - fr.z) * 46f, -34f, 34f) * gait, bend = (8f + 46f * run) * gait;
                Limbs.Turn(Limbs.ArmL, Quaternion.Euler(s, 0f, 0f), p, q); Limbs.Turn(Limbs.ArmR, Quaternion.Euler(-s, 0f, 0f), p, q); Limbs.Turn(Limbs.ForeL, Quaternion.Euler(-bend - s * 0.3f, 0f, 0f), p, q); Limbs.Turn(Limbs.ForeR, Quaternion.Euler(-bend + s * 0.3f, 0f, 0f), p, q);
            }
            // (the shoulders turn against the hips)
            Limbs.Turn(Limbs.Chest, Quaternion.Euler(0f, Mathf.Clamp((fl.z - fr.z) * 9f, -6f, 6f) * gait, 0f), p, q);
            // (a long step: the hips come down until both legs reach the ground; PC153: in the jog the feet hung in the air)
            float low = 0f; if (!footL.up) low = Mathf.Max(low, Short(Limbs.ThighL, Limbs.ShinL, Limbs.FootL, fl)); if (!footR.up) low = Mathf.Max(low, Short(Limbs.ThighR, Limbs.ShinR, Limbs.FootR, fr)); if (low > 0f) Limbs.Move(Limbs.Pelvis, new Vector3(0f, -Mathf.Min(low, 0.14f) * gait, 0f), p);
            Legs(fl, ql, fr, qr);
        }

        /// <summary>How much too high the hip is for the foot to reach there.</summary>
        float Short(int up, int mid, int end, Vector3 to)
        {
            float leg = ((p[mid] - p[up]).magnitude + (p[end] - p[mid]).magnitude) * 0.995f; Vector3 d = p[up] - to; float flat = d.x * d.x + d.z * d.z; return d.y - Mathf.Sqrt(Mathf.Max(0.05f, leg * leg - flat));
        }

        float Lifted() => footL.up ? Mathf.Sin(Mathf.PI * footL.u) : footR.up ? Mathf.Sin(Mathf.PI * footR.u) : 0f;
        static float Behind(in Sole f, Vector3 home, float yaw) { Vector3 d = home - f.at; d.y = 0f; return d.magnitude + Mathf.Abs(Mathf.DeltaAngle(f.yaw, yaw)) * 0.004f; }
        static void Lift(ref Sole f, Vector3 to, float yaw, float dur) { f.up = true; f.u = 0f; f.dur = dur; f.from = f.at; f.to = to; f.yawFrom = f.yaw; f.yawTo = yaw; }
        void Swing(ref Sole f, float dt)
        {
            if (!f.up) return; f.u += dt / f.dur; if (f.u >= 1f) { f.up = false; f.at = f.to; f.yaw = f.yawTo; return; }
            float e = f.u * f.u * (3f - 2f * f.u); f.at = Vector3.Lerp(f.from, f.to, e); f.yaw = Mathf.LerpAngle(f.yawFrom, f.yawTo, e);
        }
        /// <summary>A foot in his own frame: over the ground it stands on, lifted while it goes, heel first when he goes forward.</summary>
        Vector3 Local(in Sole f, Vector3 home, Vector3 pos, Quaternion back, Vector3 lv, out Quaternion turn)
        {
            Vector3 d = f.at - pos; d.y = 0f; Vector3 l = back * d; l.y = 0f; var h0 = new Vector3(home.x, 0f, home.z); l = h0 + Vector3.ClampMagnitude(l - h0, 0.44f); l.y = home.y; float ahead = Mathf.Clamp(lv.z / 3f, -0.4f, 1f), pitch = 0f;
            if (f.up) { l.y += Mathf.Sin(Mathf.PI * f.u) * (0.045f + 0.17f * Mathf.Abs(ahead)); pitch = Mathf.Lerp(38f, -14f, Mathf.Clamp01(f.u * 1.25f)) * ahead; }
            else { float behind = Mathf.Max(0f, home.z - l.z); pitch = Mathf.Clamp(behind * 95f, 0f, 38f) * Mathf.Max(0f, ahead); l.y += behind * 0.16f * Mathf.Max(0f, ahead); }   // (the heel leaves first)
            turn = Quaternion.Euler(0f, Mathf.DeltaAngle(transform.eulerAngles.y, f.yaw), 0f) * Quaternion.Euler(pitch, 0f, 0f); return l;
        }
    }
}
