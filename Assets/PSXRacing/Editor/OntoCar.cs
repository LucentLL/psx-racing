using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// HE COMES DOWN ON A CAR THAT STANDS (the owner, 2026-12-25: "sometimes my car launches unrealistically high on a
    /// collision (like 40ft into the air ...)"; found by the damage work: 0.6 to 0.8 m up on arrival, 8 of 72 thrown, 27 ft).
    /// The standing car is built as TrafficSystem and CityTraffic build it: at a light, as a wreck, parked for good.
    /// The SweepSafe check's group "onto": the game's four cars, eight places in the step, each arrival (level, sinking with the
    /// nose up, sinking with the nose down), straight on and with half of the body beside it. A book of every force is kept.
    ///   PSX_ONTO_KINDS, PSX_ONTO_UP (cm), PSX_ONTO_MPH, PSX_ONTO_SIDE (cm), PSX_ONTO_WAYS: the table; PSX_ONTO_SHOW: how many
    ///   thrown cars a row are told step by step; PSX_FORCE_SWITCH: the row that is compared (OFF | ON)
    /// </summary>
    public partial class SweepSafeRunner
    {
        /// <summary>WHICH CONTACT GAVE THE PUSH: every contact of every step as the physics found it, and what the game's filter (NO LAUNCH OFF CURBS, the
        /// ghosts, NO LAUNCH OUT OF WALLS) left of it. Two listeners, one entered before the filter's and one after it: they are called in that order.</summary>
        static class Raw
        {
            public struct C { public EntityId a, b; public bool ccd; public Vector3 n, at, n2; public float gap, gap2, max; public int pair, i; }
            static readonly List<C> before = new List<C>(), after = new List<C>(); static bool first, second;
            static void Take(List<C> to, NativeArray<ModifiableContactPair> pairs, bool ccd)
            {
                lock (to) for (int p = 0; p < pairs.Length; p++) { var q = pairs[p]; for (int i = 0; i < q.contactCount; i++) to.Add(new C { a = q.colliderEntityId, b = q.otherColliderEntityId, ccd = ccd, n = q.GetNormal(i), at = q.GetPoint(i), gap = q.GetSeparation(i), max = q.GetMaxImpulse(i), i = i }); }
            }
            public static void First() { if (first) return; first = true; Physics.ContactModifyEvent += (s, p) => Take(before, p, false); Physics.ContactModifyEventCCD += (s, p) => Take(before, p, true); }
            public static void Second() { if (second) return; second = true; Physics.ContactModifyEvent += (s, p) => Take(after, p, false); Physics.ContactModifyEventCCD += (s, p) => Take(after, p, true); }
            /// <summary>All contacts since the last call; n2, gap2 and max are what the filter left.</summary>
            public static List<C> Drain()
            {
                var l = new List<C>(); lock (before) lock (after)
                {
                    bool twin = before.Count == after.Count; var by = new Dictionary<(EntityId, EntityId, bool, int), Queue<C>>(); foreach (var c in after) { var k = (c.a, c.b, c.ccd, c.i); if (!by.TryGetValue(k, out var q)) by[k] = q = new Queue<C>(); q.Enqueue(c); }
                    foreach (var c in before) { var d = c; if (by.TryGetValue((c.a, c.b, c.ccd, c.i), out var q) && q.Count > 0) { var e = q.Dequeue(); d.n2 = e.n; d.gap2 = e.gap; d.max = e.max; } else { d.n2 = c.n; d.gap2 = c.gap; d.max = -1f; } l.Add(d); }
                    before.Clear(); after.Clear();
                }
                return l;
            }
            public static string Tell(C c, EntityId me, float mass)
            {
                bool mine = c.a == me; Vector3 to = mine != c.ccd ? c.n : -c.n, to2 = mine != c.ccd ? c.n2 : -c.n2;
                string did = c.max < 0f ? "filter not seen" : c.max == 0f ? "DROPPED by the filter" : c.max < 1e6f ? $"HELD to {F(c.max / mass)} m/s by the filter" : (to2 - to).magnitude > 0.01f ? $"TURNED to n({F(to2.x, "0.00")},{F(to2.y, "0.00")},{F(to2.z, "0.00")})" : Mathf.Abs(c.gap2 - c.gap) > 0.001f ? $"DEPTH set to {F(-c.gap2 * 100f)} cm" : "filter did nothing";
                return $"{(c.ccd ? "sweep  " : "contact")} push n({F(to.x, "0.00")},{F(to.y, "0.00")},{F(to.z, "0.00")}) {(c.gap < 0f ? $"{F(-c.gap * 100f)} cm deep" : $"{F(c.gap * 100f)} cm off")} at y {F(c.at.y, "0.00")} z {F(c.at.z, "0.00")}, {did}";
            }
        }

        IEnumerator Onto()
        {
            if (Env("PSX_ONTO_RAW") != "0") Raw.First();
            string field = Env("PSX_FORCE_SWITCH"); float[] L(string k, string d) => (Env(k) == "" ? d : Env(k)).Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); string[] S(string k, string d) => (Env(k) == "" ? d : Env(k)).Split(',');
            var ups = L("PSX_ONTO_UP", "0,20,40,60,80,100,120"); var mphs = L("PSX_ONTO_MPH", "40,60,90,115"); var sides = L("PSX_ONTO_SIDE", "0,90"); int show = int.TryParse(Env("PSX_ONTO_SHOW"), out int sh) ? sh : 1;
            Say($"ONTO A CAR THAT STANDS{(field == "" ? "" : ", row " + field + " OFF and ON")}: 32 starts a row (4 of the game's cars, 8 places in the step); up = how far over its ride height he is when he meets it; thrown = more than 6 m/s upwards after the touch; height over where he met it");
            bool tell = Env("PSX_ONTO_TELL") != "" || Env("PSX_ONTO_WENT") != ""; var sorts = new Dictionary<string, int>(); var all = new Dictionary<string, (int n, int thrown, int over3, int over15, int roof, int stood, float top)>();
            foreach (string carOf in S("PSX_ONTO_CARS", "cards")) foreach (string kind in S("PSX_ONTO_KINDS", "light,wreck,parked")) foreach (string wayAll in S("PSX_ONTO_WAYS", "level,nose up,nose down")) foreach (float side in sides) foreach (float up in ups) foreach (float mph in mphs)
                foreach (var (on, skip) in field == "" ? new[] { (true, 0) } : (Env("PSX_ONTO_NOOFF") == "2" ? new (bool, int)[0] : Env("PSX_ONTO_NOOFF") == "1" ? new[] { (true, 0), (true, 0) } : Env("PSX_ONTO_THIN") == "1" ? new[] { (false, 0), (true, 0) } : new[] { (false, 0), (true, 0), (true, 0), (false, 0) }).Concat(Env("PSX_CATA_PARTS").Split(',').Where(q => q != "").Select(int.Parse).SelectMany(q => new[] { (true, q), (true, q) })).ToArray())   // (each in an even and an odd place: the engine turns the pair round in every second one, CataCheck.cs)
                {
                    // ("level/30": he meets the fence at 30 degrees to its run, the way a car leaves the road in a bend; 90 = square)
                    string way = wayAll.Split('/')[0]; float ang = wayAll.Contains("/") ? float.Parse(wayAll.Split('/')[1], System.Globalization.CultureInfo.InvariantCulture) : 90f; Quaternion turn = Quaternion.Euler(0f, 90f - ang, 0f); Vector3 ahead3 = turn * Vector3.forward; float corner = ang < 89f ? 0.9f / Mathf.Tan(ang * Mathf.Deg2Rad) : 0f; if (kind == "barrier" || kind == "rail" || kind == "wall") Physics.IgnoreLayerCollision(2, 2, true);
                    typeof(GhostContactFilter).GetField("Skip", Any)?.SetValue(null, skip); Rows(true, true); Switch(field == "" ? "NoLaunchOn" : field, on); if (Env("PSX_ONTO_STRIP") == "") Flat(); else { var st = new GameObject("DamageStrip") { layer = 8 }; st.transform.position = new Vector3(600f, -1f, -float.Parse(Env("PSX_ONTO_STRIP"), System.Globalization.CultureInfo.InvariantCulture)); st.AddComponent<BoxCollider>().size = new Vector3(3000f, 2f, 30000f); made.Add(st); } if (!on && Env("PSX_ONTO_OLD") == "1") typeof(CarController).GetField("NoLaunchOn").SetValue(null, false);   // (OFF = PC142, before the curb rule)
                    bool curb = way.StartsWith("curb") || way.StartsWith("city"); float before6 = curb ? float.Parse(way.Substring(4), System.Globalization.CultureInfo.InvariantCulture) : 0f, base6 = curb ? 0.1524f : 0f;   // ("curb6": an upright 6 in curb 6 m in front of the other car, which stands on the verge behind it; "city6": the city's sloped one)
                    if (curb) { Prism("Kerb", way.StartsWith("city") ? new[] { new Vector2(0f, 0f), new Vector2(300f, 0f), new Vector2(300f, base6), new Vector2(0.40f, base6), new Vector2(0.22f, 0.11f) } : new[] { new Vector2(0f, 0f), new Vector2(300f, 0f), new Vector2(300f, base6), new Vector2(0f, base6) }, -before6, 400f).layer = 8; Physics.SyncTransforms(); }
                    float v = mph * Mph, T = curb ? (before6 + 6f) / (mph * Mph) : Env("PSX_ONTO_RUN") != "" ? L("PSX_ONTO_RUN", "")[0] : 0.1f, sink = curb || way == "level" || way.StartsWith("dive") || way == "braking" ? 0f : 2.5f, pitch = way == "nose up" ? -4f : way == "nose down" ? 4f : way.StartsWith("dive") ? float.Parse(way.Substring(4), System.Globalization.CultureInfo.InvariantCulture) : 0f, h = up * 0.01f; int before = Acts();
                    var me = new List<(Ear e, Book b)>(); var other = new List<Collider>(); bool rail = kind == "rail", wall = kind == "wall"; float fTop = rail ? 0.79f : wall ? 4f : 0.81f, fMid = rail ? 0.05f : 0.25f; Collider fence = kind == "barrier" ? Prism("Barrier", Jersey, 0.25f, 400f).GetComponent<Collider>() : rail ? Prism("Rail", WBeam, 0f, 400f).GetComponent<Collider>() : wall ? Prism("Wall", new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 4f), new Vector2(0f, 4f) }, 0f, 400f).GetComponent<Collider>() : null;
                    for (int k = 0; k < 32; k++)
                    {
                        float X = (k % 32) * 12f, half = 2.3f; Vector3 meet = new Vector3(X, 0.02f + h, 0f); float g = 9.81f; bool free = h > 0.05f || sink > 0f;
                        // the standing car's near face is at z = 0; his nose gets there after T and an eighth of a step more for each start
                        float run = v * (T + (carOf == "cards" ? (k / 4) / 480f : k / 1920f)); if (Env("PSX_ONTO_PHASE") != "") { var ph = L("PSX_ONTO_PHASE", ""); run = v * T + Mathf.Lerp(ph[0], ph[1], (carOf == "cards" ? (k / 4) / 7f : k / 31f)) * 0.01f; } bool brakes = way == "braking"; if (brakes) { const float A = 8f, B = 0.5f; v = mph * Mph + A * B; run = mph * Mph * B + 0.5f * A * B * B + run - v * T * 0f; } var at = meet - ahead3 * (half + corner + run) + (free ? Vector3.up * (sink * T - 0.5f * g * T * T) : Vector3.zero);
                        var a = Car(at, turn * Quaternion.Euler(free || way.StartsWith("dive") ? pitch : 0f, 0f, 0f), ahead3 * v + (free ? Vector3.down * (sink - g * T) : Vector3.zero), false, k); if (carOf != "cards") Respec(a, carOf, v); a.throttle = Env("PSX_ONTO_THROTTLE") != "" ? L("PSX_ONTO_THROTTLE", "")[0] : 0.3f; if (brakes) { a.throttle = 0f; a.car.brakeInput = 1f; } var bo = a.gameObject.AddComponent<Book>(); bo.rb = a.rb; bo.car = a.car; bo.ear = a; a.gameObject.AddComponent<BookOpen>().b = bo; me.Add((a, bo));
                        float zNose = a.box.center.z + a.box.size.z * 0.5f; a.rb.position = a.transform.position = at + ahead3 * (half - zNose);
                        if (fence != null) { other.Add(fence); continue; } float low = Env("PSX_ONTO_LOW") != "" ? L("PSX_ONTO_LOW", "")[0] * 0.01f : kind == "light" ? 0.22f : 0.05f, top = Env("PSX_ONTO_TOP") != "" ? L("PSX_ONTO_TOP", "")[0] * 0.01f : 1.38f; var go = new GameObject(kind) { layer = 2 }; go.transform.position = new Vector3(X + side * 0.01f * ((k & 1) == 0 ? 1f : -1f), base6, 2.2f); var b = go.AddComponent<BoxCollider>(); b.center = new Vector3(0f, (low + top) * 0.5f, 0f); b.size = new Vector3(1.75f, top - low, 4.4f);
                        if (kind != "parked") { var r = go.AddComponent<Rigidbody>(); r.mass = Env("PSX_ONTO_KG") != "" ? L("PSX_ONTO_KG", "")[0] : 1400f; r.useGravity = kind != "light"; r.interpolation = RigidbodyInterpolation.Interpolate; r.collisionDetectionMode = CarController.TrafficSweep; if (Env("PSX_ONTO_COM") != "") r.centerOfMass = new Vector3(0f, L("PSX_ONTO_COM", "")[0] * 0.01f, b.center.z); Weigh(go); }   // (the game never set it: the middle of the box, 0.7 to 0.95 m up; a real car has it at 0.5 to 0.6)
                        made.Add(go); other.Add(b);
                    }
                    if (Env("PSX_ONTO_STRIP") != "")   // the damage check's own place: 4,001 m up, x -600, so far along its 30 km box (everything is carried there before the first step)
                    {
                        var to = new Vector3(-600f, 4001f, float.Parse(Env("PSX_ONTO_STRIP"), System.Globalization.CultureInfo.InvariantCulture)); foreach (var g0 in made) { if (g0 == null) continue; g0.transform.position += to; var r0 = g0.GetComponent<Rigidbody>(); if (r0 != null) r0.position = g0.transform.position; }
                    }
                    if (Env("PSX_ONTO_RAW") != "0") Raw.Second(); Raw.Drain(); var raw = new Dictionary<(int, int), List<Raw.C>>(); var idOf = new Dictionary<EntityId, int>(); var nameOf = new Dictionary<EntityId, string>(); for (int c = 0; c < 32; c++) { idOf[me[c].e.box.GetEntityId()] = c; nameOf[other[c].GetEntityId()] = kind == "barrier" ? "the concrete barrier" : rail ? "the guardrail" : "the standing car's box (" + kind + ")"; } var otherOf = new Dictionary<EntityId, int>(); for (int c = 0; c < 32; c++) otherOf[other[c].GetEntityId()] = c; var firstS = new int[32]; var firstSwept = new bool[32]; var inBy = new float[32]; var overBy = new float[32]; foreach (var g in made) if (g.name == "Roads") nameOf[g.GetComponent<Collider>().GetEntityId()] = "the road";
                    var tip = new float[32]; var sunk = new int[32]; var sunkBy = new float[32]; var trace = Enumerable.Range(0, 32).Select(_ => new List<string>()).ToArray(); var peak = new float[32]; var went = new bool[32]; var floorAt = new float[32]; var before2 = new float[32]; var least = new float[32]; var seenFor = new int[32]; var met = new float[32]; var most = new float[32]; var most3 = new float[32]; var seen = new bool[32]; var nose = new float[32]; var comWas = new float[32]; for (int c = 0; c < 32; c++) comWas[c] = me[c].e.rb.worldCenterOfMass.y; Physics.SyncTransforms();
                    for (int s = 0; s < 150; s++)
                    {
                        yield return new WaitForFixedUpdate(); if (kind == "light") foreach (var o in other) { var r = o.attachedRigidbody; if (!r.useGravity && r.linearVelocity.magnitude > 1.5f) Wreck(r, (BoxCollider)o); }
                        foreach (var q in Raw.Drain()) { if (!idOf.TryGetValue(q.a, out int c) && !idOf.TryGetValue(q.b, out c)) continue; var key = (c, me[c].b.pages.Count - 1); if (!raw.TryGetValue(key, out var l)) raw[key] = l = new List<Raw.C>(); l.Add(q);
                            if (!seen[c] && (otherOf.ContainsKey(q.a) || otherOf.ContainsKey(q.b)) && (q.gap < 0.005f || q.ccd)) { seen[c] = true; firstS[c] = key.Item2; firstSwept[c] = q.ccd; inBy[c] = nose[c]; overBy[c] = Mathf.Max(0f, -q.gap); met[c] = comWas[c]; } }
                        for (int c = 0; c < 32; c++) { var e = me[c].e; if (fence == null) tip[c] = Mathf.Max(tip[c], Vector3.Angle(other[c].transform.up, Vector3.up)); float y = e.rb.worldCenterOfMass.y; comWas[c] = y; { Vector3 q0 = e.transform.TransformPoint(e.box.center); if (fence != null) { Vector3 nn = e.transform.up, p0 = q0 - nn * e.box.size.y * 0.5f; if (nn.y > 0.5f) { var pf = new Vector3(q0.x, p0.y - (nn.z * (fMid - p0.z) + nn.x * (q0.x - p0.x)) / nn.y, fMid); Vector3 lf = e.transform.InverseTransformPoint(pf) - e.box.center; if (Mathf.Abs(lf.z) < e.box.size.z * 0.5f - 0.25f && Mathf.Abs(lf.x) < e.box.size.x * 0.5f - 0.1f) { float by = fTop - pf.y; if (by > 0.15f) { sunk[c]++; if (q0.z > fMid + 0.05f) went[c] = true; } sunkBy[c] = Mathf.Max(sunkBy[c], by); } } } else { var o2 = (BoxCollider)other[c]; Vector3 d2 = other[c].transform.InverseTransformPoint(q0) - o2.center; if (Mathf.Abs(d2.z) < 1.2f && Mathf.Abs(d2.x) < 0.45f && Mathf.Abs(d2.y) < 0.4f) went[c] = true; } } { var m = e.rb.position + e.rb.rotation * e.box.center; var vv = e.rb.linearVelocity; if (tell) trace[c].Add($"middle {F(m.z, "0.00")} m past the face, floor there {F(m.y - (e.rb.rotation * Vector3.up).y * e.box.size.y * 0.5f, "0.00")} m up, nose {F(Mathf.Asin(Mathf.Clamp((e.rb.rotation * Vector3.forward).y, -1f, 1f)) * Mathf.Rad2Deg, "0")} deg, going {F(vv.z)} m/s, up {F(vv.y)}" + (fence != null ? "" : $"; the other: middle {F(other[c].transform.TransformPoint(((BoxCollider)other[c]).center).y, "0.00")} m up, nose {F(Mathf.Asin(Mathf.Clamp(other[c].transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg, "0")} deg, roll {F(Mathf.Asin(Mathf.Clamp(other[c].transform.right.y, -1f, 1f)) * Mathf.Rad2Deg, "0")}, going {F(other[c].attachedRigidbody != null ? other[c].attachedRigidbody.linearVelocity.z : 0f)}, up {F(other[c].attachedRigidbody != null ? other[c].attachedRigidbody.linearVelocity.y : 0f)}")); } nose[c] = e.transform.TransformPoint(e.box.center + Vector3.forward * e.box.size.z * 0.5f).z; { float fast = e.rb.linearVelocity.magnitude; if (!seen[c]) { before2[c] = fast; least[c] = fast; floorAt[c] = e.transform.TransformPoint(e.box.center).y - e.box.size.y * 0.5f; } else if (seenFor[c]++ < 6) least[c] = Mathf.Min(least[c], fast); } if (!seen[c]) continue; peak[c] = Mathf.Max(peak[c], y - met[c]); most[c] = Mathf.Max(most[c], e.rb.linearVelocity.y); }
                    }
                    if (fence != null) for (int c = 0; c < 32; c++) went[c] &= me[c].e.transform.TransformPoint(me[c].e.box.center).z > 2.3f;
                    int thrown = 0; for (int c = 0; c < 32; c++) if (most[c] > 6f)
                        {
                            thrown++; var p = me[c].b.pages; int ks = Mathf.Max(1, firstS[c]); for (int s = ks; s + 1 < p.Count && s < firstS[c] + 14; s++) if (p[s].dvy > p[ks].dvy) ks = s; string sort = "no contact seen in the step of the kick";
                            if (raw.TryGetValue((c, ks), out var l) && l.Count > 0) { var me1 = me[c].e.box.GetEntityId(); float U(Raw.C q) => ((q.a == me1) != q.ccd ? q.n.y : -q.n.y); var d = l.Where(q => U(q) > 0.3f).OrderBy(q => q.gap).ToList(); if (d.Count == 0) sort = "only level contacts"; else { var q = d[0]; nameOf.TryGetValue(q.a == me1 ? q.b : q.a, out string who); sort = $"{who ?? "?"}, {(q.ccd ? "sweep" : "contact")} from below, {(q.gap < -0.3f ? "over 30" : q.gap < -0.15f ? "15 to 30" : q.gap < -0.05f ? "5 to 15" : "under 5")} cm deep, {(q.max < 0f ? "?" : q.max < 1e6f || (q.n2 - q.n).magnitude > 0.01f || Mathf.Abs(q.gap2 - q.gap) > 0.001f ? "the filter changed it" : "the filter did nothing")}"; } }
                            sort = (on ? "ON " : "OFF") + " " + sort; sorts.TryGetValue(sort, out int had); sorts[sort] = had + 1;
                        } int never = seen.Count(q => !q), stood = me.Count(q => q.e.rb.linearVelocity.magnitude < 3f), roof = me.Count(q => q.e.tilt > 90f); int over3 = peak.Count(q => q * Ft > 3f), over15 = peak.Count(q => q * Ft > 15f); string tag = skip > 0 ? "-" + skip.ToString().PadRight(3) : on ? "ON  " : "OFF ";
                    Say($"  {(carOf == "cards" ? "" : carOf + " car, ")}{kind,-7}{wayAll,-10} {side,3} cm beside  {up,4} cm up  {mph,4} mph  {tag}  thrown {thrown,2}  over 3 ft {over3,2}, 15 ft {over15,2}, highest {F(peak.Max() * Ft),5} ft  fastest up {F(most.Max()),5} m/s  roof {roof,2}  other over {tip.Count(q => q > 90f),2}  stood still {stood,2}  driven through {went.Count(q => q),2}  stopped dead over the edge {Enumerable.Range(0, 32).Count(c => seen[c] && floorAt[c] > (fence != null ? fTop : 1.38f) - 0.1f && least[c] < 0.2f * before2[c]),2}  sunk {sunk.Count(q => q > 6),2} (most {F(sunkBy.Max() * 100f, "0")} cm)  never touched {never,2}  the rule acted {Acts() - before,4}  nose in it at the first contact {F(Med(Enumerable.Range(0, 32).Where(c => seen[c]).Select(c => inBy[c])) * 100f, "0"),3} (most {F(Enumerable.Range(0, 32).Where(c => seen[c]).Select(c => inBy[c]).DefaultIfEmpty(0f).Max() * 100f, "0"),3}) cm, first contact swept {Enumerable.Range(0, 32).Count(c => seen[c] && firstSwept[c]),2}  speed after {F(Med(me.Select(q => q.e.rb.linearVelocity.magnitude)) / Mph, "0"),4} mph");
                    foreach (string key in new[] { tag + " all", tag + " " + kind }) { all.TryGetValue(key, out var w); all[key] = (w.n + 32, w.thrown + thrown, w.over3 + over3, w.over15 + over15, w.roof + roof, w.stood + stood, Mathf.Max(w.top, peak.Max() * Ft)); }
                    if (Env("PSX_ONTO_WENT") != "" && (went.Any(q => q) || sunkBy.Max() > 0.4f)) foreach (int c in Enumerable.Range(0, 32).Where(c => went[c] || sunkBy[c] > 0.4f).Take(int.Parse(Env("PSX_ONTO_WENT"))))
                        {
                            Say($"      {me[c].e.name} start {c} {(went[c] ? "DROVE THROUGH" : "FLOOR DEEP IN IT")}, first touch {me[c].e.first}"); for (int s = Mathf.Max(0, firstS[c] - 2); s < trace[c].Count; s++)
                            {
                                raw.TryGetValue((c, s), out var l); if (s > firstS[c] + 12 && s % 6 != 0) continue; Say($"        step {s}: {trace[c][s]}"); if (l == null) continue; var me1 = me[c].e.box.GetEntityId();
                                foreach (var q in l.OrderBy(q => q.gap).Take(3)) { nameOf.TryGetValue(q.a == me1 ? q.b : q.a, out string who); Say($"              {who ?? "?"}: {Raw.Tell(q, me1, me[c].e.rb.mass)}"); }
                            }
                        }
                    if (Env("PSX_ONTO_TELL") != "") foreach (int c in Enumerable.Range(0, 32).Where(c => seen[c] && (peak[c] > 0.9f || me[c].e.tilt > 90f)).OrderByDescending(c => peak[c]).Take(int.Parse(Env("PSX_ONTO_TELL"))))
                        {
                            Say($"      {me[c].e.name} start {c} WENT UP {F(peak[c] * Ft)} ft, tilt at the end {F(me[c].e.tilt, "0")}"); var p = me[c].b.pages; string P4(float[] q, string f) => string.Join(" ", q.Select(x => F(x, f)));
                            for (int s = Mathf.Max(0, firstS[c] - 2); s < trace[c].Count; s++)
                            {
                                int d = s - firstS[c]; if (d > 24 && d % 6 != 0) continue; var g = s < p.Count ? p[s] : p[p.Count - 1]; Say($"        step {s}: {trace[c][s]}"); Say($"              up by springs {F(g.up[0] + g.up[1] + g.up[2])}, stops {F(g.up[3])}, box {F(g.up[4])}, rest {F(g.up[5])}; wheels in {P4(g.comp, "0.00")}, their ground n.y {P4(g.ny, "0.00")}; roll {F(g.roll, "0")} | {g.body}");
                                if (!raw.TryGetValue((c, s), out var l)) continue; var me1 = me[c].e.box.GetEntityId(); foreach (var q in l.OrderBy(q => q.gap).Take(5)) { nameOf.TryGetValue(q.a == me1 ? q.b : q.a, out string wh); Say($"              {wh ?? "?"}: {Raw.Tell(q, me1, me[c].e.rb.mass)}"); }
                            }
                        }
                    if (thrown > 0) foreach (int c in Enumerable.Range(0, 32).OrderByDescending(c => most[c]).Where(c => most[c] > 6f).Take(show))
                        {
                            var p = me[c].b.pages; int ks = Mathf.Max(1, firstS[c]); for (int s = ks; s + 1 < p.Count && s < firstS[c] + 14; s++) if (p[s].dvy > p[ks].dvy) ks = s; Say($"      {me[c].e.name} start {c}: {F(most[c])} m/s up, first touch {me[c].e.first}");
                            for (int s = Mathf.Max(1, ks - 4); s <= Mathf.Min(p.Count - 2, ks + 3); s++) Say($"        {(s == ks ? ">" : " ")} step {s}: middle {F(p[s].comY, "0.00")} m, speed {F(p[s].speed)}, up {F(p[s].vy)} -> {F(p[s].vy + p[s].dvy)}, body gave {F(p[s].up[4])}, wheels {F(p[s].up[0] + p[s].up[1] + p[s].up[2] + p[s].up[3])}, nose {F(-p[s].pitch, "0")} deg | {p[s].body}");
                            for (int s = Mathf.Max(1, ks - 2); s <= ks; s++) if (raw.TryGetValue((c, s), out var l)) foreach (var q in l.OrderBy(q => q.ccd ? 1 : 0).ThenBy(q => q.gap).Take(8)) { var me1 = me[c].e.box.GetEntityId(); nameOf.TryGetValue(q.a == me1 ? q.b : q.a, out string who); Say($"          step {s}, his box and {who ?? "?"}: {Raw.Tell(q, me1, me[c].e.rb.mass)}"); }
                        }
                    if (fence != null && Env("PSX_ONTO_FREE") != "") yield return Free(me.Select(q => q.e).ToArray(), $"{wayAll} {up} cm {mph} mph {tag}");
                    yield return Clear(); Physics.IgnoreLayerCollision(2, 2, false);
                }
            foreach (var q in all.OrderBy(q => q.Key.Substring(5)).ThenBy(q => q.Key)) Say($"  SUM {q.Key,-12} {q.Value.n,5} starts: thrown {q.Value.thrown,4}, over 3 ft {q.Value.over3,4}, over 15 ft {q.Value.over15,4}, on its roof {q.Value.roof,4}, stood still {q.Value.stood,4}, highest {F(q.Value.top)} ft");
            foreach (var q in sorts.OrderByDescending(q => q.Value)) Say($"  PUSH {q.Value,4} thrown cars, {q.Key}");
        }

        /// <summary>ANOTHER CAR OF THE GAME'S TABLE than the four cards (main, 12-26: a light, a middle and a heavy one): the weight, the springs, the
        /// centre of mass and the wheels come from its row by the game's own ApplySpec, the box as CarModelLibrary.Fit and CarBody.Lifted make it.
        /// PSX_ONTO_SPECS: a text file, one car a line: name|row|box centre|box size|the shell's wheelbase|its wheel radius|its lower width.</summary>
        void Respec(Ear e, string who, float v)
        {
            float[] Many(string q) => q.Split(' ').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            var w = System.IO.File.ReadAllLines(Env("PSX_ONTO_SPECS")).Select(q => q.Split('|')).First(q => q[0] == who); var spec = CarCatalog.Get(w[1]); if (spec == null) throw new System.InvalidOperationException("no such car in the table: " + who);
            var c = Many(w[2]); var z = Many(w[3]); float wb = Many(w[4])[0], wr = Many(w[5])[0], lw = Many(w[6])[0], sx = Mathf.Clamp(spec.widthMm / 1000f / lw, 0.7f, 1.2f), sz = Mathf.Clamp(spec.wheelbaseMm / 1000f / wb, 0.7f, 1.2f);
            var car = e.car; car.wheelbase = spec.wheelbaseMm / 1000f; car.trackWidth = spec.trackFMm / 1000f; car.trackWidthRear = spec.trackRMm / 1000f; car.wheelRadiusFront = spec.tyreFDiaMm / 2000f; car.wheelRadiusRear = spec.tyreRDiaMm / 2000f;
            car.wheelRadius = spec.drv == "FF" ? car.wheelRadiusFront : spec.drv == "4WD" ? (car.wheelRadiusFront + car.wheelRadiusRear) * 0.5f : car.wheelRadiusRear;
            e.box.center = new Vector3(c[0] * sx, c[1] + CarController.StockHubRest - wr, c[2] * sz); e.box.size = new Vector3(z[0] * sx, z[1], z[2] * sz); car.RebuildGeometry(); car.ApplySpec(spec); car.SetRolling(v); e.gameObject.name = who;
            if (told.Add(who)) Say($"    THE {who.ToUpper()} CAR: {F(e.rb.mass, "0")} kg, box {F(e.box.size.x, "0.00")} x {F(e.box.size.y, "0.00")} x {F(e.box.size.z, "0.00")} m, underside {F(e.box.center.y - e.box.size.y * 0.5f, "0.00")} m, nose at {F(e.box.center.z + e.box.size.z * 0.5f, "0.00")}, centre of mass {e.rb.centerOfMass.ToString("0.000")}, inertia {e.rb.inertiaTensor.ToString("0")}, springs {F(car.springRateFront, "0")} | {F(car.springRateRear, "0")} N/m");
        }
        readonly HashSet<string> told = new HashSet<string>();

        /// <summary>HOW HE GETS OFF THE BARRIER AGAIN (PSX_ONTO_FREE=1): the cars that hang on it, first with the throttle down for 4 s, then with the brake
        /// held (reverse) for 5 s; then every car is put back on the road by the game's own reset, 30 m before the barrier: it must refuse the place where
        /// the barrier stands, the car must stand still on its four wheels after 1.5 s and drive away.</summary>
        IEnumerator Free(Ear[] me, string row)
        {
            float Mid(Ear e) => e.transform.TransformPoint(e.box.center).z; bool Hangs(Ear e) => e.rb.linearVelocity.magnitude < 3f && Mathf.Abs(Mid(e) - 0.3f) < e.box.size.z * 0.5f && e.transform.TransformPoint(e.box.center + Vector3.forward * e.box.size.z * 0.5f).z > 0.6f;
            bool Off(Ear e) => Mathf.Abs(Mid(e) - 0.3f) > e.box.size.z * 0.5f + 0.5f && Vector3.Angle(e.transform.up, Vector3.up) < 45f;
            int Down(Ear e) => e.car.wheelContacts.Count(w => w.grounded);
            var hang = me.Where(Hangs).ToArray(); foreach (var e in me) { e.car.allowReverse = true; e.throttle = 0f; e.car.brakeInput = 0f; } foreach (var e in hang) e.throttle = 1f;
            for (int s = 0; s < 240; s++) yield return new WaitForFixedUpdate(); int ahead = hang.Count(e => Off(e) && Mid(e) > 0f), back0 = hang.Count(e => Off(e) && Mid(e) < 0f); var left = hang.Where(e => !Off(e)).ToArray();
            foreach (var e in hang) e.throttle = 0f; foreach (var e in left) e.car.brakeInput = 1f; for (int s = 0; s < 300; s++) yield return new WaitForFixedUpdate(); int back = left.Count(Off); foreach (var e in left) e.car.brakeInput = 0f;
            if (Env("PSX_ONTO_FREE") == "2") { Say($"      FREE {row}: of 32 cars {hang.Length} hang on the barrier; with the throttle {ahead} get off ahead, {back0} back; of the rest in reverse {back}; still on it {left.Length - back}."); yield break; }
            int refused = 0, put = 0, stands = 0, drives = 0; float high = 0f; var x0 = me.Select(e => Mathf.Round(e.transform.position.x / 12f) * 12f).ToArray(); for (int c = 0; c < me.Length; c++) x0[c] = c * 12f;
            for (int c = 0; c < me.Length; c++) { if (!DriveSession.TryPlace(me[c].car, new Vector3(x0[c], 0f, 0.3f), Quaternion.identity)) refused++; if (DriveSession.TryPlace(me[c].car, new Vector3(x0[c], 0f, -30f), Quaternion.identity)) put++; me[c].throttle = 0f; }
            for (int s = 0; s < 90; s++) { yield return new WaitForFixedUpdate(); foreach (var e in me) high = Mathf.Max(high, e.rb.position.y); }
            for (int c = 0; c < me.Length; c++) { var e = me[c]; if (Down(e) == 4 && e.rb.linearVelocity.magnitude < 0.5f && Vector3.Angle(e.transform.up, Vector3.up) < 3f && Mathf.Abs(e.transform.position.x - x0[c]) < 0.5f && Mathf.Abs(e.transform.position.z + 30f) < 1f) stands++; e.throttle = 1f; }
            for (int s = 0; s < 90; s++) yield return new WaitForFixedUpdate(); drives = me.Count(e => e.rb.linearVelocity.z > 3f);
            Say($"      FREE {row}: of 32 cars {hang.Length} hang on the barrier; with the throttle {ahead} get off ahead, {back0} back; of the rest in reverse {back}; still on it {left.Length - back}. THE RESET: place at the barrier refused {refused}, put on the road {put}, stand on four wheels after 1.5 s {stands}, drive away {drives}, highest after it {F(high, "0.00")} m");
        }
    }
}
