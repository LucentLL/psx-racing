using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace PSX.RunningGearHD
{
    [Serializable]
    public struct WheelPose
    {
        public float travelM, steerDeg, rollDeg;
        public WheelPose(float travelM, float steerDeg = 0, float rollDeg = 0)
        {
            this.travelM = travelM;
            this.steerDeg = steerDeg;
            this.rollDeg = rollDeg;
        }
    }

    // Coordinates inside the solver match the part authoring files (metres, nose -Z).
    // Reflect Z once when writing a node. No world positions are cached.
    public sealed partial class GearMotion
    {
        [Serializable]
        sealed class Axle
        {
            public string kind;
            public Vector3 top, foot, ball, inner_arm;
            public Vector3 rackOffset, barOffset;
            public float seat;
            public float kingpin_inset, lower_inset, upper_inset, lower_y, upper_y,
                top_inset, top_y, shock_fraction, front_output, rear_output;
            public float spring_inset, shock_inset, shock_height, lower_length, upper_length,
                leaf_rise, leaf_front, leaf_rear, shackle_length;
            public bool Live => kind == "coil" || kind == "leaf";

            public bool Valid(bool front)
            {
                switch (kind)
                {
                    case "standard": return seat > 0 && top.y > foot.y + seat + .042f &&
                        inner_arm.x > ball.x;
                    case "wishbone": return lower_inset > kingpin_inset && upper_inset > kingpin_inset &&
                        shock_fraction > 0 && shock_fraction < 1 && top_y > lower_y + .241f;
                    case "coil": return !front && shock_height > 0 && lower_length > 0 && upper_length > 0;
                    case "leaf": return !front && shock_height > 0 && shackle_length > 0 &&
                        leaf_front > 0 && leaf_rear > 0;
                    default: return false;
                }
            }
        }

        [Serializable]
        sealed class Profile
        {
            public int version;
            public Vector3[] sockets;
            public float drop, rise, lockDeg;
            public Axle front, rear;
            // version 2 (GearMotion.Links.cs)
            public Vector3 rack;
            public Link[] links;
        }

        static readonly Vector3 X = Vector3.right, Y = Vector3.up, Z = Vector3.forward;
        static readonly Quaternion I = Quaternion.identity;
        static Vector3 Mirror(Vector3 v) => new Vector3(v.x, v.y, -v.z);
        static Quaternion Mirror(Quaternion q) => new Quaternion(-q.x, -q.y, q.z, q.w);
        static Quaternion Twist(Vector3 axis, float deg) => Quaternion.AngleAxis(deg, axis);

        // Beam links use a stable X reference, even when nearly longitudinal.
        static Quaternion Frame(Vector3 axis, bool beam = false)
        {
            Vector3 y = axis.normalized;
            Vector3 z = beam ? Vector3.Cross(X, y) :
                Vector3.ProjectOnPlane(Abs(y.z) < .96f ? Z : X, y);
            return Quaternion.LookRotation(z, y);
        }

        sealed class Joint
        {
            readonly Transform node;
            readonly Transform failed;
            public readonly Vector3 origin;
            public bool Exists => node != null;
            float rest;
            public bool calibrate = true;

            public Joint(Dictionary<string, Transform> map, string name)
            {
                map.TryGetValue(name, out node);
                map.TryGetValue(name + "__failed", out failed);
                if (node) origin = Mirror(node.localPosition);
            }

            public void Set(Vector3 p, Quaternion r, float stretch = 1)
            {
                if (!node || calibrate) return;
                Vector3 pos = Mirror(p);
                Quaternion rotation = Mirror(r);
                Vector3 scale = new Vector3(1, stretch, 1);
                node.SetLocalPositionAndRotation(pos, rotation);
                node.localScale = scale;
                if (!failed) return;
                failed.SetLocalPositionAndRotation(pos, rotation);
                failed.localScale = scale;
            }

            public void Aim(Vector3 a, Vector3 b, bool stretch = true, bool beam = false, float spin = 0)
            {
                if (!node) return;
                Vector3 d = b - a;
                if (calibrate)
                {
                    rest = d.magnitude;
                    if (!(rest > .0001f)) throw new ArgumentException("Invalid parked span " + node.name);
                    return;
                }
                Quaternion q = Frame(d, beam);
                if (spin != 0) q *= Twist(Y, spin);
                Set(a, q, stretch ? d.magnitude / rest : 1);
            }
        }

        sealed class Corner
        {
            public Vector3 w, center, u;
            public Axle spec;
            public bool front;
            public Joint wheel, knuckle, hub, caliper, strut, rod, spring, lower, tension,
                upper, upperA, upperB, toe, bar, link, boot, tie, half, cvIn, cvOut,
                frontLeaf, rearLeaf, shackle, clamp, cap;
            public WheelPose pose;
            public float yaw => -pose.steerDeg * Deg2Rad;
            public Vector3 Offset(Vector3 d) => -u * d.x + Y * d.y + Z * d.z;

            public void Upright(Vector3 o, Quaternion r, bool detail)
            {
                Quaternion spin = r * Twist(X, -pose.rollDeg);
                wheel.Set(o, spin);
                if (!detail) return;
                knuckle.Set(o, r);
                hub.Set(o, spin);
                caliper.Set(o, r);
            }

            public void Damper(Vector3 foot, Vector3 top, float bottomSeat, float upperSeat)
            {
                strut.Aim(foot, top, false);
                rod.Aim(top, foot, false);
                if (spec.Live) return;
                Vector3 d = (top - foot).normalized;
                spring.Aim(foot + bottomSeat * d, top - upperSeat * d);
            }

            public void CV(Vector3 a, Vector3 b, float inset)
            {
                if (!half.Exists) return;
                float roll = -u.x * pose.rollDeg;
                Vector3 d = (b - a).normalized;
                half.Aim(a, b, true, false, roll);
                cvIn.Aim(a + inset*d, a + (inset+.105f)*d, false, false, roll);
                cvOut.Aim(b - inset*d, b - (inset+.105f)*d, false, false, -roll);
            }

            // Solve a fixed crank and drop link as a circle intersection. Choose the
            // solution nearest park so left and right arms can twist independently.
            public void Stabilizer(Vector3 pivot, Vector3 park, Vector3 attach)
            {
                if (!bar.Exists && !link.Exists) return;
                Vector3 p = park - pivot, d = attach - pivot;
                float dx = d.x - p.x;
                float h = (d.y*d.y + d.z*d.z + p.z*p.z + dx*dx - p.y*p.y) / (2*p.z);
                float alpha = Atan2(-d.y, d.z);
                float arc = Acos(Mathf.Clamp(h / Sqrt(d.y*d.y + d.z*d.z), -1, 1));
                float a = DeltaAngle(0, (alpha - arc) * Rad2Deg);
                float b = DeltaAngle(0, (alpha + arc) * Rad2Deg);
                Quaternion q = Twist(X, Abs(a) < Abs(b) ? a : b);
                bar.Set(pivot, q * Frame(u));
                link.Aim(pivot + q * new Vector3(p.x, 0, p.z), attach);
            }
        }

        readonly Profile fit;
        readonly Corner[] corners = new Corner[4];
        readonly Joint rack, axle, diff, flange, frontTube, tube, yoke, pinion;
        public float Drop => fit.drop;
        public float Rise => fit.rise;
        public float SteeringLock => fit.lockDeg;
        public Vector3 Socket(int index) => Mirror(fit.sockets[index]);
        public WheelPose GetWheel(int index) => corners[index].pose;
        public float ShaftDegrees { get; set; }

        public GearMotion(Transform root, TextAsset profile, bool driveWheels = true)
        {
            if (!root || !profile) throw new ArgumentException("Assign a root and a motion profile");
            fit = JsonUtility.FromJson<Profile>(profile.text);
            if (fit != null && fit.version == 2)
            {
                if (!Linked || fit.sockets == null || fit.sockets.Length != 4 || !(fit.drop > 0 && fit.rise > 0 && fit.lockDeg > 0 && fit.lockDeg < 90))
                    throw new ArgumentException("Invalid modular gear profile " + profile.name);
                BindLinks(root);
                return;
            }
            if (fit == null || fit.version != 1 || fit.sockets == null || fit.sockets.Length != 4 ||
                fit.front == null || fit.rear == null || !fit.front.Valid(true) || !fit.rear.Valid(false) ||
                !(fit.drop > 0 && fit.rise > 0 && fit.lockDeg > 0 && fit.lockDeg < 90) ||
                fit.sockets[3].x - fit.sockets[2].x <= fit.drop + fit.rise)
                throw new ArgumentException("Invalid modular gear profile " + profile.name);

            var nodes = new Dictionary<string, Transform>();
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name;
                if (!n.StartsWith("RG_", StringComparison.Ordinal) &&
                    !(driveWheels && n.StartsWith("Axle_", StringComparison.Ordinal))) continue;
                if (!nodes.TryAdd(n, t)) throw new ArgumentException("Duplicate part " + n);
                for (Transform p = t.parent; p && p != root; p = p.parent)
                    if (p.localPosition.sqrMagnitude > 1e-9f || Quaternion.Angle(p.localRotation, I) > .01f ||
                        (p.localScale - Vector3.one).sqrMagnitude > 1e-9f)
                        throw new ArgumentException("Expected identity wrapper between " + n + " and rig root");
            }
            var joints = new List<Joint>();
            Joint Bind(string name)
            {
                Joint j = new Joint(nodes, name);
                joints.Add(j);
                return j;
            }
            for (int i=0; i<4; i++)
            {
                bool f = i < 2, left = (i & 1) == 0;
                string side = left ? "L" : "R", end = f ? "F" : "R", k = end + side;
                Joint Part(string name) => Bind("RG_" + name + "_" + k);
                var c = corners[i] = new Corner {
                    w = fit.sockets[i], center = (fit.sockets[i] + fit.sockets[i^1]) * .5f,
                    spec = f ? fit.front : fit.rear, front = f, u = left ? -X : X,
                    wheel = Bind("Axle_" + k), knuckle = Part("Knuckle"), hub = Part("Hub"),
                    caliper = Part("Caliper"), strut = Part("StrutBody"), rod = Part("StrutRod"),
                    spring = Part("Spring"), lower = Part("LowerArm"), tension = Part("TensionRod"),
                    upper = Part("UpperArm"), upperA = Part("UpperLinkA"), upperB = Part("UpperLinkB"),
                    toe = Part("ToeLink"), bar = Bind("RG_SwayBar_" + end + "_" + side),
                    link = Part("EndLink"), boot = Bind("RG_RackBoot_" + side), tie = Bind("RG_TieRod_" + side),
                    half = Part("HalfShaft"), cvIn = Bind("RG_CVBoot_" + k + "_In"),
                    cvOut = Bind("RG_CVBoot_" + k + "_Out"), frontLeaf = Part("LeafFront"),
                    rearLeaf = Part("LeafRear"), shackle = Part("Shackle"), clamp = Part("LeafClamp"),
                    cap = Part("SpringCap")
                };
                if (!c.knuckle.Exists || (c.knuckle.origin - c.w).sqrMagnitude > .000004f ||
                    (driveWheels && (!c.wheel.Exists || (c.wheel.origin - c.w).sqrMagnitude > .000004f)))
                    throw new ArgumentException("Missing or misaligned parked knuckle or wheel " + k);
                if (c.upper.Exists != (c.spec.kind == "wishbone") || c.shackle.Exists != (c.spec.kind == "leaf") ||
                    !c.strut.Exists || !c.rod.Exists || (c.spec.kind != "leaf" && !c.spring.Exists))
                    throw new ArgumentException("Mismatched suspension layout at " + k);
            }
            rack = Bind("RG_RackBar");
            axle = Bind("RG_LiveAxle_R");
            diff = Bind("RG_Diff");
            flange = Bind("RG_GearboxFlange");
            frontTube = Bind("RG_PropshaftFront");
            tube = Bind("RG_Propshaft");
            yoke = Bind("RG_SlipYoke");
            pinion = Bind("RG_PinionFlange");
            if (axle.Exists != fit.rear.Live || (tube.Exists && !(pinion.Exists && yoke.Exists && flange.Exists)))
                throw new ArgumentException("Check beam and shaft modules");
            Apply(true);
            foreach (Joint j in joints) j.calibrate = false;
        }

        static float Finite(float f) => float.IsNaN(f) || float.IsInfinity(f) ? 0 : f;

        public void SetWheel(int index, WheelPose input)
        {
            input.travelM = Mathf.Clamp(Finite(input.travelM), -Drop, Rise);
            input.steerDeg = index < 2 ? Mathf.Clamp(Finite(input.steerDeg), -SteeringLock, SteeringLock) : 0;
            input.rollDeg = Finite(input.rollDeg) % 360;
            corners[index].pose = input;
        }

        public void Reset()
        {
            for (int i=0; i<4; i++) corners[i].pose = default;
            ShaftDegrees = 0;
            Apply(true);
        }

        // With detail off, only solve the visible wheel centres, yaw, beam roll and spin.
        public void Apply(bool detail)
        {
            if (fit.version == 2) { ApplyLinks(detail); return; }
            float l = corners[2].pose.travelM, r = corners[3].pose.travelM;
            Vector3 rear = corners[2].center, mid = rear;
            Quaternion roll = I;
            if (fit.rear.Live)
            {
                float width = corners[3].w.x - corners[2].w.x;
                mid += .5f * (l+r) * Y;
                roll = Twist(Z, Asin((r-l) / width) * Rad2Deg);
                if (detail)
                {
                    axle.Set(mid, roll);
                    diff.Set(mid, roll);
                }
            }

            bool wish = fit.front.kind == "wishbone";
            float a = corners[0].yaw, b = corners[1].yaw;
            Vector3 rackBase = corners[0].center + (!wish && fit.front.rackOffset != Vector3.zero
                ? fit.front.rackOffset : -.017f*Y + (wish ? .136f : .108f)*Z);
            Vector3 shift = X * (wish ? .068f*(Sin(a)+Sin(b)) : .108f*Sin((a+b)*.5f));
            if (detail) rack.Set(rackBase + shift, Frame(X));
            foreach (Corner c in corners)
            {
                if (c.spec.Live)
                {
                    Live(c, mid, roll, detail);
                    continue;
                }
                bool dw = c.spec.kind == "wishbone";
                Quaternion yaw = Twist(Y, -c.pose.steerDeg);
                Vector3 king = dw ? c.u * c.spec.kingpin_inset : Vector3.zero;
                Vector3 pin = c.w + c.pose.travelM*Y - king;
                c.Upright(pin + yaw*king, yaw, detail);
                if (!detail) continue;
                if (dw) Wishbone(c, pin, yaw);
                else Strut(c, pin, yaw);
                if (!c.front) continue;
                Vector3 tip = pin + yaw * ((dw ? .136f : .108f)*Z - .017f*Y - (dw ? 0 : .041f)*c.u);
                Vector3 mount = rackBase + .208f*c.u + shift;
                c.boot.Aim(rackBase + .103f*c.u, mount);
                c.tie.Aim(mount, tip);
            }
            if (detail && tube.Exists) Driveshaft(rear, mid, roll);
        }

        static void Strut(Corner c, Vector3 o, Quaternion yaw)
        {
            Axle q = c.spec;
            Vector3 w = c.w, u = c.u;
            c.Damper(o + yaw*c.Offset(q.foot), w + c.Offset(q.top), q.seat, .042f);
            Vector3 a = w + c.Offset(q.inner_arm), offset = c.Offset(q.ball);
            Vector3 ball = o + yaw*offset;
            c.lower.Aim(a, ball);
            if (c.front)
            {
                c.tension.Aim(w - .462f*u - .104f*Y - .530f*Z, a + .56f*(ball-a));
                c.CV(c.center + .145f*u, o - .066f*(yaw*u), .020f);
            }
            else
            {
                c.upperA.Aim(w - .477f*u + .102f*Y - .243f*Z, o - .087f*u + .097f*Y - .074f*Z);
                c.upperB.Aim(w - .483f*u + .115f*Y + .017f*Z, o - .087f*u + .110f*Y - .008f*Z);
                c.toe.Aim(w - .474f*u - .033f*Y + .219f*Z, o - .080f*u - .038f*Y + .108f*Z);
                c.CV(c.center + .145f*u, o - .066f*u, .020f);
            }
            float fraction = c.front ? .42f : .35f;
            Vector3 pivot = c.center + (q.barOffset != Vector3.zero ? q.barOffset :
                .048f*Y + (c.front ? -.255f : .302f)*Z);
            Vector3 start = a + (c.front ? 0 : .091f)*Z;
            c.Stabilizer(pivot, start + fraction*(w+offset-a), start + fraction*(ball-a));
        }

        static void Wishbone(Corner c, Vector3 pin, Quaternion yaw)
        {
            Axle q = c.spec;
            Vector3 w = c.w, u = c.u;
            Vector3 low = w - q.lower_inset*u + q.lower_y*Y, ball = pin + q.lower_y*Y;
            c.lower.Aim(low, ball);
            c.upper.Aim(w - q.upper_inset*u + q.upper_y*Y, pin + q.upper_y*Y);
            c.Damper(low + q.shock_fraction*(ball-low), w - q.top_inset*u + q.top_y*Y, .202f, .039f);
            if (!c.front)
                c.toe.Aim(w - .506f*u - .030f*Y + .157f*Z, pin - .030f*Y + .132f*Z);
            c.CV(c.center + (c.front ? q.front_output : q.rear_output)*u, pin - .016f*(yaw*u), .015f);
            Vector3 attach = low + .33f*(ball-low) - .134f*Z;
            c.Stabilizer(c.center + .015f*Y - .318f*Z, attach - .33f*c.pose.travelM*Y, attach);
        }

        static void Live(Corner c, Vector3 mid, Quaternion roll, bool detail)
        {
            Axle q = c.spec;
            Vector3 u = c.u, center = c.center;
            float half = Abs(c.w.x - center.x);
            c.Upright(mid + roll*(half*u), roll, detail);
            if (!detail) return;
            float s = half - q.spring_inset, d = half - q.shock_inset;
            c.Damper(mid + roll*(d*u - .068f*Y + .083f*Z),
                     center + (d-.091f)*u + q.shock_height*Y + .145f*Z, 0, 0);
            if (q.kind == "coil")
            {
                Vector3 a = center + s*u - .074f*Y - q.lower_length*Z;
                Vector3 b = mid + roll*(s*u - .074f*Y - .012f*Z);
                c.lower.Aim(a, b, true, true);
                c.upperA.Aim(center + (s-.090f)*u + .095f*Y - q.upper_length*Z,
                             mid + roll*(.118f*u + .097f*Y - .021f*Z), true, true);
                Vector3 perch = a + .684f*(b-a);
                Vector3 roof = center + s*u + .235f*Y + (perch.z-center.z)*Z;
                c.spring.Aim(perch + .037f*Vector3.Cross(b-a, X).normalized, roof);
                c.cap.Set(roof, I);
            }
            else
            {
                Vector3 saddle = mid + roll*(s*u - .061f*Y);
                Vector3 eye = center + s*u + (q.leaf_rise-.061f)*Y;
                float len = q.shackle_length;
                Vector3 anchor = eye + len*Cos(.26f)*Y + (q.leaf_rear-len*Sin(.26f))*Z;
                float theta = .26f + Mathf.Clamp((saddle.y-center.y+.061f)*1.7f, -.21f, .22f);
                Vector3 tail = anchor + len*(Z*Sin(theta)-Y*Cos(theta));
                c.frontLeaf.Aim(eye - q.leaf_front*Z, saddle, true, true);
                c.rearLeaf.Aim(tail, saddle, true, true);
                c.shackle.Aim(anchor, tail, false, true);
                c.clamp.Set(saddle, roll);
            }
        }

        void Driveshaft(Vector3 rear, Vector3 mid, Quaternion roll)
        {
            // Recover the one- or two-piece joint centres from the actual parked assembly.
            Vector3 h = mid + roll*(pinion.origin-rear);
            Vector3 q = h + (yoke.origin-pinion.origin);
            float degrees = Finite(ShaftDegrees) % 360;
            Shaft(flange, flange.origin, frontTube.Exists ? frontTube.origin : tube.origin, degrees);
            if (frontTube.Exists) Shaft(frontTube, frontTube.origin, tube.origin, degrees);
            Shaft(tube, tube.origin, q, degrees);
            Shaft(yoke, q, tube.origin, degrees);
            Shaft(pinion, h, q, degrees);
        }

        static void Shaft(Joint joint, Vector3 a, Vector3 b, float degrees)
        {
            Vector3 y = (b-a).normalized;
            Vector3 x = Vector3.Cross(Abs(y.y) < .94f ? Y : Z, y).normalized;
            Quaternion basis = Quaternion.LookRotation(Vector3.Cross(x,y), y);
            joint.Set(a, basis * Twist(Y, y.z >= 0 ? degrees : -degrees));
        }
    }
}
