using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE GROUND UNDER EVERY CAR, FRAME BY FRAME (round LAMPSTILL-1230, PSX_FLK_GROUND=1; needs no graphics). A small stage without
    /// its ground meshes had every car of a "race" falling: so the first thing this writes is whether the cars stand on the road.
    ///
    /// For every racer, wherever he is, and every other lit car within 320 m: the wheels on the ground, the height, the speed, the
    /// place, the distance from the lens; the ray CarLights.PushPools sends down from the first lamp (same start, length and layers),
    /// sent anew in every frame, with the surface it meets; and what the car's pool puts on the road 5, 10 and 20 m before the lamp
    /// (PSXLampSplat's second pass on the beam's axis, times PSXCarPools' height gate at the road's own height there) for three
    /// grounds: the true one, the one held for 0.3 s (PC150 with NIGHT 4 off) and the one that hangs under the lamp (the cure).
    /// A model of the code, not the code: PushPools stays out without graphics. What the card draws is read by the still check.
    /// </summary>
    public partial class FlickerCheckRunner
    {
        static bool Ground => Env("PSX_FLK_GROUND", "0") == "1";
        sealed class Held { public float at, old = float.NaN; public CarLights.PoolLamp lamp = CarLights.PoolLamp.None; }
        readonly Dictionary<int, Held> heldGround = new Dictionary<int, Held>();
        StringBuilder groundCsv = new StringBuilder();
        // (its own flags: a static of the class's other file may not be set yet when these are read, and every car counted as without a pool)
        static float Const(string name) { var f = typeof(CarLights).GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic); return f == null ? float.NaN : System.Convert.ToSingle(f.IsLiteral ? f.GetRawConstantValue() : f.GetValue(null)); }
        static readonly float beamRange = Const("BeamRange"), poolRes = Const("PoolRes"), poolTexel = Const("PoolTexelM");

        static float Step(float a, float b, float x) { x = Mathf.Clamp01((x - a) / (b - a)); return x * x * (3f - 2f * x); }

        /// <summary>The pool's light on the beam's axis, <paramref name="ahead"/> metres before the lamp, for a ground believed to lie at
        /// <paramref name="g"/>, on a road that lies at <paramref name="road"/> there (the numbers are PSXLampSplat.shader's).</summary>
        static float PoolOnRoad(Vector3 lamp, Vector3 f, Vector3 r, float ahead, float g, float road)
        {
            var fh = new Vector3(f.x, 0f, f.z).normalized;
            Vector3 d = fh * ahead + Vector3.up * (g - lamp.y);
            float dist = d.magnitude, fz = Vector3.Dot(d, f), fx = Vector3.Dot(d, r), fy = Vector3.Dot(d, Vector3.Cross(f, r));
            float slope = fy / Mathf.Max(fz, 0.25f);
            float cut = 1f - Step(0.016f, 0.032f, slope);
            float att = Mathf.Lerp(0.55f, 1f, Step(3f, 10f, dist)) * (1f - Step(beamRange - 45f, beamRange, dist));
            float spill = 0.12f * (1f - Step(0.05f, 0.25f, slope)) * (1f - Step(10f, 25f, dist));
            float facing = Step(-0.05f, 0.02f, -d.y / Mathf.Max(dist, 0.05f));
            return (cut * att + spill) * Mathf.Clamp01(fz * 1.5f) * facing * Mathf.Clamp01(1f - Mathf.Abs(road - g) / 1.5f);
        }

        void GroundLog(string part, Vector3 eye, RaceManager rm, CarController player)
        {
            float now = PictureClock.time, far = poolRes * poolTexel * 0.5f;
            if (!(far > 0f) || !(beamRange > 0f)) { if (frameNo == 0) FlickerCheck.Line("FAIL the pools' constants were not read: no light by any rule in this log"); far = 0f; }
            var all = CarLights.ProbeAll;
            for (int i = 0; i < all.Count; i++)
            {
                var l = all[i];
                if (l == null || !l.isActiveAndEnabled) continue;
                var cc = l.car != null ? l.car : l.GetComponent<CarController>();
                bool racer = cc != null && rm.allCars.Contains(cc);
                var tr = l.transform;
                float dist = Vector3.Distance(tr.position, eye);
                if (!racer && dist > 320f) continue;
                var pr = l.ProbeNow();
                var beams = fBeams.GetValue(l) as Component[];   // (MeshRenderers: "as Light[]" gave no lamp at all, and every number below was one for a lamp 1 m over the car's own origin)
                var lamp = beams != null && beams.Length > 0 && beams[0] != null ? beams[0].transform : null;
                Vector3 top = lamp != null ? lamp.position : tr.position + Vector3.up;
                bool met = Physics.Raycast(top + Vector3.up * 0.2f, Vector3.down, out var h, 6f, ~(1 << 2), QueryTriggerInteraction.Ignore);
                float ground = met ? h.point.y : top.y - 0.65f;
                int id = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(l);
                if (!heldGround.TryGetValue(id, out var k)) heldGround[id] = k = new Held();
                bool pool = pr.lit && 1f - Mathf.Clamp01(pr.tableW) > 0.001f && dist <= far;   // (PushPools' own two questions)
                bool measured = false;
                if (pool)
                {
                    if (float.IsNaN(k.old) || now - k.at > 0.3f)
                    {
                        measured = true; k.at = now; k.old = ground;
                    }
                    k.lamp.Measured(met ? top.y - ground : float.NaN, now, PictureClock.delta);   // (the game's own rule, CarLights.Pools.cs)
                }
                int wheels = 0;
                if (cc != null) for (int w = 0; w < 4; w++) if (cc.wheelContacts[w].grounded) wheels++;
                var c = groundCsv;
                c.Append(part).Append(',').Append(frameNo).Append(',').Append(Time.unscaledTime.ToString("0.0000", Inv)).Append(',').Append(Time.time.ToString("0.0000", Inv)).Append(',').Append(now.ToString("0.0000", Inv)).Append(',').Append(PictureClock.Standing ? 1 : 0).Append(',')
                 .Append(RaceReplay.Playing && RaceReplay.Instance != null ? RaceReplay.Instance.ReplayTime.ToString("0.000", Inv) : "").Append(',')
                 .Append(cc != null && cc == player ? 'P' : racer ? 'R' : 'T').Append(',').Append(id).Append(',').Append(racer ? rm.GetPosition(cc) : 0).Append(',').Append(dist.ToString("0.0", Inv)).Append(',')
                 .Append(cc != null ? cc.speedKmh.ToString("0.0", Inv) : "0").Append(',').Append(cc != null ? wheels : -1).Append(',').Append(tr.position.x.ToString("0.00", Inv)).Append(',').Append(tr.position.y.ToString("0.000", Inv)).Append(',').Append(tr.position.z.ToString("0.00", Inv)).Append(',')
                 .Append(tr.up.y.ToString("0.000", Inv)).Append(',').Append(tr.forward.y.ToString("0.000", Inv)).Append(',').Append(pr.lit ? 1 : 0).Append(',').Append(pr.tableW.ToString("0.000", Inv)).Append(',').Append(pool ? 1 : 0).Append(',').Append(measured ? 1 : 0).Append(',')
                 .Append(top.y.ToString("0.000", Inv)).Append(',').Append(ground.ToString("0.000", Inv)).Append(',').Append(met ? h.collider.name.Replace(',', ' ') : "nothing").Append(',').Append(met ? h.collider.gameObject.layer : -1).Append(',')
                 .Append(pool ? k.old.ToString("0.000", Inv) : "").Append(',').Append(pool ? (top.y - k.lamp.h).ToString("0.000", Inv) : "");
                foreach (float ahead in new[] { 5f, 10f, 20f })
                {
                    if (!pool || lamp == null) { c.Append(",,,"); continue; }
                    var fh = new Vector3(lamp.forward.x, 0f, lamp.forward.z).normalized;
                    float road = Physics.Raycast(top + fh * ahead + Vector3.up * 2.5f, Vector3.down, out var rh, 9f, ~(1 << 2), QueryTriggerInteraction.Ignore) ? rh.point.y : ground;
                    c.Append(',').Append(PoolOnRoad(top, lamp.forward, lamp.right, ahead, ground, road).ToString("0.000", Inv))
                     .Append(',').Append(PoolOnRoad(top, lamp.forward, lamp.right, ahead, k.old, road).ToString("0.000", Inv))
                     .Append(',').Append(PoolOnRoad(top, lamp.forward, lamp.right, ahead, top.y - k.lamp.h, road).ToString("0.000", Inv));
                }
                c.Append('\n');
            }
        }

        void GroundFlush(string name)
        {
            if (groundCsv.Length == 0) return;
            File.WriteAllText(Path.Combine(OutDir, name + "_ground.csv"),
                "part,frame,real,game,picture,standing,tape,kind,id,place,dist,kmh,wheels,x,y,z,upy,fwdy,lit,tableW,pool,measured,lampy,groundy,surface,layer,oldground,newground,true5,old5,new5,true10,old10,new10,true20,old20,new20\n" + groundCsv);
        }
    }
}
