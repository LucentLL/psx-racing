using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// The pizza on the passenger seat, simulated for real.
    ///
    /// This is the game's Initial D water cup. The owner's pitch is a delivery
    /// driver who happens to be racing, so the cargo is not a number that ticks
    /// down off a damage counter — it is an object on a seat that slides when
    /// you brake, leans when you turn, lifts over a crest and goes everywhere
    /// when you hit something. The tip comes off what is left of it.
    ///
    /// HOW IT IS SIMULATED, and why it is not simply parented to the car:
    /// rigidbodies do not inherit a parent's motion. A box made a child of a
    /// moving car falls straight out of the back of it, and a box made
    /// kinematic is not a simulation at all. So the cargo lives in its OWN
    /// PLACE — a tray far below the world, at <see cref="IslandY"/>, where
    /// nothing else exists to collide with — and the car is brought to the
    /// cargo instead:
    ///
    ///   * the tray takes the car's rotation WITH THE YAW REMOVED, so it pitches
    ///     under braking and rolls in a corner (and tips right over if the car
    ///     does) without spinning on its own axis every time the car turns;
    ///   * every loose body gets the car's own acceleration applied backwards,
    ///     which is exactly the pseudo-force a passenger feels. Measured, not
    ///     modelled: a car in free fall accelerates at g, so the boxes get -g,
    ///     cancel gravity, and float — which is what happens to a pizza over a
    ///     crest, and it falls out of the arithmetic rather than being special-
    ///     cased.
    ///
    /// A stack needs no special rule for "the top one is most at risk" either.
    /// It is the one with nothing on top holding it down, so it goes first.
    /// </summary>
    public partial class PizzaCargo : MonoBehaviour
    {
        public static PizzaCargo Instance { get; private set; }

        /// <summary>Where the cargo actually lives. Four kilometres under the
        /// track, which is cheaper and far more robust than a physics layer:
        /// there is nothing down here to collide with, nothing down here casts
        /// rays, and the cargo camera's two-metre far plane cannot see the world
        /// from here even if there were.</summary>
        const float IslandY = -4000f;

        /// <summary>
        /// How hard the cargo can be pushed, in m/s². FOUR AND A HALF g.
        ///
        /// This was twelve, and twelve was measured against a harness feeding a
        /// smooth step. A real car's per-frame velocity difference is nothing
        /// like smooth: it carries the suspension working, every kerb, and the
        /// solver's own contact impulses, and on a mountain stage those
        /// transients threw the top box off the stack on the first corner of a
        /// clean lap. Reported exactly that way.
        ///
        /// Four and a half g is still far more than any corner can produce
        /// (a g is a very good corner) so an impact still throws the load — it
        /// just no longer does it because a wheel found a bump.
        /// </summary>
        const float MaxAccel = 45f;

        /// <summary>
        /// Time constant for the acceleration filter, seconds.
        ///
        /// The clamp alone was not enough: a single frame at the ceiling is
        /// still a kick, and there are several of those a second on a rough
        /// road. A tenth of a second is about the length of an impact, so a
        /// crash still climbs most of the way to the ceiling while per-frame
        /// road noise flattens into the sustained number a passenger would
        /// actually feel.
        ///
        /// Fifty milliseconds was the first attempt and it was not enough: the
        /// rough-road case still opened two boxes out of three. What made the
        /// difference alongside it was giving the boxes a floor-level centre of
        /// mass — see BuildBox.
        /// </summary>
        const float AccelTau = 0.10f;
        /// <summary>Same idea for attitude. The car's body pitches and rolls on
        /// its springs over every ripple; a seat does too, but not at fifty
        /// hertz.</summary>
        const float TiltTau = 0.04f;
        /// <summary>
        /// AND A CEILING ON HOW FAST THE SEAT MAY TURN, in degrees per second.
        ///
        /// The filter above shapes a step; it does not bound one. Handed a
        /// rotation that JUMPS — the harness levelling a seventy-degree roll
        /// in one frame, StuckRecovery righting a rolled car — it takes a
        /// third of the whole jump in the first step (dt over TiltTau + dt),
        /// and a pan edge forty centimetres from the roll axis sweeps sixteen
        /// centimetres through a box five and a half thick. The solver
        /// resolves that overlap toward the nearer face, which is the
        /// underside: the box comes out UNDER the seat, "grounded" and open.
        /// The roll case's trace showed exactly that — y from -0.01 to -0.14
        /// in six steps, spinning at twenty radians a second, the lid five
        /// metres away — and the self-test had read it as a tumble.
        ///
        /// Two hundred degrees a second is four degrees a step at fifty
        /// hertz: 2.75 cm at the pan's edge, half a box, inside the contact
        /// skin. It is far above anything a car does on its springs, and it
        /// lags a genuine rollover by a few degrees for a few frames, which
        /// is invisible; a box under the pan is not. Same spirit as MaxJolt:
        /// the one clamp that keeps the solver from being handed something it
        /// cannot integrate.
        /// </summary>
        const float MaxTiltRateDeg = 200f;

        /// <summary>
        /// An IMPACT is not an acceleration, and treating it as one is why a
        /// full-speed wall hit did almost nothing to the load.
        ///
        /// Everything above filters and clamps on purpose: it has to, or a kerb
        /// strike reads as a crash and the stack comes apart on a clean lap. But
        /// the same filter turns a 100 km/h stop into a four-and-a-half-g shove
        /// spread over a tenth of a second — a firm push, when what happened was
        /// the car stopping and the cargo not.
        ///
        /// So a collision gets its OWN channel. An unrestrained object in a car
        /// that suddenly loses speed simply keeps the speed it had; relative to
        /// the seat, it lurches by exactly what the car lost. That is applied as
        /// a velocity change rather than a force, which is what it physically
        /// is, and it needs no filter because it is not a continuous quantity.
        ///
        /// It is gated on the CollisionResponder reporting real contact rather
        /// than on the size of the velocity change alone. That distinction is
        /// the whole reason the filter exists: the suspension working over a
        /// rough road produces per-step velocity differences of the same order
        /// as a light collision, and only one of them is something hitting the
        /// car. The responder already classifies that — it ignores landings,
        /// where the normal points up — so this asks it instead of guessing.
        /// </summary>
        const float JoltMinSpeed = 1.2f;
        /// <summary>Ceiling on the lurch, in m/s. A car stopping dead from
        /// 140 km/h would otherwise hand the boxes 39 m/s and fire them through
        /// their own seat between two physics steps. Seven is still violent —
        /// it crosses the 60 cm seat in under a tenth of a second — and it is
        /// survivable by the solver.</summary>
        const float MaxJolt = 7f;
        /// <summary>Radians per second of tumble per m/s of lurch. Small: this
        /// is the difference between a box sliding flat and a box going over,
        /// not a reason for the load to cartwheel.</summary>
        const float JoltSpin = 0.9f;

        /// <summary>
        /// THE CLAMPS ARE SPLIT BY AXIS, and this is part of why a head-on
        /// that threw the pizza left the box sitting on the seat.
        ///
        /// Both ceilings above were applied to the 3D magnitude. A real wall
        /// hit's per-step velocity change is not horizontal: the nose dives,
        /// the suspension bottoms, the car bounces off the bank — and that
        /// vertical component was spending the forward budget, AND, as a
        /// downward push, PINNING the load: friction is proportional to the
        /// normal load, and 0.7 × (g + a_down) at four g down is a box that
        /// will not move for anything. The harness never saw it because its
        /// crash jolt was (0, 0, -22) and its kerbs were pure vertical.
        ///
        /// So horizontal gets the whole of MaxAccel / MaxJolt and vertical
        /// gets its own, smaller ceiling. Two g down is a landing pressing
        /// the load into the seat; harder than that is a slam, and slams are
        /// the jolt channel's. Two g up is a box lifting clean off the
        /// cushion, which is all a crest at speed does (about one g).
        /// </summary>
        const float MaxAccelVert = 20f;
        /// <summary>The jolt's vertical ceiling, m/s. A car does not lose
        /// seven m/s VERTICALLY to a wall; it loses two or three to a bank
        /// or a landing. Held here so a bounce cannot spend the forward
        /// budget the way the magnitude clamp let it.</summary>
        const float MaxJoltVert = 2.5f;

        /// <summary>
        /// HOW A LID COMES OFF. Three ways and only three: the box TUMBLES
        /// past this angle, the box LEAVES THE SEAT (the grounded test in
        /// Assess), or the box SLAMS into something at LidPopSpeed. A jolt on
        /// its own never opens a box — the car hitting a wall is not the box
        /// hitting anything, and the box has to go somewhere first. The
        /// owner: "the pizza should only get out if the box lid opens".
        ///
        /// Sixty degrees. It was 51.7 (a literal upness of 0.62); the cosine
        /// is derived from the angle now so the number in the comment and
        /// the number in the test cannot drift apart. A box leaning on a
        /// bolster is at thirty and shut.
        /// </summary>
        public const float LidOpenTiltDeg = 60f;
        /// <summary>
        /// Speed a box has to have been carrying, and lose in one step, for
        /// the stop to pop its lid: a metre and a half a second. A stock
        /// bench's bolster is 11 cm from a box and a hard corner delivers it
        /// at about a metre a second (see SlamMinSpeed); that dents the pizza
        /// — the slam wear — and does not open the box. A metre and a half is
        /// a box thrown across the seat by a crash or arriving at the
        /// footwell bulkhead, and a lid does come off in that. On a race
        /// bucket the bolster is a centimetre away and no box ever gets going.
        /// </summary>
        const float LidPopSpeed = 1.5f;

        /// <summary>The pizza's mass once it IS a body — see Release. Half a
        /// kilo: a 16-inch pizza and its box liner.</summary>
        const float PizzaMass = 0.45f;

        /// <summary>
        /// THE SOLVER DOUBLES FRICTION, and every coefficient in the seat
        /// table is halved on its way into the material to undo that.
        ///
        /// Measured, not read (PizzaCargoSim.Probe): a plain 1.2 kg cube on a
        /// plain slope with this material at 0.7/0.6 holds at 50 degrees and
        /// lets go at 55 — Coulomb says 35 — and slides down a 60 degree
        /// slope at the rate a coefficient of 1.25 predicts; kicked (0, -2.5,
        /// 7) on the level it keeps 3.75 m/s where 0.7 leaves 5.25. One
        /// collider or five, CCD or not: it is the solver, not the box.
        /// PhysX's default patch-friction model applies the friction limit at
        /// each of a contact patch's anchor points, so a face resting on a
        /// face gets it twice. Physics.improvedPatchFriction is the global
        /// switch that stops it; it is off in this project and it is not
        /// this file's to flip — it would change the car's tyres against
        /// every wall too.
        ///
        /// Uncorrected, the shop quoted HoldsG at 0.685 g for a seat that
        /// held 1.27, every slam cost twice the wear the constants describe,
        /// and a lone box slammed into the pan by a head-on gave up nearly
        /// six of the seven m/s the jolt handed it and parked at the lip —
        /// the owner's report, reproduced by the harness. Exact for a face on
        /// a face, which is every box on every seat and every box on every
        /// box; a box propped on one edge gets one anchor and half the
        /// intended grip, and that is a box that is already off the seat.
        /// The self-test pins the corrected number: a box on the stock bench
        /// holds a 30 degree lean and slides at 40.
        /// </summary>
        const float PatchFrictionScale = 0.5f;

        /// <summary>
        /// THE BREADCRUMB. The report was "I crashed head first into a wall
        /// and the pizza flew off but the box still sat there", and the one
        /// number that would have settled whether the game's hit ARMED the
        /// jolt channel — or only reached the load as a filtered 4.5 g push —
        /// is not in a screenshot. With this on, every step whose velocity
        /// change is big enough to be a jolt logs the candidate: how big, in
        /// the car's axes, what the responder said, whether it armed, and the
        /// filtered push the load was feeling. Off by default: it is a line
        /// per contact step and the console belongs to the phone.
        /// </summary>
        public static bool DebugJolts = false;

        /// <summary>Smoothed speed a box has to have been carrying for a stop
        /// to count as a slam — see the term in Assess. Well under the metre a
        /// second a stock bench lets a box reach across 11 cm, and well over
        /// anything solver jitter can sustain for the length of the smoother.
        /// </summary>
        const float SlamMinSpeed = 0.18f;
        /// <summary>The smoother's time constant. Three frames: long enough
        /// that a one-step contact spike never registers, short enough that a
        /// box crossing the seat in a tenth of a second does.</summary>
        const float SlamTau = 0.06f;
        /// <summary>Condition lost per metre-per-second of slam, FOR THE FIRST
        /// ONE — see <see cref="JostleCap"/> for what every later one costs. A
        /// box arriving at a metre a second — a stock bench, a hard corner —
        /// costs fifteen percent; the same corner on a race bucket, where the
        /// box cannot reach the threshold, costs nothing. That gap is the
        /// upgrade.</summary>
        const float SlamWear = 0.15f;
        /// <summary>
        /// THE MOST THAT BEING THROWN ABOUT CAN COST A BOX, however long the
        /// run and however it was driven.
        ///
        /// There was no such number, and its absence refused a delivery that
        /// was never crashed and arrived two and a quarter minutes early. The
        /// slam term is fifteen percent per metre-per-second PER SLAM, and it
        /// simply added up: a stock bench gives a box eleven centimetres of
        /// run-up, every change of direction is a slam at a metre a second or
        /// better, and so the sixth corner of any mountain road took a box that
        /// was shut, upright and sitting on the seat in plain view down through
        /// RUINED. Every assertion in the suite stopped after ONE corner — "one
        /// hard corner on a stock seat costs at most a little", which it does —
        /// and the note under it even did the sum: "the order is lost at 0.25".
        /// Nobody asked what a lap was. A head-on at 80 km/h scores 0.30; a
        /// clean run up NC 80 scored nought.
        ///
        /// The owner's rule, in his words: "Zero tip should be reserved for a
        /// late delivery or damaged delivery." A pizza that has been slid into
        /// a door card forty times is SHAKEN — the toppings are on one side and
        /// the tip says so — but it is in its box, the box is shut, and nobody
        /// sends that back. What gets a box refused is what a customer can
        /// SEE: open, upside down, on the floor, the pizza out of it. Those are
        /// the flags in <see cref="Slot.Condition"/>, they only come from a
        /// wall or from driving that ends the same way, and they are untouched.
        ///
        /// So wear is a share of what is LEFT to lose, not a sum. The first
        /// slam costs exactly what it always did (SlamWear x speed — every
        /// one-corner pin in the self-test is unmoved), the second a little
        /// less, and a long hard run closes on this number without reaching
        /// it: 0.35 leaves a shut box on the seat at 0.65 at the very worst,
        /// which is SHAKEN and pays about seventy percent of the quote before
        /// the clock. The seat ladder keeps all of its value — a race bucket
        /// still costs nothing at all — and the floor under it is no longer
        /// the floor of the car.
        /// </summary>
        public const float JostleCap = 0.35f;
        /// <summary>
        /// The slam speed above which it was not DRIVING that did it.
        ///
        /// The cap above must not soften a crash, and it would: a box that
        /// keeps its lid through a head-on takes its whole punishment through
        /// this same slam term (the harness's wall case leaves the bottom box
        /// shut on the seat at 0.93 of wear), and capping that at a third makes
        /// a wall at 80 km/h read as a rough road. So a slam is split at this
        /// speed. Below it is jostling, capped. Above it is impact, which is
        /// not — it goes to <see cref="Slot.impactWear"/> at the same rate.
        ///
        /// Two metres a second, because the gap is wide and this is the middle
        /// of it. What a box can gather from the seat alone is sqrt(2 a d):
        /// the most run-up there is is 22 cm, bolster to bolster, and at a net
        /// 0.6 g — a 1.3 g corner less what the cloth holds — that is 1.6 m/s.
        /// What the jolt channel hands it starts at the 3 m/s "light knock"
        /// and runs to 7.
        /// </summary>
        const float ImpactSlamSpeed = 2.0f;
        /// <summary>
        /// What a WALL costs every box aboard, per metre-per-second the car
        /// lost above <see cref="ImpactSlamSpeed"/>, whether or not the box
        /// goes anywhere.
        ///
        /// The other half of making driving cheap is keeping a crash dear, and
        /// it was only ever dear by accident. A jolt cost nothing in itself: it
        /// threw the boxes, and what they were charged for was where they
        /// ended up — open, on the floor — plus however long they then spent
        /// being flung about down there. With that last part gone
        /// (GroundSettleS) the harness's 80 km/h head-on read 0.44, the same as
        /// two minutes of hard driving that touched nothing, because three
        /// boxes that land flat in a footwell with their pizzas still in them
        /// look the same however they got there. But they are not the same:
        /// the pizza in a box whose car stopped dead went into the wall of its
        /// own box at the speed the car lost.
        ///
        /// 0.05, so the full clamp (MaxJolt, 7 m/s) is a quarter — which takes
        /// that head-on from WRECKED to refused — the 3 m/s "light knock" is
        /// five percent, and a scrape under two metres a second is nothing.
        /// Impact, so uncapped, like the rest of impactWear.
        /// </summary>
        const float JoltWear = 0.05f;

        /// <summary>The worst a box can read while it is still shut, upright
        /// and on the seat after any amount of driving and NO impact. Published
        /// so the self-test can hold it against the refusal line: the rule is
        /// a relation between two constants in two files, and those drift.
        /// </summary>
        public const float WorstUncrashedCondition = 1f - JostleCap;

        /// <summary>
        /// Add <paramref name="cost"/> of jostling to a box that has already
        /// taken <paramref name="wear"/>: a share of the room left under
        /// <see cref="JostleCap"/>, scaled so that on a fresh box it is exactly
        /// <paramref name="cost"/>. Every later knock costs a little less than
        /// the one before and no number of them reaches the cap.
        /// </summary>
        static float Jostle(float wear, float cost)
        {
            float room = Mathf.Max(0f, JostleCap - wear);
            return wear + room * Mathf.Clamp01(cost / JostleCap);
        }

        /// <summary>
        /// Seat geometry, in metres.
        ///
        /// A BENCH, and wide: the pan is what the Pizza Cam sees, and the owner
        /// asked for "just the car seat and pizzas" — no floorboard and no black
        /// background. A pan sized to a bucket seat left two thirds of the frame
        /// as void. This one fills it, while the BOLSTERS still stand at a real
        /// seat's width so the cargo is confined by the same geometry it always
        /// was.
        ///
        /// Since 2026-09-25 this is the CABIN rather than the seat: the door
        /// card, tunnel and footwell still stand off these numbers, while the
        /// cushion and squab are fitted to the owner's seat model (0.54 m wide)
        /// in BuildIsland. The slab bench of this size is only the fallback
        /// for a build whose seat was never baked.
        /// </summary>
        const float SeatW = 0.80f, SeatD = 0.62f;
        /// <summary>
        /// Where the bolsters stand, and how tall they are.
        ///
        /// This was 0.26 and it is the bug behind "I drove into a wall full
        /// speed and the bottom pizza barely moved, even side to side". A box is
        /// 41 cm across, so its edges are at 0.205 — with the ridges at 0.26 the
        /// bottom box had THREE AND A HALF CENTIMETRES of travel before it hit a
        /// wall of its own seat, in a seat 80 cm wide. It was not resisting the
        /// crash; it was in a jig. The only way out was inverting gravity, which
        /// is exactly what the player had to do.
        ///
        /// Out at 0.335 the ridges sit where a seat's actually do — just inside
        /// the door card and the tunnel at 0.36 — and a box gets 13 cm of slide
        /// before anything catches it. That is a slide worth watching, which was
        /// the whole point of simulating this at all.
        ///
        /// The HEIGHT still has to stay below the boxes' centre of mass: a box
        /// sliding into a ridge taller than its own centre of gravity levers
        /// over it instead of stopping against it. Three centimetres catches and
        /// holds; anything taller is a fulcrum. (The height itself now comes
        /// off the seat table — SeatSpec.bolsterBoxes — and the old SeatLip
        /// constant that once sized the stock ridge was declared and read by
        /// nothing, so it is gone.)
        /// </summary>
        // (And the constant that used to sit here — `const float BolsterHalf =
        // 0.335f;` — was itself declared and read by nothing: the runtime takes
        // the width from SeatSpec.bolsterHalf in the table below. That is the
        // same trap the paragraph above records happening to SeatLip,
        // re-created three lines under the note about it. Deleted.)

        /// <summary>
        /// THE SEAT LADDER. One table, read by the physics that builds the seat
        /// and by the shop that sells it, so the number on the parts page is
        /// the number the boxes feel.
        ///
        /// Two things change up the ladder and both are the owner's brief —
        /// "the more racing oriented seats, the better they are suited to keep
        /// pizza boxes safe from side to side movement":
        ///
        ///   THE BOLSTERS COME IN, AND UP. A box is 41 cm across, so its edge is
        ///   at 0.205; the stock seat's bolster stands 11 cm away from it and 3
        ///   cm tall, and a box has to slide that far, gathering speed, before
        ///   anything catches it. A race bucket's stands a centimetre off it
        ///   and as tall as the stack, so there is nowhere to go and no speed
        ///   to gather. That second half matters: the old note that a bolster
        ///   taller than the box's centre of mass is a FULCRUM was measured
        ///   with 11 cm of run-up. A box that arrives at walking pace does not
        ///   lever over anything.
        ///
        ///   THE CLOTH GETS GRIPPIER. Cardboard on stock seat fabric is about
        ///   0.7; on alcantara it is nearer 0.9. Which is the difference between
        ///   a box that starts moving in a hard corner and one that does not.
        ///
        /// HoldsG is what the shop quotes: the lateral g a box on this seat
        /// takes before it starts to move, from the friction and the pan's own
        /// tilt. It is derived, not typed, so it cannot drift from the physics.
        /// </summary>
        public struct SeatSpec
        {
            public string name;
            /// <summary>Distance from the seat's centreline to the bolster's
            /// centre.</summary>
            public float bolsterHalf;
            /// <summary>
            /// How tall the bolster is, IN BOXES — resolved against the real
            /// baked box at build time, never typed in centimetres.
            ///
            /// Because a bolster's top edge must never land in the MIDDLE of a
            /// box. A box pressed sideways against an edge that meets it
            /// halfway up is levered over that edge: the harness put a 10 cm
            /// bolster halfway up the second box of a stack and a 14 cm one
            /// halfway up the third, and both seats — the middle of the ladder
            /// — lost pizzas that had moved a centimetre. Sized in whole boxes
            /// the edge always lands on a seam between boxes, where it holds
            /// the box below and simply does not meet the box above. Half a
            /// box is the stock bench's lip; a big number is "the whole
            /// stack".
            /// </summary>
            public float bolsterBoxes;

            /// <summary>The height that rule produces for a given box pitch,
            /// capped so the tallest seat never stands proud of the door card
            /// beside it.</summary>
            public float BolsterHeight(float boxPitch, float wallH) =>
                Mathf.Min(wallH, bolsterBoxes * boxPitch + 0.008f);
            /// <summary>What the shop prints: the same rule, against a nominal
            /// real pizza box, so the parts page and the seat cannot disagree
            /// by more than the box does.</summary>
            public int NominalHeightMm => Mathf.RoundToInt(BolsterHeight(0.059f, 0.34f) * 1000f);
            /// <summary>Static and kinetic friction of the seat surface against
            /// cardboard.</summary>
            public float muStatic, muKinetic;
            /// <summary>Drawn? A stock bench has no bolster worth looking at; a
            /// bucket IS its bolsters.</summary>
            public bool bolstersVisible;
            /// <summary>
            /// How far the cushion is tipped back, front up. Zero means the
            /// ladder's usual <see cref="PanPitchDeg"/>.
            ///
            /// Per seat since the owner's professional bucket: "should be
            /// deeper and/or leaned back more to better secure boxes from
            /// shifting forward during hard braking or collision". The tilt is
            /// the one term in <see cref="HoldsBrakingG"/> that works forward
            /// and not sideways, so leaning a seat back is exactly the knob
            /// that asks for.
            /// </summary>
            public float panPitchDeg;
            public float Pitch => panPitchDeg > 0f ? panPitchDeg : PanPitchDeg;

            /// <summary>Lateral acceleration, in g, at which a box on the pan
            /// starts to slide sideways: mu on a pan tilted PanPitchDeg is mu
            /// times the cosine of that tilt.</summary>
            public float HoldsG => muStatic * Mathf.Cos(Pitch * Mathf.Deg2Rad);
            /// <summary>
            /// The same, forward — braking — which the pan's tilt helps with
            /// and the bolsters do not.
            ///
            /// NOT mu cos(t) + sin(t). That is the threshold for a box sitting
            /// still on an incline, and a box under braking is not sitting
            /// still: the pseudo-force that pushes it up the slope also presses
            /// it INTO the slope, and the extra normal load buys extra friction.
            /// Solving a cos(t) - g sin(t) = mu (g cos(t) + a sin(t)) for a
            /// gives the form below, and it is the difference between a stock
            /// seat that lets go at 0.89 g and one that holds through a full
            /// 1.07 g — which is the difference between a panic stop costing
            /// the order and not. The harness measured the second number before
            /// this comment caught up with it.
            /// </summary>
            public float HoldsBrakingG
            {
                get
                {
                    float c = Mathf.Cos(Pitch * Mathf.Deg2Rad);
                    float s = Mathf.Sin(Pitch * Mathf.Deg2Rad);
                    return (s + muStatic * c) / Mathf.Max(0.05f, c - muStatic * s);
                }
            }
        }

        /// <summary>Stage 0 is the stock seat: the geometry this file has
        /// always built, with honest friction under it now.</summary>
        public static readonly SeatSpec[] Seats =
        {
            // STOCK's 0.5 IS THE ONE RUNG THAT BREAKS THE RULE ABOVE, and it
            // is NOT what pinned the owner's bottom pizza. Both halves of that
            // are worth writing down, because the first invites the fix and the
            // second is why it was not made.
            //
            // BolsterHeight puts a 0.5-box ridge at 0.5*boxH + 0.010 and box 0
            // spans 0.010 to 0.010 + boxH, so the ridge top lands on that box's
            // exact mid-height — "a bolster's top edge must never land in the
            // MIDDLE of a box", four paragraphs up — and BuildBox drops the
            // centre of mass to 34% below centre, making it a fulcrum above the
            // mass it is meant to stop. So the reading of the code says the
            // stock ridge catches box 0 alone while the two above ride over it,
            // which is exactly the shape of "the boxes barely moved, I'm not
            // sure the bottom box moved at all".
            //
            // MEASURED, 2026-09-08, it makes no difference: the harness's new
            // 80 km/h passenger-side case puts the bottom box at 0.108 m with
            // this at 0.5 and 0.108 m with it at 0 — the same three runs, one
            // variable. The report was not geometry. The load was never told
            // the crash happened (see PizzaCargo.InjectImpact), and once it is
            // told, this ridge does not hold anything back. Left at 0.5, since
            // taking a bench's only lateral aid away to fix a bug it was not
            // causing is a gameplay change nobody asked for; the rule violation
            // is real and is a tuning question for whoever revisits the ladder.
            new SeatSpec { name = "STOCK",          bolsterHalf = 0.335f, bolsterBoxes = 0.5f, muStatic = 0.70f, muKinetic = 0.60f, bolstersVisible = false },
            new SeatSpec { name = "SPORT SEAT",     bolsterHalf = 0.300f, bolsterBoxes = 1f,   muStatic = 0.76f, muKinetic = 0.66f, bolstersVisible = true  },
            new SeatSpec { name = "BUCKET SEAT",    bolsterHalf = 0.270f, bolsterBoxes = 2f,   muStatic = 0.80f, muKinetic = 0.70f, bolstersVisible = true  },
            // STAGES 3 AND 4 ARE THE OWNER'S BUCKETS (amateur, professional),
            // and their bolsters stood 2.5 and 1 cm off the box — a jig. "The
            // pizza boxes should fit comfortably between the bolsters, but
            // still have enough room to move side to side": 4 and 3 cm now,
            // still inside the bucket seat's 4.5, so the ladder keeps its
            // order. The models are scaled to put their bolsters exactly here
            // (PizzaCargoBaker.SaveSeat). The professional one also leans
            // back further — see panPitchDeg.
            new SeatSpec { name = "RACE BUCKET",    bolsterHalf = 0.265f, bolsterBoxes = 3f,   muStatic = 0.86f, muKinetic = 0.76f, bolstersVisible = true  },
            new SeatSpec { name = "FIXED-BACK",     bolsterHalf = 0.255f, bolsterBoxes = 99f,  muStatic = 0.92f, muKinetic = 0.82f, bolstersVisible = true, panPitchDeg = 18f },
        };

        public static SeatSpec SeatAt(int stage) =>
            Seats[Mathf.Clamp(stage, 0, Seats.Length - 1)];

        /// <summary>
        /// A rung's bolsters as the parts page should quote them: half the
        /// clear width between them and how tall they stand above the cushion.
        /// Off the owner's MODEL where the rung has one — its meshes are the
        /// colliders, so its measurements are the physics — else off the table.
        /// </summary>
        public static void SeatBolsters(int stage, out float innerHalf, out float tall)
        {
            var spec = SeatAt(stage);
            innerHalf = spec.bolsterHalf - BolsterSlabHalf;
            tall = spec.NominalHeightMm * 0.001f;
            var prefab = PSXTexDecode.LoadPrefab(PizzaCargoBakerNames.SeatFor(stage));
            var mark = prefab != null ? prefab.transform.Find("Bolster") : null;
            if (mark != null) { innerHalf = mark.localPosition.x; tall = mark.localPosition.y; }
        }

        /// <summary>
        /// The pan is not flat. A seat cushion rises toward the knees — about
        /// twelve degrees on a road car — and that tilt is what lets braking
        /// and cornering come apart. The game's brakes and its tyres both top
        /// out near a g, so friction alone can never make a hard corner slide
        /// a box while a hard stop keeps it: they are the same number. Tilt
        /// the pan and gravity holds the box back against the squab, adding
        /// sin(12 deg) of a g to what it takes to push it forward and nothing
        /// to what it takes to push it sideways. Forward is the footwell;
        /// sideways is a door card. That is the asymmetry the seat's geometry
        /// was always relying on, made honest.
        /// </summary>
        public const float PanPitchDeg = 12f;

        /// <summary>The pan's attitude in the tray's frame: front up.</summary>
        Quaternion PanRot => Quaternion.Euler(-panPitch, 0f, 0f);
        /// <summary>This cargo's seat's tilt — <see cref="SeatSpec.Pitch"/>,
        /// set when the seat is chosen.</summary>
        float panPitch = PanPitchDeg;

        /// <summary>
        /// Where the cushion ENDS, in tray-local z: half its depth, foreshortened
        /// by its pitch. A box whose base centre is past this cannot be resting
        /// on the seat — more than half of it is over the footwell and its
        /// centre of mass (on the floor of the box, at its middle) has nothing
        /// under it. The harness found the case the height test alone misses:
        /// a 41 cm box tipping off a lip 38 cm above the floor lands on its
        /// front edge and PROPS, nose down at seventy degrees, lid open,
        /// origin only 5-10 cm below the pan — "still on the seat" by the
        /// old test, on the floor by any other.
        ///
        /// An instance value since the owner's seat: BuildIsland sets it from
        /// that seat's measured cushion. The default is the old slab bench,
        /// which is what gets built if the seat was never baked.
        /// </summary>
        float panFrontZ = SeatD * 0.5f * Mathf.Cos(PanPitchDeg * Mathf.Deg2Rad);

        /// <summary>How far below the cushion's front lip a box's base has to
        /// have sunk, once it is past <see cref="PanFrontZ"/>, to count as gone
        /// over the edge rather than hanging over it — see Assess. Most of a
        /// box's own height: a box lying ON the lip is not below it.</summary>
        const float FrontDropM = 0.05f;

        /// <summary>
        /// How long after a box leaves the seat it goes on being GRADED.
        ///
        /// A second and a half: long enough for the fall and the landing —
        /// which is when a box turns over and when a pizza leaves it — and
        /// then the grade is what it is. Without this a box on the floor went
        /// on being assessed for the rest of the run, and the floor is part of
        /// the same shaking car: the forty-corner harness case put two boxes
        /// in the footwell on corner 14 of 40 and had both at 0.00 by the end,
        /// turned over and emptied by eighty more seconds of being thrown
        /// about down there (and, eventually, over the kerb and off the island
        /// at fifteen hundred metres and falling). "It fell on the floor" is a
        /// thing that happened to the pizza. "And then I kept driving" is not
        /// a second thing.
        /// </summary>
        const float GroundSettleS = 1.5f;

        // ---- the hinged lid ------------------------------------------------
        /// <summary>As far as a lid folds: flat behind its box and on down
        /// until its far edge finds whatever the box is standing on. On a seat
        /// it never gets there — the seat back stops it a few degrees past
        /// upright, which is where it stays — and on the floor the floor does.
        /// </summary>
        const float LidMaxDeg = 200f;
        /// <summary>Card is not a door on a ball race. 2.5 a second lets a
        /// 400 degree-a-second pop flap the lid up thirty degrees and drop it
        /// shut in under half a second, and takes 750 to carry it over the
        /// top — worked out in a ten-line integration before it was typed.
        /// </summary>
        const float LidDamping = 2.5f;
        /// <summary>What a SLAM gives the lid, per metre-per-second the box
        /// lost, and the band it is held to. LidPopSpeed is 1.5, so the
        /// gentlest pop there is lifts the lid and lets it fall; twice that
        /// folds it back.</summary>
        const float LidKickPerMps = 300f, LidKickMin = 400f, LidKickMax = 900f;
        /// <summary>What leaving the seat gives it. A box going over an edge
        /// is turning, and the lid is the part that was not holding on.
        /// </summary>
        const float LidKickGrounded = 500f;
        /// <summary>Smoothing on the box's own acceleration, which is a
        /// finite difference off a body in contact and as noisy as that
        /// sounds.</summary>
        const float LidAccelTau = 0.05f;
        /// <summary>Under this the lid is SHUT; over <see cref="LidAjarDeg"/>
        /// it is open enough for a pizza to get past. Shut and still for
        /// <see cref="LidRestS"/> with the pizza inside, and the pizza is
        /// packed again.</summary>
        const float LidShutDeg = 2f, LidAjarDeg = 6f, LidRestS = 0.3f;
        static readonly Collider[] lidHits = new Collider[24];

        /// <summary>Height of the pan's top surface at tray-local
        /// <paramref name="z"/>. Zero at the centre, rising toward the front
        /// — anything placed on the cushion away from its middle has to be
        /// lifted by this or it spawns inside it.</summary>
        float PanTop(float z) => z * Mathf.Tan(panPitch * Mathf.Deg2Rad);

        /// <summary>
        /// How far BEHIND the cushion's centre the stack is put, along the pan.
        ///
        /// Two centimetres, and it is here for the bottles. The strip in front
        /// of a centred stack is 10.5 cm and it was sized round the pizzeria
        /// pack's glass bottle, 8.9 cm across. The owner's two-litres are a
        /// real 11.1 — so the bottle he asked for went into that strip a
        /// centimetre and a half INSIDE the boxes, which is "clip through the
        /// pizza boxes" before the car has moved, and a solver handed an
        /// interpenetration on frame one fires something across the seat to be
        /// rid of it. Shrinking a two-litre until it fits is the wrong way to
        /// read that. Back here the strip is 12.5 cm, the squab is still 8.5 cm
        /// behind the boxes, and a load that starts two centimetres further
        /// from the footwell is if anything the way this pass wants to err.
        ///
        /// (Since the owner's seat the bottles ride on top of the stack and the
        /// strip is gone — the seat is placed off the stack instead, see
        /// SquabGapM — so this only says where in the island the load sits,
        /// which the Pizza Cam's framing is aimed at.)
        /// </summary>
        const float StackBackM = 0.02f;
        /// <summary>
        /// Daylight between the back of the stack and the owner's seat's squab,
        /// at the cushion. Enough that nothing touches at rest (a
        /// solver handed a contact on frame one moves something), and the
        /// squab reclines, so higher up the stack the gap only grows. The
        /// cushion is 0.40 m and the box 0.41, so the box's nose stands a couple of
        /// centimetres proud of the front lip — a 16-inch box on a real seat.
        /// </summary>
        public const float SquabGapM = 0.015f;
        /// <summary>Half the thickness of a bolster slab: its inner face stands
        /// this far inside <see cref="SeatSpec.bolsterHalf"/>.</summary>
        public const float BolsterSlabHalf = 0.02f;
        /// <summary>Which rung of <see cref="Seats"/> this cargo was built on.</summary>
        public int SeatStage { get; private set; }
        CarController car;
        Rigidbody carBody;

        /// <summary>The car this load is riding in, so a collision handler can
        /// check it is talking about the right one before injecting an impact.</summary>
        public CarController Car => car;

        /// <summary>
        /// AN IMPACT, DELIVERED AS AN EVENT.
        ///
        /// The jolt channel existed and was correct; what it could not do was
        /// reliably NOTICE. It polled <c>CollisionResponder.InWallContact</c>
        /// and differenced the car's velocity across one physics step, and both
        /// halves leak. The responder throws a contact away before stamping
        /// that flag if the closing speed is under 1.2 m/s or if the averaged
        /// contact normal is within 45 degrees of vertical — a barrier with a
        /// kerb or a bank at its foot — and the velocity difference only ever
        /// sees the component PhysX actually removed, which on a shallow
        /// side-swipe is a couple of m/s no matter how fast the car was going.
        /// So "I slammed full speed into a wall with the passenger side and the
        /// boxes barely moved": the load was not held in a jig, it was never
        /// told. The give-away is that nothing TUMBLED — the channel spins the
        /// boxes at 0.9 rad/s per m/s of throw, so had it fired at all the load
        /// would have cartwheeled.
        ///
        /// Now the collision itself hands over the velocity the car gained,
        /// once per incident. <paramref name="carDeltaVWorld"/> is that change
        /// in world space; the load did not get it, so relative to the seat the
        /// load lurches by the same amount the other way — which is what Tick
        /// does with it.
        /// </summary>
        public void InjectImpact(Vector3 carDeltaVWorld)
        {
            if (car == null) return;
            var local = car.transform.InverseTransformDirection(carDeltaVWorld);
            // A crash is one event and PhysX reports it as a burst of contacts.
            // Inside the window only a BIGGER one may replace what is pending,
            // so the load is thrown by the worst of a multi-contact impact
            // rather than by the last scrape of it.
            bool fresh = Time.time - lastInjectTime >= InjectWindow;
            if (!fresh && local.sqrMagnitude <= lastInjectSqr) return;
            lastInjectTime = Time.time;
            lastInjectSqr = local.sqrMagnitude;
            pendingJolt = local;
        }

        Vector3 pendingJolt;
        float lastInjectTime = -10f;
        float lastInjectSqr;
        /// <summary>One throw per crash — matches CollisionResponder's own
        /// incident window.</summary>
        const float InjectWindow = 0.6f;
        /// <summary>
        /// And the same window across BOTH channels, injected and polled.
        ///
        /// InjectImpact deduplicates its own side, but the polled fallback had
        /// nothing: it fires on any tick where the responder says "in contact"
        /// and the car's velocity moved more than JoltMinSpeed, and both of
        /// those are true on every tick of a scrape. Fifty unfiltered
        /// VelocityChanges a second is not a jolt channel, it is a rocket
        /// motor. This is the one guard both branches share.
        /// </summary>
        const float JoltCooldown = 0.6f;
        float lastJoltTime = -10f;
        Transform tray;
        Rigidbody trayBody;

        Vector3 lastVel;
        bool haveLastVel;

        /// <summary>
        /// THAT WAS NOT BRAKING.
        ///
        /// The whole drive here is a velocity DIFFERENCE between two physics
        /// ticks, so anything that writes the car's velocity from outside the
        /// solver — a scripted stop, a respawn, a teleport — arrives looking
        /// exactly like the hardest deceleration the model can represent. A car
        /// arrested at 140 km/h reads as roughly 1950 m/s^2, which the smoother
        /// then holds pinned against the 4.5 g ceiling for a fifth of a second:
        /// several times the hardest real braking this model ever sees, and
        /// sustained. The collision channel does NOT save us, because it is
        /// gated on the responder having actually hit something and nothing was
        /// hit. The boxes go across the seat and the tip goes with them, for a
        /// stop the game performed rather than one the player caused.
        ///
        /// Forgetting the last sample makes the next tick re-seed instead of
        /// differencing, which is exactly what the first frame after the cargo
        /// is built already does.
        /// </summary>
        /// <summary>Forget the last step's motion — called on every teleport,
        /// or the difference across it reads as an enormous shove. Drops any
        /// pending injected impulse for the same reason: a crash the car has
        /// just been recovered from is one the load is no longer in.</summary>
        public void ForgetMotion()
        {
            haveLastVel = false;
            pendingJolt = Vector3.zero;
            // The cooldown is about ONE crash, and a teleport ends it: the
            // next contact is a new incident wherever the car has been put.
            lastJoltTime = -10f;
        }
        /// <summary>How many boxes this order is, known before any of them are
        /// built — the seat's walls have to be tall enough for the whole stack
        /// and they are put up first.</summary>
        int boxesOrdered = 1;
        Vector3 smoothAccel;
        Quaternion smoothTilt = Quaternion.identity;
        bool haveTilt;
        /// <summary>Cardboard on seat cloth. Unity's default is 0.6, which is
        /// less than a hard corner produces — so on the default every box slid
        /// on every bend, which is not what a pizza box on a seat does.</summary>
        PhysicsMaterial grip;

        /// <summary>One box and its contents.</summary>
        class Slot
        {
            public Rigidbody box;
            public Transform lid;
            /// <summary>
            /// The pizza. A CHILD OF THE BOX while the lid is on — not a body.
            ///
            /// It was its own rigidbody from the first frame, held in by
            /// nothing but contact with the box's walls, and the owner watched
            /// it "clip through the box, eventually breaking through and
            /// sitting on top". Three leaks were found and they are one fact:
            /// a free body inside a moving container tunnels. The ceiling was
            /// the thinnest collider in the rig (8.8 mm, thinner than the
            /// 10 mm contact offset); the jolt spun the BOX at up to 6.3 rad/s
            /// and the pizza not at all, and CCD is a linear sweep that knows
            /// nothing about rotation; and six solver iterations across a
            /// pan-box-pizza-box chain leave residue every step. Any one of
            /// them puts the pizza on the lid, and once there nothing ever
            /// brought it back, because the escape test only looked sideways
            /// and down.
            ///
            /// So a shut box's pizza is not simulated at all. Its collider is
            /// off, its transform is parented under the box at homeLocal, and
            /// it goes exactly where the box goes because that is what a box
            /// IS. Only Open() makes it a body — see Release — and it leaves
            /// with the box's own velocity at its own position, so it never
            /// pops into existence standing still.
            /// </summary>
            public Transform pizza;
            /// <summary>Its collider, disabled until Release.</summary>
            public BoxCollider pizzaCol;
            /// <summary>Its rigidbody. NULL WHILE SHUT. Every term in Assess
            /// that reads pizza motion is gated on this, because a shut box's
            /// pizza has none.</summary>
            public Rigidbody pizzaBody;
            /// <summary>The lid's collider: the ceiling that keeps the pizza in.
            /// It hangs on the hinge with the lid and turns with it, so it is
            /// a ceiling for exactly as long as the lid is down. (It used to be
            /// destroyed when a box opened; the lid it stood for used to leave.)
            /// </summary>
            public Collider ceiling;
            /// <summary>The box's top face in its own local units, above its
            /// origin. A pizza whose centre is above this is on the lid or
            /// gone — the state the screenshot showed and the old escape test
            /// could not see.</summary>
            public float topLocal;
            /// <summary>How far from the middle of its own box, in that box's
            /// local units, the pizza has to get before it counts as out.
            /// Measured off the box rather than typed in — the prefab carries a
            /// scale and a literal here would mean different things at different
            /// box sizes.</summary>
            public float escapeRadius = 0.26f;
            public bool open;              // lid is UNLATCHED (it never comes off)

            /// <summary>
            /// THE HINGE. A pivot on the box's rear TOP edge — the fold of a real
            /// pizza box — that the lid and the ceiling collider both hang from,
            /// from the moment the box is built. They never leave it.
            ///
            /// The lid used to be cut loose when a box opened: re-parented to
            /// the island, given a body and a shove, and left to fly. The
            /// owner: "pizza box lids just pop off. They should be hinged on
            /// like a real pizza box, never falling off. They can flip open or
            /// fold backwards, but not just pop off like a container lid." It
            /// was a container lid because that is what the code said it was.
            ///
            /// So opening a box UNLATCHES it and nothing more. The lid swings
            /// about this pivot as one degree of freedom, integrated by hand in
            /// SwingLids — not a PhysX joint: a 120 g plate jointed to a 1.2 kg
            /// box with two more boxes standing on it is the light body in a
            /// heavy sandwich, the arrangement this solver is worst at, four
            /// kilometres from the origin where a float's grain is a quarter
            /// of a millimetre. A hand-rolled hinge cannot come apart because
            /// there is nothing to come apart: the lid is a child of its box on
            /// the first frame and on the last.
            ///
            /// THE TOP REAR EDGE, and it was the bottom one for an afternoon. The
            /// pack's lid is an outer SHELL with a skirt all the way round (see
            /// the baker on splitting by footprint), and about the bottom edge
            /// every point of that shell moves up and away from the tray, so
            /// nothing is ever drawn through anything — which is why it was
            /// tried. But a plate that stands five centimetres ABOVE its pivot
            /// swings its near end BACK as it opens and DOWN once it is past
            /// upright: a box against the seat back could not lift its lid at
            /// all, and one with room behind it drove the lid's edge into the
            /// cushion and levered itself up — the harness traced a box
            /// crawling thirty-two centimetres forward on its own lid. About
            /// the top edge the plate never goes behind its hinge short of
            /// upright or below its box short of flat, so it opens against a
            /// seat back, leans on it a few degrees past vertical and stays
            /// there, which is what a pizza box on a car seat does. The skirts
            /// come up with it and read as what they are on a real lid: a front
            /// flap and two side flaps. The rear one turns into the box under
            /// the rising lid, where the camera cannot see it.
            /// </summary>
            public Transform hinge;
            /// <summary>The lid's angle and rate, degrees: 0 is shut, 90
            /// standing, 180 folded flat behind the box.</summary>
            public float lidDeg, lidVel;
            /// <summary>The widest it has been — for the harness, which reads
            /// a case once at the end and would otherwise never see a lid that
            /// flapped open and fell shut again.</summary>
            public float lidPeakDeg;
            /// <summary>Hinge to free edge, metres.</summary>
            public float lidLen;
            /// <summary>The pivot, and the ceiling plate's centre and size,
            /// in the box's local units — what LidBlocked sweeps.</summary>
            public Vector3 hingeLocal, plateCentre, plateSize;
            /// <summary>The box's whole top face, local units — what the
            /// plate is a part of, and what the pizza has to be narrower than.
            /// </summary>
            public Vector3 boxTopSize;
            /// <summary>Seconds the lid has lain shut and still. Long enough,
            /// with the pizza still inside, and the pizza is packed again —
            /// see Capture.</summary>
            public float lidShutFor;
            /// <summary>The box's own velocity last step and its smoothed
            /// acceleration: a lid on a falling box floats, and one on a box
            /// that has just stopped keeps going.</summary>
            public Vector3 lastBoxVel, boxAccel;
            /// <summary>The top of the box's floor, in its own local units. What
            /// the pizza's collider has to stand ON — see PizzaFloorClearanceM.
            /// </summary>
            public float floorTopLocal;
            /// <summary>The last thing that stopped the lid, and where. For the
            /// harness: "it ended up shut" reads the same whether the lid fell
            /// or was turned back, and only one of those is a bug.</summary>
            public string lidStoppedBy;
            /// <summary>Its pizza has been a body at least once. What the
            /// harness means by "loose", now that a lid lying shut packs the
            /// pizza again.</summary>
            public bool everLoose;
            public bool escaped;           // pizza is out of the box
            public bool flipped;           // box went past horizontal at some point
            public bool grounded;          // box left the seat
            /// <summary>Seconds since it did. Past <see cref="GroundSettleS"/>
            /// the box is no longer assessed — see that constant.</summary>
            public float groundedFor;
            public float slideWear;        // accumulated jostling, 0 to JostleCap
            /// <summary>What a WALL did to a box that stayed shut: the part of
            /// a slam above <see cref="ImpactSlamSpeed"/>, which no amount of
            /// driving reaches. Uncapped, because this is the "damaged
            /// delivery" half of the owner's rule — see JostleCap for the
            /// other half.</summary>
            public float impactWear;
            /// <summary>The box's speed across the seat, smoothed over a few
            /// steps, for the slam test in Assess.</summary>
            public float speedEma;
            /// <summary>Where the pizza's collider sits when the box is as it
            /// was packed, in the BOX's local frame: the interior's centre, a
            /// pizza's half-height above the floor. Where a shut box's pizza
            /// IS, by construction — it is a child parked exactly here.</summary>
            public Vector3 homeLocal;
            /// <summary>Where this box was put, in the seat's own axes. Kept so
            /// the harness can ask how far it has MOVED — "the bottom pizza
            /// barely moved" is a displacement complaint and the condition
            /// number cannot see it. A box pinned in a jig reads a perfect 1.00
            /// all day, which is exactly how a seat with its bolsters 3.5 cm off
            /// the cargo passed every test it had.</summary>
            public Vector3 startLocal;

            public float Condition => Mathf.Clamp01(
                1f - slideWear - impactWear
                   - (escaped ? 0.45f : 0f)
                   - (flipped ? 0.30f : 0f)
                   - (grounded ? 0.22f : 0f)
                   - (open && !escaped ? 0.08f : 0f));
        }

        readonly List<Slot> slots = new List<Slot>();

        /// <summary>
        /// EVERY FREE BODY ON THE ISLAND: boxes, bottles, released pizzas.
        /// This is what Tick drives. (Not lids. A lid is part of its box and
        /// swings on a hinge — see SwingLids.)
        ///
        /// Tick used to drive the slots' boxes and pizzas and nothing else.
        /// The bottles were built with rigidbodies and forgotten — never
        /// pushed, never jolted — which made them a two-kilo parked wall in
        /// front of the stack that most orders carry (58% of one-box orders,
        /// 78% of the rest): a 1.2 kg box kicked at 7 m/s into four kilos of
        /// cola that did not get the memo keeps 1.6 of them. If it can move
        /// on its own, it is on this list and it feels the car.
        /// </summary>
        readonly List<Rigidbody> loose = new List<Rigidbody>();

        /// <summary>The bottles, as transforms. They are in <see cref="loose"/>
        /// as bodies, but that list grows as boxes open, and the replay needs
        /// the island's parts in an order that never changes.</summary>
        readonly List<Transform> bottles = new List<Transform>();

        /// <summary>
        /// EVERY PART OF THE LOAD A REPLAY HAS TO PUT BACK WHERE IT WAS: the
        /// seat, the boxes, the bottles, then each box's pizza and lid.
        ///
        /// The replay used to switch this component off and leave the island
        /// alone, so the Pizza Cam showed the whole run with the load exactly
        /// where it had come to rest at the flag — a box that went into the
        /// footwell on the first corner was already in the footwell on the
        /// grid, which is the one thing a delivery replay is for.
        ///
        /// PARENTS FIRST. A lid is always its box's child (on the hinge) and a
        /// packed pizza is too, so the box has to be placed before them or
        /// placing it drags them off the pose just written; a pizza that is
        /// out belongs to the island root, and the same world pose is right
        /// either way. Fixed at build: nothing on the island is created after
        /// BuildIsland (opening a box adds components to transforms that
        /// already exist).
        /// </summary>
        public List<Transform> ReplayParts()
        {
            var parts = new List<Transform>();
            if (tray != null) parts.Add(tray);
            foreach (var s in slots) if (s.box != null) parts.Add(s.box.transform);
            foreach (var b in bottles) if (b != null) parts.Add(b);
            foreach (var s in slots) if (s.pizza != null) parts.Add(s.pizza);
            foreach (var s in slots) if (s.lid != null) parts.Add(s.lid);
            return parts;
        }

        /// <summary>The order, worst-case first is NOT how it is reported: the
        /// customer opens every box, so the mean is what the tip is graded on.
        /// One ruined pizza in three is a third of an order ruined.</summary>
        public float Condition
        {
            get
            {
                if (slots.Count == 0) return 1f;
                float sum = 0f;
                foreach (var s in slots) sum += s.Condition;
                return Mathf.Clamp01(sum / slots.Count);
            }
        }

        public int BoxCount => slots.Count;

        /// <summary>
        /// The share of the order still EDIBLE: boxes whose pizza is still
        /// inside them. The owner, 2026-10-02, over a $0 "RUINED" tip with the
        /// one pizza of the order sitting in its box on the seat: "tip should be
        /// proportional to how much of the order is still consumable." A box
        /// that took a wall, popped its lid or slid into the footwell still
        /// holds a pizza; one whose pizza is out of it does not. The bottles are
        /// not part of it - "bottles don't impact tip" (2026-09-05).
        /// </summary>
        public float Consumable
        {
            get
            {
                if (slots.Count == 0) return 1f;
                int n = 0;
                foreach (var s in slots) if (!s.escaped) n++;
                return (float)n / slots.Count;
            }
        }

        /// <summary>What the EDIBLE boxes look like: the mean condition of the
        /// boxes whose pizza is still in them (0 when none is). What a knock
        /// costs a pizza the customer still gets.</summary>
        public float EdibleCondition
        {
            get
            {
                float sum = 0f; int n = 0;
                foreach (var s in slots) if (!s.escaped) { sum += s.Condition; n++; }
                return n > 0 ? Mathf.Clamp01(sum / n) : 0f;
            }
        }

        /// <summary>
        /// HOW MANY TIMES THE CAR HIT SOMETHING WITH THIS ORDER ABOARD: every
        /// jolt that actually reached the load, by either channel.
        ///
        /// Exists for one reader. The owner's rule is that a zero tip is for a
        /// late delivery or a DAMAGED one, said about an order that was refused
        /// on a run where nothing was touched — and the honest reading of the
        /// forty-corner harness case is that this rig cannot promise that on
        /// its own. It is deterministic for one build and chaotic across them:
        /// the same driving left all three boxes on the seat in one build and
        /// walked two of them off the front, a braking zone at a time, in the
        /// next. Every one of those outcomes is defensible physics, and none
        /// of them is a thing a driver who hit nothing should be sent away
        /// unpaid for.
        ///
        /// So the rule is stated where it can be kept — in
        /// LifeRules.ScoreDelivery, which refuses an order only if this is
        /// above zero — and the simulation goes on deciding everything short
        /// of that: what the box looks like, what the tip is, how much a
        /// better seat is worth.
        /// </summary>
        public int Impacts { get; private set; }
        /// <summary>Where the cargo camera should look.</summary>
        public Transform Tray => tray;

        /// <summary>Where the bottom of the stack stands, in the tray's frame,
        /// and the pan's slope there: the island's SEAT FRAME, which the
        /// cockpit's cargo mirror (CockpitCargoMirror) maps onto the cockpit
        /// seat. Read-only views of what BuildIsland uses; nothing here moves
        /// the simulation.</summary>
        public Vector3 StackSeatLocal => PanRot * new Vector3(0f, 0f, -StackBackM);
        public Quaternion StackSeatRotLocal => PanRot;
        /// <summary>The footwell slab's centre height in the tray's frame, and
        /// its top (it is 4 cm thick): the island's floor.</summary>
        public const float FootwellFloorY = -0.34f;
        public const float FootwellTopLocal = FootwellFloorY + 0.02f;

        /// <summary>How far box <paramref name="i"/> has moved from where it was
        /// put, in metres, measured in the SEAT's axes so the car's own motion
        /// does not count. Zero means it has not moved at all — which is a
        /// failure, not a success, for anything short of a parked car.</summary>
        public float BoxSlide(int i) => BoxOffset(i).magnitude;

        /// <summary>
        /// How far the MOST-MOVED box has gone. The question "did the load
        /// move" is answered by whichever box moved, and in a stack that is
        /// never the bottom one: it carries every box above it on its lid and
        /// gets back only their sliding friction, so it stays put at
        /// accelerations that walk the top box clean across the seat. The
        /// harness asserted on the bottom box, read 0.00, and called the
        /// physics stuck while two boxes were sliding into the door card
        /// above it.
        /// </summary>
        public float BoxSlideMax()
        {
            float m = 0f;
            for (int i = 0; i < slots.Count; i++) m = Mathf.Max(m, BoxSlide(i));
            return m;
        }

        /// <summary>
        /// And how far the LEAST-moved box has gone, which is the other half of
        /// the same question and the half nothing was asking.
        ///
        /// BoxSlideMax alone passes a crash in which two boxes fly and one sits
        /// exactly where it was — which is the owner's report, word for word:
        /// "the pizza boxes barely moved, I'm not sure the bottom box moved at
        /// all". A floor on the minimum is what says the whole load felt it.
        /// </summary>
        public float BoxSlideMin()
        {
            if (slots.Count == 0) return 0f;
            float m = float.MaxValue;
            for (int i = 0; i < slots.Count; i++) m = Mathf.Min(m, BoxSlide(i));
            return m;
        }

        /// <summary>The same displacement, per axis: +x toward the tunnel, +y up
        /// off the seat, +z forward into the footwell. A single magnitude cannot
        /// tell "slid across the seat" from "went out the front", and those are
        /// different bugs.</summary>
        public Vector3 BoxOffset(int i)
        {
            if (i < 0 || i >= slots.Count || slots[i].box == null || tray == null) return Vector3.zero;
            return tray.InverseTransformPoint(slots[i].box.position) - slots[i].startLocal;
        }

        // ------------------------------------------------------------------
        /// <summary>
        /// Stand the cargo up for a delivery. Called by RaceHandoffApplier, so
        /// nothing exists on a normal race and no scene needs rebuilding for the
        /// cargo to appear on a delivery.
        /// </summary>
        /// <param name="player">The car to take acceleration and attitude from.
        /// NULL builds a detached rig that ticks nothing on its own — which is
        /// how the headless harness drives it, one step at a time, with
        /// accelerations it chose. A simulation that can only be observed by
        /// playing the game is a simulation that ships unverified.</param>
        /// <param name="bottles">Two litre bottles riding with the order.
        /// They are NOT slots and never reach <see cref="Condition"/> — at the
        /// owner's ask, "bottles don't impact tip if they fall or shake around,
        /// but it just adds a little more action". A thing that rolls around
        /// the footwell and costs nothing is a better passenger than one more
        /// way to lose money.</param>
        /// <param name="seatStage">Which rung of <see cref="Seats"/> to build
        /// the seat from. Negative means "the car's own", read off the handoff
        /// — which FillCarRequestFor stamps for every drive, the town run
        /// included, so the seat the boxes ride across town is the one the
        /// player bought. The harness passes each rung explicitly.</param>
        public static PizzaCargo Spawn(CarController player, int[] toppings, int bottles = 0,
                                       int seatStage = -1)
        {
            if (toppings == null || toppings.Length == 0) return null;
            var go = new GameObject("PizzaCargo");
            var cargo = go.AddComponent<PizzaCargo>();
            cargo.car = player;
            cargo.carBody = player != null ? player.Body : null;
            cargo.SeatStage = Mathf.Clamp(seatStage < 0 ? RaceHandoff.UpSeat : seatStage,
                                          0, Seats.Length - 1);
            cargo.panPitch = SeatAt(cargo.SeatStage).Pitch;
            cargo.BuildIsland(toppings, bottles);
            return cargo;
        }

        void Awake() { if (Instance == null) Instance = this; }
        void OnDestroy() { if (Instance == this) Instance = null; }

        void BuildIsland(int[] toppings, int bottles = 0)
        {
            boxesOrdered = toppings != null ? toppings.Length : 1;
            var origin = new Vector3(0f, IslandY, 0f);
            transform.position = origin;

            var trayGO = new GameObject("Seat");
            trayGO.transform.SetParent(transform, false);
            tray = trayGO.transform;
            trayBody = trayGO.AddComponent<Rigidbody>();
            trayBody.isKinematic = true;
            trayBody.useGravity = false;
            // Interpolation off: the tray is driven from the car's rotation in
            // FixedUpdate and interpolating it would lag the boxes behind their
            // own floor.
            trayBody.interpolation = RigidbodyInterpolation.None;

            var seat = SeatAt(SeatStage);

            // HONEST FRICTION, from the seat table.
            //
            // This was 0.95 static and it was chosen, not measured: the note
            // said "less than a hard corner produces, so on the default every
            // box slid on every bend". True — and it meant no corner short of
            // a crash moved a box at all, which is what "I pull the ebrake for
            // a 180 at 80 mph and the boxes barely move" is. Cardboard on seat
            // cloth is about 0.7. On alcantara, nearer 0.9. The difference
            // between those two numbers is the seat upgrade.
            //
            // MAXIMUM combine, still: the box's own material is this one too,
            // and Average would halve the seat's grip against a bottle's.
            // HALVED on the way in — see PatchFrictionScale — so the solver
            // delivers the table's number rather than twice it.
            grip = new PhysicsMaterial("PizzaGrip")
            {
                staticFriction = seat.muStatic * PatchFrictionScale,
                dynamicFriction = seat.muKinetic * PatchFrictionScale,
                bounciness = 0f,
                frictionCombine = PhysicsMaterialCombine.Maximum,
                bounceCombine = PhysicsMaterialCombine.Minimum,
                hideFlags = HideFlags.DontSave,
            };

            // The pan and the backrest are what the camera sees, and they are
            // sized to FILL it — the owner's note was "no black background, just
            // the car seat and pizzas", and a seat that does not reach the edges
            // of the frame is a black background by another name.
            // The two pieces that ARE drawn: the cushion and the squab. Sized to
            // a seat rather than to the frame, because the frame is transparent
            // now and does not need filling.
            // The two pieces that ARE drawn: the cushion and the squab, at the
            // FULL seat width — the same width the door card and the tunnel
            // stand at. A visible pan narrower than the walls that confine the
            // cargo would show a box pressed against the door apparently
            // floating off the edge of the seat.
            // THE PAN IS TILTED, front up, by PanPitchDeg — see that constant
            // for why. Pitched about its own centre, so the surface at z = 0,
            // where the stack stands, is exactly where it always was.
            //
            // THE OWNER'S SEAT, 2026-09-25: "use this as the default car seat
            // that pizzas and drinks are placed on ... scaled correctly
            // relative to pizza box size". So the slabs stop being what is
            // drawn and become what the model is fitted to. Real size, both
            // of them: a 0.41 m box on a 0.54 m seat whose cushion is 0.40 m
            // from squab to lip — the box covers the cushion, as it does in a
            // car. The seat is turned so its own cushion lies ON the 12 degree
            // pan (it was modelled nearly flat; a real seat's rails tilt it
            // back the same way, and its squab reclines with it), and set so
            // its squab stands SquabGapM behind the stack. The pan and back
            // colliders then follow the model's cushion and squab rather than
            // the bench's, so a box that looks like it is on the seat is.
            float boxHalf = 0.205f;
            {
                var probe = PSXTexDecode.LoadPrefab(PizzaCargoBakerNames.Box);
                if (probe != null)
                {
                    var pbb = Bounds(probe);
                    if (pbb.size.y > 0.005f) boxHalf = Mathf.Max(pbb.size.x, pbb.size.z) * 0.5f;
                }
            }
            float panBackU = -SeatD * 0.5f, panFrontU = SeatD * 0.5f;
            bool modelSeat = false;
            // The rung's own seat if the owner made one (the buckets), else the
            // stock seat — which the sport and bucket rungs dress with slabs.
            var seatPrefab = PSXTexDecode.LoadPrefab(PizzaCargoBakerNames.SeatFor(SeatStage));
            bool ownSeat = seatPrefab != null;
            if (seatPrefab == null) seatPrefab = PSXTexDecode.LoadPrefab(PizzaCargoBakerNames.Seat);
            var squabMark = seatPrefab != null ? seatPrefab.transform.Find("SquabPoint") : null;
            var frontMark = seatPrefab != null ? seatPrefab.transform.Find("CushionFront") : null;
            if (squabMark != null && frontMark != null)
            {
                Vector3 s = squabMark.localPosition, f = frontMark.localPosition;
                float slopeDeg = Mathf.Atan2(f.y - s.y, f.z - s.z) * Mathf.Rad2Deg;
                var seatRot = Quaternion.Euler(-(panPitch - slopeDeg), 0f, 0f);
                panBackU = -StackBackM - boxHalf - SquabGapM;
                panFrontU = panBackU + Vector3.Distance(s, f);
                var model = Instantiate(seatPrefab, tray, false);
                model.name = "SeatModel";
                model.transform.localRotation = seatRot;
                model.transform.localPosition = PanRot * new Vector3(0f, 0f, panBackU) - seatRot * s;
                panFrontZ = (PanRot * new Vector3(0f, 0f, panFrontU)).z;

                // THE MODEL IS THE COLLIDER — the baker put a MeshCollider on
                // every part of it, cushion and squab included. Owner:
                // "physics should match the models. If I think they need to
                // be adjusted I will get new models." So no pan, back or
                // bolster slab is laid over a model seat: a box lies on the
                // cushion it is drawn on, stops against the squab it is drawn
                // against, and is held by the bolsters the seat actually has.
                foreach (var col in model.GetComponentsInChildren<Collider>(true))
                    col.sharedMaterial = grip;
                modelSeat = true;
            }
            if (!modelSeat)
            {
                Debug.LogWarning("[PizzaCargo] no baked seat - run PSX Racing/Bake Pizza Cargo; using the slab bench");
                Slab(tray, "Pan", new Vector3(0f, -0.02f, 0f), new Vector3(SeatW, 0.04f, SeatD),
                     pitchDeg: -panPitch);
                Slab(tray, "Back", new Vector3(0f, 0.17f, -SeatD * 0.5f + 0.02f),
                     new Vector3(SeatW, 0.38f, 0.05f));
            }

            // THE BOLSTERS ARE THE SEAT UPGRADE. Where they stand and how tall
            // they are comes off the seat table: a stock bench's are 11 cm off
            // a box and 3 cm tall, a fixed-back shell's are a centimetre off it
            // and as tall as the stack. Drawn on the bucket tiers — a bucket IS
            // its bolsters, and a player who bought one should see it holding
            // the load — and left invisible on the stock bench, whose 3 cm ridge
            // is not worth looking at.
            //
            // Capped at the door card's height so the tallest seat never stands
            // proud of the wall beside it; a box that clears a bolster should
            // still meet a door.
            float wallH = Mathf.Max(0.34f, 0.02f + boxesOrdered * 0.1f);
            // The box has to be MEASURED before the bolster can be sized,
            // because the bolster is sized in boxes — see SeatSpec.bolsterBoxes.
            // The same measurement the stack below is built from.
            float pitch = 0.075f + 0.004f;
            {
                var probe = PSXTexDecode.LoadPrefab(PizzaCargoBakerNames.Box);
                if (probe != null)
                {
                    var pbb = Bounds(probe);
                    if (pbb.size.y > 0.005f) pitch = pbb.size.y + 0.004f;
                }
            }
            float bolsterH = seat.BolsterHeight(pitch, wallH);
            // Seated on the tilted pan at the bolster's own z (it is centred on
            // the seat, so that is the pan's centre and the surface is at 0),
            // and pitched with it, so the ridge lies along the cushion rather
            // than through it.
            // THE FULL DEPTH OF THE CUSHION, not 80% of it. At 80% a bolster
            // ended 25 cm forward of the seat's centre, and a box that had been
            // leaning on it since the last corner slid forward under braking,
            // ran its leading corner off the END of the bolster while its tail
            // was still propped on it, and went over. It showed up as the one
            // seat in the middle of the ladder losing a box in a panic stop
            // that the seats either side of it held — a bucket's bolsters run
            // the whole cushion for the same reason.
            // On the owner's seat that cushion runs squab to lip, and so do they.
            // Only where they are DRAWN. A model seat's bolsters are the
            // model's own (its colliders); the sport and bucket rungs, which
            // ride on the stock seat, get these slabs drawn on it — what the
            // player sees is what holds. The stock seat's old invisible 3 cm
            // ridge stood beside a seat that has none, and is gone.
            if (!modelSeat || (seat.bolstersVisible && !ownSeat))
            {
                float bolsterLen = modelSeat ? panFrontU - panBackU : SeatD;
                var bolsterMid = PanRot * new Vector3(0f, 0f, modelSeat ? (panBackU + panFrontU) * 0.5f : 0f);
                Slab(tray, "BolsterL", new Vector3(-seat.bolsterHalf, bolsterH * 0.5f, 0f) + bolsterMid,
                     new Vector3(0.04f, bolsterH, bolsterLen),
                     visible: seat.bolstersVisible && !ownSeat, pitchDeg: -panPitch);
                Slab(tray, "BolsterR", new Vector3(seat.bolsterHalf, bolsterH * 0.5f, 0f) + bolsterMid,
                     new Vector3(0.04f, bolsterH, bolsterLen),
                     visible: seat.bolstersVisible && !ownSeat, pitchDeg: -panPitch);
            }
            // THE CAR AROUND THE SEAT: door card one side, transmission tunnel
            // the other, and the dash ahead.
            //
            // Without them the low bolsters merely slowed a sliding box down and
            // it carried on off the edge of the bench — all three boxes read
            // "FLOOR" on a rough corner of a clean lap, which is the bug being
            // fixed. A pizza does not end up in the footwell because you took a
            // bend quickly; it ends up wedged against the door. Far enough out
            // (27 cm of travel from the middle) that the slide is worth
            // watching, and tall enough to hold — while a real impact still
            // throws a box clean over, which is where the damage should come
            // from and nowhere else.
            // TALL ENOUGH FOR THE WHOLE STACK. Fourteen centimetres held the
            // bottom box and nothing else: three 8.8 cm boxes reach 28 cm, so
            // the top two sat clear above the walls and slid off a seat that was
            //, as far as they were concerned, open on both sides. That is the
            // last of "the top pizza fell off on the first turn". A real door
            // card is about this high above a seat base anyway.
            Slab(tray, "DoorCard", new Vector3(-SeatW * 0.5f + 0.02f, wallH * 0.5f, 0f),
                 new Vector3(0.04f, wallH, SeatD), visible: false);
            Slab(tray, "Tunnel", new Vector3(SeatW * 0.5f - 0.02f, wallH * 0.5f, 0f),
                 new Vector3(0.04f, wallH, SeatD), visible: false);

            // NOTHING TALL ACROSS THE FRONT, and that asymmetry is the mechanic.
            //
            // Sideways there is a door one side and the transmission tunnel the
            // other, so a corner — however hard — slides the load across the seat
            // and stops it. Forward there is a FOOTWELL, so braking and crashing
            // throw it off the seat and onto the floor. That is where the damage
            // comes from and it should be the only place: the owner's report was
            // a top box lost on the first corner of a clean lap, and a seat
            // walled on all four sides fixes that by making a crash harmless
            // too, which is the same bug wearing the other hat.
            // NOTHING ACROSS THE FRONT AT ALL. The seat pan simply ends, and
            // that asymmetry is the mechanic.
            //
            // Sideways there is a door one side and the transmission tunnel the
            // other, so a corner — however hard — slides the load across the
            // seat and stops it. Forward there is a FOOTWELL.
            //
            // Two goes at putting an edge here both failed, and they failed in
            // the same way: a flat 1.5 cm lip stood exactly at a box's centre of
            // mass, so a box hit it square with no tipping moment and parked
            // against it at 80 km/h; pitching that lip into a ramp only made it
            // a 5 cm wall, and then even the middle box stayed put. What holds
            // the load under braking is not a kerb, it is FRICTION — cardboard
            // on seat cloth is 0.95, so it takes most of a g to start a box
            // moving forward at all, and most of a g is heavy braking, which is
            // exactly when a pizza does slide forward. That rule needs no
            // geometry and has no threshold to get wrong.

            // NOTHING BEHIND THE SEAT. The Pizza Cam clears to transparent and
            // the game shows through — "just have transparency around the pizza
            // boxes and seat, no black, no void". A backdrop slab was the first
            // answer to that and it was the wrong one: it is still a void, just
            // a grey one, and it has to be lit, sized and kept square to a lens
            // it knows nothing about.
            //
            // Out of shot: somewhere for a box that DOES clear the seat to land
            // and stop. Physics only — the renderer is off, because the owner
            // does not want to look at a floorboard, and a box falling forever
            // is not a state the condition can read.
            //
            // LONG, and walled at the far end. A box thrown by a crash leaves
            // the seat at several metres a second and covers 70 cm in a tenth of
            // a second while falling five — so the old footwell was something it
            // sailed clean over on its way to infinity. Two metres of floor and
            // a bulkhead catches one and lets it come to rest where the Pizza
            // Cam can still see what became of it.
            //
            // WIDE, AND WALLED ON EVERY SIDE. The harness's crash case put a
            // box at tray-local (-2.87, -4.75, 0.03): thrown forward into the
            // then-undriven bottle, deflected OVER the door card, and off the
            // side of a floor that was 1.3 m wide and began 26 cm ahead of the
            // seat. It read FLOOR — but it was in free fall, and whether a
            // falling box's condition settles before the frame count runs out
            // is a race, not a measurement. Three seat-widths across, from
            // behind the squab to the bulkhead, with a kerb down each side and
            // one across the back: now FLOOR means on the floor.
            const float FloorY = FootwellFloorY;
            float floorHalfW = SeatW * 1.5f;
            float floorZ0 = -SeatD * 0.5f - 0.30f;   // behind the backrest
            float floorZ1 = SeatD * 0.5f + 1.95f;    // the bulkhead's face
            float floorLen = floorZ1 - floorZ0;
            float floorZc = (floorZ0 + floorZ1) * 0.5f;
            const float KerbH = 0.32f;
            float kerbY = FloorY + 0.14f;            // -0.20, as the bulkhead always was
            Slab(tray, "Footwell", new Vector3(0f, FloorY, floorZc),
                 new Vector3(floorHalfW * 2f, 0.04f, floorLen), visible: false);
            Slab(tray, "Bulkhead", new Vector3(0f, kerbY, floorZ1 - 0.03f),
                 new Vector3(floorHalfW * 2f, KerbH, 0.06f), visible: false);
            Slab(tray, "FootwellRear", new Vector3(0f, kerbY, floorZ0 + 0.03f),
                 new Vector3(floorHalfW * 2f, KerbH, 0.06f), visible: false);
            Slab(tray, "FootwellL", new Vector3(-floorHalfW + 0.02f, kerbY, floorZc),
                 new Vector3(0.04f, KerbH, floorLen), visible: false);
            Slab(tray, "FootwellR", new Vector3(floorHalfW - 0.02f, kerbY, floorZc),
                 new Vector3(0.04f, KerbH, floorLen), visible: false);

            var boxPrefab = PSXTexDecode.LoadPrefab(PizzaCargoBakerNames.Box);
            if (boxPrefab == null)
            {
                Debug.LogWarning("[PizzaCargo] no baked box prefab — run PSX Racing/Bake Pizza Cargo");
                return;
            }

            // The CLOSED box's height, lid included. Stacking on the tray's
            // height alone buries every lid 6 mm into the box above it, and the
            // solver's answer to that is to fire the stack across the car before
            // the lights have gone out.
            float boxH = 0.075f;
            var bb = Bounds(boxPrefab);
            if (bb.size.y > 0.005f) boxH = bb.size.y;

            // ON THE TILTED PAN, and pitched with it. The stack is placed along
            // the pan's own normal rather than straight up, and each box is
            // spawned already lying at the pan's angle — a flat box dropped on
            // a tilted cushion settles for the first few frames, and a settling
            // stack is a moving one, which is exactly what the at-rest case
            // exists to say never happens.
            var panUp = PanRot * Vector3.up;
            float spawnClear = modelSeat ? 0.003f : 0.01f;
            // Set back along the pan to leave the bottles their strip — see
            // StackBackM.
            var stackAt = PanRot * new Vector3(0f, 0f, -StackBackM);
            for (int i = 0; i < toppings.Length; i++)
            {
                // Stacked, with a hair of daylight between them so the solver
                // does not start the race resolving an interpenetration.
                // Three millimetres off the seat on a model seat, whose surface
                // is measured to the millimetre: the slab bench's centimetre
                // dropped the upper boxes far enough to land as a SLAM, and a
                // parked car wore its own top box 0.03.
                var at = stackAt + panUp * (spawnClear + i * (boxH + 0.004f));
                slots.Add(BuildBox(boxPrefab, toppings[i], at, boxH));
            }

            // A different look per bottle: the two on a seat were the same
            // model, and two identical bottles side by side read as one thing.
            // The top of the stack, along the pan's normal: where the next box
            // WOULD have gone, hair of daylight included.
            float stackTop = spawnClear + toppings.Length * (boxH + 0.004f);
            for (int i = 0; i < bottles; i++)
            {
                var bottlePrefab = PizzaCargoBakerNames.LoadBottle(i);
                if (bottlePrefab == null) return;
                BuildBottle(bottlePrefab, i, stackTop, boxHalf);
            }
        }

        /// <summary>
        /// A two litre bottle, LYING ON TOP OF THE STACK.
        /// </summary>
        ///
        /// <remarks>
        /// Where it goes was decided twice, and the second answer is the one
        /// that keeps the promise.
        ///
        /// Beside the stack is impossible: the bolsters leave 63 cm of usable
        /// seat and three 41 cm boxes plus a bottle either side is 63 cm
        /// exactly, so anything in that gap starts the run touching both the
        /// stack and the bolster, and a solver handed an interpenetration on
        /// frame one answers by firing it across the car.
        ///
        /// ON TOP of the stack fits, looks right, and QUIETLY CHANGES THE
        /// GAME. Two kilos of cola resting on a 1.2 kg box presses it into the
        /// seat and buys it friction: the self-test caught it immediately — the
        /// bottom box stopped sliding on a rough corner, an assertion that
        /// exists because a load that never moves is the bug. Easier is still
        /// an impact, and the ask was that a bottle be action rather than a
        /// mechanic.
        ///
        /// So: the strip between the front edge of the boxes and the front edge
        /// of the seat. It was 10.5 cm when the bottle was the pizzeria pack's
        /// 8.9 cm glass one; it is 12.5 now that the stack sits two centimetres
        /// back (StackBackM) for the owner's real 11.1 cm two-litre. Nothing
        /// touches at rest, so the graded physics is exactly what it was
        /// without them. Under braking the lying one rolls into the seat front
        /// and under power it rolls back into the stack, so contact happens
        /// because of DRIVING — which is the "little more action" that was
        /// asked for, arriving the only honest way.
        ///
        /// The first lies down and the second stands up, because the two read
        /// completely differently through the cam: a lying bottle rolls the
        /// width of the seat and comes back, an upright one wobbles for half a
        /// corner and goes over. One behaviour would be half the value.
        ///
        /// A BOX collider, not a capsule. A capsule's bottom is a hemisphere,
        /// so an upright bottle stands on a curve and falls before the car has
        /// moved; a box has a flat base and stands until something tips it.
        ///
        /// NOT a slot either way — <see cref="Condition"/> averages slots, and
        /// a bottle in that list would be scored.
        ///
        /// 2026-09-25, AND THE STRIP IS GONE. The owner's seat is real size and
        /// so is the box: a 41 cm box covers a 40 cm cushion squab to lip, and
        /// there is no in front of it any more. Beside needs the stack pushed
        /// against one bolster; on top is what people actually do. Asked, the
        /// owner chose ON TOP, knowing the cost written above — two kilos on
        /// the top box presses the stack into the seat and makes it harder to
        /// lose. So both lie across the car on the top box, one behind the
        /// other, parallel (a yaw that differs between two bottles a
        /// centimetre apart closes that centimetre at one end). Under braking
        /// they slide off the front and into the footwell; the top box's lid
        /// is held shut under them.
        /// </remarks>
        void BuildBottle(GameObject prefab, int index, float stackTop, float boxHalf)
        {
            var pb = Bounds(prefab);
            float h = Mathf.Max(0.05f, pb.size.y);
            float r = Mathf.Max(0.02f, Mathf.Max(pb.size.x, pb.size.z) * 0.5f);

            // Front first, then back along the box, a centimetre apart.
            float u = -StackBackM + boxHalf - r - 0.01f - index * (2f * r + 0.01f);
            if (u - r < -StackBackM - boxHalf)
                Debug.LogWarning("[PizzaCargo] bottle " + index + " does not fit on top of the " +
                                 (2f * boxHalf).ToString("0.00") + " m box - it hangs off the back");
            // Staggered across the car, so two lengths of bottle side by side
            // read as two things and not one extrusion.
            float x = index % 2 == 0 ? -0.025f : 0.025f;
            var local = PanRot * new Vector3(x, stackTop + r, u);
            var rot = PanRot * Quaternion.Euler(0f, 3f, 90f);

            var go = Instantiate(prefab, tray.TransformPoint(local), tray.rotation * rot, transform);
            go.name = "Bottle" + index;
            // Placed by its BOUNDS, not by its pivot. The prefab is seated on
            // its base — the right datum for standing one up and the wrong one
            // for laying it down, because on its side the base is an END and
            // the bottle hangs a third of a metre off whichever way it turned.
            {
                var got = Bounds(go);
                go.transform.position += tray.TransformPoint(local) - got.center;
            }

            // Sized in LOCAL units for the same reason the box walls are: the
            // prefab root carries the scale that takes the pack's mesh to a real
            // bottle, and a collider built from world bounds on a scaled object
            // applies that scale twice.
            //
            // AS WIDE AS THE BOTTLE. It was 1.7 r — the square with a circle's
            // AREA, which is a fair answer to "how big is this" and the wrong
            // one to "where does it stop": resting against the front of a box
            // the solver held the collider's face on the cardboard and the
            // bottle you could see stood 0.15 r further in, through the wall.
            // That is most of "clip through the pizza boxes". At the full 2 r
            // the faces that meet ARE the faces that are drawn; what it costs
            // is a gap at the diagonals, where the square's corner stands
            // proud of the round — and a bottle that stops a hair short of a
            // box corner reads as a bottle, where one sunk into a box does not.
            Vector3 ls = prefab.transform.lossyScale;
            var col = go.AddComponent<BoxCollider>();
            col.size = new Vector3(r * 2f / Mathf.Max(1e-4f, ls.x),
                                   h / Mathf.Max(1e-4f, ls.y),
                                   r * 2f / Mathf.Max(1e-4f, ls.z));
            col.center = new Vector3(0f, col.size.y * 0.5f, 0f);
            col.sharedMaterial = grip;

            var rb = go.AddComponent<Rigidbody>();
            // Two kilos, because it is two litres of water, and the mass is what
            // decides whether it shoves a box or is shoved by one.
            rb.mass = 2.0f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            // Less damping than a cardboard box: a bottle on cloth keeps going,
            // which is the whole reason it is worth having.
            rb.linearDamping = 0.12f;
            rb.angularDamping = 0.6f;
            // Centre of mass at the middle of the liquid, not at the origin,
            // which is on the base — left there the bottle is a weeble and will
            // not tip at all.
            rb.centerOfMass = new Vector3(0f, h * 0.42f / Mathf.Max(1e-4f, ls.y), 0f);
            // DRIVEN, like everything else that can move — see `loose`. And
            // never asleep, for the same reason the boxes are not: a bottle
            // standing still on a parked seat is exactly the body PhysX puts
            // to sleep, and a sleeping body eats the crash impulse.
            rb.sleepThreshold = 0f;
            loose.Add(rb);
            bottles.Add(go.transform);
        }

        Slot BuildBox(GameObject boxPrefab, int topping, Vector3 localPos, float boxH)
        {
            var slot = new Slot();

            // BUILT SQUARE, THEN TURNED. The box lies at the pan's angle from
            // its first frame — see the stack in BuildIsland — but it is
            // instantiated UPRIGHT here and pitched only at the very end,
            // because everything below is measured with Bounds(), and a
            // renderer's bounds are a WORLD-axis-aligned box. A 41 by 5.5 cm
            // tray tilted twelve degrees has an AABB fourteen centimetres
            // tall. Measured tilted, every box's collider was built fourteen
            // centimetres high in its own frame and then stacked six apart —
            // eight centimetres of overlap per box, which the solver answered
            // by lifting the stack into the air at rest — and the pizza sized
            // to that phantom interior hung four centimetres below its own box,
            // into the one beneath. Three runs of the harness were spent
            // tuning around that before it was found.
            var go = Instantiate(boxPrefab, tray.TransformPoint(localPos), Quaternion.identity,
                                 transform);
            go.name = "Box" + slots.Count;

            // A BOX, not a block. One BoxCollider over the whole thing is a
            // solid lump, and the very first thing the solver would do is shove
            // the pizza out of the box it is supposed to be inside. So: a floor,
            // four walls, and — while the lid is on — a ceiling.
            //
            // Sizes are LOCAL. The prefab root carries the scale that takes the
            // pack's 70 cm box down to a real 41 cm one, and a collider sized
            // from world bounds on a scaled object is that scale applied twice.
            var b = Bounds(go);
            Vector3 ls = go.transform.lossyScale;
            Vector3 local = new Vector3(b.size.x / Mathf.Max(1e-4f, ls.x),
                                        b.size.y / Mathf.Max(1e-4f, ls.y),
                                        b.size.z / Mathf.Max(1e-4f, ls.z));
            Vector3 lc = go.transform.InverseTransformPoint(b.center);
            // Thicknesses as FRACTIONS of the box, not literals. A 3 cm wall in
            // the prefab's local units is 37% of the height of a box this
            // shallow, and it leaves a pizza no room to be inside at all.
            float hy = Mathf.Max(local.y, 0.02f);
            float wall = hy * 0.16f;
            Wall(go, "Floor", lc + new Vector3(0f, -hy * 0.5f + wall * 0.5f, 0f),
                 new Vector3(local.x, wall, local.z));
            // THICKER THAN ONE STEP OF SLAM. A box thrown into a bolster at a
            // metre and a half a second stops in one step, and the pizza inside
            // it does not: it has 3 cm of travel that step against a wall that
            // was 2 cm thick and a millimetre away, and PhysX resolved the
            // overlap by pushing it out the FAR side. Every "spilled" pizza in
            // a box that had neither flipped nor left the seat was this — the
            // pizza tunnelling out of a shut box — and once loose its motion
            // against its own box ground the wear to 1.00 in a second. Nine
            // percent of the box is 3.7 cm, more than a step's travel at any
            // speed the seat can throw one, and the pizza below is sized to
            // leave it clearance.
            float side = Mathf.Max(local.x, local.z) * 0.09f;
            Wall(go, "WallXn", lc + new Vector3(-local.x * 0.5f + side * 0.5f, 0f, 0f),
                 new Vector3(side, hy, local.z));
            Wall(go, "WallXp", lc + new Vector3(local.x * 0.5f - side * 0.5f, 0f, 0f),
                 new Vector3(side, hy, local.z));
            Wall(go, "WallZn", lc + new Vector3(0f, 0f, -local.z * 0.5f + side * 0.5f),
                 new Vector3(local.x, hy, side));
            Wall(go, "WallZp", lc + new Vector3(0f, 0f, local.z * 0.5f - side * 0.5f),
                 new Vector3(local.x, hy, side));
            slot.ceiling = Wall(go, "Ceiling", lc + new Vector3(0f, hy * 0.5f - wall * 0.5f, 0f),
                                new Vector3(local.x, wall, local.z));
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) c.sharedMaterial = grip;
            slot.escapeRadius = Mathf.Max(local.x, local.z) * 0.42f;
            slot.floorTopLocal = lc.y - hy * 0.5f + wall;
            slot.topLocal = lc.y + hy * 0.5f;

            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 1.2f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            // A cardboard box on cloth: it slides before it rolls, and it does
            // not bounce like a ball.
            rb.linearDamping = 0.35f;
            rb.angularDamping = 3.0f;
            // NEVER SLEEPS, and this is the other half of "the bottom pizza
            // barely moved".
            //
            // PhysX puts a body that has been still for a moment to sleep, and a
            // sleeping body discards forces. The bottom box of a settled stack
            // is the stillest thing in the game — so it slept, and then the
            // acceleration channel pushed at it every frame for nothing and the
            // crash impulse landed on a body that was not listening. The top box
            // was still jostling, stayed awake, and flew off exactly as
            // reported. Two boxes, same impulse, opposite outcomes, and the only
            // difference was which one had gone to sleep.
            //
            // A cargo rig is six bodies that exist to be watched. Keeping them
            // awake costs nothing and removes a whole class of "it only happens
            // sometimes".
            rb.sleepThreshold = 0f;

            // CENTRE OF MASS ON THE FLOOR OF THE BOX.
            //
            // Unity puts it at the middle of the compound collider, which makes
            // a 41 x 9 cm box behave like a block that is happy to topple. It is
            // not: it is a flat tray with a pizza lying in the bottom of it, and
            // the mass is all in that bottom. This is most of why the load stops
            // opening itself on a rough road — a slab with a low centre slides
            // rather than tips, and only tipping opens a box.
            rb.centerOfMass = lc + new Vector3(0f, -hy * 0.34f, 0f);
            slot.box = rb;
            loose.Add(rb);
            slot.startLocal = tray.InverseTransformPoint(go.transform.position);

            // The pizza, inside. NOT a body while the lid is on — see
            // Slot.pizza for the three ways a free body leaked out of a shut
            // box. It is placed and sized exactly as before, then parked as a
            // child of the box with its collider off; Release turns it into a
            // body the moment the box opens, with the box's own velocity, so
            // the old worry that "a body that pops into existence mid-crash
            // arrives with no velocity and looks pasted on" does not apply.
            var topPrefab = PSXTexDecode.LoadPrefab(PizzaCargoBakerNames.Topping(topping));
            if (topPrefab != null)
            {
                // Just clear of the tray floor. The prefabs are seated on their
                // own base, so this is the floor's thickness plus a millimetre —
                // any higher and it spawns inside the lid, which the solver
                // resolves by launching it.
                // SIZED FROM THE BOX IT LIVES IN, not from its own mesh.
                //
                // The collider used to be 0.92 of the pizza mesh, and nobody
                // had measured the mesh against the box. The pack's top is
                // drawn to fill a lid, so it is wider than the tray's inside:
                // the collider was born a centimetre or two INSIDE the box's
                // walls, the solver spent every frame shoving it back out, and
                // that is why the stack jumped ten centimetres into the air at
                // rest, why a pizza "tunnelled" out of a shut box on the first
                // real slam — it was already most of the way through — and why
                // the load read as sticky. Ninety percent of the interior, with
                // the bottom on the floor, cannot overlap anything by
                // construction, whatever the artist drew.
                //
                // IN METRES. `local`, `side`, `wall` and `hy` are the BOX's local
                // units — the prefab root carries the 0.586 that takes the
                // pack's 70 cm box to a real 41 — and these three were left in
                // them and then used as metres, which is the one mistake this
                // whole method is written round avoiding. So "ninety percent of
                // the interior" came out as ninety percent of 0.574: a collider
                // 0.517 m across, inside a box 0.41 m across, and (through the
                // same slip in homeLocal below) sunk four millimetres into the
                // floor. Nobody saw it, because a shut box's pizza has its
                // collider OFF. The moment a box opened, the solver was handed
                // a body overlapping all four walls and the floor of the box it
                // was in, and did what it does: fired it out of the top. Every
                // "the pizza flew off but the box still sat there" since the
                // pizza became a child was this. Found by the hinged lid, whose
                // sweep reported being stopped at 74 degrees by its own pizza —
                // a thing that cannot happen to a pizza lying in a box — and
                // printed the bounds.
                float innerX = (local.x - 2f * side) * ls.x, innerZ = (local.z - 2f * side) * ls.z;
                float innerY = (hy - 2f * wall) * ls.y;
                // The interior's centre, in box-local, at the top of the floor.
                var home = lc + new Vector3(0f, -hy * 0.5f + wall + 0.002f, 0f);

                var pz = Instantiate(topPrefab, go.transform.TransformPoint(home),
                                     go.transform.rotation, transform);
                pz.name = "Pizza" + slots.Count;
                // Slide the MESH so its bounds sit centred on that point with
                // their bottom on the floor: the collider below is placed off
                // the bounds, so this is what keeps picture and physics
                // together whatever the mesh's own origin is.
                var pb = Bounds(pz);
                Vector3 want = go.transform.TransformPoint(home);
                pz.transform.position += (want - pb.center) +
                                         go.transform.up * (pb.size.y * 0.5f);
                pb = Bounds(pz);
                Vector3 pls = pz.transform.lossyScale;
                float pizzaH = Mathf.Clamp(pb.size.y, 0.012f, innerY * 0.8f);
                // The collider's centre is the INTERIOR'S, a half-height above
                // the floor — not the mesh's. A mesh taller than the inside of
                // its box has a centre above where the collider's can be, and a
                // collider hung off it floats and then settles, which is a
                // stack that moves at rest.
                // pizzaH is metres and home is box-local: half the height, in
                // the box's units, or the collider's foot is under the floor.
                slot.homeLocal = home + new Vector3(0f, pizzaH * 0.5f / Mathf.Max(1e-4f, ls.y), 0f);
                var pc = pz.AddComponent<BoxCollider>();
                pc.center = pz.transform.InverseTransformPoint(
                                go.transform.TransformPoint(slot.homeLocal));
                pc.size = new Vector3(innerX * 0.90f / Mathf.Max(1e-4f, pls.x),
                                      pizzaH / Mathf.Max(1e-4f, pls.y),
                                      innerZ * 0.90f / Mathf.Max(1e-4f, pls.z));
                pc.sharedMaterial = grip;

                // PARKED. Collider off, and the pizza becomes a child of its
                // box, so it rides exactly where the box goes and cannot leak
                // through a wall it is not touching. worldPositionStays keeps
                // the mesh where the placement above put it; the box's scale
                // is uniform, so the child's lossy scale — which pc.size was
                // sized against — comes through unchanged.
                pc.enabled = false;
                pz.transform.SetParent(go.transform, true);
                pz.transform.localRotation = Quaternion.identity;   // both built square
                // SNAPPED to home in the box's own frame, not trusted to the
                // world round trip. The island is at y = -4000, where a float's
                // grain is a quarter of a millimetre and every world position
                // above was rounded to it. The packed pose is DEFINED by
                // homeLocal, so the last quarter-millimetre is put right here,
                // and the assertion is exact rather than "close enough".
                pz.transform.localPosition += slot.homeLocal - PizzaCentreInBox(pz.transform, pc);
                float homeErr = (PizzaCentreInBox(pz.transform, pc) - slot.homeLocal).magnitude;
                Debug.Assert(homeErr < 1e-4f,
                             "[PizzaCargo] pizza parked off its home by " + homeErr + " (box-local)");

                slot.pizza = pz.transform;
                slot.pizzaCol = pc;
                slot.pizzaBody = null;      // until Release
            }

            // The lid came in ON the box — the baked prefab is the assembled,
            // closed thing — and it never leaves. Never a body of its own, open
            // or shut, so a three-box stack is three bodies and not six.
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                if (t.name == "Lid") { slot.lid = t; break; }

            // HUNG ON ITS HINGE, now, while the box is still square to the
            // world — see Slot.hinge. worldPositionStays, so the lid and the
            // ceiling stay exactly where the baker and the lines above put
            // them; all that changes is what they turn about when they turn.
            var hingeGO = new GameObject("LidHinge");
            hingeGO.transform.SetParent(go.transform, false);
            slot.hingeLocal = lc + new Vector3(0f, hy * 0.5f, -local.z * 0.5f);
            hingeGO.transform.localPosition = slot.hingeLocal;
            slot.hinge = hingeGO.transform;
            if (slot.lid != null) slot.lid.SetParent(slot.hinge, true);
            if (slot.ceiling != null) slot.ceiling.transform.SetParent(slot.hinge, true);
            // THE PLATE IS NARROWER THAN THE BOX, and the sweep in LidBlocked
            // is exactly the plate. Both halves matter. Full width, a box
            // leaning on a door card has its lid's edge flush against that
            // card, the sweep finds it and the lid is "blocked" at every angle,
            // shut included. And a sweep SMALLER than the collider it speaks
            // for — which is what this was first — lets the real plate into
            // things the sweep never touched, and the solver's answer to a
            // child collider inside a seat is to move the box it belongs to.
            // Still most of the top: the pizza under it is 0.74 of the box.
            slot.plateCentre = lc + new Vector3(0f, hy * 0.5f - wall * 0.5f, 0f);
            slot.plateSize = new Vector3(local.x * 0.86f, wall, local.z * 0.92f);
            if (slot.ceiling is BoxCollider plate) plate.size = slot.plateSize;
            slot.boxTopSize = new Vector3(local.x, wall, local.z);
            slot.lidLen = Mathf.Max(0.05f, local.z * ls.z);

            // NOW turn it to the pan's angle, about its own base. The base is
            // the origin, and the origin lies on the pan's normal that the
            // stack is laid along, so each box turning about its own base
            // keeps the stack aligned. The pizza is a child and simply turns
            // with it — the two-body dance that used to pitch them "together"
            // went with the second body. Through the TRANSFORM: nothing has
            // simulated yet and PhysX takes its first pose from it.
            go.transform.rotation = tray.rotation * PanRot;

            return slot;
        }

        /// <summary>
        /// The pizza collider's centre in the BOX's local frame, composed
        /// from the child's local pose alone — T · R · S · centre, which is
        /// exactly what Unity's TransformPoint does, minus the trip through
        /// world space. That trip matters: the island is at y = -4000, where
        /// a float's grain is a quarter of a millimetre, and "is the pizza
        /// where it was packed" asked through world coordinates can only be
        /// answered to half a millimetre. Only meaningful while the pizza is
        /// a child of its box.
        /// </summary>
        static Vector3 PizzaCentreInBox(Transform pizza, BoxCollider pc) =>
            pizza.localRotation * Vector3.Scale(pizza.localScale, pc.center) + pizza.localPosition;

        // ------------------------------------------------------------------
        void FixedUpdate()
        {
            if (car == null || carBody == null) return;
            float dt = Time.fixedDeltaTime;
            if (dt <= 0f) return;

            // The car's rotation with the yaw taken out. Pitch and roll are what
            // change which way is downhill for a box; yaw does not, and letting
            // it through would spin the seat under the cargo every time the
            // player turned the wheel.
            var rot = car.transform.rotation;
            var yawOnly = Quaternion.Euler(0f, car.transform.eulerAngles.y, 0f);
            var tilt = Quaternion.Inverse(yawOnly) * rot;

            var v = carBody.linearVelocity;
            var w = car.transform.InverseTransformDirection(carBody.angularVelocity);
            if (!haveLastVel)
            {
                lastVel = v; lastW = w; haveLastVel = true;
                Tick(Vector3.zero, tilt, dt);
                return;
            }
            var deltaV = v - lastVel;
            var accelWorld = deltaV / dt;
            lastVel = v;

            // THE SEAT IS NOT THE CENTRE OF MASS, and this is the whole of "I
            // pull the ebrake for a 180 at 80 mph and the boxes barely move".
            //
            // linearVelocity is the car's centre of mass. The passenger seat
            // sits half a metre from it, and a point half a metre from the
            // axis of a spinning car is being flung outward at omega-squared-r
            // — the force that throws a passenger against the door in a spin,
            // and the thing that was missing here. At the three or four
            // radians a second a handbrake turn reaches that is most of a g,
            // on top of the scrub the centre of mass feels; the snap into it
            // adds alpha-cross-r on top of that. None of it existed, so a spin
            // arrived on the seat as a gentle sweep of the same 0.8 g the car
            // was losing to its tyres, which friction held with room to spare.
            //
            // a_seat = a_com + alpha x r + omega x (omega x r), in the car's
            // own axes. omega comes off the body; alpha is its per-step
            // difference, which gets the same filter as everything else in
            // Tick. The pseudo-force the boxes feel is the negative, so the
            // centripetal term above becomes the centrifugal push.
            var alpha = (w - lastW) / dt;
            lastW = w;
            var aSeat = Vector3.Cross(alpha, SeatOffset) +
                        Vector3.Cross(w, Vector3.Cross(w, SeatOffset));

            // Was that a crash, or was that the road? Only the responder knows,
            // and it already does the classifying — see JoltMinSpeed. Its window
            // is a quarter of a second, so the answer does not depend on whether
            // OnCollisionEnter happened to run before this FixedUpdate.
            if (!responderChecked)
            {
                responder = car.GetComponent<CollisionResponder>();
                responderChecked = true;
            }
            // The collision's own report first — see InjectImpact. The polled
            // channel stays underneath it as the fallback for anything that
            // changes the car's speed hard without going through
            // CollisionResponder at all.
            //
            // AND ONCE. The polled branch below had no cooldown of any kind:
            // InWallContact is a rolling 0.25 s window that OnCollisionStay
            // re-stamps every tick, so ANY sustained contact whose per-step
            // velocity difference cleared 1.2 m/s fired a fresh 7 m/s
            // VelocityChange into every box, fifty times a second. Bumping a
            // kerb at walking pace and holding against it is exactly that, and
            // it is why "I bumped the road at 5mph and the pizza box flew away
            // at 100mph" — the box was not thrown by the bump, it was thrown
            // by a hundred of them. A crash is one event; so is a scrape.
            Vector3 jolt = Vector3.zero;
            bool joltReady = Time.time - lastJoltTime >= JoltCooldown;
            if (pendingJolt.sqrMagnitude > 1e-6f)
            {
                if (joltReady) { jolt = pendingJolt; lastJoltTime = Time.time; }
                // Consumed either way: a jolt refused for being too soon is
                // spent, not queued behind the cooldown to fire late.
                pendingJolt = Vector3.zero;
                lastInjectSqr = 0f;
            }
            else if (joltReady && responder != null && responder.InWallContact &&
                     deltaV.magnitude >= JoltMinSpeed)
            {
                jolt = car.transform.InverseTransformDirection(deltaV);
                lastJoltTime = Time.time;
            }

            // The breadcrumb — see DebugJolts. Logged for every CANDIDATE, not
            // just the armed ones: "big velocity change, responder said no"
            // is the line that would have settled the owner's report.
            if (DebugJolts && deltaV.magnitude >= JoltMinSpeed)
                Debug.Log("[PizzaCargo] jolt? |dV| " + deltaV.magnitude.ToString("0.00") +
                          " m/s  car-local " +
                          car.transform.InverseTransformDirection(deltaV).ToString("F2") +
                          "  InWallContact " + (responder != null && responder.InWallContact) +
                          "  armed " + (jolt.sqrMagnitude > 1e-6f) +
                          "  smoothAccel " + smoothAccel.ToString("F1"));

            // Into the car's own axes. The tray holds the same pitch and roll, so
            // pushing the boxes in ITS frame is what makes "the car braked" mean
            // "forward" to a box regardless of which compass direction the car
            // happens to be pointing.
            Tick(car.transform.InverseTransformDirection(accelWorld) + aSeat, tilt, dt, jolt);
        }

        /// <summary>The car's angular velocity last step, in its own axes.</summary>
        Vector3 lastW;

        /// <summary>
        /// Where the passenger seat is, relative to the car's centre of mass,
        /// in the car's axes: 40 cm to the right and a little ahead. The
        /// magnitude is what matters and the sign barely does — the seat is
        /// walled on both sides at the same height, so a box flung toward the
        /// door and one flung toward the tunnel meet the same wall.
        /// </summary>
        static readonly Vector3 SeatOffset = new Vector3(0.40f, 0f, 0.15f);

        CollisionResponder responder;
        bool responderChecked;

        /// <summary>
        /// One step of the cargo, given the car's acceleration in the car's own
        /// axes and its attitude with the yaw removed.
        ///
        /// Split out from FixedUpdate so the simulation can be DRIVEN — the
        /// headless harness steps it with accelerations it chose and calls
        /// Physics.Simulate itself. Everything that can go wrong here (a stack
        /// that explodes on frame one, a pizza that tunnels through its own box,
        /// a condition that decays while the car is parked) is invisible in a
        /// still and would otherwise only ever be found by playing.
        /// </summary>
        /// <param name="jolt">The velocity the CAR lost to a collision this
        /// step, in the car's own axes, or zero. Kept separate from the
        /// acceleration because it is not one: see JoltMinSpeed.</param>
        public void Tick(Vector3 accelCarLocal, Quaternion tilt, float dt,
                         Vector3 jolt = default)

        {
            if (trayBody == null || dt <= 0f) return;

            // FILTERED HERE, not in the caller.
            //
            // Both filters belong to the simulation, and they were in
            // FixedUpdate until the harness — which calls this directly —
            // reported all three boxes on the floor after a rough corner. It was
            // shaking the tray by up to five degrees PER FRAME, because the tilt
            // smoothing was on the other side of the door: the test was
            // measuring a car that whips its own seat about at fifty hertz.
            // A filter that only some callers get is not part of the model.
            smoothAccel = Vector3.Lerp(smoothAccel, accelCarLocal, dt / (AccelTau + dt));
            if (!haveTilt) { smoothTilt = tilt; haveTilt = true; }
            else
            {
                // Shaped by the filter, then BOUNDED — see MaxTiltRateDeg.
                var shaped = Quaternion.Slerp(smoothTilt, tilt, dt / (TiltTau + dt));
                smoothTilt = Quaternion.RotateTowards(smoothTilt, shaped, MaxTiltRateDeg * dt);
            }

            trayBody.MoveRotation(smoothTilt);
            // Clamped BY AXIS — see MaxAccelVert for why one magnitude was
            // wrong. In the car's frame, where the vertical is the car's.
            var push = tray.TransformDirection(-SplitClamp(smoothAccel, MaxAccel, MaxAccelVert));

            // Everything that can move — see `loose`. A shut box's pizza is
            // not on the list and needs no push: it is a child of the box.
            foreach (var rb in loose)
                if (rb != null) rb.AddForce(push, ForceMode.Acceleration);
            HoldStep();   // the driver's hand on them (PizzaCargo.Hold)
            SwingLids(dt, push);

            // The crash, on its own channel and unfiltered. The car lost this
            // much speed; the load did not, so relative to the seat it lurches
            // by the same amount in the opposite direction. VelocityChange
            // rather than a force because that is literally what it is — no
            // mass term, no time constant, no clamp except the one that stops
            // the solver being handed something it cannot integrate.
            if (jolt.sqrMagnitude > 1e-6f)
            {
                // Counted, because the customer's refusal now hangs on it —
                // see Impacts.
                Impacts++;
                // And charged for — see JoltWear. Horizontal only: a landing
                // is not a wall, and the vertical part has its own clamp for
                // the same reason.
                float lost = Mathf.Min(new Vector2(jolt.x, jolt.z).magnitude, MaxJolt);
                float dent = Mathf.Max(0f, lost - ImpactSlamSpeed) * JoltWear;
                if (dent > 0f)
                    foreach (var s in slots)
                        s.impactWear = Mathf.Clamp01(s.impactWear + dent);
                var kick = tray.TransformDirection(SplitClamp(-jolt, MaxJolt, MaxJoltVert));
                // A little TUMBLE with it. A box thrown across a seat does not
                // slide flat like a puck — it catches an edge and goes over, and
                // that is most of what a crash looks like from the Pizza Cam.
                // It is also what gets a box over the seat's front edge instead
                // of leaving it parked against it. Cross with the tray's up so
                // the spin is about a horizontal axis square to the throw, which
                // is the axis a box actually tips about.
                var spin = Vector3.Cross(tray.up, kick) * JoltSpin;
                foreach (var rb in loose)
                {
                    if (rb == null) continue;
                    // Belt and braces alongside sleepThreshold: a body that
                    // is asleep when an impulse arrives silently eats it,
                    // and that is the failure this whole channel exists to
                    // fix. Cheap enough to do both.
                    rb.WakeUp();
                    rb.AddForce(kick, ForceMode.VelocityChange);
                }
                // The tumble is the BOX's. A bottle rolls and a loose pizza
                // slides; it is the box that catches an edge.
                foreach (var s in slots)
                    if (s.box != null) s.box.AddTorque(spin, ForceMode.VelocityChange);
            }

            Assess(dt);
        }

        /// <summary>Clamp a car-local vector's HORIZONTAL magnitude and its
        /// vertical component separately — see MaxAccelVert.</summary>
        static Vector3 SplitClamp(Vector3 v, float maxHorizontal, float maxVertical)
        {
            var h = Vector3.ClampMagnitude(new Vector3(v.x, 0f, v.z), maxHorizontal);
            h.y = Mathf.Clamp(v.y, -maxVertical, maxVertical);
            return h;
        }

        /// <summary>One box's state, for the harness and for a bug report.
        /// Nothing in the game reads this.</summary>
        public string Describe()
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < slots.Count; i++)
            {
                var s = slots[i];
                sb.Append("box").Append(i)
                  .Append(" cond ").Append(s.Condition.ToString("0.00"))
                  .Append(s.open ? " OPEN" : " shut")
                  .Append(s.escaped ? " SPILLED" : "")
                  .Append(s.flipped ? " FLIPPED" : "")
                  .Append(s.grounded ? " FLOOR" : "")
                  .Append(" at ").Append(BoxOffset(i).ToString("F2"))
                  .Append(" wear ").Append(s.slideWear.ToString("0.00"))
                  .Append(" impact ").Append(s.impactWear.ToString("0.00"))
                  .Append(" home ").Append(PizzaHomeError(i).ToString("0.000"))
                  .Append("; ");
            }
            return sb.ToString();
        }

        /// <summary>
        /// What state is the order in? Read off the simulation every tick, so
        /// the HUD's falling tip is describing something the player can watch
        /// happen rather than a hidden counter.
        /// </summary>
        void Assess(float dt)
        {
            // Derived from the angle, once — see LidOpenTiltDeg.
            float lidOpenCos = Mathf.Cos(LidOpenTiltDeg * Mathf.Deg2Rad);
            foreach (var s in slots)
            {
                if (s.box == null) continue;
                // Landed and settled: graded, and done — see GroundSettleS.
                if (s.grounded && (s.groundedFor += dt) > GroundSettleS) continue;

                // TUMBLED past LidOpenTiltDeg: the lid is not holding anything
                // in. The first of the three ways a box opens.
                float upness = Vector3.Dot(s.box.transform.up, tray.up);
                if (!s.open && upness < lidOpenCos) Open(s);
                if (upness < -0.1f) s.flipped = true;

                // OFF THE SEAT means below the pan — on the floor, out of shot —
                // or PAST ITS FRONT EDGE, propped nose-down over the footwell
                // (see PanFrontZ). Merely climbing over a bolster onto the rest
                // of the bench is not that: it is a box sliding about on a
                // seat, which is the thing the player is supposed to watch and
                // worry about rather than be charged for. The second way a box
                // opens.
                //
                // PAST THE FRONT EDGE **AND ON ITS WAY DOWN**. The front test
                // used to be the z alone, and the forty-corner run caught it
                // lying: under braking the whole stack slides forward together,
                // the top box a little further than the two it is riding on,
                // and the moment its centre crossed the cushion's edge it was
                // declared ON THE FLOOR — lid destroyed, pizza turned loose —
                // while sitting level on top of the stack, twelve centimetres
                // above the seat, held by the box beneath it. Then the corner
                // after slid everything back, and the run ended with a box in
                // the middle of the seat marked FLOOR, open, pizza out: 0.00,
                // and nothing had been hit. That is the same complaint as the
                // wear — a box charged for something nobody could see happen.
                //
                // The z says a box COULD fall; these say it is falling. Nose
                // down past the lid angle is the propped case PanFrontZ was
                // written for (seventy degrees, front edge on the floor); sunk
                // below the cushion's own front lip is a box that has gone over
                // flat. One still level and still up there is overhanging, and
                // overhanging is a thing to watch, not a thing to pay for.
                var inTray = tray.InverseTransformPoint(s.box.position);
                bool overFront = inTray.z > panFrontZ &&
                                 (upness < lidOpenCos ||
                                  inTray.y < PanTop(panFrontZ) - FrontDropM);
                if (inTray.y < -0.12f || overFront) { s.grounded = true; Open(s, LidKickGrounded); }

                // THE SLAM. A box that gathers speed across a seat and stops
                // against the door card has a pizza inside it that did not
                // stop — it kept going and hit the far wall of its own box,
                // which is how toppings end up on one side. The term above
                // cannot see that: the pizza is against the wall for one step
                // and the relative speed is gone before the next.
                //
                // So it is read off the BOX, as the speed it loses in a single
                // step. Friction slows a box at about mu g, seven metres a
                // second squared, which over one step is fourteen centimetres
                // a second; a wall stops it outright. Anything over twenty-five
                // centimetres a second in one step is a wall.
                //
                // This is the dial the original design left for "if the middle
                // band ever needs texture", and it is what makes the seat
                // ladder worth money: on a stock bench a box has 11 cm of
                // run-up and arrives at a metre a second; between a race
                // bucket's bolsters it has one centimetre and never gets going.
                // The island does not translate, so the box's own velocity IS
                // its velocity across the seat.
                //
                // GATED ON HAVING BEEN MOVING, over several steps, and not on
                // a one-step drop. The first version asked only whether the
                // speed fell by a quarter of a metre a second in one step, and
                // the solver answers yes to that constantly: a box resting
                // against a wall a centimetre away jitters in and out of
                // contact at fifty hertz, and every spike back to zero read as
                // a slam. A parked car lost three percent doing nothing, and
                // the seats with the CLOSEST walls — the ones sold as the
                // safest — lost the most, which inverted the whole ladder. A
                // sixty-millisecond smoother on the speed is what a spike
                // cannot climb and a slide across the seat cannot help but.
                //
                // READ FOR EVERY BOX, shut or open. It used to sit below the
                // pizza terms and be skipped for a box with no pizza body —
                // which, now that a shut box's pizza is not a body, would be
                // every shut box, and this term is the only wear a shut box
                // can take (a lid held shut does not spill, so a hard corner
                // costs the dent it makes and nothing else).
                if (!s.grounded)
                {
                    float sp = s.box.linearVelocity.magnitude;
                    if (s.speedEma > SlamMinSpeed && sp < s.speedEma * 0.35f)
                    {
                        // SPLIT AT THE SPEED DRIVING CANNOT REACH. Under it
                        // this is a box thrown about, which costs less each
                        // time and never the order; over it a wall did this,
                        // and that is not capped — see JostleCap and
                        // ImpactSlamSpeed.
                        s.slideWear = Jostle(s.slideWear,
                            Mathf.Min(s.speedEma, ImpactSlamSpeed) * SlamWear);
                        s.impactWear = Mathf.Clamp01(s.impactWear +
                            Mathf.Max(0f, s.speedEma - ImpactSlamSpeed) * SlamWear);
                        // The third way a box opens: a slam hard enough to
                        // pop the lid — see LidPopSpeed.
                        if (!s.open && s.speedEma - sp > LidPopSpeed)
                            Open(s, Mathf.Clamp((s.speedEma - sp) * LidKickPerMps,
                                                LidKickMin, LidKickMax));
                        s.speedEma = sp;    // one slam, counted once
                    }
                    else s.speedEma = Mathf.Lerp(s.speedEma, sp, dt / (SlamTau + dt));
                }

                // Everything below is the PIZZA'S motion, and a shut box's
                // pizza has none: it is a child of the box, not a body, so
                // it cannot escape, cannot jostle, and costs nothing. Only an
                // opened box has a pizza the solver can move.
                if (s.pizzaBody == null) continue;

                // Out of its box: measured against the box, not the world, so
                // a pizza riding along in a box that is itself sliding about is
                // not counted as lost. Sideways past the walls, fallen out
                // below — or ABOVE THE TOP. That third clause did not exist:
                // a pizza lying on the lid had `away` of nought and a positive
                // y, was neither escaped nor scored, and Describe printed the
                // box as shut at 1.00 with a pizza on top of it. The
                // screenshot, asserted impossible now (ShutBoxesWithPizzaOut),
                // and scored when it happens to an OPEN box. The collider's
                // centre, not the body's origin — the origin is the mesh base.
                var inBox = s.box.transform.InverseTransformPoint(
                                s.pizza.TransformPoint(s.pizzaCol.center));
                float away = new Vector2(inBox.x, inBox.z).magnitude;
                if (away > s.escapeRadius || inBox.y < -0.25f || inBox.y > s.topLocal)
                    s.escaped = true;
                // (No snap-back. The old one teleported a "tunnelled" pizza
                // home, origin-to-centre, 9.5 mm high and 7 mm under the
                // ceiling — one of the leaks. A shut box's pizza cannot
                // tunnel now, and an open box's pizza that leaves has left.)

                // Jostling. Only the pizza's motion RELATIVE to its box counts —
                // the whole car is moving and none of that matters to the
                // cheese.
                var rel = s.pizzaBody.linearVelocity - s.box.linearVelocity;
                float slide = rel.magnitude;
                // Jostling, so it shares the slam's ceiling: an open box whose
                // pizza is sliding about inside it is being charged for the
                // open lid already, and for the pizza leaving if it does.
                if (slide > 0.35f)
                    s.slideWear = Jostle(s.slideWear, (slide - 0.35f) * 0.045f * dt);
            }
        }

        /// <summary>
        /// UNLATCH the lid. It stays on the box — see Slot.hinge — and what
        /// happens to it next is SwingLids' business: gravity, the car, and
        /// whatever <paramref name="kickDegPerSec"/> this opening came with.
        ///
        /// Once unlatched it stays unlatched: a box that has been thrown about
        /// does not tuck its own flaps back in. But a lid that falls shut again
        /// is a shut lid, and holds the pizza the way one does.
        /// </summary>
        /// <param name="kickDegPerSec">How fast the lid is thrown up, degrees a
        /// second. Nothing, for a box that has simply been turned past the lid
        /// angle — gravity opens that one on its own.</param>
        void Open(Slot s, float kickDegPerSec = 0f)
        {
            if (s.open) return;
            s.open = true;
            // THE PIZZA FIRST, while the lid is still down: Release reads the
            // box's velocity at the pizza's position, and it has to be the
            // velocity before anything else about the box changes.
            Release(s);
            s.lidVel = Mathf.Max(s.lidVel, kickDegPerSec);
            s.lidShutFor = 0f;
            // (What stood here cut the lid loose: re-parented to the island,
            // a plate collider, a 120 g body and an impulse off the box. Fifty
            // lines of it were about stopping that loose lid being fired six
            // metres down the footwell by its own collider. A lid that cannot
            // leave needs none of them.)
        }

        /// <summary>
        /// ONE STEP OF EVERY HINGE.
        ///
        /// A lid is a uniform plate hinged along one edge, so an acceleration
        /// field a turns it at (3 / 2L)(a . t), t being the way its middle
        /// moves as it opens. The field is what the LID feels riding on its
        /// box: gravity, plus the same pseudo-force every loose body on the
        /// island gets for the car's motion, LESS the box's own acceleration.
        /// That last term is the whole character of it. A box at rest on the
        /// seat has none, so its lid is held down by gravity and tugged by
        /// the car. A box in free fall is accelerating at exactly the field,
        /// so its lid feels nothing and keeps whatever swing it left with —
        /// which is a lid flapping open as a box goes off the seat. And a box
        /// that stops dead against a door card has a lid that does not.
        ///
        /// It STOPS against things (LidBlocked): the box stacked on top of it,
        /// which holds it shut; the seat back, which it ends up leaning on at
        /// about ninety-five degrees; the floor. Blocked means it stays where
        /// it was and loses its swing — card against cloth does not bounce.
        /// </summary>
        void SwingLids(float dt, Vector3 push)
        {
            foreach (var s in slots)
            {
                if (s.box == null || s.hinge == null) continue;

                // Tracked for every box, latched or not, so the first step
                // after a lid unlatches is not differencing against zero.
                Vector3 v = s.box.linearVelocity;
                s.boxAccel = Vector3.Lerp(s.boxAccel, (v - s.lastBoxVel) / dt, dt / (LidAccelTau + dt));
                s.lastBoxVel = v;
                if (!s.open) continue;

                var bt = s.box.transform;
                float th = s.lidDeg * Mathf.Deg2Rad;
                Vector3 tang = -Mathf.Sin(th) * bt.forward + Mathf.Cos(th) * bt.up;
                Vector3 field = Physics.gravity + push - s.boxAccel;
                float acc = 1.5f / s.lidLen * Vector3.Dot(field, tang) * Mathf.Rad2Deg;
                s.lidVel = (s.lidVel + acc * dt) * Mathf.Exp(-LidDamping * dt);

                float want = Mathf.Clamp(s.lidDeg + s.lidVel * dt, 0f, LidMaxDeg);
                if ((want <= 0f && s.lidVel < 0f) || (want >= LidMaxDeg && s.lidVel > 0f)) s.lidVel = 0f;
                if (want != s.lidDeg && LidBlocked(s, want)) { want = s.lidDeg; s.lidVel = 0f; }
                if (want != s.lidDeg)
                {
                    s.lidDeg = want;
                    // About the box's own x, front edge UP: a point ahead of the
                    // hinge rises for a negative turn about x.
                    s.hinge.localRotation = Quaternion.Euler(-want, 0f, 0f);
                    if (want > s.lidPeakDeg) s.lidPeakDeg = want;
                }

                // A PIZZA IS ONLY A BODY WHILE ITS LID IS UP. The lid is down
                // and still, the pizza is in there and at rest: it is packed,
                // exactly as it was before the box ever opened — a child of the
                // box with its collider off. That is not tidiness. A live body
                // under a nine millimetre ceiling is the 2026-09-07 bug ("the
                // pizza clips through the box, eventually breaking through and
                // sitting on top"), and a lid that can fall shut again would
                // otherwise bring it back. It is let out the moment the lid
                // lifts far enough for a pizza to get past.
                bool shut = s.lidDeg <= LidShutDeg && Mathf.Abs(s.lidVel) < 5f;
                s.lidShutFor = shut ? s.lidShutFor + dt : 0f;
                if (s.pizzaBody != null)
                {
                    if (s.lidShutFor > LidRestS && !s.escaped && PizzaSettledInside(s)) Capture(s);
                }
                else if (s.lidDeg > LidAjarDeg) Release(s);
            }
        }

        /// <summary>
        /// Would the lid, turned to <paramref name="deg"/>, be inside something
        /// that is not its own box?
        ///
        /// Asked of the ceiling plate — the lid's top face, which is the part
        /// that leads going up and the part that lands coming down — as an
        /// overlap query at the pose it would have. Its own box's colliders do
        /// not count; everything else on the island does, its own pizza
        /// included: a lid does come to rest on a pizza that is half out of
        /// the box.
        ///
        /// EXACTLY the plate, no smaller — see BuildBox for why the plate is
        /// narrower than the box and why the sweep must not be narrower than
        /// the plate.
        /// </summary>
        bool LidBlocked(Slot s, float deg)
        {
            var bt = s.box.transform;
            var turn = Quaternion.Euler(-deg, 0f, 0f);
            Vector3 centre = bt.TransformPoint(s.hingeLocal + turn * (s.plateCentre - s.hingeLocal));
            Vector3 half = Vector3.Scale(s.plateSize, bt.lossyScale) * 0.5f;
            int n = Physics.OverlapBoxNonAlloc(centre, half, lidHits, bt.rotation * turn, ~0,
                                               QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = lidHits[i];
                lidHits[i] = null;
                if (c == null || c.attachedRigidbody == s.box) continue;
                s.lidStoppedBy = c.name + " at " + deg.ToString("0") + " deg (its bounds " +
                                 c.bounds.size.ToString("F3") + " m)";
                return true;
            }
            return false;
        }

        /// <summary>Is the released pizza back where a shut lid holds it —
        /// inside its own box, by the same test Assess uses to call it
        /// escaped only tighter, and no longer moving against it?</summary>
        bool PizzaSettledInside(Slot s)
        {
            if (s.pizza == null || s.pizzaCol == null || s.pizzaBody == null) return false;
            var inBox = s.box.transform.InverseTransformPoint(s.pizza.TransformPoint(s.pizzaCol.center));
            if (new Vector2(inBox.x, inBox.z).magnitude > s.escapeRadius * 0.6f) return false;
            if (inBox.y < -0.25f || inBox.y > s.topLocal) return false;
            return (s.pizzaBody.linearVelocity - s.box.GetPointVelocity(s.pizzaBody.worldCenterOfMass))
                       .magnitude < 0.15f;
        }

        /// <summary>
        /// THE PIZZA IS PACKED AGAIN: Release, backwards. Its body goes, its
        /// collider goes off, and it becomes a child of the box WHERE IT LIES —
        /// not snapped home. It slid to one side of the box and that is where
        /// the customer will find it.
        /// </summary>
        void Capture(Slot s)
        {
            var prb = s.pizzaBody;
            loose.Remove(prb);
            // Frozen first: in play mode Destroy waits for the end of the
            // frame, and until then this is still a body — one with no
            // collider, which would fall through its own box.
            prb.isKinematic = true;
            s.pizzaCol.enabled = false;
            s.pizza.SetParent(s.box.transform, true);
            Kill(prb);
            s.pizzaBody = null;
        }

        /// <summary>
        /// THE PIZZA BECOMES A BODY. Called when a box unlatches and again
        /// whenever its lid lifts after lying shut (see SwingLids, which packs
        /// the pizza back in under a lid that has come down): a shut box's
        /// pizza is a child of the box with no physics of its own (see
        /// Slot.pizza), so this is the moment it starts to exist for the
        /// solver — and the only way it ever gets out of a box.
        ///
        /// It leaves with the box's kinematics AT ITS OWN POSITION: the box's
        /// point velocity there, and the box's spin, read BEFORE the ceiling
        /// goes and the lid is shoved off. So it neither arrives standing
        /// still inside a box doing five metres a second — the "pasted on"
        /// look that was the reason the pizza used to be a body from frame
        /// one — nor inherits the lid's shove.
        /// </summary>
        void Release(Slot s)
        {
            if (s.pizza == null || s.pizzaCol == null || s.pizzaBody != null) return;
            Vector3 centre = s.pizza.TransformPoint(s.pizzaCol.center);
            Vector3 vel = s.box != null ? s.box.GetPointVelocity(centre) : Vector3.zero;
            Vector3 spin = s.box != null ? s.box.angularVelocity : Vector3.zero;

            // Out from under the box (worldPositionStays: it is where it is),
            // then a body, THEN the collider — a live collider on a bodiless
            // child would join the box's compound for the instant between.
            s.pizza.SetParent(transform, true);
            // THE ONE IT ALREADY HAS, if Capture's is still there. In play mode
            // Destroy waits for the end of the FRAME, and a frame can hold
            // several physics steps (three, at the 16 fps a phone drops to):
            // packed in the first, and a wall in the ones after it throws the
            // lid past LidAjarDeg while the old body is still pending. AddComponent then refuses ("already added"), returns
            // null, and the line after this was a NullReferenceException inside
            // FixedUpdate. Reusing it is safe either way: if it was pending it
            // dies at the end of the frame, pizzaBody reads as null on the next
            // step, and SwingLids releases the pizza again into a fresh one.
            var prb = s.pizza.GetComponent<Rigidbody>();
            if (prb == null) prb = s.pizza.gameObject.AddComponent<Rigidbody>();
            if (prb == null) return;
            prb.isKinematic = false;
            prb.mass = PizzaMass;
            prb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            prb.interpolation = RigidbodyInterpolation.Interpolate;
            prb.linearDamping = 0.5f;
            prb.angularDamping = 1.8f;
            prb.sleepThreshold = 0f;    // see the box in BuildBox
            s.pizzaCol.enabled = true;
            prb.linearVelocity = vel;
            prb.angularVelocity = spin;
            s.pizzaBody = prb;
            s.everLoose = true;
            loose.Add(prb);
        }

        /// <summary>
        /// Destroy that works in both worlds. The harness runs in EDIT mode,
        /// where Object.Destroy logs "may not be called from edit mode" and
        /// does nothing — so every box the sim ever "opened" kept its
        /// ceiling, and every spill it reported was a tunnel through a shut
        /// box (cargoshot.log has the three errors, one per opened box).
        /// GaugeCluster's idiom.
        /// </summary>
        static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        // ------------------------------------------------------------------
        // THE HARNESS'S QUESTIONS. Nothing in the game reads these; they exist
        // so PizzaCargoSim can assert the two things the owner reported —
        // a pizza on top of a shut box, and a box that shrugged off a wall —
        // are impossible and untrue respectively.

        bool Valid(int i) => i >= 0 && i < slots.Count;
        /// <summary>Has box <paramref name="i"/>'s lid been UNLATCHED? It may
        /// be standing open, folded back or lying shut again — see LidDeg. It
        /// is never off.</summary>
        public bool IsOpen(int i) => Valid(i) && slots[i].open;
        /// <summary>Has box <paramref name="i"/> left the seat for the floor?</summary>
        public bool IsGrounded(int i) => Valid(i) && slots[i].grounded;
        /// <summary>Is box <paramref name="i"/>'s pizza out of it? Only ever
        /// true of an OPEN box — see Assess.</summary>
        public bool PizzaEscaped(int i) => Valid(i) && slots[i].escaped;
        /// <summary>What box <paramref name="i"/> alone would be graded at.
        /// <see cref="Condition"/> is the mean, and a mean can hide a ruined
        /// box behind two good ones.</summary>
        public float BoxCondition(int i) => Valid(i) ? slots[i].Condition : 1f;

        /// <summary>
        /// Has this box's pizza been handed to the solver — i.e. is it a body
        /// that CAN fall out, rather than a child of a shut box?
        ///
        /// The invariant worth asserting about a box turned onto its lid. How
        /// FAR the pizza then moves is not: a box that ends up lying flat on
        /// the cushion has its mouth against the seat and 18 mm of interior
        /// clearance, so where the pizza settles inside that is solver noise —
        /// three builds of the same code measured 13 mm, 2 mm and -1 mm. The
        /// harness is documented as chaotic across builds for exactly this
        /// reason, and a floor pinned from one sample of it is a test that
        /// fails on the next unrelated edit. Whether the box opening made the
        /// pizza loose is the same answer every time — asked as "has it EVER
        /// been a body", because a lid that comes down over a settled pizza
        /// packs it again (SwingLids).
        /// </summary>
        public bool PizzaLoose(int i) => Valid(i) && (slots[i].pizzaBody != null || slots[i].everLoose);

        /// <summary>
        /// How wide box <paramref name="i"/>'s PIZZA COLLIDER is, as a fraction
        /// of the box it is in — both in metres. Under one, or it does not fit.
        ///
        /// It was 1.26. The collider was sized in the box's local units and
        /// used as metres, and because a shut box's pizza has its collider
        /// switched off, nothing anywhere could tell: not the at-rest case, not
        /// the shut-box integrity run, not a picture. It only existed once a
        /// box opened, and then only as "the pizza flew out". A number that is
        /// wrong while it is disabled needs a test that reads it disabled.
        /// </summary>
        public float PizzaWidthOverBox(int i)
        {
            if (!Valid(i) || slots[i].pizzaCol == null || slots[i].box == null) return 0f;
            var s = slots[i];
            Vector3 pz = Vector3.Scale(s.pizzaCol.size, s.pizza.lossyScale);
            Vector3 bx = Vector3.Scale(s.boxTopSize, s.box.transform.lossyScale);
            return Mathf.Max(pz.x / Mathf.Max(1e-4f, bx.x), pz.z / Mathf.Max(1e-4f, bx.z));
        }

        /// <summary>How far the foot of that collider stands above the top of
        /// the box's floor, in metres. Negative is inside the floor — which is
        /// where the same slip put it, four millimetres down.</summary>
        public float PizzaFloorClearanceM(int i)
        {
            if (!Valid(i) || slots[i].pizzaCol == null || slots[i].box == null) return 0f;
            var s = slots[i];
            var bt = s.box.transform;
            float centreY = bt.InverseTransformPoint(s.pizza.TransformPoint(s.pizzaCol.center)).y;
            float halfLocal = s.pizzaCol.size.y * s.pizza.lossyScale.y * 0.5f / Mathf.Max(1e-4f, bt.lossyScale.y);
            return (centreY - halfLocal - s.floorTopLocal) * bt.lossyScale.y;
        }

        /// <summary>Is box <paramref name="i"/>'s pizza a body RIGHT NOW — out
        /// from under a lifted lid — as opposed to packed?</summary>
        public bool PizzaIsBody(int i) => Valid(i) && slots[i].pizzaBody != null;

        /// <summary>
        /// Throw box <paramref name="i"/>'s lid up at <paramref name="degPerSec"/>,
        /// unlatching it first if it is latched. The harness's way of asking
        /// what a lid DOES, without having to arrange a crash that happens to
        /// pop one: the hinge is one degree of freedom on a box at rest, so
        /// unlike everything else in this rig its answer is the same in every
        /// build.
        /// </summary>
        public void PopLid(int i, float degPerSec)
        {
            if (!Valid(i)) return;
            var s = slots[i];
            if (!s.open) Open(s, degPerSec);
            else s.lidVel = Mathf.Max(s.lidVel, degPerSec);
        }

        /// <summary>The widest box <paramref name="i"/>'s lid has swung, in
        /// degrees. A case is read once, at its end, and a lid that flapped
        /// up and fell shut again would otherwise never have opened.</summary>
        public float LidPeakDeg(int i) => Valid(i) ? slots[i].lidPeakDeg : 0f;
        /// <summary>Where it is now.</summary>
        public float LidDeg(int i) => Valid(i) ? slots[i].lidDeg : 0f;
        /// <summary>What last stopped it swinging, or null.</summary>
        public string LidStoppedBy(int i) => Valid(i) ? slots[i].lidStoppedBy : null;

        /// <summary>
        /// Lids that are not on their box. ZERO, always: "they should be hinged
        /// on like a real pizza box, never falling off". Counted rather than
        /// assumed, at every reading the harness takes, because the first
        /// version of this rig cut the lid loose on purpose and the next
        /// person to want a lid to do something dramatic will reach for the
        /// same thing.
        /// </summary>
        public int LidsOffTheirBox()
        {
            int n = 0;
            foreach (var s in slots)
            {
                if (s.box == null || s.lid == null) continue;
                if (!s.lid.IsChildOf(s.box.transform)) { n++; continue; }
                // And still on the hinge LINE: the pivot has not moved in the
                // box's frame, whatever the lid's angle.
                if (s.hinge == null || (s.hinge.localPosition - s.hingeLocal).sqrMagnitude > 1e-8f) n++;
            }
            return n;
        }

        /// <summary>Box <paramref name="i"/>'s velocity in the SEAT's axes —
        /// the harness's per-step trace, for reading what a kick actually
        /// did to a box between one solver step and the next.</summary>
        public Vector3 BoxVelocityLocal(int i) =>
            Valid(i) && slots[i].box != null && tray != null
                ? tray.InverseTransformDirection(slots[i].box.linearVelocity) : Vector3.zero;
        /// <summary>Its angular velocity in the seat's axes, rad/s.</summary>
        public Vector3 BoxSpinLocal(int i) =>
            Valid(i) && slots[i].box != null && tray != null
                ? tray.InverseTransformDirection(slots[i].box.angularVelocity) : Vector3.zero;
        /// <summary>How upright the box is against the seat: the cosine Assess
        /// tests against LidOpenTiltDeg.</summary>
        public float BoxUpness(int i) =>
            Valid(i) && slots[i].box != null && tray != null
                ? Vector3.Dot(slots[i].box.transform.up, tray.up) : 1f;
        /// <summary>Where box <paramref name="i"/>'s pizza is, in the seat's
        /// axes (its collider centre) — for the harness to say where a loose
        /// pizza went, not only how far.</summary>
        public Vector3 PizzaLocal(int i) =>
            Valid(i) && slots[i].pizza != null && slots[i].pizzaCol != null && tray != null
                ? tray.InverseTransformPoint(slots[i].pizza.TransformPoint(slots[i].pizzaCol.center))
                : Vector3.zero;
        /// <summary>And its lid's origin, likewise.</summary>
        public Vector3 LidLocal(int i) =>
            Valid(i) && slots[i].lid != null && tray != null
                ? tray.InverseTransformPoint(slots[i].lid.position) : Vector3.zero;

        /// <summary>The pizza's collider centre in its box's frame: composed
        /// locally while it is a child (exact), through the world while it is
        /// a body (half a millimetre of grain at y = -4000, which is nothing
        /// against the centimetres a loose pizza moves).</summary>
        Vector3 PizzaCentreInBoxAny(Slot s) =>
            s.pizzaBody == null && s.pizza.parent == s.box.transform
                ? PizzaCentreInBox(s.pizza, s.pizzaCol)
                : s.box.transform.InverseTransformPoint(s.pizza.TransformPoint(s.pizzaCol.center));

        /// <summary>
        /// How far box <paramref name="i"/>'s pizza is from where it was
        /// packed, in METRES, in the box's own frame. Zero by construction
        /// while the box is shut — MEASURED rather than assumed, so that the
        /// day someone makes it a body again the self-test says so.
        /// </summary>
        public float PizzaHomeError(int i)
        {
            if (!Valid(i)) return 0f;
            var s = slots[i];
            if (s.pizza == null || s.pizzaCol == null || s.box == null) return 0f;
            // Box-local to metres: the prefab's scale is uniform.
            return Vector3.Scale(PizzaCentreInBoxAny(s) - s.homeLocal,
                                 s.box.transform.lossyScale).magnitude;
        }

        /// <summary>
        /// How far box <paramref name="i"/>'s pizza has moved OFF THE FLOOR of
        /// its box, in metres, signed toward the lid. The reading for a box
        /// on its lid: a loose pizza there drops the interior's height onto
        /// the seat and reads about three centimetres, which the home error
        /// alone cannot tell from a pizza that slid to a wall — and "escaped"
        /// never fires for it, because a pizza under an upturned box is still
        /// inside its rim. (Turned to 110 rather than 180 the pizza stayed
        /// put, and rightly: gravity in the box's frame was 0.94 g into the
        /// side wall and 0.34 g out of the mouth, and 0.7 of the wall load
        /// holds that; it takes 125 degrees before a pizza can leave.)
        /// </summary>
        public float PizzaOffFloor(int i)
        {
            if (!Valid(i)) return 0f;
            var s = slots[i];
            if (s.pizza == null || s.pizzaCol == null || s.box == null) return 0f;
            return (PizzaCentreInBoxAny(s).y - s.homeLocal.y) * s.box.transform.lossyScale.y;
        }

        /// <summary>Is the pizza's centre above its box's top face — on the
        /// lid, or gone over the rim?</summary>
        bool PizzaAbove(Slot s) =>
            s.pizza != null && s.pizzaCol != null && s.box != null &&
            PizzaCentreInBoxAny(s).y > s.topLocal;

        /// <summary>
        /// THE SCREENSHOT, AS A COUNT: shut boxes whose pizza is not where it
        /// was packed (more than five millimetres off — the world round trip's
        /// grain is half of one) or is above the box. Must be zero, always,
        /// everywhere in the suite; the sim tallies it at every reading.
        /// </summary>
        public int ShutBoxesWithPizzaOut()
        {
            int n = 0;
            for (int i = 0; i < slots.Count; i++)
            {
                var s = slots[i];
                if (s.open || s.pizza == null) continue;
                if (PizzaHomeError(i) > 0.005f || PizzaAbove(s)) n++;
            }
            return n;
        }

        /// <summary>
        /// THE HARNESS'S HAND: turn box <paramref name="i"/> over by
        /// <paramref name="rollDeg"/> about the seat's forward axis, lifted
        /// so its lowest corner clears the pan, at rest, and leave the rest
        /// to physics.
        ///
        /// Because no motion of the SEAT tumbles a box on a bench. The roll
        /// case's trace showed a lone box flat against the ridge at seventy
        /// degrees — up 0.98 to the tray from the first frame to the last —
        /// since a ridge that stands above a floor-level centre of mass is a
        /// stop and not a fulcrum, and the door card turns with the seat.
        /// What that case had been reading as "tumbled" was the harness
        /// whipping the tray back through the box (see MaxTiltRateDeg). A
        /// box turns over in the game by being thrown off a stack or spun by
        /// a wall, and the tilt rule in Assess plus Release are what a
        /// tumble exercises — so the box is turned by hand and the seat is
        /// left alone.
        /// </summary>
        /// <summary>
        /// How deep, in metres, the worst box or bottle is sunk INTO the seat
        /// model's colliders right now. A load at rest on a seat should read a
        /// millimetre or two of contact offset; anything more is a box drawn
        /// through the upholstery, which is what the owner saw on the
        /// professional bucket before its colliders were baked in metres.
        /// </summary>
        public float SeatPenetration()
        {
            var load = new List<Collider>();
            foreach (var s in slots)
                if (s.box != null) load.AddRange(s.box.GetComponentsInChildren<Collider>());
            foreach (var b in bottles)
                if (b != null) load.AddRange(b.GetComponentsInChildren<Collider>());
            return SunkInSeat(load);
        }

        /// <summary>How deep the deepest of <paramref name="load"/> is sunk
        /// into the seat model's colliders, in metres, at the poses their
        /// transforms hold right now. Zero on the slab bench.</summary>
        float SunkInSeat(IList<Collider> load)
        {
            var seatModel = tray != null ? tray.Find("SeatModel") : null;
            if (seatModel == null) return 0f;
            var seatCols = seatModel.GetComponentsInChildren<Collider>();
            float worst = 0f;
            foreach (var a in load)
            {
                if (a == null || !a.enabled || a.isTrigger) continue;
                foreach (var sc in seatCols)
                {
                    if (!sc.enabled) continue;
                    if (Physics.ComputePenetration(a, a.transform.position, a.transform.rotation,
                                                   sc, sc.transform.position, sc.transform.rotation,
                                                   out _, out float d))
                        worst = Mathf.Max(worst, d);
                }
            }
            return worst;
        }

        public void TurnBoxOver(int i, float rollDeg)
        {
            if (!Valid(i) || slots[i].box == null || tray == null) return;
            var rb = slots[i].box;
            var t = rb.transform;
            t.rotation = tray.rotation * PanRot * Quaternion.Euler(0f, 0f, rollDeg);
            // A centimetre clear of the pan at the turned box's lowest
            // corner, allowing for the cushion's rise under the box's front:
            // the pan is pitched in z and the turn is about z, so the box's
            // z extent is what it was.
            var b = Bounds(rb.gameObject);
            float clear = tray.TransformPoint(0f, PanTop(b.extents.z), 0f).y + 0.01f;
            if (b.min.y < clear) t.position += tray.up * (clear - b.min.y);
            rb.position = t.position;
            rb.rotation = t.rotation;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.WakeUp();
        }

        /// <summary>
        /// THE HARNESS'S OTHER HAND: put box <paramref name="i"/> where it was
        /// stacked, moved <paramref name="alongPanM"/> forward ALONG THE PAN,
        /// lying at the pan's angle, at rest, and leave the settling to
        /// physics. Returns how far it had to be lifted to clear the seat's
        /// padding (zero where the cushion is under the pan's line).
        ///
        /// For a case that needs a box somewhere it was not spawned, without
        /// asking the solver to take it there. Case 11 used to SHOVE a lone
        /// box forward at 1.3 g for 22 steps against a pan that holds about
        /// 0.9: a slide driven by the difference, across a seat of convex
        /// pieces, so where it stopped (13-15 cm in five bakes, 29 cm and on
        /// the floor in a sixth) depended on the order the bake's objects
        /// came out in and not on the code. A
        /// placement integrates nothing. The pose is arithmetic on the spawn
        /// point, and the physics after it is a box at rest settling a few
        /// millimetres onto a cushion that holds it with most of its grip to
        /// spare: a stable rest, where a difference in the last bit of a
        /// float dies away instead of growing.
        /// </summary>
        public float PlaceBoxAlongPan(int i, float alongPanM)
        {
            if (!Valid(i) || slots[i].box == null || tray == null) return 0f;
            var rb = slots[i].box;
            var t = rb.transform;
            // The spawn's own pose: base on the pan's normal, the spawn's
            // clearance above the pan's line, turned to the pan. Moved along
            // the pan it stays exactly that far above the line.
            t.rotation = tray.rotation * PanRot;
            t.position = tray.TransformPoint(slots[i].startLocal + PanRot * new Vector3(0f, 0f, alongPanM));
            // The line is not the cushion. Where the padding stands proud of
            // it the box would be handed to the solver INSIDE the seat, and
            // the solver's answer to that is to fire it out: lift it clear.
            var cols = rb.GetComponentsInChildren<Collider>();
            float lifted = 0f;
            while (lifted < 0.05f && SunkInSeat(cols) > 0f)
            {
                t.position += t.up * 0.001f;
                lifted += 0.001f;
            }
            rb.position = t.position;
            rb.rotation = t.rotation;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.WakeUp();
            return lifted;
        }

        // ------------------------------------------------------------------
        static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<MeshRenderer>(true);
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one * 0.1f);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>One face of a box's compound collider, as a child so each
        /// face can be sized on its own and the ceiling can be hung on the
        /// lid's hinge and turn with it.</summary>
        static Collider Wall(GameObject box, string name, Vector3 localCentre, Vector3 localSize)
        {
            var go = new GameObject(name);
            go.transform.SetParent(box.transform, false);
            var c = go.AddComponent<BoxCollider>();
            c.center = localCentre;
            c.size = localSize;
            return c;
        }

        /// <summary>
        /// One piece of the seat. `visible` false leaves the collider and turns
        /// the renderer off.
        ///
        /// Most of this rig is invisible on purpose. The owner asked for "just
        /// the car seat and pizzas" with transparency around them, and said of
        /// the door specifically that it is "not shown" — so the door card, the
        /// tunnel, the bolsters and the footwell all still confine the cargo and
        /// none of them are drawn. What is left in frame is a seat with pizza on
        /// it and the game behind it, which is the whole brief.
        /// </summary>
        GameObject Slab(Transform parent, string name, Vector3 localCentre, Vector3 size,
                        bool visible = true, float pitchDeg = 0f)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localCentre;
            go.transform.localRotation = Quaternion.Euler(pitchDeg, 0f, 0f);
            go.transform.localScale = size;

            var col = go.GetComponent<Collider>();
            if (col != null && grip != null) col.sharedMaterial = grip;
            var mr = go.GetComponent<MeshRenderer>();
            var shader = Shader.Find("PSX/Lit");
            if (shader != null)
            {
                var m = new Material(shader) { hideFlags = HideFlags.DontSave };
                // Seat-cloth grey. Deliberately drab: the cargo is the subject
                // of this picture and the seat is the thing it is on.
                m.color = name == "Footwell" ? new Color(0.20f, 0.20f, 0.22f)
                                             : new Color(0.34f, 0.33f, 0.36f);
                mr.sharedMaterial = m;
            }
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.enabled = visible;
            return go;
        }
    }

    /// <summary>Resource paths for the baked cargo, in one place so the baker's
    /// naming and the runtime's loading cannot drift.</summary>
    public static class PizzaCargoBakerNames
    {
        public const string Dir = "PizzaCargo/";
        public static string Topping(int i) => Dir + "pizza_top_" + Mathf.Max(0, i);
        public static string Slice(int i) => Dir + "pizza_slice_" + Mathf.Max(0, i);
        /// <summary>One prefab, assembled: its `Lid` is a child, not a separate
        /// asset. The closed box's HEIGHT is what every consumer needs.</summary>
        public const string Box = Dir + "pizza_box";
        /// <summary>The 2 litre bottle that rides with the order. Baked from
        /// the owner's own grocery shelf (Art/LifeSim/Groceries) and standing
        /// on its own base, so the runtime stands one up by putting its origin
        /// on the seat and lays one down by turning it ninety degrees.</summary>
        public const string Bottle = Dir + "soda_bottle";
        /// <summary>The owner's padded seat, stood up by the baker with its
        /// `SquabPoint` and `CushionFront` landmarks as children — see
        /// PizzaCargo.BuildIsland.</summary>
        public const string Seat = Dir + "car_seat";
        /// <summary>A rung's own seat — the owner's buckets are car_seat_3 and
        /// car_seat_4. A rung without one rides on <see cref="Seat"/>.</summary>
        public static string SeatFor(int stage) => Seat + "_" + stage;
        /// <summary>How many looks the baker writes — the four bottles of the
        /// shelf's second row, cola first and lemon-lime second because most
        /// orders carry one bottle or two, then citrus and the other
        /// lemon-lime. Variant 0 is
        /// <see cref="Bottle"/> itself, so a load that only knows the old name
        /// still gets a bottle.</summary>
        public const int BottleVariants = 4;
        /// <summary>The i-th look, wrapping, so an order's second bottle is
        /// never the same colour as its first.</summary>
        public static string BottleVariant(int i)
        {
            int v = ((i % BottleVariants) + BottleVariants) % BottleVariants;
            return v == 0 ? Bottle : Bottle + "_" + v;
        }
        /// <summary>Load the i-th look, or the base bottle if that variant was
        /// never baked — a bake from before the variants existed has only
        /// the one.</summary>
        public static GameObject LoadBottle(int i) =>
            PSXTexDecode.LoadPrefab(BottleVariant(i)) ?? PSXTexDecode.LoadPrefab(Bottle);
        /// <summary>How many toppings the baker writes. A saved order names its
        /// pizzas by index into this, so it is append-only.</summary>
        public const int ToppingCount = 10;
    }
}
