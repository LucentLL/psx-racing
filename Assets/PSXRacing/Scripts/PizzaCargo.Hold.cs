using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// The driver's hand on the stack (<see cref="PizzaHold"/>, 2026-12-31).
    /// No glue: a palm that presses on the top box and, by friction, keeps it
    /// from sliding away under it.
    ///   the press      <see cref="HoldPressN"/> down, which every box below
    ///                  feels as weight - that is what steadies the lower ones
    ///   sideways       a springy arm; past <see cref="HoldSideN"/> the palm
    ///                  slips: the hand stays, the box slides on under it, and
    ///                  nothing is pulled back to the middle
    /// A hard hit (its own channel, metres a second at once) goes through it.
    /// </summary>
    public partial class PizzaCargo
    {
        /// <summary>How firmly the hand is on the boxes, 0..1 (PizzaHold sets it; the harness too).</summary>
        [System.NonSerialized] public float Hold;

        /// <summary>A hand leaning on a box: newtons down, and across before it slips.</summary>
        public static float HoldPressN = 11f, HoldSideN = 33f;
        /// <summary>The arm's give, newtons a metre and newtons a metre a second: the driver is thrown about as well.</summary>
        public static float HoldSpring = 330f, HoldDamp = 25f;
        /// <summary>A load that stays walks the hand along: this share of the arm's way, a second.</summary>
        public static float HoldCreep = 0.32f;
        /// <summary>A box torn away faster than this is lost, metres a second; so long until the hand is back on it.</summary>
        const float HoldLostMps = 4f, HoldLostSec = 0.7f;
        /// <summary>Level enough to lay a hand on.</summary>
        const float HoldUpness = 0.9f;
        /// <summary>From the box's inboard edge to the palm, and the farthest over the seat an arm gets, metres.</summary>
        const float PalmIn = 0.12f, PalmReach = 0.04f;

        int heldBox = -1;
        bool pressing;
        float lostFor;
        Vector3 palmOnBox;       // from the box's middle, in the box's turn (metres), on its top face
        Vector3 palmAnchor;      // where the arm has it with no load, in the tray's frame

        /// <summary>There is a box on the seat, level, to lay a hand on.</summary>
        public bool CanHold => TopBox() >= 0;

        /// <summary>+1: the passenger seat is on the car's right, the driver's hand comes from the left.</summary>
        float DoorSide => car != null && DriveSide.IsRHD(car) ? -1f : 1f;

        /// <summary>The highest box still lying on the seat, or -1.</summary>
        int TopBox()
        {
            int best = -1;
            float top = float.MinValue;
            if (tray == null) return -1;
            for (int i = 0; i < slots.Count; i++)
            {
                var s = slots[i];
                if (s.box == null || s.grounded || s.open || BoxUpness(i) < HoldUpness) continue;
                float y = tray.InverseTransformPoint(s.box.position).y;
                if (y > top) { top = y; best = i; }
            }
            return best;
        }

        /// <summary>Where on box <paramref name="i"/> the palm goes: its near edge, clear of a bottle lying on it.</summary>
        Vector3 PalmSpot(int i)
        {
            var bt = slots[i].box.transform;
            float half = BoxHalf(i), side = DoorSide;
            // the box as it lies: its near edge, seen along the car
            float yaw = Mathf.Repeat((Quaternion.Inverse(tray.rotation) * bt.rotation).eulerAngles.y + 45f, 90f) - 45f;
            var flat = Quaternion.Inverse(Quaternion.Inverse(tray.rotation) * bt.rotation) * Quaternion.Euler(0f, yaw, 0f);
            float centre = tray.InverseTransformPoint(bt.position).x * side;
            float x = Mathf.Min(-half + PalmIn, PalmReach - centre);      // slid to the door: only its near edge is in reach
            x = Mathf.Max(x, -half + 0.05f) * side;
            float best = -0.02f, room = -1f;
            foreach (float z in new[] { -0.02f, -0.13f, 0.10f })
            {
                var at = bt.position + bt.rotation * (flat * new Vector3(x, 0f, z));
                float near = 9f;
                foreach (var b in bottles)
                {
                    if (b == null) continue;
                    var d = tray.InverseTransformVector(b.GetComponent<Collider>().bounds.center - at);
                    if (d.y > -0.02f) near = Mathf.Min(near, Mathf.Abs(d.z));
                }
                if (near > 0.13f) { best = z; break; }
                if (near > room) { room = near; best = z; }
            }
            var p = flat * new Vector3(x, 0f, best);
            p.y = BoxTop(i);
            return p;
        }

        float BoxHalf(int i)
        {
            var c = slots[i].ceiling as BoxCollider;
            var s = c != null ? Vector3.Scale(c.size, c.transform.lossyScale) : new Vector3(0.41f, 0f, 0.41f);
            return 0.5f * Mathf.Min(Mathf.Abs(s.x), Mathf.Abs(s.z));
        }

        float BoxTop(int i) => slots[i].topLocal * slots[i].box.transform.lossyScale.y;

        Vector3 PalmWorld(int i) => slots[i].box.transform.position + slots[i].box.transform.rotation * palmOnBox;

        /// <summary>For the arm (CockpitArms): the palm's place on the top box now and the lid's up, on the
        /// island; false with nothing to hold.</summary>
        public bool Palm(out Vector3 at, out Vector3 up)
        {
            at = up = Vector3.zero;
            if (heldBox < 0 || heldBox >= slots.Count || slots[heldBox].box == null || BoxUpness(heldBox) < HoldUpness || slots[heldBox].grounded)
            {
                heldBox = TopBox();
                if (heldBox < 0) return false;
                palmOnBox = PalmSpot(heldBox);
                pressing = false;
            }
            up = slots[heldBox].box.transform.up;
            at = PalmWorld(heldBox);
            if (lostFor > 0f) { at = tray.TransformPoint(palmAnchor); up = tray.up; }   // (torn away: the hand is where it was)
            return true;
        }

        /// <summary>The hand has gone: next time it looks for its place anew.</summary>
        public void PalmOff() { heldBox = -1; pressing = false; lostFor = 0f; }

        /// <summary>One step of the hand on the boxes (Tick).</summary>
        void HoldStep()
        {
            if (Hold <= 0f) { pressing = false; return; }
            if (lostFor > 0f && (lostFor -= Time.fixedDeltaTime) <= 0f) PalmOff();
            if (lostFor > 0f || !Palm(out var at, out _)) return;
            var rb = slots[heldBox].box;
            var here = tray.InverseTransformPoint(at);
            if (!pressing) { palmAnchor = here; pressing = true; }
            // down, and along the seat against the box's slide
            var off = here - palmAnchor; off.y = 0f;
            var v = tray.InverseTransformDirection(rb.GetPointVelocity(at)); v.y = 0f;
            if (v.magnitude > HoldLostMps) { palmAnchor = here; lostFor = HoldLostSec; return; }
            palmAnchor += off * (HoldCreep * Time.fixedDeltaTime);
            var f = -off * HoldSpring - v * HoldDamp;
            float cap = HoldSideN * Hold;
            if (f.sqrMagnitude > cap * cap)
            {
                // it slides on under the palm, which stays at the arm's length
                f = f.normalized * cap;
                var stay = palmAnchor - f / HoldSpring; stay.y = here.y;
                palmOnBox = Quaternion.Inverse(rb.transform.rotation) * (tray.TransformPoint(stay) - rb.transform.position);
                palmOnBox.y = BoxTop(heldBox);
                float edge = BoxHalf(heldBox) - 0.02f;
                if (Mathf.Abs(palmOnBox.x) > edge || Mathf.Abs(palmOnBox.z) > edge) heldBox = -1;   // gone from under it: a new grip next step
            }
            rb.AddForceAtPosition(tray.TransformDirection(f + Vector3.down * (HoldPressN * Hold)), at, ForceMode.Force);
        }
    }
}
