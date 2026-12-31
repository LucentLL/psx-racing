using System;
using System.Collections.Generic;
using System.Globalization;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE LINE AT THE DRAG STRIP (dragline-1225; the owner, 2026-12-25: "waiting in line to race, then drag racing"). Four pairs of
    /// cars that never stop going round: up the line, tires, tree, a quarter mile, the return road, the back of the line. Never more
    /// than three pairs are ahead of the player, somebody runs about every twenty seconds, and he may skip all of it. LAB
    /// "dragline", default ON; it acts only where the strip stands and the tree with it ("dragstrip", "dragtree").
    ///
    /// Nothing is locked: a player who drives past the line into a free lane is raced as before. In the line he counts as a pair with
    /// the car that waits for him (<see cref="DragRival"/>), and the sign ahead of the line says which lanes are his.
    ///
    /// These are shown cars, not driven ones: each follows its way with the pull its own power, weight and drive give it. A knock
    /// makes one loose for a moment, then it finds its way again.
    /// </summary>
    [DefaultExecutionOrder(-40)]
    public sealed partial class DragLine : MonoBehaviour
    {
        /// <summary>LAB "dragline": the choice as of the last load.</summary>
        [UnityEngine.Scripting.Preserve]
        public static bool On = Environment.GetEnvironmentVariable("PSX_DRAGLINE") != "0";
        public const string RowId = "dragline";
        static bool Wanted { get { var r = LabSwitches.Find(RowId); return r != null && r.Present ? r.Chosen : On; } }
        public static DragLine Active { get; private set; }

        public const int Pairs = 4;
        const float Front = -62f, Gap = 7f, Lens = 4.5f;   // (Lens: what the pair behind the player leaves besides, for the camera behind his car)
        /// <summary>The two rows they stand in, s: the right lane's car, then the left lane's (the inside of the turn onto the strip).</summary>
        static readonly float[] Rows = { -50.15f, -53.25f };
        static Vector2 P(float s, float t) => new Vector2(s, t);

        // ---- the ways ------------------------------------------------------------------------------------------------------
        /// <summary>From the front of the line into a lane.</summary>
        public static Vector2[] WayIn(int lane)
        {
            switch (lane)
            {
                case 0: return Smooth(P(Rows[0], Front), P(-49.2f, -54f), P(-44.5f, -44f), P(-38.5f, -34f), P(-34.5f, -24f), P(-30f, -17f), P(-22f, -13.95f), P(-10f, -13.95f), P(0f, -13.95f));
                case 1: return Smooth(P(Rows[1], Front), P(-52.4f, -54f), P(-47.5f, -44f), P(-42f, -34f), P(-38.5f, -22f), P(-34f, -10f), P(-26f, -4.68f), P(-12f, -4.68f), P(0f, -4.68f));
                case 2: return Smooth(P(Rows[0], Front), P(-49.2f, -54f), P(-44.5f, -44f), P(-39f, -33f), P(-36.5f, -20f), P(-35f, -7f), P(-30.5f, 2f), P(-22f, 4.68f), P(-10f, 4.68f), P(0f, 4.68f));
                default: return Smooth(P(Rows[1], Front), P(-52.4f, -54f), P(-47.5f, -44f), P(-42.4f, -33f), P(-40f, -18f), P(-39f, -3f), P(-36f, 7f), P(-29.5f, 13f), P(-21f, 13.95f), P(-10f, 13.95f), P(0f, 13.95f));
            }
        }
        /// <summary>Down the track and round to the front of a row.</summary>
        public static Vector2[] WayHome(int lane)
        {
            var all = DragRival.WayHome(lane); float row = Rows[lane & 1]; var w = new List<Vector2>();
            for (int i = 0; i < all.Length - (lane < 2 ? 7 : 6); i++) w.Add(all[i]);   // (the last ones lead into the other car's row)
            if (lane < 2) { w.Add(P(-20f, -102.5f)); w.Add(P(row + 12f, -102.5f)); w.Add(P(row + 4.5f, -99.5f)); w.Add(P(row + 0.6f, -94f)); }
            else { w.Add(P(-92f, -116f)); w.Add(P(-76f, -114f)); w.Add(P(row - 10f, -107f)); w.Add(P(row - 2.5f, -99f)); w.Add(P(row - 0.3f, -93f)); }
            w.Add(P(row, -88f)); w.Add(P(row, -75f)); w.Add(P(row, Front)); return Smooth(w.ToArray());
        }
        /// <summary>A line without corners through the points, a point a metre.</summary>
        static Vector2[] Smooth(params Vector2[] p)
        {
            var fine = new List<Vector2> { p[0] };
            for (int i = 0; i + 1 < p.Length; i++)
            {
                Vector2 a = p[Mathf.Max(0, i - 1)], b = p[i], c = p[i + 1], d = p[Mathf.Min(p.Length - 1, i + 2)]; float l = (c - b).magnitude;
                // (tangents no longer than the piece itself: a short piece between two long ones must not loop)
                Vector2 T(Vector2 u, Vector2 at, Vector2 v) { var x = v - u; float m = x.magnitude; return m < 1e-3f ? Vector2.zero : x / m * l; }
                Vector2 tb = i == 0 ? c - b : T(a, b, c), tc = i + 2 >= p.Length ? c - b : T(b, c, d);
                int n = Mathf.Max(2, Mathf.CeilToInt(l / 0.5f));
                for (int k = 1; k <= n; k++)
                {
                    float x = k / (float)n, x2 = x * x, x3 = x2 * x;
                    fine.Add((2f * x3 - 3f * x2 + 1f) * b + (x3 - 2f * x2 + x) * tb + (3f * x2 - 2f * x3) * c + (x3 - x2) * tc);
                }
            }
            var res = new List<Vector2> { fine[0] }; float left = 1f;
            for (int i = 1; i < fine.Count; i++)
            {
                Vector2 a = fine[i - 1], b = fine[i]; float l = (b - a).magnitude, at = 0f;
                while (l - at >= left) { at += left; left = 1f; res.Add(Vector2.Lerp(a, b, at / l)); }
                left -= l - at;
            }
            return res.ToArray();
        }

        // ---- how one pulls -----------------------------------------------------------------------------------------------------
        /// <summary>Metres per second squared at a speed, foot down: what the driven tires hold, then what the engine gives.</summary>
        public static float Pull(CarSpec s, float v) => Pull(s.hp, s.kg, s.drv, v);
        public static float Pull(float hp, float weight, string drv, float v)
        {
            float kg = weight + 80f, w = hp * 745.7f, hold = drv == "4WD" || drv == "AWD" ? 0.80f : drv == "FF" ? 0.50f : drv == "FR" ? 0.58f : 0.66f;
            // (what is lost in the gears, and by never standing at the best revs. Measured on the strip, 12-31: seven rivals driven against him ran 0.9 to
            // 2.5 s slower than 0.76 had promised, at the trap speeds of 0.5 to 0.55; the ladder showed the other pairs too quick beside his own slips)
            float full = 0.53f * w / (kg * Mathf.Max(v, 4f));
            return Mathf.Min(hold * 9.81f, full) - 0.5f * 1.2f * 0.68f * v * v / kg - 0.15f;
        }

        // ---- one car -------------------------------------------------------------------------------------------------------------
        public sealed class Shown
        {
            public CarSpec spec; public GameObject go; public float m, v, axle, halfL, radius; public bool loose;
            internal Vector2[] way; internal float top = 4f, pitch, spin, burn, slack, stuck, reaction; internal Rigidbody rb; internal CarLights lights; internal Voice voice; internal float revs = 0.14f, foot;
            internal BoxCollider Box => box;
            Transform shell; Quaternion rest; Transform[] wheels; BoxCollider box; Vector3 c0, s0, c1, s1; CityTrafficContact touch; Vector3 told; float looseT; float yKeep = float.NaN;

            public float Len => way.Length - 1; public float Left => Len - m;
            public Vector2 At(float a)
            {
                if (a <= 0f) return way[0] + (way[1] - way[0]) * a; int i = (int)a; int n = way.Length - 1;
                return i >= n ? way[n] + (way[n] - way[n - 1]) * (a - n) : Vector2.LerpUnclamped(way[i], way[i + 1], a - i);
            }
            public Vector2 Here => At(m);
            public Vector2 Heading => (At(m + 1.5f) - At(m - 1.5f)).normalized;
            public void Take(Vector2[] w, float from) { way = w; m = from; }

            /// <summary>One car, a step a frame when he is on the road (DragLine.Make.cs); done gets null when there is no model of it.</summary>
            public static System.Collections.IEnumerator Make(CarSpec spec, int skin, Transform under, Action<Shown> done)
            {
                doing = "the model of " + spec.id; var def = CarModelLibrary.LoadFor(spec); if (def == null) { done(null); yield break; } yield return null;
                doing = "the shell of " + spec.id; var root = new GameObject("Drag line " + spec.id) { layer = 2 }; root.transform.SetParent(under, false);
                var me = new Shown { spec = spec, go = root };
                me.shell = OnFoot.CarShell.Spawn(root.transform, def, OnFoot.CarShell.SkinFor(def, spec, skin), out _, solid: false, widthMm: spec.widthMm, spec: spec); if (me.shell == null) { Destroy(root); done(null); yield break; }
                me.rest = me.shell.localRotation; yield return null;
                doing = "the box of " + spec.id; var fit = CarModelLibrary.Fit(def, CarModelLibrary.SpecGeometry.Of(spec)); float high = def.colliderCenter.y + def.colliderSize.y * 0.5f + fit.dy;
                me.box = root.AddComponent<BoxCollider>(); float wide = def.colliderSize.x * fit.sx, lng = def.colliderSize.z * fit.sz;
                me.c0 = new Vector3(0f, (high + 0.22f) * 0.5f, 0f); me.s0 = new Vector3(wide, high - 0.22f, lng); me.c1 = new Vector3(0f, (high + 0.01f) * 0.5f, 0f); me.s1 = new Vector3(wide, high - 0.01f, lng);
                me.box.center = me.c0; me.box.size = me.s0; me.halfL = lng * 0.5f;
                me.rb = root.AddComponent<Rigidbody>(); me.rb.mass = spec.kg > 500 ? spec.kg : 1300f; me.rb.useGravity = false; me.rb.interpolation = RigidbodyInterpolation.Interpolate; me.rb.collisionDetectionMode = CarController.TrafficSweep; yield return null;
                doing = "the lamps of " + spec.id; me.lights = root.AddComponent<CarLights>(); me.lights.box = me.box; me.lights.shellDef = def; me.lights.shellZ = -def.colliderCenter.z;
                me.touch = root.AddComponent<CityTrafficContact>(); yield return null;
                doing = "the wheels of " + spec.id; var w = new List<Transform>(); for (int i = 0; i < 4; i++) { var x = me.shell.Find("Wheel" + i); if (x != null) w.Add(x); } me.wheels = w.ToArray();
                me.OneSet(); me.axle = w.Count > 0 ? w[0].localPosition.z : 1.25f; me.radius = Mathf.Max(0.25f, fit.Radius(0));
                foreach (var x in root.GetComponentsInChildren<Transform>(true)) x.gameObject.layer = 2; yield return null;
                doing = "the place of " + spec.id; done(me);
            }

            // far off his four wheels are one piece: a wheel is some four dots high there, and the four cost four draws of his six
            MeshRenderer oneSet; bool farOff; int farFor; readonly List<Renderer> small = new List<Renderer>();
            void OneSet()
            {
                if (wheels.Length != 4) return; var parts = new CombineInstance[4]; Renderer r0 = null;
                for (int i = 0; i < 4; i++)
                {
                    var f = wheels[i].GetComponent<MeshFilter>(); var r = wheels[i].GetComponent<MeshRenderer>(); if (f == null || r == null || f.sharedMesh == null || !f.sharedMesh.isReadable || f.sharedMesh.subMeshCount != 1 || r0 != null && r.sharedMaterial != r0.sharedMaterial) return;
                    r0 = r0 ?? r; parts[i] = new CombineInstance { mesh = f.sharedMesh, transform = shell.worldToLocalMatrix * wheels[i].localToWorldMatrix };
                }
                var m = new Mesh { name = "Drag line wheels", hideFlags = DragStrip.WithCity }; m.CombineMeshes(parts, true, true); m.UploadMeshData(true); var g = new GameObject("Wheels far"); g.transform.SetParent(shell, false); g.AddComponent<MeshFilter>().sharedMesh = m; g.AddComponent<DragShade>().mesh = m;
                oneSet = g.AddComponent<MeshRenderer>(); oneSet.sharedMaterial = r0.sharedMaterial; oneSet.lightProbeUsage = r0.lightProbeUsage; oneSet.reflectionProbeUsage = r0.reflectionProbeUsage; oneSet.shadowCastingMode = r0.shadowCastingMode; oneSet.receiveShadows = r0.receiveShadows;
                var b = new MaterialPropertyBlock(); r0.GetPropertyBlock(b); oneSet.SetPropertyBlock(b); oneSet.enabled = false; SunShadows.Exclude(g);
            }
            internal bool HasOneSet => oneSet != null;
            internal void Far(float d2)
            {
                if (oneSet == null) return; bool f = d2 > (farOff ? 280f * 280f : 300f * 300f); if (f && farOff && farFor < 400 && (++farFor == 30 || farFor == 400)) Small(true); if (f == farOff) return; farOff = f; farFor = 0; Small(f); oneSet.enabled = f; foreach (var x in wheels) x.GetComponent<MeshRenderer>().enabled = !f;
            }
            /// <summary>His plate, its lamp and the clear covers of his lamps are less than a dot far off (they are hung on in his first frames: looked for again a little later).</summary>
            void Small(bool off)
            {
                if (off) { small.Clear(); foreach (var r in go.GetComponentsInChildren<MeshRenderer>(true)) if (r.name == "PlateFace" || r.name == "PlateHolder" || r.name == "PlateLamp" || r.name == "LampCovers") small.Add(r); }
                foreach (var r in small) if (r != null) r.forceRenderingOff = off;
            }

            /// <summary>The place his way gives him now.</summary>
            void Pose(DragSite site, bool near, out Vector3 at, out Quaternion rot)
            {
                Vector2 p = At(m), a = At(m + 1.25f), b = At(m - 1.25f);
                float Y(Vector2 q)
                {
                    float y = DragTree.Foot(site, q.x, q.y); if (!near) return y;
                    return Physics.Raycast(site.World(q.x, q.y, y + 1.5f), Vector3.down, out var hit, 3f, 1 << CityWorld.RoadLayer, QueryTriggerInteraction.Ignore) ? hit.point.y : y;
                }
                float ya = Y(a), yb = Y(b), mid = 0.5f * (ya + yb), rate = 0.25f + 0.05f * v; yKeep = float.IsNaN(yKeep) || Mathf.Abs(mid - yKeep) > 0.4f ? mid : Mathf.MoveTowards(yKeep, mid, rate * Time.fixedDeltaTime * 4f);
                at = site.World(p.x, p.y, yKeep); var f = site.World(a.x, a.y, ya) - site.World(b.x, b.y, yb); rot = f.sqrMagnitude > 0.01f ? Quaternion.LookRotation(f) : rb.rotation;
            }
            /// <summary>There at once (out of sight, or behind a black screen).</summary>
            public void Put(DragSite site, Vector2[] w, float from)
            {
                Take(w, from); v = 0f; loose = false; looseT = 0f; box.center = c0; box.size = s0; rb.useGravity = false; yKeep = float.NaN; Pose(site, true, out var at, out var rot);
                go.transform.SetPositionAndRotation(at, rot); rb.position = at; rb.rotation = rot; rb.linearVelocity = rb.angularVelocity = told = Vector3.zero;
            }
            internal const int Up = 4; internal int up = Up; public bool Seen => up >= 3;
            /// <summary>He goes with the ground under him, a part a frame. 1 his place, where his way has taken him meanwhile; 2 what works in him: both before there is ground;
            /// 3 what is seen of him, in the frame after his tile; 4 his lamps. Down the same way.</summary>
            internal void Turn(int to, DragSite site)
            {
                if (up > to) { if (up > 2) { Mute(); shell.gameObject.SetActive(false); lights.enabled = false; up = 2; } else { go.SetActive(false); up = 0; } return; }
                if (up == 0) { float was = v; Put(site, way, m); v = was; } else if (up == 1) { go.SetActive(true); if (!ToolOldOrder) Active?.Apart(this); } else if (up == 2) shell.gameObject.SetActive(true); else lights.enabled = true; up++;
            }
            public void Step(DragSite site, float dt, bool near)
            {
                if (!go.activeSelf) { m = Mathf.Min(m + v * dt, Len); return; }   // (switched off: he only goes on along his way)
                if (!loose && Time.time - touch.TouchAt < 0.1f && (rb.linearVelocity - told).magnitude > 0.8f) { loose = true; looseT = 0f; box.center = c1; box.size = s1; rb.useGravity = true; }
                if (loose)
                {
                    looseT += dt; v = 0f; if (looseT < 1.2f || rb.linearVelocity.sqrMagnitude > 0.25f && looseT < 5f) return;
                    if (rb.useGravity) { rb.useGravity = false; box.center = c0; box.size = s0; }
                }
                else m = Mathf.Min(m + v * dt, Len);
                Pose(site, near, out var at, out var rot); var off = at - rb.position; var turn = rot * Quaternion.Inverse(rb.rotation); turn.ToAngleAxis(out float deg, out var axis); if (deg > 180f) deg -= 360f;
                var spin3 = Mathf.Abs(deg) < 0.01f || float.IsInfinity(axis.x) ? Vector3.zero : axis * (deg * Mathf.Deg2Rad / dt); var go3 = off / dt;
                if (loose)   // finding his way back, at walking pace
                {
                    go3 = Vector3.ClampMagnitude(off * 1.6f, 2.4f); spin3 = Vector3.ClampMagnitude(spin3 * dt * 2f, 1.2f);
                    if (off.magnitude < 0.05f && Mathf.Abs(deg) < 1.5f) loose = false; else if (looseT > 30f) { Put(site, way, m); return; }
                }
                rb.linearVelocity = told = go3; rb.angularVelocity = spin3;
            }
            /// <summary>What is seen: wheels, the body's squat, the lamps, the voice.</summary>
            public void Look(float dt, float pull, bool brake)
            {
                if (lights != null) lights.externalBrake = brake; if (farOff) return;   // (his wheels are one still piece there)
                spin = Mathf.Repeat(spin + (v / radius * dt) * Mathf.Rad2Deg, 360f); burnSpin = Mathf.Repeat(burnSpin + ((v + burn) / radius * dt) * Mathf.Rad2Deg, 360f);
                bool front = spec.drv == "FF", all = spec.drv == "4WD" || spec.drv == "AWD";
                for (int i = 0; i < wheels.Length; i++)
                {
                    bool left = wheels[i].name.EndsWith("0") || wheels[i].name.EndsWith("2"), driven = all || front == (i < 2); float a = driven ? burnSpin : spin;
                    wheels[i].localRotation = Quaternion.Euler(0f, left ? 180f : 0f, 0f) * Quaternion.Euler(left ? -a : a, 0f, 0f);
                }
                pitch = Mathf.Lerp(pitch, Mathf.Clamp(-pull * 0.32f, -2.4f, 1.8f), 1f - Mathf.Exp(-dt * 7f)); shell.localRotation = Quaternion.Euler(pitch, 0f, 0f) * rest;
            }
            float burnSpin;
            public void Mute() { voice?.Off(); voice = null; }
        }

        // ---- a voice: the opponents' takes of the family, by hand (EngineAudio needs a driven car) -----------------------------------
        internal sealed class Voice
        {
            readonly AudioSource[] src; readonly EngineVoiceLibrary.Take[] take; readonly EngineVoiceLibrary.Rig rig; readonly GameObject root; readonly string pack; float load, revs = 0.14f, gain;
            Voice(Transform on, EngineVoiceLibrary.Rig r, string fam)
            {
                rig = r; var s = new List<AudioSource>(); var t = new List<EngineVoiceLibrary.Take>(); root = new GameObject("snd_" + fam); root.transform.SetParent(on, false);
                foreach (var k in r.mq)
                {
                    var c = EngineVoiceLibrary.Clip(fam, k.onClip, EngineVoiceLibrary.Set.Exterior); if (c == null) continue;
                    var a = root.AddComponent<AudioSource>(); a.clip = c; a.loop = true; a.playOnAwake = false; a.volume = 0f; a.priority = 140; a.spatialBlend = 1f; a.dopplerLevel = 0.6f; a.rolloffMode = AudioRolloffMode.Linear; a.minDistance = 8f; a.maxDistance = 240f;
                    SoundMix.Route(a); AudioLoopStarter.PlayLoop(a); s.Add(a); t.Add(k);
                }
                src = s.ToArray(); take = t.ToArray(); if (fam != EngineVoiceLibrary.DefaultFamily) { pack = fam; EngineVoiceLibrary.Acquire(fam, EngineVoiceLibrary.Set.Exterior); }
            }
            /// <summary>Null while his recordings are on their way.</summary>
            public static Voice Of(Shown c)
            {
                string fam = EngineVoiceLibrary.Canonical(c.spec.engineFamily); var ex = EngineVoiceLibrary.Set.Exterior; if (string.IsNullOrEmpty(fam) || !EngineVoiceLibrary.Exists(fam, ex)) fam = EngineVoiceLibrary.DefaultFamily;
                if (!EngineVoiceLibrary.Ready(fam, ex)) { if (EngineVoiceLibrary.State(fam, ex) == EngineVoiceLibrary.Avail.None) EngineVoiceLibrary.Request(fam, ex); return null; }
                var r = EngineVoiceLibrary.RigFor(fam); return r == null || r.mq == null || r.mq.Length == 0 ? null : new Voice(c.go.transform, r, fam);
            }
            public void Play(float to, float foot, bool last, float dt)
            {
                revs = Mathf.MoveTowards(revs, to, dt * (to > revs ? 1.6f : 2.4f)); load = Mathf.MoveTowards(load, foot, dt * 8f); gain = Mathf.MoveTowards(gain, last ? 0f : 1f, dt * 2.5f);
                float level = 0.6f * gain * rig.level * Mathf.Lerp(0.55f, 1f, load) * (SoundTable.On ? SoundTable.Gain(SoundTable.Src.Others) : 1f), l = Mathf.Lerp(rig.mqOffLoad.Evaluate(revs), rig.mqOnLoad.Evaluate(revs), load);
                for (int i = 0; i < src.Length; i++) { src[i].volume = Mathf.Clamp01(take[i].vol.Evaluate(revs) * level * l); src[i].pitch = Mathf.Clamp(take[i].pitch.Evaluate(revs) * rig.pitchMultiplier, 0.2f, 3f); }
            }
            public bool Silent => gain <= 0.001f;
            public void Off() { if (root != null) Destroy(root); if (pack != null) EngineVoiceLibrary.Release(pack, EngineVoiceLibrary.Set.Exterior); }
        }

        // ---- a pair ----------------------------------------------------------------------------------------------------------------
        public enum Step { Line, ToBox, Burn, ToBeam, Staged, Race, Home }
        public sealed class Duo
        {
            public readonly Shown[] car = new Shown[2]; public Step step; public int side = -1; public float t; public readonly DragClock clock = new DragClock(); internal double[] go = new double[2]; internal bool posted, player, off; internal float asleep, held;
            internal void Now(Step s) { step = s; t = 0f; foreach (var c in car) if (c != null && c.lights != null) c.lights.HeadsOff = s == Step.Line; }   // (who waits stands on his parking lights)
        }
        readonly List<Duo> duos = new List<Duo>(), order = new List<Duo>(); readonly Duo his = new Duo { player = true };
        readonly Vector2[][] ways = new Vector2[4][], home = new Vector2[4][];
        DragSite site; DragRun run; CarController me; TireSmoke smoke; DragTree.Sign sign; System.Random dice = new System.Random();
        List<CarSpec> specs; int made; float sinceCall = 99f, signT, inT, outT; int lastSide = 1; double before; bool asleep, greeted; float[] pullNow = new float[8];

        public static void Begin(DragSite site, DragRun run, Transform under, Material lens, Material black)
        {
            if (!Wanted || site == null || run == null) return;
            var go = new GameObject("Drag line"); go.transform.SetParent(under, false); var l = go.AddComponent<DragLine>(); l.site = site; l.run = run; Active = l;
            for (int i = 0; i < 4; i++) { l.ways[i] = WayIn(i); l.home[i] = WayHome(i); }
            l.sign = new DragTree.Sign(site, go.transform, lens, black, -59.5f, -47.5f);
        }
        void OnDestroy() { if (Active == this) Active = null; foreach (var d in duos) foreach (var c in d.car) c?.Mute(); }

        // ---- what the run asks ------------------------------------------------------------------------------------------------------
        /// <summary>Nobody else is in the box or the beams of this side.</summary>
        public static bool LaneOpen(int side) { var l = Active; return l == null || l.asleep || !l.Box(side); }
        /// <summary>The track of this side is clear, and no other tree is running.</summary>
        public static bool TreeFree(int side) { var l = Active; return l == null || l.asleep || !l.Track(side, null) && !l.Tree(null); }
        /// <summary>For the car of the other lane: the nearest shown car in front of him that goes his way, metres between the bumpers.</summary>
        public static float InFront(Vector2 q, Vector2 h, float half)
        {
            float gap = 1e9f; var l = Active; if (l == null || l.asleep) return gap;
            foreach (var d in l.duos) foreach (var c in d.car)
            {
                if (c == null) continue; var x = c.Here - q; float ahead = Vector2.Dot(x, h); if (ahead < 1f || ahead > 60f || Mathf.Abs(h.x * x.y - h.y * x.x) > 2f || Vector2.Dot(h, c.Heading) < 0.8f) continue; gap = Mathf.Min(gap, ahead - half - c.halfL);
            }
            return gap;
        }
        /// <summary>So far before the front of the rows a car that comes home by the right side crosses the way of the player's other car, home by the left one, m.</summary>
        const float CrossM = 53f;
        /// <summary>A car of the line is on that crossing now.</summary>
        internal static bool Crosses { get { var l = Active; if (l == null || l.asleep || ToolOldOrder) return false; foreach (var d in l.duos) if (d.step == Step.Home && d.side == 1) foreach (var c in d.car) if (c.Left > 38f && c.Left <= CrossM) return true; return false; } }
        /// <summary>A pair of this side is at its tree or on the track.</summary>
        internal static bool Running(int side) { var l = Active; if (l != null) foreach (var d in l.duos) if (d.side == side && (d.clock.Running && Time.fixedTimeAsDouble < d.clock.Green + 25.0)) return true; return false; }
        bool Shut => run.shut != DragWeather.Shut.No;
        internal bool Asleep => asleep;
        /// <summary>He stands in the line (parked on purpose).</summary>
        public static bool InLine => Active != null && Active.order.Contains(Active.his);
        bool Box(int side) { foreach (var d in duos) if (d.side == side && d.step >= Step.ToBox && d.step <= Step.Staged) return true; return false; }
        bool Track(int side, Duo but) { foreach (var d in duos) if (d != but && d.side == side && (d.step == Step.Race || d.step == Step.Home)) foreach (var c in d.car) { var q = c.Here; if (Mathf.Abs(q.y) < 19.5f && q.x > -30f && d.step == Step.Race || Mathf.Abs(q.y) < 19.5f && q.x > 300f) return true; } return false; }
        bool Tree(Duo but) { foreach (var d in duos) if (d != but && d.clock.Running && Time.fixedTimeAsDouble < d.clock.Green + 2.0) return true; return false; }
        bool HisTree => run.phase == DragRun.Phase.Tree || run.phase == DragRun.Phase.Run && Time.fixedTimeAsDouble < run.clock.Green + 2.0 || run.phase == DragRun.Phase.Called && run.lane >= 0 && run.clock.lane[run.lane & 1].Pre;
        bool HisSide(int side) => run.lane >= 0 && run.lane >> 1 == side || run.lane < 0 && run.rival != null && run.rival.lane >> 1 == side && (run.rival.job >= DragRival.Job.Race && run.rival.job != DragRival.Job.Home || run.rival.OnTrack);
        /// <summary>The car that stood beside him drives off without him: the side it may take, or -1 while both are taken.</summary>
        internal static int Side() { var l = Active; if (l == null || !l.isActiveAndEnabled || l.asleep) return 0; if (l.sinceCall < 6f) return -1; for (int k = 1; k >= 0; k--) { int side = k == 1 ? 1 - l.lastSide : l.lastSide; if (l.Box(side) || l.HisSide(side) || l.Track(side, null)) continue; l.lastSide = side; l.sinceCall = 0f; return side; } return -1; }

        /// <summary>He drives or stands on this side of the track without being called.</summary>
        bool OnTrack(int side, Vector3 p) { var q = site.Strip(p.x, p.z); return q.x > -12f && q.x < 830f && Mathf.Abs(q.y) < 19f && (q.y < 0f ? 0 : 1) == side; }

        /// <summary>His short way to the start: who is in the way there goes round again.</summary>
        public static int MakeRoom(int lane, bool here = false)
        {
            var l = Active; if (l == null) return lane; int side = lane >> 1; if (!here && l.Box(side) && !l.Box(1 - side) && !l.Track(1 - side, null)) return lane ^ 2;
            foreach (var d in l.duos) if (d.side == side && d.step >= Step.ToBox && d.step <= Step.Race) l.Send(d, 500f);
            l.order.Remove(l.his); return lane;
        }
        /// <summary>Its cars are still being made.</summary>
        public static bool Filling => Active != null && Active.isActiveAndEnabled && Active.made < Pairs * 2;
        /// <summary>He is set down in the line: this many pairs stay in front of him, whoever else waits goes round and comes up behind. t = his place
        /// in the row. False: no line (he stands at its end as before).</summary>
        public static bool Seat(int ahead, out float t)
        {
            t = Front; var l = Active; if (l == null || !l.isActiveAndEnabled || Filling || l.asleep) return false; int n = 0, back = 0; l.order.Clear();
            foreach (var d in l.duos)
            {
                if (d.step != Step.Line && d.step != Step.Home) { if (d.step != Step.Race) { l.Send(d, 330f + 200f * back++); } continue; }
                if (d.step == Step.Line && n < ahead) { for (int i = 0; i < 2; i++) { var w = l.home[i]; d.car[i].Put(l.site, w, w.Length - 1 - n * Gap); } l.order.Add(d); n++; }
                else { if (d.side < 0) d.side = 0; l.Send(d, 330f + 200f * back++); }
            }
            t = Front - Gap * n; l.sinceCall = 0f; return true;
        }
        /// <summary>Out of the way, onto the return road.</summary>
        void Send(Duo d, float from)
        {
            if (run.lane < 0 || run.lane >> 1 != d.side) run.tree.Dim(d.side);
            d.clock.Reset(); d.off = false; d.Now(Step.Home); for (int i = 0; i < 2; i++) { var w = home[d.side * 2 + i]; d.car[i].Put(site, w, w.Length - 1 - from - 14f * i); d.car[i].Mute(); }
        }

        /// <summary>He is the first of the line and a side is free for him.</summary>
        internal static bool HisTurn { get { var l = Active; return l != null && InLine && l.order.IndexOf(l.his) == 0 && l.run.rival != null && (l.run.rival.Ready || l.run.Enough) && l.Mine() >= 0; } }
        /// <summary>He is the first of the line.</summary>
        internal static bool First { get { var l = Active; return l != null && l.isActiveAndEnabled && !l.asleep && !l.Shut && l.order.IndexOf(l.his) == 0; } }
        /// <summary>The line in the middle of the HUD while he waits; skip = he may press for the start.</summary>
        public static string Words(out bool skip)
        {
            skip = false; var l = Active; if (l == null || !InLine || l.Shut) return null; int n = l.order.IndexOf(l.his); skip = true;
            if (n > 0) return n == 1 ? "ONE PAIR AHEAD OF YOU" : n + " PAIRS AHEAD OF YOU";
            if (!l.run.rival.Ready && !l.run.Enough) return "YOU ARE NEXT: THE OTHER CAR IS ON ITS WAY BACK";
            int side = l.Mine(); return side < 0 ? "YOU ARE NEXT" : side == 0 ? "YOUR TURN: LANE 1 OR 2, LEFT OF THE WALL" : "YOUR TURN: LANE 3 OR 4, RIGHT OF THE WALL";
        }
        /// <summary>The side the front of the line may drive into now, or -1.</summary>
        int Next()
        {
            for (int k = 1; k >= 0; k--) { int side = k == 1 ? 1 - lastSide : lastSide; if (!Box(side) && !HisSide(side) && (k == 1 || sinceCall > 14f)) return side; }
            return -1;
        }
        /// <summary>His side: the one he was told stays his while he drives in, also when the other one gets free meanwhile. While the other car is on its way to him he
        /// has none, but not for longer than DragRun.LimitS.</summary>
        int Mine() => run.rival != null && !run.Enough && run.rival.Comes ? -1 : told >= 0 && !Box(told) && !HisSide(told) ? told : Next();
        int told = -1;

        // ---- every physics step --------------------------------------------------------------------------------------------------------
        int beat; float tick; Action step, frame;
        void FixedUpdate() => DragPace.Run("the line driving", step ??= Fixed);
        void Update() => DragPace.Run("the line seen", frame ??= Frame);
        void Fixed()
        {
            if (made < Pairs * 2) return;
            if (asleep) return; var pp = me.transform.position; var q = site.Strip(pp.x, pp.z);
            // (three hundred yards outside the grounds every fourth step will do)
            bool far = Off(q) > 300f; if (far && (++beat & 3) != 0) return; float dt = tick = Time.fixedDeltaTime * (far ? 4f : 1f); double now = Time.fixedTimeAsDouble, then = before > 0 && now - before < 0.2 ? before : now - dt; before = now;
            sinceCall += dt; Player(q, dt); InOrder(); if (!Hold(q)) Call();
            for (int k = 0; k < duos.Count; k++) Drive(duos[k], k, then, now, dt, pp);
        }

        /// <summary>Is he in the line? He joins behind who is there, and leaves it by driving off.</summary>
        void Player(Vector2 q, float dt)
        {
            if (!greeted && q.x > -560f && q.x < 900f && Mathf.Abs(q.y) < 170f) { greeted = true; if (!Shut) run.Say(DragRun.Place + "\nGET IN LINE BY THE TOWER, OR TAKE A FREE LANE", 6f); }
            var f = me.transform.forward; bool stands = q.x > -64f && q.x < -44f && q.y > -108f && q.y < -54f && Vector3.Dot(f, site.Right) > 0.6f; bool inside = order.Contains(his);
            inT = stands ? inT + dt : 0f; outT = stands ? 0f : outT + (Still ? dt : 0.4f * dt); if (!inside) { told = -1; ahead = false; if (run.lane < 0) run.kept = 0f; }
            if (!inside && inT > 0.4f && run.phase == DragRun.Phase.Open) order.Add(his);
            // (his place is where he stands: a pair with a longer way to the front than his comes after him, however the two were called)
            if (!ahead) { if (InRows()) for (int i = order.IndexOf(his); i > 0; i--) { var d = order[i - 1]; float mine = Front - q.y + 3f; if (d.player || d.car[0].Left <= mine && d.car[1].Left <= mine) break; order[i - 1] = his; order[i] = d; }
            // (and who stands or drives in before him runs before him: he backed up, or came into the row behind a pair that was still rolling up to its place)
            if (InRows()) for (int i = order.IndexOf(his); i >= 0 && i < order.Count - 1; i++) { var d = order[i + 1]; float mine = Front - q.y - 3f; if (d.player || d.step != Step.Line || d.car[0].Left > mine || d.car[1].Left > mine) break; order[i + 1] = his; order[i] = d; told = -1; } }
            bool near = q.x > -76f && q.x < -8f && q.y > -126f && q.y < 22f; gone = near ? 0f : gone + dt;   // (the rows, and the way from them into the lanes)
            if (inside && (run.lane >= 0 || outT > 25f || gone > 1.2f)) { ahead = false; order.Remove(his); if (run.lane >= 0) { lastSide = run.lane >> 1; sinceCall = 0f; } }
        }
        /// <summary>He is driving in from the boulevard, or on his way back from a run: the last two pairs wait, so that he finds a line. Only so long: who
        /// looks on from the pits sees them go again.</summary>
        const float HoldS = 75f; float holdLeft = HoldS, gone; bool homeward;
        bool Hold(Vector2 q)
        {
            if (run.lane >= 0) { homeward = true; holdLeft = HoldS; return false; }
            if (order.Contains(his)) { homeward = false; holdLeft = HoldS; return false; }
            if (holdLeft <= 0f || !homeward && !(q.x > -625f && q.x < -64f && Mathf.Abs(q.y) < 170f)) return false;
            int wait = 0; foreach (var d in order) if (!d.player && d.step == Step.Line) wait++; if (wait > 2) return false;
            holdLeft -= tick; return true;
        }
        /// <summary>The cars of the line never push each other: they go by their ways, and who has to wait for whom is settled there (Before, Clear). Two that touched where the ways home
        /// meet were thrown off, and each held the other one off its place for good: the front of the line never came (12-30, the merge test).</summary>
        void Apart(Shown c) { if (c == null || c.Box == null) return; foreach (var d in duos) foreach (var o in d.car) if (o != null && o != c && o.Box != null) Physics.IgnoreCollision(c.Box, o.Box, true); }
        /// <summary>A pair's place in the line is where it stands: who is in the rows with both cars, while the pair counted before it is not yet where the two ways home meet, goes first.</summary>
        void InOrder()
        {
            if (ToolOldOrder) return; float Far(Duo d) => Mathf.Max(d.car[0].Left, d.car[1].Left);
            for (int i = 0; i < order.Count - 1; i++)
            {
                var a = order[i]; if (a.player) continue; int j = i + 1; if (order[j].player) { if (InRows()) continue; j++; } if (j >= order.Count) return;
                var b = order[j]; if (Far(b) > 32f || Mathf.Min(a.car[0].Left, a.car[1].Left) < 46f) continue; order[i] = b; order[j] = a; a.held = b.held = 0f; Debug.Log($"[DragLine] pair {duos.IndexOf(b)} stands before pair {duos.IndexOf(a)}: it goes first ({Far(b):0} and {Far(a):0} m to the front)");
            }
        }
        /// <summary>The pair at the front could go and does not come: after this long he goes before it, s.</summary>
        const float HeldS = 45f; bool ahead;
        /// <summary>The front of the line drives in.</summary>
        void Call()
        {
            if (Shut) { his.t = 0f; told = -1; return; }
            if (signT > 0f && (signT -= tick) <= 0f) sign.Post("");
            if (run.phase == DragRun.Phase.Called && run.rival != null && run.rival.job < DragRival.Job.PreStaged) return;   // (his opponent is on its way in: nobody else leaves the line)
            if (order.Count == 0 || sinceCall < 7f) return; var d = order[0]; int side = d.player ? told = Mine() : Next();
            if (d.player)
            {
                if (side >= 0) { sign.Post(side == 0 ? "<12" : "34>"); signT = 1f; his.t = InRows() ? 0f : Still ? his.t + tick : his.t; } else his.t = 0f;   // (12-29: only who stands beside the rows sleeps. A slow driver was 25 s on his way in: a pair got his side, and he was told the other one)
                if (!InRows() && (his.t > 25f || !run.rival.Ready && !run.Enough && side >= 0) && order.Count > 1 && !order[1].player && order[1].step == Step.Line) { order[0] = order[1]; order[1] = his; his.t = 0f; }   // (he sleeps beside the rows, or his other car is not back yet: the next pair goes first; not when he has been sent on without it. In the rows nobody gets past him)
                return;
            }
            his.t = 0f; told = -1; if (side < 0) return; bool ready = true; foreach (var c in d.car) if (c.Left > 1.2f || c.loose) ready = false;
            if (!ready)
            {
                if ((d.held += tick) < HeldS || !order.Contains(his)) return; Debug.LogWarning("[DragLine] the front of the line does not come, he goes first. " + Tell()); d.held = 0f; order.Remove(his); order.Insert(0, his); ahead = true; return;
            }
            d.held = 0f;
            order.RemoveAt(0); d.side = side; lastSide = side; sinceCall = 0f; d.clock.Reset(); d.posted = false; d.Now(Step.ToBox); for (int i = 0; i < 2; i++) d.car[i].Take(ways[side * 2 + i], 0f);
            sign.Post(side == 0 ? "<12" : "34>"); signT = 7f;
        }
        /// <summary>His place in the row, counted from the front: a pair, or the player if he stands in these two rows.</summary>
        int Slot(Duo d)
        {
            int n = 0; foreach (var o in order) { if (o == d) return n; if (!o.player || InRows()) n++; } return n;
        }
        /// <summary>The pair that is counted next before this one, or null.</summary>
        Duo Before(Duo d) { for (int i = order.IndexOf(d) - 1; i >= 0; i--) if (!order[i].player) return order[i]; return null; }
        /// <summary>How far behind the front of the row this pair stands.</summary>
        float Back(Duo d)
        {
            int n = Slot(d), his = order.IndexOf(this.his), me = order.IndexOf(d); return Gap * n + (his >= 0 && (me < 0 || me > his) && InRows() ? Lens : 0f);
        }
        bool Still => Mathf.Abs(me.forwardSpeed) < 0.6f;
        bool InRows() { var p = me.transform.position; var q = site.Strip(p.x, p.z); return q.x > -55.2f && q.x < -48.2f && q.y < Front + 4f && q.y > -108f; }

        float Roll(float a, float b) => a + (b - a) * (float)dice.NextDouble();

        void Drive(Duo d, int k, double then, double now, float dt, Vector3 player)
        {
            d.t += dt; bool ready = true; float s0 = 0f;
            if (d.step >= Step.ToBox && d.step <= Step.Staged && !d.clock.Running && Shut) { d.off = true; run.tree.Dim(d.side); d.Now(Step.Home); }   // (12-30, rain: who has no tree yet does not run)
            for (int i = 0; i < 2; i++)
            {
                var c = d.car[i]; float want = 0f, pull = 0f; bool brake = false, race = false; c.burn = 0f; c.foot = 0f; c.revs = 0.14f; bool near = (player - c.go.transform.position).sqrMagnitude < 260f * 260f;
                switch (d.step)
                {
                    case Step.Line: want = Mathf.Min(3.6f, DragRival.Creep(c.Left - Back(d))); break;
                    case Step.Home:
                    {
                        if (d.off && c.way != home[d.side * 2 + i])   // (sent off before the tree: through the beam at a walk, then down the track with everybody)
                        {
                            if (c.Left < 1.2f) c.Take(home[d.side * 2 + i], 0.8f); else { want = 5f; break; }
                        }
                        var q = c.Here; bool track = Mathf.Abs(q.y) < 19.5f, tail = c.Left < 90f; c.top = track ? d.off ? Mathf.Min(16f, Coast(q.x)) : Coast(q.x) : tail ? 5f : 14f;
                        want = Mathf.Min(c.top, DragRival.Creep(c.Left - Back(d))); var p = ToolOldOrder ? null : Before(d); if (p != null) want = Mathf.Min(want, DragRival.Creep(c.Left - Mathf.Max(p.car[0].Left, p.car[1].Left) - Gap + 0.3f)); if (d.side == 1 && c.Left > CrossM && !ToolOldOrder && run.rival != null && run.rival.lane < 2 && run.rival.HomeLeft > 6f && run.rival.HomeLeft < 50f) want = Mathf.Min(want, DragRival.Creep(c.Left - CrossM)); break;   // (not past who is counted before him: he lets both cars in where the two ways home meet; the one crosses the other's row)
                        // (and the player's other car, home by the left side, crosses the way of the right one: who has less way to go to the crossing goes first)
                    }
                    case Step.ToBox: s0 = 13f + c.axle; want = Mathf.Min(6.5f, DragRival.Creep(c.Left - s0)); ready &= c.Left - s0 < 0.15f && c.v < 0.15f; break;
                    case Step.Burn:
                        if (d.t > 0.25f * i && d.t < 2.1f + 0.4f * i && c.spec.drv != "4WD" && c.spec.drv != "AWD") { c.burn = 13f; c.foot = 1f; c.revs = 0.78f; Smoke(c, dt, near); }
                        ready &= d.t > 2.8f; break;
                    case Step.ToBeam: s0 = c.axle + (d.t < 1.5f + 2f * i ? 0.29f : 0.05f); want = Mathf.Min(3f, DragRival.Creep(c.Left - s0)); ready &= d.t > 4f && c.Left - s0 < 0.06f && c.v < 0.12f; break;
                    case Step.Staged:
                        c.revs = Mathf.Lerp(0.2f, 0.62f, Mathf.Clamp01(d.t * 1.5f)); c.foot = 0.4f;
                        if (d.clock.Running && now >= d.go[i]) race = true; else brake = true; break;
                    case Step.Race: race = true; break;
                }
                if (race) { pull = Pull(c.spec, c.v); if (d.step == Step.Race && c.way[(int)c.m].x > DragSite.QuarterMile + 5f || c.v < 0f) race = false; }
                if (d.step == Step.Staged && race && c.way != home[d.side * 2 + i]) c.Take(home[d.side * 2 + i], Mathf.Max(0f, 2f - c.Left));
                if (race) { c.v += pull * dt; c.foot = 1f; c.revs = Gear(c.v, c.spec, d.t); }
                else if (d.step != Step.Staged)
                {
                    if (d.step == Step.Race) want = Coast(c.Here.x);
                    want = Mathf.Min(want, Bend(c)); want = Clear(d, i, want, player); bool on = Mathf.Abs(c.Here.y) < 19.5f, drop = false; if (d.step >= Step.Race) { float b = Behind(d, i, want); drop = b < want; want = b; } float from = c.v, up = d.step == Step.Home ? 1.8f : 1.4f; c.v = Mathf.MoveTowards(c.v, want, (want > c.v ? up : drop ? 7.5f : d.step >= Step.Race && on ? 5f : 3.4f) * dt); pull = (c.v - from) / dt; brake = pull < -0.4f || want < 0.05f && d.step != Step.Line;
                    if (c.v > 1f) { c.revs = Mathf.Clamp(0.2f + 0.02f * c.v, 0.2f, 0.45f); c.foot = pull > 0.2f ? 0.35f : 0f; }
                }
                pullNow[k * 2 + i] = brake ? Mathf.Min(pull, 0f) - (pull < -0.4f ? 0f : 0.001f) : pull; c.Step(site, dt, near);
                if (d.step == Step.Staged || d.step == Step.Race || d.step == Step.ToBeam) d.clock.Step(i, then, now, c.way == home[d.side * 2 + i] ? c.At(c.m).x + c.axle : -(c.Left - c.axle), c.radius);
            }
            switch (d.step)
            {
                case Step.ToBox: if (ready) d.Now(d.car[0].spec.drv == "4WD" && d.car[1].spec.drv == "4WD" ? Step.ToBeam : Step.Burn); break;
                case Step.Burn: if (ready) d.Now(Step.ToBeam); break;
                case Step.ToBeam: if (ready) d.Now(Step.Staged); break;
                case Step.Staged:
                    if (!d.clock.Running)
                    {
                        if (d.t < 0.9f || Track(d.side, d) || HisSide(d.side) || OnTrack(d.side, player) || Tree(d) || HisTree) break;
                        d.clock.Drop(now); for (int i = 0; i < 2; i++) { d.car[i].reaction = Roll(0f, 1f) < 0.03f ? -Roll(0.02f, 0.12f) : Roll(0.45f, 0.75f); d.go[i] = d.clock.Green + d.car[i].reaction - 0.29; }   // (nobody moves before green who does not jump the start)
                        run.tree.Post(d.side, "", "", "", "");
                    }
                    else if (now >= Math.Max(d.go[0], d.go[1])) d.Now(Step.Race);
                    break;
                case Step.Race:
                    if (!d.posted && d.clock.lane[0].Finished && d.clock.lane[1].Finished) { d.posted = true; DragRun.Board(run.tree, d.side, d.clock); LastRun = $"{d.car[0].spec.id} {d.clock.lane[0].Et(DragClock.B1320).ToString("0.000", CultureInfo.InvariantCulture)} s, {d.car[1].spec.id} {d.clock.lane[1].Et(DragClock.B1320).ToString("0.000", CultureInfo.InvariantCulture)} s"; Runs++; }
                    if (d.posted && d.t > 6f || d.t > 40f) d.Now(Step.Home);
                    break;
                case Step.Home:
                    if (!order.Contains(d) && d.car[0].Left < 80f && d.car[1].Left < 95f) order.Add(d);
                    if (order.Contains(d) && d.car[0].Left < Back(d) + 1f && d.car[1].Left < Back(d) + 1f) { d.side = -1; d.off = false; d.Now(Step.Line); }
                    break;
            }
        }
        /// <summary>For the tools: runs made, and the last one's times.</summary>
        public int Runs { get; private set; }
        public string LastRun { get; private set; } = "";
        public IReadOnlyList<Duo> Cars => duos;
        public int Ahead => order.IndexOf(his);

        static float Gear(float v, CarSpec s, float since)
        {
            float trap = 104.6f * Mathf.Pow(s.hp / (s.kg * 2.2046f), 1f / 3f) * 1.1f;   // m/s at the finish, and a little over it
            float[] up = { 0.36f, 0.57f, 0.79f, 1.0f, 1.3f }; for (int g = 0; g < up.Length; g++) if (v < up[g] * trap) return Mathf.Clamp(v / (up[g] * trap) * 0.96f, since < 1.2f ? 0.55f : 0.3f, 0.97f);
            return 0.9f;
        }
        /// <summary>What the bends ahead allow.</summary>
        static float Bend(Shown c)
        {
            float want = 99f;
            for (float a = 2f; a < 30f; a += 3f)
            {
                Vector2 u = c.At(c.m + a) - c.At(c.m + a - 3f), w = c.At(c.m + a + 3f) - c.At(c.m + a); if (u.sqrMagnitude < 0.1f || w.sqrMagnitude < 0.1f) continue;
                float bend = Vector2.Angle(u, w) * Mathf.Deg2Rad; if (bend > 0.03f) want = Mathf.Min(want, Mathf.Sqrt(2.6f * 3f / bend + 2f * 2.6f * Mathf.Max(0f, a - 4f)));
            }
            return want;
        }
        /// <summary>After the finish: off the speed evenly, at the exit's pace 80 m before it.</summary>
        static float Coast(float s) => s > 740f ? 13f : Mathf.Sqrt(169f + 8f * (740f - s));
        /// <summary>The two of a pair coast side by side and leave by one exit: who has less way to go turns off first, the other drops back behind him
        /// before the bend. Up to the line, where each has a row of his own.</summary>
        static float Behind(Duo d, int i, float want)
        {
            var c = d.car[i]; var o = d.car[1 - i]; float back = c.Left - o.Left; if (back < 0f || back == 0f && i == 0 || c.way != null && c.Here.x < DragSite.QuarterMile && Mathf.Abs(c.Here.y) < 19.5f || c.Left < 95f || o.loose) return want;
            return Mathf.Min(want, Mathf.Max(0f, o.v + (back - c.halfL - o.halfL - 7f) * 0.6f));
        }
        /// <summary>Somebody in front of him: he waits.</summary>
        float Clear(Duo d, int i, float want, Vector3 player)
        {
            var c = d.car[i]; var q = c.Here; var h = c.Heading; float v = c.v;
            void One(Vector2 o, float half, bool beside)
            {
                var x = o - q; float ahead = Vector2.Dot(x, h), aside = Mathf.Abs(h.x * x.y - h.y * x.x); if (ahead < 1f || aside > (beside ? 1.2f : 2f)) return;
                float gap = ahead - c.halfL - half - (d.step == Step.Line || d.step == Step.ToBox ? 1f : 2.2f); if (gap < 3f + v * v / 5f) want = Mathf.Min(want, Mathf.Max(0f, DragRival.Creep(gap)));
            }
            var his = site.Strip(player.x, player.z); One(his, 2.3f, false);
            // (in a bend he is not straight ahead: on the way home it looks for him along its own road. 12-30: he rolled in between the two of a pair, and the second one came round the bend into his bumper)
            if (d.step == Step.Home && !ToolOldOrder && (his - q).sqrMagnitude < 26f * 26f)
            {
                float best = 2f * 2f, on = -1f; for (float a = 2f; a < 24f && c.m + a < c.Len; a += 1f) { float e = (c.At(c.m + a) - his).sqrMagnitude; if (e < best) { best = e; on = a; } }
                float gap = on - c.halfL - 2.3f - 2.2f; if (on > 0f && gap < 3f + v * v / 5f) want = Mathf.Min(want, Mathf.Max(0f, DragRival.Creep(gap)));
            }
            if (run.rival != null && run.rival.gameObject.activeSelf) { var r = run.rival.transform.position; One(site.Strip(r.x, r.z), 2.3f, false); }
            int mine = duos.IndexOf(d); for (int j = 0; j < duos.Count; j++) for (int k = 0; k < 2; k++)
            {
                var o = duos[j]; if (o.car[k] == c || j > mine && Vector2.Dot(h, o.car[k].Heading) < 0.8f) continue;   // (where two ways cross, one of the two has the right of way)
                One(o.car[k].Here, o.car[k].halfL, o == d && d.step != Step.Home);
            }
            // (two that wait for each other: the second gives way after a while)
            c.stuck = want < 0.05f && v < 0.05f && d.step == Step.Home ? c.stuck + tick : 0f; if (c.stuck > 20f && (player - c.go.transform.position).sqrMagnitude > 120f * 120f) { c.stuck = 0f; c.Put(site, c.way, Mathf.Min(c.Len, c.m + 12f)); }
            return want;
        }
        void Smoke(Shown c, float dt, bool near)
        {
            if (!near || smoke == null) return; bool front = c.spec.drv == "FF"; var tr = c.go.transform; float z = front ? c.axle : -c.axle;
            for (int s = -1; s <= 1; s += 2) smoke.Stand(tr.position + tr.forward * z + tr.right * (0.72f * s), tr.forward, tr.up, dt);
        }

        // ---- every frame ------------------------------------------------------------------------------------------------------------
        void Frame()
        {
            Quiet(); if (made < Pairs * 2 && !quiet) Make(); if (made < Pairs * 2) return; Stand(); if (asleep) return; float dt = Time.deltaTime; if (dt <= 0f) return; var ear = Camera.main != null ? Camera.main.transform.position : me.transform.position;
            for (int k = 0; k < duos.Count; k++)
            {
                var d = duos[k]; if (d.step >= Step.ToBeam && d.step <= Step.Race) { double now = Time.timeAsDouble; bool over = d.clock.Running && now > d.clock.Green + 6.0; if (over) { if (d.step == Step.Race && d.t < 7f) run.tree.Dim(d.side); } else for (int i = 0; i < 2; i++) run.tree.Show(d.side, i, d.clock.Shown(i, now)); }
                for (int i = 0; i < 2; i++)
                {
                    var c = d.car[i]; if (c.up < Shown.Up) continue; c.Far((ear - c.go.transform.position).sqrMagnitude); c.Look(dt, pullNow[k * 2 + i], pullNow[k * 2 + i] < 0f); bool loud = d.step != Step.Line && (d.step != Step.Home || d.t < 8f) && (ear - c.go.transform.position).sqrMagnitude < 260f * 260f;
                    if (loud && c.voice == null) c.voice = Voice.Of(c); if (c.voice == null) continue; c.voice.Play(c.revs, c.foot, !loud, dt); if (!loud && c.voice.Silent) c.Mute();
                }
            }
        }
    }
}
