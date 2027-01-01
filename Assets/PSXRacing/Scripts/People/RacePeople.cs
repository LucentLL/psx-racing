using System.Collections.Generic;
using PSXRacing.LifeSim;
using UnityEngine;

namespace PSXRacing.People
{
    /// <summary>
    /// THE PEOPLE OF A RACE (owner, 2026-12-31, slides 21 to 23: "Now that we have character models, there should be race starters/flaggers", "And
    /// celebration at the finish line", "All checkpoints that are recorded must either have a character standing there to record ..."). A street race:
    /// somebody stands ahead of the first two cars with the arms out, puts them up at 3, runs to the roadside and drops them at GO; friends wait at the
    /// finish. A sanctioned race: one with a flag, behind the barrier. And at every place the replay is filmed from, somebody with a camcorder.
    /// All of it follows the race's clock (RaceReplay.SceneTime), so the replay has the same people doing the same things. None of them is solid and
    /// none stands on the road once cars move: who sees a car come at him steps aside (<see cref="Guest.Mind"/>).
    /// </summary>
    public sealed partial class PeopleLife
    {
        /// <summary>LAB row "racepeople": starter, finish line, flagger. The camera people have their own (FilmSpots.On).</summary>
        public static bool AtRaces { get; set; } = System.Environment.GetEnvironmentVariable("PSX_RACEPEOPLE") is string v ? v == "1" : PlatformProfile.PC;

        /// <summary>One of them.</summary>
        public sealed class Guest
        {
            public Person p; public GameObject holds; public Vector3 home; public Quaternion facing; public int idle, joy; public float late;
            Vector3 off, way; float fleeUntil; bool away;
            /// <summary>A car that will pass closer than this within the next second makes him step aside, at a run.</summary>
            const float NearM = 1.9f, AheadS = 1.1f, FleeMS = 5.5f;

            public bool Minding => away;
            /// <summary>
            /// OUT OF THE WAY OF A CAR (owner, 2026-12-31, PC152 slide 14: "Running animation looks very cartoonish to avoid cars"; LAB "peoplemove"): he sees it come and looks at it; if
            /// it will come close he takes one or two quick steps back, his eyes on it; if that is not enough he turns and jogs off to the side. When it is gone he walks back.
            /// </summary>
            const float LookS = 2.2f, StepS = 1.3f, RoomM = 2.3f, BackMS = 2.0f, JogMS = 3.3f, HomeMS = 1.15f; Vector3 goal, seenAt; float pace, clearAt; bool homing;
            bool Steps(List<(Vector3 at, Vector3 v)> cars, float dt)
            {
                Vector3 me = home + off; float now = Time.time, soon = 99f, need = 0f; Vector3 toSide = Vector3.zero, from = Vector3.zero; bool danger = false;
                foreach (var (at, v) in cars)
                {
                    Vector3 d = me - at; d.y = 0f; if (d.sqrMagnitude > 90f * 90f || v.sqrMagnitude < 9f) continue; Vector3 w = v; w.y = 0f; float s = w.magnitude; w /= s;
                    float on = Mathf.Clamp(Vector3.Dot(d, w), 0f, s * LookS + 3f); Vector3 side = d - w * on; float miss = side.magnitude; if (miss > RoomM) continue; float t = Mathf.Max(0f, on - 2.4f) / s;
                    if (t > StepS) { p.Glance(at + Vector3.up * 0.8f, 0.7f); continue; }
                    var r = Vector3.Cross(Vector3.up, w); var go = Vector3.Dot(side, r) >= 0f ? r : -r; if (t < soon) { soon = t; toSide = go; need = RoomM - miss + 0.35f; from = at; danger = true; }
                }
                if (danger)
                {
                    clearAt = now + 1.4f; homing = false; seenAt = from; Vector3 to = me + toSide * need; float speed = Mathf.Clamp(need / Mathf.Max(0.25f, soon - 0.15f), BackMS, JogMS); if (!away || (to - goal).sqrMagnitude > 0.09f) goal = to; pace = away ? Mathf.Max(pace, speed) : speed;
                    if (!away) { away = true; p.Follow(null); if (idle != PeopleKit.Film) p.Act(PeopleKit.Stand); }
                }
                if (!away) return false; p.Glance(seenAt + Vector3.up * 0.8f, 0.5f);
                if (now > clearAt && !homing) { homing = true; goal = home; pace = HomeMS; }
                Vector3 left = goal - me; left.y = 0f; float far = left.magnitude;
                if (far > 0.03f && dt > 0f)
                {
                    Vector3 dir = left / far, next = me + dir * Mathf.Min(far, pace * dt); bool walk = homing || pace > 2.6f || need > 1.6f;
                    if (Under(next, me.y, out float y) && Mathf.Abs(y - me.y) < 0.5f && !Physics.Raycast(me + Vector3.up * 0.8f, dir, 0.45f, ~((1 << 2) | (1 << LayerMask.NameToLayer("Foliage"))), QueryTriggerInteraction.Ignore)) { next.y = y; off = next - home; } else goal = me;
                    var look = walk ? Quaternion.LookRotation(dir) : facing; p.transform.SetPositionAndRotation(home + off, Quaternion.RotateTowards(p.transform.rotation, look, (walk ? 420f : 160f) * dt)); return true;
                }
                if (homing) { p.transform.rotation = Quaternion.RotateTowards(p.transform.rotation, facing, 200f * dt); if (Quaternion.Angle(p.transform.rotation, facing) > 2f) return true; away = homing = false; off = Vector3.zero; pace = 0f; p.transform.position = home; p.Act(idle); return false; }
                return true;
            }
            /// <summary>He watches the cars: out of the way of one that leaves the road. True while he moves.</summary>
            public bool Mind(List<(Vector3 at, Vector3 v)> cars, float dt)
            {
                if (Smooth) return Steps(cars, dt);
                Vector3 me = home + off; float now = Time.time;
                foreach (var (at, v) in cars)
                {
                    Vector3 d = me - at; d.y = 0f; if (d.sqrMagnitude > 45f * 45f || v.sqrMagnitude < 9f) continue; Vector3 w = v; w.y = 0f; float s = w.magnitude; w /= s;
                    // (the nose is 2.2 m ahead of the middle: he goes by the nearest point of the way it will drive)
                    float on = Mathf.Clamp(Vector3.Dot(d, w), 0f, s * AheadS + 3f); Vector3 side = d - w * on; if (side.sqrMagnitude > NearM * NearM) continue;
                    var r = Vector3.Cross(Vector3.up, w); way = (Vector3.Dot(side, r) >= 0f ? r : -r) + w * 0.25f; way.Normalize(); fleeUntil = now + 0.45f;
                }
                if (now < fleeUntil && dt > 0f)
                {
                    Vector3 next = me + way * FleeMS * dt; if (Under(next, me.y, out float y) && !Physics.Raycast(me + Vector3.up * 0.8f, way, 0.5f, ~((1 << 2) | (1 << LayerMask.NameToLayer("Foliage"))), QueryTriggerInteraction.Ignore)) { next.y = y; off = next - home; }
                    if (!away) { away = true; p.Follow(null); p.Pace(FleeMS / RunMS); p.Act(PeopleKit.Run); }
                    p.transform.SetPositionAndRotation(home + off, Quaternion.Slerp(p.transform.rotation, Quaternion.LookRotation(way), 14f * dt)); return true;
                }
                if (away) { away = false; p.Pace(1f); p.Act(idle); p.transform.rotation = facing; }
                return false;
            }
        }
        /// <summary>The run's own speed over the ground at its own pace (moves.py: 0.66 m a step in 0.25 s).</summary>
        const float RunMS = 2.6f;

