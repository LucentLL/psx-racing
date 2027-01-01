using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSX.RunningGearHD
{
    // Profile version 2 (civic154): a car whose delivery names both ends of every link. A table of links instead of fixed
    // offsets per kind of axle: each end rides on the body, on the knuckle, on the rack or part of the way out on an arm.
    // Same rules as version 1: a wheel goes straight up and down and turns round its hub, a link that would change its
    // length is stretched along itself, and everything is worked out in the part files' frame (metres, nose -Z).
    public sealed partial class GearMotion
    {
        [Serializable]
        sealed class Link
        {
            public string name;
            public int corner;
            public Vector3 a, b;
            /// <summary>How much of the knuckle's way an end goes: 0 on the body, 1 on the knuckle (and turns with it), between = on an arm.</summary>
            public float fa, fb;
            public float insetA, insetB;
            public bool rackA, rackB, atB, stretch, spin;
            [NonSerialized] public Transform node;
            [NonSerialized] public Vector3 dir;
            [NonSerialized] public Quaternion rest;
            [NonSerialized] public float length;
        }

        Transform rackNode;
        readonly Transform[] uprights = new Transform[4], hubs = new Transform[4];
        bool Linked => fit.links != null && fit.links.Length > 0;

        void BindLinks(Transform root)
        {
            var nodes = new Dictionary<string, Transform>();
            foreach (Transform t in root)
                if (t.name.StartsWith("RG_", StringComparison.Ordinal) && !nodes.TryAdd(t.name, t))
                    throw new ArgumentException("Duplicate part " + t.name);
            Transform Need(string name) => nodes.TryGetValue(name, out var t) ? t : throw new ArgumentException("Missing part " + name);
            for (int i = 0; i < 4; i++)
            {
                string k = (i < 2 ? "F" : "R") + ((i & 1) == 0 ? "L" : "R");
                corners[i] = new Corner { w = fit.sockets[i], front = i < 2, u = (i & 1) == 0 ? -X : X };
                uprights[i] = Need("RG_Knuckle_" + k);
                hubs[i] = Need("RG_Hub_" + k);
            }
            rackNode = Need("RG_RackBar");
            foreach (var q in fit.links)
            {
                q.node = Need(q.name);
                q.dir = (q.b - q.a).normalized;
                q.length = (q.b - q.a).magnitude - q.insetA - q.insetB;
                if (q.corner < 0 || q.corner > 3 || !(q.length > .001f)) throw new ArgumentException("Invalid link " + q.name);
                q.rest = Quaternion.FromToRotation(Y, q.dir);
            }
            ApplyLinks(true);
        }

        static void Place(Transform node, Vector3 p, Quaternion r, float stretch = 1f)
        {
            node.SetLocalPositionAndRotation(Mirror(p), Mirror(r));
            node.localScale = new Vector3(1f, stretch, 1f);
        }

        static Vector3 Ride(Corner c, Vector3 p, float follow, Quaternion yaw) =>
            follow >= 1f ? c.w + c.pose.travelM * Y + yaw * (p - c.w) : p + follow * c.pose.travelM * Y;

        void ApplyLinks(bool detail)
        {
            if (!detail) return;
            // The rack goes as far sideways as the two steering arms take it.
            float across = 0f; int ties = 0;
            foreach (var q in fit.links)
                if (q.rackA)
                {
                    var c = corners[q.corner];
                    across += (Twist(Y, -c.pose.steerDeg) * (q.b - c.w)).x - (q.b - c.w).x;
                    ties++;
                }
            Vector3 shift = ties > 0 ? X * (across / ties) : Vector3.zero;
            Place(rackNode, fit.rack + shift, I);
            for (int i = 0; i < 4; i++)
            {
                var c = corners[i];
                Quaternion yaw = Twist(Y, -c.pose.steerDeg);
                Vector3 at = c.w + c.pose.travelM * Y;
                Place(uprights[i], at, yaw);
                Place(hubs[i], at, yaw * Twist(X, -c.pose.rollDeg));
            }
            foreach (var q in fit.links)
            {
                var c = corners[q.corner];
                Quaternion yaw = Twist(Y, -c.pose.steerDeg);
                Vector3 a = q.rackA ? q.a + shift : Ride(c, q.a, q.fa, yaw);
                Vector3 b = q.rackB ? q.b + shift : Ride(c, q.b, q.fb, yaw);
                Vector3 d = b - a;
                float span = d.magnitude;
                if (!(span > .001f)) continue;
                d /= span;
                Quaternion r = Quaternion.FromToRotation(q.dir, d) * q.rest;
                if (q.spin) r *= Twist(Y, -c.u.x * c.pose.rollDeg);
                Place(q.node, q.atB ? b : a + q.insetA * d, r,
                      q.stretch ? Mathf.Max(.05f, (span - q.insetA - q.insetB) / q.length) : 1f);
            }
        }
    }
}
