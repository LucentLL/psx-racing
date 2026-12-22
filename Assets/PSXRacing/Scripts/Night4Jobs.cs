using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// NIGHT 4 round 4b: the rays' commands written on the job threads too (the main thread only schedules):
    /// a street lamp's head-to-ground rays (StreetLights.Night4.cs) and a car's fan (CarLights.Occlusion.cs).
    /// </summary>
    public struct N4FieldFillJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<Vector3> heads;
        [ReadOnly] public NativeArray<float> grounds;
        [ReadOnly] public NativeArray<Vector2> dirs;     // the bearings (cos, sin)
        [ReadOnly] public NativeArray<float> radii;
        public QueryParameters qp;
        [WriteOnly] public NativeArray<RaycastCommand> cmds;

        public void Execute(int index)
        {
            int K = radii.Length, per = dirs.Length * K;
            int t = index / per, rem = index - t * per, b = rem / K, k = rem - b * K;
            var h = heads[t];
            var c = dirs[b];
            var target = new Vector3(h.x + c.x * radii[k], grounds[t], h.z + c.y * radii[k]);
            var d = target - h;
            float len = d.magnitude;
            cmds[index] = new RaycastCommand(h, d / Mathf.Max(len, 1e-4f), qp, len + 1.0f);
        }
    }

    /// <summary>LIGHTS STOP AT WALLS: a car's two fans (CarLights.Occlusion.cs) - along its beam's flat top, falling
    /// <see cref="dip"/> a metre, and <see cref="up"/> a metre over its floor's plane.</summary>
    public struct LwFanFillJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<Vector3> origins, fwds, rights;
        [ReadOnly] public NativeArray<Vector2> dirs;     // (cos, sin) of each bin's angle off the axis
        public float dip, up;
        public QueryParameters qp;
        public float distance;
        [WriteOnly] public NativeArray<RaycastCommand> cmds;

        public void Execute(int index)
        {
            int bins = dirs.Length, per = bins * 2, car = index / per, r = index - car * per;
            bool hi = r >= bins;
            var c = dirs[hi ? r - bins : r];
            Vector3 f = fwds[car], rt = rights[car];
            var d = f * c.x + rt * c.y + Vector3.Cross(f, rt) * (hi ? up : -dip);   // (forward x right = the car's up)
            cmds[index] = new RaycastCommand(origins[car], d.normalized, qp, distance);
        }
    }

    public struct N4FanFillJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<Vector3> origins, fwds, rights;
        [ReadOnly] public NativeArray<Vector2> dirs;     // (cos, sin) of each bin's angle off the axis
        public QueryParameters qp;
        public float distance;
        [WriteOnly] public NativeArray<RaycastCommand> cmds;

        public void Execute(int index)
        {
            int bins = dirs.Length, car = index / bins, b = index - car * bins;
            var c = dirs[b];
            cmds[index] = new RaycastCommand(origins[car], fwds[car] * c.x + rights[car] * c.y, qp, distance);
        }
    }
}