        /// <summary>The ground he walks on: road, sidewalk or grass, never a car.</summary>
        static bool Under(Vector3 at, float near, out float y)
        {
            y = near; if (!Physics.Raycast(new Vector3(at.x, near + 1.6f, at.z), Vector3.down, out var hit, 4f, ~((1 << 2) | (1 << 4) | (1 << LayerMask.NameToLayer("Foliage"))), QueryTriggerInteraction.Ignore) || hit.rigidbody != null) return false;
            y = hit.point.y; return true;
        }

        // ---- the scene ---------------------------------------------------------------------------------------------------------------------
        GameObject raceRoot; RaceManager raceOf; Guest starter; List<Guest> crowd; Guest flagger; bool startLaid, finishLaid; double goAt = double.MaxValue; float cheerUntil; int raceSeed;
        Vector3 mark, aside; Quaternion markFace, asideFace; float runS;
        readonly List<(Vector3 at, Vector3 v)> cars = new List<(Vector3, Vector3)>(); readonly Dictionary<CarController, (Vector3 at, double t, Vector3 v)> track = new Dictionary<CarController, (Vector3, double, Vector3)>();
        PeopleKit.Coming fetching; static Material raceLike; Material raceShade;

        
        public static Guest TheStarter => me?.starter; public static Guest TheFlagger => me?.flagger; public static List<Guest> TheCrowd => me?.crowd;

        void RaceForget()
        {
            if (raceRoot != null) Destroy(raceRoot); raceRoot = null; raceOf = null; starter = flagger = null; crowd = null; startLaid = finishLaid = false; finding = null; goAt = double.MaxValue; cheerUntil = 0f; track.Clear();
            fetching?.Leave(); fetching = null; foreach (var f in film.Values) if (f.car != null) Destroy(f.car); film.Clear(); filmCars = 0; if (raceLike != null) Destroy(raceLike); raceLike = null; raceShade = null;
        }

        /// <summary>He is loaded, or he is asked for now (one at a time, so that no frame has two to take in).</summary>
        internal bool Fetch(int id) { if (PeopleKit.Has(id)) return true; if (fetching == null) fetching = new PeopleKit.Coming(id); if (fetching.Step(false)) fetching = null; return PeopleKit.Has(id); }

