using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// The project's collision layer. Before this existed there was no
    /// OnCollision* handler anywhere in the game: PhysX resolved a box against a
    /// frictionless (0.05) dead (bounce 0) barrier, and on the very next tick
    /// CarController's arcade stabilizers deleted the result — the lateral damper
    /// erased the sideways velocity, the counter-steer assist erased the yaw. A
    /// wall strike cost nothing, made no sound, and left no mark.
    ///
    /// This component supplies the consequence the physics material deliberately
    /// does not. Wall friction stays low ON PURPOSE — the NFS rail-slide, where a
    /// shallow contact lets you keep your line, is the target feel — so speed
    /// loss is applied here as an ANGLE-AWARE scrub instead of as blanket
    /// friction that would snag the car on every touch.
    ///
    /// Three classes of contact:
    ///   landing   — normal points up. Suspension's business, not ours.
    ///   glancing  — incidence below <see cref="GlancingIncidence"/>: grind along
    ///               the surface, tangential drag, scrape voice, tiny shake.
    ///   hard      — head-on: velocity scrub, impact voice, camera trauma, and a
    ///               grace window that stands the stabilizers down so the hit is
    ///               actually visible before the arcade layer catches the car.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public class CollisionResponder : MonoBehaviour
    {
        /// <summary>Below this closing speed into a surface, a contact is the
        /// solver settling rather than an event worth reporting.</summary>
        public float minImpactSpeed = 1.2f;
        /// <summary>Fraction of the surviving tangential speed a hard hit removes,
        /// per m/s of closing speed, capped by <see cref="maxScrub"/>. PhysX kills
        /// the normal component for us; this is the "that cost you the corner"
        /// part it does not model.</summary>
        public float scrubPerMps = 0.045f;
        public float maxScrub = 0.45f;
        /// <summary>Effective grind friction, applied as force rather than baked
        /// into the physics material so it can be angle- and speed-gated.</summary>
        public float scrapeFriction = 0.22f;
        public float maxScrapeDecel = 4.0f;      // m/s^2 — never snag the car
        public bool cameraShake;                 // player car only

        /// <summary>Accumulated hit energy for the LifeSim's damage apply-back.
        /// Written here, consumed by RaceManager when it stamps RaceHandoff.</summary>
        public float DamageScore { get; private set; }
        /// <summary>The share of <see cref="DamageScore"/> that came with DAMAGE: VISUAL ONLY (the switch can turn in the middle of a
        /// drive): it wears the paint and takes nothing off the body.</summary>
        public float LookScore { get; private set; }
        /// <summary>Every contact of the leg so far was one of those.</summary>
        public bool LookAllAlong => VisualOnly.Drives(this) && DamageScore - LookScore < 0.001f;
        void Score(float add)
        {
            DamageScore += add;
            if (VisualOnly.Drives(this)) LookScore += add;
        }
        /// <summary>Scraping along another car is billed by the speed between the two (airace2, 12-25; OFF = the car's own speed).</summary>
        public static bool RubOn = AIRoadGrip.Switch("PSX_CAR_RUB", true);
        /// <summary>Every counted hit (car, closing speed, hard?, what it hit):
        /// for the race harnesses that ask what the field is crashing into.</summary>
        public static event System.Action<CollisionResponder, float, bool, string> HitReported;
        /// <summary>The same hit with the collider itself - traffic cars share
        /// names, so a harness that finds "what" by name finds another car.</summary>
        public static event System.Action<CollisionResponder, float, bool, Collider> HitReportedOn;
        /// <summary>(traffic faults 11-30) the same hit with the whole contact and its averaged normal: the dev tour's
        /// hits log (what each counted hit was into, the bodies' own speeds). Read by nothing in the game.</summary>
        public static event System.Action<CollisionResponder, Collision, float, bool, Vector3> HitDetail;
        /// <summary>(traffic faults 11-30) PSX_RESP_UNDER_ROAD (LAB row HITS: NOT UNDER THE ROAD): see OnCollisionEnter.</summary>
        public static bool UnderRoadOn = System.Environment.GetEnvironmentVariable("PSX_RESP_UNDER_ROAD") != "0";
        /// <summary>Contacts skipped by it this session (the harness).</summary>
        public static int UnderRoadSkipped;
        /// <summary>(traffic faults 11-30) dev, editor only: each car keeps what its scrape damage came from.</summary>
#if UNITY_EDITOR
        public static bool TraceStayOn = true;
#else
        public static bool TraceStayOn = false;
#endif
        [System.NonSerialized] public System.Collections.Generic.Dictionary<string, float> StayDamageBy;
        [System.NonSerialized] public float RubCarOld, RubCarNew, RubCarS, RubWallOld, RubWallNew, RubWallS;
        /// <summary>The three largest shares of the scrape damage (dev).</summary>
        public string StayDamageTop()
        {
            if (StayDamageBy == null || StayDamageBy.Count == 0) return "none";
            var l = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, float>>(StayDamageBy);
            l.Sort((a, b) => b.Value.CompareTo(a.Value));
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < l.Count && i < 3; i++) sb.Append(i > 0 ? "; " : "").Append(l[i].Key).Append(' ').Append(l[i].Value.ToString("0.0"));
            return sb.ToString();
        }
        const int RoadLayerMask = 1 << 8;
        /// <summary>Every contact point of a static that is not the road lies more than 3 cm under the road surface
        /// straight above it (and there is road above at least one).</summary>
        static bool UnderTheRoad(Collision c)
        {
            if (c.collider == null || ((1 << c.collider.gameObject.layer) & RoadLayerMask) != 0) return false;
            int n = c.contactCount;
            if (n == 0) return false;
            for (int i = 0; i < n; i++)
            {
                Vector3 pt = c.GetContact(i).point;
                if (!Physics.Raycast(pt + Vector3.up * 1.5f, Vector3.down, out RaycastHit h, 3f, RoadLayerMask, QueryTriggerInteraction.Ignore)) return false;
                if (pt.y > h.point.y - 0.03f) return false;
            }
            return true;
        }

        /// <summary>Count of DISCRETE heavy impacts, as opposed to the continuous
        /// <see cref="DamageScore"/>. The insurance record wants incidents, not
        /// energy: three separate barrier hits and one enormous one are the same
        /// number of dollars of damage and very different driving records.</summary>
        public int HardHits { get; private set; }

        const float GlancingIncidence = 0.5f;    // ~30 deg to the surface
        const float LandingNormalDot = 0.7f;
        /// <summary>Closing speed that makes a hit an INCIDENT. Around 22 km/h
        /// square into a wall — hard enough that a witness would call it a crash
        /// rather than a scrape.</summary>
        const float IncidentSpeed = 6f;
        /// <summary>A crash is one event even though PhysX reports it as a burst
        /// of contacts. Hits inside this window fold into the incident already
        /// counted, the same rate-limit the impact voice uses for the same
        /// reason.</summary>
        const float IncidentWindow = 0.6f;
        /// <summary>
        /// THE SAME RULE FOR THE SPEED SCRUB, and without it a wall does not
        /// cost you a corner, it costs you the race.
        ///
        /// The scrub deletes a share of the car's TANGENTIAL speed the instant
        /// it fires, which is right for one hit and catastrophic repeated. And
        /// it repeats: a stage's banks and barriers are built as RUNS of
        /// separate GameObjects along a 4 m station ladder, so a car leaning on
        /// one at speed leaves a collider and enters the next several times a
        /// second, and each entry is a fresh OnCollisionEnter. At 40 m/s that
        /// is ten scrubs a second, each taking a few percent, compounding to a
        /// standstill in about a second. "I keep getting stopped while driving
        /// on the edge of the road or smooth walls. It full stops the car."
        ///
        /// The player is right to name Underground: the original's walls
        /// grabbed exactly like this, and every Black Box game after it let you
        /// lean on a barrier and keep your line.
        /// </summary>
        const float ScrubWindow = 0.35f;
        float lastScrubTime = -10f;

        CarController car;
        Rigidbody rb;
        CollisionAudio audioVoices;
        CarBody shell;

        float scrapeIntensity, scrapeLoad;
        float lastImpactTime = -10f;
        float lastIncidentTime = -10f;
        float lastContactTime = -10f;

        /// <summary>True while the car is up against something solid. The AI's
        /// stuck check reads this: a car grinding along a barrier at walking pace
        /// is pinned and needs recovering now, while a car simply going slowly in
        /// clear air is just going slowly.</summary>
        public bool InWallContact => Time.time - lastContactTime < 0.25f;

        /// <summary>InWallContact with anything but another RACER. Two rivals
        /// nose to tail in a slow queue are touching, not pinned: counted as
        /// pinned, the AI recovered both after 1.5 s onto neighbouring stations,
        /// where they touched again (Blowing Rock: nine times in 12 s).</summary>
        public bool InSolidContact => Time.time - lastSolidContactTime < 0.25f;
        float lastSolidContactTime = -10f;

        /// <summary>The last thing this car touched (name) and when; the dev field trace's "blocked by" reason.</summary>
        public string LastContactName { get; private set; } = "";
        public float LastContactTime => lastContactTime;
        void StampContact(Collision c)
        {
            lastContactTime = Time.time;
            LastContactName = c.collider != null ? c.collider.name : "";   // (cityai round 5) read by the dev trace only
            var other = c.rigidbody;
            if (other == null || other.GetComponent<CarController>() == null) lastSolidContactTime = Time.time;
        }

        void Awake()
        {
            car = GetComponent<CarController>();
            rb = GetComponent<Rigidbody>();
            audioVoices = GetComponent<CollisionAudio>();
            shell = GetComponent<CarBody>();
            if (car != null) car.Bottomed += OnBottomed;
            if (Application.isPlaying && car != null && rb != null) Hits = new CarHits(car, rb, this);
        }

        /// <summary>What hit this car, what it lost, and the log's lines about it (12-25).</summary>
        public CarHits Hits { get; private set; }

        void OnDisable() { if (Hits != null) CarHits.WriteAll(); }   // (the scene goes: what is not written yet)

        void OnDestroy()
        {
            if (car != null) car.Bottomed -= OnBottomed;
            // R1a: a scene that ends without an exit stamp still leaves the
            // drive's damage on disk (banked at the next apply-back or Load).
            if (Damage != null && Damage.Banks) Damage.Flush();
        }

        /// <summary>R1a: the app backgrounded (a phone): the damage file now.</summary>
        void OnApplicationPause(bool paused)
        {
            if (paused && Damage != null && Damage.Banks) Damage.Flush();
        }

        // ---- BOTTOMING (owner, 2026-10-19) ----------------------------------
        // "A tire should bottom out when hitting the body, potentially reducing
        // speed, increasing wear, and causing damages." CarController's bump
        // stops say when a stop was STRUCK (closing speed at the stop) and how
        // far the tyres have run on their stops; the consequences live here
        // with the other contact consequences.

        /// <summary>Share of the car's speed along the road a strike takes, per
        /// m/s of closing speed over CarController.BottomHitMps, and its cap:
        /// the jolt and the tyre dragging on its arch. A 1 m drop (~3.4 m/s at
        /// the stop) costs ~4%.</summary>
        public const float BottomScrubPerMps = 0.015f, BottomScrubMax = 0.08f;
        /// <summary>Tyre condition (0-100 lane) a strike costs per m/s over the
        /// hit threshold.</summary>
        public const float BottomWearPerMps = 0.5f;
        /// <summary>Tyre condition per tyre-metre run on a hard stop: the rub.
        /// Half of LifeRules.TireWearPerM per wheel, so all four on their
        /// stops triple the car's tyre wear for the distance.</summary>
        public const float RubWearPerM = 0.0031f;

        /// <summary>Strikes on the bump stops this race.</summary>
        public int BottomHits { get; private set; }
        /// <summary>The hardest strike this race, closing speed at the stop (m/s):
        /// what the apply-back rolls a bent-suspension fault on.</summary>
        public float WorstBottom { get; private set; }
        /// <summary>Tyre condition the stops cost this race (lane points):
        /// strikes plus the rub.</summary>
        public float BottomScore =>
            bottomWear + (car != null ? (car.BumpRubMeters - rubAtReset) * RubWearPerM : 0f);
        float bottomWear, rubAtReset;

        void OnBottomed(float mps, int wheel)
        {
            float over = mps - CarController.BottomHitMps;
            if (over <= 0f) return;
            Damage?.Bottom(wheel, mps, Time.time);   // R1a: the struck corner's column
            BottomHits++;
            bottomWear += over * BottomWearPerMps;
            if (mps > WorstBottom)
            {
                WorstBottom = mps;
                // R0a: which wheel, and the bump-stop row rolled at the strike.
                WorstBottomWheel = wheel;
                Ledger?.Bottom(wheel, mps);
            }

            // Speed along the road only: the stop already took the vertical.
            Vector3 v = rb.linearVelocity;
            Vector3 vertical = Vector3.Project(v, transform.up);
            float scrub = Mathf.Min(over * BottomScrubPerMps, BottomScrubMax);
            rb.linearVelocity = vertical + (v - vertical) * (1f - scrub);

            // A clunk, not a crash: the impact voice's lowest tier.
            if (audioVoices != null && mps >= 2f && Time.time - lastImpactTime > 0.08f)
            {
                audioVoices.PlayImpact(Mathf.Min(mps * 0.45f, 2.4f));
                lastImpactTime = Time.time;
            }
            if (cameraShake && ChaseCamera.Active != null)
                ChaseCamera.Active.AddTrauma(Mathf.Clamp01(mps / 14f));
        }

        void LateUpdate()
        {
            CarHits.Late();   // the log's lines, when nothing is happening
            // Decay every frame; OnCollisionStay re-arms it while contact holds.
            if (audioVoices != null) audioVoices.SetScrape(scrapeIntensity, scrapeLoad);
            scrapeIntensity = Mathf.MoveTowards(scrapeIntensity, 0f, 6f * Time.deltaTime);
            scrapeLoad = Mathf.MoveTowards(scrapeLoad, 0f, 6f * Time.deltaTime);
        }

        // ---- R1a: the located ledger (DamageModel) -------------------------
        /// <summary>The career car's located damage ledger (DamageLedger.Arm),
        /// or a census ledger (DamageModel.CensusAll); null on every other car.
        /// It sees EVERY contact - roof landings and belly strikes included,
        /// before the world-up test that DamageScore keeps.</summary>
        public DamageLedger Damage { get; set; }

        /// <summary>DAMAGE-1224 (LAB "crashbody"): a rival that is really hit keeps a book of its own from then on - it
        /// shows its dents, scrapes and broken glass; it pays nothing, drives as before, and nothing is saved.</summary>
        DamageLedger RivalBook(Collision c)
        {
            if (!CrashShape.On || car == null || c.impulse.sqrMagnitude < 500f * 500f || GetComponent<AIDriver>() == null) return null;
            Damage = new DamageLedger(car, this, false, GetHashCode());
            DamageLook.Attach(car, Damage, true);
            return Damage;
        }

        DamageLedger LedgerOrCensus()
        {
            if (Damage == null && DamageModel.CensusAll && car != null)
                Damage = new DamageLedger(car, this, false, System.Guid.NewGuid().GetHashCode());
            return Damage;
        }

        void FixedUpdate()
        {
            Hits?.Step();
            if (Damage != null) Damage.Tick(Time.fixedDeltaTime, Time.time);
        }

        void OnCollisionEnter(Collision c)
        {
            if (RaceReplay.Playing) return;      // (switched off it is still told: what touches a car in a replay is no hit, and nothing is booked by watching)
            Hits?.Touch(c);   // before the ledger: it reads what the car lost so far
            (Damage ?? RivalBook(c) ?? LedgerOrCensus())?.OnContact(c, true, Time.time);
            if (!Measure(c, out float normalSpeed, out float incidence, out Vector3 n)) return;

            // THE CARGO IS TOLD BEFORE ANY OF THE AUDIO GATES RUN.
            //
            // PizzaCargo used to poll InWallContact, which is stamped below —
            // after the landing test and after the minImpactSpeed early-out. A
            // passenger-side slam into a barrier whose foot is banked or kerbed
            // averages its normals upward and was thrown away as a landing, so
            // the load was never told about it. The cargo path gets its own,
            // looser vertical test (25 degrees rather than 45) and its own
            // speed floor, because "did something hit the car hard" and "should
            // this crunch" are different questions.
            FeedCargo(n, normalSpeed);

            if (Mathf.Abs(Vector3.Dot(n, Vector3.up)) > LandingNormalDot) return;
            if (normalSpeed < minImpactSpeed) return;

            bool hard = incidence >= GlancingIncidence;
            HitDetail?.Invoke(this, c, normalSpeed, hard, n);
            // (traffic faults 11-30) GROUND UNDER THE ROAD IS NOT A HIT: a contact with a static that is not the road,
            // every point of it under the road surface the car is on, is no crash - a body riding over the tarmac cannot
            // touch what lies beneath it (a speculative contact with the ground mesh under the carriageway). A rival at
            // 39 m/s on a straight lost 15 m/s in 0.1 s and retired 19 s after the green "into Ground" (normal 0.66 up).
            // A rival takes no part of it; the player keeps its feel (scrub, voice, shake) and only the record skips it.
            bool underRoad = UnderRoadOn && c.rigidbody == null && UnderTheRoad(c);
            if (underRoad)
            {
                UnderRoadSkipped++;
                if (GetComponent<AIDriver>() != null) return;
            }
            else
            {
            HitReportedOn?.Invoke(this, normalSpeed, hard, c.collider);
            DriveTally.Hit(this, c, normalSpeed, hard);   // (whose fault it was: the driver's own page)
            HitReported?.Invoke(this, normalSpeed, hard, c.collider != null ? c.collider.name : "?");
            Score(normalSpeed * (hard ? 1.6f : 0.4f));
            Damage?.Knock(normalSpeed * (hard ? 1.6f : 0.4f));   // (which hit it was: a hit counts once, 12-26)
            }
            if (hard && normalSpeed > WorstHit && !underRoad)
            {
                // R0a: where it landed, in the car's own frame, and - on a
                // career car - the stop-gap table rolled now, at the hit.
                Vector3 local = LocateHit(c, out int zone, out int side);
                RecordHit(normalSpeed, zone, side, local, c.collider != null ? c.collider.name : "?", Time.time);
            }
            StampContact(c);

            if (hard && normalSpeed >= IncidentSpeed && !underRoad &&
                Time.time - lastIncidentTime > IncidentWindow)
            {
                HardHits++;
                lastIncidentTime = Time.time;
            }

            if (audioVoices != null)
            {
                // Rate-limit: a multi-contact crash fires Enter several times in
                // consecutive ticks and would flam into one mushy noise.
                if (Time.time - lastImpactTime > 0.08f)
                {
                    audioVoices.PlayImpact(hard ? normalSpeed : normalSpeed * 0.45f);
                    lastImpactTime = Time.time;
                }
            }

            if (hard)
            {
                // ONCE PER INCIDENT, and never while already grinding. A
                // contact re-established during a sustained scrape is the same
                // wall, not a new crash — see ScrubWindow. `grinding` is read
                // BEFORE this handler stamps lastContactTime above... which it
                // has, so the window is checked against the scrub's own clock
                // rather than the contact's.
                bool freshHit = Time.time - lastScrubTime > ScrubWindow;
                Vector3 v = rb.linearVelocity;
                Vector3 tangential = v - Vector3.Project(v, n);
                float scrub = freshHit ? Mathf.Min(normalSpeed * scrubPerMps, maxScrub) : 0f;
                if (scrub > 0f) lastScrubTime = Time.time;
                rb.linearVelocity = v - tangential * scrub;

                // Stand the stabilizers down in proportion to the hit. This is
                // the single change that makes a collision exist at all: without
                // it the lateral damper (4.5/s, up to 0.7 g) and the counter-steer
                // assist (up to 3 rad/s^2) put the car back on its line within
                // about three physics ticks, and the player never sees the impact.
                car.RegisterImpact(Mathf.Clamp01(normalSpeed / 9f));
            }
            else
            {
                car.RegisterImpact(Mathf.Clamp01(normalSpeed / 9f) * 0.35f);
            }

            if (cameraShake && ChaseCamera.Active != null)
                ChaseCamera.Active.AddTrauma(Mathf.Clamp01(normalSpeed / (hard ? 10f : 22f)));
        }

        /// <summary>
        /// Hand the pizza load the velocity the car just gained from a wall.
        ///
        /// PhysX removes the closing speed along the contact normal, and on a
        /// hard hit <see cref="OnCollisionEnter"/> then scrubs some of the
        /// tangential component itself; both are velocity the CAR got and the
        /// cargo did not. Only the normal part is known at this point, which is
        /// the dominant term and the one a side slam is made of.
        /// </summary>
        void FeedCargo(Vector3 n, float normalSpeed)
        {
            // GATED ON THE SIDEWAYS SHOVE, which is the quantity a box on a
            // seat actually feels. A pure angle test has to choose between
            // admitting a bank — 26 to 45 degrees off vertical is a wall as far
            // as the load is concerned — and rejecting a hard landing on one.
            // Asking directly means a steep landing registers only in
            // proportion to how much of it went sideways.
            Vector3 delta = n * normalSpeed;
            if (Vector3.ProjectOnPlane(delta, Vector3.up).magnitude < CargoJoltMinSpeed) return;
            if (Mathf.Abs(Vector3.Dot(n, Vector3.up)) > CargoLandingDot) return;
            var cargo = PizzaCargo.Instance;
            if (cargo == null || cargo.Car != car) return;
            cargo.InjectImpact(n * normalSpeed);
        }

        /// <summary>Closing speed, m/s, that counts as a crash for the LOAD —
        /// about 7 km/h square into something. Above a parking nudge and well
        /// below anything a kerb produces along a horizontal normal.</summary>
        const float CargoJoltMinSpeed = 2.0f;
        /// <summary>How far off vertical a normal has to be before the cargo
        /// treats it as a wall rather than as ground: 25 degrees, against the
        /// 45 the audio and damage paths use. A barrier with a banked foot is
        /// still a barrier as far as a box on a seat is concerned.</summary>
        const float CargoLandingDot = 0.9f;

        void OnCollisionStay(Collision c)
        {
            if (RaceReplay.Playing) return;
            Hits?.Touch(c);
            Damage?.OnContact(c, false, Time.time);
            if (!Classify(c, out float normalSpeed, out float incidence, out Vector3 n)) return;
            // (traffic faults 11-30) the same rule for a contact that lasts: ground under the road is no scrape (a rival
            // takes no part of it; the player keeps its drag and only the damage total skips it)
            bool underRoad = UnderRoadOn && c.rigidbody == null && UnderTheRoad(c);
            if (underRoad && GetComponent<AIDriver>() != null) return;
            StampContact(c);

            Vector3 v = rb.linearVelocity;
            Vector3 tangential = v - Vector3.Project(v, n);
            float tanSpeed = tangential.magnitude;
            if (tanSpeed < 1.5f) return;
            // CAR AGAINST CAR (airace2, 12-25; PSX_CAR_RUB): two cars door to door at the same speed barely slide on each other,
            // but the damage total billed each its own speed over the ground, as if it scraped a wall at 90 mph: 40 s of leaning
            // retired a rival with "worst hit 0.0, damage 95.0" (in the owner's log of 12-24 too), and his own repair bill
            // counts the same total. Billed is what the two really slide on each other. Walls, drag, sound: as before.
            float rubSpeed = tanSpeed;
            if (RubOn && c.rigidbody != null && !c.rigidbody.isKinematic)
            {
                Vector3 slide = v - c.rigidbody.linearVelocity;
                rubSpeed = Mathf.Min(tanSpeed, (slide - Vector3.Project(slide, n)).magnitude);
            }
            // (traffic faults 11-30) dev: what a car's damage total came from (a rival retired on 'worst hit 0.0')
            if (TraceStayOn)
            {
                // (12-25) the same scrape billed both ways at once, whichever way counts: against cars, and against walls and rails
                if (!underRoad)
                {
                    float was0 = 0.06f * tanSpeed * Time.fixedDeltaTime, now0 = 0.06f * tanSpeed * Time.fixedDeltaTime;
                    if (c.rigidbody != null && !c.rigidbody.isKinematic)
                    {
                        Vector3 sl = v - c.rigidbody.linearVelocity;
                        now0 = 0.06f * Mathf.Min(tanSpeed, (sl - Vector3.Project(sl, n)).magnitude) * Time.fixedDeltaTime;
                        RubCarOld += was0; RubCarNew += now0; RubCarS += Time.fixedDeltaTime;
                    }
                    else { RubWallOld += was0; RubWallNew += now0; RubWallS += Time.fixedDeltaTime; }
                }
                if (StayDamageBy == null) StayDamageBy = new System.Collections.Generic.Dictionary<string, float>();
                string key = (c.rigidbody != null && c.rigidbody.GetComponent<CarController>() != null ? "car " : c.rigidbody != null ? "body " : "static ") +
                             (c.collider != null ? c.collider.name : "?") + (underRoad ? " (under the road)" : "");
                StayDamageBy.TryGetValue(key, out float was);
                StayDamageBy[key] = was + 0.06f * rubSpeed * Time.fixedDeltaTime;
            }

            // The solver reports the impulse it needed this tick; dividing by the
            // step gives the force pressing the car into the surface, which is
            // exactly the load a friction term should scale with.
            float normalForce = c.impulse.magnitude / Mathf.Max(Time.fixedDeltaTime, 0.0001f);
            // ANGLE-AWARE, which this class's own header has always claimed and
            // this line never was: it billed a car brushing a barrier at three
            // degrees exactly what it billed one scraping in at thirty. Full
            // drag at the glancing threshold, tapering to nothing at a true
            // graze — so leaning on a wall costs a little and rubbing along
            // one costs almost none. The rail-slide the physics material is
            // kept frictionless FOR.
            float bite = Mathf.Clamp01(incidence / GlancingIncidence);
            float decel = Mathf.Min(scrapeFriction * normalForce / rb.mass, maxScrapeDecel) * bite;
            rb.AddForce(-tangential.normalized * (decel * rb.mass), ForceMode.Force);

            if (!underRoad) Score(0.06f * rubSpeed * Time.fixedDeltaTime);   // the player: no damage for it (the drag is unchanged)

            scrapeIntensity = Mathf.Max(scrapeIntensity, Mathf.Clamp01(tanSpeed / 28f));
            scrapeLoad = Mathf.Max(scrapeLoad, Mathf.Clamp01(normalForce / (rb.mass * 9.81f * 1.5f)));

            if (cameraShake && ChaseCamera.Active != null && incidence < GlancingIncidence)
                ChaseCamera.Active.AddTrauma(0.55f * Time.fixedDeltaTime * Mathf.Clamp01(tanSpeed / 30f));
        }

        /// <summary>
        /// Averages the contact normals and measures how squarely the car went
        /// into the surface. Returns false for anything that is really the ground.
        /// </summary>
        bool Classify(Collision c, out float normalSpeed, out float incidence, out Vector3 normal)
        {
            if (!Measure(c, out normalSpeed, out incidence, out normal)) return false;
            // A near-vertical normal is a landing or a kerb, which the suspension
            // already handles — crunching metal every time the car settles would
            // be the loudest bug in the game.
            return Mathf.Abs(Vector3.Dot(normal, Vector3.up)) <= LandingNormalDot;
        }

        /// <summary>
        /// The measurement half of <see cref="Classify"/>, with no landing test.
        ///
        /// Split out because the cargo needs a different verdict from the same
        /// numbers: what makes a noise and what throws an unrestrained box
        /// across a seat are not the same threshold — see <see cref="FeedCargo"/>.
        /// </summary>
        bool Measure(Collision c, out float normalSpeed, out float incidence, out Vector3 normal)
        {
            normalSpeed = 0f; incidence = 0f; normal = Vector3.zero;
            int count = c.contactCount;
            if (count == 0) return false;

            // ONLY THE CONTACTS THAT PUSHED. A contact the solver applied no
            // impulse through did not hit the car: GhostContactFilter's
            // dropped seams (an end cap facing straight back down the road,
            // which averaged in here would turn a scrape into a head-on
            // "hard" hit and scrub 45% of the speed the filter just saved),
            // and a speculative contact that never closed. Averaged with the
            // rest they only drag the normal toward something that was not
            // there. If no single contact reports an impulse while the pair
            // as a whole did, the per-point figures are simply not being
            // reported, and every contact is averaged as it always was — a
            // responder gone deaf would be a worse bug than the one this
            // guards against.
            Vector3 sum = Vector3.zero, all = Vector3.zero;
            for (int i = 0; i < count; i++)
            {
                var cp = c.GetContact(i);
                all += cp.normal;
                if (cp.impulse.sqrMagnitude > 1e-8f) sum += cp.normal;
            }
            if (sum.sqrMagnitude < 0.0001f && c.impulse.sqrMagnitude > 1e-8f) sum = all;
            if (sum.sqrMagnitude < 0.0001f) return false;
            normal = sum.normalized;

            Vector3 approach = c.relativeVelocity;
            float vMag = approach.magnitude;
            if (vMag < 0.01f) return false;
            normalSpeed = Mathf.Abs(Vector3.Dot(approach, normal));
            incidence = normalSpeed / vMag;
            return true;
        }

        public void ResetDamage()
        {
            DamageScore = LookScore = 0f; HardHits = 0; WorstHit = 0f;
            BottomHits = 0; WorstBottom = 0f; bottomWear = 0f;
            WorstHitZone = CrashStopGap.ZoneNone; WorstHitSide = 0; WorstBottomWheel = -1;
            WorstHitLocal = WorstHitWeighted = Vector3.zero;
            rubAtReset = car != null ? car.BumpRubMeters : 0f;
        }

        /// <summary>
        /// R0a: a different car under the player mid-drive
        /// (CrashStopGap.StartClean): its hardest hit and hardest strike start
        /// over, so its own ledger rolls its own hardest hit - not only one
        /// harder than the old car's. The leg's DamageScore summary, HardHits
        /// and the bump stops' tyre tally are left as they were (banked to
        /// whichever car ends the drive, as before).
        /// </summary>
        public void StartOverForNewCar()
        {
            WorstHit = 0f; WorstHitWhat = null;
            WorstHitZone = CrashStopGap.ZoneNone; WorstHitSide = 0;
            WorstHitLocal = WorstHitWeighted = Vector3.zero;
            WorstBottom = 0f; WorstBottomWheel = -1;
        }

        /// <summary>What this drive has done to a car so far, kept while somebody else's car is under him (Town.CityVisit's test
        /// drive): the knocks of that one are not on his own car's bill at the end.</summary>
        public struct LegRecord
        {
            public float score, worst, worstBottom, wear, rub;
            public int hard, bottoms, zone, side, bottomWheel;
            public string what;
            public Vector3 local, weighted;
        }

        public LegRecord TakeLeg() => new LegRecord
        {
            score = DamageScore, worst = WorstHit, worstBottom = WorstBottom, wear = bottomWear, rub = (car != null ? car.BumpRubMeters : 0f) - rubAtReset,
            hard = HardHits, bottoms = BottomHits, zone = WorstHitZone, side = WorstHitSide, bottomWheel = WorstBottomWheel,
            what = WorstHitWhat, local = WorstHitLocal, weighted = WorstHitWeighted,
        };

        public void PutLeg(LegRecord r)
        {
            DamageScore = r.score; WorstHit = r.worst; WorstBottom = r.worstBottom; bottomWear = r.wear;
            rubAtReset = (car != null ? car.BumpRubMeters : 0f) - r.rub;
            HardHits = r.hard; BottomHits = r.bottoms; WorstHitZone = r.zone; WorstHitSide = r.side; WorstBottomWheel = r.bottomWheel;
            WorstHitWhat = r.what; WorstHitLocal = r.local; WorstHitWeighted = r.weighted;
        }

        /// <summary>
        /// THE LEG'S RECORD RULE, in one place: a hard hit harder than every one
        /// before it this leg becomes the hardest hit - its speed, what it was
        /// into, where it landed - and, on a career car, the stop-gap table is
        /// rolled at it (<see cref="CrashStopGap.Ledger"/>). A softer hit changes
        /// none of it: R0a rolls the leg's hardest hit, not every crash.
        /// OnCollisionEnter is the caller in the game; public so the self-test
        /// drives the same rule. True when it was a new record.
        /// </summary>
        public bool RecordHit(float mps, int zone, int side, Vector3 local, string what, float now)
        {
            if (mps <= WorstHit) return false;
            WorstHit = mps;
            WorstHitWhat = what;
            WorstHitZone = zone;
            WorstHitSide = side;
            WorstHitLocal = local;
            Ledger?.Hit(zone, side, mps, CrashStopGap.LiveBumper(), now);
            return true;
        }

        /// <summary>The hardest square hit this race (m/s into what was hit):
        /// what AIDriver retires a car on (RetireHitMps).</summary>
        public float WorstHit { get; private set; }
        /// <summary>What that hardest hit was into (a collider name).</summary>
        public string WorstHitWhat { get; private set; }

        // ---- R0a: the hardest hit, LOCATED (Fault design §9) ---------------
        /// <summary>Which face of the car the hardest hit landed on
        /// (CrashStopGap.ZoneFront / ZoneRear / ZoneSide), 0 = none yet.</summary>
        public int WorstHitZone { get; private set; }
        /// <summary>Which side of the centreline it landed on: -1 left, +1
        /// right, 0 centred (CrashStopGap.CentreBand) or none yet.</summary>
        public int WorstHitSide { get; private set; }
        /// <summary>The hardest bump-stop strike's wheel (0-3: FL FR RL RR),
        /// -1 none yet.</summary>
        public int WorstBottomWheel { get; private set; } = -1;
        /// <summary>Where the hardest hit landed, relative to the body box's
        /// centre in its own frame (box units; x right, z forward): the centre
        /// of its contact patch (CrashStopGap.PatchCentre) - what the zone and
        /// side were read from.</summary>
        public Vector3 WorstHitLocal { get; private set; }
        /// <summary>The same hit's impulse-weighted contact point, for the play
        /// check only (it shows why the patch centre is used: the weighted point
        /// sits on the overlap's inner edge). Read by nothing in the game.</summary>
        public Vector3 WorstHitWeighted { get; private set; }
        /// <summary>The career car's crash ledger (CrashStopGap.Arm), null on
        /// every other car: the stop-gap table is rolled here at the hit.</summary>
        public CrashStopGap.Ledger Ledger { get; set; }

        static Vector3[] patchPoints = new Vector3[8];

        /// <summary>
        /// Where on the car a contact landed: the contact points taken into the
        /// body box's own frame (CarBody.box), the centre of the patch they
        /// make (CrashStopGap.PatchCentre), and the face that is on. The struck
        /// object's bounds never enter it - a long barrier's bounding box sits
        /// ahead of the car whichever side it was hit on.
        /// </summary>
        Vector3 LocateHit(Collision c, out int zone, out int side)
        {
            var box = shell != null ? shell.box : null;
            Transform frame = box != null ? box.transform : transform;
            Vector3 centre = box != null ? box.center : Vector3.zero;
            Vector3 half = box != null ? box.size * 0.5f : new Vector3(0.88f, 0.65f, 2.15f);
            int n = c.contactCount;
            if (patchPoints.Length < n) patchPoints = new Vector3[n];
            Vector3 weighted = Vector3.zero;
            float w = 0f;
            for (int i = 0; i < n; i++)
            {
                var cp = c.GetContact(i);
                Vector3 p = frame.InverseTransformPoint(cp.point) - centre;
                patchPoints[i] = p;
                float imp = cp.impulse.magnitude;
                weighted += p * imp;
                w += imp;
            }
            WorstHitWeighted = w > 1e-6f ? weighted / w : Vector3.zero;
            Vector3 local = CrashStopGap.PatchCentre(patchPoints, n);
            CrashStopGap.Classify(local, half, out zone, out side);
            return local;
        }
    }
}
