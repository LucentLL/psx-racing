using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing
{
    /// <summary>
    /// THE WATER A CAR THROWS. WaterBodies gave every lake, river, creek and sea its drag and its lift; this is what a driver
    /// sees of it (water5-1223, the third look; the first was grey squares over the roof, the second "cotton balls").
    ///   * TYRES: a low fan that hangs together from the tread to its torn outer edge: two or three skins of water a wheel, one
    ///     over the other, flat and far to steep and near. Each is a row of thin sheets that share their edges, one every
    ///     <see cref="SkinStepM"/> of travel (by distance, not by time); the newest edge is always AT the tyre. Streaked along
    ///     the flight, densest at the tread, torn into drops outside, back on the water within about half a second. The rear
    ///     tyres run in stirred water: weaker, and a short tail straight behind the tread.
    ///   * NOSE: once the water is over the hubs, a flat roll of white ahead of it and a wing off each front corner (skins again).
    ///   * BEHIND: foam lying ON the water, where the car went and where the fan came down.
    ///   * GOING IN: a burst of the same sheets off the nose and the flanks, by the speed it hits with.
    /// Speed and depth set how far and how high. One mesh and one draw call a car; the
    /// flight is the vertex shader's (PSX/Splash), a patch is written once.
    ///
    /// Put on a car by <see cref="WaterBodies.Apply"/> the first time it is wet, so a dry race has none of it. Part of LAB
    /// "waterphys"; PSX_WATER_SPLASH=0 leaves the forces without the water in the air.
    /// </summary>
    [DisallowMultipleComponent]
    public class WaterSplash : MonoBehaviour
    {
        public static bool On = Environment.GetEnvironmentVariable("PSX_WATER_SPLASH") != "0";

        const float FromMps = 1.2f;       // the speed through the water where a tyre starts to throw
        const float ReachM = 160f;        // farther from the camera than this nobody sees it
        const float SkinStepM = 0.36f, DropStepM = 0.30f, TailStepM = 0.30f, BowStepM = 0.16f, FoamStepM = 0.42f;
        const float ThinFromMps = 22f;    // faster than this the steps grow with the speed: never more patches than this a second
        const int FoamCap = 200, SheetCap = 1000, Cap = FoamCap + SheetCap, Rows = 6, Verts = Rows * 2;

        CarController car; Rigidbody body; BoxCollider box;
        readonly float[] owedDrop = new float[4], owedTail = new float[4];
        float owedBow, owedFoam, driven, now, quietAt, since; bool wasIn, failed;
        readonly Skin[] skins = new Skin[16];   // three a wheel, two a front corner
        GameObject go; Mesh mesh; MeshRenderer view; Vector3 origin; int nextFoam, nextSheet;
        /// <summary>For the checks: bursts, and patches of water thrown.</summary>
        public int Bursts { get; private set; }
        public int Thrown { get; private set; }

        /// <summary>This car is in water: make sure it has its splash.</summary>
        internal static void EnsureOn(CarController c)
        {
            if (!On || !Application.isPlaying || c.TryGetComponent<WaterSplash>(out _)) return;
            Prepare();
            var s = c.gameObject.AddComponent<WaterSplash>();
            s.car = c;
        }

        void OnDestroy()
        {
            if (go != null) Destroy(go);
            if (mesh != null) Destroy(mesh);
        }

        void LateUpdate() => Step(Time.deltaTime);

        /// <summary>One frame of it. (Apart from Unity's own call, so the art bench can step it without a race.)</summary>
        internal void Step(float dt)
        {
            if (car == null || dt <= 0f) return;
            now += dt;
            Throw(dt);
            if (go == null) return;
            bool any = now < quietAt;
            if (view.enabled != any) view.enabled = any;
            if (!any) return;
            OwnCarClip.Write(view, car.transform, box);
            if (block == null) block = new MaterialPropertyBlock();
            view.GetPropertyBlock(block); block.SetFloat(NowId, now); view.SetPropertyBlock(block);
            mesh.bounds = new Bounds(car.transform.position - origin, new Vector3(90f, 12f, 90f));
        }

        void Throw(float dt)
        {
            if (!On || !WaterBodies.PhysicsOn) return;
            if (body == null) { body = car.Body; box = car.GetComponent<BoxCollider>(); if (body == null) return; }
            var r = WaterBodies.LastFor(car);
            // (a replay or a parked game leaves the last reading standing: only a fresh one counts)
            bool wet = r.wheelDepth > 0.02f && Time.fixedTime - r.at < 0.12f;
            if (!wet) { wasIn = false; return; }
            var cam = Camera.main;
            if (cam != null && (cam.transform.position - car.transform.position).sqrMagnitude > ReachM * ReachM) return;
            Vector3 flow = new Vector3(r.flow.x, 0f, r.flow.y), rel = body.linearVelocity - flow;
            float vy = rel.y; rel.y = 0f;
            float sp = rel.magnitude;
            Vector3 dir = sp > 0.3f ? rel / sp : car.transform.forward, side = Vector3.Cross(Vector3.up, dir), c = car.transform.position;
            bool roofOut = r.bodyDepth < 1.45f, isIn = r.bodyDepth > 0.10f;
            if (isIn && !wasIn && roofOut)
            {
                float hit = Mathf.Clamp01((sp + 1.5f * Mathf.Max(0f, -vy) - 3f) / 22f);
                if (hit > 0f) Burst(c, dir, side, flow, sp, hit);
            }
            wasIn = isIn;
            if (sp <= FromMps || !roofOut || !Build()) return;
            since = dt; float went = Mathf.Min(sp * dt, 4f), thin = Mathf.Max(1f, sp / ThinFromMps); driven += went;
            for (int i = 0; i < 4; i++)
            {
                var hub = car.wheelHubs != null && i < car.wheelHubs.Length ? car.wheelHubs[i] : null;
                if (hub == null) continue;
                Vector3 at = hub.position;
                if (!WaterBodies.SurfaceAt(at, out float wy)) continue;
                float rad = car.WheelRadiusOf(i), wetM = wy - (at.y - rad);
                if (wetM < 0.015f || wetM > 3f * rad) continue;
                bool front = i < 2;
                float outward = Vector3.Dot(at - c, side) < 0f ? -1f : 1f;
                float much = Mathf.InverseLerp(FromMps, 6f, sp) * Mathf.Clamp01(0.25f + wetM / 0.10f) * (front ? 1f : 0.72f);
                float deep = Mathf.Lerp(0.45f, 1f, wetM / 0.16f), nip = Mathf.Sqrt(Mathf.Max(0f, wetM * (2f * rad - wetM)));   // (nip: how far ahead of the hub the tyre meets the water)
                Vector3 foot = new Vector3(at.x, wy, at.z) + side * (outward * 0.10f) + dir * (0.35f * nip), away = side * outward;
                float far = (2.6f * Mathf.Min(1f, sp / 7f) + 0.36f * sp) * deep * (front ? 1f : 0.82f);   // m/s at the outer edge of the flattest
                Grow(i * 3, foot, dir, away, flow, sp, 15f, far, 0.32f, 0.66f * much, thin);
                Grow(i * 3 + 1, foot, dir, away, flow, sp, front ? 35f : 42f, far * 0.90f, 0.42f, 0.60f * much, thin);
                if (front) Grow(i * 3 + 2, foot, dir, away, flow, sp, 58f, far * 0.74f, 0.50f, 0.52f * much, thin);
                float step = DropStepM * thin;
                for (int n = Due(ref owedDrop[i], went, step); n > 0; n--)
                    Drops(foot, dir, away, flow, sp, owedDrop[i] + (n - 1) * step, far, 0.8f * much);
                if (front) continue;
                step = TailStepM * thin;
                for (int n = Due(ref owedTail[i], went, step); n > 0; n--)
                {   // straight behind the tread: what the tyre carries round and lets go
                    float back = owedTail[i] + (n - 1) * step, up = R(0.55f, 1f) * (0.5f + 0.085f * sp);
                    Vector3 p = new Vector3(at.x, wy, at.z) - dir * (back + 0.1f), v0 = flow + dir * (0.10f * sp) + Vector3.up * 0.3f, v1 = dir * (R(0.15f, 0.32f) * sp) + Vector3.up * up;
                    Patch(p - side * 0.15f, back / sp, v0, v1 - side * R(0.1f, 0.5f), p + side * 0.15f, back / sp, v0, v1 + side * R(0.1f, 0.5f), 1, Flight(up), 0.55f * much, 1.2f);
                }
            }
            float ahead = Reach(dir, true), wide = Reach(side, false);
            if (!WaterBodies.SurfaceAt(c, out float wb)) return;
            Vector3 mid = new Vector3(c.x, wb, c.z);
            float bow = Mathf.InverseLerp(0.12f, 0.34f, r.bodyDepth) * Mathf.InverseLerp(FromMps, 6f, sp);   // (the sills are 16 cm up: from the hubs on)
            if (bow > 0f)
            {
                for (int k = 0; k < 2; k++)
                {   // the wing off each front corner
                    Vector3 corner = mid + dir * (ahead - 0.25f) + side * ((k * 2 - 1) * wide * 0.96f), away = side * (k * 2 - 1);
                    float far = 0.6f + 0.42f * sp;
                    Grow(12 + k * 2, corner, dir, away, flow, sp, 15f, far, 0.42f, 0.70f * bow, thin);
                    Grow(13 + k * 2, corner, dir, away, flow, sp, 40f, far * 0.72f, 0.55f, 0.60f * bow, thin);
                }
                for (int n = Due(ref owedBow, went, BowStepM * thin); n > 0; n--)
                {   // the roll the nose pushes along: it goes with the car, spreads to both sides and is run over
                    float back = owedBow + (n - 1) * BowStepM * thin, x = R(-0.8f, 0.8f), half = R(0.35f, 0.60f), up = R(0.45f, 1f) * (1.3f + 0.12f * sp) * (0.5f + 0.5f * bow);
                    Vector3 p = mid + dir * (ahead + 0.02f - back), v0 = flow + dir * (1.02f * sp) + Vector3.up * 0.3f, v1 = dir * R(0.8f, 1.6f + 0.16f * sp) + Vector3.up * up;
                    Patch(p + side * ((x - half) * wide), back / sp, v0, v1 + side * ((x - half) * R(1.2f, 2.6f)), p + side * ((x + half) * wide), back / sp, v0, v1 + side * ((x + half) * R(1.2f, 2.6f)), 1, Flight(up), 0.75f * bow, 1.3f);
                }
            }
            // foam on the water: where the car went, and a little later where the fan comes down
            float white = Mathf.InverseLerp(FromMps, 9f, sp) * Mathf.Clamp01(r.wheelDepth / 0.12f);
            for (int n = Due(ref owedFoam, went, FoamStepM * thin); n > 0; n--)
            {
                float back = owedFoam + (n - 1) * FoamStepM * thin;
                Vector3 p = mid - dir * (back + ahead + 0.7f);   // (never under the bumper)
                Lie(p + side * (R(-0.9f, 0.9f) * wide), flow, R(1.2f, 2.2f), 0f, R(1.6f, 3.0f), 0.75f * white);
                float s = R(0f, 1f) < 0.5f ? -1f : 1f;
                Lie(p + dir * R(0f, 1.2f) + side * (s * (wide + R(0.3f, 0.9f) * 0.17f * sp)), flow, R(0.9f, 1.7f), R(0.25f, 0.45f), R(1.0f, 2.0f), 0.55f * white);
            }
        }

        /// <summary>How many steps of a length the way since the last frame holds. What is left over is owed.</summary>
        static int Due(ref float owed, float went, float step)
        {
            owed += went; int n = (int)(owed / step); owed -= n * step;
            return Mathf.Min(n, 24);
        }

        /// <summary>Where, when and how fast water left a tyre. A skin is a row of these; what lies between two is a sheet.</summary>
        struct Edge { public Vector3 p, v0, v1; public float t, life, much; }
        struct Skin { public Edge last; public float seen; public int quarter, slot; public bool on; }

        /// <summary>One skin of the fan grows by this frame's travel. The sheet between its last edge and the tyre is written anew
        /// until it is a step long, so there is never a gap at the tyre; then the next one begins where it ends.</summary>
        void Grow(int k, Vector3 foot, Vector3 dir, Vector3 away, Vector3 flow, float sp, float steep, float far, float along, float much, float thin)
        {
            ref var s = ref skins[k];
            // (gusts a metre or two long, the same for neighbours: the rim comes and goes, the skin stays whole)
            float g = Mathf.PerlinNoise(driven * 0.85f + k * 17.3f, k * 3.7f), q = Mathf.PerlinNoise(driven * 2.3f + 40f, k * 5.1f + 9f);
            float el = (steep + 16f * (q - 0.5f)) * Mathf.Deg2Rad, u = far * (0.62f + 0.72f * g), up = Mathf.Min(u * Mathf.Sin(el), (2.3f * Mathf.Min(1f, sp / 7f) + 0.11f * sp) * (0.75f + 0.5f * g));
            var e = new Edge { p = foot, t = now, v0 = flow + dir * (0.12f * sp) + Vector3.up * 0.2f, v1 = dir * (sp * along * (0.75f + 0.5f * q) - 0.12f * sp) + away * (u * Mathf.Cos(el)) + Vector3.up * up, life = Flight(up), much = Mathf.Min(much * (0.70f + 0.6f * q), 0.85f) };
            if (!s.on || now - s.seen > since * 1.5f + 0.02f) { s.on = true; s.quarter = UnityEngine.Random.Range(0, 4); s.last = e; s.last.much = 0f; s.slot = Next(); s.seen = now; return; }
            s.seen = now;
            float len = (e.p - s.last.p).magnitude, whole = Mathf.Min(1f, len / (SkinStepM * thin));
            Quad(s.slot, s.last, e, s.quarter * 0.25f, (s.quarter + whole) * 0.25f, 0, 0.9f);
            if (whole >= 1f) { s.last = e; s.quarter = (s.quarter + 1) % 4; s.slot = Next(); }
        }

        /// <summary>A handful of drops ahead of the skins' rim, "back" metres behind the tread's place now.</summary>
        void Drops(Vector3 foot, Vector3 dir, Vector3 away, Vector3 flow, float sp, float back, float far, float much)
        {
            float steep = R(0f, 1f), el = Mathf.Lerp(14f, 62f, steep) * Mathf.Deg2Rad, u = far * (1f - 0.42f * steep) * R(0.8f, 1.15f);
            float up = Mathf.Min(u * Mathf.Sin(el), 2.3f * Mathf.Min(1f, sp / 7f) + 0.11f * sp), w = R(0.40f, 0.80f) * Mathf.Lerp(0.55f, 1f, sp / 18f);
            Vector3 v1 = dir * (sp * R(0.12f, 0.36f)) + away * (u * Mathf.Cos(el)) + Vector3.up * up, v0 = flow + dir * (0.12f * sp) + Vector3.up * 0.2f + v1 * 0.40f; v1 *= 0.85f;
            Vector3 p = foot - dir * back;
            Patch(p - dir * w, (back + w) / sp, v0, v1 * R(0.92f, 1.05f), p, back / sp, v0, v1, 2, Flight(up * 1.25f), much, 0.9f);
        }

        void Burst(Vector3 c, Vector3 dir, Vector3 side, Vector3 flow, float sp, float hit)
        {
            if (!Build() || !WaterBodies.SurfaceAt(c, out float wy)) return;
            Bursts++;
            float ahead = Reach(dir, true), wide = Reach(side, false);
            c.y = wy;
            int n = 26 + (int)(64f * hit);
            for (int k = 0; k < n; k++)
            {
                bool nose = k % 3 != 0; float up = R(0.45f, 1f) * (1.4f + 3.4f * hit), late = R(0f, 0.10f);
                int tile = k % 5 == 0 ? 2 : 1;
                if (nose)
                {
                    float x = R(-1f, 1f), half = R(0.2f, 0.45f);
                    Vector3 p = c + dir * (ahead + 0.05f), v0 = flow + dir * (0.65f * sp) + Vector3.up * 0.4f, v1 = dir * (R(0.05f, 0.30f) * sp) + Vector3.up * up;
                    Patch(p + side * ((x - half) * wide), -late, v0, v1 + side * ((x - half) * (1.5f + 3f * hit)), p + side * ((x + half) * wide), -late, v0, v1 + side * ((x + half) * (1.5f + 3f * hit)), tile, Flight(up), 0.85f, 1f);
                }
                else
                {
                    float s = R(0f, 1f) < 0.5f ? -1f : 1f, z = R(-0.6f, 0.95f) * ahead, w = R(0.4f, 0.9f);
                    Vector3 p = c + side * (s * wide) + dir * z, v0 = flow + dir * (0.15f * sp) + Vector3.up * 0.3f, v1 = dir * (R(0.05f, 0.25f) * sp) + side * (s * R(1.2f, 2.4f + 3.6f * hit)) + Vector3.up * (up * 0.8f);
                    Patch(p - dir * w, -late, v0, v1 * R(0.85f, 1.1f), p, -late, v0, v1, tile, Flight(up * 0.8f), 0.8f, 1f);
                }
            }
        }

        /// <summary>How far the shell reaches from its middle along a level heading (m).</summary>
        float Reach(Vector3 along, bool nose)
        {
            Vector3 e = box != null ? box.size * 0.5f : new Vector3(0.87f, 0.6f, 2.1f);
            var t = car.transform;
            float x = Mathf.Abs(Vector3.Dot(along, t.right)) * e.x, z = Mathf.Abs(Vector3.Dot(along, t.forward)) * e.z;
            return Mathf.Max(x, z) * (nose ? 0.98f : 1f);
        }

        static float R(float a, float b) => UnityEngine.Random.Range(a, b);
        /// <summary>Until the fastest of it is back on the water (s).</summary>
        static float Flight(float up) => Mathf.Clamp(2f * (up + 0.2f) / 9.81f + 0.05f, 0.16f, 1.2f);

        // ---------------------------------------------------------------- the mesh: a ring of patches, foam first (it lies under the rest)
        [StructLayout(LayoutKind.Sequential)]
        struct Half4 { public ushort x, y, z, w; public Half4(float a, float b, float c, float d) { x = Mathf.FloatToHalf(a); y = Mathf.FloatToHalf(b); z = Mathf.FloatToHalf(c); w = Mathf.FloatToHalf(d); } }
        [StructLayout(LayoutKind.Sequential)]
        struct Vert { public Vector3 p; public float t; public Half4 v0, v1, m; }
        static readonly VertexAttributeDescriptor[] layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3), new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 1),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float16, 4), new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float16, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord3, VertexAttributeFormat.Float16, 4),
        };
        static readonly Vert[] one = new Vert[Verts];
        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;

        /// <summary>A sheet of its own between two edges, each with its place, how long ago it left (s; under 0: it will), and its speeds.</summary>
        void Patch(Vector3 pa, float agoA, Vector3 v0a, Vector3 v1a, Vector3 pb, float agoB, Vector3 v0b, Vector3 v1b, int tile, float life, float opacity, float drag)
        {
            if (opacity <= 0.01f) return;
            var a = new Edge { p = pa, t = now - agoA, v0 = v0a, v1 = v1a, life = life, much = opacity }; var b = new Edge { p = pb, t = now - agoB, v0 = v0b, v1 = v1b, life = life, much = opacity };
            bool turned = UnityEngine.Random.value < 0.5f;   // (the picture turned round)
            Quad(Next(), a, b, turned ? 1f : 0f, turned ? 0f : 1f, tile, drag);
        }

        int Next() { int s = FoamCap + nextSheet; nextSheet = (nextSheet + 1) % SheetCap; return s; }

        void Quad(int slot, in Edge a, in Edge b, float ua, float ub, int tile, float drag)
        {
            float dies = Mathf.Max(a.t + a.life, b.t + b.life);
            Vector3 pa = a.p - origin, pb = b.p - origin;
            Half4 a0 = new Half4(a.v0.x, a.v0.y, a.v0.z, 0f), a1 = new Half4(a.v1.x, a.v1.y, a.v1.z, ua), am = new Half4(tile, dies - a.t, a.much, drag);
            Half4 b0 = new Half4(b.v0.x, b.v0.y, b.v0.z, 0f), b1 = new Half4(b.v1.x, b.v1.y, b.v1.z, ub), bm = new Half4(tile, dies - b.t, b.much, drag);
            for (int k = 0; k < Rows; k++)
            {
                a0.w = b0.w = Mathf.FloatToHalf(k / (float)(Rows - 1));
                one[k * 2] = new Vert { p = pa, t = a.t, v0 = a0, v1 = a1, m = am };
                one[k * 2 + 1] = new Vert { p = pb, t = b.t, v0 = b0, v1 = b1, m = bm };
            }
            Write(slot, dies);
        }

        /// <summary>A piece of foam on the water, "size" metres across, that drifts with it.</summary>
        void Lie(Vector3 p, Vector3 flow, float size, float later, float life, float opacity)
        {
            if (opacity <= 0.01f) return;
            float turn = R(0f, 6.283f), t = now + later;
            Vector3 x = new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn)) * (size * 0.5f), z = new Vector3(-x.z, 0f, x.x);
            p -= origin;
            var m = new Half4(3f, life, opacity, -1f);
            for (int k = 0; k < Rows; k++)
            {
                float f = k / (float)(Rows - 1); Vector3 a = z * (2f * f - 1f);
                one[k * 2] = new Vert { p = p, t = t, v0 = new Half4(flow.x, 0f, flow.z, f), v1 = new Half4(a.x - x.x, 0f, a.z - x.z, 0f), m = m };
                one[k * 2 + 1] = new Vert { p = p, t = t, v0 = new Half4(flow.x, 0f, flow.z, f), v1 = new Half4(a.x + x.x, 0f, a.z + x.z, 1f), m = m };
            }
            Write(nextFoam, t + life); nextFoam = (nextFoam + 1) % FoamCap;
        }

        void Write(int slot, float dies)
        {
            mesh.SetVertexBufferData(one, 0, slot * Verts, Verts, 0, Quiet);
            if (dies > quietAt) quietAt = dies;
            Thrown++;
        }

        bool Build()
        {
            if (go != null)
            {   // all of it gone: start the clock and the place afresh (an hour of driving must not cost them their precision)
                if (now >= quietAt && ((car.transform.position - origin).sqrMagnitude > 200f * 200f || now > 600f)) { Empty(); Place(); for (int k = 0; k < skins.Length; k++) skins[k].on = false; }
                return true;
            }
            if (failed || !Look()) { failed = true; return false; }
            go = new GameObject(car.name + " water") { layer = CarReflections.NoReflectLayer };
            mesh = new Mesh { name = "Water thrown (runtime)", hideFlags = HideFlags.HideAndDontSave }; mesh.MarkDynamic();
            mesh.SetVertexBufferParams(Cap * Verts, layout);
            var idx = new ushort[Cap * (Rows - 1) * 6]; int q = 0;
            for (int s = 0; s < Cap; s++) for (int k = 0; k < Rows - 1; k++)
            {
                int a = s * Verts + k * 2;
                idx[q++] = (ushort)a; idx[q++] = (ushort)(a + 1); idx[q++] = (ushort)(a + 2); idx[q++] = (ushort)(a + 2); idx[q++] = (ushort)(a + 1); idx[q++] = (ushort)(a + 3);
            }
            mesh.SetIndexBufferParams(idx.Length, IndexFormat.UInt16); mesh.SetIndexBufferData(idx, 0, 0, idx.Length, Quiet);
            mesh.subMeshCount = 1; mesh.SetSubMesh(0, new SubMeshDescriptor(0, idx.Length), Quiet);
            Empty(); Place();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            view = go.AddComponent<MeshRenderer>(); view.sharedMaterial = mat; view.enabled = false;
            view.shadowCastingMode = ShadowCastingMode.Off; view.receiveShadows = false; view.lightProbeUsage = LightProbeUsage.Off; view.reflectionProbeUsage = ReflectionProbeUsage.Off;
            view.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion; view.allowOcclusionWhenDynamic = false;
            return true;
        }

        void Empty() { mesh.SetVertexBufferData(new Vert[Cap * Verts], 0, 0, Cap * Verts, 0, Quiet); now = 1f; quietAt = 0f; }
        void Place() { var p = car.transform.position; origin = new Vector3(Mathf.Round(p.x), Mathf.Round(p.y), Mathf.Round(p.z)); go.transform.position = origin; }

        static MaterialPropertyBlock block;
        static readonly int NowId = Shader.PropertyToID("_SplashNow");

        // ---------------------------------------------------------------- the picture: made, not loaded (on a worker thread when the first water is there)
        const int Tile = 256, Sheet = Tile * 2;
        static Material mat;
        static System.Threading.Tasks.Task<Color32[][]> making;

        /// <summary>Water is near: have the picture ready before the first wheel is in it.</summary>
        public static void Prepare()
        {
            if (!On || making != null || mat != null) return;
#if UNITY_WEBGL && !UNITY_EDITOR
            making = System.Threading.Tasks.Task.FromResult(Mips(Picture(), Sheet));
#else
            making = System.Threading.Tasks.Task.Run(() => Mips(Picture(), Sheet));
#endif
        }

        static bool Look()
        {
            if (mat != null) return true;
            var from = Resources.Load<Material>("Water/WaterSplash"); if (from == null || from.shader == null) return false;
            Prepare();
            if (making == null) return false;
            var mips = making.Result; making = null;
            var t = new Texture2D(Sheet, Sheet, TextureFormat.RGBA32, mips.Length, true) { name = "Water streaks (runtime)", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4, hideFlags = HideFlags.HideAndDontSave };
            for (int k = 0; k < mips.Length; k++) t.SetPixels32(mips[k], k);
            t.Apply(false, true);
            mat = new Material(from) { name = "Water thrown (runtime)", hideFlags = HideFlags.HideAndDontSave, mainTexture = t };
            return true;
        }

        /// <summary>The smaller copies too, off the main thread. Weighed by cover, so a drop keeps its light as it shrinks.</summary>
        static Color32[][] Mips(Color32[] top, int size)
        {
            var all = new List<Color32[]> { top };
            for (int n = size / 2; n >= 1; n /= 2)
            {
                var big = all[all.Count - 1]; var o = new Color32[n * n];
                for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                {
                    int r = 0, g = 0, b = 0, a = 0;
                    for (int k = 0; k < 4; k++) { var c = big[(y * 2 + k / 2) * n * 2 + x * 2 + k % 2]; int w = c.a + 1; r += c.r * w; g += c.g * w; b += c.b * w; a += w; }
                    o[y * n + x] = new Color32((byte)(r / a), (byte)(g / a), (byte)(b / a), (byte)((a - 4) / 4));
                }
                all.Add(o);
            }
            return all.ToArray();
        }

        static float Hash(int x, int y) { unchecked { uint h = (uint)(x * 374761393 + y * 668265263); h = (h ^ (h >> 13)) * 1274126177u; return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777215f; } }
        static float Val(float x, float y)
        {
            int i = (int)Math.Floor(x), j = (int)Math.Floor(y); float f = x - i, g = y - j; f = f * f * (3f - 2f * f); g = g * g * (3f - 2f * g);
            float a = Hash(i, j), b = Hash(i + 1, j), c = Hash(i, j + 1), d = Hash(i + 1, j + 1);
            return a + (b - a) * f + (c - a) * g + (a - b - c + d) * f * g;
        }
        static float ValP(float x, float y, int round)   // the same, going round after "round" cells of x
        {
            int i = (int)Math.Floor(x), j = (int)Math.Floor(y); float f = x - i, g = y - j; f = f * f * (3f - 2f * f); g = g * g * (3f - 2f * g);
            int k = ((i + 1) % round + round) % round; i = (i % round + round) % round;
            float a = Hash(i, j), b = Hash(k, j), c = Hash(i, j + 1), d = Hash(k, j + 1);
            return a + (b - a) * f + (c - a) * g + (a - b - c + d) * f * g;
        }
        static float Clamp01(float x) => x < 0f ? 0f : x > 1f ? 1f : x;
        static float Smooth(float a, float b, float x) { float t = Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

        /// <summary>Four pictures of 256 texels: a torn skin streaked along its flight (up) that goes round from side to side, a
        /// sheet with soft sides, a handful of drops in flight, and foam lying on water.</summary>
        static Color32[] Picture()
        {
            var o = new Color32[Sheet * Sheet]; var a = new float[Tile * Tile]; var h = new float[Tile * Tile]; var rnd = new System.Random(1223);
            for (int t = 0; t < 4; t++)
            {
                float s = t * 19f + 3f;
                for (int y = 0; y < Tile; y++) for (int x = 0; x < Tile; x++)
                {
                    float u = (x + 0.5f) / Tile, v = (y + 0.5f) / Tile, A = 0f, H = 0f;
                    if (t < 2)
                    {
                        float w = u + 0.06f * (ValP(u * 2f, v * 1.7f + s, 2) - 0.5f) * v, z = s * 3f;
                        float n = 0.27f * ValP(w * 7f, v * 1.3f + s, 7) + 0.24f * ValP(w * 19f, v * 3f + z, 19) + 0.23f * ValP(w * 44f, v * 9f + s, 44) + 0.26f * ValP(w * 92f, v * 40f + z, 92);
                        float ends = 0.58f + 0.46f * (0.5f * ValP(u * 6f, s, 6) + 0.5f * ValP(u * 25f, z, 25));   // every strand its own length
                        float rag = 0.10f * (Val(v * 6f + s, u * 3f + s) - 0.5f), rag2 = 0.10f * (Val(v * 6f + s + 9f, u * 3f + s) - 0.5f);
                        float rim = t == 0 ? 1f : Smooth(0f, 0.30f, u + rag) * Smooth(0f, 0.30f, 1f - u + rag2);
                        // whole at the tread, strands farther out, open between them near the end
                        H = Clamp01((n - 0.16f - 0.22f * v) / 0.42f); A = H * rim * (0.35f + 0.65f * rim) * (1f - Smooth(-0.34f, 0f, v - ends)); H *= rim;
                    }
                    else if (t == 3)
                    {
                        float bx = Val(u * 3f + s, v * 3f + s) - 0.5f, by = Val(u * 3f + s + 31f, v * 3f + s) - 0.5f, px = u + 0.16f * bx, py = v + 0.16f * by, r = (float)Math.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f)) * 2f;
                        float r1 = 1f - Math.Abs(Val((px * 0.82f - py * 0.57f) * 9f + s, (px * 0.57f + py * 0.82f) * 9f + s) * 2f - 1f), r2 = 1f - Math.Abs(Val((px * 0.31f + py * 0.95f) * 21f + s, (px * 0.95f - py * 0.31f) * 21f + s) * 2f - 1f);
                        float n = 0.42f * r1 + 0.33f * r2 + 0.25f * Val(u * 75f + s, v * 75f);
                        A = Clamp01((n - 0.37f - 0.42f * Smooth(0.15f, 1f, r * (0.75f + 0.55f * Val(u * 5f + s, v * 5f + s)))) / 0.26f) * (1f - Smooth(0.72f, 0.98f, r)); H = 0.5f * A;
                    }
                    a[y * Tile + x] = A; h[y * Tile + x] = H;
                }
                if (t < 3) Spatter(a, h, rnd, t < 2 ? 700 : 560, t == 2);
                for (int y = 0; y < Tile; y++) for (int x = 0; x < Tile; x++)
                {
                    float At(int i, int j) => h[Math.Min(Tile - 1, Math.Max(0, j)) * Tile + Math.Min(Tile - 1, Math.Max(0, i))];
                    float u = (x + 0.5f) / Tile, v = (y + 0.5f) / Tile, nx = (At(x - 2, y) - At(x + 2, y)) * 1.6f, ny = (At(x, y - 2) - At(x, y + 2)) * 1.6f, l = (float)Math.Sqrt(nx * nx + ny * ny + 1f);
                    float edge = (t == 0 ? 1f : Smooth(0f, 0.05f, u) * Smooth(0f, 0.05f, 1f - u)) * Smooth(0f, 0.04f, 1f - v) * (t == 0 ? 1f : t == 1 ? Smooth(0.06f, 0.46f, v + 0.34f * (Val(u * 9f + s, v * 3f) - 0.5f)) : Smooth(0f, 0.05f, v));
                    o[(t / 2 * Tile + y) * Sheet + t % 2 * Tile + x] = new Color32((byte)(127.5f + 127f * nx / l), (byte)(127.5f + 127f * ny / l), (byte)(255f * Clamp01(h[y * Tile + x])), (byte)(255f * Clamp01(a[y * Tile + x] * edge)));
                }
            }
            return o;
        }

        /// <summary>Drops in flight: a texel wide, a few long, thickest where the sheet has just torn.</summary>
        static void Spatter(float[] a, float[] h, System.Random rnd, int n, bool alone)
        {
            float N01() => (float)rnd.NextDouble();
            for (int k = 0; k < n; k++)
            {
                float cx, cy;
                if (alone) { cx = 0.5f + 0.29f * (N01() + N01() + N01() - 1.5f); cy = 0.05f + 0.9f * N01(); if (Val(cx * 5f + 3f, cy * 4f + 8f) < 0.38f) continue; }
                else { cx = 0.04f + 0.92f * N01(); cy = 0.28f + 0.70f * (float)Math.Pow(N01(), 0.9); if (N01() > 0.25f + 1.1f * Val(cx * 7f + 3f, 5f)) continue; }
                float w = 0.62f * (0.6f + 0.9f * (float)Math.Pow(N01(), 3.0)), l = w * (1.3f + 4.2f * N01()), lean = 0.24f * (N01() - 0.5f), dark = 0.85f * (0.45f + 0.55f * N01());
                cx *= Tile; cy *= Tile;
                for (int y = Math.Max(1, (int)(cy - l - 2f)); y <= Math.Min(Tile - 2, (int)(cy + l + 2f)); y++) for (int x = Math.Max(1, (int)(cx - w - 3f)); x <= Math.Min(Tile - 2, (int)(cx + w + 3f)); x++)
                {
                    float dy = y + 0.5f - cy, dx = (x + 0.5f - cx - dy * lean) / w, d = Clamp01((1f - (float)Math.Sqrt(dx * dx + dy * dy / (l * l))) * w + 0.35f) * dark; int at = y * Tile + x;
                    if (d > a[at]) a[at] = d; if (d * 0.5f > h[at]) h[at] = d * 0.5f;
                }
            }
        }
    }
}