        static bool Sanctioned => EventClosures.SanctionedEventRunning();
        static bool IsRace(RaceManager rm) => !RaceHandoff.FreeRoam && !RaceHandoff.Delivery && !RaceHandoff.TestDrive && !RaceHandoff.Solo && !RaceHandoff.RecordRun && rm.allCars.Count > 1 && !TapePlayback.Active;
        static bool Dry => !WeatherFx.Raining && !WeatherFx.Snowing;
        /// <summary>The race's points are known once the grid is recorded (RacePlan.For keeps the first answer).</summary>
        static RacePlan PlanOf(RaceManager rm) { var rp = RaceReplay.Instance; return rp == null || rp.TrackCount == 0 || rp.FrameCount < 2 ? null : RacePlan.For(rm, rp); }

        void RaceTick()
        {
            var rm = RaceManager.Instance; if (rm == null || !AtRaces && !FilmSpots.On || rm.path != null && rm.path.drag || !PeopleKit.Ready) { if (raceRoot != null) RaceForget(); return; }
            if (raceOf != rm) { RaceForget(); raceOf = rm; raceSeed = (RaceHandoff.CalendarDay * 31 + RaceHandoff.TrackIndex * 7) & 0xffff; }
            if (raceRoot == null) raceRoot = new GameObject("People at the race");
            if (raceLike == null) { var sh = Shader.Find("PSX/Lit"); if (sh == null) return; raceLike = new Material(sh) { name = "Race people", hideFlags = HideFlags.DontSave }; }
            if (raceShade == null) raceShade = Shade();
            var cam = Camera.main; if (cam == null) return; Vector3 eye = cam.transform.position; double t = RaceReplay.SceneTime; float dt = Time.deltaTime;

            // where the cars are and where they go (a replay moves them by hand: their own speed says nothing)
            cars.Clear();
            foreach (var c in rm.allCars)
            {
                if (c == null || !c.isActiveAndEnabled) continue; Vector3 at = c.transform.position, v = Vector3.zero;
                if (track.TryGetValue(c, out var was)) { v = was.v; double d = t - was.t; if (d > 0.04) { v = (at - was.at) / (float)d; if (v.sqrMagnitude > 130f * 130f) v = Vector3.zero; track[c] = (at, t, v); } else if (d < 0) track[c] = (at, t, Vector3.zero); }
                else track[c] = (at, t, Vector3.zero);
                cars.Add((at, v));
            }
            if (RaceHandoff.MeetRace && rm.State == RaceManager.RaceState.Finished && rm.playerCar != null && rm.GetPosition(rm.playerCar) == 1) meetWon = RaceHandoff.CalendarDay;
            if (!RaceReplay.Playing) { if (rm.State == RaceManager.RaceState.Countdown) goAt = double.MaxValue; else if (goAt == double.MaxValue) goAt = t; }

            if (AtRaces && IsRace(rm))
            {
                if (!startLaid && !rm.RollingStart && rm.State == RaceManager.RaceState.Countdown) LayStart(rm);
                if (!finishLaid) LayFinish(rm, eye);
                // (before GO the count says how long it is; afterward, and in a replay, the clock)
                float s = !RaceReplay.Playing && rm.State == RaceManager.RaceState.Countdown ? -Mathf.Max(0f, rm.CountdownRemaining - 1f) - (LaunchGrid.Staging ? 1f : 0f) : goAt == double.MaxValue ? 99f : (float)(t - goAt);
                if (starter != null) Signal(s, dt); if (flagger != null) Flag(rm, s, dt); if (crowd != null) Cheer(dt);
            }
            FilmTick(rm, eye, dt);
        }

        /// <summary>One piece of what a person needs before he is put somewhere, one a frame (his shape for the sun's map, a loop at a time); true when all is there.</summary>
        static bool Made(int id, int kind, int joy)
        {
            var f = PeopleKit.Load(id); if (f == null) return true;
            for (int i = 0; i < 3; i++) { int l = f.LoopOf(i == 0 ? PeopleKit.Run : i == 1 ? joy : kind); if (l >= 0 && !f.HasShadow(l)) { f.Shadow(l); return false; } }
            return true;
        }

        Guest Come(int id, int kind, Vector3 at, Quaternion facing, string role)
        {
            var f = PeopleKit.Load(id); var p = Person.Put(raceRoot.transform, f, kind, at, facing, raceLike, raceShade, raceSeed + id, role); if (p == null) return null;
            foreach (int next in new[] { PeopleKit.Run, kind == PeopleKit.Signal ? PeopleKit.Stand : PeopleKit.Cheer }) { int l = f.LoopOf(next); if (l >= 0) f.Shadow(l); }   // (made now, not in the middle of the race)
            p.BesideRoad(); return new Guest { p = p, home = at, facing = facing, idle = kind, joy = PeopleKit.Cheer };
        }

        // ---- the start ---------------------------------------------------------------------------------------------------------------------
        /// <summary>Where the runner stands ahead of the first cars' noses (their middles are 2.2 m behind them).</summary>
        const float AheadM = 4.7f, SafeBefore = 0.8f;
        /// <summary>He jogs to the roadside, he does not run for his life: he stands no farther in than that takes him (PC152: 12 mph over the whole road, like a cartoon).</summary>
        /// <summary>The one switch: true = he walks off the road briskly (and stands nearer to its edge before that), false = he jogs.</summary>
        static readonly bool StarterWalks = System.Environment.GetEnvironmentVariable("PSX_STARTERWALKS") == "1";
        static float RunFastMS => Smooth ? StarterWalks ? 1.6f : 2.6f : 5.2f; static float RunLongS => Smooth ? StarterWalks ? 2.15f : 1.75f : 1.65f;

