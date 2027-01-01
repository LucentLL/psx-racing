using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.People
{
    /// <summary>
    /// ONE PERSON standing somewhere: a figure of the kit in one loop at its own pace, a soft dark spot under the shoes, a still body for the sun's
    /// map, and a capsule nobody walks through. The bones are flat children of the root and set from the kit's frames; there is no Animator.
    /// Out of view or far away nothing is computed (PeopleLife.Tick).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed partial class Person : MonoBehaviour
    {
        /// <summary>Who is here now, for the tick and for the checks.</summary>
        public static readonly List<Person> All = new List<Person>();
        /// <summary>He looks at a walker this near (m), turns the head this far (degrees: a neck at ease), and does not try for one who stands further round than TryDeg.</summary>
        public const float LookM = 5f, LookDeg = 45f, TryDeg = 80f;

        public PeopleKit.Figure fig;
        public int loop;
        public string role;
        /// <summary>He stands on NEW GAME's page: always in the new look, whatever the row "peoplelook" says (the owner saw the page so: "I think it looks great").</summary>
        internal bool onStage;
        /// <summary>The place's material he is drawn like.</summary>
        public Material like;
        SkinnedMeshRenderer skin;
        MeshRenderer caster;
        Transform[] bones;
        float phase, pace, yaw, pitch, lastAt = -1f;
        int turn;
        static Vector3[] p = new Vector3[25];
        static Quaternion[] q = new Quaternion[25];

        /// <summary>How far the head is turned now (for the checks).</summary>
        public float HeadYaw => yaw;
        public SkinnedMeshRenderer Skin => skin;
        public static int PosedLast;

        /// <summary>
        /// Put a person at <paramref name="at"/> (the floor under the shoes), looking along <paramref name="facing"/>.
        /// </summary>
        /// <param name="like">A material of the place he is drawn like (PeopleLife.Cloth).</param>
        /// <param name="shade">The dark spot's material, or null.</param>
        /// <param name="casts">False: no body for the sun's map and no capsule (NEW GAME's stage).</param>
        /// <param name="seed">His own pace and the moment he starts at: the same person is the same for a whole visit.</param>
        public static Person Put(Transform parent, PeopleKit.Figure f, int kind, Vector3 at, Quaternion facing, Material like, Material shade, int seed, string role, bool casts = true)
        {
            var cloth = PeopleLife.Cloth(f, like, !casts); if (f == null || cloth == null) return null;
            int l = f.LoopOf(kind); if (l < 0) l = f.LoopOf(PeopleKit.Stand); if (l < 0) return null;
            var go = new GameObject("Person " + f.id.ToString("000") + " " + role) { layer = 2 };   // (Ignore Raycast: he blocks the walker's body, never his sight of a prompt)
            go.transform.SetParent(parent, false); go.transform.SetPositionAndRotation(at, facing);
            var me = go.AddComponent<Person>(); me.fig = f; me.like = like; me.loop = l; me.role = role; me.onStage = !casts;
            var rnd = new System.Random(seed * 7919 + f.id); me.pace = 0.9f + 0.2f * (float)rnd.NextDouble(); me.phase = (float)rnd.NextDouble() * f.loops[l].frames / f.loops[l].fps;

            me.bones = new Transform[f.bones];
            for (int i = 0; i < f.bones; i++) { var b = new GameObject("b" + i).transform; b.SetParent(go.transform, false); me.bones[i] = b; }
            var body = new GameObject("Body") { layer = 0 }; body.transform.SetParent(go.transform, false);
            var r = body.AddComponent<SkinnedMeshRenderer>(); me.skin = r;
            r.sharedMesh = (PeopleLife.Look || !casts) && f.HasLook ? f.meshNew : f.mesh; r.bones = me.bones; r.rootBone = go.transform; r.sharedMaterial = cloth; r.quality = SkinQuality.Bone4;
            r.localBounds = new Bounds(new Vector3(0f, f.top * 0.5f, 0f), new Vector3(1.3f, f.top + 0.1f, 1.3f)); r.updateWhenOffscreen = false; r.skinnedMotionVectors = false;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;

            if (casts)
            {
                var sun = new GameObject("Sun"); sun.transform.SetParent(go.transform, false);
                sun.AddComponent<MeshFilter>().sharedMesh = f.Still(l); me.caster = sun.AddComponent<MeshRenderer>();
                me.caster.sharedMaterial = cloth; me.caster.enabled = false; SunShadows.ShadowStandIns.Add(me.caster); SunShadows.Register(sun);
            }

            if (shade != null)
            {
                var s = new GameObject("Shade"); s.transform.SetParent(go.transform, false); s.transform.localPosition = new Vector3(0f, 0.008f, 0f);
                // (it lies on the floor he stands on: a lot drains, a parking deck's roof climbs 1 in 15)
                if (Physics.Raycast(at + Vector3.up * 0.3f, Vector3.down, out var floor, 0.6f, ~(1 << 2), QueryTriggerInteraction.Ignore) && floor.normal.y > 0.9f) s.transform.rotation = Quaternion.FromToRotation(Vector3.up, floor.normal) * facing;
                if (!f.shades.TryGetValue(l, out var under) || under == null) f.shades[l] = under = Spot(f, l);
                s.AddComponent<MeshFilter>().sharedMesh = under; var sr = s.AddComponent<MeshRenderer>(); sr.sharedMaterial = shade;
                sr.shadowCastingMode = ShadowCastingMode.Off; sr.receiveShadows = false; sr.lightProbeUsage = LightProbeUsage.Off; sr.reflectionProbeUsage = ReflectionProbeUsage.Off; SunShadows.Exclude(s);
            }
            if (casts) { var c = go.AddComponent<CapsuleCollider>(); c.radius = 0.24f; c.height = f.top; c.center = new Vector3(0f, f.top * 0.5f, 0f); }
            me.Sunward(PeopleLife.ToSun()); me.Set(0f);
            return me;
        }

        /// <summary>The look's row was moved: the same person, dressed the other way, at once.</summary>
        internal void Dress() { var cloth = PeopleLife.Cloth(fig, like, onStage); skin.sharedMesh = (PeopleLife.Look || onStage) && fig.HasLook ? fig.meshNew : fig.mesh; skin.sharedMaterial = cloth; }

        void OnEnable() { turn = All.Count; All.Add(this); }
        void OnDisable() { All.Remove(this); }
        void OnDestroy() { if (caster != null) SunShadows.ShadowStandIns.Remove(caster); }

        /// <summary>
        /// The still body stands a hand's breadth down the sun's rays: its shadow on the ground is the same one, and it does not lie on the face of the
        /// body that sways (a head goes up to 8 cm from where the still one has it; the map's texel is 9 cm).
        /// </summary>
        public const float BehindM = 0.10f;
        internal void Sunward(Vector3 toSun) { if (caster != null) caster.transform.position = transform.position - toSun * BehindM; }

        /// <summary>One frame of him. <paramref name="walker"/>: the player's eye when he is on foot, else null.</summary>
        /// (<paramref name="eyeM"/>: how far off he is, by the lens. To PC152 whoever stood more than 20 m off moved in every third frame only: that was the starter's
        /// and the flagger's low frame rate.)
        internal void Tick(float now, float dt, float eyeM, Vector3? walker)
        {
            bool nu = PeopleLife.Smooth; since += dt;
            if (!skin.isVisible || eyeM > (nu ? FarM : PeopleLife.MoveM) && aim == null && mix >= 1f && at < 0f) return;
            if (nu ? eyeM > EachM && (Time.frameCount + turn) % 2 != 0 : eyeM > 20f && (Time.frameCount + turn) % 3 != 0) return;
            if (nu) { dt = since; since = 0f; }
            float wantYaw = 0f, wantPitch = 0f, wantTrunk = 0f; mix = Mathf.Min(1f, mix + dt / MixS);
            if (aim.HasValue)
            {
                // (he films a car: the trunk goes with it as far as it can, then the feet)
                var d = transform.InverseTransformPoint(aim.Value); float a = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; wantTrunk = Mathf.Clamp(a, -TrunkDeg, TrunkDeg);
                if (Mathf.Abs(a) > TrunkDeg) { float step = Mathf.Sign(a) * Mathf.Min(Mathf.Abs(a) - TrunkDeg, 200f * dt); transform.rotation *= Quaternion.Euler(0f, step, 0f); trunk -= step; }
            }
            trunk += (wantTrunk - trunk) * (1f - Mathf.Exp(-9f * Mathf.Min(0.1f, dt)));
            if (walker.HasValue)
            {
                var d = transform.InverseTransformPoint(walker.Value) - new Vector3(0f, fig.crown - 0.12f, 0f); float flat = new Vector2(d.x, d.z).magnitude;
                float a = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                if (flat < LookM && flat > 0.3f && Mathf.Abs(a) < TryDeg) { wantYaw = Mathf.Clamp(a, -LookDeg, LookDeg); wantPitch = Mathf.Clamp(-Mathf.Atan2(d.y, flat) * Mathf.Rad2Deg, -18f, 18f); }
            }
            float eager = 3.5f;
            if (nu && glance.HasValue && now < glanceUntil)
            {
                var d = transform.InverseTransformPoint(glance.Value) - new Vector3(0f, fig.crown - 0.12f, 0f); wantYaw = Mathf.Clamp(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, -75f, 75f) - trunk; wantPitch = Mathf.Clamp(-Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg, -15f, 15f); eager = 14f;
            }
            else if (nu && wantYaw == 0f && wantPitch == 0f && !aim.HasValue) { wantYaw = Wander(now); if (wantYaw != 0f) wantPitch = nod; eager = 6f; }
            float k = lastAt < 0f ? 1f : 1f - Mathf.Exp(-eager * Mathf.Min(0.1f, now - lastAt)); lastAt = now;
            yaw += (wantYaw - yaw) * k; pitch += (wantPitch - pitch) * k;
            Set(now, dt);
        }
        const float EachM = 60f, FarM = 140f; float since;

        /// <summary>Moved by hand: on a stage nobody else looks after him.</summary>
        internal void Move(float now) => Set(now);

        // ---- what a race asks of him (RacePeople.cs) --------------------------------------------------------------------------------------
        const float MixS = 0.22f, TrunkDeg = 65f;
        static readonly Vector3[] p0 = new Vector3[25]; static readonly Quaternion[] q0 = new Quaternion[25];
        int last; float lastClock, mix = 1f, at = -1f, trunk; Vector3? aim;
        /// <summary>How much of a turn of the trunk a bone takes (the pack's 23 bones: 2 and 3 the spine, 4 to 14 chest, neck, head and arms; 23 and 24 our fingers).</summary>
        static float Trunk(int bone) => bone == 2 ? 0.35f : bone == 3 ? 0.7f : bone >= 4 && bone <= 14 || bone >= 23 ? 1f : 0f;
        /// <summary>Another loop, gone over to softly. <paramref name="moment"/>: 0 or more = it stands at that second of the loop until told otherwise (a signal goes one time through).</summary>
        public void Act(int kind, float moment = -1f, bool pass = false)
        {
            int l = fig.LoopOf(kind); if (l < 0) return;   // (pass: another moment of the same loop, reached from this pose and not in one step)
            if (l != loop || pass) { if (caster != null) caster.GetComponent<MeshFilter>().sharedMesh = fig.Shadow(l); last = loop; lastClock = at >= 0f ? at : phase + Time.time * pace; mix = 0f; loop = l; }
            at = moment < 0f ? -1f : Mathf.Min(moment, (fig.loops[l].frames - 1.02f) / fig.loops[l].fps);
        }
        public int Doing => fig.loops[loop].kind;
        /// <summary>He follows this with the camcorder (the trunk turns, then the feet); null: he stops.</summary>
        public void Follow(Vector3? what) => aim = what;
        /// <summary>The view is taken from his own eye: he is not in the picture, his shadow stays.</summary>
        internal void Unseen(bool yes) { if (skin.enabled == yes) skin.enabled = !yes; }
        /// <summary>How fast the loop runs (a run at the speed of the ground under it).</summary>
        internal void Pace(float k) { float was = phase + Time.time * pace; pace = k; phase = was - Time.time * k; }
        /// <summary>A bone of his, for what he holds.</summary>
        public Transform Bone(int i) => i >= 0 && i < bones.Length ? bones[i] : null;
        /// <summary>He stands beside a road where cars race: nothing of him is solid, he gets out of the way himself. The arms go over his head.</summary>
        internal void BesideRoad()
        {
            var c = GetComponent<CapsuleCollider>(); if (c != null) { c.enabled = false; Destroy(c); }
            skin.localBounds = new Bounds(new Vector3(0f, fig.top * 0.5f + 0.35f, 0f), new Vector3(2.2f, fig.top + 0.9f, 2.2f));
        }

        /// <summary>For the tools: he looks where he would after a while of standing there.</summary>
        public void LookNow(Vector3 eye) { lastAt = -1f; Tick(Time.time, 0f, 0f, eye); }

        void Set(float now, float dt = 0f)
        {
            fig.Pose(loop, at >= 0f ? at : phase + now * pace, p, q);
            if (mix < 1f)
            {
                fig.Pose(last, lastClock, p0, q0); float k = mix * mix * (3f - 2f * mix);
                for (int i = 0; i < bones.Length; i++) { p[i] = Vector3.Lerp(p0[i], p[i], k); q[i] = Quaternion.Slerp(q0[i], q[i], k); }
            }
            if (Mathf.Abs(trunk) > 0.2f)
            {
                var hip = p[fig.pelvis]; for (int i = 0; i < bones.Length; i++) { float s = Trunk(i); if (s <= 0f) continue; var r = Quaternion.Euler(0f, trunk * s, 0f); p[i] = hip + r * (p[i] - hip); q[i] = r * q[i]; }
            }
            if (Mathf.Abs(yaw) > 0.2f || Mathf.Abs(pitch) > 0.2f)
            {
                // half in the neck, the rest in the head: the figure's own frame, about the figure's own upright
                var half = Quaternion.Euler(pitch * 0.35f, yaw * 0.45f, 0f); var all = Quaternion.Euler(pitch, yaw, 0f);
                p[fig.head] = p[fig.neck] + half * (p[fig.head] - p[fig.neck]); q[fig.head] = all * q[fig.head]; q[fig.neck] = half * q[fig.neck];
            }
            if (PeopleLife.Smooth && fig.bones == Limbs.Count) { Life(now); if (!onStage) Feet(dt); }
            for (int i = 0; i < bones.Length; i++) bones[i].SetLocalPositionAndRotation(p[i], q[i]);
            PosedLast++;
        }

        /// <summary>
        /// What lies in the dark under somebody who stands there: tight and dark round each sole, wide and faint under the whole of him. The mask is the
        /// round one of the cars (dark in its middle, nothing at its rim); each patch is that mask pulled long.
        /// </summary>
        static Mesh Spot(PeopleKit.Figure f, int loop)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var c = new List<Color32>(); var tri = new List<int>();
            void Patch(Vector2 mid, Vector2 ahead, float wide, float longer)
            {
                var a = ahead.normalized; var r = new Vector2(a.y, -a.x); int n = v.Count;
                for (int k = 0; k < 4; k++) { float x = k == 0 || k == 3 ? -1f : 1f, z = k < 2 ? -1f : 1f; var q = mid + r * (x * wide) + a * (z * longer); v.Add(new Vector3(q.x, 0f, q.y)); uv.Add(new Vector2(x * 0.5f + 0.5f, z * 0.5f + 0.5f)); c.Add(new Color32(255, 255, 255, 255)); }
                tri.Add(n); tri.Add(n + 2); tri.Add(n + 1); tri.Add(n); tri.Add(n + 3); tri.Add(n + 2);
            }
            f.Soles(loop, out var left, out var right); var all = (left.mid + right.mid) * 0.5f;
            Patch(all, new Vector2(0f, 1f), Mathf.Max(0.40f, Mathf.Abs(left.mid.x - right.mid.x) * 0.5f + 0.32f), 0.40f);
            foreach (var s in new[] { left, right }) { Patch(s.mid, s.ahead, s.half.x + 0.085f, s.half.y + 0.095f); Patch(s.mid, s.ahead, s.half.x + 0.045f, s.half.y + 0.05f); }
            var m = new Mesh { name = "Person shade " + f.id, hideFlags = HideFlags.DontSave }; m.SetVertices(v); m.SetUVs(0, uv); m.SetColors(c); m.SetTriangles(tri, 0); m.RecalculateBounds(); return m;
        }
    }
}
