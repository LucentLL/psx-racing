using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// FOUR WHEELS ON THE ROAD (owner, PC138B, 2026-12-23: "I keep seeing traffic cars driving on two wheels, then the
    /// drop on four wheels as I approach").
    ///
    /// A traffic car has no suspension: whoever drives it (TrafficSystem in a race, CityTraffic in the free city) puts its
    /// body on a point of its lane. Up to PC138B that body stood level ACROSS the road whatever the road did, so on a bend
    /// banked 12 % one side's wheels hung 9 cm in the air and the other side's ran 9 cm deep in the tarmac; the lean out of
    /// a turn turned the wheels with the body; and any spin a touch had left in the body stayed in it, drawn as a tilt.
    ///
    /// This is one car's stance: the road's height under each of its four tyres, the plane through them (the pose of the
    /// whole car: box, body, wheels, and so of its replay too), and what is left of each tyre's own height, which its wheel
    /// takes up on its spring. The body alone leans out of a turn. The same rule at every distance from the camera.
    ///
    /// A tyre's height is a ray on the road under it, kept as its height over the lane line's own plane: that number
    /// changes slowly along a road, so a ray that misses for a step (a seam) holds the last one, a step in the surface
    /// (a kerb, a tile's collider standing up under a far car) is climbed at <see cref="ClimbMps"/> and not in one frame,
    /// and a car far from the player needs a ray under one axle a step, not both.
    ///
    /// 2026-12-25 (traffic4): what was left of the owner's drop, found by driving this file over drawn-up roads.
    /// - The lane's own plane can change from one step to the next (the free city: a street gives way to the straight line
    ///   of a junction's turn, a climb ends in a breath). The heights kept over the old plane were laid on the new one and
    ///   the car nodded by the whole change for a few steps: they are carried over now (<see cref="Carry"/>).
    /// - The body leans and its far level does not, so the swap between them was a roll in one frame: the lean is gone by
    ///   the distance they swap at (<see cref="LeanShare"/>).
    /// - The rig's three hind axles were stiff on the plane of its first two, up to nine metres past it: over a crest they
    ///   hung. Each finds its own road.
    /// - A ray takes the topmost road, another one passing up to 2 m over this one too: the nearer of two is the road it is on.
    /// - The free city turned its wheels and never steered them.
    /// And over the shipped city's own road meshes, driving its real plans: a car that turns a corner tightly runs its two
    /// inner wheels over the pavement's edge. No road was found there, and 0.4 s later both were sent up to the lane's line,
    /// 16 cm over the road: a car on two wheels, near by too. A wheel off the road stands on the ground that is drawn there,
    /// and where there is none level with the wheel beside it (<see cref="Beside"/>).
    /// </summary>
    public sealed class TrafficStance
    {
        /// <summary>PSX_TRAFFIC_STANCE=0 (LAB row TRAFFIC: FOUR WHEELS DOWN off): the level body of PC138B, for the before and after.</summary>
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_TRAFFIC_STANCE") != "0";

        /// <summary>How fast a tyre's height may change against the lane's own plane (m/s): a banking that comes in over
        /// thirty metres asks 0.3 at speed, a 10 cm kerb takes a twelfth of a second.</summary>
        const float ClimbMps = 1.2f;
        /// <summary>A wheel moves this far on its spring against the car's own plane (m).</summary>
        const float TravelM = 0.09f;
        /// <summary>A car none of whose wheels finds anything holds its height this long (s), then the lane's plane counts.</summary>
        const float HoldS = 0.4f;
        /// <summary>Off the tarmac (the verge) the ground counts only this near the last height (m): a wall is not a road.</summary>
        const float VergeM = 0.5f;
        /// <summary>Nearer the player than <see cref="BothAxlesM"/> both axles are read every step; past it one axle a step, in
        /// turn; past <see cref="SeldomM"/> one axle every second step. The pose is worked out every step at any distance.</summary>
        const float BothAxlesM = 120f, SeldomM = 260f;
        public static int Every(float sqrDistance) => sqrDistance < BothAxlesM * BothAxlesM ? 0 : sqrDistance < SeldomM * SeldomM ? 1 : 2;
        const int RoadMask = 1 << 8, GroundMask = 1;
        /// <summary>A step in the lane's own plane under a tyre (m): under the first it is the road's curve, over the second the
        /// lane itself is somewhere else and the car is stood there anew.</summary>
        const float CarryM = 0.004f, CarryMaxM = 0.6f, CarryMaxExtraM = 2f;
        /// <summary>A road this far over the one a tyre stood on (m) may be another one: a second look from under it.</summary>
        const float OtherRoadM = 0.35f;
        /// <summary>A hind axle's own travel (m): the pack's rig is one stiff piece, tractor and trailer.</summary>
        const float ExtraTravelM = 0.14f;
        const float MaxSteerDeg = 32f, SteerFollow = 8f;
        /// <summary>The cosine of the furthest a car turns in one step (15 deg). Beyond it the city has turned it about on the spot, and what
        /// its left front wheel stood on is where its right hind one is now.</summary>
        const float AboutCos = 0.966f;

        readonly Transform shell;
        readonly Quaternion shellRest;
        readonly Transform[] wheels = new Transform[4];
        readonly Vector3[] rest = new Vector3[4];
        /// <summary>The drawn tyre's sole over the shell's floor at rest (m): a model whose tyre is smaller than its hub's
        /// height stands off the road by it, and the wheel is let down by that much.</summary>
        readonly float[] foot = new float[4];
        /// <summary>The road under each tyre over the lane's plane (m): as drawn this step, as last read (the first follows the
        /// second a little every step, so a far car's wheels do not hop when their turn to be read comes), and since when a
        /// tyre has found none (s).</summary>
        readonly float[] over = new float[4], aim = new float[4], missed = new float[4];
        /// <summary>The tyre was last read on a road (not on a verge, not over nothing).</summary>
        readonly bool[] tarmac = new bool[4];
        readonly Transform[] leans; readonly Vector3[] leanPos; readonly Quaternion[] leanRot;
        bool have, leaning, posed; int axle, count;
        // the axles past the second (TrafficModels.Dress: WheelX0.. in pairs)
        readonly Transform[] xWheels; readonly Vector3[] xRest; readonly float[] xOver; int xAxle;
        // the lane's plane as of the last step
        Vector3 lineAt, lineHead; float lineGrade, lineBank;
        /// <summary>The model's size over the share of the screen its near level needs (0: it has one level only).</summary>
        readonly float swapSize; Vector3 stoodAt;
        readonly TrafficFrontWheels front; float steer; bool steerDue, frontOn;

        /// <summary>The last step's tyre heights against the car's own plane (m), for the checks.</summary>
        public readonly float[] Spring = new float[4];
        /// <summary>Rays cast by every car since load (the checks' cost line).</summary>
        public static long Rays;

        /// <summary>Null when the shell has not four wheels (then the car is posed as before).</summary>
        public static TrafficStance For(Transform shell)
        {
            if (shell == null) return null;
            for (int i = 0; i < 4; i++) if (shell.Find("Wheel" + i) == null) return null;
            return new TrafficStance(shell);
        }

        TrafficStance(Transform s)
        {
            shell = s; shellRest = s.localRotation;
            for (int i = 0; i < 4; i++)
            {
                wheels[i] = s.Find("Wheel" + i); rest[i] = wheels[i].localPosition;
                var mf = wheels[i].GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    var b = mf.sharedMesh.bounds; var k = wheels[i].localScale;
                    float r = Mathf.Max(b.extents.y * Mathf.Abs(k.y), b.extents.z * Mathf.Abs(k.z));
                    foot[i] = Mathf.Clamp(rest[i].y - r, -0.06f, 0.06f);
                }
            }
            // What leans out of a turn: everything of the car but its wheels, and but the one-mesh far level, whose
            // wheels are part of it (TrafficModels.Dress).
            var l = new List<Transform>();
            for (int i = 0; i < s.childCount; i++)
            {
                var c = s.GetChild(i);
                if (!c.name.StartsWith("Wheel") && c.name != "Far") l.Add(c);
            }
            leans = l.ToArray(); leanPos = new Vector3[leans.Length]; leanRot = new Quaternion[leans.Length];
            for (int i = 0; i < leans.Length; i++) { leanPos[i] = leans[i].localPosition; leanRot[i] = leans[i].localRotation; }
            var x = new List<Transform>();
            for (Transform w; (w = s.Find("WheelX" + x.Count)) != null;) x.Add(w);
            xWheels = x.ToArray(); xRest = new Vector3[xWheels.Length]; xOver = new float[xWheels.Length];
            for (int i = 0; i < xWheels.Length; i++) xRest[i] = xWheels[i].localPosition;
            var lod = s.GetComponent<LODGroup>();
            if (lod != null && lod.lodCount > 1) swapSize = lod.size / Mathf.Max(1e-4f, lod.GetLODs()[0].screenRelativeTransitionHeight);
            // the free city's driver turns the wheels (CityTraffic.SpinWheels) and leaves them straight in every corner
            if (s.GetComponentInParent<City.CityTraffic>(true) != null) { front = s.gameObject.AddComponent<TrafficFrontWheels>(); front.stance = this; front.enabled = false; }
        }

        // ---- the camera, once a frame ---------------------------------------
        static int eyeFrame = -1; static bool eyeHeld; static Vector3 eye; static float eyeK;
        static void Look()
        {
            if (eyeHeld || eyeFrame == Time.frameCount) return;
            eyeFrame = Time.frameCount;
            var cam = Camera.main;
            if (cam == null) { eyeK = 0f; return; }
            eye = cam.transform.position; eyeK = EyeK(cam.fieldOfView);
        }
        static float EyeK(float fov) => QualitySettings.lodBias * 0.5f / Mathf.Max(0.05f, Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad));
        /// <summary>For the checks: the camera stands here until <see cref="FreeEye"/>.</summary>
        public static void HoldEye(Vector3 at, float fov) { eyeHeld = true; eye = at; eyeK = EyeK(fov); }
        public static void FreeEye() { eyeHeld = false; eyeFrame = -1; }
        /// <summary>From this far (m) the camera is shown the car's one-mesh far level; 0 when it has none.</summary>
        public float SwapM => swapSize * eyeK;

        /// <summary>How much of the body's lean is drawn at a distance: all of it near by, none by the time the upright far level
        /// takes its place.</summary>
        public static float LeanShare(float dist, float swapM)
        {
            if (swapM <= 0f) return 1f;
            float t = Mathf.Clamp01((0.92f * swapM - dist) / (0.32f * swapM));
            return t * t * (3f - 2f * t);
        }

        /// <summary>The last step's plane over this one's at a place in the world (m), where that is a step and not the road's curve.</summary>
        float Carry(float wx, float wz, float plane, float max, ref bool lost)
        {
            float dx = wx - lineAt.x, dz = wz - lineAt.z;
            float d = lineAt.y + lineGrade * (dx * lineHead.x + dz * lineHead.z) + lineBank * (dx * lineHead.z - dz * lineHead.x) - plane;
            if (Mathf.Abs(d) > max) { lost = true; return 0f; }
            return Mathf.Abs(d) > CarryM ? d : 0f;
        }

        /// <summary>The road under a tyre, as its height over the plane; <paramref name="stood"/>: where it was,
        /// <paramref name="beside"/>: where its neighbour stands on a road now (NaN: on none).</summary>
        static bool Road(Vector3 from, float plane, float stood, float beside, out float v)
        {
            Rays++; v = 0f;
            if (!Physics.Raycast(from, Vector3.down, out RaycastHit h, 5f, RoadMask, QueryTriggerInteraction.Ignore)) return false;
            v = h.point.y - plane;
            if (v - stood < OtherRoadM) return true;
            // over what it stood on by more than a kerb: the only road there is, or one that passes over this one?
            Rays++;
            if (Physics.Raycast(new Vector3(from.x, plane + stood + OtherRoadM - 0.01f, from.z), Vector3.down, out h, 2f, RoadMask, QueryTriggerInteraction.Ignore))
            {
                float w = h.point.y - plane;
                if (Mathf.Abs(w - stood) < v - stood) v = w;
                return true;
            }
            // the only one there: its own, which climbs steeply or was stepped onto (the city has streets that rise 90 cm off the
            // lane's line) - unless its neighbour stands on a road far below that one: no car is that crooked, it passes over
            return !(v - beside >= OtherRoadM);
        }

        /// <summary>A tyre with nothing under it: level with the other one of its axle, else with the one before or behind it,
        /// else (the car over nothing at all) as it was for a moment, then on the lane's plane.</summary>
        float Beside(int i, float lift)
        {
            if (have)
            {
                if (missed[i ^ 1] <= 0f) return aim[i ^ 1];
                if (missed[i ^ 2] <= 0f) return aim[i ^ 2];
                if (missed[i] < HoldS) return aim[i];
            }
            return lift;
        }

        /// <summary>
        /// The car's stance at a lane point. <paramref name="at"/>: the point, its y the lane line's own height there.
        /// <paramref name="head"/>: where the drawn body points, <paramref name="lane"/>: where the box does (both flat,
        /// unit). <paramref name="grade"/>, <paramref name="bank"/>: the road's slope as the lane's data has it, m per m
        /// along the heading and to its right. <paramref name="lift"/>: the surface over the line's height where no ray
        /// finds one. <paramref name="halfRoad"/> and <paramref name="lat"/>: half the road's width and the car's place
        /// across it (m right of the line, seen along <paramref name="head"/>). Gives the height of the car's origin and
        /// its rotation, and poses the wheels on their springs. <paramref name="every"/>: <see cref="Every"/>.
        /// </summary>
        public float Stand(Vector3 at, Vector3 head, Vector3 lane, float grade, float bank, float lift, float halfRoad, float lat, float dt, bool jumped, int every, out Quaternion rot)
        {
            if (jumped || have && Vector3.Dot(head, lineHead) < AboutCos) have = false;
            var right = new Vector3(head.z, 0f, -head.x);
            Steer(at, head, dt, every);
            if (have)
            {
                bool lost = false;
                for (int i = 0; i < 4; i++)
                {
                    float x = rest[i].x, z = rest[i].z;
                    float d = Carry(at.x + head.x * z + right.x * x, at.z + head.z * z + right.z * x, at.y + grade * z + bank * x, CarryMaxM, ref lost);
                    over[i] += d; aim[i] += d;
                }
                for (int i = 0; i < xWheels.Length; i++)
                {
                    float x = xRest[i].x, z = xRest[i].z;
                    xOver[i] += Carry(at.x + head.x * z + right.x * x, at.z + head.z * z + right.z * x, at.y + grade * z + bank * x, CarryMaxExtraM, ref lost);
                }
                if (lost) have = false;
            }
            lineAt = at; lineHead = head; lineGrade = grade; lineBank = bank; stoodAt = at;
            bool anew = !have;
            bool both = every == 0 || !have, look = both || ++count >= every;
            if (look) { count = 0; axle ^= 1; }
            float since = both ? dt : 2f * every * dt;   // since these tyres were last read
            for (int i = 0; i < 4 && look; i++)
            {
                if (!both && (i >> 1) != axle) continue;
                float x = rest[i].x, z = rest[i].z, plane = at.y + grade * z + bank * x;
                var from = new Vector3(at.x + head.x * z + right.x * x, plane + 2f, at.z + head.z * z + right.z * x);
                float stood = have ? over[i] : lift;
                bool hit = Road(from, plane, stood, have && tarmac[i ^ 1] ? aim[i ^ 1] : float.NaN, out float want);
                tarmac[i] = hit;
                if (!hit && (halfRoad > 1000f || Mathf.Abs(lat + x) > halfRoad - 0.6f))
                {
                    // over the edge of the tarmac: the verge it is on (a stage's gravel shoulder, a city corner's grass: neither
                    // is on the Road layer), looked for from just over the wheel: a sign or a crown above it is no ground
                    Rays++; from.y = plane + stood + VergeM;
                    if (Physics.Raycast(from, Vector3.down, out RaycastHit h, 2f * VergeM, GroundMask, QueryTriggerInteraction.Ignore)) { want = h.point.y - plane; hit = true; }
                }
                if (hit) missed[i] = 0f;
                else
                {
                    missed[i] += since;
                    want = Beside(i, lift);
                }
                aim[i] = want;
            }
            for (int i = 0; i < 4; i++) over[i] = have ? Mathf.MoveTowards(over[i], aim[i], ClimbMps * dt) : aim[i];
            have = posed = true;

            // The plane through the four: along the car between its axles, across it by both of them.
            float xF = rest[1].x - rest[0].x, xR = rest[3].x - rest[2].x;
            float zF = (rest[0].z + rest[1].z) * 0.5f, zR = (rest[2].z + rest[3].z) * 0.5f;
            float hF = (over[0] + over[1]) * 0.5f, hR = (over[2] + over[3]) * 0.5f;
            float a = (hF - hR) / Mathf.Max(0.5f, zF - zR);
            float b = 0.5f * ((over[1] - over[0]) / Mathf.Max(0.5f, xF) + (over[3] - over[2]) / Mathf.Max(0.5f, xR));
            float y0 = hF - a * zF;
            for (int i = 0; i < 4; i++)
            {
                Spring[i] = Mathf.Clamp(over[i] - (y0 + a * rest[i].z + b * rest[i].x), -TravelM, TravelM);
                wheels[i].localPosition = new Vector3(rest[i].x, rest[i].y + Spring[i] - foot[i], rest[i].z);
            }
            // The axles behind the second, each on its own road: one of them read a step, and none past where they are drawn.
            int pairs = xWheels.Length / 2;
            if (pairs > 0 && (every < 2 || anew))
            {
                xAxle = (xAxle + 1) % pairs;
                for (int i = 0; i < pairs * 2; i++)
                {
                    float x = xRest[i].x, z = xRest[i].z, plane = at.y + grade * z + bank * x;
                    if (anew || (i >> 1) == xAxle)
                    {
                        var from = new Vector3(at.x + head.x * z + right.x * x, plane + 2f, at.z + head.z * z + right.z * x);
                        float car = y0 + a * z + b * x;
                        if (!Road(from, plane, anew ? car : xOver[i], car, out float want)) want = car;
                        xOver[i] = anew ? want : Mathf.MoveTowards(xOver[i], want, ClimbMps * pairs * dt);
                    }
                    xWheels[i].localPosition = new Vector3(x, xRest[i].y + Mathf.Clamp(xOver[i] - (y0 + a * z + b * x), -ExtraTravelM, ExtraTravelM), z);
                }
            }
            var up = head * (grade + a) + right * (bank + b);   // the slope, as a flat vector uphill
            var n = new Vector3(-up.x, 1f, -up.z).normalized;
            rot = Quaternion.LookRotation(new Vector3(lane.x, Vector3.Dot(up, lane), lane.z), n);
            return at.y + y0;
        }

        /// <summary>The front wheels' angle for the path the car is on: tan = wheelbase x turn of the heading / way made.</summary>
        void Steer(Vector3 at, Vector3 head, float dt, int every)
        {
            if (front == null) return;
            bool near = every == 0;
            if (frontOn != near) front.enabled = frontOn = near;
            steerDue = near && have;
            if (!have) { steer = 0f; return; }
            float way = new Vector2(at.x - lineAt.x, at.z - lineAt.z).magnitude;
            if (way < 0.002f) return;   // standing: as it was
            float turn = lineHead.z * head.x - lineHead.x * head.z;   // + to the right
            float want = Mathf.Clamp(Mathf.Atan((rest[0].z - rest[2].z) * turn / way) * Mathf.Rad2Deg, -MaxSteerDeg, MaxSteerDeg);
            steer = Mathf.Lerp(steer, want, 1f - Mathf.Exp(-SteerFollow * dt));
        }

        /// <summary>Lays the angle on the wheels the city's driver has just turned: once a step, or it would add up.</summary>
        internal void SteerWheels()
        {
            if (!steerDue) return;
            steerDue = false;
            if (Mathf.Abs(steer) < 0.2f) return;
            var q = Quaternion.Euler(0f, steer, 0f);
            for (int i = 0; i < 2; i++) wheels[i].localRotation = q * wheels[i].localRotation;
        }

        /// <summary>The drawn body: turned off the box's heading by <paramref name="yaw"/> with its wheels, and leaned by
        /// <paramref name="roll"/> without them (deg).</summary>
        public void Body(float yaw, float roll)
        {
            shell.localRotation = Quaternion.Euler(0f, yaw, 0f) * shellRest;
            if (swapSize > 0f && Mathf.Abs(roll) > 0.02f) { Look(); roll *= LeanShare((eye - stoodAt).magnitude, SwapM); }
            bool lean = Mathf.Abs(roll) > 0.02f;
            if (!lean && !leaning) return;
            leaning = lean;
            var q = lean ? Quaternion.Euler(0f, 0f, roll) : Quaternion.identity;
            for (int i = 0; i < leans.Length; i++) leans[i].SetLocalPositionAndRotation(q * leanPos[i], q * leanRot[i]);
        }

        /// <summary>The shell as it was built: before a replay, which poses the whole car from its recording.</summary>
        public void Rest()
        {
            shell.localRotation = shellRest;
            for (int i = 0; i < 4; i++) { Spring[i] = 0f; wheels[i].localPosition = new Vector3(rest[i].x, rest[i].y - foot[i], rest[i].z); }
            for (int i = 0; i < xWheels.Length; i++) xWheels[i].localPosition = xRest[i];
            for (int i = 0; i < leans.Length; i++) leans[i].SetLocalPositionAndRotation(leanPos[i], leanRot[i]);
            leaning = false; have = false; steerDue = false;
        }

        /// <summary>The shell exactly as it was built, once: the LAB row turned off while the car is on the road.</summary>
        public void Release()
        {
            if (!posed) return;
            Rest(); posed = false;
            for (int i = 0; i < 4; i++) wheels[i].localPosition = rest[i];
        }
    }

    /// <summary>The free city's front wheels, steered (<see cref="TrafficStance.SteerWheels"/>): on for the cars near the player only.</summary>
    public sealed class TrafficFrontWheels : MonoBehaviour
    {
        internal TrafficStance stance;
        void LateUpdate() { if (stance != null) stance.SteerWheels(); }
    }
}