        void LayStart(RaceManager rm)
        {
            int who = PeopleCast.Shuffled(PeopleCast.Starters, raceSeed)[0]; if (!Fetch(Sanctioned ? PeopleCast.Flagger : who)) return;
            if (cars.Count < 2 || RaceManager.HoldCountdown != null && RaceManager.HoldCountdown()) return; startLaid = true;   // (the city is still coming: its ground is not there to stand on)
            var lead = rm.allCars.Find(c => c != null && c.isActiveAndEnabled); if (lead == null) return; Vector3 h = lead.transform.forward; h.y = 0f; h.Normalize(); Vector3 r = Vector3.Cross(Vector3.up, h);
            float front = float.MinValue; Vector3 o = lead.transform.position; foreach (var c in cars) front = Mathf.Max(front, Vector3.Dot(c.at - o, h));
            var row = cars.FindAll(c => Vector3.Dot(c.at - o, h) > front - 4f); row.Sort((a, b) => Vector3.Dot(a.at - o, r).CompareTo(Vector3.Dot(b.at - o, r)));
            Vector3 mid = row.Count > 1 ? (row[0].at + row[1].at) * 0.5f : row[0].at; mid += h * (front - Vector3.Dot(mid - o, h));
            float half = rm.path != null ? Mathf.Max(rm.path.HalfAt(rm.path.NearestIndex(mid), 1f), rm.path.HalfAt(rm.path.NearestIndex(mid), -1f)) : 5f;
            Vector3 centre = rm.path != null ? rm.path.GetPoint(rm.path.NearestIndex(mid)) : mid; centre += h * Vector3.Dot(mid - centre, h);
            if (Sanctioned) { LayFlagger(centre, h, r, half); return; }

            // the roadside he will be at when they go: the nearer side first, ground to stand on, nothing between
            mark = mid + h * AheadM; if (row.Count < 2) mark += r * (Vector3.Dot(centre - mid, r) >= 0f ? -2.6f : 2.6f); if (!Under(mark, mid.y, out float my)) return; mark.y = my;
            bool found = false; float best = float.MaxValue;
            for (int k = 0; k < 2; k++)
                foreach (float along in new[] { 1.5f, 4f, -1f, 7f }) foreach (float lat in new[] { 1.6f, 2.4f, 3.4f, 4.6f })
                {
                    float side = k == 0 ? 1f : -1f; Vector3 at = centre + r * side * (half + lat) + h * (AheadM + along); if (!RacePlan.Stand(at, mid.y, r * side, false, out var e)) continue; at.y = e.y - RacePlan.EyeM;
                    float far = (at - mark).magnitude; if (far >= best || far > 13f || Mathf.Abs(at.y - mark.y) > 0.7f || Physics.Linecast(mark + Vector3.up * 0.7f, at + Vector3.up * 0.7f, ~((1 << 2) | (1 << LayerMask.NameToLayer("Foliage"))), QueryTriggerInteraction.Ignore)) continue;
                    best = far; aside = at; found = true; asideFace = Quaternion.LookRotation(-r * side * 0.6f - h);
                }
            if (!found) { Debug.Log("[People] no roadside within reach of this start: no starter"); return; }
            // (a wide road: he stands ahead of the outer car, as far in as he can come back from in time)
            if (best > RunFastMS * RunLongS) { mark = aside + (mark - aside) * (RunFastMS * RunLongS / best); if (Under(mark, mid.y, out my)) mark.y = my; best = RunFastMS * RunLongS; }
            markFace = Quaternion.LookRotation(-h); runS = Mathf.Clamp(best / RunFastMS, 0.4f, RunLongS);
            starter = Come(who, PeopleKit.Signal, mark, markFace, "starter"); if (starter == null) return; starter.idle = PeopleKit.Stand; starter.p.Act(PeopleKit.Signal, 0f); signFrom = Time.time; armsUp = false;
            Debug.Log($"[People] starter {who} between {row.Count} cars, {best:0.0} m from the roadside");
        }

