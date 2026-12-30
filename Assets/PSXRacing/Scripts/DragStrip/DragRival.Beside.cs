using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE CAR BESIDE HIM (dragbeside-1230; the owner, 2026-12-30: "Whenever I go to the Drag Strip, a car never pulls up next to me unless I'm on the
    /// dragway. I see all the other cars have pairings"). The other car of his run used to wait two rows off and to start only once he stood in a lane.
    ///
    /// Now it waits at the back of the outermost row. As soon as he stands in the line it comes up from behind into the row on his right, stands level
    /// with him, moves up with him, drives in behind him and takes the lane he leaves free. Does he leave the line without a run, it goes back, unseen if it
    /// can, else down the track alone and home.
    /// </summary>
    public sealed partial class DragRival
    {
        /// <summary>The painted rows a car may stand in, from the left as their drivers see them; the first two are the line's own.</summary>
        static readonly float[] Painted = { -50.15f, -53.25f, -56.35f, -59.45f };
        static int Row(float s) { int r = 0; for (int i = 1; i < 4; i++) if (Mathf.Abs(s - Painted[i]) < Mathf.Abs(s - Painted[r])) r = i; return r; }
        /// <summary>The player's place, and how long he has been in the rows, or neither there nor on his way in.</summary>
        Vector2 his; float rowsT, goneT, sideT; bool goes, met, came; float comesT; int into = -1;
        Vector2 Here { get { var p = car.Body.position; return site.Strip(p.x, p.z); } }
        /// <summary>It is about to come up beside him, or on its way: his turn waits for it (not for ever).</summary>
        public bool Comes => job == Job.Wait && rowsT > 0f && rowsT < 12f || job == Job.Beside && !came && comesT < 14f;
        /// <summary>He drives over the track alone.</summary>
        public bool OnTrack { get { if (job != Job.Home) return false; var q = Here; return Mathf.Abs(q.y) < 19.5f && q.x > -46f && q.x < 830f; } }
        /// <summary>He stands level with the player, in the next row.</summary>
        public bool IsLevel { get { if (job != Job.Beside) return false; var q = Here; return Mathf.Abs(q.y - his.y) < 1.3f && Mathf.Abs(Mathf.Abs(q.x - his.x) - 3.1f) < 1.3f; } }

        /// <summary>A row, and the way from its front to where the lanes part.</summary>
        static List<Vector2> Trunk(int row, out float front)
        {
            float s = Painted[row]; front = -62f; float[] a = { -44.5f, -47.5f, -48.1f, -48.6f }, b = { -38.5f, -42f, -41.9f, -41.8f };
            return new List<Vector2> { P(s, -115f), P(s, front), P(-49.2f + 0.9f * (s - Painted[0]), -54.3f), P(a[row], -44f), P(b[row], -34f) };
        }
        /// <summary>What is left of a way for somebody who is at q.</summary>
        static Vector2[] From(Vector2 q, List<Vector2> w)
        {
            float best = float.MaxValue, at = 0f, cum = 0f;
            for (int i = 1; i < w.Count; i++) { var d = w[i] - w[i - 1]; float l = d.magnitude, x = Mathf.Clamp(Vector2.Dot(q - w[i - 1], d) / Mathf.Max(l, 0.01f), 0f, l), e = (w[i - 1] + d * (x / Mathf.Max(l, 0.01f)) - q).sqrMagnitude; if (e < best) { best = e; at = cum + x; } cum += l; }
            var left = new List<Vector2> { q }; cum = 0f; for (int i = 1; i < w.Count; i++) { cum += (w[i] - w[i - 1]).magnitude; if (cum > at + 3f || i == w.Count - 1) left.Add(w[i]); }
            return left.ToArray();
        }

        /// <summary>Where is the player, and what does it ask of him?</summary>
        void Look(Vector2 q, float dt)
        {
            var run = DragRun.Active; if (player == null || run == null) return; var o = player.transform.position; his = site.Strip(o.x, o.z);
            bool open = run.phase == DragRun.Phase.Open && run.lane < 0, rows = open && his.x > -61.3f && his.x < -48.3f && his.y > -106f && his.y <= -57.5f && Vector3.Dot(player.transform.forward, site.Right) > 0.8f;
            goes = open && his.x > -62f && his.x < -8f && his.y > -57.5f && his.y < 22f; rowsT = rows ? rowsT + dt : 0f; goneT = !open || goes || rows && job != Job.Behind ? 0f : goneT + dt;
            if (job == Job.Wait)
            {
                met = false; if (rowsT < 0.3f || run.shut != DragWeather.Shut.No) return; int r = Next(q); if (r < 0) return; Take(Into(q, r)); into = r; sideT = comesT = 0f; came = false; met = true; Now(Job.Beside);
                run.Say("YOUR OPPONENT PULLS UP BESIDE YOU\n" + Name, 6f);
                Debug.Log($"[DragRun] the other car ({spec.name}) comes up beside him: he is in row {Row(his.x) + 1} at t {his.y:0.0}, it goes into row {r + 1}"); return;
            }
            if (job == Job.Behind && rowsT > 0.3f && q.y < -57f) { Take(new[] { q, P(Painted[into = Row(q.x)], -55f) }); Now(Job.Beside); }   // (he rolled out of the front and back again)
            if (goneT > 2f) { Back(q); return; }
            if (job == Job.Beside)
            {
                if (goes) { Take(From(q, Trunk(Row(q.x), out _))); Now(Job.Behind); return; }
                int r = Next(q); if (r >= 0 && r != into && Mathf.Abs(Painted[into] - q.x) < 0.5f) { Take(Into(q, r)); into = r; }   // (he has changed his row)
                comesT += dt; if (IsLevel) came = true;
                sideT = IsLevel && Mathf.Abs(car.forwardSpeed) < 0.3f ? sideT + dt : 0f;
                if (!met && sideT > 0.4f) { met = true; Debug.Log($"[DragRun] the other car stands beside him, {Mathf.Abs(q.x - his.x):0.0} m to the {(q.x < his.x ? "right" : "left")}, {q.y - his.y:0.0} m ahead"); if (!DragLine.HisTurn) run.Say("YOU RUN AGAINST THE CAR BESIDE YOU\n" + Name, 4.5f); }   // (never over YOUR TURN)
            }
        }
        string Name => spec.name.ToUpperInvariant() + ", " + spec.hp + " HP";
        /// <summary>The row beside the player's that he can still get into behind him; -1: not yet.</summary>
        int Next(Vector2 q)
        {
            int mine = Row(q.x), h = Row(his.x); if (Mathf.Abs(mine - h) == 1) return mine; int r = h < 3 ? h + 1 : 2, over = Mathf.Abs(r - mine);
            return his.y - q.y >= (over == 0 ? 0f : over == 1 ? 7.5f : 10.5f) ? r : -1;
        }
        /// <summary>Into a row, as late as it can be done: the pair behind the player stands close.</summary>
        Vector2[] Into(Vector2 q, int r)
        {
            var w = new List<Vector2> { q }; float to = Painted[r], d = Mathf.Abs(to - q.x);
            if (d > 0.4f)
            {
                float l = d < 4f ? 8.5f : 11.5f, end = Mathf.Max(q.y + l, Mathf.Min(his.y - 1f, -62f)), from = end - l; if (from > q.y + 1f) w.Add(P(q.x, from));
                for (int k = 1; k <= 8; k++) { float x = k / 8f; w.Add(P(Mathf.Lerp(q.x, to, x * x * (3f - 2f * x)), from + l * x)); }
            }
            w.Add(P(to, -55f)); return w.ToArray();
        }
        /// <summary>Up to his level, and up the row with him.</summary>
        void Level(Vector2 q, float v)
        {
            float left = Mathf.Min(his.y, -61.5f) - q.y; if (Mathf.Abs(v) < 0.05f && left < 0.4f) { car.steerInput = 0f; Pedals(0f, 0.6f, false); return; }
            Follow(q, v, left > 12f ? 6f : 4f, left); var f = car.transform.forward; var fs = new Vector2(Vector3.Dot(f, site.Down), Vector3.Dot(f, site.Right)); float gap = DragLine.InFront(q, fs, 2.3f) - 1.5f;
            if (his.y > q.y && Mathf.Abs(his.x - q.x) < 1.9f) gap = Mathf.Min(gap, his.y - q.y - 6.1f); if (gap < 2f + v * v / 6f) Hold(Mathf.Min(wanted, Creep(gap)), v);
        }
        /// <summary>In behind him, up to where the lanes part: he chooses first.</summary>
        void After(Vector2 q, float v)
        {
            Follow(q, v, 6f, Mathf.Min(cum[cum.Length - 1] - along, (his - q).magnitude - 8.5f)); Clear(q, v);
        }
        /// <summary>He has left the line without a run. Unseen, the other car is at its place again; under his eyes it goes down the track alone, and home.</summary>
        void Back(Vector2 q)
        {
            car.steerInput = 0f; Pedals(0f, 0.6f, false); var w = site.World(WaitAt.x, WaitAt.y, car.transform.position.y);
            if (DragRun.Unseen(car.transform.position) && DragRun.Unseen(w)) { Debug.Log("[DragRun] he has left the line: the other car is back at its place"); Put(WaitAt.x, WaitAt.y, WaitYaw, -1); return; }
            if (goneT < 9f) return; int side = DragLine.Side(); if (side < 0) return; lane = side * 2 + 1;
            var a = new List<Vector2>(WayIn(q, lane)); var b = WayHome(lane); for (int i = 1; i < b.Length; i++) a.Add(b[i]); Take(a.ToArray()); top = 7f; Now(Job.Home); Debug.Log($"[DragRun] he has left the line: the other car runs alone, lane {lane + 1}");
        }
        /// <summary>Set down with him, in the row on his right (behind a black screen).</summary>
        public void PutBeside(float s, float t)
        {
            int r = Mathf.Min(3, Row(s) + 1); Put(Painted[r], t, WaitYaw, -1); his = P(s, t); into = r; Take(new[] { P(Painted[r], t), P(Painted[r], -55f) }); Now(Job.Beside); met = false; came = true; sideT = comesT = 0f;
        }
    }
}
