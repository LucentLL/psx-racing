using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE CAR IN THE OTHER LANE (dragtree-1225): one real car, built as the scene builder builds a rival, with the driving model,
    /// the shell, the sounds and the damage every car has; so its time is a real time and a bump is a bump. Free roam has no rivals
    /// in its scene, so it is made once, behind the loading screen, from the player's own materials.
    ///
    /// Its driver is a plain one: he follows a line of points, warms his tires, rolls into the beams, holds the revs his car leaves
    /// best from, leaves by his reaction, keeps his lane, and drives home by the return road.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed partial class DragRival : MonoBehaviour
    {
        public CarController car { get; private set; }
        public CarSpec spec { get; private set; }
        DragSite site; CarController player; CarBody shell; BoxCollider box; System.Random dice = new System.Random();

        /// <summary>Wait: at the back of the outermost row. Beside, Behind: with the player, in the line and on the way in (DragRival.Beside.cs).</summary>
        public enum Job { Wait, Beside, Behind, ToBox, Burn, ToBeam, PreStaged, ToStage, Staged, Race, Shutdown, Home }
        public Job job { get; private set; }
        public int lane { get; private set; }
        /// <summary>0 = a beginner, 1 = the best at this strip.</summary>
        public float skill = 0.6f;
        /// <summary>Another car, another driver: from one who is new here to one who comes every week.</summary>
        void Driver() => skill = Roll(0.2f, 0.8f);
        /// <summary>His name in an event (DragLadder); null = somebody who is there.</summary>
        [NonSerialized] public string who;

        // ---- making it -----------------------------------------------------------------------------------------------
        public static DragRival Make(DragSite site, CarController player, CarSpec spec, Transform under)
        {
            var pb = player.GetComponent<CarBody>(); var pbox = player.GetComponent<BoxCollider>(); if (pb == null || pbox == null) return null;
            var root = new GameObject("Drag rival") { layer = 2 }; root.SetActive(false); root.transform.SetParent(under, false);
            var rb = root.AddComponent<Rigidbody>(); rb.mass = 1280f; rb.interpolation = RigidbodyInterpolation.Interpolate; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var box = root.AddComponent<BoxCollider>(); box.center = new Vector3(0f, 0.72f, 0.05f); box.size = new Vector3(1.72f, 1.0f, 4.1f); box.sharedMaterial = pbox.sharedMaterial;
            var car = root.AddComponent<CarController>();
            GameObject Child(Transform p, string n) { var g = new GameObject(n); g.transform.SetParent(p, false); return g; }
            var body = Child(root.transform, "Body"); var bf = body.AddComponent<MeshFilter>(); var br = body.AddComponent<MeshRenderer>();
            var hubs = new Transform[4]; var spins = new Transform[4]; var holders = new Transform[4]; var wf = new MeshFilter[4]; var wr = new MeshRenderer[4];
            for (int w = 0; w < 4; w++)
            {
                bool left = w % 2 == 0;
                var hub = Child(root.transform, "Hub" + w); hub.transform.localPosition = new Vector3(left ? -0.73f : 0.73f, 0.31f, w < 2 ? 1.2125f : -1.2125f); hubs[w] = hub.transform;
                var wm = Child(hub.transform, "Wheel"); wm.transform.localRotation = Quaternion.Euler(0f, left ? 180f : 0f, 0f); holders[w] = wm.transform;
                var spin = Child(wm.transform, "Spin"); wf[w] = spin.AddComponent<MeshFilter>(); wr[w] = spin.AddComponent<MeshRenderer>(); spins[w] = spin.transform;
            }
            car.wheelHubs = hubs; car.wheelMeshes = spins;
            Transform blob = null;
            if (pb.blobShadow != null)
            {
                var b = Child(root.transform, "BlobShadow"); b.transform.localPosition = new Vector3(0f, 0.07f, 0f); b.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                var f0 = pb.blobShadow.GetComponent<MeshFilter>(); var r0 = pb.blobShadow.GetComponent<MeshRenderer>();
                if (f0 != null && r0 != null) { b.AddComponent<MeshFilter>().sharedMesh = f0.sharedMesh; b.AddComponent<MeshRenderer>().sharedMaterial = r0.sharedMaterial; }
                blob = b.transform;
            }
            var shell = root.AddComponent<CarBody>(); shell.car = car; shell.box = box; shell.bodyRoot = body.transform; shell.bodyFilter = bf; shell.bodyRenderer = br;
            shell.wheelHolders = holders; shell.wheelFilters = wf; shell.wheelRenderers = wr; shell.blobShadow = blob;
            shell.ApplySpec(spec);
            var lights = root.AddComponent<CarLights>(); lights.car = car; lights.box = box;
            var lean = root.AddComponent<CarBodyLean>(); lean.car = car; lean.body = shell; lean.bodyRoot = body.transform;
            var engine = root.AddComponent<EngineAudio>(); engine.car = car; engine.spatial = true; engine.masterVolume = 0.6f; engine.useOffTakes = false;
            var pt = player.GetComponent<TireAudio>(); var tires = root.AddComponent<TireAudio>(); tires.car = car; tires.skidClip = pt != null ? pt.skidClip : null; tires.spatial = true; tires.masterVolume = 0.5f;
            var pm = player.GetComponent<SkidMarks>(); var marks = root.AddComponent<SkidMarks>(); marks.car = car; marks.material = pm != null ? pm.material : null; marks.capacity = 160;
            var ps = player.GetComponent<TireSmoke>(); var smoke = root.AddComponent<TireSmoke>(); smoke.car = car; smoke.material = ps != null ? ps.material : null; smoke.capacity = 48; smoke.density = 0.8f;
            var crash = root.AddComponent<CollisionAudio>(); crash.spatial = true; crash.volumeScale = 0.75f;
            root.AddComponent<CollisionResponder>().cameraShake = false;
            root.AddComponent<AIDriver>().enabled = false;   // (what tells the game's other parts that this is not the player's car; it never drives here)
            // the player's own grip and no more: he races a car, not a helped one
            car.brakeStabDrift = 0f; car.countersteerAssist = 0.5f; car.allowReverse = false;
            var me = root.AddComponent<DragRival>(); me.car = car; me.site = site; me.player = player; me.shell = shell; me.box = box; me.spec = spec; me.lamps = lights; me.Driver();
            root.SetActive(true);
            car.ApplySpec(spec); engine.SetVoice(spec); engine.SetFamily(spec);
            return me;
        }

        /// <summary>WHO STANDS IN THE OTHER LANE: whoever is there. Drawn from the cars the game lines up around the player's, and only a hopeless pair is left out:
        /// the first of the draw that is within a fifth or so of him in power for its weight (about a second at the end of the track, either way). His counts as it
        /// stands there and not as its sheet says: against a worn engine (80 % of it) the very same car was 1.4 s ahead (12-30).</summary>
        public static CarSpec Pick(CarController player, int seed)
        {
            var mine = DragField.Mine(player);
            float hpkg = mine == null || mine.hp <= 0 || mine.kg <= 0 ? 0.2f : player.activeSpec == mine ? mine.HpAtStage(player.activeTune.power, player.turboKit) / Mathf.Max(1f, player.massKg) : mine.hp / (float)mine.kg;
            hpkg *= Mathf.Clamp(player.faultAccelMult, 0.4f, 1f); CarSpec best = null; float least = float.MaxValue;
            foreach (var s in DragField.Draw(player, 14, seed))
            {
                if (s == null || s.hp <= 0 || s.kg <= 0) continue; float than = s.hp / (float)s.kg / hpkg; if (than > PairLeast && than < PairMost) return s;
                float off = Mathf.Abs(Mathf.Log(than)); if (off < least) { least = off; best = s; }   // (nobody near him: the nearest)
            }
            return best;
        }
        const float PairLeast = 0.78f, PairMost = 1.22f;

        // ---- his ways through the place (s, t) -------------------------------------------------------------------------
        /// <summary>The back of the outermost row. (12-30: it was the front of it, two rows off and ahead of whoever drives up, so nobody ever stood beside the player: the
        /// owner's slide 11. From here he comes up beside him from behind. The rows of the line, and who comes to it, never cross his place.)</summary>
        public static readonly Vector2 WaitAt = new Vector2(-59.45f, -95f); public const float WaitYaw = 90f;
        static Vector2 P(float s, float t) => new Vector2(s, t);
        /// <summary>From his place into a lane.</summary>
        public static Vector2[] WayIn(int lane) => WayIn(WaitAt, lane);
        /// <summary>From where he is, in a row or on the way in, into a lane.</summary>
        public static Vector2[] WayIn(Vector2 q, int lane)
        {
            var w = Trunk(Row(q.x), out _);
            switch (lane)
            {
                case 0: w.AddRange(new[] { P(-37f, -24f), P(-31f, -16.5f), P(-24f, -13.95f), P(0f, -13.95f) }); break;
                case 1: w.AddRange(new[] { P(-38f, -22f), P(-34f, -10f), P(-26f, -4.68f), P(0f, -4.68f) }); break;
                case 2: w.AddRange(new[] { P(-39f, -20f), P(-37f, -7f), P(-32f, 2.2f), P(-24f, 4.68f), P(0f, 4.68f) }); break;
                default: w.AddRange(new[] { P(-39.5f, -18f), P(-39f, -3f), P(-36f, 7f), P(-29f, 13f), P(-21f, 13.95f), P(0f, 13.95f) }); break;
            }
            return From(q, w);
        }
        /// <summary>Down the track, off at the second exit, home by the return road of his side to the front of the line.</summary>
        public static Vector2[] WayHome(int lane)
        {
            var way = new List<Vector2>();
            if (lane < 2)
            {
                float t = DragSite.Lanes[lane];
                way.AddRange(new[] { P(-2f, t), P(700f, t), P(785f, lane == 1 ? -5f : -12.5f), P(806f, lane == 1 ? -8f : -11.8f), P(816f, lane == 1 ? -12f : -13f), P(821.5f, -16.5f), P(823.6f, -21f), P(823.2f, -27f), P(820f, -33f), P(813f, -37.5f), P(700f, -38f), P(438f, -38f), P(300f, -38f),
                    P(284f, -40.5f), P(273f, -49f), P(268.5f, -61f), P(268f, -75f), P(268f, -108f), P(259f, -119.5f), P(50f, -120.5f), P(14f, -110f),
                    P(-20f, -108f), P(-44f, -110f), P(-51.5f, -109.8f), P(-56.4f, -107.6f), P(-58.9f, -103.6f), P(-59.45f, -99.5f), WaitAt });   // (behind the ways of the line's own cars)
            }
            else
            {
                float t = DragSite.Lanes[lane];
                way.AddRange(new[] { P(-2f, t), P(700f, t), P(785f, lane == 2 ? 5f : 12.5f), P(806f, lane == 2 ? 8f : 11.8f), P(816f, lane == 2 ? 12f : 13f), P(821.5f, 16.5f), P(823.6f, 21f), P(823.2f, 27f), P(820f, 33f), P(813f, 37f), P(720f, 38f), P(680f, 41.3f), P(620f, 52f), P(582f, 57.5f), P(540f, 65f), P(500f, 72f), P(300f, 86f),
                    P(-90f, 92f), P(-105f, 85f), P(-108.5f, 70f), P(-108.5f, -95f), P(-104f, -110f), P(-92f, -117f), P(-78f, -117.5f), P(-68f, -115f), P(-62f, -109.5f), P(-59.8f, -103f), WaitAt });
            }
            return way.ToArray();
        }

        // ---- driving --------------------------------------------------------------------------------------------------
        Vector2[] way; float[] cum; float along, top, jobT, stuckT; double goAt = double.NaN, greenAt; float lag = 0.28f, aimReaction, revError; bool frontDrive, allDrive, burned;
        /// <summary>He may roll from the first beam into the second (the other lane has pre-staged, or is empty).</summary>
        public bool MayStage;
        public bool Waiting => job == Job.Wait;
        /// <summary>He is there for the player's run: at his place, beside him in the line, or on the way in behind him.</summary>
        public bool Ready => job <= Job.Behind;
        public bool InBeams => job == Job.Staged && car.OnMark;

        float Roll(float a, float b) => a + (b - a) * (float)dice.NextDouble();
        void Take(Vector2[] w) { way = w; along = 0f; cum = new float[w.Length]; for (int i = 1; i < w.Length; i++) cum[i] = cum[i - 1] + (w[i] - w[i - 1]).magnitude; }
        void Now(Job j) { job = j; jobT = 0f; stuckT = 0f; if (lamps != null) lamps.HeadsOff = j <= Job.Beside; }   // (who waits, waits on his parking lights)
        CarLights lamps;

        /// <summary>His turn: into this lane.</summary>
        public void Call(int into, Vector2? from = null)
        {
            lane = into; Take(WayIn(from ?? Here, into)); goAt = double.NaN; MayStage = held = burned = false; frontDrive = car.frontDriveShare > 0.999f; allDrive = !frontDrive && car.frontDriveShare > 0.001f;
            aimReaction = Mathf.Clamp(Mathf.Lerp(0.74f, 0.46f, skill) + Roll(-0.04f, 0.04f), 0.45f, 0.75f); WentAt = double.NaN; revError = Roll(-1f, 1f) * Mathf.Lerp(0.16f, 0.03f, skill);
            if (Roll(0f, 1f) < 0.04f) aimReaction = -Roll(0.02f, 0.12f);   // (now and then he jumps the start, and gets his red light)
            if (!float.IsNaN(ToolReaction)) aimReaction = ToolReaction;
            Now(Job.ToBox);
        }
        /// <summary>The tree is running: green at this moment (Time.fixedTime's clock).</summary>
        /// <remarks>(12-30, the owner: "the opponent launched before green". His reaction was aimed at 0.06 to 0.34 s and his car needs 0.28 s out of the beam, so he moved
        /// up to 0.2 s before the lamp. Now it is a person's, 0.45 to 0.75 s, and unless he really jumps the start nothing of him moves before green.)</remarks>
        public void Tree(double green) { greenAt = green; goAt = green + aimReaction - lag; if (aimReaction >= 0f) goAt = Math.Max(goAt, green + 0.05); }
        /// <summary>When his car was let go (the clock's time); NaN before.</summary>
        public double WentAt { get; private set; } = double.NaN;
        /// <summary>What his reaction came to: so long does this car take out of the beam, and the next start is aimed by it.</summary>
        public void Reacted(double reaction) { lag = Mathf.Clamp(Mathf.Lerp(lag, (float)(greenAt + reaction - WentAt), 0.7f), 0.1f, 0.7f); }
        /// <summary>Alone down the track (the player has left the lane): no race, home.</summary>
        public void Alone() { if (Ready || job >= Job.Race) return; if (car.OnMark) { car.GridRelease(); car.GridNoBurn = false; } Take(WayHome(lane)); top = Quick; Now(Job.Home); }
        /// <summary>Down the track without a race; slower when the weather has stopped the runs.</summary>
        static float Quick => DragRun.Active != null && DragRun.Active.shut != DragWeather.Shut.No ? 14f : 26f;

        // ---- far off: he stands there and nothing of him is worked out ----------------------------------------------
        Behaviour[] works; float stillT;
        public bool Resting { get; private set; }
        /// <summary>He has settled on his springs.</summary>
        public bool Still { get { if (Resting) return true; stillT = Waiting && car.Body != null && car.Body.linearVelocity.sqrMagnitude < 0.01f ? stillT + Time.deltaTime : 0f; return stillT > 2f; } }
        public void Rest(bool on)
        {
            if (Resting == on) return; Resting = on; stillT = 0f; var clock = DragPace.Begin();
            if (works == null) works = new Behaviour[] { car, GetComponent<EngineAudio>(), GetComponent<TireAudio>(), GetComponent<SkidMarks>(), GetComponent<TireSmoke>(), GetComponent<CarBodyLean>(), this };
            foreach (var w in works) if (w != null) w.enabled = !on; foreach (var a in GetComponentsInChildren<AudioSource>(true)) a.mute = on; if (car.Body != null) car.Body.isKinematic = on;
            DragPace.End(on ? "the car of the other lane at rest" : "the car of the other lane at work", clock);
        }

        /// <summary>Set down somewhere on his way, out of sight.</summary>
        public void Put(float s, float t, float yaw, int inLane)
        {
            Rest(false);
            car.GridRelease(); car.GridNoBurn = false; car.TeleportTo(Ground(site, s, t) + Vector3.up * 0.12f, Quaternion.LookRotation(Quaternion.Euler(0f, yaw, 0f) * site.Down));
            car.throttleInput = 0f; car.brakeInput = 1f; car.steerInput = 0f; car.handbrakeInput = true;
            rowsT = inLane < 0 && rowsT > 0f ? 0.01f : 0f; goneT = 0f; held = false; if (inLane < 0) Now(Job.Wait); else Call(inLane, P(s, t));
        }
        public static Vector3 Ground(DragSite site, float s, float t)
        {
            float y = DragTree.Foot(site, s, t); var p = site.World(s, t, y);
            return Physics.Raycast(p + Vector3.up * 4f, Vector3.down, out var hit, 12f, 1 << City.CityWorld.RoadLayer, QueryTriggerInteraction.Ignore) ? hit.point : p;
        }

        Vector2 At(float m)
        {
            int i = 1; while (i < way.Length - 1 && cum[i] < m) i++;
            return Vector2.LerpUnclamped(way[i - 1], way[i], Mathf.Clamp01((m - cum[i - 1]) / Mathf.Max(0.01f, cum[i] - cum[i - 1])));
        }
        /// <summary>The front axle, metres past the start beam.</summary>
        public static double FrontAxle(DragSite site, CarController c)
        {
            var b = c.Body; float z = c.wheelHubs != null && c.wheelHubs.Length > 1 && c.wheelHubs[0] != null ? c.wheelHubs[0].localPosition.z : c.wheelbase * 0.5f;
            var p = b.position + b.rotation * new Vector3(0f, 0f, z); return site.Strip(p.x, p.z).x;
        }
        public static float FrontRadius(CarController c) => c.wheelRadiusFront > 0.1f ? c.wheelRadiusFront : c.wheelRadius;

        void FixedUpdate()
        {
            if (car == null || site == null || car.Body == null || car.Body.isKinematic) return;
            float dt = Time.fixedDeltaTime; jobT += dt; var p = car.Body.position; var q = site.Strip(p.x, p.z); float v = car.forwardSpeed, x = (float)FrontAxle(site, car);
            car.steerInput = 0f; if (ToolStuck) { Pedals(0f, 0.6f, false); if (job <= Job.Behind) Look(q, dt); return; }
            switch (job)
            {
                case Job.Wait: Pedals(0f, 0.6f, true); Look(q, dt); return;
                case Job.Beside: Look(q, dt); if (job == Job.Beside) Level(q, v); return;
                case Job.Behind: Look(q, dt); if (job == Job.Behind) After(q, v); return;
                case Job.ToBox:
                {
                    // (12-30: the player stood on the line for 18 s until this one was there too. He had made no burnout; then this one makes none either)
                    bool rolls = allDrive || Late; Follow(q, v, q.y < -66f || Late ? 9f : 7f, (rolls ? -0.29f : -13f) - x); Clear(q, v);
                    if (rolls ? x > -13f : x > -13.4f && v < 0.4f || jobT > 60f) Now(rolls ? Job.ToBeam : Job.Burn);
                    return;
                }
                case Job.Burn:
                    burned = true; car.GridHold(); Pedals(1f, frontDrive ? 0f : 0.6f, frontDrive);
                    if (car.GridBurnSeconds > Mathf.Lerp(1.4f, 2.4f, skill) || jobT > 5f) { car.GridRelease(); Pedals(0f, 0.5f, false); Now(Job.ToBeam); }
                    return;
                case Job.ToBeam:
                    if (burned && jobT < 0.6f) { Pedals(0f, 0.6f, false); return; }
                {
                    bool through = MayStage && Late;   // (the player stands on the line already: into both beams in one roll)
                    Follow(q, v, Late ? 7f : 3f, (through ? -0.06f : -0.29f) - x); Clear(q, v);
                    if (through ? OnLine(x, v) : x > -0.32f && v < 0.12f) { if (through) Line(); else Now(Job.PreStaged); }
                    return;
                }
                case Job.PreStaged:
                    Pedals(0f, 0.6f, false);
                    if (MayStage && jobT > (Late ? 0.3f : 0.8f)) Now(Job.ToStage);
                    return;
                case Job.ToStage:
                    Follow(q, v, 0.8f, -0.06f - x);
                    if (OnLine(x, v)) Line();
                    return;
                case Job.Staged:
                {
                    car.GridMarkStep();
                    if (!double.IsNaN(goAt) && Time.fixedTimeAsDouble >= goAt) { WentAt = Time.fixedTimeAsDouble; car.GridNoBurn = false; car.GridGo(); Pedals(1f, 0f, false); Take(WayHome(lane)); Now(Job.Race); return; }
                    float best = car.LaunchKnown ? car.LaunchBest : Mathf.Lerp(car.idleRPM, car.redlineRPM, 0.55f);
                    float want = jobT < 1.2f ? car.idleRPM : ToolRevs > 0f ? ToolRevs : Mathf.Clamp(best + revError * car.redlineRPM, 0.25f * car.redlineRPM, car.revLimitRPM - 80f);
                    Pedals(want <= car.idleRPM + 1f ? 0f : LaunchGrid.GasFor(want, car.currentRPM), 0.6f, false);
                    return;
                }
                case Job.Race:
                    Follow(q, v, 999f, 999f);
                    if (v > 5f)   // (the tail steps out: he breathes the pedal, as anybody would)
                    {
                        var vel = car.Body.linearVelocity; float slide = Mathf.Abs(Mathf.Atan2(Vector3.Dot(vel, car.transform.right), Mathf.Max(1f, v))) * Mathf.Rad2Deg;
                        if (slide > 5f) car.throttleInput = Mathf.Clamp(1f - (slide - 5f) / 10f, 0.15f, 1f);
                    }
                    if (x > DragSite.QuarterMile + 6f) { top = 14f; Now(Job.Shutdown); }
                    Stuck(v, dt); return;
                case Job.Shutdown:
                case Job.Home:
                {
                    if (Held(q)) return; float left = cum[cum.Length - 1] - along;
                    float cruise = job == Job.Home ? top : q.x < 620f ? 38f : 12f;
                    Follow(q, v, cruise, left); Clear(q, v); Stuck(v, dt);
                    if (job == Job.Shutdown && Mathf.Abs(q.y) > 30f) { top = 12f; Now(Job.Home); }
                    if (job == Job.Home && q.x > 0f && q.x < DragSite.QuarterMile && Mathf.Abs(q.y) < 18f) top = Quick; else if (job == Job.Home) top = 12f;
                    if (left < 0.8f && v < 0.4f) { Now(Job.Wait); }
                    return;
                }
            }
        }
        static bool OnLine(float x, float v) => x > -0.09f && v < 0.25f || x > -0.02f;
        void Line() { car.GridHold(); car.GridNoBurn = true; Now(Job.Staged); Pedals(0f, 0.6f, false); }
        void Pedals(float gas, float brake, bool lever) { car.throttleInput = gas; car.brakeInput = brake; car.handbrakeInput = lever; }

        /// <summary>Chase a point ahead on the way; come to a stop in "left" metres.</summary>
        void Follow(Vector2 q, float v, float cruise, float left)
        {
            float len = cum[cum.Length - 1], best = float.MaxValue, bm = along;
            for (float m = along; m < Mathf.Min(len, along + 25f); m += 0.5f) { float e = (At(m) - q).sqrMagnitude; if (e < best) { best = e; bm = m; } }
            // (and the very end of the way: the steps of half a metre stopped short of it, and a car that is always a foot from its place rolls past it at walking pace and never stands)
            if (len - along < 25f && (At(len) - q).sqrMagnitude < best) bm = len;
            along = bm;
            var aim = At(Mathf.Min(len, along + Mathf.Clamp(0.55f * v, 4.5f, 40f))) - q; var f = car.transform.forward; var fs = new Vector2(Vector3.Dot(f, site.Down), Vector3.Dot(f, site.Right));
            if (len - along > 1.5f || aim.magnitude > 2f)
            {
                float turn = Mathf.Atan2(fs.x * aim.y - fs.y * aim.x, Vector2.Dot(fs, aim)), wheel = Mathf.Atan(2f * car.wheelbase * Mathf.Sin(turn) / Mathf.Max(3f, aim.magnitude)) * Mathf.Rad2Deg;
                car.steerInput = Mathf.Clamp(wheel / 26f, -1f, 1f);
            }
            float want = cruise;
            if (cruise < 100f)
            {
                for (float a = 3f; a < 28f; a += 3f)   // (a bend ahead: 4.5 m/s2 through it, braking at 3 for it)
                {
                    Vector2 u = At(along + a) - At(along + a - 3f), w = At(along + a + 3f) - At(along + a); if (u.sqrMagnitude < 0.1f || w.sqrMagnitude < 0.1f) continue;
                    float bend = Vector2.Angle(u, w) * Mathf.Deg2Rad; if (bend < 0.05f) continue;
                    want = Mathf.Min(want, Mathf.Sqrt(4.5f * 6f / bend * 0.5f + 2f * 3f * Mathf.Max(0f, a - 4f)));
                }
                want = Mathf.Min(want, Creep(left));
            }
            wanted = want; Hold(want, v);
        }
        float wanted;
        void Hold(float want, float v)
        {
            if (want <= 0.02f) { Pedals(0f, 0.6f, false); return; }
            if (v > want + 0.12f + 0.04f * want) Pedals(0f, Mathf.Clamp(0.05f + (v - want) * 0.2f, 0f, 0.8f), false);
            else Pedals(want > 100f ? 1f : Mathf.Clamp01((want - v) * 0.3f + 0.06f), 0f, false);
        }
        /// <summary>How fast to roll with so many metres to go to a stop.</summary>
        public static float Creep(float left) => left <= 0.01f ? 0f : Mathf.Min(Mathf.Sqrt(2f * 1.6f * left), 0.10f + 1.3f * left);

        /// <summary>The player's car in the way: he waits.</summary>
        void Clear(Vector2 q, float v)
        {
            if (player == null) return; var o = player.transform.position; var d = site.Strip(o.x, o.z) - q; var f = car.transform.forward; var fs = new Vector2(Vector3.Dot(f, site.Down), Vector3.Dot(f, site.Right));
            float ahead = Vector2.Dot(d, fs), aside = Mathf.Abs(fs.x * d.y - fs.y * d.x); float gap = Mathf.Min(DragLine.InFront(q, fs, 2.3f), OnMyWay(8f + v * v / 6f)) - 1.5f; if (HomeLeft > 19f && lane < 2 && DragLine.Crosses) gap = Mathf.Min(gap, HomeLeft - 19f); if (ahead > 0f && aside < 2.1f) gap = Mathf.Min(gap, ahead - 4.6f - 1.5f); if (gap > 2f + v * v / 6f) return;
            Hold(Mathf.Min(wanted, Creep(gap)), v);
        }
        /// <summary>The nearest car that goes home on his own road, metres between the bumpers: straight ahead he would lose it in every tight bend.</summary>
        float OnMyWay(float reach)
        {
            var l = DragLine.Active; if (l == null || l.Asleep || job != Job.Home || cum == null) return 1e9f; float len = cum[cum.Length - 1];
            for (float a = 3f; a < reach && along + a < len; a += 1.5f)
            {
                var p = At(along + a); foreach (var d in l.Cars) if (d.step == DragLine.Step.Home) foreach (var c in d.car) if ((c.Here - p).sqrMagnitude < 1.8f * 1.8f) return a - 2.3f - c.halfL;
            }
            return 1e9f;
        }
        /// <summary>Metres to his place at the front of the line while he is on his way home, else -1.</summary>
        internal float HomeLeft => job == Job.Home && cum != null && gameObject.activeSelf ? cum[cum.Length - 1] - along : -1f;
        /// <summary>Hung up somewhere: out of sight he is set back to the front of the line.</summary>
        void Stuck(float v, float dt)
        {
            stuckT = v < 0.4f ? stuckT + dt : 0f; if (stuckT < 12f || player == null || (player.transform.position - car.transform.position).sqrMagnitude < 150f * 150f) return;
            Put(WaitAt.x, WaitAt.y, WaitYaw, -1);
        }
        /// <summary>The player waits for him and looks elsewhere: the last piece of the way home at once.</summary>
        public void Hurry(Vector3 eye, Vector3 looks)
        {
            const float To = 64f; if (job != Job.Home || cum == null) return; float len = cum[cum.Length - 1]; if (len - along < To + 150f) return;
            var a = At(len - To); var b = At(len - To + 2f); var at = Ground(site, a.x, a.y); var dir = site.World(b.x, b.y, 0f) - site.World(a.x, a.y, 0f); var p = car.transform.position;
            if ((p - eye).sqrMagnitude < 150f * 150f || Vector3.Dot(p - eye, looks) > 0f && (p - eye).sqrMagnitude < 700f * 700f || Vector3.Dot(at - eye, looks) > -4f || (at - eye).sqrMagnitude < 14f * 14f) return;
            car.TeleportTo(at + Vector3.up * 0.12f, Quaternion.LookRotation(dir)); along = len - To;
        }
        /// <summary>For the tools: on his way home from this lane, so many metres before its end.</summary>
        public void ToolHome(int from, float left)
        {
            car.GridRelease(); car.GridNoBurn = false; lane = from; Take(WayHome(from)); along = Mathf.Max(0f, cum[cum.Length - 1] - left); var a = At(along); var b = At(along + 2f);
            car.TeleportTo(Ground(site, a.x, a.y) + Vector3.up * 0.12f, Quaternion.LookRotation(site.World(b.x, b.y, 0f) - site.World(a.x, a.y, 0f))); top = 12f; Now(Job.Home);
        }
        /// <summary>A measuring run: his revs at the start, and his reaction (below 0 = a jump start).</summary>
        [NonSerialized] public float ToolRevs, ToolReaction = float.NaN;
        /// <summary>He is not going to finish this one.</summary>
        public bool Stopped => job == Job.Race && stuckT > 5f;

        /// <summary>Another car for him (behind a black screen).</summary>
        public void Wear(CarSpec s)
        {
            if (s == null || s == spec) return; spec = s; Driver(); car.GridRelease();
            shell.ApplySpec(s); car.ApplySpec(s); GetComponent<CollisionResponder>()?.StartOverForNewCar();
            var e = GetComponent<EngineAudio>(); if (e != null) { e.SetVoice(s); e.SetFamily(s); }
        }
    }
}