        float signFrom; bool armsUp;
        /// <summary>TOOLS: how far into his pointing the starter is, s (1.15 to 1.7 the one side, 2.35 to 2.9 the other).</summary>
        /// <summary>TOOLS: where at the roadside he stands when they go.</summary>
        public static Vector3 Roadside => me == null ? Vector3.zero : me.aside;
        public static float Pointing => me == null ? 0f : Mathf.Repeat(Time.time - me.signFrom, 5.2f);
        /// <summary><paramref name="s"/>: seconds to GO (below 0) or since. The same for a race and for its replay.</summary>
        void Signal(float s, float dt)
        {
            float off = -SafeBefore, leave = off - runS; var p = starter.p;
            if (s > 2.5f) { if (starter.Mind(cars, dt)) return; }
            if (s < leave) { PutAt(p, mark, markFace); 
                // while the grid gets ready: he points at the car on one side, then at the other, and waits; at 3 both arms go up, by the front (12-31: never straight out to the sides)
                bool up = s >= -2.99f; if (!up) { float c = Mathf.Repeat(Time.time - signFrom, 5.2f) - 0.5f; p.Act(PeopleKit.Signal, Mathf.Clamp(c * 0.62f, 0f, 1.88f)); } else p.Act(PeopleKit.Signal, 1.9f + Mathf.Clamp01((s + 2.99f) / 0.45f) * 0.75f, !armsUp); armsUp = up;
            }
            else if (s < off) { float k = (s - leave) / runS; if (Smooth && !StarterWalks) k = Mathf.Lerp(k, k * k * (3f - 2f * k), 0.45f); var at = Vector3.Lerp(mark, aside, k); if (Under(at, Mathf.Lerp(mark.y, aside.y, k), out float y)) at.y = y; p.Pace((aside - mark).magnitude / runS / RunMS); PutAt(p, at, Quaternion.LookRotation(Flat(aside - mark))); p.Act(Smooth ? PeopleKit.Stand : PeopleKit.Run); if (Smooth) p.Pace(1f); }
            else if (s < 0f) { p.Pace(1f); PutAt(p, aside, asideFace); p.Act(PeopleKit.Signal, Mathf.Lerp(1.9f, 2.7f, Mathf.Clamp01((s - off) / 0.4f))); }                 // both up at the roadside
            else if (s < 0.9f) { PutAt(p, aside, asideFace); p.Act(PeopleKit.Signal, 3f + s); }                                                                            // GO: down
            else { if (!starter.Minding) starter.home = aside; starter.facing = asideFace; if (s < 6f) p.Act(PeopleKit.Cheer); else p.Act(PeopleKit.Stand); }
        }
        static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-6f ? v : Vector3.forward; }
        static void PutAt(Person p, Vector3 at, Quaternion facing) { p.transform.SetPositionAndRotation(at, Quaternion.RotateTowards(p.transform.rotation, facing, Time.deltaTime > 0f ? 720f * Time.deltaTime : 180f)); p.Sunward(ToSun()); }

        /// <summary>A closed road: he stands behind the barrier (or the wall) at the line, never on the race's side of it.</summary>
        const float OffPavedM = 0.75f;   // his feet are at least two feet and a half off any pavement
        /// <summary>Ground under both feet and a step around them: not the top of a rail, a wall or a rock (what is only there to be hit is on "Solid"), and no drop.</summary>
        static bool Footing(Vector3 at)
        {
            int mask = ~((1 << 2) | (1 << 4) | (1 << LayerMask.NameToLayer("Foliage"))), wall = LayerMask.NameToLayer("Solid");
            for (int k = 0; k < 9; k++)
            {
                Vector3 q = at + (k == 0 ? Vector3.zero : Quaternion.Euler(0f, k * 45f, 0f) * new Vector3(0f, 0f, 0.3f));
                if (!Physics.Raycast(q + Vector3.up * 0.9f, Vector3.down, out var hit, 1.6f, mask, QueryTriggerInteraction.Ignore) || hit.rigidbody != null || hit.collider.gameObject.layer == wall || Mathf.Abs(hit.point.y - at.y) > 0.22f) return false;
            }
            return true;
        }
        /// <summary>From where the game looks at his car on the grid: that spot is in the picture and nothing solid is before it (a rock at a bend, a wall; cars do not count).</summary>
        bool InHisSight(Vector3 at)
        {
            var c = raceOf != null ? raceOf.playerCar : null; if (c == null) return true; Vector3 f = c.transform.forward; f.y = 0f; f.Normalize();
            foreach (float up in new[] { 1.5f, 0.9f })
            {
                Vector3 e = c.transform.position - f * 4.5f + Vector3.up * 1.9f, d = at + Vector3.up * up - e; if (Vector3.Angle(f, new Vector3(d.x, 0f, d.z)) > 34f) return false;
                foreach (var hit in Physics.RaycastAll(e, d.normalized, d.magnitude - 0.4f, ~((1 << 2) | (1 << 4) | (1 << LayerMask.NameToLayer("Foliage"))), QueryTriggerInteraction.Ignore)) if (hit.rigidbody == null) return false;
            }
            return true;
        }
        void LayFlagger(Vector3 centre, Vector3 h, Vector3 r, float half)
        {
            Vector3 at = default; bool found = false; float side = 1f; int solid = ~((1 << 2) | (1 << 4) | (1 << LayerMask.NameToLayer("Foliage"))); string where = "";
            // (first a place he can see from his car, behind the barrier or else at the roadside; without one, any)
            bool Good(Vector3 q) { foreach (var p in Person.All) if (p != null && (p.transform.position - q).sqrMagnitude < 4f) return false; return Footing(q) && !RacePlan.PavedWithin(q, OffPavedM, out _, out _); }   // (a stage's unseen wall runs on across the mouth of a side road)
            for (int pass = 0; pass < 2 && !found; pass++)
            {
                foreach (float along in new[] { 3f, 8f, -1f, 14f, 22f, 30f }) for (int k = 0; k < 2 && !found; k++)
                {
                    side = k == 0 ? 1f : -1f; Vector3 c = centre + h * (AheadM + along); if (!Under(c, centre.y, out float cy)) continue; c.y = cy;
                    if (!Physics.Raycast(c + Vector3.up * 0.55f, r * side, out var wall, half + 9f, solid, QueryTriggerInteraction.Ignore) || wall.rigidbody != null || wall.distance <= half - 1f) continue;
                    foreach (float over in new[] { 0.95f, 1.5f, 2.1f })   // (over the wall: from above it down on the other side)
                    {
                        Vector3 b = wall.point + r * side * over; if (!Under(b, cy + 0.3f, out float by) || Mathf.Abs(by - cy) >= 1.2f) continue; b.y = by;
                        if (pass == 0 && !InHisSight(b) || Physics.CheckCapsule(b + Vector3.up * 0.5f, b + Vector3.up * 1.6f, 0.28f, solid, QueryTriggerInteraction.Ignore) || !Good(b)) continue; at = b; found = true; where = "behind the barrier"; break;
                    }
                }
                if (!found) foreach (float al in new[] { 5f, 9f, 1f, 14f, 20f, 27f, 34f }) foreach (float lat in new[] { 3f, 4f, 5.5f, 7f }) for (int k = 0; k < 2 && !found; k++)
                {
                    side = k == 0 ? 1f : -1f; Vector3 q = centre + h * (AheadM + al) + r * side * (half + lat); if (!RacePlan.Stand(q, centre.y, r * side, false, out var e)) continue; q.y = e.y - RacePlan.EyeM;
                    if (pass == 0 && !InHisSight(q) || !Good(q)) continue; at = q; found = true; where = "at the roadside";
                }
                if (found) where += pass == 0 ? ", in his sight" : ", out of his sight";
            }
            if (!found) { Debug.Log("[People] no place for a flagger at this line"); return; }
            flagger = Come(PeopleCast.Flagger, PeopleKit.Stand, at, Quaternion.LookRotation(-r * side - h * 0.8f), "flagger"); if (flagger != null) { flagger.holds = Props.Flag(flagger.p, raceLike); Debug.Log($"[People] flagger {where}, {Vector3.Distance(at, centre):0} m from the first cars, on {(Physics.Raycast(at + Vector3.up, Vector3.down, out var on, 3f, solid, QueryTriggerInteraction.Ignore) ? on.collider.name : "nothing")}"); }
        }

