using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// WHICH FORCE THROWS THE CAR (physics-1225; the owner, 2026-12-25: "my car launches unrealistically high on a collision
    /// (like 40ft into the air when hitting a curb)"). The SweepSafe check's group "force": his car climbs a curb 200 times
    /// and a book is kept of every step: what the springs, the dampers, the rubber, the hard stops, the body's own contacts
    /// and the tyres gave it, as upward speed. The book has to come out even with the speed the body really took.
    /// </summary>
    public partial class SweepSafeRunner
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        static readonly string[] Names = { "springs", "dampers", "rubber", "stops", "body", "tyres+rest" };

        /// <summary>The first thing in the step: the speed before it, and an empty page.</summary>
        [DefaultExecutionOrder(-30000)]
        public class BookOpen : MonoBehaviour { public Book b; void FixedUpdate() => b.Open(); }
        /// <summary>The last thing before the solver: what the suspension did.</summary>
        [DefaultExecutionOrder(30000)]
        public class Book : MonoBehaviour
        {
            public class Page { public float t; public float[] up = new float[6]; public float vy, dvy; public float[] comp = new float[4], ny = new float[4], stop = new float[4]; public string body = ""; public float roll, pitch, comY, speed, slip, side, x, yaw, spin; public Vector3 hitAt; }
            public Rigidbody rb; public CarController car; public Ear ear; public readonly List<Page> pages = new List<Page>(); public Page now; public float com0, comPeak, deep; public int deepSteps, deepStep; public Vector3 deepAt; public System.Func<Vector3, float> ground;
            float[] comp, prev, stopImp, load; int[] stopIdx; Vector3[] stopN; MethodInfo dir, stat, rub, rad; FieldInfo fault; Vector3 vWas; float sagRef, rake, tyreRate; CarController.WheelContact[] wc;
            static object G(object o, string n) { var t = typeof(CarController); var f = t.GetField(n, Any); if (f != null) return f.GetValue(o); var p = t.GetProperty(n, Any); if (p != null) return p.GetValue(o); throw new System.InvalidOperationException("no " + n); }
            public void Begin()
            {
                comp = (float[])G(car, "suspensionCompression"); prev = (float[])G(car, "prevCompression"); stopImp = (float[])G(car, "stopImpulse"); load = (float[])G(car, "wheelLoad"); stopIdx = (int[])G(car, "stopIdx"); stopN = (Vector3[])G(car, "stopNormal"); wc = (CarController.WheelContact[])G(car, "wheelContacts");
                var t = typeof(CarController); dir = t.GetMethod("SpringDirection", Any); stat = t.GetMethods(Any).First(m => m.Name == "StaticWheelLoadOf"); rub = t.GetMethod("BumpRubberForce", Any); rad = t.GetMethod("WheelRadiusOf", Any); fault = t.GetField("faultDamperMult", Any); sagRef = System.Convert.ToSingle(G(car, "StaticSagRef")); tyreRate = System.Convert.ToSingle(G(car, "TyreVerticalRate"));
            }
            public void Open()
            {
                if (comp == null) { Begin(); com0 = rb.worldCenterOfMass.y; }
                Vector3 v = rb.linearVelocity; if (now != null) { now.dvy = v.y - vWas.y; float known = 0f; for (int i = 0; i < 5; i++) known += now.up[i]; now.up[5] = now.dvy - known + 9.81f * Time.fixedDeltaTime; }
                vWas = v; now = new Page { t = Time.fixedTime, vy = v.y, comY = rb.worldCenterOfMass.y - com0, speed = v.magnitude }; Vector3 e = transform.eulerAngles; now.roll = Mathf.DeltaAngle(0f, e.z); now.pitch = Mathf.DeltaAngle(0f, e.x); { Vector3 l = transform.InverseTransformDirection(v); now.side = l.x; now.slip = v.magnitude < 1f ? 0f : Mathf.Atan2(l.x, l.z) * Mathf.Rad2Deg; now.x = rb.worldCenterOfMass.x; now.yaw = e.y; now.spin = rb.angularVelocity.magnitude * Mathf.Rad2Deg; } if (ground != null) { float d = 0f; var h = ear.box.size * 0.5f; for (int i = 0; i < 12; i++) { var q = transform.TransformPoint(ear.box.center + new Vector3((i % 3 - 1) * h.x, -h.y, (i / 3 / 1.5f - 1f) * h.z)); d = Mathf.Max(d, ground(q) - q.y); } if (d > deep) { deep = d; deepAt = transform.position; deepStep = pages.Count; }; if (d > 0.05f) deepSteps++; }
                pages.Add(now); comPeak = Mathf.Max(comPeak, now.comY); System.Array.Clear(stopImp, 0, 4);
            }
            void FixedUpdate()
            {
                if (now == null) return; float dt = Time.fixedDeltaTime, m = rb.mass; rake = System.Convert.ToSingle(G(car, "rideRakeM"));
                for (int i = 0; i < 4; i++)
                {
                    if (!wc[i].grounded) continue; bool front = i < 2; float k = front ? car.springRateFront : car.springRateRear, c = (front ? car.damperFront : car.damperRear) * (fault != null ? (float)fault.GetValue(car) : 1f), st = (float)stat.Invoke(car, new object[] { front });
                    float split = rake + ((float)rad.Invoke(car, new object[] { 0 }) - (float)rad.Invoke(car, new object[] { 2 })), pre = st - k * (sagRef + (front ? 0.5f : -0.5f) * split), s = k * comp[i] + pre; if (pre > 0f) s = Mathf.Min(s, tyreRate * comp[i]); float vel = Mathf.Clamp((comp[i] - prev[i]) / dt, -4f, 4f);
                    float both = Mathf.Min(Mathf.Max(0f, s + c * vel), st * car.maxSuspensionForceRatio), sp = Mathf.Clamp(s, 0f, both), y = ((Vector3)dir.Invoke(car, new object[] { wc[i].normal })).y * dt / m; if (vel < 0f) sp = Mathf.Max(0f, s);
                    now.up[0] += sp * y; now.up[1] += (both - sp) * y; now.up[2] += (float)rub.Invoke(car, new object[] { i, comp[i], vel, st }) * y; now.comp[i] = comp[i]; now.ny[i] = wc[i].normal.y;
                }
                for (int j = 0; j < 4; j++) if (stopImp[j] > 0f) { float u = stopImp[j] * stopN[j].y / m; now.up[3] += u; now.stop[stopIdx[j]] += u; }
            }
            void OnCollisionEnter(Collision c) => Hear(c); void OnCollisionStay(Collision c) => Hear(c);
            void Hear(Collision c) { if (now == null) return; float u = c.impulse.y / rb.mass; if (u < 0f && c.contactCount > 0 && c.GetContact(0).normal.y > 0f) u = -u; now.up[4] += u; if (Mathf.Abs(u) > 0.2f && c.contactCount > 0) { int b = 0; for (int i = 1; i < c.contactCount; i++) if (c.GetContact(i).impulse.sqrMagnitude > c.GetContact(b).impulse.sqrMagnitude) b = i; var k = c.GetContact(b); var at = transform.InverseTransformPoint(k.point); now.body = $"{c.collider.name} n({F(k.normal.x, "0.00")},{F(k.normal.y, "0.00")},{F(k.normal.z, "0.00")}) at {F(at.x, "0.00")} right {F(at.y, "0.00")} up {F(at.z, "0.00")} ahead"; if (c.contactCount > 1 && Env("PSX_FORCE_EACH") == "1") for (int i = 0; i < c.contactCount; i++) { var q = c.GetContact(i); now.body += $" [n({F(q.normal.x, "0.00")},{F(q.normal.y, "0.00")},{F(q.normal.z, "0.00")}) gap {F(q.separation * 1000f, "0")} mm, {F(q.impulse.magnitude / rb.mass, "0.00")} m/s]"; } } }
            /// <summary>Upward speed by force over the window, m/s.</summary>
            public float[] Sum(int a, int b) { var r = new float[6]; for (int i = Mathf.Max(0, a); i < Mathf.Min(b, pages.Count - 1); i++) for (int k = 0; k < 6; k++) r[k] += pages[i].up[k]; return r; }
        }

        /// <summary>DOES THE SWEEP HOLD A CAR AT THE CURB? (asked by the review, 12-25) The way covered in the half second after the touch
        /// against the sum of speed times step, and the speed after it; on flat ground the same car as the measure.</summary>
        IEnumerator Travel()
        {
            string field = Env("PSX_FORCE_SWITCH"); Say("DOES THE SWEEP HOLD THE CAR AT THE CURB? 24 cars a row (4 of the game's cars, 6 places in the step), half throttle; way = metres over the ground in the 0.5 s from the touch on; sum = speed after each step times the step; held = steps in which it moved less than half of that");
            foreach (string kind in new[] { "upright 6 in", "the city's 6 in", "no curb" }) foreach (float kmh in new[] { 60f, 100f, 140f }) foreach (float deg in new[] { 90f, 30f })
                    {
                        string said = $"  {kind,-16} {kmh,3} km/h {(deg > 89f ? "square " : "30 deg ")}";
                        foreach (bool on in new[] { false, true })
                        {
                            Rows(false, false); Switch(field, on); rnd = new System.Random(23); Physics.IgnoreLayerCollision(2, 2, true); bool up = kind.StartsWith("upright"), none = kind == "no curb"; float w1 = up ? 0.012f : 0.22f, w2 = up ? 0.045f : 0.40f, h1 = none ? 0f : up ? 0.13f : 0.11f, h2 = none ? 0f : 0.15f;
                            Sheet("Roads", new[] { -60f, -40f, -20f, -7f, 0f }, (x, z) => 0f, -300f, 420f, 6f, 8); Sheet("Ground", new[] { 0f, w1, w2, 3f, 10f, 20f, 34f, 48f, 60f }, (x, z) => x < 0.005f ? 0f : x < w1 + 0.005f ? h1 : h2, -300f, 420f, 4f, 0);
                            var me = new List<Ear>(); float v = kmh / 3.6f; for (int k = 0; k < 24; k++) { var rot = Quaternion.Euler(0f, deg, 0f); Vector3 dir = rot * Vector3.forward; var a = Car(new Vector3(-1f, 0.02f, k * 12f - 200f) - dir * (v * (0.4f + (k / 4) / 360f)), rot, dir * v, false, k); a.throttle = 0.5f; me.Add(a); }
                            var was = me.Select(e => e.rb.position).ToArray(); var way = new float[24]; var sum = new float[24]; var n = new int[24]; var held = new int[24]; var before = new float[24]; var after = new float[24]; var worst = new float[24]; for (int i = 0; i < 24; i++) { n[i] = -1; worst[i] = 9f; }
                            for (int s = 0; s < 75; s++)
                            {
                                yield return new WaitForFixedUpdate();
                                for (int i = 0; i < 24; i++)
                                {
                                    var e = me[i]; Vector3 p = e.rb.position, d = p - was[i], q = e.rb.linearVelocity; d.y = q.y = 0f; was[i] = p; if (n[i] < 0) { var h = e.box.size * 0.5f; float front = Mathf.Max(e.transform.TransformPoint(e.box.center + new Vector3(h.x, -h.y, h.z)).x, e.transform.TransformPoint(e.box.center + new Vector3(-h.x, -h.y, h.z)).x); if (front < -v / 60f) { before[i] = q.magnitude; continue; } n[i] = 0; }
                                    if (n[i] >= 30) continue; n[i]++; float one = q.magnitude / 60f; way[i] += d.magnitude; sum[i] += one; worst[i] = Mathf.Min(worst[i], d.magnitude / Mathf.Max(one, 1e-4f)); if (d.magnitude < one * 0.5f) held[i]++; after[i] = q.magnitude;
                                }
                            }
                            said += $" | {(on ? "ON " : "OFF")} way {F(Med(way), "0.00")} m, sum {F(Med(sum), "0.00")} m, least share of one car {F(way.Zip(sum, (a, b) => a / b).Min(), "0.000")}, worst single step {F(worst.Min(), "0.00")}, held steps {held.Sum()}, speed {F(Med(before) * 3.6f)} -> {F(Med(after) * 3.6f)} km/h (slowest {F(after.Min() * 3.6f)}), all there {n.Count(x => x >= 30)}"; Physics.IgnoreLayerCollision(2, 2, false); yield return Clear();
                        }
                        Say(said);
                    }
        }

        /// <summary>SLOW over a curb and parked against one: nobody may hang, dig in or shake.</summary>
        IEnumerator Slow()
        {
            string field = Env("PSX_FORCE_SWITCH"); Say("SLOW AT A CURB: 3 to 25 mph, 10 to 90 degrees, 160 starts a row; rolling: a little throttle; parking: rolls in at 2 to 6 mph and brakes at the curb, then stands 4 s");
            foreach (string kind in new[] { "upright 6 in", "the city's 6 in" }) foreach (string how in new[] { "rolling", "off the curb", "parking" }) foreach (bool on in new[] { false, true })
                {
                    Rows(false, false); Switch(field, on); rnd = new System.Random(41); var me = new List<(Ear e, Book b, float x0)>(); Physics.IgnoreLayerCollision(2, 2, true); bool up = kind.StartsWith("upright"); float w1 = up ? 0.012f : 0.22f, w2 = up ? 0.045f : 0.40f, h1 = up ? 0.13f : 0.11f;
                    for (int s = 0; s < 4; s++) { float x0 = s * 130f; Sheet("Roads", new[] { x0 - 60f, x0 - 40f, x0 - 20f, x0 - 7f, x0 }, (x, z) => 0f, -300f, 420f, 6f, 8); Sheet("Ground", new[] { x0, x0 + w1, x0 + w2, x0 + 3f, x0 + 10f, x0 + 20f, x0 + 34f, x0 + 48f, x0 + 60f }, (x, z) => x - x0 < 0.005f ? 0f : x - x0 < w1 + 0.005f ? h1 : 0.15f, -300f, 420f, 4f, 0); }
                    for (int k = 0; k < 160; k++)
                    {
                        float x0 = (k % 4) * 130f, deg = R(10f, 90f), v = (how == "parking" ? R(2f, 6f) : R(3f, 25f)) * Mph; bool down = how == "off the curb"; var rot = Quaternion.Euler(0f, down ? -deg : deg, 0f); Vector3 dir = rot * Vector3.forward; float run = 2.4f + (how == "parking" ? 0.5f : 1.5f);
                        var a = Car(new Vector3(x0 + (down ? 0.6f + run : -0.4f - run * Mathf.Sin(deg * Mathf.Deg2Rad) - 0.9f * Mathf.Cos(deg * Mathf.Deg2Rad)), down ? 0.17f : 0.02f, (k / 4) * 9f - 180f), rot, dir * v, false, k); a.throttle = how == "parking" ? 0f : 0.3f; var bo = a.gameObject.AddComponent<Book>(); bo.rb = a.rb; bo.car = a.car; bo.ear = a; float gx = x0; bo.ground = q => q.x > gx + 57f ? -99f : q.x <= gx ? 0f : q.x < gx + w1 ? (q.x - gx) / w1 * h1 : q.x < gx + w2 ? Mathf.Lerp(h1, 0.15f, (q.x - gx - w1) / (w2 - w1)) : 0.15f; a.gameObject.AddComponent<BookOpen>().b = bo; me.Add((a, bo, x0));
                        if (how == "parking") a.hands = e => { if (e.t > 0.6f) { e.car.throttleInput = 0f; e.car.brakeInput = 1f; } };
                    }
                    yield return Steps(how == "parking" ? 5f : 3.2f); Physics.IgnoreLayerCollision(2, 2, false); int last = me[0].b.pages.Count; float Shake(Book b) => b.pages.Skip(last - 90).Max(p => Mathf.Abs(p.vy)); bool Stuck((Ear e, Book b, float x0) q) => how != "parking" && q.e.rb.linearVelocity.magnitude < 0.3f;
                    Say($"  {kind,-16} {how,-13} {(on ? "ON " : "OFF")}  highest {F(me.Max(q => q.b.comPeak) * Ft, "0.00")} ft, most tilt {F(me.Max(q => q.e.tilt), "0")}, floor under the ground: most {F(me.Max(q => q.b.deep) * 100f)} cm, over 5 cm {me.Count(q => q.b.deepSteps > 0)} cars, longest {me.Max(q => q.b.deepSteps)} steps, at the end {F(me.Max(q => { var h = q.e.box.size * 0.5f; float d = 0f; for (int i = 0; i < 4; i++) { var c = q.e.transform.TransformPoint(q.e.box.center + new Vector3((i % 2 * 2 - 1) * h.x, -h.y, (i / 2 * 2 - 1) * h.z)); d = Mathf.Max(d, q.b.ground(c) - c.y); } return d; }) * 100f)} cm  |  stands still with throttle on {me.Count(Stuck)}  |  up and down in the last 1.5 s: most {F(me.Max(q => Shake(q.b)), "0.00")} m/s, over 0.1: {me.Count(q => Shake(q.b) > 0.1f)}  |  speed at the end {F(Med(me.Select(q => q.e.rb.linearVelocity.magnitude / Mph)))} mph  |  up the curb with all wheels {me.Count(q => q.e.transform.position.x > q.x0 + 1.5f)}");
                    yield return Clear();
                }
        }

        /// <summary>ON ITS SIDE OR ROOF over flat asphalt: how long and how far it slides, and does it roll on.</summary>
        IEnumerator Slide()
        {
            Say("ON ITS SIDE OR ROOF: 24 cars a row laid on flat asphalt, sliding along or across; until it stands (under 0.3 m/s)");
            foreach (string how in new[] { "left side", "right side", "roof", "roof, sideways" }) foreach (float mph in new[] { 37.3f, 60f, 100f }) foreach (bool on in new[] { false, true })
                {
                    Rows(true, true); Switch("NoLaunchOn", true); Switch("RoofGripOn", on); Physics.IgnoreLayerCollision(2, 2, true); var xs = new float[31]; for (int i = 0; i < 31; i++) xs[i] = -150f + 10f * i; Sheet("Roads", xs, (x, z) => 0f, -60f, 900f, 10f, 8);
                    var me = new List<(Ear e, float[] stop, Quaternion r0)>(); for (int k = 0; k < 24; k++)
                    {
                        float roll = how == "left side" ? 90f : how == "right side" ? -90f : 180f, yaw = (how == "roof, sideways" ? 90f : 0f) + (k % 6) * 6f; var rot = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(0f, 0f, roll + (k % 4) * 3f); var a = Car(new Vector3(-138f + k * 12f, 1.6f, 0f), rot, Vector3.forward * mph * Mph, false, k); a.throttle = 0f;
                        var b = a.box.bounds; a.rb.position += Vector3.down * (b.min.y - 0.05f); a.transform.position = a.rb.position; me.Add((a, new[] { -1f, 0f, 0f }, a.transform.rotation));
                    }
                    Physics.SyncTransforms(); var last = me.Select(q => q.e.transform.up).ToArray(); int still = 0; for (int s = 0; s < 3000 && still < 24; s++) { yield return new WaitForFixedUpdate(); still = 0; for (int c = 0; c < 24; c++) { var q = me[c]; q.stop[2] += Vector3.Angle(last[c], q.e.transform.up); last[c] = q.e.transform.up; if (q.stop[0] < 0f && q.e.rb.linearVelocity.magnitude < 0.3f) { q.stop[0] = (s + 1) / 60f; q.stop[1] = q.e.rb.position.z; } if (q.stop[0] >= 0f) still++; } }
                    Physics.IgnoreLayerCollision(2, 2, false); var ts = me.Select(q => q.stop[0] < 0f ? 50f : q.stop[0]).OrderBy(x => x).ToArray(); var up = me.Select(q => q.e.transform.up.y).ToArray();
                    Say($"  {how,-15} {mph,5:0.0} mph  {(on ? "ON " : "OFF")}  stands after {F(ts[0])} to {F(ts[23])} s, middle {F(ts[12])} s, {F(Med(me.Select(q => q.stop[1])) * Ft, "0")} ft; ends on its wheels {up.Count(y => y > 0.5f)}, on a side {up.Count(y => Mathf.Abs(y) <= 0.5f)}, on its roof {up.Count(y => y < -0.5f)}; turned over in all {F(Med(me.Select(q => q.stop[2])), "0")} degrees in the middle, most {F(me.Max(q => q.stop[2]), "0")}; highest {F(me.Max(q => q.e.peak) * Ft)} ft"); yield return Clear();
                }
            Switch("RoofGripOn", false);
        }

        /// <summary>HILLS, JUMPS, A DRIVEWAY, A BRIDGE JOINT, A HUMP: what must stay as it was; then a steep bank square on.</summary>
        IEnumerator Shapes()
        {
            string field = Env("PSX_FORCE_SWITCH"); Say("SHAPES, OFF AND ON: 4 of the game's cars, square on, 12 places in the step; heights of the centre of gravity over where it was");
            var shapes = new (string name, float[] z, float[] h, float[] mph)[] {
                ("hill start 12 %", new[] { 0f, 60f }, new[] { 0f, 7.2f }, new[] { 30f, 60f, 90f, 120f }), ("hill start 20 %", new[] { 0f, 60f }, new[] { 0f, 12f }, new[] { 30f, 60f, 90f, 120f }), ("crest +10 to -10 %", new[] { 0f, 40f, 80f }, new[] { 0f, 4f, 0f }, new[] { 30f, 60f, 90f, 120f }), ("dip -10 to +10 %", new[] { 0f, 40f, 80f }, new[] { 0f, -4f, 0f }, new[] { 30f, 60f, 90f, 120f }),
                ("jump, ramp 8 deg, 4 ft down", new[] { 0f, 8f, 8.05f }, new[] { 0f, 1.12f, -0.1f }, new[] { 30f, 60f, 90f }), ("driveway 6 in in 4 ft", new[] { 0f, 1.2f, 12f }, new[] { 0f, 0.15f, 0.45f }, new[] { 5f, 10f, 20f, 35f }), ("bridge joint 1.2 in", new[] { 0f, 0.05f }, new[] { 0f, 0.03f }, new[] { 30f, 60f, 90f, 120f }), ("hump 4 in, 12 ft", new[] { 0f, 0.5f, 1.2f, 1.85f, 2.5f, 3.2f, 3.7f }, new[] { 0f, 0.044f, 0.083f, 0.1f, 0.083f, 0.044f, 0f }, new[] { 15f, 30f, 60f, 90f }),
                ("bank 20 deg, 10 ft high", new[] { 0f, 8.24f }, new[] { 0f, 3f }, new[] { 30f, 60f, 90f }), ("bank 35 deg, 10 ft high", new[] { 0f, 4.28f }, new[] { 0f, 3f }, new[] { 30f, 60f, 90f }), ("bank 45 deg, 10 ft high", new[] { 0f, 3f }, new[] { 0f, 3f }, new[] { 30f, 60f, 90f }) };
            foreach (var s in shapes.Where(q => Env("PSX_FORCE_SHAPES") == "" || Env("PSX_FORCE_SHAPES").Split(',').Any(w => q.name.StartsWith(w)))) foreach (float mph in s.mph)
                {
                    var runs = new List<List<Vector3[]>>(); var said = new List<string>(); int act = 0;
                    foreach (bool on in new[] { false, true })
                    {
                        Rows(true, true); Switch(field, on); Physics.IgnoreLayerCollision(2, 2, true); var zs = new List<float>(); var hs = new List<float>(); for (float z = -80f; z < -0.1f; z += 4f) { zs.Add(z); hs.Add(0f); } for (int i = 0; i < s.z.Length; i++) { if (i > 0 && s.z[i] - s.z[i - 1] > 5f) for (float z = s.z[i - 1] + 4f; z < s.z[i] - 0.5f; z += 4f) { zs.Add(z); hs.Add(Mathf.Lerp(s.h[i - 1], s.h[i], Mathf.InverseLerp(s.z[i - 1], s.z[i], z))); } zs.Add(s.z[i]); hs.Add(s.h[i]); } float zl = zs[zs.Count - 1], hl = hs[hs.Count - 1]; for (int i = 1; i <= 80; i++) { zs.Add(zl + i * 4f); hs.Add(hl); }
                        var v = new List<Vector3>(); var t = new List<int>(); int nx = 25; for (int j = 0; j < zs.Count; j++) for (int i = 0; i < nx; i++) v.Add(new Vector3(-144f + i * 12f, hs[j], zs[j])); for (int j = 0; j + 1 < zs.Count; j++) for (int i = 0; i + 1 < nx; i++) { int a = j * nx + i, b = a + 1, c = a + nx, d = c + 1; t.Add(a); t.Add(c); t.Add(b); t.Add(b); t.Add(c); t.Add(d); } Hull("Roads", v, t, 8);
                        int before = Acts(); var me = new List<(Ear e, Book b)>(); for (int k = 0; k < 48; k++) { float sp = mph * Mph; var a = Car(new Vector3(-141f + k * 6f, 0.02f, -3f - sp * (0.5f + k / 4 / 720f)), Quaternion.identity, Vector3.forward * sp, false, k); a.throttle = 0.3f; var bo = a.gameObject.AddComponent<Book>(); bo.rb = a.rb; bo.car = a.car; bo.ear = a; a.gameObject.AddComponent<BookOpen>().b = bo; me.Add((a, bo)); }
                        var rec = new List<Vector3[]>(); for (int q = 0; q < 200; q++) { yield return new WaitForFixedUpdate(); rec.Add(me.Select(z => z.e.rb.position).ToArray()); } runs.Add(rec); act = Acts() - before; Physics.IgnoreLayerCollision(2, 2, false);
                        said.Add($"highest {F(me.Max(z => z.b.comPeak) * Ft)} ft, most tilt {F(me.Max(z => z.e.tilt), "0")}, roof {me.Count(z => z.e.tilt > 90f)}, speed after {F(Med(me.Select(z => z.e.rb.linearVelocity.magnitude / Mph)))}, worst hit {F(me.Max(z => z.e.resp.WorstHit))}, out {me.Count(z => z.e.resp.WorstHit >= 17f)}"); yield return Clear();
                    }
                    int differ = 0; float far = 0f; for (int c = 0; c < 48; c++) { bool d = false; for (int q = 0; q < 200; q++) { Vector3 a = runs[0][q][c], b = runs[1][q][c]; if (a.x != b.x || a.y != b.y || a.z != b.z) { d = true; far = Mathf.Max(far, (a - b).magnitude); } } if (d) differ++; }
                    Say($"  {s.name,-28} {mph,3} mph  different {differ,2} of 48{(differ > 0 ? $", at most {F(far, "0.00")} m" : "")}, the rule acted {act}  |  OFF: {said[0]}  |  ON: {(differ == 0 ? "the same" : said[1])}");
                }
        }

        /// <summary>THE SAME DRIVE: cars run along real colliders with the row off and on; the two runs are laid over each other, step by step, to the last bit.</summary>
        IEnumerator Same()
        {
            float[] L(string k, string d) => (Env(k) == "" ? d : Env(k)).Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); var speeds = L("PSX_FORCE_SPEEDS", "30,50,70,90,110,130"); var lats = L("PSX_FORCE_LATS", "-2,-1,0,1,2");
            string field = Env("PSX_FORCE_SWITCH"); Say("THE SAME DRIVE, OFF AND ON: real colliders, 4 of the game's cars, five lines in the lanes, 30 to 130 mph, free of each other; different = the first step at which a position is not the same number");
            foreach (string place in Env("PSX_FORCE_PLACES").Split(','))
            {
                string f = System.IO.Path.Combine(Env("PSX_CURBFLIP_TILES"), place); var line = System.IO.File.ReadAllLines(f + ".txt").Where(s => s.Length > 3 && s[0] != '#').Select(s => s.Split(' ').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray()).Select(a => new Vector3(a[0], a[1], a[2])).ToArray();
                int every = Env("PSX_FORCE_EVERY") == "" ? 0 : int.Parse(Env("PSX_FORCE_EVERY")); float back = Env("PSX_FORCE_BACK") == "" ? 0f : L("PSX_FORCE_BACK", "0")[0]; var starts = back > 0f ? new[] { 0 } : every == 0 ? new[] { 14 } : Enumerable.Range(0, Mathf.Max(1, (line.Length - 10) / every)).Select(q => 3 + q * every).ToArray();
                var runs = new List<List<(Vector3 p, Quaternion q)[]>>(); var peaks = new List<float[]>(); var wheel = new List<string[]>(); var acts = new List<int>(); int cars = 0; var touch = new List<string>(); var keys = new List<int[]>(); var traces = new List<string[]>(); var names = new List<string>(); var inSolid = new List<int[][]>(); var inHits = new Collider[4]; var rawAll = new Dictionary<(int, int, int), List<Raw.C>>(); var rawId = new Dictionary<int, (EntityId id, float mass)>(); var rawName = new Dictionary<EntityId, string>(); if (Env("PSX_FORCE_RAW") == "1") Raw.First();
                foreach (bool on in new[] { false, true })
                {
                    Rows(true, true); Switch(field, on); rnd = new System.Random(5); Physics.IgnoreLayerCollision(2, 2, true); made.AddRange(TileCatchRunner.Load(f + ".bin", false, new System.Text.StringBuilder())); Physics.SyncTransforms(); yield return null; yield return null; var me = new List<Ear>(); names.Clear(); int before = Acts();
                    foreach (int i0 in starts) foreach (float mph in speeds) foreach (float lat in lats) for (int c = 0; c < cards.Length; c++)
                            {
                                int i = Mathf.Min(i0, line.Length - 6); Vector3 fwd = (line[i + 1] - line[i]).normalized, right = Vector3.Cross(Vector3.up, fwd).normalized, o = line[i] + right * lat - fwd * (back + (Env("PSX_FORCE_PHASE") == "1" ? System.Array.IndexOf(lats, lat) % 5 / 5f * mph * Mph / 60f : 0f)); if (!Physics.Raycast(o + Vector3.up * 1.5f, Vector3.down, out var h, 4f, Ground)) continue; var a = Car(h.point + Vector3.up * 0.02f, Quaternion.LookRotation(Vector3.ProjectOnPlane(fwd, h.normal), h.normal), fwd * (mph * Mph), false, c); a.throttle = 0.4f; int at = i; float want = lat; names.Add($"{a.name} {mph} mph {lat} m{(starts.Length > 1 ? " from " + i * 2 + " m" : "")}");
                                a.hands = e => { Vector3 p = e.rb.position; while (at < line.Length - 4 && Vector3.Dot(p - line[at], line[at + 1] - line[at]) > 0f) at++; int to = Mathf.Min(line.Length - 2, at + 4 + (int)(e.rb.linearVelocity.magnitude * 0.25f)); Vector3 g = line[to] + Vector3.Cross(Vector3.up, line[to + 1] - line[to]).normalized * want - p; float turn = Vector3.SignedAngle(Vector3.ProjectOnPlane(e.transform.forward, Vector3.up), Vector3.ProjectOnPlane(g, Vector3.up), Vector3.up); e.car.steerInput = Mathf.Clamp(turn / 14f, -1f, 1f); };
                                me.Add(a);
                            }
                    var ins = me.Select(e => new int[2]).ToArray(); inSolid.Add(ins); /* steps the body stands more than 8 cm in a solid: the longest stay, and the one at the end */ var rec = new List<(Vector3, Quaternion)[]>();  var tF = typeof(GhostContactFilter).GetField("StepNo", Any); var tQ = typeof(GhostContactFilter).GetField("Trace", Any)?.GetValue(null) as System.Collections.Concurrent.ConcurrentQueue<string>; var idx = typeof(GhostContactFilter).GetMethod("IndexOf", Any); var bx = typeof(CarController).GetField("ghostBox", Any); keys.Add(tF == null ? null : me.Select(e => (int)idx.Invoke(null, new object[] { bx.GetValue(e.car) })).ToArray()); while (tQ != null && tQ.TryDequeue(out _)) { } var rawOf = new Dictionary<EntityId, int>(); if (Env("PSX_FORCE_RAW") == "1") { Raw.Second(); Raw.Drain(); for (int c = 0; c < me.Count; c++) { rawOf[me[c].box.GetEntityId()] = c; rawId[c] = (me[c].box.GetEntityId(), me[c].rb.mass); } foreach (var g in made) if (g != null) foreach (var w in g.GetComponentsInChildren<Collider>()) rawName[w.GetEntityId()] = w.name + " (layer " + w.gameObject.layer + ")"; rawId[-1 - (on ? 1 : 0)] = (default, 0f); foreach (var q in rawOf) rawId[1000 * (on ? 2 : 1) + q.Value] = (q.Key, me[q.Value].rb.mass); } for (int s = 0; s < 240; s++) { yield return new WaitForFixedUpdate(); tF?.SetValue(null, s + 1); if (rawOf.Count > 0) foreach (var q in Raw.Drain()) { if (!rawOf.TryGetValue(q.a, out int cc) && !rawOf.TryGetValue(q.b, out cc)) continue; var kk = (on ? 1 : 0, cc, s); if (!rawAll.TryGetValue(kk, out var ll)) rawAll[kk] = ll = new List<Raw.C>(); ll.Add(q); } rec.Add(me.Select(e => (e.rb.position, e.rb.rotation)).ToArray()); for (int c = 0; c < me.Count; c++) { var bb = me[c].box; bool deep = bb != null && Physics.OverlapBoxNonAlloc(bb.transform.TransformPoint(bb.center), bb.size * 0.5f - Vector3.one * 0.08f, inHits, bb.transform.rotation, 1 << 9, QueryTriggerInteraction.Ignore) > 0; ins[c][1] = deep ? ins[c][1] + 1 : 0; ins[c][0] = Mathf.Max(ins[c][0], ins[c][1]); } if (on) continue; wheel.Add(me.Select(e => { var on4 = new List<string>(); for (int i = 0; i < 4; i++) { var k = e.car.wheelContacts[i]; on4.Add(!k.grounded ? "air" : (k.onRoad ? "road" : "verge") + (k.normal.y < 0.985f ? " leaning " + F(Vector3.Angle(k.normal, Vector3.up), "0") : "")); } return string.Join(",", on4.GroupBy(x => x).Select(g => g.Count() + " " + g.Key)); }).ToArray()); }
                    traces.Add(tQ?.ToArray()); if (!on) touch = me.Select(e => e.touched + " times, first " + e.first).ToList(); runs.Add(rec); peaks.Add(me.Select(e => e.tilt).ToArray()); acts.Add(Acts() - before); cars = me.Count; Physics.IgnoreLayerCollision(2, 2, false); yield return Clear();
                }
                if (Env("PSX_FORCE_WAY") == "1")
                    foreach (float mph in speeds)
                    {
                        // (does the row stop anybody: the way each car has come by the end, and who hardly moves then though the throttle is on)
                        string Way(int r) { var d = new List<float>(); int still = 0; for (int c = 0; c < cars; c++) { if (!names[c].Contains($" {mph} mph ")) continue; float w = 0f; for (int s = 1; s < 240; s++) w += (runs[r][s][c].p - runs[r][s - 1][c].p).magnitude; d.Add(w); if ((runs[r][239][c].p - runs[r][209][c].p).magnitude < 0.5f) still++; } return $"{d.Count} cars came {F(d.DefaultIfEmpty(0f).Min()),5} to {F(d.DefaultIfEmpty(0f).Max()),5} m, middle {F(Med(d)),5}, standing at the end {still}"; }
                        Say($"  {place,-20} {mph,3:0} mph  OFF {Way(0)}  |  ON {Way(1)}"); for (int c = 0; c < cars; c++) if (names[c].Contains($" {mph} mph ") && (runs[0][239][c].p - runs[0][209][c].p).magnitude < 0.5f) Say($"        stands: {names[c]} at {F(runs[0][239][c].p.x, "0.0")} {F(runs[0][239][c].p.y, "0.00")} {F(runs[0][239][c].p.z, "0.0")}, turned {F(runs[0][239][c].q.eulerAngles.y - runs[0][0][c].q.eulerAngles.y, "0")}, wheels {wheel[239][c]}, tilt {F(peaks[0][c], "0")}, touched {touch[c]}");
                    }
                // (PSX_FORCE_WINDOW place:metres;...: a car counts only until it is that far along the line or 9 m off it. 2026-12-25: cars that had missed the corner behind a place were counted as thrown by the place)
                float upTo = 1e9f; foreach (var w in Env("PSX_FORCE_WINDOW").Split(';').Where(w => w.Contains(':'))) if (place.EndsWith(w.Split(':')[0])) upTo = float.Parse(w.Split(':')[1], System.Globalization.CultureInfo.InvariantCulture);
                var along = new float[line.Length]; for (int z = 1; z < line.Length; z++) along[z] = along[z - 1] + (line[z] - line[z - 1]).magnitude;
                var till = new int[2][]; for (int r = 0; r < 2; r++) { till[r] = new int[cars]; for (int c = 0; c < cars; c++) { int e = 4; for (; e < 240 && upTo < 1e8f; e++) { Vector3 p = runs[r][e][c].p; int j = 0; float b = 1e9f; for (int z = 0; z < line.Length; z++) { float d = (line[z].x - p.x) * (line[z].x - p.x) + (line[z].z - p.z) * (line[z].z - p.z); if (d < b) { b = d; j = z; } } if (along[j] > upTo || b > 81f) break; } till[r][c] = upTo < 1e8f ? e : 240; } }
                float Tilt(int r, int c) { float a = 0f; for (int s = 0; s < till[r][c]; s++) a = Mathf.Max(a, Vector3.Angle(runs[r][s][c].q * Vector3.up, Vector3.up)); return a; }
                if (Env("PSX_FORCE_PHASE") == "1")
                    foreach (float mph in speeds)
                        foreach (int side in new[] { 0, 1 })
                        {
                            // (a row for the reader: the first five places across are the middle, the other five half a car to the side)
                            string Half(int r)
                            {
                                var up = new List<float>(); int roof = 0, over = 0; float kick = 0f; int held = 0, longest = 0, end = 0;
                                for (int c = 0; c < cars; c++)
                                {
                                    if (!names[c].Contains($" {mph} mph ")) continue; int k = (c / cards.Length) % lats.Length; if (k / 5 != side) continue; float y0 = float.NaN, hi = 0f;
                                    for (int s = 0; s < till[r][c]; s++) { Vector3 p = runs[r][s][c].p; float g = line.OrderBy(z => (z.x - p.x) * (z.x - p.x) + (z.z - p.z) * (z.z - p.z)).First().y; if (float.IsNaN(y0) && s >= 3) y0 = p.y - g; if (s >= 3) hi = Mathf.Max(hi, p.y - g - y0); if (s >= 2) kick = Mathf.Max(kick, (p.y - 2f * runs[r][s - 1][c].p.y + runs[r][s - 2][c].p.y) * 60f); }
                                    int[] h2 = inSolid[r][c]; if (h2[0] > 0) held++; longest = Mathf.Max(longest, h2[0]); if (h2[1] > 0) end++; up.Add(hi * Ft); float lean = upTo < 1e8f ? Tilt(r, c) : peaks[r][c]; if (lean > 90f) roof++; if (lean > 45f) over++;
                                }
                                return $"{up.Count} cars, over 3 ft {up.Count(x => x > 3f),2}, over 15 ft {up.Count(x => x > 15f),2}, highest {F(up.DefaultIfEmpty(0f).Max()),5} ft, middle {F(Med(up)),4} ft, hardest kick {F(kick),4} m/s, over 45 degrees {over,2}, on the roof {roof,2}; in a solid {held,2}, longest {F(longest / 60f)} s, still in it after 4 s {end,2}";
                            }
                            Say($"  {place,-10} {mph,3:0} mph {(side == 0 ? "body in the middle " : "half a car to the side")}  OFF {Half(0)}");
                            Say($"  {"",-10} {"",3} {"",22}      ON  {Half(1)}");
                        }
                if (Env("PSX_FORCE_PHASE") == "1")
                {
                    // (who is still in the solid at the end: the same car in both runs side by side, and how far it still moves in the last second)
                    bool In(int r, int c) => inSolid[r][c][1] > 0; float Way(int r, int c) => (runs[r][239][c].p - runs[r][179][c].p).magnitude; float Top(int r, int c) { float y0 = runs[r][3][c].p.y, hi = 0f; for (int s = 3; s < 240; s++) hi = Mathf.Max(hi, runs[r][s][c].p.y - y0); return hi * Ft; }
                    // (stopped dead: 70 % of the speed gone within 0.2 s, from 10 m/s on, before the car leaves the window)
                    float Sp(int r, int s, int c) => (runs[r][s][c].p - runs[r][s - 1][c].p).magnitude * 60f; bool Dead(int r, int c) { for (int s = 5; s < 226 && s < till[r][c]; s++) if (Sp(r, s, c) > 10f && Sp(r, s + 12, c) < 0.3f * Sp(r, s, c)) return true; return false; }
                    float Up(int r, int c) { float y0 = float.NaN, hi = 0f; for (int s = 3; s < till[r][c]; s++) { Vector3 p = runs[r][s][c].p; float g = line.OrderBy(q => (q.x - p.x) * (q.x - p.x) + (q.z - p.z) * (q.z - p.z)).First().y; if (float.IsNaN(y0)) y0 = p.y - g; hi = Mathf.Max(hi, p.y - g - y0); } return hi * Ft; }
                    foreach (int r in new[] { 0, 1 }) { var up = Enumerable.Range(0, cars).Select(c => Up(r, c)).ToList(); Say($"  THREE NUMBERS {place,-10} {(r == 0 ? "OFF" : "ON "),-3} {cars} cars: stopped dead {Enumerable.Range(0, cars).Count(c => Dead(r, c)),3}, over 3 ft {up.Count(u => u > 3f),3}, on the roof {Enumerable.Range(0, cars).Count(c => Tilt(r, c) > 90f),3}; highest {F(up.Max())} ft; by speed dead/over 3 ft/roof: {string.Join(", ", speeds.Select(v => { var m = Enumerable.Range(0, cars).Where(c => names[c].Contains($" {v} mph ")).ToList(); return $"{v}: {m.Count(c => Dead(r, c))}/{m.Count(c => up[c] > 3f)}/{m.Count(c => Tilt(r, c) > 90f)} of {m.Count}"; }))}"); }
                    var all = Enumerable.Range(0, cars).ToList(); var offOnly = all.Where(c => In(0, c) && !In(1, c)).ToList(); var onOnly = all.Where(c => !In(0, c) && In(1, c)).ToList();
                    Say($"  {place,-10} still in the solid at the end: both {all.Count(c => In(0, c) && In(1, c))}, only OFF {offOnly.Count}, only ON {onOnly.Count}; of these hardly moving (under 0.5 m in the last second): OFF {all.Count(c => In(0, c) && Way(0, c) < 0.5f)}, ON {all.Count(c => In(1, c) && Way(1, c) < 0.5f)}; hardly moving at the end wherever they are: OFF {all.Count(c => Way(0, c) < 0.5f)}, ON {all.Count(c => Way(1, c) < 0.5f)}");
                    foreach (int c in onOnly) Say($"        only ON: {names[c]}: last second {F(Way(1, c))} m, with the row OFF it went up {F(Top(0, c))} ft and moved {F(Way(0, c))} m; in the solid {F(inSolid[0][c][0] / 60f)} s OFF, {F(inSolid[1][c][0] / 60f)} s ON");
                }
                if (Env("PSX_FORCE_PHASE") == "1")
                    for (int r = 0; r < 2; r++) for (int c = 0, told = 0; c < cars && told < 12; c++)
                        {
                            // (who still flies: where the hardest kick was, how fast before and after, how the car lay then)
                            float Over(int s) { Vector3 p = runs[r][s][c].p; return p.y - line.OrderBy(z => (z.x - p.x) * (z.x - p.x) + (z.z - p.z) * (z.z - p.z)).First().y; }   // (over the road there, as the table: a falling road hid every flight from here)
                            float y0 = Over(3), hi = 0f, kick = 0f; int ks = 3; for (int s = 3; s < till[r][c]; s++) { hi = Mathf.Max(hi, Over(s) - y0); float j = (runs[r][s][c].p.y - 2f * runs[r][s - 1][c].p.y + runs[r][s - 2][c].p.y) * 60f; if (j > kick) { kick = j; ks = s; } }
                            if (r == 0 && Env("PSX_FORCE_TELL") != "1" || hi * Ft < 3f || kick < 3f && Env("PSX_FORCE_PATH") == "") continue; told++; Vector3 V(int s) => (runs[r][Mathf.Min(239, s)][c].p - runs[r][Mathf.Min(239, s) - 1][c].p) * 60f; Vector3 E(int s) { var e = runs[r][s][c].q.eulerAngles; return new Vector3(Mathf.DeltaAngle(0f, e.x), Mathf.DeltaAngle(0f, e.y), Mathf.DeltaAngle(0f, e.z)); }
                            Say($"        {(r == 0 ? "OFF" : "ON")} flies {F(hi * Ft)} ft: {names[c]}, step {ks}, at {F(runs[r][ks][c].p.x)} {F(runs[r][ks][c].p.y, "0.00")} {F(runs[r][ks][c].p.z)}, kick {F(kick)} m/s; velocity {V(ks - 2).ToString("0.0")} {V(ks - 1).ToString("0.0")} {V(ks).ToString("0.0")} {V(ks + 1).ToString("0.0")}; pitch, way, lean {E(ks - 2).ToString("0")} {E(ks).ToString("0")}; touched {(c < touch.Count ? touch[c] : "")}");
                            if (Env("PSX_FORCE_PATH") != "") { int s0 = Mathf.Max(3, ks - 14); for (int s = s0; s < Mathf.Min(239, ks + 16); s += 2) Say($"            path s{s} at {F(runs[r][s][c].p.x, "0.00")} {F(runs[r][s][c].p.z, "0.00")}, {F((Over(s) - y0) * 100f, "0")} cm up, going up {F(V(s).y)}, lean {F(E(s).z, "0")} pitch {F(E(s).x, "0")}{(r == 0 && s < wheel.Count ? $", wheels {wheel[s][c]}" : "")}"); } int kf = ks; for (int s = 3; s < till[r][c]; s++) if ((runs[r][s][c].p.y - 2f * runs[r][s - 1][c].p.y + runs[r][s - 2][c].p.y) * 60f > 4f) { kf = s; break; } if (rawAll.Count > 0) Say($"            FIRST KICK step {kf}, at {F(runs[r][kf][c].p.x, "0.00")} {F(runs[r][kf][c].p.y, "0.00")} {F(runs[r][kf][c].p.z, "0.00")}; velocity {V(kf - 2).ToString("0.0")} {V(kf - 1).ToString("0.0")} {V(kf).ToString("0.0")} {V(kf + 1).ToString("0.0")} {V(kf + 2).ToString("0.0")}"); for (int s = Mathf.Max(0, kf - 3); s <= kf + 2; s++) if (rawAll.TryGetValue((r, c, s), out var ll)) { var (id, mass) = rawId[1000 * (r + 1) + c]; Say($"            step {s}, speed before {F(V(s - 1 < 3 ? 3 : s - 1).magnitude)} m/s:"); foreach (var q in ll.OrderBy(q => q.gap).Take(10)) { rawName.TryGetValue(q.a == id ? q.b : q.a, out string whoIs); Say($"              {whoIs ?? "?"} x {F(q.at.x, "0.00")}: {Raw.Tell(q, id, mass)}"); } } if (traces[r] != null) foreach (string w in traces[r].Where(w => { if (!w.StartsWith($"k{keys[r][c]} ")) return false; int st = int.Parse(w.Split(' ')[1].Substring(1)); return st >= ks - 5 && st <= ks + 1; }).Take(40)) Say("            " + w);
                        }
                if (Env("PSX_FORCE_SHOVE") != "")
                {
                    // (a thin upright edge met at a flat angle lifts nobody, it leads the car aside like a rail: how far off its lane, and what speed it cost in one step)
                    float Lat(Vector3 p) { int j = 0; float b = 1e9f; for (int z = 0; z + 1 < line.Length; z++) { float d = (line[z].x - p.x) * (line[z].x - p.x) + (line[z].z - p.z) * (line[z].z - p.z); if (d < b) { b = d; j = z; } } Vector3 f = line[Mathf.Min(j + 1, line.Length - 1)] - line[Mathf.Max(0, j - 1)]; f.y = 0f; return Vector3.Dot(p - line[j], Vector3.Cross(Vector3.up, f.normalized)); }
                    foreach (float mph in speeds) for (int r = 0; r < 2; r++)
                        {
                            var off = new List<float>(); var lost = new List<float>(); var turn = new List<float>(); int hit = 0; var stops = new List<string>();
                            for (int c = 0; c < cars; c++) { if (!names[c].Contains($" {mph} mph ")) continue; float a = Lat(runs[r][3][c].p), o = 0f, l = 0f, w = 0f; int ls = 5; for (int s = 3; s < till[r][c]; s += 4) { float q = Lat(runs[r][s][c].p) - a; if (Mathf.Abs(q) > Mathf.Abs(o)) o = q; } for (int s = 5; s < till[r][c]; s++) { Vector3 v0 = (runs[r][s - 1][c].p - runs[r][s - 2][c].p) * 60f, v1 = (runs[r][s][c].p - runs[r][s - 1][c].p) * 60f; v0.y = v1.y = 0f; if (v0.magnitude - v1.magnitude > l) { l = v0.magnitude - v1.magnitude; ls = s; } if (v0.magnitude > 3f && v1.magnitude > 3f) w = Mathf.Max(w, Vector3.Angle(v0, v1)); } off.Add(o); lost.Add(l); turn.Add(w); if (l > 1f || w > 1.5f) hit++; if (l > 5f) stops.Add($"{names[c]}: {F(l)} m/s of {F(((runs[r][ls - 1][c].p - runs[r][ls - 2][c].p) * 60f).magnitude)} at {F(runs[r][ls][c].p.x)} {F(runs[r][ls][c].p.z)}, step {ls}, {F(Lat(runs[r][ls][c].p))} m beside the line{(c < touch.Count ? "; touched " + touch[c] : "")}"); }
                            Say($"  {place,-10} {mph,3:0} mph {(r == 0 ? "OFF" : "ON "),-4} shove: {hit,2} of {off.Count} struck; off its lane middle {F(Med(off.Select(x => Mathf.Abs(x))))} most {F(off.OrderByDescending(x => Mathf.Abs(x)).FirstOrDefault())} m; speed lost in one step middle {F(Med(lost))} most {F(lost.DefaultIfEmpty(0f).Max())} m/s; way turned in one step middle {F(Med(turn))} most {F(turn.DefaultIfEmpty(0f).Max())} degrees; over 5 m/s lost in one step {lost.Count(x => x > 5f)}, over 10 {lost.Count(x => x > 10f)}"); if (r == 1) foreach (var z in stops.Take(8)) Say("        stopped: " + z);
                        }
                }
                int differ = 0, first = 999; float far = 0f; string who = ""; var each = new List<string>(); for (int c = 0; c < cars; c++) { int st = -1; float d = 0f; for (int s = 0; s < 240; s++) { var (p, q) = runs[0][s][c]; var (p2, q2) = runs[1][s][c]; if (st < 0 && (p.x != p2.x || p.y != p2.y || p.z != p2.z || q.x != q2.x || q.y != q2.y || q.z != q2.z || q.w != q2.w)) st = s; d = Mathf.Max(d, (p - p2).magnitude); } if (st >= 0) { Vector3 at = runs[0][st][c].p; float off = line.Min(z => new Vector2(z.x - at.x, z.z - at.z).magnitude); each.Add($"{names[c]}: from step {st}, {F(off)} m from the line, wheels {wheel[Mathf.Max(0, st - 1)][c]}"); differ++; first = Mathf.Min(first, st); if (d > far || who == "") { far = d; who = $"{names[c]}, from step {st}, tilt {F(peaks[0][c], "0")} and {F(peaks[1][c], "0")}"; } } }
                // what a driver feels: the height of the car, and the hardest upward jerk of one step
                float dy = 0f; var jerk = new[] { new List<float>(), new List<float>() }; for (int c = 0; c < cars; c++) { bool other = false; for (int s = 0; s < 240 && !other; s++) other = runs[0][s][c].p != runs[1][s][c].p; if (!other) continue; for (int s = 0; s < 240; s++) dy = Mathf.Max(dy, Mathf.Abs(runs[0][s][c].p.y - runs[1][s][c].p.y)); for (int r = 0; r < 2; r++) { float j = 0f; for (int s = 2; s < 240; s++) j = Mathf.Max(j, (runs[r][s][c].p.y - 2f * runs[r][s - 1][c].p.y + runs[r][s - 2][c].p.y) * 60f); jerk[r].Add(j); } }
                Say($"  {place,-26} {cars} cars, 240 steps: different {differ}{(differ > 0 ? $", at most {F(far, "0.000")} m apart ({who})" : "")}; the rule acted {acts[1]} times (row off {acts[0]}); of the different ones: height at most {F(dy * 100f)} cm apart, hardest upward kick of a step, middle of the cars OFF {F(Med(jerk[0]), "0.00")} ON {F(Med(jerk[1]), "0.00")}, most OFF {F(jerk[0].DefaultIfEmpty(0f).Max(), "0.00")} ON {F(jerk[1].DefaultIfEmpty(0f).Max(), "0.00")} m/s; over 45 degrees OFF {peaks[0].Count(x => x > 45f)} ON {peaks[1].Count(x => x > 45f)}"); foreach (var z in each.Take(12)) Say("      " + z);
            }
        }
        static int Acts() { int n = 0; foreach (var (t, c) in new[] { (typeof(GhostContactFilter), "CurbCount"), (typeof(GhostContactFilter), "SteepCount"), (typeof(CarController), "FaceCount"), (typeof(GhostContactFilter), "DeepCount"), (typeof(CarController), "MeetCount"), (typeof(GhostContactFilter), "FloorCount"), (typeof(GhostContactFilter), "LowCount"), (typeof(GhostContactFilter), "SlantCount"), (typeof(GhostContactFilter), "FrontCount"), (typeof(GhostContactFilter), "SweptCount") }) { var f = t.GetField(c, Any); if (f != null) n += (int)f.GetValue(null); } return n; }

        /// <summary>PSX_FORCE_SWITCH=WallPushOn: row OFF = today (NO LAUNCH OFF CURBS on), row ON = NO LAUNCH OUT OF WALLS as well.</summary>
        static void Deep(bool v) { var f = typeof(GhostContactFilter).GetField("WallPushOn", Any); if (f == null) { if (v) throw new System.InvalidOperationException("these scripts have no WallPushOn"); return; } f.SetValue(null, v); }
        /// <summary>PSX_ALL_THREE=2: the row NO CATAPULT stands for both crash rows (with PUSHED AT BUMPER HEIGHT); 1: for these two and the lower centre of mass of traffic cars (LowBody, tried on 12-26 and left out: no hit car turned over without it either).</summary>
        static bool AllThree => Env("PSX_ALL_THREE") != "";
        static System.Type LowT => typeof(CarController).Assembly.GetType("PSXRacing.LowBody");
        static void Weigh(GameObject car) { if (LowT != null) LowT.GetMethod("Put").Invoke(null, new object[] { car }); }   // (as TrafficModels.Dress does for the game's traffic)
        static void Switch(string name, bool v) { if (name == "LowBody") { LowT.GetProperty("On").SetValue(null, v); return; }
            if (AllThree && name == "NoCatapultOn") { typeof(CarController).GetField("LowPushOn", Any).SetValue(null, v); if (Env("PSX_ALL_THREE") == "1") LowT.GetProperty("On").SetValue(null, v); }
            if (name == "LowPushOn") { typeof(CarController).GetField(name, Any).SetValue(null, v); name = "NoCatapultOn"; v = true; }   // (step two is judged on top of step one)
            if (name.StartsWith("Depen")) { Depen = v ? float.Parse(name.Substring(5), System.Globalization.CultureInfo.InvariantCulture) : 0f; name = "NoLaunchOn"; v = true; } if (name == "WallPushOn") { Deep(v); name = "NoLaunchOn"; v = true; } if (name == "NoCatapultOn") { var c = typeof(CarController).GetField(name, Any); if (c == null) { if (v) throw new System.InvalidOperationException("these scripts have no " + name); } else c.SetValue(null, v); name = "NoLaunchOn"; v = true; } var x = typeof(CarController).GetField(name, Any); if (x == null) { if (v) throw new System.InvalidOperationException("these scripts have no " + name); return; } x.SetValue(null, v); }

        IEnumerator Force()
        {
            string field = Env("PSX_FORCE_SWITCH"); int N = int.TryParse(Env("PSX_FORCE_N"), out int nn) ? nn : 200; var kinds = Env("PSX_FORCE_KINDS") == "" ? new[] { "upright 6 in", "the city's 6 in", "barrier foot" } : Env("PSX_FORCE_KINDS").Split(',');
            Say($"WHICH FORCE THROWS HIM: the player's car alone, {N} starts a row, 30 to 100 mph, 3 to 45 degrees (barrier: 60 to 150 mph, 5 to 45 degrees). Heights are of the car's centre of gravity over where it was, a roll does not count as height");
            foreach (string kind in kinds) foreach (bool on in field == "" ? new[] { false } : new[] { false, true })
                {
                    Rows(false, false); if (field != "") Switch(field, on); rnd = new System.Random(23); var me = new List<(Ear e, Book b, float mph, float deg, float x0)>(); Physics.IgnoreLayerCollision(2, 2, true); bool foot = kind == "barrier foot";
                    if (!foot) for (int s = 0; s < 4; s++)
                        {
                            float x0 = s * 130f; Sheet("Roads", new[] { x0 - 60f, x0 - 40f, x0 - 20f, x0 - 7f, x0 }, (x, z) => 0f, -300f, 420f, 6f, 8); bool up = kind.StartsWith("upright"); float w1 = up ? 0.012f : 0.22f, w2 = up ? 0.045f : 0.40f, h1 = up ? 0.13f : 0.11f;
                            Sheet("Ground", new[] { x0, x0 + w1, x0 + w2, x0 + 3f, x0 + 10f, x0 + 20f, x0 + 34f, x0 + 48f, x0 + 60f }, (x, z) => x - x0 < 0.005f ? 0f : x - x0 < w1 + 0.005f ? h1 : 0.15f, -300f, 420f, 4f, 0);
                        }
                    else { Sheet("Roads", Enumerable.Range(0, 60).Select(i => -900f + i * 30f).ToArray(), (x, z) => 0f, -200f, 200f, 8f, 8); Prism("Barrier", Jersey, 0f, 900f); }
                    for (int k = 0; k < N; k++)
                    {
                        float x0 = (k % 4) * 130f, deg = R(foot ? 5f : 3f, 45f), v = R(foot ? 60f : 30f, foot ? 150f : 100f) * Mph; Ear a;
                        if (foot) { float yaw = 90f - deg; var rot = Quaternion.Euler(0f, yaw, 0f); Vector3 dir = rot * Vector3.forward; a = Car(new Vector3(-880f + k * 7.5f, 0.02f, -1.2f) - dir * Mathf.Min(v * 0.4f, 100f), rot, dir * v, false, k); }
                        else { var rot = Quaternion.Euler(0f, deg, 0f); Vector3 dir = rot * Vector3.forward; float run = Mathf.Min(v * R(0.35f, 0.5f), 45f / Mathf.Max(0.2f, dir.x)); a = Car(new Vector3(x0 - 1f, 0.02f, (k / 4) * 9f - 225f) - dir * run, rot, dir * v, false, k); }
                        a.throttle = 0.3f + 0.7f * (k * 37 % 100) / 100f; if (Env("PSX_FORCE_THROTTLE") != "") a.throttle = float.Parse(Env("PSX_FORCE_THROTTLE"), System.Globalization.CultureInfo.InvariantCulture); if (Braking) { a.throttle = 0f; a.hands = e => e.car.brakeInput = 1f; } float gx = x0, g1 = kind.StartsWith("upright") ? 0.012f : 0.22f, g2 = kind.StartsWith("upright") ? 0.045f : 0.40f, gh = kind.StartsWith("upright") ? 0.13f : 0.11f; var bo = a.gameObject.AddComponent<Book>(); bo.rb = a.rb; bo.car = a.car; bo.ear = a; if (!foot) bo.ground = q => q.x > gx + 57f ? -99f : q.x <= gx ? 0f : q.x < gx + g1 ? (q.x - gx) / g1 * gh : q.x < gx + g2 ? Mathf.Lerp(gh, 0.15f, (q.x - gx - g1) / (g2 - g1)) : 0.15f; a.gameObject.AddComponent<BookOpen>().b = bo; me.Add((a, bo, v / Mph, deg, x0));
                    }
                    yield return Steps(3.2f); Physics.IgnoreLayerCollision(2, 2, false);
                    float P(Book b) => b.comPeak * Ft; var fl = me.OrderByDescending(q => q.b.comPeak).ToList();
                    Say($"  {kind,-16} {(field == "" ? "as it is" : on ? field + " ON" : field + " OFF"),-20} over 1 ft {me.Count(q => P(q.b) > 1f),3}, 2 ft {me.Count(q => P(q.b) > 2f),3}, 3 ft {me.Count(q => P(q.b) > 3f),3}, 6 ft {me.Count(q => P(q.b) > 6f),3}, 15 ft {me.Count(q => P(q.b) > 15f),3}, highest {F(P(fl[0].b))} ft, middle {F(Med(me.Select(q => P(q.b))), "0.00")} ft  |  on its roof {me.Count(q => q.e.tilt > 90f)}, over 45 degrees {me.Count(q => q.e.tilt > 45f)}  |  speed after {F(Med(me.Select(q => q.e.rb.linearVelocity.magnitude / Mph)))} of {F(Med(me.Select(q => q.mph)))} mph, worst hit {F(me.Max(q => q.e.resp.WorstHit))}, over 17 m/s {me.Count(q => q.e.resp.WorstHit >= 17f)}  |  floor under the ground: most {F(me.Max(q => q.b.deep) * 100f)} cm, over 5 cm {me.Count(q => q.b.deepSteps > 0)} cars, longest {me.Max(q => q.b.deepSteps)} steps");
                    foreach (var q in me.Where(q => q.b.ground != null && q.b.deep > 0.05f).OrderByDescending(q => q.b.deep).Take(3)) { Say($"      DEEPEST {q.e.name} at {F(q.mph, "0")} mph, {F(q.deg, "0")} degrees: {F(q.b.deep * 100f)} cm under in step {q.b.deepStep}, its middle then {F(q.b.deepAt.x - q.x0)} m past the curb (the ground ends 60 m past it), tilt {F(q.e.tilt, "0")}"); for (int i = Mathf.Max(0, q.b.deepStep - 6); i < Mathf.Min(q.b.deepStep + 5, q.b.pages.Count - 1); i++) { var p = q.b.pages[i]; Say($"         deep step {i - q.b.deepStep,3}: climbs {F(p.vy, "0.00")} -> {F(p.vy + p.dvy, "0.00")}, middle {F(p.comY * 100f, "0")} cm over the start, squeezed {string.Join(" ", p.comp.Select(x => F(x * 100f, "0")))} cm, roll {F(p.roll, "0")} pitch {F(p.pitch, "0")} {p.body}"); } }
                    // the step the climb began, and the quarter second round it
                    int Start(Book b) { int best = 0; float most = -1f; for (int i = 5; i < b.pages.Count - 1; i++) { float d = b.pages[i].up[2] + b.pages[i].up[3] + Mathf.Max(0f, b.pages[i].up[4]) + b.pages[i].up[1]; if (d > most) { most = d; best = i; } } return best; }
                    foreach (var (tag, set) in new[] { ("over 2 ft", fl.Where(q => P(q.b) > 2f).ToList()), ("under 1 ft", fl.Where(q => P(q.b) < 1f).ToList()) })
                    {
                        if (set.Count == 0) continue; var sums = set.Select(q => { int s = Start(q.b); return q.b.Sum(s - 4, s + 11); }).ToList();
                        Say($"      {tag} ({set.Count} cars), upward speed over 0.25 s by force, middle of the cars: " + string.Join(", ", Enumerable.Range(0, 6).Select(i => $"{Names[i]} {F(Med(sums.Select(a => a[i])), "0.00")} (most {F(sums.Max(a => a[i]), "0.0")})")) + $" m/s; the most any one step gave: " + string.Join(", ", Enumerable.Range(0, 6).Select(i => $"{Names[i]} {F(set.Max(q => q.b.pages.Take(q.b.pages.Count - 1).Max(p => p.up[i])), "0.0")}")));
                    }
                    foreach (var q in fl.Take(int.TryParse(Env("PSX_FORCE_SHOW"), out int sh) ? sh : 4))
                    {
                        int s = Start(q.b); var u = q.b.Sum(s - 4, s + 11); Say($"      {q.e.name} at {F(q.mph, "0")} mph, {F(q.deg, "0")} degrees: {F(P(q.b))} ft, tilt {F(q.e.tilt, "0")}; " + string.Join(", ", Enumerable.Range(0, 6).Select(i => $"{Names[i]} {F(u[i])}")));
                        var book = new List<string>(); for (int i = Mathf.Max(0, s - 4); i < Mathf.Min(s + 9, q.b.pages.Count - 1); i++) { var p = q.b.pages[i]; book.Add($"         step {i - s,3}: climbs {F(p.vy, "0.00"),6} -> {F(p.vy + p.dvy, "0.00"),6}  [{string.Join(" ", p.up.Select(x => F(x, "0.00").PadLeft(6)))}]  squeezed {string.Join(" ", p.comp.Select(x => F(x * 100f, "0").PadLeft(3)))} cm  ground's up {string.Join(" ", p.ny.Select(x => F(x, "0.00")))}  stops {string.Join(" ", p.stop.Select(x => F(x, "0.0")))}  roll {F(p.roll, "0")} pitch {F(p.pitch, "0")} {p.body}"); } Say(string.Join("\n", book));
                    }
                    // HOW DID IT ROLL: every car past 45 degrees, from the curb on, every third step (PSX_FORCE_ROLLS=1). The slip is the angle
                    // between where the car points and where it goes: at 90 it slides sideways.
                    var rolls = new List<string>(); if (Env("PSX_FORCE_ROLLS") == "1") foreach (var q in me.Where(q => q.e.tilt > 45f).OrderByDescending(q => q.e.tilt))
                        {
                            var pg = q.b.pages; int a = pg.FindIndex(p => Mathf.Abs(p.roll) > 10f && p.x > q.x0 - 2.5f || Mathf.Abs(p.side) > 3f || p.body != ""); if (a < 0) a = 0; int touch = pg.FindIndex(p => p.x > q.x0 - 1.1f); float Lean(Book.Page p) => Mathf.Acos(Mathf.Clamp(Mathf.Cos(p.roll * Mathf.Deg2Rad) * Mathf.Cos(p.pitch * Mathf.Deg2Rad), -1f, 1f)) * Mathf.Rad2Deg; int over = pg.FindIndex(p => Lean(p) > 45f); if (touch < 0) touch = a;
                            rolls.Add($"      ROLL {q.e.name} started at {F(q.mph, "0")} mph, {F(q.deg, "0.0")} degrees, throttle {F(q.e.throttle, "0.0")}: {F(P(q.b))} ft, tilt {F(q.e.tilt, "0")}; at the curb in step {touch}: {F(pg[touch].speed / Mph, "0")} mph, points {F(pg[touch].yaw, "0")}, slides {F(pg[touch].slip, "0")} degrees; past 45 degrees in step {over}" + (over > 0 ? $": {F(pg[over].speed / Mph, "0")} mph, slides {F(pg[over].slip, "0")} degrees, {F(pg[over].x - q.x0)} m past the curb" : ""));
                            for (int i = Mathf.Max(0, touch - 3); i < Mathf.Min(pg.Count - 1, (over > 0 ? over : touch + 60) + 12); i += i < touch + 9 ? 1 : 3) { var p = pg[i]; rolls.Add($"         step {i - touch,3}: {F(p.speed / Mph, "0"),3} mph, slides {F(p.slip, "0"),4} deg ({F(p.side, "0.0"),5} m/s sideways), {F(p.x - q.x0, "0.0"),5} m past the curb, middle {F(p.comY * 100f, "0"),4} cm, climbs {F(p.vy, "0.0"),5}, roll {F(p.roll, "0"),4} pitch {F(p.pitch, "0"),3}, turns {F(p.spin, "0"),4} deg/s, squeezed {string.Join(" ", p.comp.Select(x => F(x * 100f, "0").PadLeft(3)))} cm {p.body}"); }
                        }
                    if (rolls.Count > 0) Say(string.Join("\n", rolls));   // (one write: every Say writes the whole report again)
                    var dbg = typeof(GhostContactFilter).GetField("Dbg", Any); if (dbg != null) Say("      dbg " + string.Join(" ", (int[])dbg.GetValue(null)) + typeof(GhostContactFilter).GetField("DbgLine", Any).GetValue(null)); foreach (string cn in new[] { "CurbCount", "SteepCount" }) { var cf = typeof(GhostContactFilter).GetField(cn, Any); if (cf != null) Say($"      {cn} {cf.GetValue(null)}"); }
                    yield return Clear();
                }
        }
    }
}
