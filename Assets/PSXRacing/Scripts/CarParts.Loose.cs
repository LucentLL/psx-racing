using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// WHAT A CRASH DOES TO A PANEL (DAMAGE-1224; owner 2026-12-24: "bumpers/fenders that can be damaged and fall
    /// off"). No bookkeeping of its own: whether a panel holds, hangs or is gone is worked out from the car's dents (how
    /// far the metal went at its fastenings), so the same car looks the same in every view, a repaired row puts the
    /// panel back, and nothing more is saved.
    ///
    ///   BUMPERS (<see cref="CarModelDef.looseParts"/>), by the speed into a wall: about 20 mph and it is dented and stays on,
    ///   one end off its clips by an inch or two; about 30 and one mount tears out, it hangs from the other, its free end down
    ///   and out, shaking as the car drives; from 35 to 40 both tear out and it is gone.
    ///   FENDERS never swing: bolted along their whole length they crease and fold with the metal round them, the edge at the
    ///   door where it was, until they are gone, from about 45 mph or in a second hit (coordinator, 12-25, after the first
    ///   pictures: a bumper on the road and the fender out like a wing at 20 mph was "a 40 mph picture").
    ///   BONNET, LID, DOORS: the latch gives and the panel stands ajar and swings; the hinges go and it is gone.
    ///
    /// A panel that goes in a crash one can see flies off as one light piece (<see cref="CrashDebris"/>) that touches
    /// neither cars nor tyres. A car whose body is one piece has none of this: it only dents.
    /// Works while LAB "crashbody" (<see cref="CrashShape.On"/>) and "carparts" are on.
    /// </summary>
    public partial class CarParts
    {
        public const int BumperF = 64, BumperR = 128, FenderL = 256, FenderR = 512;
        public const int LoosePanels = BumperF | BumperR | FenderL | FenderR;

        public enum Hold { Tight, Hanging, Gone }

        // ---- the numbers: metres the metal moved at a fastening -------------
        /// <summary>A bench's: how far each panel's mounts went (null in the game).</summary>
        public static List<string> Told;
        /// <summary>A bumper's end comes off its clips from here; one mount tears out; both are out; one end alone went far
        /// enough to take it along. (A wall at 20, 30, 35, 40, 45 mph moves both ends by 0.21, 0.36, 0.41, 0.45, 0.49.)</summary>
        public static float ClipsLet = 0.12f, MountLets = 0.31f, MountsOut = 0.39f, EndOut = 0.55f;
        /// <summary>A fender's bolts: how far its worse end goes before they tear (the same walls: 0.13, 0.25, 0.31, 0.35, 0.40 at
        /// its front end), and how much less it takes when it was hit hard before.</summary>
        public static float FenderOut = 0.375f, Again = 0.70f, HardOnce = 0.17f;
        /// <summary>A lid's latch gives; its hinges go. The hood's holds up to 25 mph into a wall (coordinator, 12-26: "a fender
        /// bender must not open the hood"): the nose with the latch in it goes back in one piece, only from there it is torn out.</summary>
        public static float LidPops = 0.06f, LidOff = 0.20f, HoodPops = 0.33f, HoodStands = 0.44f;
        /// <summary>A door's latch gives; its hinges go.</summary>
        public static float DoorPops = 0.11f, DoorOff = 0.20f;

        /// <summary>Marks a panel that carries the plate now (CrashBody leaves those quads alone).</summary>
        public sealed class Taken : MonoBehaviour { }

        int hanging, gone;
        /// <summary>The panels that hang, and those that are gone, as bits.</summary>
        public int Hanging => hanging;
        public int Gone => gone;
        /// <summary>This body stands there without that panel (a replay: what flew off it waits in its place until it was thrown).</summary>
        internal static bool Lost(MeshFilter body, int bit) { var cp = Find(body); return cp != null && (cp.gone & bit) != 0; }
        static bool striking;

        /// <summary>What a car's dents make of its panels.</summary>
        struct Fate { public int hang, off, fromB; public float knockF, knockR, lid; }

        /// <summary>
        /// This car's body has taken its dents (CrashBody.Send), or lost them (<paramref name="fields"/> null). Free for
        /// a car whose shell has no panels of its own.
        /// </summary>
        internal static void Struck(MeshFilter body, CarModelDef def, DentField[] fields, Matrix4x4 toBox)
        {
            if (body == null || def == null) return;
            if (!Application.isPlaying) CarEngineBay.Of(body)?.Follow();      // (in play it looks for itself, every frame)
            if (striking) return;
            var cp = Find(body);
            var pd = cp != null ? cp.pdef : On && CrashShape.On ? PartsDef(def) : null;
            if (pd == null || def.lensBodyMesh != null && body.sharedMesh == def.lensBodyMesh) return;
            var fate = new Fate { lid = LidMost };
            // (the stand-in's slabs sit over an intact car: nothing under them to lose)
            if (On && CrashShape.On && fields != null && fields.Length > 0 && !CarPartsStandIn.IsStandIn(pd))
            {
                Fates(pd.openingParts, fields, toBox, ref fate);
                Fates(pd.looseParts, fields, toBox, ref fate);
            }
            striking = true;
            try
            {
                if (cp == null)
                {
                    if ((fate.hang | fate.off) == 0 && fate.knockF <= 0f && fate.knockR <= 0f) return;
                    cp = body.gameObject.AddComponent<CarParts>();
                    if (!cp.Init(body, def)) { Kill(cp); return; }
                    if (Application.isPlaying && Time.time - CrashShape.LastBlow < 1.5f)
                    {
                        // (in a crash one thing per frame: the panels are made now, let go in the next frame, and the engine
                        // under the hood comes a frame after that; the bent body stays on the car till all of it is there)
                        foreach (var p in cp.parts) { if (p.r != null) p.r.enabled = false; if (p.cover != null) p.cover.enabled = false; }
                        cp.later = true; cp.laterFate = fate;
                        return;
                    }
                }
                cp.later = false;
                cp.Loosen(fate);
                cp.Dress();
            }
            finally { striking = false; }
        }

        static float Moved(DentField[] f, Matrix4x4 toBox, Vector3 meshPoint)
        {
            Vector3 x = toBox.MultiplyPoint3x4(meshPoint), m = Vector3.zero;
            float w = 0f;
            for (int i = 0; i < f.Length; i++) f[i].Push(x, Vector3.zero, Vector3.zero, 1f, ref m, ref w);
            return m.magnitude;
        }

        static void Fates(CarModelDef.OpeningPart[] list, DentField[] f, Matrix4x4 toBox, ref Fate fate)
        {
            if (list == null) return;
            foreach (var op in list)
            {
                int bit = BitOf(op.name);
                if (bit == 0 || op.mesh == null) continue;
                var b = op.mesh.bounds;
                if ((bit & LoosePanels) != 0)
                {
                    // along its length, on its outer skin: what each end took
                    Vector3 d = op.mountB - op.mountA, mid = (op.mountA + op.mountB) * 0.5f, o = b.center - mid;
                    o -= d * (Vector3.Dot(o, d) / Mathf.Max(1e-6f, d.sqrMagnitude));
                    Vector3 skin = o * 1.9f;
                    float a = 0f, c = 0f;
                    for (int i = 0; i <= 4; i++)
                    {
                        float t = i / 4f, m = Moved(f, toBox, op.mountA + d * t + skin);
                        a = Mathf.Max(a, m * Mathf.Min(1f, 1.5f - 1.5f * t));
                        c = Mathf.Max(c, m * Mathf.Min(1f, 1.5f * t));
                    }
                    a = Mathf.Max(a, Moved(f, toBox, op.mountA) * 1.5f);
                    c = Mathf.Max(c, Moved(f, toBox, op.mountB) * 1.5f);
                    Told?.Add($"{op.name}: its ends moved {a:0.000} and {c:0.000} m");
                    float most = Mathf.Max(a, c);
                    if ((bit & (FenderL | FenderR)) != 0)
                    {
                        int hard = 0;
                        for (int i = 0; i < f.Length && most > FenderOut * Again; i++)
                        {
                            one[0] = f[i];
                            if (Mathf.Max(Moved(one, toBox, op.mountA + skin), Moved(one, toBox, op.mountB + skin)) > HardOnce) hard++;
                        }
                        if (most > FenderOut * (hard > 1 ? Again : 1f)) fate.off |= bit;
                        continue;
                    }
                    if (Mathf.Min(a, c) > MountsOut || most > EndOut) fate.off |= bit;
                    else if (most > ClipsLet)
                    {
                        if (most > MountLets) fate.hang |= bit;
                        float k = Mathf.Clamp01((most - ClipsLet) / 0.09f);
                        if (bit == BumperF) fate.knockF = k; else fate.knockR = k;
                        if (a > c) fate.fromB |= bit;
                    }
                }
                else
                {
                    Vector3 ax = op.axis.normalized, r = b.center - op.pivot;
                    float along = Vector3.Dot(r, ax);
                    r -= ax * along;
                    Vector3 line = op.pivot + ax * along;
                    float latch = Moved(f, toBox, line + r * 1.9f), hinge = 0f;
                    float half = 0.8f * (Mathf.Abs(ax.x) * b.extents.x + Mathf.Abs(ax.y) * b.extents.y + Mathf.Abs(ax.z) * b.extents.z);
                    for (int s = -1; s <= 1; s++) hinge = Mathf.Max(hinge, Moved(f, toBox, line + ax * (half * s)));
                    bool door = IsDoorBit(bit);
                    // (a blow from ahead that pushes the hinge pillar back a hand jams a door, it does not open it: its latch has not moved, 12-29)
                    float pops = Mathf.Max(latch, hinge);
                    if (door)
                    {
                        float beside = 0f;
                        for (int i = 0; i < f.Length; i++)
                        {
                            if (f[i].ends) continue;
                            one[0] = f[i]; for (int s = -1; s <= 1; s++) beside = Mathf.Max(beside, Moved(one, toBox, line + ax * (half * s)));
                        }
                        pops = Mathf.Max(latch, beside);
                        Told?.Add($"{op.name}: its latch moved {latch:0.000}, its hinges {hinge:0.000} m, {beside:0.000} of it by a blow from the side");
                    }
                    if (hinge > (door ? DoorOff : LidOff)) fate.off |= bit;
                    else if (pops > (door ? DoorPops : bit == Hood ? HoodPops : LidPops)) fate.hang |= bit;
                    // (a light one leaves the hood's edge a finger up, a hard one leaves it standing)
                    if (bit == Hood) { fate.lid = Mathf.Lerp(LidLeast, LidMost, Mathf.InverseLerp(HoodPops, HoodStands, latch)); Told?.Add($"Hood: its latch moved {latch:0.000}, its hinges {hinge:0.000} m"); }
                }
            }
        }

        bool later, bayLater;
        Fate laterFate;
        static readonly DentField[] one = new DentField[1];

        /// <summary>What a crash left for this frame.</summary>
        void Later()
        {
            if (later)
            {
                later = false;
                CrashCost.In("panels let go");
                Loosen(laterFate);
                CrashCost.Out();
            }
            else if (bayLater)
            {
                bayLater = false;
                CrashCost.In("engine under the hood");
                BayReady();
                CrashCost.Out();
            }
        }

        /// <summary>For the bench that only sets panels loose.</summary>
        void Loosen(int hang, int off, int fromB) => Loosen(new Fate { hang = hang, off = off, fromB = fromB, lid = LidMost });

        void Loosen(Fate fate)
        {
            int hang = fate.hang, off = fate.off, fromB = fate.fromB;
            if (hang == hanging && off == gone && fate.knockF == knockF && fate.knockR == knockR && fate.lid == lid) return;
            knockF = fate.knockF; knockR = fate.knockR; lid = fate.lid;
            bool seen = Application.isPlaying && !RaceReplay.Playing && Mathf.Abs(Time.time - CrashShape.LastBlow) < 1.5f;      // (in a replay the piece that flew then is shown again, CrashDebris.Clock)
            int was = gone;
            hanging = hang; gone = off;
            leaving &= off;
            foreach (var p in parts)
            {
                var h = (off & p.bit) != 0 ? Hold.Gone : (hang & p.bit) != 0 ? Hold.Hanging : Hold.Tight;
                bool b = (fromB & p.bit) != 0;
                p.knock = p.bit == BumperF ? knockF : p.bit == BumperR ? knockR : 0f;
                if (p.hold == h && p.fromB == b) { if (p.bit == Hood && h == Hold.Hanging) p.swingDeg = Ajar(p.bit); continue; }
                if (h == Hold.Gone && (was & p.bit) == 0 && (seen || CrashDebris.Expected(filter, p.bit))) leaving |= p.bit;
                p.hold = h;
                p.fromB = b;
                p.swingV = 0f;
                p.swingDeg = p.Loose || h != Hold.Hanging ? 0f : Ajar(p.bit);
                TakePlates(p);
                if (p.bit == Hood && h != Hold.Tight) { if (Application.isPlaying && !snapping) bayLater = true; else BayReady(); }      // (what one sees with the bonnet up)
            }
            Solve();
        }

        float knockF, knockR, lid = LidMost;
        /// <summary>How far a hood stands open after a light hit, and after a hard one, degrees.</summary>
        const float LidLeast = 1.6f, LidMost = 6f;

        /// <summary>A sprung panel's angle at rest, degrees.</summary>
        float Ajar(int bit) => bit == Hood ? lid : bit == Trunk ? 13f : 9f;

        /// <summary>How a torn-out end hangs: down until it all but scrapes, and out from the car; fitted frame.</summary>
        void HangPose(Part p, Vector3 s)
        {
            p.hang = Quaternion.identity;
            if (!p.Askew) return;
            Vector3 held = p.fromB ? p.src.mountB : p.src.mountA, free = p.fromB ? p.src.mountA : p.src.mountB;
            Vector3 d = Vector3.Scale(s, free - held);
            var b = p.src.mesh.bounds;
            // the road in the body's own frame: the wheels stand on y 0 of the car, the body sits bodyYOffset above that
            float clear = b.min.y * s.y + def.bodyYOffset - 0.03f;
            float droop = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(clear / Mathf.Max(0.3f, d.magnitude), 0f, 0.5f)) * Mathf.Rad2Deg, 2.5f, 13f);
            Vector3 flat = new Vector3(d.x, 0f, d.z).normalized;
            Vector3 down = Vector3.Cross(flat, Vector3.down).normalized;
            Vector3 o = Vector3.Scale(s, b.center - (p.src.mountA + p.src.mountB) * 0.5f);
            o.y = 0f; o -= flat * Vector3.Dot(o, flat);
            Vector3 outward = o.sqrMagnitude > 1e-6f ? Vector3.Cross(flat, o.normalized).normalized : Vector3.up;
            p.hang = p.hold == Hold.Hanging ? Quaternion.AngleAxis(droop, down) * Quaternion.AngleAxis(7f, outward)
                                            : Quaternion.AngleAxis(0.6f * p.knock, down) * Quaternion.AngleAxis(1.6f * p.knock, outward);
            p.hangAxis = down;
        }

        // ---- the swing ---------------------------------------------------------
        Rigidbody rb;
        bool rbLooked;
        Vector3 lastV;
        float shake;

        void Swing(float dt)
        {
            if (dt <= 0f) return;
            if (!rbLooked) { rb = filter.GetComponentInParent<Rigidbody>(); rbLooked = true; if (rb != null) lastV = rb.linearVelocity; }
            if (rb == null || rb.isKinematic) return;      // (a parked display: it hangs still)
            Vector3 v = rb.linearVelocity;
            Vector3 acc = rb.transform.InverseTransformDirection(Vector3.ClampMagnitude((v - lastV) / dt, 60f));
            lastV = v;
            float fast = Mathf.Clamp01(Mathf.Abs(rb.transform.InverseTransformDirection(v).z) / 35f);
            shake += dt * (3f + 9f * fast);
            if (shake > 1000f) shake -= 1000f;
            float n = Mathf.PerlinNoise(shake, 0.37f) * 2f - 1f;
            dt = Mathf.Min(dt, 0.05f);
            // (small steps: a stiff spring stays calm at a low frame rate)
            int steps = Mathf.CeilToInt(dt / 0.012f);
            float h = dt / steps;
            foreach (var p in parts)
            {
                if (p.hold != Hold.Hanging) continue;
                float rest = 0f, lo = -4f, hi = 3f, k = 210f, c = 4f, push = acc.y * 14f + n * fast * 420f;
                if (IsDoorBit(p.bit))
                {
                    // hinged at its front edge: braking throws it open, driving on shuts it, a bend swings it
                    float side = p.src.pivot.x * (Mathf.Abs(def.bodyYaw) > 90f ? -1f : 1f) >= 0f ? 1f : -1f;
                    rest = Mathf.Lerp(Ajar(p.bit), 3f, fast);
                    lo = 1.5f; hi = 48f; k = 9f; c = 1.6f;
                    push = -acc.z * 16f - side * acc.x * 16f + n * fast * 60f;
                }
                else if (p.bit == Hood) { rest = Ajar(p.bit) + 5f * fast; lo = 1f; hi = 24f; k = 60f; c = 3f; push = -acc.y * 10f + n * fast * 320f; }
                else if (p.bit == Trunk) { rest = Ajar(p.bit); lo = 1f; hi = 40f; k = 40f; c = 2.4f; push = -acc.y * 16f + n * fast * 120f; }
                for (int i = 0; i < steps; i++)
                {
                    p.swingV += (push - k * (p.swingDeg - rest) - c * p.swingV) * h;
                    p.swingDeg += p.swingV * h;
                    if (p.swingDeg < lo) { p.swingDeg = lo; if (p.swingV < 0f) p.swingV *= -0.3f; }
                    if (p.swingDeg > hi) { p.swingDeg = hi; if (p.swingV > 0f) p.swingV *= -0.3f; }
                }
                Pose(p);
            }
        }

        // ---- the panels' own dents ---------------------------------------------
        int partsBent, leaving;
        bool partsReady = true;

        /// <summary>Every panel wears the car's dents, or there are none. False: a worker is still at it.</summary>
        bool BendParts()
        {
            var dents = CrashBody.On(filter, out var toBox, out bool mine);
            int sig = dents != null ? CrashBody.Signature(dents) : 0;
            bool ready = true;
            if (sig != partsBent || !partsReady)
            {
                bool now = snapping || !Application.isPlaying;
                foreach (var p in parts)
                {
                    if (!p.src.mesh.isReadable) continue;      // (a model that cannot bend: its panels still come off)
                    if (p.filter == null) p.filter = p.part.GetComponent<MeshFilter>();
                    if (sig != partsBent) CrashBody.Apply(p.filter, toBox, dents, mine, now, pdef, true);
                    if (!CrashBody.Ready(p.filter)) ready = false;
                }
                partsBent = sig;
                partsReady = ready;
            }
            if (leaving != 0 && ready)
            {
                var body = filter.GetComponentInParent<Rigidbody>();
                foreach (var p in parts)
                    if ((leaving & p.bit) != 0)
                    {
                        CutLoose(RaceReplay.Playing ? CrashDebris.Take(p.part, filter, p.bit) : CrashDebris.Throw(p.part, body, filter.transform, filter, p.bit));      // (Take: a tape has its way with it)
                        p.hinge.gameObject.SetActive(p.hold != Hold.Gone);
                    }
                leaving = 0;
            }
            return ready;
        }

        // ---- a plate goes with the panel it is screwed to -----------------------
        struct PlateRest { public Transform t, parent; public Vector3 pos; public Quaternion rot; public int bit; }
        readonly List<PlateRest> plates = new List<PlateRest>();
        static readonly List<Transform> found = new List<Transform>();

        void TakePlates(Part p)
        {
            // (one on its way off stays till it is thrown: switched off, its bent shape would never be put on, and it never thrown)
            p.hinge.gameObject.SetActive(p.hold != Hold.Gone || (leaving & p.bit) != 0);
            if ((p.bit & (BumperF | BumperR | Trunk)) == 0) return;
            if (p.hold == Hold.Tight) { GiveBackPlates(p.bit); return; }
            foreach (var q in plates) if (q.bit == p.bit) return;
            var l = filter.GetComponentInParent<ISkinRiders>(true);      // (the drive's lights, or a menu's turntable)
            if (l == null) return;
            found.Clear();
            l.PlateOnTheSkin(found);
            var b = p.src.mesh.bounds; b.Expand(0.10f);
            foreach (var t in found)
            {
                if (t == null || t.GetComponentInParent<Taken>(true) != null) continue;
                Vector3 pos = t.localPosition; Quaternion rot = t.localRotation;
                CrashBody.RestOf(filter, t, ref pos, ref rot);
                if (!b.Contains(filter.transform.InverseTransformPoint(t.parent != null ? t.parent.TransformPoint(pos) : pos))) continue;
                CrashBody.Release(filter, t);
                plates.Add(new PlateRest { t = t, parent = t.parent, pos = pos, rot = rot, bit = p.bit });
                if (p.part.GetComponent<Taken>() == null) p.part.gameObject.AddComponent<Taken>();
                t.SetParent(p.part, true);
            }
        }

        void GiveBackPlates(int bit = ~0)
        {
            for (int i = plates.Count - 1; i >= 0; i--)
            {
                var r = plates[i];
                if ((r.bit & bit) == 0) continue;
                plates.RemoveAt(i);
                if (r.t == null) continue;
                r.t.SetParent(r.parent, true);
                r.t.localPosition = r.pos; r.t.localRotation = r.rot;
            }
        }
    }
}