        void Flag(RaceManager rm, float s, float dt)
        {
            if (flagger.Mind(cars, dt)) return; bool near = false; foreach (var c in cars) near |= c.v.sqrMagnitude > 64f && (c.at - flagger.home).sqrMagnitude < 170f * 170f;
            bool over = rm.State == RaceManager.RaceState.Finished || RaceReplay.Playing || LastLap(rm); Props.FlagKind(flagger.holds, s < 12f ? 0 : 1);
            flagger.p.Act(s > -0.1f && s < 5f || near && over && s > 12f ? PeopleKit.Wave : PeopleKit.Stand);
        }
        static bool LastLap(RaceManager rm) { var p = rm.playerCar != null ? rm.GetProgress(rm.playerCar) : null; return p == null || p.lap >= rm.totalLaps; }

        // ---- the finish --------------------------------------------------------------------------------------------------------------------
        public const float CrowdSeenM = 320f; const int CrowdOne = 6, CrowdOther = 3;

        /// <summary>TOOLS: the people at the finish now, wherever the cars are. Where the line is.</summary>
        public static Vector3? FinishNow(RaceManager rm)
        {
            var plan = rm != null ? PlanOf(rm) : null; int fi = plan != null ? plan.course.IndexOf(RacePoint.Kind.Finish) : -1; if (me == null || fi < 0 || me.raceRoot == null) return null;   // (not before the game has made its place for them)
            if (!me.finishLaid) { FinishMs = FinishOne = 0; FinishSteps = 0; do me.LayFinish(rm, plan.course.points[fi].pos); while (me.finding != null); } return plan.course.points[fi].pos;
        }

        /// <summary>TOOLS: why places at the finish were refused (ground, height, sign, sight, camera, neighbor).</summary>
        public static readonly int[] FinishNo = new int[6]; public static double FinishMs, FinishOne; public static int FinishSteps;

        /// <summary>The search under way: half a millisecond of it in a frame, and one person made in a frame (done in one go it took 25 to 42 ms, on the last meters of a race).</summary>
        IEnumerator<bool> finding; const double FindMs = 0.5;

        void LayFinish(RaceManager rm, Vector3 eye)
        {
            if (finding == null) { finding = FinishWork(rm, eye); if (finding == null) return; }
            var clock = System.Diagnostics.Stopwatch.StartNew(); bool more; do more = finding.MoveNext(); while (more && !finding.Current && clock.Elapsed.TotalMilliseconds < FindMs);
            double ms = clock.Elapsed.TotalMilliseconds; FinishMs += ms; FinishOne = System.Math.Max(FinishOne, ms); FinishSteps++; if (!more) { finding = null; finishLaid = true; }
        }

