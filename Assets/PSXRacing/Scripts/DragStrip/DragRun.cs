using System;
using System.Collections;
using System.Globalization;
using PSXRacing.City;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PSXRacing
{
    /// <summary>
    /// A RUN AT THE STRIP (dragtree-1225; the owner, 2026-12-25: "driving to the facility, waiting in line to race, then drag
    /// racing"). Nothing is started from a menu: the player drives into a lane, the car in the other lane comes along, both warm
    /// their tires, roll into the beams, the tree comes down, and whoever gets there first wins. LAB "dragtree", default ON: it acts only where the strip stands ("dragstrip").
    ///
    /// STAGING (12-30; the owner on the first version: "It keeps asking me to move slightly forward, then before I can stop, the tree lights
    /// start counting down"). ONE movement: from the last 4 m on the car rolls to the line by itself and stops there, whatever his feet do;
    /// a foot of light is too fine a place for a key, and a stop in the first beam with a second request after it is what nobody understood.
    /// On the line it stands until the tree runs. Then the brake is his clutch: held, the gas only brings up the revs; let go, the car leaves
    /// with the revs there are. The tree never starts out of his stopping: 2.5 s on the line and 1.5 s of brake at least, and the words say
    /// that it is about to. Leaving the beam before green is a red light. By hand (LAB "dragstage") all of it is his own.
    /// The clock is <see cref="DragClock"/>'s. The log has a line for every step ("[DragRun] +12.3 s ...").
    /// </summary>
    [DefaultExecutionOrder(60)]   // behind PlayerCarInput: the pedals are set, the creeping is laid over them
    public sealed class DragRun : MonoBehaviour
    {
        /// <summary>LAB "dragtree": the choice as of the last load.</summary>
        [UnityEngine.Scripting.Preserve]
        public static bool On = Environment.GetEnvironmentVariable("PSX_DRAGTREE") != "0";
        public const string RowId = "dragtree";
        static bool Wanted { get { var r = LabSwitches.Find(RowId); return r != null && r.Present ? r.Chosen : On; } }
        /// <summary>The row as it is chosen now (menus).</summary>
        public static bool Chosen => Wanted;
        /// <summary>LAB "dragstage", live, default OFF: no help in the last metres. The car rolls as his foot lets it, the lamps are all he has,
        /// and past the beam he backs up; nothing is lost by it.</summary>
        [UnityEngine.Scripting.Preserve]
        public static bool ByHand = Environment.GetEnvironmentVariable("PSX_DRAGSTAGE") == "1";
        public const string Place = "COPPERLINE DRAGWAY";

        public static DragRun Active { get; private set; }
        /// <summary>The line in the middle of the HUD, or null.</summary>
        public static string Prompt => Active != null && Active.isActiveAndEnabled ? Active.line : null;
        /// <summary>The small line at the top of the HUD while he is on the grounds: his place in line, his lane, his dial; null anywhere else.</summary>
        public static string Info => Active != null && Active.isActiveAndEnabled && Active.on ? Active.info : null;
        bool on; string info; int infoKey = -1; float best = float.NaN;
        void Head(Vector2 q)
        {
            on = q.x > -578f && q.x < 1240f && Mathf.Abs(q.y) < 232f; if (!on) return;
            int place = DragLine.InLine && DragLine.Active != null ? DragLine.Active.Ahead + 1 : 0, dial = Mathf.RoundToInt(Dial() * 100f), key = (dial * 64 + (lane + 1) * 8 + Mathf.Clamp(place, 0, 7)) * 8 + (meet != null && meet.Live ? 1 + meet.Round : 0);
            if (key == infoKey) return; infoKey = key; string d = "DIAL " + (dial / 100f).ToString("0.00", CI);
            if (meet != null && meet.Live) d = meet.RoundName;   // (no handicap in an event: no dial either)
            info = lane >= 0 ? "LANE " + (lane + 1) + "   " + d : place > 0 ? "LINE: " + (place == 1 ? "1ST" : place == 2 ? "2ND" : place == 3 ? "3RD" : place + "TH") + "   " + d : d;
        }
        /// <summary>What he writes on his window: his best quarter mile here so far, or what the car's power and weight promise.</summary>
        float Dial()
        {
            if (!float.IsNaN(best)) return best; var s = car.activeSpec; if (s == null || s.hp <= 0) return 15f;
            float hp = s.HpAtStage(car.activeTune.power, car.turboKit), lb = Mathf.Max(car.massKg, 500f) * 2.2046f; return 5.825f * Mathf.Pow(lb / Mathf.Max(hp, 30f), 1f / 3f);
        }

        /// <summary>Stopped off the track with a time slip to be had.</summary>
        public static bool AtSlip => Active != null && Active.offer;
        /// <summary>What the touch button says there.</summary>
        public static string Action => Active != null ? Active.action : "SLIP";
        string action = "SLIP";

        public enum Phase { Open, Called, Tree, Run, Done }
        public Phase phase { get; private set; }
        public DragClock clock { get; } = new DragClock();
        public DragRival rival { get; private set; }
        public DragTree tree { get; private set; }
        /// <summary>The player's lane of the four, -1 in none.</summary>
        public int lane { get; private set; } = -1;
        /// <summary>The last run, as the booth prints it.</summary>
        public DragSlip.Sheet Last { get; private set; }

        // ---- shut in the rain (DragWeather) ---------------------------------------------------------------------------------
        /// <summary>Why no one runs here now; No = the strip is open.</summary>
        public DragWeather.Shut shut { get; private set; }
        float shutT, dryT; string shutNext; bool shutKnown;
        /// <summary>For the tools: this weather over the strip, whatever the city has.</summary>
        [NonSerialized] public DragWeather.Shut? ToolShut;
        /// <summary>"THE STRIP IS CLOSED: RAIN", and the next block it runs in.</summary>
        internal string ShutWords => "THE STRIP IS CLOSED: " + DragWeather.Word(shut) + (shutNext != null ? "\nNEXT RUNS: " + shutNext : "");
        /// <summary>Once a second: does the weather let them run? It shuts at the first drops, and opens again when it has been dry for twenty seconds.</summary>
        void Sky(float dt)
        {
            if ((shutT -= dt) > 0f && shutKnown) return; shutT = 1f; bool near = false; var q = new Vector2(-9999f, 0f); if (car != null && car.Body != null) { q = Here(car); near = q.x > -650f && q.x < 1300f && Mathf.Abs(q.y) < 350f; }
            var now = ToolShut ?? DragWeather.Live(near ? site.World(-20f, 0f, DragTree.Foot(site, -20f, 0f)) : (Vector3?)null); dryT = now == DragWeather.Shut.No ? dryT + 1f : 0f;
            if (now != shut && (now != DragWeather.Shut.No || dryT > 20f || !shutKnown))
            {
                var was = shut; shut = now; if (now != DragWeather.Shut.No && was == DragWeather.Shut.No) { int h = TimeOfDay.Current; shutNext = DragWeather.NextWords(RaceHandoff.CalendarDay, DragWeather.SlotOf(h), h); }
                Debug.Log($"[DragRun] the strip is {(now == DragWeather.Shut.No ? "open" : "CLOSED: " + DragWeather.Word(now) + ", next runs " + (shutNext ?? "not known"))}{(shutKnown ? "" : " as he comes")}");
                if (shutKnown && now != DragWeather.Shut.No && was == DragWeather.Shut.No && phase == Phase.Called) { Log("the run is called off"); Say(DragWeather.Word(now) + ": THE RUN IS CALLED OFF\nROLL DOWN THE TRACK AND BACK ON THE RETURN ROAD", 7f); rival.Alone(); Free(); }   // (nobody is sent off on a wet track; a tree that runs is run)
                else if (shutKnown && now == DragWeather.Shut.No) Say("THE TRACK IS DRY: RUNS GO ON", 5f);
            }
            shutKnown = true;
            for (int i = 0; i < 2; i++) { bool idle = !(lane >= 0 && Pair == i && (phase == Phase.Tree || phase == Phase.Run)) && !DragLine.Running(i); if (shut != DragWeather.Shut.No) { if (idle) { tree.Dim(i); tree.Closed(i, DragWeather.Bulbs(shut)); } } else if (boards) tree.Closed(i, ""); }
            if (shut != DragWeather.Shut.No) DragLine.Bulbs(DragWeather.Bulbs(shut)); else if (boards) DragLine.Bulbs(""); boards = shut != DragWeather.Shut.No;
            // (said to whoever turns in at the sign, once a visit)
            if (!near) shutSaid = false; else if (boards && !shutSaid && q.x > -560f && q.x < 900f && Mathf.Abs(q.y) < 170f) { shutSaid = true; Say(Place + " IS CLOSED: " + DragWeather.Word(shut) + (shutNext != null ? "\nNEXT RUNS: " + shutNext : ""), 9f); }
        }
        bool boards, shutSaid;

        public CarController Player => car;
        /// <summary>The drag event he is at (DragMeet); null on any other visit.</summary>
        public DragMeet meet { get; private set; } bool metAsked, metHere;
        /// <summary>Who stands in the other lane next: the event's man, or somebody of about his pace.</summary>
        CarSpec Theirs(bool another) => ToolSpec ?? meet?.Next?.spec ?? DragRival.Pick(car, another ? ++seed : seed);
        void Meets() { var r = meet?.Next; rival.who = r != null && ToolSpec == null ? r.name : null; if (r != null) rival.skill = r.skill; }
        DragSite site; CarController car; PlayerCarInput input; string line; bool offer, unread, ready, was, launched; float readyT, wantT, lostT, stopT, sayT, phaseT; string say; double before; System.Random dice = new System.Random();
        DragSlip page; bool cutting; int seed;
        const float Goal = -0.05f, CreepFrom = 4f, KeepsM = 60f;   // (so far past the beam the lane is still his)
        float blockT, waitT, dudT; bool burns;
        /// <summary>The longest he waits for the other car before a run, in the rows and in the lane together, s: whatever holds it up, then he goes on without it.</summary>
        public const float LimitS = 20f;
        /// <summary>So long he has waited for it.</summary>
        internal float kept;
        internal bool Enough => kept >= LimitS;
        /// <summary>Nobody stands in the other lane: he runs against the clock.</summary>
        public bool solo { get; private set; }
        /// <summary>He has been sent off by the tree since he came.</summary>
        bool ran;
        /// <summary>The weather has shut the strip before he had a run: going home costs him nothing.</summary>
        internal bool WashedOut => shut != DragWeather.Shut.No && !ran;
        /// <summary>The other car is far off, and he waits for it: where nobody looks it is back at once.</summary>
        void Fetch(float dt)
        {
            bool first = lane < 0 && DragLine.First; if (rival == null || lane < 0 && !first || Mathf.Abs(car.forwardSpeed) > 0.6f) return;
            if (rival.job != DragRival.Job.Home && rival.gameObject.activeSelf && !(first && rival.Comes)) return;
            bool was = Enough; kept += dt; if (!was && Enough) { Log("the other car is not there after " + N(kept, "0") + " s: on without it"); if (first) Say("THE OTHER CAR IS HELD UP: GO AHEAD", 3f); }
            if (rival.job != DragRival.Job.Home || kept < 1f) return; var p = rival.car.transform.position; float far = Camera.main != null ? (p - Camera.main.transform.position).magnitude : 1e9f;
            if ((far > 600f || far > 60f && Unseen(p)) && Unseen(site.World(DragRival.WaitAt.x, DragRival.WaitAt.y, 1f))) { Log("the other car is fetched"); rival.Put(DragRival.WaitAt.x, DragRival.WaitAt.y, DragRival.WaitYaw, -1); }
        }
        // the help: the car rolls to the line by itself; both cars stand and the tree is about to run; how long he has stood on the line, and held the brake there
        bool rolling, about; float lineT, brakeT, runT; int steps;
        /// <summary>The least he stands on the line, and holds the brake there, before the tree runs (help on), s; and how long the words say that it is about to.</summary>
        public const float LineLeast = 2.5f, BrakeLeast = 1.5f, SayLeast = 1.2f;

        static readonly CultureInfo CI = CultureInfo.InvariantCulture;

        /// <summary>A new run: nothing of the last one is left.</summary>
        void Fresh()
        {
            clock.Reset(); clock.HeadsUp = false; Wander[0] = Wander[1] = 0f; ready = was = launched = reacted = redSaid = posted = rolling = about = false;
            solo = false; readyT = lineT = brakeT = runT = lostT = stopT = waitT = dudT = 0f; steps = 0; burns = car.GridCanBurn(); tree.Post(Pair, "", "", "", "");
        }

        // ---- the log: one line a step, so that an evening of his can be read ----------------------------------------------
        /// <summary>True the first time in a run.</summary>
        bool First(int step) { if ((steps & 1 << step) != 0) return false; steps |= 1 << step; return true; }
        static string N(double v, string f = "0.00") => v.ToString(f, CI);
        static string Signed(double v) => double.IsNaN(v) ? "?" : v.ToString("+0.000;-0.000", CI);
        void Log(string what) => Debug.Log($"[DragRun] +{N(runT, "0.0")} s, {N(DragRival.FrontAxle(site, car))} m from the line, {N(car.forwardSpeed, "0.0")} m/s: {what}");

        /// <summary>The lamps of both lanes for the small picture beside the words, as the tree itself shows them; mine: 0 the left column, 1 the right one. False: no picture now.</summary>
        public static bool Lamps(out DragClock.Lamp left, out DragClock.Lamp right, out int mine)
        {
            left = right = DragClock.Lamp.None; mine = 0; var a = Active; if (a == null || !a.isActiveAndEnabled || !a.picture || a.lane < 0) return false;
            double now = Time.timeAsDouble; left = a.clock.Shown(0, now); right = a.clock.Shown(1, now); mine = a.Mine; return true;
        }
        bool picture;
        /// <summary>From the last metres on until he has read his start.</summary>
        bool Picture(float x)
        {
            if (phase == Phase.Called) return x > -CreepFrom && x < 3f; if (phase != Phase.Tree && phase != Phase.Run) return false;
            var me = clock.lane[Mine]; return !me.Gone && me.Out == null || me.Gone && Time.timeAsDouble < Math.Max(clock.Green, me.Left) + 2.0;
        }

        /// <summary>The strip stands (behind the loading screen): its lamps, its boards and the other car.</summary>
        public static void Begin(DragSite site, Transform under, Material lens, Material black)
        {
            if (!Wanted || site == null || lens == null) return;
            var go = new GameObject("Drag run"); go.transform.SetParent(under, false); var me = go.AddComponent<DragRun>(); me.site = site;
            me.tree = new DragTree(site, go.transform, lens, black); me.seed = unchecked((int)DateTime.Now.Ticks) & 0xffff; Active = me; me.Rival();
            DragLine.Begin(site, me, under, lens, black);
        }
        void OnDestroy() { if (Active == this) { Active = null; GaugeLook.LaunchBand(0f, 0f, false); } }

        float retry;
        bool Rival()
        {
            if (rival != null) return true;
            if (Time.unscaledTime < retry) return false; retry = Time.unscaledTime + 5f;
            if (car == null) { car = CityMode.Instance != null ? CityMode.Instance.player : null; if (car == null) return false; input = car.GetComponent<PlayerCarInput>(); }
            if (!metAsked) { metAsked = true; meet = DragMeet.Begin(); }
            var spec = Theirs(false); if (spec == null) { Debug.LogWarning("[DragRun] no car found for the other lane"); return false; }
            rival = DragRival.Make(site, car, spec, transform); if (rival == null) return false; Meets();
            rival.Put(DragRival.WaitAt.x, DragRival.WaitAt.y, DragRival.WaitYaw, -1); if (shut != DragWeather.Shut.No) rival.gameObject.SetActive(false);   // (nobody waits for a run in the rain)
            Debug.Log($"[DragRun] in the other lane: {spec.name}, {spec.hp} hp, {spec.kg} kg");
            return true;
        }

        int Mine => lane & 1;
        int Other => 1 - Mine;
        int Pair => lane >> 1;
        float LaneT => DragSite.Lanes[lane];

        // ---- the clock: after every physics step -----------------------------------------------------------------------
        void FixedUpdate()
        {
            if (car == null || car.Body == null) return;
            double now = Time.fixedTimeAsDouble, then = before > 0 && now - before < 0.2 ? before : now - Time.fixedDeltaTime; before = now;
            if (lane < 0) return;
            double x = DragRival.FrontAxle(site, car); var q = Here(car);
            clock.Step(Mine, then, now, Mathf.Abs(q.y - LaneT) < 6f ? x : double.NaN, DragRival.FrontRadius(car));
            bool his = !solo && rival != null && rival.lane == (lane ^ 1) && !rival.Ready && rival.job != DragRival.Job.Home;
            clock.Step(Other, then, now, his ? DragRival.FrontAxle(site, rival.car) : double.NaN, rival != null ? DragRival.FrontRadius(rival.car) : 0.31);
            Rules(now, q);
        }
        Vector2 Here(CarController c) { var p = c.Body.position; return site.Strip(p.x, p.z); }

        void Rules(double now, Vector2 q)
        {
            var me = clock.lane[Mine]; var him = clock.lane[Other]; float dt = Time.fixedDeltaTime; phaseT += dt; runT += dt;
            switch (phase)
            {
                case Phase.Called:
                    if (rival != null) rival.MayStage = me.Pre || me.Staged; bool there = solo || rival != null && rival.InBeams;
                    bool held = me.Staged && car.OnMark && car.GridNoBurn, on = held && ready;
                    if (me.Pre && First(0)) Log("in the first beam");
                    if (held && First(1)) Log("ON THE LINE");
                    if (on && brakeT <= 0f && First(2)) Log($"holds the brake, {N(lineT)} s after the line");
                    if (!on && held && brakeT > 0f && First(3)) Log($"let go of the brake before the tree, after {N(brakeT)} s");
                    if (!solo && there && First(4)) Log("the other car is on the line");
                    if (held && !there && (kept += dt) >= LimitS && (kept >= LimitS + 8f || rival == null || rival.job <= DragRival.Job.ToBox)) { solo = there = true; Log("the other car does not come: he runs alone"); if (rival != null) rival.Stand(); }   // (a car that is in the box already gets eight seconds more)
                    lineT = held ? lineT + dt : 0f; brakeT = on ? brakeT + dt : 0f;
                    bool both = on && there && DragLine.TreeFree(Pair);
                    // (12-30: the tree must never come out of his stopping. He has stood on the line, his foot has been on the brake, and the words have told him)
                    if (both && readyT <= 0f)
                    {
                        float some = (float)dice.NextDouble(); wantT = ByHand ? 0.6f + 0.8f * some : Mathf.Max(SayLeast, Mathf.Max(LineLeast - lineT, BrakeLeast - brakeT)) + 0.1f + 0.5f * some;
                        if (First(5)) Log($"both ready, the tree in {N(wantT)} s");
                    }
                    readyT = both ? readyT + dt : 0f; about = both;
                    if (both && readyT > wantT)
                    {
                        clock.Drop(now); meet?.Runs(); if (solo) him.Out = DragSlip.Nobody; else rival.Tree(clock.Green); kept = 0f; ran = true; Next(Phase.Tree); about = false;
                        Log($"THE TREE RUNS, green in {N(clock.Green - now)} s; {N(lineT)} s after the line, {N(brakeT)} s after the brake");
                    }
                    break;
                case Phase.Tree:
                case Phase.Run:
                    if (phase == Phase.Tree && (me.Gone || him.Gone)) Next(Phase.Run);
                    if (!solo && rival != null && !double.IsNaN(rival.WentAt) && First(6)) Log($"the other car moves off at {Signed(rival.WentAt - clock.Green)} s from green");
                    if (him.Gone && !reacted) { reacted = true; rival.Reacted(clock.Reaction(Other)); Log($"the other car is out of the beam at {Signed(clock.Reaction(Other))} s from green{(him.Red ? ": RED LIGHT" : "")}"); }
                    if (me.Gone && First(7)) Log($"HE is out of the beam at {Signed(clock.Reaction(Mine))} s from green{(me.Red ? ": RED LIGHT" : "")}, {N(car.LaunchedAtRPM, "0")} rpm");
                    if (me.Red && !redSaid) { redSaid = true; Say("RED LIGHT", 2.5f); }
                    if (!me.Gone && now > clock.Green + 8.0) { me.Out = "NEVER LEFT"; if (car.OnMark) car.GridRelease(); car.GridNoBurn = false; }
                    if (me.Out == null && !me.Finished && Mathf.Abs(q.y - LaneT) > 4.63f) me.Out = "CROSSED INTO THE OTHER LANE";
                    if (me.Gone && !me.Finished) Wander[Mine] = Mathf.Max(Wander[Mine], Mathf.Abs(q.y - LaneT));
                    if (rival != null && him.Gone && !him.Finished)
                    {
                        float off = Mathf.Abs(Here(rival.car).y - DragSite.Lanes[lane ^ 1]); Wander[Other] = Mathf.Max(Wander[Other], off);
                        if (him.Out == null && off > 4.63f) him.Out = "CROSSED INTO THE OTHER LANE";
                    }
                    stopT = me.Gone && !me.Finished && Mathf.Abs(car.forwardSpeed) < 1f ? stopT + dt : 0f; if (me.Out == null && stopT > 5f) me.Out = "DID NOT FINISH";
                    if (him.Out == null && !him.Finished && (rival == null || rival.Stopped || now > clock.Green + 60.0)) him.Out = "DID NOT FINISH";
                    if (me.Finished && !posted) { posted = true; Post(); }
                    if (clock.Over) { Finish(); Next(Phase.Done); }
                    break;
            }
        }
        /// <summary>How far each car of the last run got from the middle of its lane, m.</summary>
        public readonly float[] Wander = new float[2];
        bool reacted, redSaid, posted;
        void Next(Phase p) { phase = p; phaseT = 0f; }

        void Finish()
        {
            Post(); int w = clock.Winner; Last = DragSlip.Print(clock, Mine, car.activeSpec, rival != null && !solo ? rival.spec : null, lane); unread = true; told = false; { var l = clock.lane[Mine]; if (l.Finished && !(l.Et(DragClock.B1320) >= best)) best = (float)l.Et(DragClock.B1320); if (l.Finished && l.Out == null) DragVisit.Offer(l.Et(DragClock.B1320), l.QuarterMph, car.activeSpec != null ? car.activeSpec.name : ""); }
            Debug.Log("[DragRun] " + Last.OneLine);
            string round = meet != null && meet.Live ? meet.Over(clock, Mine, solo) : null; if (round != null) { int nl = Last.Verdict.IndexOf('\n'); Say((nl >= 0 && !double.IsNaN(Last.et) ? Last.Verdict.Substring(0, nl + 1) : "") + round, 6f); return; }
            Say(Last.Verdict, 6f);
        }
        void Post() => Board(tree, Pair, clock);
        /// <summary>A run's times on the board of its side.</summary>
        internal static void Board(DragTree tree, int pair, DragClock clock)
        {
            string Et(int i) { var l = clock.lane[i]; return l.Red && !l.Finished ? "RED" : l.Finished ? l.Et(DragClock.B1320).ToString("0.000", CI) : ""; }
            string V(int i) => clock.lane[i].Finished ? clock.lane[i].QuarterMph.ToString("0.00", CI) : "";
            tree.Post(pair, "L" + Et(0).PadLeft(6), V(0), "R" + Et(1).PadLeft(6), V(1));
        }

        // ---- every frame ------------------------------------------------------------------------------------------------
        /// <summary>A measuring run's hand on the pedals, in the player's place.</summary>
        [NonSerialized] public Action Tool;
        /// <summary>A measuring run's choice for the other lane; null in the game.</summary>
        [NonSerialized] public CarSpec ToolSpec;
        Action frame;
        void Update() => DragPace.Run("the run", frame ??= Frame);
        void Frame()
        {
            picture = false; if (cutting && input != null) input.inputEnabled = false;   // (the city hands him the wheel 1.6 s after its start, black or not)
            Sky(Time.deltaTime); if (!Rival() || cutting) return;
            int seat = DragVisit.TakeSeat(); if (seat != 0) { StartCoroutine(Cut(shut != DragWeather.Shut.No ? To.Pits : seat == DragVisit.AtTree ? To.Tree : To.Line, arrive: true)); return; }   // (chosen in a menu: he begins here; in the pits, does the weather shut the strip)
            Tool?.Invoke();
            var q = Here(car);
            // (he has driven here himself for an event of this block; or he has come round into the line and the car there is the one he has just beaten: the next one, behind a short black)
            if (on && !metHere && shutKnown) { metHere = true; if (meet == null && phase == Phase.Open && shut == DragWeather.Shut.No) { meet = DragMeet.Arrive(); if (meet != null) Say(meet.ev.name + ": YOU ARE EXPECTED\nGET IN LINE", 6f); } }
            if (meet != null && meet.swap && meet.Live && phase == Phase.Open && (DragLine.InLine || lane >= 0) && shut == DragWeather.Shut.No) { StartCoroutine(Cut(To.Line)); return; }
            Sleep(q);
            float x = (float)DragRival.FrontAxle(site, car), dt = Time.deltaTime;
            Lane(q, x, dt); if (phase == Phase.Open) Fetch(dt);
            if (lane >= 0)
            {
                Pedals(x); double now = Time.timeAsDouble; bool over = clock.Running && now > clock.Green + 6.0;   // (the tree goes dark for the next pair)
                if (over) tree.Dim(Pair); else { tree.Show(Pair, 0, clock.Shown(0, now)); tree.Show(Pair, 1, clock.Shown(1, now)); }
                picture = !over && Picture(x);
            }
            tree.Tick(dt);
            Mark(); Head(q);
            Words(q, x, dt);
        }

        /// <summary>Far from the strip the other car sleeps, and it never drives where the city has no ground under it.</summary>
        void Sleep(Vector2 q)
        {
            var w = CityWorld.Active; if (rival == null || w == null) return; var go = rival.gameObject;
            bool Ground(Vector3 p) => w.TileLive(new Vector2(p.x, p.z));
            float away = new Vector2(q.x + 40f, q.y).magnitude;
            if (go.activeSelf && rival.job == DragRival.Job.Home && q.x > -125f && q.x < 0f && Mathf.Abs(q.y) < 125f && Camera.main != null) rival.Hurry(Camera.main.transform.position, Camera.main.transform.forward);
            if (go.activeSelf)
            {
                rival.Rest(rival.Waiting && away > (rival.Resting ? 380f : 420f) && rival.Still);   // (seen from far off he only stands there)
                bool lost = !Ground(rival.car.transform.position); if (!lost && !(rival.Waiting && away > DragLine.SeenM + 60f)) return;
                rival.Rest(false); if (!rival.Waiting) rival.Put(DragRival.WaitAt.x, DragRival.WaitAt.y, DragRival.WaitYaw, -1);
                go.SetActive(false);
            }
            else if (away < DragLine.SeenM && shut == DragWeather.Shut.No && (away > 200f || Unseen(site.World(DragRival.WaitAt.x, DragRival.WaitAt.y, 99f))) && Ground(site.World(DragRival.WaitAt.x, DragRival.WaitAt.y, 0f))) { var clock = DragPace.Begin(); go.SetActive(true); rival.Put(DragRival.WaitAt.x, DragRival.WaitAt.y, DragRival.WaitYaw, -1); DragPace.End("the car of the other lane woken", clock); }   // (before he can see the place)
        }

        bool Facing => Vector3.Dot(car.transform.forward, site.Down) > 0.8f;

        void Lane(Vector2 q, float x, float dt)
        {
            if (phase == Phase.Open)
            {
                if (shut != DragWeather.Shut.No) { if (lane >= 0) Free(); return; }
                // (12-29: the lane is his as soon as he stands in it, also while the other car is still on its way back. Without that the line sent a pair
                // to his side, it could not start with him there, and he was never called: they waited for each other for good)
                int at = -1;
                if (rival != null && Facing && x > -46f) for (int i = 0; i < 4 && at < 0; i++)
                {
                    float off = Mathf.Abs(q.y - DragSite.Lanes[i]);
                    if (off < 3.4f && x > (off < 1.8f ? -34f : -24f) && x < (lane == i ? KeepsM : -0.4f)) at = i;
                }
                if (at >= 0 && lane != at && !DragLine.LaneOpen(at >> 1))
                {
                    // a pair has this side already: they go first. Is he in front of them, they go round again (behind his back, not before his eyes)
                    blockT = Mathf.Abs(car.forwardSpeed) < 0.6f ? blockT + dt : 0f; bool behindHim = q.x > -12f && DragLine.InFront(q, Vector2.right, 2.3f) > 40f;
                    if (blockT > 8f && behindHim && DragLine.TreeFree(at >> 1)) { DragLine.MakeRoom(at, true); blockT = 0f; }
                    at = -1;
                }
                else blockT = 0f;
                if (at != lane) { if (lane >= 0) tree.Dim(Pair); lane = at; clock.Reset(); waitT = 0f; }
                // (he waits for it: the other car does not drive the whole mile home before his eyes are off it, and after LimitS he runs without it: Fetch)
                bool here = rival.Ready && rival.gameObject.activeSelf; if (lane < 0 || x > -0.4f || !here && !Enough) return;
                Fresh(); if (here) { rival.Call(lane ^ 1); kept = Mathf.Min(kept, 12f); } else { solo = true; Log("nobody for the other lane: he runs alone"); }
                Next(Phase.Called); Called();
                return;
            }
            if (phase == Phase.Called)
            {
                // (12-29: past the beam he backs up, as the words say, and the other car waits. Sent off at 1.5 m he had nobody to race for two minutes)
                bool gone = x > (ByHand ? 9f : 30f) || ByHand && x > 1.5f && car.forwardSpeed > 5f, left = x < -50f || Mathf.Abs(q.y - LaneT) > 5f || !Facing && Mathf.Abs(car.forwardSpeed) > 1f;
                lostT = gone || left ? lostT + dt : 0f;
                if (gone && lostT > 0.3f || lostT > 2f)
                {
                    Log(gone ? "he went through before the tree ran" : "he left the lane before the tree ran"); if (gone) Say("THE TREE HAD NOT STARTED\nCOME ROUND AGAIN", 5f);
                    int mine = lane; rival.Alone(); Free(); if (gone) lane = mine;   // (does he back up instead, it is still his)
                    return;
                }
                // (whatever holds the other car up on its way in, he does not stand in the beam for good: it is set down behind him, where nobody looks)
                waitT = clock.lane[Mine].Staged && car.OnMark ? waitT + dt : 0f; float o = DragSite.Lanes[lane ^ 1];
                bool late = !solo && rival.job == DragRival.Job.ToBox && waitT > 8f && Here(rival.car).x < -26f;
                if (late && Unseen(rival.car.transform.position) && Unseen(site.World(-24f, o, 1f))) { rival.Put(-24f, o, 0f, lane ^ 1); waitT = 0f; }
                return;
            }
            // after the run the lane is his until he is off the track
            if (phase == Phase.Done && (Mathf.Abs(q.y) > 19.5f || x < -20f) ) Free();
        }
        /// <summary>Behind the camera, or well beside its picture.</summary>
        internal static bool Unseen(Vector3 p) { var c = Camera.main; if (c == null) return true; var v = c.WorldToViewportPoint(p); return v.z < -3f || v.z > 0f && (v.x < -0.3f || v.x > 1.3f); }
        /// <summary>He stands staged, and it is not his foot that keeps the tree from running.</summary>
        bool HeldUp => waitT > 40f && !DragLine.TreeFree(Pair);
        void Free() { if (lane >= 0) tree.Dim(Pair); lane = -1; clock.Reset(); car.GridNoBurn = false; if (car.OnMark) car.GridRelease(); Next(Phase.Open); }

        /// <summary>He stands in his lane as one stands there who wants to run: he has no use for the reverse gear.</summary>
        bool Straight => Vector3.Dot(car.transform.forward, site.Down) > 0.97f && Mathf.Abs(Here(car).y - LaneT) < 1.6f;

        // ---- his pedals before the start ----------------------------------------------------------------------------------
        void Pedals(float x)
        {
            // (until HE has left, not until somebody has: the other car away first, and his foot did nothing for the eight seconds to NEVER LEFT)
            if (phase != Phase.Called && phase != Phase.Tree && !(phase == Phase.Run && !clock.lane[Mine].Gone && clock.lane[Mine].Out == null)) return;
            bool brake = car.brakeInput > 0.25f || car.handbrakeInput, gas = car.throttleInput > 0.05f; float v = car.forwardSpeed; car.Converter = false;   // (12-30: up here the help does the walking; an automatic's own creep would push it past the beam)
            if (car.OnMark && car.GridNoBurn)   // standing in the beams
            {
                bool staged = Mathf.Abs(x) < DragClock.HalfTire(DragRival.FrontRadius(car)); if (brake) was = true;
                ready = brake && staged;
                if (phase == Phase.Called && !ByHand)   // (with the help he stands until the tree runs, whatever his feet do: nobody starts by a slip of the foot)
                {
                    if (!staged) { car.GridRelease(); car.GridNoBurn = ready = was = false; }   // (pushed out of the beam: it rolls in once more)
                    return;
                }
                if (brake || !gas || !was) return;
                // let go: the car leaves; by hand before the tree runs, or only pre-staged, it rolls on
                if (staged && (phase != Phase.Called || !ByHand)) { car.GridGo(); launched = true; } else { car.GridRelease(); was = false; }
                car.GridNoBurn = ready = false;
                return;
            }
            if (x < -CreepFrom)   // the burnout box: gas with the brake (the lever on a front drive)
            {
                rolling = false; bool burn = brake && car.throttleInput > 0.25f;
                if (burn && Mathf.Abs(v) < 0.6f && x > -26f) car.GridHold();
                else if (car.OnMark && !burn) car.GridRelease();
                dudT = car.OnMark && !car.GridBurning && car.throttleInput > 0.8f ? dudT + Time.deltaTime : dudT; if (dudT > 3f) burns = false;   // (full revs and no wheel turns: he need not try on)
                // (12-29: a front drive with gas and lever still at a walk pulled through its lever, burned nothing and went through the beam. The help
                // stops him first, then he burns; and nobody comes to the last metres faster than it can stop him there)
                // (12-30: the same key brakes and is the reverse gear. Who stopped here on the brake to read, and stayed on it, backed away from the line)
                if (!ByHand && brake && !gas && x > -26f && car.Grid == CarController.GridPhase.Off && Mathf.Abs(v) < 0.12f && Straight) { car.brakeInput = 0f; car.handbrakeInput = true; return; }
                if (ByHand || x < -46f || car.Grid != CarController.GridPhase.Off || v < 0.3f) return;
                float most = burn && x > -26f ? 0f : Mathf.Sqrt(9f + 2f * 3f * (-CreepFrom - x));
                if (v > most + 0.05f) { car.throttleInput = 0f; car.brakeInput = Mathf.Max(car.brakeInput, most > 0f ? Mathf.Clamp01(0.05f + (v - most) * 0.3f) : 0.8f); }
                return;
            }
            if (ByHand)
            {
                double half = DragClock.HalfTire(DragRival.FrontRadius(car)); bool inBeam = Math.Abs(x) < half || Math.Abs(x + DragClock.PreStageBack) < half;
                if (!launched && brake && inBeam && car.Grid == CarController.GridPhase.Off && Mathf.Abs(v) < 0.12f) { car.GridHold(); car.GridNoBurn = true; was = true; ready = false; }   // (stopped in a beam on the brake: his foot stays there, and it is no reverse gear)
                return;
            }
            // THE LAST METRES ARE ONE MOVEMENT (12-30). He comes rolling, or gives gas once: from there to the line the car drives itself and stops itself.
            // A brake on the way only makes it slower. It used to hold the car in the first beam and ask him for a touch more, again and again
            if (x > 0.14f) rolling = false;
            if (launched || car.Grid != CarController.GridPhase.Off || x > 0.14f) return;
            if (v < -0.1f) return;   // (he rolls back: his feet are his own)
            if (!rolling)
            {
                if (v < 0.3f && (!gas || brake)) { if (brake) { car.throttleInput = car.brakeInput = 0f; car.handbrakeInput = true; } return; }   // (he stands: a held brake is no reverse gear so close to the line)
                rolling = true; if (First(8)) Log($"rolls to the line by itself from here (gas {N(car.throttleInput)}, brake {brake})");
            }
            float left = Goal - x;
            if (left < 0.04f && v < 0.6f) { car.GridHold(); car.GridNoBurn = true; was = ready = false; return; }
            float want = Mathf.Max(0.12f, Mathf.Min(DragRival.Creep(left), brake ? 1.4f : 3f)); car.handbrakeInput = false; if (car.currentGear < 1) car.currentGear = 1;
            bool fast = v > want + 0.05f; car.brakeInput = fast ? Mathf.Clamp01(0.05f + (v - want) * 0.3f) : 0f; car.throttleInput = fast ? 0f : Mathf.Clamp01((want - v) * 0.4f + 0.08f);
        }

        /// <summary>For the log: who races whom, and how he stages.</summary>
        void Called()
        {
            string Car(CarSpec s) => s == null ? "?" : $"{s.id} ({s.hp} hp, {s.kg} kg, {s.drv})";
            Log($"called into lane {lane + 1}, {Car(car.activeSpec)}, engine at {N(car.faultAccelMult * 100f, "0")} %, against {Car(rival != null ? rival.spec : null)}, {(ByHand ? "stages by hand" : "the help stages")}");
        }

        /// <summary>The revs his car leaves best from, on the rev counter while he is staged.</summary>
        void Mark()
        {
            bool on = car.OnMark && car.GridNoBurn; if (on) car.GridMarkStep(); on = on && car.LaunchKnown;
            if (on || marked) GaugeLook.LaunchBand(car.LaunchLo, car.LaunchHi, on); marked = on;
        }
        bool marked;
        /// <summary>LaunchGrid.Mark asks here first (the old gauges).</summary>
        public static bool Band(out float lo, out float hi)
        {
            bool on = Active != null && Active.marked; lo = on ? Active.car.LaunchLo : 0f; hi = on ? Active.car.LaunchHi : 0f; return on;
        }

        // ---- the words ----------------------------------------------------------------------------------------------------
        internal void Say(string s, float seconds) { say = s; sayT = seconds; }
        /// <summary>The tools read the words of another hand: 0 keyboard, 1 pad, 2 touch.</summary>
        internal static int ToolHands = -1;
        static int Hands => ToolHands >= 0 ? ToolHands : TouchControls.Showing ? 2 : Gamepad.current != null ? 1 : 0;
        string Stop => Hands == 1 ? "LT" : "BRAKE";
        string TheBrake => Hands == 1 ? "LT" : "THE BRAKE";
        string Gas => Hands == 1 ? "RT" : "GAS";
        bool walks;   // (he still rolls: with some slack, or the words change four times a second as he brakes)
        string Burn { get { float f = car.frontDriveShare; return !burns || f > 0.001f && f < 0.999f ? null : (walks && !car.OnMark ? "STOP, THEN " : "") + Gas + " + " + (f > 0.999f ? (Hands == 1 ? "B" : "HANDBRAKE") : Stop) + ": WARM THE TIRES"; } }
        bool told;

        void Words(Vector2 q, float x, float dt)
        {
            offer = false;
            if (page != null && page.IsOpen || board != null && board.IsOpen) { line = null; return; }
            if (sayT > 0f) { sayT -= dt; line = say; return; }
            { float a = Mathf.Abs(car.forwardSpeed); walks = walks ? a > 0.3f : a > 1.2f; }
            line = null; bool standing = Mathf.Abs(car.forwardSpeed) < 0.6f && (input == null || input.inputEnabled) && !PauseMenu.IsOpen;
            switch (phase)
            {
                case Phase.Called:
                    if (HeldUp && standing) { line = "ANOTHER PAIR IS STILL ON THE TRACK"; Skip(); }
                    else if (car.OnMark && car.GridNoBurn)
                        line = ByHand ? (!clock.lane[Mine].Staged ? "PRE-STAGED. A TOUCH FARTHER" : !was ? "STAGED\nHOLD " + TheBrake + ", BRING UP THE REVS" : !ready ? "HOLD " + TheBrake : "LET GO OF " + TheBrake + " ON GREEN")
                             : !ready ? (solo ? "NOBODY IN THE OTHER LANE: YOU RUN ALONE\nHOLD " : "YOU ARE ON THE LINE\nHOLD ") + TheBrake + ", BRING UP THE REVS"
                             : about ? "GET READY: THE TREE IS ABOUT TO START\nKEEP HOLDING " + TheBrake + " UNTIL GREEN"
                             : solo || rival.InBeams ? "YOU ARE ON THE LINE\nANOTHER PAIR IS STILL ON THE TRACK" : "YOU ARE ON THE LINE\nTHE OTHER CAR IS ON ITS WAY";
                    else if (x < -CreepFrom) line = !car.GridBurning ? (Burn != null && car.TireHeat < 0.6f && x > -26f ? Burn + "\nTHEN ROLL UP TO THE TREE" : "ROLL UP TO THE TREE") : null;
                    else line = x > 0.15f ? "THROUGH THE BEAM: BACK UP" : ByHand ? (clock.lane[Mine].Pre ? "PRE-STAGED. A TOUCH FARTHER" : "ROLL UP SLOWLY. TOP LAMPS = PRE-STAGED")
                             : rolling ? "ROLLING TO THE LINE: THE CAR STOPS BY ITSELF" : "A LITTLE " + Gas + ": THE CAR ROLLS TO THE LINE BY ITSELF";
                    return;
                case Phase.Tree:
                case Phase.Run:
                    // (what he must do now, and above it, if it is so, that the other one has thrown the race away: he only has to wait for his own green)
                    var me = clock.lane[Mine]; var him = clock.lane[Other]; double now = Time.timeAsDouble;
                    if (him.Red && now < him.Left + 3.0) line = "THE OTHER CAR LEFT EARLY: RED LIGHT";
                    if (me.Gone || me.Out != null) return;
                    string todo = now < clock.Green ? (ByHand ? null : "WAIT FOR GREEN, THEN LET GO OF " + TheBrake) : !ByHand || now > clock.Green + 0.8 ? "GREEN: LET GO OF " + TheBrake + ", " + (Hands == 1 ? "PRESS " : "") + Gas : null;
                    if (todo != null) line = line == null ? todo : line + "\n" + todo;
                    return;
                case Phase.Done:   // (an event does not make him drive the half mile back: the ladder, and the next round, from wherever he stops past the line)
                    if (meet != null && unread && x > DragSite.QuarterMile) { if (standing) Sheet(); else line = "SLOW DOWN AND STOP\nTHE LADDER IS NEXT"; }
                    return;
                case Phase.Open:
                    if (shut != DragWeather.Shut.No)
                    {
                        bool visit = DragVisit.Visiting && standing && !(unread && Near(q) && Mathf.Abs(q.y) > 19.5f);
                        if (visit || DragLine.InLine) line = DragWeather.Word(shut) + ": NO RUNS UNTIL THE TRACK IS DRY\n" + (shutNext != null ? "NEXT RUNS: " + shutNext : visit ? "WAIT, OR GO HOME" : "WAIT, OR DRIVE OFF");
                        else if (q.x > -70f && q.x < 60f && q.y > -110f && q.y < 24f) line = ShutWords;   // (in the rows, or before the tree)
                        // (he came by the menu, so there is no road home to drive: one press, and nothing is lost by it)
                        if (visit) { offer = true; action = "LEAVE"; line += "\n" + (Hands == 2 ? "TAP LEAVE" : Hands == 1 ? "PRESS X / A" : "PRESS F") + " - GO HOME" + (meet != null && meet.Live ? ", YOUR ENTRY IS PAID BACK" : WashedOut ? ", IT COSTS YOU NOTHING" : ""); if (Used()) { Log("he goes home from the rain delay" + (WashedOut ? ", without a run: it costs nothing" : "")); PauseMenu.EndDrive(); } }
                        if (line != null) return;
                    }
                    else if (Facing && q.x > -46f && q.x < (lane >= 0 ? KeepsM : 0f) && Mathf.Abs(q.y) < 18f && rival != null)
                        line = lane >= 0 && x > 0.15f ? "THROUGH THE BEAM: BACK UP" : !rival.Ready ? "THE OTHER CAR IS ON ITS WAY BACK" : lane < 0 && x > -20f && !DragLine.LaneOpen(q.y < 0f ? 0 : 1) ? "A PAIR IS ON THIS SIDE: WAIT, OR TAKE THE OTHER ONE" : null;
                    string wait = DragLine.Words(out bool skip);
                    if (wait != null)
                    {
                        line = wait; if (skip && standing && rival != null) Skip();
                        return;
                    }
                    if (line != null && standing) { Skip(); return; }   // (12-29: in a lane too, with nobody to race yet)
                    if (meet != null && unread && Near(q) && (Mathf.Abs(q.y) > 19.5f || x > DragSite.QuarterMile)) { if (standing) Sheet(); else line = "SLOW DOWN AND STOP\nTHE LADDER IS NEXT"; return; }
                    if (unread && !told && Mathf.Abs(q.y) > 19.5f) { told = true; Say("TIME SLIP: STOP AT THE BOOTH ON THE RETURN ROAD", 5f); }
                    if (unread && standing && Mathf.Abs(q.y) > 19.5f && Near(q))
                    {
                        offer = true; action = "SLIP"; line = (Hands == 2 ? "TAP SLIP" : Hands == 1 ? "PRESS X / A" : "PRESS F") + " - TIME SLIP";
                        if (Used()) OpenSlip();
                    }
                    return;
            }
        }
        void Skip() { offer = true; action = "SKIP"; line += "\n" + (Hands == 2 ? "TAP SKIP" : Hands == 1 ? "PRESS X / A" : "PRESS F") + " - GO STRAIGHT TO THE START"; if (Used()) StartCoroutine(Cut(To.Tree)); }
        bool Near(Vector2 q) => q.x > -200f && q.x < 1200f && Mathf.Abs(q.y) < 240f;
        /// <summary>The tools press the button of the offer.</summary>
        internal static bool ToolPress;
        static bool Used()
        {
            if (ToolPress) { ToolPress = false; return true; }
            var kb = Keyboard.current; if (kb != null && kb.fKey.wasPressedThisFrame) return true;
            var pad = Gamepad.current; if (pad != null && pad.buttonSouth.wasPressedThisFrame) return true;
            var touch = TouchControls.Instance; return touch != null && touch.Visible && touch.ActionPressed;
        }

        // ---- the ladder of an event (DragBoard) ------------------------------------------------------------------------------
        DragBoard board;
        void Sheet() { offer = true; action = "LADDER"; line = (Hands == 2 ? "TAP LADDER" : Hands == 1 ? "PRESS X / A" : "PRESS F") + " - " + (meet.Live ? "THE LADDER AND " + (meet.Round == 0 ? "ROUND 1" : "THE " + meet.RoundName) : "THE LADDER"); if (Used()) OpenLadder(); }
        public DragBoard LadderPage => board;
        public void OpenLadder()
        {
            if (meet == null || cutting) return; if (board == null) board = gameObject.AddComponent<DragBoard>(); if (board.IsOpen) return;
            unread = offer = false; if (input != null) input.inputEnabled = false; car.handbrakeInput = true; bool here = DragLine.InLine && !meet.swap;
            board.onClosed = () => { if (input != null) input.inputEnabled = true; car.handbrakeInput = false; };
            board.next = () => { if (!here) StartCoroutine(Cut(To.Line)); }; board.slip = Last != null ? () => OpenSlip(OpenLadder) : (Action)null; board.home = DragVisit.Visiting ? PauseMenu.EndDriveAsked : (Action)null; board.stay = () => StartCoroutine(Cut(To.Pits));
            board.Open(meet);
        }

        // ---- the slip, and the short ways from it ----------------------------------------------------------------------------
        public void OpenSlip() => OpenSlip(null);
        /// <param name="back">From the ladder of an event: the slip has the way back to it, and no other.</param>
        void OpenSlip(Action back)
        {
            if (Last == null || cutting) return;
            if (page == null) { page = gameObject.AddComponent<DragSlip>(); }
            if (page.IsOpen) return;
            unread = false; offer = false; if (input != null) input.inputEnabled = false; car.handbrakeInput = true;
            page.onClosed = () => { if (input != null) input.inputEnabled = true; car.handbrakeInput = false; };
            page.again = () => StartCoroutine(Cut(To.Tree)); page.toLine = () => StartCoroutine(Cut(To.Line)); page.toPits = () => StartCoroutine(Cut(To.Pits)); page.leave = DragVisit.Visiting ? PauseMenu.EndDrive : (Action)null;
            page.back = back; page.Open(Last);
        }

        enum To { Line, Tree, Pits }
        const float PitsS = 150f, PitsT = -158f, PitsYaw = 150f;   // (his own place between the parked cars, DragCut.KeptFree)
        /// <summary>Behind a black screen: to the lane again, into the line or to his place in the pits; the other car with him, and now and then another
        /// one. arrive: the drive begins here; it is black at once, until the ground round him and the cars of the line are there.</summary>
        IEnumerator Cut(To to, bool here = false, bool arrive = false)
        {
            bool toRun = to == To.Tree;
            if (cutting) yield break; cutting = true; line = null; if (input != null) input.inputEnabled = false;
            var c = LifeSim.MenuKit.Canvas(transform, "Drag cut", 200); var black = LifeSim.MenuKit.Panel(c.transform, "Black", Color.black).GetComponent<Image>();
            for (float t = 0f; t < 0.2f && !arrive; t += Time.unscaledDeltaTime) { black.color = new Color(0f, 0f, 0f, t / 0.2f); yield return null; }
            black.color = Color.black; yield return null;
            int into = Last != null ? Last.lane : 1; Free(); if (toRun) into = DragLine.MakeRoom(into, here);
            // (from the far end the start may have left the city's ring: its ground first)
            var w = CityWorld.Active; if (w != null) w.EnsureRing(site.World(-40f, 0f, 0f), 1); for (int i = 0; i < 3; i++) yield return null;
            float inT = -100f, inS = -52f; bool pair = false;
            if (arrive) for (float w0 = Time.unscaledTime; Time.unscaledTime - w0 < 6f && DragLine.Filling;) yield return null;
            if (to == To.Line && DragLine.Seat(arrive ? 1 + (seed & 1) : 1, out float free)) { inT = free; inS = -50.15f; pair = true; }   // (the left row: the other car stands in the right one, as with every pair)
            rival.gameObject.SetActive(true); rival.Wear(Theirs(true)); Meets(); if (meet != null) meet.swap = false;
            float s = toRun ? -28f : to == To.Pits ? PitsS : inS, across = toRun ? DragSite.Lanes[into] : to == To.Pits ? PitsT : inT, yaw = toRun ? 0f : to == To.Pits ? PitsYaw : 90f;
            car.TeleportTo(DragRival.Ground(site, s, across) + Vector3.up * 0.12f, Quaternion.LookRotation(Quaternion.Euler(0f, yaw, 0f) * site.Down));
            // (a manual box keeps the gear he crossed the line in: he would leave the tree in third)
            car.currentGear = 1; car.currentRPM = car.idleRPM; if (car.Body != null) { car.Body.linearVelocity = Vector3.zero; car.Body.angularVelocity = Vector3.zero; }
            if (pair) rival.PutBeside(inS, inT); else rival.Put(DragRival.WaitAt.x, DragRival.WaitAt.y, DragRival.WaitYaw, -1);
            if (toRun)
            {
                lane = into; Fresh(); rival.Put(-24f, DragSite.Lanes[into ^ 1], 0f, into ^ 1); Next(Phase.Called); Called();
            }
            for (int i = 0; i < 20; i++) yield return null;
            // (he came from a street five hundred yards off: what stands round him first, then the picture)
            if (arrive) for (float w0 = Time.unscaledTime; Time.unscaledTime - w0 < 8f && !Round(w);) yield return null;
            for (float t = 0f; t < 0.25f; t += Time.unscaledDeltaTime) { black.color = new Color(0f, 0f, 0f, 1f - t / 0.25f); yield return null; }
            Destroy(c.gameObject); if (input != null) input.inputEnabled = true; cutting = false;
            if (arrive && meet != null && shut == DragWeather.Shut.No) OpenLadder();   // (who is there, and whom he meets first)
        }
        /// <summary>The city's tiles, their trees and their buildings round him are all up.</summary>
        bool Round(CityWorld w)
        {
            if (w == null) return true; if (w.TreesPending != 0 || w.TreeJobOpen || w.BakedPending != 0 || w.StationsPending != 0) return false; float ts = CityMeshes.TileSize; var p = car.transform.position;
            for (int z = -w.ring; z <= w.ring; z++) for (int x = -w.ring; x <= w.ring; x++) if (!w.TileLive(new Vector2(p.x + x * ts, p.z + z * ts))) return false;
            return true;
        }
        /// <summary>The measuring run: straight into a lane.</summary>
        public void ToolRun(int into) { if (Last == null) Last = new DragSlip.Sheet(); Last.lane = into; StartCoroutine(Cut(To.Tree, true)); }
        /// <summary>The event of RaceHandoff.DragEvent, or none, taken up where he stands.</summary>
        public DragMeet ToolMeet() { meet = DragMeet.Begin(); rival.Wear(Theirs(true)); Meets(); return meet; }
        /// <summary>Into the line, as from the menu.</summary>
        public void ToolLine() => StartCoroutine(Cut(To.Line));
        public bool Cutting => cutting;
        public bool ToolReady => ready;
        public bool ToolBurns => burns;
    }
}
