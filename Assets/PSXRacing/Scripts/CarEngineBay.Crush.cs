using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing
{
    /// <summary>
    /// THE ENGINE AND ITS BAY FOLLOW THE CRUSH (147b, coordinator 12-28: the Civic at 35 and 45 mph into a wall lost half a metre
    /// of its nose, and its engine, header, hoses and battery box stood in front of the bumper as before). The stand-ins' radiator
    /// and battery had learned it (<see cref="Pressed"/>), a whole engine never moved.
    ///
    /// One pass a hit, on the crash worker: the shut body is bent once more beside the game (the same dents, the same code), and what
    /// its skin leaves free is read off it from the front, both sides and above, two centimetres a cell, against the same reading of
    /// the straight body. Then the engine goes back in one piece as far as its firewall lets it, each piece of the kit as far as it
    /// has room, and what still stands too far out is pressed into the last hand's breadth behind the skin, the outer parts more than
    /// the inner ones, so nothing changes places. Where the skin has not moved nothing moves, to the bit; a repair puts the model's
    /// own points back.
    /// </summary>
    public partial class CarEngineBay
    {
        /// <summary>For a bench: the last car's work beside the game, and the longest steps on the main thread, ms; how far the engine went
        /// back in one piece, and the farthest any point went.</summary>
        public static double CrushWorkMs, CrushShapeMs, CrushAskMs, CrushPutMs;
        public static float CrushSlid, CrushMost;
        /// <summary>For a bench: this point of the engine says where each step put it.</summary>
        public static int CrushTrace = -1; public static string CrushTraced = "";
        /// <summary>The bay wears a crushed shape now.</summary>
        public bool CrushedNow => crushOn;
        /// <summary>A shape is still on its way (play: a few frames after the body's own).</summary>
        public bool CrushPending => crushJob != null;
        /// <summary>The bay has answered the body's last shape.</summary>
        public bool CrushSettled => crushJob == null && crushSeen == CrashBody.VersionOf(body);
        /// <summary>Another number for every other shape the bay's meshes take: a piece cut out of them is cut out anew.</summary>
        public int ShapeNo { get; private set; }

        Crush crushJob;
        bool crushOn; int crushSeen = -1, crushSig, crushStep;
        Vector3[] engRest, frontRest, engNow, kitCrushed, frontNow;
        int clutchFrom, clutchCount;
        Vector3 fitMin, fitMax;

        const MeshUpdateFlags Calm = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;

        /// <summary>The body has a new shape, or its old one back (every frame in play; the tools ask through CarParts.Struck).</summary>
        internal void Follow()
        {
            if (!Ready || disposed || body == null || engineF == null || kitF == null) return;
            bool now = !Application.isPlaying;
            int v = CrashBody.VersionOf(body);
            if (v == 0) { if (crushSeen != 0) { crushSeen = 0; Straight(); } return; }      // (repaired: at once, whatever is under way)
            if (crushJob != null)
            {
                if (crushJob.state == 0) return;
                if (crushJob.state == 2) { crushJob = null; Show(shown); }
                else { Put(false); return; }
            }
            if (v == crushSeen) return;
            var dents = CrashBody.On(body, out toBoxNow, out _);
            if (dents == null || dents.Count == 0) { crushSeen = v; Straight(); return; }
            int sig = CrashBody.Signature(dents);
            if (crushOn && sig == crushSig) { crushSeen = v; return; }      // (the same blow on another body: the open one)
            var src = CrashSource.Of(def.bodyMesh, CarCovers.For(def, def.bodyMesh), now, null, def);
            if (src == null || src.failed != null) { crushSeen = v; return; }
            if (!src.ready) return;
            crushSeen = v; crushSig = sig;
            CrashCost.In("the engine asked");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            if (engRest == null) engRest = engineF.sharedMesh.vertices;
            if (engNow == null || engNow.Length != engRest.Length) engNow = new Vector3[engRest.Length];
            if (kitRest == null) kitRest = kitF.sharedMesh.vertices;
            if (kitCrushed == null || kitCrushed.Length != kitRest.Length) kitCrushed = new Vector3[kitRest.Length];
            if (frontRest == null) frontRest = frontF != null ? frontF.sharedMesh.vertices : Array.Empty<Vector3>();
            if (frontNow == null || frontNow.Length != frontRest.Length) frontNow = new Vector3[frontRest.Length];
            var at = Matrix4x4.TRS(engineF.transform.localPosition, engineF.transform.localRotation, engineF.transform.localScale);
            var job = new Crush
            {
                src = src, toBox = toBoxNow, dents = dents.ToArray(), wheels = WheelsOf(def, toBoxNow), rolls = CrashShape.Front && CrashWheels.For(body) != null, S = body.transform.localScale,
                at = at, unat = at.inverse, seat = FrontSeat, room = RoomBehind(),
                eng = engRest, kit = kitRest, front = frontRest, engNow = engNow, kitNow = kitCrushed, frontNow = frontNow,
                parts = kitParts.ToArray(), clutchFrom = clutchFrom, clutchCount = clutchCount,
            };
            crushJob = job; crushStep = 0;
            CrushAskMs = Math.Max(CrushAskMs, sw.Elapsed.TotalMilliseconds);
            if (now) job.Do(); else { CrashWorker.Do(job.Do); if (!crushOn) Show(shown); }
            CrashCost.Out();
            if (now) { if (job.state == 1) Put(true); else crushJob = null; }
        }
        Matrix4x4 toBoxNow;

        /// <summary>The finished shape onto the meshes: the engine in one frame, the kit in the next.</summary>
        void Put(bool all)
        {
            var job = crushJob;
            CrashCost.In("the engine follows");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            CrushWorkMs = job.ms; CrushShapeMs = job.shapeMs; CrushSlid = job.slid; CrushMost = job.most;
            if (!job.moved) { crushJob = null; if (crushOn) Straight(); else { RestPose(true); Show(shown); } }
            else
            {
                if (crushStep == 0) { engineF.sharedMesh.SetVertices(engNow, 0, engNow.Length, Calm); crushStep = 1; }
                else all = true;
                if (all)
                {
                    RestPose(false);
                    kitF.sharedMesh.SetVertices(kitCrushed, 0, kitCrushed.Length, Calm);
                    if (frontF != null) frontF.sharedMesh.SetVertices(frontNow, 0, frontNow.Length, Calm);
                    crushOn = true; crushJob = null; ShapeNo++;
                    Show(shown);
                }
            }
            CrushPutMs = Math.Max(CrushPutMs, sw.Elapsed.TotalMilliseconds);
            CrashCost.Out();
        }

        /// <summary>What <see cref="Pressed"/> and <see cref="KitPressed"/> had done for the first frames is taken back: the crushed points hold all of it.</summary>
        void RestPose(bool kitToo)
        {
            if (frontF != null) { frontF.transform.localPosition = FrontSeat; frontF.transform.localScale = Vector3.one; }
            bool any = false;
            for (int i = 0; i < kitParts.Count; i++) { var k = kitParts[i]; any |= k.back != 0f; k.back = 0f; kitParts[i] = k; }
            kitMoved = false;
            if (any && kitToo && kitRest != null) kitF.sharedMesh.SetVertices(kitRest, 0, kitRest.Length, Calm);
        }

        /// <summary>Repaired: every point where the model has it.</summary>
        void Straight()
        {
            Forget(); crushSig = 0; ShapeNo++;
            if (!crushOn) { RestPose(true); Show(shown); return; }
            crushOn = false;
            if (engineF != null && engRest != null) engineF.sharedMesh.SetVertices(engRest, 0, engRest.Length, Calm);
            if (kitF != null && kitRest != null && kitF.sharedMesh.vertexCount == kitRest.Length) kitF.sharedMesh.SetVertices(kitRest, 0, kitRest.Length, Calm);
            if (frontF != null && frontRest != null) frontF.sharedMesh.SetVertices(frontRest, 0, frontRest.Length, Calm);
            RestPose(false);
            Show(shown);
        }

        /// <summary>A shape under way is not waited for; its worker keeps the arrays it writes to.</summary>
        void Forget()
        {
            if (crushJob != null && crushJob.state == 0) engNow = kitCrushed = frontNow = null;
            crushJob = null;
        }

        /// <summary>The kit is about to be built anew, or the engine to go.</summary>
        void Uncrush(bool engineToo)
        {
            if (!engineToo) Straight();
            Forget(); crushOn = false; crushSeen = -1; crushSig = 0;
            frontRest = null; if (engineToo) engRest = null;
        }

        /// <summary>How far the engine may go back in one piece: to its firewall, and that gives a hand's thickness.</summary>
        float RoomBehind()
        {
            const float Gives = 0.05f;
            var cb = pdef.engineClearBox;
            if (cb == null || cb.Length != 6) return Gives;
            Vector3 b = Quaternion.Inverse(pdef.engineMountRot) * new Vector3(0f, 0f, -FrontAhead);
            int a = Mathf.Abs(b.x) > Mathf.Abs(b.y) && Mathf.Abs(b.x) > Mathf.Abs(b.z) ? 0 : Mathf.Abs(b.y) > Mathf.Abs(b.z) ? 1 : 2;
            float free = a == 0 ? b.x > 0f ? cb[2] - fitMax.x * Scale : cb[3] + fitMin.x * Scale
                       : a == 1 ? b.y > 0f ? cb[0] - fitMax.y * Scale : cb[1] + fitMin.y * Scale
                                : b.z > 0f ? cb[4] - fitMax.z * Scale : cb[5] + fitMin.z * Scale;
            return Mathf.Clamp(free, 0f, 0.12f) + Gives;
        }

        /// <summary>As CrashBody has them (its own is private; the two go together).</summary>
        static CrashWork.Wheel[] WheelsOf(CarModelDef def, Matrix4x4 toBox)
        {
            if (def == null || def.wheelRadius <= 0f) return Array.Empty<CrashWork.Wheel>();
            var w = new CrashWork.Wheel[4];
            var back = Quaternion.Inverse(Quaternion.Euler(0f, def.bodyYaw, 0f));
            float wide = def.wheelMesh != null ? def.wheelMesh.bounds.extents.x * def.wheelMeshScale : 0.1f;
            for (int i = 0; i < 4; i++)
            {
                bool rear = i > 1;
                float t = (rear && def.trackRear > 0f ? def.trackRear : def.trackWidth) * 0.5f;
                Vector3 hub = new Vector3(i % 2 == 0 ? -t : t, def.wheelRadius - def.bodyYOffset, (rear ? -0.5f : 0.5f) * def.wheelbase - def.bodyZOffset);
                w[i].c = toBox.MultiplyPoint3x4(back * hub);
                w[i].r = rear && def.tyreRadiusRear > 0f ? Mathf.Max(def.wheelRadius, def.tyreRadiusRear * def.wheelMeshScale) : def.wheelRadius;
                w[i].half = Mathf.Clamp(rear && def.tyreWidthRear > 0f ? def.tyreWidthRear * 0.5f : wide, 0.07f, 0.18f);
            }
            return w;
        }

        // =====================================================================
        //  Beside the game: arrays only
        // =====================================================================
        sealed class Crush
        {
            public CrashSource src; public Matrix4x4 toBox, at, unat; public Dent[] dents; public CrashWork.Wheel[] wheels; public bool rolls;
            public Vector3 S, seat; public float room;
            public Vector3[] eng, kit, front, engNow, kitNow, frontNow;
            public KitPart[] parts; public int clutchFrom, clutchCount;
            public volatile int state;       // 0 under way, 1 done, 2 it failed: the bay stays as it is
            public bool moved; public float slid, most; public double ms, shapeMs;

            /// <summary>A cell of the readings, and how far inside the skin the bay stays.</summary>
            const float Cell = 0.02f, Skin = 0.02f, Band = 0.12f, BandSide = 0.08f, BandTop = 0.05f, Steep = 1.6f, None = -1e6f;

            // (kept per worker: a crash makes no garbage of these)
            sealed class Bench { public CrashWork shape = new CrashWork(); public Vector3[] P0, P, R, B, Q; }
            [ThreadStatic] static Bench bench;
            static Vector3[] Room(ref Vector3[] a, int n) { if (a == null || a.Length < n) a = new Vector3[n]; return a; }

            public void Do()
            {
                try { Run(); state = 1; }
                catch (Exception e) { Debug.LogWarning("[CarEngineBay] the engine cannot follow: " + e); state = 2; }
            }

            /// <summary>One side the skin is read from. A point becomes (across, up or along, how far OUT on that side).</summary>
            sealed class View
            {
                public int kind;      // 0 the end the engine stands at, 1 left, 2 right, 3 above
                public float end, u0, v0, band; public int nu, nv;
                public float[] lim, gone, far;      // where the skin is, how far it came in, how far out the bay reaches
                public float[] raw1;            // (from above: what really is there, holes and all)
                public float[] own0, own1;      // (from above: the skin itself, straight and bent, a reading per cell and nothing smoothed)
                public int Place(Vector3 q) { int x = Mathf.FloorToInt((q.x - u0) / Cell), y = Mathf.FloorToInt((q.y - v0) / Cell); return x < 0 || y < 0 || x >= nu || y >= nv ? -1 : y * nu + x; }
                public Vector3 To(Vector3 p) => kind == 0 ? new Vector3(p.x, p.y, end * p.z) : kind == 3 ? new Vector3(p.x, p.z, p.y) : new Vector3(p.z, p.y, kind == 1 ? -p.x : p.x);
                public Vector3 From(Vector3 q) => kind == 0 ? new Vector3(q.x, q.y, end * q.z) : kind == 3 ? new Vector3(q.x, q.z, q.y) : new Vector3(kind == 1 ? -q.z : q.z, q.y, q.x);
                public Vector3 Out => kind == 0 ? new Vector3(0f, 0f, end) : kind == 3 ? Vector3.up : kind == 1 ? Vector3.left : Vector3.right;

                /// <summary>Between the four cells round a place.</summary>
                public float At(float[] a, float u, float v)
                {
                    float x = Mathf.Clamp((u - u0) / Cell - 0.5f, 0f, nu - 1.001f), y = Mathf.Clamp((v - v0) / Cell - 0.5f, 0f, nv - 1.001f);
                    int i = (int)x, j = (int)y, k = j * nu + i; x -= i; y -= j;
                    return (a[k] * (1f - x) + a[k + 1] * x) * (1f - y) + (a[k + nu] * (1f - x) + a[k + nu + 1] * x) * y;
                }

                /// <summary>How far out this point is over the skin (under 0: behind it), and 0..1 how much the skin there has moved at all.</summary>
                public float Over(Vector3 q, out float on) { on = Mathf.Clamp01(At(gone, q.x, q.y) / 0.02f); return on <= 0f ? -1f : q.z - (At(lim, q.x, q.y) - Skin); }
            }

            void Run()
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var b = bench ?? (bench = new Bench());
                b.shape.wheels = wheels; b.shape.rolls = rolls;
                b.shape.Run(src, toBox, dents); shapeMs = sw.Elapsed.TotalMilliseconds;
                // ---- everything in the body's own directions, in metres
                int ne = eng.Length, nk = kit.Length, nf = front.Length, n = ne + nk + nf, ns = src.pos.Length;
                Vector3[] P0 = Room(ref b.P0, n), P = Room(ref b.P, n), R = Room(ref b.R, ns), B = Room(ref b.B, ns);
                for (int i = 0; i < ne; i++) P0[i] = at.MultiplyPoint3x4(eng[i]);
                for (int i = 0; i < nk; i++) P0[ne + i] = kit[i];
                for (int i = 0; i < nf; i++) P0[ne + nk + i] = front[i] + seat;
                Vector3 lo = Vector3.one * 1e6f, hi = -lo, elo = lo, ehi = hi;
                for (int i = 0; i < n; i++) { P[i] = P0[i]; lo = Vector3.Min(lo, P0[i]); hi = Vector3.Max(hi, P0[i]); if (i < ne) { elo = Vector3.Min(elo, P0[i]); ehi = Vector3.Max(ehi, P0[i]); } }
                var V = b.shape.verts;
                for (int i = 0; i < ns; i++) { R[i] = Vector3.Scale(S, src.pos[i]); B[i] = Vector3.Scale(S, V[i].p); }
                float end = (elo.z + ehi.z) * 0.5f < src.bounds.center.z * S.z ? -1f : 1f;
                moved = false; slid = most = 0f;
                var views = new View[4];
                bool any = false; int say = CrushTrace; if (say >= 0 && say < ne) CrushTraced = $"point {say}"; else say = -1;
                void Say(string step)
                {
                    if (say < 0) return;
                    CrushTraced += $"\n          {step}: {P[say]:F3}";
                    foreach (var w in views)
                    {
                        if (w == null) continue;
                        var q = w.To(P[say]); int c = w.Place(q); float o = w.Over(q, out float on);
                        CrushTraced += $"; side {w.kind}: out {q.z:F3}, over the limit {o:F3} (counts {on:F2}), limit {(c < 0 ? 9f : w.lim[c]):F3}" + (w.own1 != null && c >= 0 ? $", the skin itself {w.own0[c]:F3} to {w.own1[c]:F3}, what is there {w.raw1[c]:F3}" : "");
                    }
                }
                for (int k = 0; k < 4; k++) { views[k] = Read(k, end, lo, hi, P0, n, R, B, ns, b); any |= views[k] != null; }
                if (any)
                {
                    var f = views[0];
                    if (f != null)
                    {
                        // ---- in one piece first: the engine to its firewall, what stands in the bay as far as it has room
                        float Need(int from, int count, float had) { float m = had; for (int i = from; i < from + count; i++) { float o = f.Over(f.To(P[i]), out float on) * on; if (o > m) m = o; } return m; }
                        void Slide(int from, int count, float s) { if (s <= 0f) return; for (int i = from; i < from + count; i++) P[i].z -= end * s; }
                        float rear = end > 0f ? elo.z : -ehi.z, fore = end > 0f ? ehi.z : -elo.z, wall = rear - room;
                        slid = Mathf.Min(room, Need(0, ne, 0f));
                        Slide(0, ne, slid); Slide(ne + clutchFrom, clutchCount, slid);
                        foreach (var k in parts)
                        {
                            float back = float.MaxValue;
                            for (int i = ne + k.from; i < ne + k.from + k.count; i++) back = Mathf.Min(back, end * P[i].z);
                            Slide(ne + k.from, k.count, Mathf.Min(Need(ne + k.from, k.count, 0f), Mathf.Max(0f, back - wall)));
                        }
                        if (nf > 0)
                        {
                            float back = float.MaxValue;
                            for (int i = ne + nk; i < n; i++) back = Mathf.Min(back, end * P[i].z);
                            Slide(ne + nk, nf, Mathf.Min(0.6f * Need(ne + nk, nf, 0f), Mathf.Max(0f, back - (fore - slid) - 0.01f)));
                        }
                    }
                    Say("slid");
                    // ---- then what is still too far out, pressed in behind the skin
                    for (int k = 0; k < 4; k++) if (views[k] != null) Press(views[k], P, n);
                    Say("pressed");
                    // (one way in had opened another: the front once more, then the hood)
                    for (int k = 0; k < 4; k += 3)
                    {
                        var w = views[k]; if (w == null) continue;
                        for (int i = 0; i < n; i++) { var q = w.To(P[i]); float o = w.Over(q, out float on); if (o > 0f && on > 0f) { q.z -= o * on; P[i] = w.From(q); } }
                    }
                    // (and from above against the skin as it is, not its smoothed reading: a low spot at the bucket of a pop-up lamp left one point of
                    // the 240SX's engine half an inch over the sheet, 12-29. Only what the straight car covered)
                    if (views[3] != null)
                    {
                        var w = views[3];
                        for (int i = 0; i < n; i++)
                        {
                            // (the reading is the highest of its square: where the bent sheet falls steeply across it a point was under the reading and
                            // still half an inch over the metal, the '96 fastback's corner. There the lowest round it counts, where the sheet has moved)
                            var q = w.To(P[i]); int c = w.Place(q); if (c < 0 || w.own1[c] <= None || q.z <= w.own1[c] - 0.034f) continue;
                            if (q.z <= w.own1[c] - 0.004f && (w.own0[c] <= None || Mathf.Abs(w.own0[c] - w.own1[c]) < 0.004f)) continue;
                            var q0 = w.To(P0[i]); int c0 = w.Place(q0); if (c0 < 0 || w.own0[c0] <= None || q0.z > w.own0[c0]) continue;
                            float low = w.own1[c];
                            for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) { int x = c % w.nu + dx, y = c / w.nu + dy; if (x < 0 || y < 0 || x >= w.nu || y >= w.nv) continue; float z = w.own1[y * w.nu + x]; if (z > None && z < low) low = z; }
                            low = Mathf.Max(low, w.own1[c] - 0.03f) - 0.004f; if (q.z <= low) continue;
                            q.z = low; P[i] = w.From(q);
                        }
                        // (in a gap wider than a hand the skin counts as standing, Read. But what lies in the gap, a finger under a point's tip, that point
                        // is under too: one of the '96 fastback's engine, corner at 45 mph)
                        for (int i = 0; i < n; i++)
                        {
                            var q = w.To(P[i]); int c = w.Place(q); if (c < 0 || w.raw1[c] <= None || w.own1[c] <= None || w.own1[c] - w.raw1[c] < 0.04f || q.z <= w.raw1[c]) continue;
                            var q0 = w.To(P0[i]); int c0 = w.Place(q0); if (c0 < 0 || w.own0[c0] <= None || q0.z > w.own0[c0]) continue;
                            float top = None;
                            for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++) { int x = c % w.nu + dx, y = c / w.nu + dy; if (x >= 0 && y >= 0 && x < w.nu && y < w.nv) top = Mathf.Max(top, w.raw1[y * w.nu + x]); }
                            if (top >= q.z || q.z - top > 0.04f) continue;
                            q.z = Mathf.Min(top, w.raw1[c]) - 0.004f; P[i] = w.From(q);
                        }
                    }
                    Say("at the end");
                    float far = 0f;
                    for (int i = 0; i < n; i++) far = Mathf.Max(far, (P[i] - P0[i]).sqrMagnitude);
                    most = Mathf.Sqrt(far); moved = most > 1e-4f;
                }
                if (moved)
                {
                    // (a point that did not move keeps the model's own numbers)
                    for (int i = 0; i < ne; i++) engNow[i] = P[i] == P0[i] ? eng[i] : unat.MultiplyPoint3x4(P[i]);
                    for (int i = 0; i < nk; i++) kitNow[i] = P[ne + i] == P0[ne + i] ? kit[i] : P[ne + i];
                    for (int i = 0; i < nf; i++) frontNow[i] = P[ne + nk + i] == P0[ne + nk + i] ? front[i] : P[ne + nk + i] - seat;
                }
                ms = sw.Elapsed.TotalMilliseconds;
            }

            /// <summary>The skin from one side, straight and bent (null: it has not moved there).</summary>
            View Read(int kind, float end, Vector3 lo, Vector3 hi, Vector3[] P0, int n, Vector3[] R, Vector3[] B, int ns, Bench b)
            {
                var w = new View { kind = kind, end = end, band = kind == 0 ? Band : kind == 3 ? BandTop : BandSide };
                Vector3 a = w.To(lo), c = w.To(hi), l = Vector3.Min(a, c), h = Vector3.Max(a, c);
                const float Round = 0.20f;
                w.u0 = l.x - Round; w.v0 = l.y - Round;
                w.nu = Mathf.Max(2, Mathf.CeilToInt((h.x - l.x + 2f * Round) / Cell)); w.nv = Mathf.Max(2, Mathf.CeilToInt((h.y - l.y + 2f * Round) / Cell));
                int m = w.nu * w.nv;
                var Q = Room(ref b.Q, Mathf.Max(ns, n));
                float from = l.z - 0.3f;
                var L0 = new float[m]; var L1 = new float[m];
                for (int i = 0; i < ns; i++) Q[i] = w.To(R[i]);
                Raster(w, Q, src.tris, from, L0);
                for (int i = 0; i < ns; i++) Q[i] = w.To(B[i]);
                Raster(w, Q, src.tris, from, L1);
                if (kind == 3) w.raw1 = (float[])L1.Clone();
                bool same = true;
                for (int i = 0; i < m && same; i++) same = Mathf.Abs(L0[i] - L1[i]) < 1e-5f;
                if (same) return null;
                for (int i = 0; i < n; i++) Q[i] = w.To(P0[i]);
                var reach = Reach(w, Q, n, 1);
                // ---- a torn seam or a gap under a lifted hood is no skin half a metre in: where the blow itself brings the metal that belongs
                // over this cell (it comes from further out), there the skin counts as standing
                Vector3 Unit(Vector3 e) => toBox.MultiplyVector(new Vector3(e.x / S.x, e.y / S.y, e.z / S.z));
                Vector3 bx = Unit(Vector3.right), by = Unit(Vector3.up), bz = Unit(Vector3.forward);
                var F = bench.shape.fields;
                for (int i = 0; i < m; i++)
                {
                    if (L0[i] <= None || L0[i] - L1[i] < 0.05f) continue;
                    float u = w.u0 + (i % w.nu + 0.5f) * Cell, v = w.v0 + (i / w.nu + 0.5f) * Cell, su = u, sv = v, z = 0f;
                    bool there = true;
                    for (int go = 0; go < 4 && there; go++)
                    {
                        int x = Mathf.FloorToInt((su - w.u0) / Cell), y = Mathf.FloorToInt((sv - w.v0) / Cell);
                        there = x >= 0 && y >= 0 && x < w.nu && y < w.nv && L0[y * w.nu + x] > None;
                        if (!there) break;
                        z = L0[y * w.nu + x];
                        Vector3 p = w.From(new Vector3(su, sv, z)), mv = Vector3.zero; float none = 0f;
                        p = toBox.MultiplyPoint3x4(new Vector3(p.x / S.x, p.y / S.y, p.z / S.z));
                        for (int k = 0; k < F.Length; k++) F[k].Push(p, Vector3.zero, Vector3.zero, 1f, ref mv, ref none);
                        Vector3 d = w.To(new Vector3(Vector3.Dot(mv, bx), Vector3.Dot(mv, by), Vector3.Dot(mv, bz)));
                        su = u - d.x; sv = v - d.y; z += d.z;
                    }
                    // (nothing comes to this cell any more, the nose ends before it: what is seen through it there is the far side of the car)
                    if (!there) { if (L0[i] - L1[i] > 0.10f) L1[i] = None; }
                    else if (L1[i] < z - 0.10f) L1[i] = z - 0.03f;
                }
                if (kind == 3) { w.own0 = (float[])L0.Clone(); w.own1 = (float[])L1.Clone(); }
                // ---- where a reading counts: skin in front of the bay, not seen edge-on; the rest takes its neighbours' (mouths, slots, arches)
                var ok = new bool[m]; int good = 0;
                for (int i = 0; i < m; i++)
                {
                    ok[i] = L0[i] > None && L1[i] > None && L0[i] >= reach[i] - 0.03f && !EdgeOn(w, L0, i) && !EdgeOn(w, L1, i);
                    if (ok[i]) good++;
                }
                if (good == 0) return null;
                var own0 = kind == 0 ? (float[])L0.Clone() : null; var own1 = kind == 0 ? (float[])L1.Clone() : null;
                Fill(w, ok, L0, L1);
                Lower(w, L0); Lower(w, L1);
                // (from the front, over the bumper's lip: the hood's own edge there, not the bumper's face below it)
                if (kind == 0)
                    for (int i = 0; i < m; i++)
                    {
                        if (own0[i] <= None || own1[i] <= None || own0[i] < reach[i] - 0.03f) continue;
                        L0[i] = Mathf.Max(L0[i] - 0.15f, Mathf.Min(L0[i], own0[i])); L1[i] = Mathf.Max(L1[i] - 0.15f, Mathf.Min(L1[i], own1[i]));
                    }
                w.gone = new float[m]; w.lim = L1;
                bool any = false;
                for (int i = 0; i < m; i++) { w.gone[i] = Mathf.Max(0f, L0[i] - L1[i]); any |= w.gone[i] > 0.002f; }
                return any ? w : null;
            }

            /// <summary>The outermost skin over each cell.</summary>
            static void Raster(View w, Vector3[] Q, int[] T, float from, float[] L)
            {
                for (int i = 0; i < L.Length; i++) L[i] = None;
                float k = 1f / Cell;
                for (int t = 0; t + 2 < T.Length; t += 3)
                {
                    Vector3 a = Q[T[t]], b = Q[T[t + 1]], c = Q[T[t + 2]];
                    if (a.z < from && b.z < from && c.z < from) continue;
                    float ax = (a.x - w.u0) * k - 0.5f, ay = (a.y - w.v0) * k - 0.5f, bx = (b.x - w.u0) * k - 0.5f, by = (b.y - w.v0) * k - 0.5f, cx = (c.x - w.u0) * k - 0.5f, cy = (c.y - w.v0) * k - 0.5f;
                    int i0 = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(ax, Mathf.Min(bx, cx)) - 0.02f)), i1 = Mathf.Min(w.nu - 1, Mathf.FloorToInt(Mathf.Max(ax, Mathf.Max(bx, cx)) + 0.02f));
                    int j0 = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(ay, Mathf.Min(by, cy)) - 0.02f)), j1 = Mathf.Min(w.nv - 1, Mathf.FloorToInt(Mathf.Max(ay, Mathf.Max(by, cy)) + 0.02f));
                    if (i1 < i0 || j1 < j0) continue;
                    float area = (bx - ax) * (cy - ay) - (cx - ax) * (by - ay);
                    if (Mathf.Abs(area) < 1e-6f) continue;
                    float o = 1f / area;
                    for (int j = j0; j <= j1; j++)
                        for (int i = i0; i <= i1; i++)
                        {
                            float u = ((i - ax) * (cy - ay) - (cx - ax) * (j - ay)) * o, v = ((bx - ax) * (j - ay) - (i - ax) * (by - ay)) * o;
                            if (u < -0.01f || v < -0.01f || u + v > 1.01f) continue;
                            float z = a.z + u * (b.z - a.z) + v * (c.z - a.z);
                            int at = j * w.nu + i;
                            if (z > L[at]) L[at] = z;
                        }
                }
            }

            static bool EdgeOn(View w, float[] L, int i)
            {
                int x = i % w.nu, y = i / w.nu; const float D = Steep * Cell;
                bool Far(int j) => L[j] > None && Mathf.Abs(L[j] - L[i]) > D;
                return x > 0 && Far(i - 1) || x < w.nu - 1 && Far(i + 1) || y > 0 && Far(i - w.nu) || y < w.nv - 1 && Far(i + w.nu);
            }

            /// <summary>Cells without a reading of their own take the mean of what lies round them, from the rim inwards.</summary>
            static void Fill(View w, bool[] ok, float[] A, float[] B)
            {
                int nu = w.nu, nv = w.nv; var now = new List<int>(); var next = new List<int>(); var seen = new bool[ok.Length];
                void Round(int i, List<int> to)
                {
                    int x = i % nu, y = i / nu;
                    for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                    {
                        int a = x + dx, b = y + dy; if (a < 0 || b < 0 || a >= nu || b >= nv) continue;
                        int j = b * nu + a; if (!ok[j] && !seen[j]) { seen[j] = true; to.Add(j); }
                    }
                }
                for (int i = 0; i < ok.Length; i++) if (ok[i]) Round(i, now);
                while (now.Count > 0)
                {
                    foreach (int i in now)
                    {
                        int x = i % nu, y = i / nu, c = 0; float sa = 0f, sb = 0f;
                        for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                        {
                            int a = x + dx, b = y + dy; if (a < 0 || b < 0 || a >= nu || b >= nv) continue;
                            int j = b * nu + a; if (!ok[j]) continue;
                            sa += A[j]; sb += B[j]; c++;
                        }
                        A[i] = sa / c; B[i] = sb / c;
                    }
                    foreach (int i in now) ok[i] = true;
                    next.Clear();
                    foreach (int i in now) Round(i, next);
                    (now, next) = (next, now);
                }
            }

            /// <summary>The innermost of each cell and those round it, and that without its teeth: never outside the skin itself.</summary>
            static void Lower(View w, float[] L)
            {
                int nu = w.nu, nv = w.nv; var a = new float[L.Length];
                for (int pass = 0; pass < 3; pass++)
                {
                    for (int y = 0; y < nv; y++) for (int x = 0; x < nu; x++)
                    {
                        float low = float.MaxValue, sum = 0f; int c = 0;
                        for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                        {
                            int i = x + dx, j = y + dy; if (i < 0 || j < 0 || i >= nu || j >= nv) continue;
                            float z = L[j * nu + i]; if (z < low) low = z; sum += z; c++;
                        }
                        a[y * nu + x] = pass == 0 ? low : Mathf.Min(L[y * nu + x], sum / c);
                    }
                    Array.Copy(a, L, L.Length);
                }
            }

            /// <summary>How far out the bay itself reaches over each cell and those within <paramref name="r"/> round it.</summary>
            static float[] Reach(View w, Vector3[] Q, int n, int r)
            {
                int nu = w.nu, nv = w.nv; var a = new float[nu * nv]; var b = new float[nu * nv];
                for (int i = 0; i < a.Length; i++) a[i] = None;
                for (int i = 0; i < n; i++)
                {
                    int x = Mathf.Clamp((int)((Q[i].x - w.u0) / Cell), 0, nu - 1), y = Mathf.Clamp((int)((Q[i].y - w.v0) / Cell), 0, nv - 1), k = y * nu + x;
                    if (Q[i].z > a[k]) a[k] = Q[i].z;
                }
                for (int y = 0; y < nv; y++) for (int x = 0; x < nu; x++)
                {
                    float m = None;
                    for (int dy = -r; dy <= r; dy++) for (int dx = -r; dx <= r; dx++)
                    {
                        int i = x + dx, j = y + dy; if (i < 0 || j < 0 || i >= nu || j >= nv) continue;
                        m = Mathf.Max(m, a[j * nu + i]);
                    }
                    b[y * nu + x] = m;
                }
                return b;
            }

            /// <summary>From this side: whatever reaches too far out goes into the last <see cref="View.band"/> behind the skin, in its order.</summary>
            void Press(View w, Vector3[] P, int n)
            {
                var Q = Room(ref bench.Q, n);
                for (int i = 0; i < n; i++) Q[i] = w.To(P[i]);
                var far = Reach(w, Q, n, 2);
                // (smooth from cell to cell, and nowhere under what stands there)
                var ok = new bool[far.Length]; bool some = false;
                for (int i = 0; i < ok.Length; i++) { ok[i] = far[i] > None; some |= ok[i]; }
                if (!some) return;
                Fill(w, ok, far, (float[])far.Clone());
                w.far = new float[far.Length];
                for (int y = 0; y < w.nv; y++) for (int x = 0; x < w.nu; x++)
                {
                    float sum = 0f; int c = 0;
                    for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                    {
                        int i = x + dx, j = y + dy; if (i < 0 || j < 0 || i >= w.nu || j >= w.nv) continue;
                        sum += far[j * w.nu + i]; c++;
                    }
                    w.far[y * w.nu + x] = sum / c;
                }
                for (int i = 0; i < n; i++)
                {
                    var q = Q[i];
                    float on = Mathf.Clamp01(w.At(w.gone, q.x, q.y) / 0.02f);
                    if (on <= 0f) continue;
                    float lim = w.At(w.lim, q.x, q.y) - Skin, over = w.At(w.far, q.x, q.y) - lim, knee = lim - w.band;
                    if (over <= 0f || q.z <= knee) continue;
                    float z = Mathf.Min(lim, knee + (q.z - knee) * w.band / (w.band + over));
                    q.z += (z - q.z) * on;
                    P[i] = w.From(q);
                }
            }
        }
    }
}