        IEnumerator<bool> FinishWork(RaceManager rm, Vector3 eye)
        {
            if (Sanctioned || !Dry) { finishLaid = true; return null; }
            if (!RaceReplay.Playing && RaceManager.HoldCountdown != null && RaceManager.HoldCountdown()) return null;   // (the city is still coming)
            var plan = PlanOf(rm); if (plan == null) return null; int fi = plan.course.IndexOf(RacePoint.Kind.Finish); if (fi < 0) { finishLaid = true; return null; }
            var f = plan.course.points[fi]; if ((f.pos - eye).sqrMagnitude > CrowdSeenM * CrowdSeenM || !plan.Ensure(fi)) return null;
            var ids = PeopleCast.Shuffled(PeopleCast.Meet, raceSeed + 1); foreach (int id in PeopleCast.Starters) ids.Remove(id); int want = Mathf.Min(CrowdOne + CrowdOther, ids.Count);
            for (int i = 0; i < want; i++) if (!Fetch(ids[i])) return null;
            return Finish(rm, plan, fi, ids, want);
        }

        IEnumerator<bool> Finish(RaceManager rm, RacePlan plan, int fi, List<int> ids, int want)
        {
            var f = plan.course.points[fi]; System.Array.Clear(FinishNo, 0, 6); crowd = new List<Guest>(); Vector3 h = f.heading, r = Vector3.Cross(Vector3.up, h); var rnd = new System.Random(raceSeed);
            Vector3? lens = plan.stations[fi].lenses.Count > 0 ? plan.stations[fi].lenses[0].pos : (Vector3?)null; float lensSide = lens.HasValue ? Mathf.Sign(Vector3.Dot(lens.Value - f.pos, r)) : -1f; int next = 0;
            // Loose groups of two and three, each at its own distance behind the edge of the road, a few steps from the next, turned a little to one another
            // while nothing comes. (The bigger side stands across from the camera; where a wall, a rock or a corner leaves no room, that group stands further along.)
            float U(float lo, float hi) => lo + (hi - lo) * (float)rnd.NextDouble(); var mids = new List<Vector3>(); int[] idles = { PeopleKit.Stand, PeopleKit.Fold, PeopleKit.Talk, PeopleKit.Hips }; float lastBack = -9f; int solid = ~((1 << 2) | (1 << 4));
            var way = rm.path; int at0 = way != null ? way.NearestIndex(f.pos, -1) : 0; int dir = way != null && Vector3.Dot(way.GetTangent(at0), h) < 0f ? -1 : 1; float lift = way != null ? f.pos.y - way.GetPoint(at0).y : 0f;
            for (int k = 0; k < 2; k++)
            {
                int[] groups = k == 1 ? new[] { CrowdOther } : rnd.Next(2) == 0 ? new[] { 3, 3 } : new[] { 2, 2, 2 };
                foreach (int whole in groups)
                {
                    float side = k == 0 ? -lensSide : lensSide;
                    for (int tries = 0; tries < 360 && next < want; tries++)
                    {
                        yield return false;
                        if (tries == 140) side = -side;   // (no room on that side: with the others)
                        bool tight = tries >= 200 && way != null; int size = tight ? 2 : whole;   // (little room, a bridge or a cut: pairs, along the road before the line, up to 5 ft over or under it)
                        float wide = 5f + tries * 0.12f, along = tight ? U(-10f - (tries - 200) * 0.35f, 2f) : U(-wide, wide), back = tight ? U(1.1f, 8f) : U(1.6f, 5.6f); if (Mathf.Abs(along) < 1.6f || Mathf.Abs(back - lastBack) < 1.1f && tries < 80) continue;
                        Vector3 c = f.pos, ch = h, cr = r; float half = f.halfWidth; if (tight) { int i = way.Wrap(at0 + dir * Mathf.RoundToInt(along / way.spacing)); c = way.GetPoint(i) + Vector3.up * lift; ch = Flat(way.GetTangent(i)).normalized * dir; cr = Vector3.Cross(Vector3.up, ch); half = way.HalfAt(i, side * dir); }
                        Vector3 mid = (tight ? c : f.pos + h * along) + cr * side * (half + back); bool free = true; foreach (var m in mids) free &= (m - mid).sqrMagnitude > 3.2f * 3.2f; if (!free) continue;
                        float turnBy = U(-35f, 35f), far = U(0.56f, 0.74f); var feet = new List<Vector3>();
                        for (int i = 0; i < size; i++)
                        {
                            // (three: about a triangle with its open side to the road; two: side by side, one half a step back)
                            float a = (size == 3 ? new[] { -70f, 65f, 180f }[i] : new[] { -95f, 80f }[i]) + turnBy + U(-14f, 14f); Vector3 at = mid + Quaternion.Euler(0f, a, 0f) * (cr * -side) * (far + (size == 3 && i == 2 ? 0.2f : 0f) + U(-0.06f, 0.1f));
                            if (!RacePlan.Stand(at, c.y, cr * side, false, out var e)) { FinishNo[0]++; break; } at.y = e.y - RacePlan.EyeM; if (Mathf.Abs(at.y - c.y) > (tight ? 1.6f : 1f)) { FinishNo[1]++; break; }   // (at the road's own height)
                            // (he sees the line and the cars that come to it, and they see him)
                            Vector3 brow = at + Vector3.up * 1.55f, line = c + Vector3.up * 1.2f, coming = line - ch * 9f; if (KnockWorld.Between(at, c, 0.8f) || KnockWorld.Between(at, c - ch * 9f, 0.8f)) { FinishNo[2]++; break; }
                            if (Physics.Linecast(brow, coming, solid) || Physics.Linecast(brow, line, solid)) { FinishNo[3]++; break; }
                            if (lens.HasValue && (Off(at, lens.Value, f.pos - h * 80f) < 0.9f || Off(at, lens.Value, f.pos) < 0.9f || Off(at, lens.Value, f.pos + h * 90f) < 0.9f)) { FinishNo[4]++; break; }
                            bool close = false; foreach (var o in feet) close |= (o - at).sqrMagnitude < 0.7f * 0.7f; if (close) { FinishNo[5]++; break; } feet.Add(at);
                        }
                        if (feet.Count < size) continue; mids.Add(mid); lastBack = back;
                        foreach (var at in feet)
                        {
                            var toRoad = Flat(tight ? c - ch * U(6f, 14f) - at : f.pos - h * U(10f, 26f) - at); var toMid = Flat(mid - at); var look = Quaternion.LookRotation(Flat(toRoad.normalized + toMid.normalized * U(0.15f, 0.55f)));
                            int idle = idles[(next + size) % idles.Length]; if (next >= want) break; while (!Made(ids[next], idle, PeopleKit.Cheer)) yield return true; var who = Come(ids[next++], idle, at, look, "finish"); if (who == null) continue;
                            who.joy = rnd.Next(3) == 0 ? PeopleKit.Clap : PeopleKit.Cheer; who.late = U(0f, 1.4f); crowd.Add(who); yield return true; if (who.joy == PeopleKit.Clap && !Made(ids[next - 1], idle, PeopleKit.Clap)) yield return true;
                        }
                        break;
                    }
                }
            }
            Debug.Log($"[People] {crowd.Count} at the finish");
        }
        // ---- back at the meet ----------------------------------------------------------------------------------------------------------------
        /// <summary>The day he won against somebody from the meet: when he is back at the lot the same night, they cheer for him, once.</summary>
        static int meetWon = -1; float greetUntil; List<(Person p, int idle, int joy, float late)> greeters;
        public static bool Greeting => me != null && me.greeters != null && Time.time < me.greetUntil;
        /// <summary>TOOLS: as after a race won against somebody from the lot.</summary>
        public static void WonTonight(int day) => meetWon = day;

        void MeetTick()
        {
            if (greeters != null)
            {
                float left = greetUntil - Time.time; foreach (var g in greeters) if (g.p != null) g.p.Act(left > 0f && GreetS - left > g.late ? g.joy : g.idle); if (left <= -0.5f) greeters = null; return;
            }
            if (meetWon < 0 || LifeSimManager.State == null || meetWon != LifeSimManager.State.day || !AtRaces) return; var cam = Camera.main; if (cam == null) return; Vector3 eye = cam.transform.position; bool near = false;
            foreach (var p in Person.All) near |= p != null && p.role == "meet" && (p.transform.position - eye).sqrMagnitude < 20f * 20f; if (!near) return;
            meetWon = -1; greetUntil = Time.time + GreetS; greeters = new List<(Person, int, int, float)>(); int n = 0; foreach (var p in Person.All) if (p != null && p.role == "meet") { greeters.Add((p, p.Doing, n % 3 == 1 ? PeopleKit.Clap : PeopleKit.Cheer, 0.15f * (n % 5))); n++; }
        }
        const float GreetS = 10f;

        /// <summary>How far a point lies from the line between two, on the map.</summary>
        static float Off(Vector3 p, Vector3 a, Vector3 b) { p.y = a.y = b.y = 0f; Vector3 d = b - a; float k = Mathf.Clamp01(Vector3.Dot(p - a, d) / Mathf.Max(0.01f, d.sqrMagnitude)); return (p - a - d * k).magnitude; }

        float joySince;
        void Cheer(float dt)
        {
            if (crowd.Count == 0) return; bool near = false; Vector3 there = crowd[0].home; foreach (var c in cars) near |= c.v.sqrMagnitude > 49f && (c.at - there).sqrMagnitude < 130f * 130f;
            float now = Time.time; if (near) { if (now > cheerUntil) joySince = now; cheerUntil = now + 9f; } bool joy = now < cheerUntil;
            foreach (var g in crowd) { if (g.Mind(cars, dt)) continue; g.p.Act(joy && now - joySince > g.late ? g.joy : g.idle); }
        }
    }
}
