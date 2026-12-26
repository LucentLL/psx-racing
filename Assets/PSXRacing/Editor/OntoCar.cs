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
            var sorts = new Dictionary<string, int>(); var all = new Dictionary<string, (int n, int thrown, int over3, int over15, int roof, int stood, float top)>();
            foreach (string kind in S("PSX_ONTO_KINDS", "light,wreck,parked")) foreach (string way in S("PSX_ONTO_WAYS", "level,nose up,nose down")) foreach (float side in sides) foreach (float up in ups) foreach (float mph in mphs)
                foreach (var (on, skip) in field == "" ? new[] { (true, 0) } : new[] { (false, 0), (true, 0), (true, 0), (false, 0) }.Concat(Env("PSX_CATA_PARTS").Split(',').Where(q => q != "").Select(int.Parse).SelectMany(q => new[] { (true, q), (true, q) })).ToArray())   // (each in an even and an odd place: the engine turns the pair round in every second one, CataCheck.cs)
                {
                    typeof(GhostContactFilter).GetField("Skip", Any)?.SetValue(null, skip); Rows(true, true); Switch(field == "" ? "NoLaunchOn" : field, on); Flat(); float v = mph * Mph, T = 0.1f, sink = way == "level" ? 0f : 2.5f, pitch = way == "nose up" ? -4f : way == "nose down" ? 4f : 0f, h = up * 0.01f; int before = Acts();
                    var me = new List<(Ear e, Book b)>(); var other = new List<Collider>(); Collider fence = kind == "barrier" ? Prism("Barrier", Jersey, 0.25f, 400f).GetComponent<Collider>() : null;
                    for (int k = 0; k < 32; k++)
                    {
                        float X = (k % 32) * 12f, half = 2.3f; Vector3 meet = new Vector3(X, 0.02f + h, 0f); float g = 9.81f; bool free = h > 0.05f || sink > 0f;
                        // the standing car's near face is at z = 0; his nose gets there after T and an eighth of a step more for each start
                        float run = v * (T + (k / 4) / 480f); var at = meet - Vector3.forward * (half + run) + (free ? Vector3.up * (sink * T - 0.5f * g * T * T) : Vector3.zero);
                        var a = Car(at, Quaternion.Euler(free ? pitch : 0f, 0f, 0f), Vector3.forward * v + (free ? Vector3.down * (sink - g * T) : Vector3.zero), false, k); a.throttle = 0.3f; var bo = a.gameObject.AddComponent<Book>(); bo.rb = a.rb; bo.car = a.car; bo.ear = a; a.gameObject.AddComponent<BookOpen>().b = bo; me.Add((a, bo));
                        float zNose = a.box.center.z + a.box.size.z * 0.5f; a.rb.position = a.transform.position = at + Vector3.forward * (half - zNose);
                        if (fence != null) { other.Add(fence); continue; } float low = kind == "light" ? 0.22f : 0.05f, top = 1.38f; var go = new GameObject(kind) { layer = 2 }; go.transform.position = new Vector3(X + side * 0.01f * ((k & 1) == 0 ? 1f : -1f), 0f, 2.2f); var b = go.AddComponent<BoxCollider>(); b.center = new Vector3(0f, (low + top) * 0.5f, 0f); b.size = new Vector3(1.75f, top - low, 4.4f);
                        if (kind != "parked") { var r = go.AddComponent<Rigidbody>(); r.mass = 1400f; r.useGravity = kind != "light"; r.interpolation = RigidbodyInterpolation.Interpolate; r.collisionDetectionMode = CarController.TrafficSweep; }
                        made.Add(go); other.Add(b);
                    }
                    if (Env("PSX_ONTO_RAW") != "0") Raw.Second(); Raw.Drain(); var raw = new Dictionary<(int, int), List<Raw.C>>(); var idOf = new Dictionary<EntityId, int>(); var nameOf = new Dictionary<EntityId, string>(); for (int c = 0; c < 32; c++) { idOf[me[c].e.box.GetEntityId()] = c; nameOf[other[c].GetEntityId()] = kind == "barrier" ? "the concrete barrier" : "the standing car's box (" + kind + ")"; } var otherOf = new Dictionary<EntityId, int>(); for (int c = 0; c < 32; c++) otherOf[other[c].GetEntityId()] = c; var firstS = new int[32]; var firstSwept = new bool[32]; var inBy = new float[32]; var overBy = new float[32]; foreach (var g in made) if (g.name == "Roads") nameOf[g.GetComponent<Collider>().GetEntityId()] = "the road";
                    var tip = new float[32]; var peak = new float[32]; var went = new bool[32]; var floorAt = new float[32]; var before2 = new float[32]; var least = new float[32]; var seenFor = new int[32]; var met = new float[32]; var most = new float[32]; var most3 = new float[32]; var seen = new bool[32]; var nose = new float[32]; var comWas = new float[32]; for (int c = 0; c < 32; c++) comWas[c] = me[c].e.rb.worldCenterOfMass.y; Physics.SyncTransforms();
                    for (int s = 0; s < 150; s++)
                    {
                        yield return new WaitForFixedUpdate();
                        foreach (var q in Raw.Drain()) { if (!idOf.TryGetValue(q.a, out int c) && !idOf.TryGetValue(q.b, out c)) continue; var key = (c, me[c].b.pages.Count - 1); if (!raw.TryGetValue(key, out var l)) raw[key] = l = new List<Raw.C>(); l.Add(q);
                            if (!seen[c] && (otherOf.ContainsKey(q.a) || otherOf.ContainsKey(q.b)) && (q.gap < 0.005f || q.ccd)) { seen[c] = true; firstS[c] = key.Item2; firstSwept[c] = q.ccd; inBy[c] = nose[c]; overBy[c] = Mathf.Max(0f, -q.gap); met[c] = comWas[c]; } }
                        for (int c = 0; c < 32; c++) { var e = me[c].e; if (fence == null) tip[c] = Mathf.Max(tip[c], Vector3.Angle(other[c].transform.up, Vector3.up)); float y = e.rb.worldCenterOfMass.y; comWas[c] = y; { Vector3 q0 = e.transform.TransformPoint(e.box.center); if (kind == "barrier" ? Mathf.Abs(q0.z - 0.3f) < 0.5f && q0.y - e.box.size.y * 0.5f < 0.55f : Mathf.Abs(q0.z - 2.2f) < 1.2f && Mathf.Abs(q0.x - (c % 32) * 12f) < 0.45f && Mathf.Abs(q0.y - 0.715f) < 0.4f) went[c] = true; } nose[c] = e.transform.TransformPoint(e.box.center + Vector3.forward * e.box.size.z * 0.5f).z; { float fast = e.rb.linearVelocity.magnitude; if (!seen[c]) { before2[c] = fast; least[c] = fast; floorAt[c] = e.transform.TransformPoint(e.box.center).y - e.box.size.y * 0.5f; } else if (seenFor[c]++ < 6) least[c] = Mathf.Min(least[c], fast); } if (!seen[c]) continue; peak[c] = Mathf.Max(peak[c], y - met[c]); most[c] = Mathf.Max(most[c], e.rb.linearVelocity.y); }
                    }
                    int thrown = 0; for (int c = 0; c < 32; c++) if (most[c] > 6f)
                        {
                            thrown++; var p = me[c].b.pages; int ks = Mathf.Max(1, firstS[c]); for (int s = ks; s + 1 < p.Count && s < firstS[c] + 14; s++) if (p[s].dvy > p[ks].dvy) ks = s; string sort = "no contact seen in the step of the kick";
                            if (raw.TryGetValue((c, ks), out var l) && l.Count > 0) { var me1 = me[c].e.box.GetEntityId(); float U(Raw.C q) => ((q.a == me1) != q.ccd ? q.n.y : -q.n.y); var d = l.Where(q => U(q) > 0.3f).OrderBy(q => q.gap).ToList(); if (d.Count == 0) sort = "only level contacts"; else { var q = d[0]; nameOf.TryGetValue(q.a == me1 ? q.b : q.a, out string who); sort = $"{who ?? "?"}, {(q.ccd ? "sweep" : "contact")} from below, {(q.gap < -0.3f ? "over 30" : q.gap < -0.15f ? "15 to 30" : q.gap < -0.05f ? "5 to 15" : "under 5")} cm deep, {(q.max < 0f ? "?" : q.max < 1e6f || (q.n2 - q.n).magnitude > 0.01f || Mathf.Abs(q.gap2 - q.gap) > 0.001f ? "the filter changed it" : "the filter did nothing")}"; } }
                            sort = (on ? "ON " : "OFF") + " " + sort; sorts.TryGetValue(sort, out int had); sorts[sort] = had + 1;
                        } int never = seen.Count(q => !q), stood = me.Count(q => q.e.rb.linearVelocity.magnitude < 3f), roof = me.Count(q => q.e.tilt > 90f); int over3 = peak.Count(q => q * Ft > 3f), over15 = peak.Count(q => q * Ft > 15f); string tag = skip > 0 ? "-" + skip.ToString().PadRight(3) : on ? "ON  " : "OFF ";
                    Say($"  {kind,-7}{way,-10} {side,3} cm beside  {up,4} cm up  {mph,4} mph  {tag}  thrown {thrown,2}  over 3 ft {over3,2}, 15 ft {over15,2}, highest {F(peak.Max() * Ft),5} ft  fastest up {F(most.Max()),5} m/s  roof {roof,2}  other over {tip.Count(q => q > 90f),2}  stood still {stood,2}  driven through {went.Count(q => q),2}  stopped dead over the edge {Enumerable.Range(0, 32).Count(c => seen[c] && floorAt[c] > (kind == "barrier" ? 0.81f : 1.38f) - 0.1f && least[c] < 0.2f * before2[c]),2}  never touched {never,2}  the rule acted {Acts() - before,4}  nose in it at the first contact {F(Med(Enumerable.Range(0, 32).Where(c => seen[c]).Select(c => inBy[c])) * 100f, "0"),3} (most {F(Enumerable.Range(0, 32).Where(c => seen[c]).Select(c => inBy[c]).DefaultIfEmpty(0f).Max() * 100f, "0"),3}) cm, first contact swept {Enumerable.Range(0, 32).Count(c => seen[c] && firstSwept[c]),2}  speed after {F(Med(me.Select(q => q.e.rb.linearVelocity.magnitude)) / Mph, "0"),4} mph");
                    foreach (string key in new[] { tag + " all", tag + " " + kind }) { all.TryGetValue(key, out var w); all[key] = (w.n + 32, w.thrown + thrown, w.over3 + over3, w.over15 + over15, w.roof + roof, w.stood + stood, Mathf.Max(w.top, peak.Max() * Ft)); }
                    if (thrown > 0) foreach (int c in Enumerable.Range(0, 32).OrderByDescending(c => most[c]).Where(c => most[c] > 6f).Take(show))
                        {
                            var p = me[c].b.pages; int ks = Mathf.Max(1, firstS[c]); for (int s = ks; s + 1 < p.Count && s < firstS[c] + 14; s++) if (p[s].dvy > p[ks].dvy) ks = s; Say($"      {me[c].e.name} start {c}: {F(most[c])} m/s up, first touch {me[c].e.first}");
                            for (int s = Mathf.Max(1, ks - 4); s <= Mathf.Min(p.Count - 2, ks + 3); s++) Say($"        {(s == ks ? ">" : " ")} step {s}: middle {F(p[s].comY, "0.00")} m, speed {F(p[s].speed)}, up {F(p[s].vy)} -> {F(p[s].vy + p[s].dvy)}, body gave {F(p[s].up[4])}, wheels {F(p[s].up[0] + p[s].up[1] + p[s].up[2] + p[s].up[3])}, nose {F(-p[s].pitch, "0")} deg | {p[s].body}");
                            for (int s = Mathf.Max(1, ks - 2); s <= ks; s++) if (raw.TryGetValue((c, s), out var l)) foreach (var q in l.OrderBy(q => q.ccd ? 1 : 0).ThenBy(q => q.gap).Take(8)) { var me1 = me[c].e.box.GetEntityId(); nameOf.TryGetValue(q.a == me1 ? q.b : q.a, out string who); Say($"          step {s}, his box and {who ?? "?"}: {Raw.Tell(q, me1, me[c].e.rb.mass)}"); }
                        }
                    yield return Clear();
                }
            foreach (var q in all.OrderBy(q => q.Key.Substring(5)).ThenBy(q => q.Key)) Say($"  SUM {q.Key,-12} {q.Value.n,5} starts: thrown {q.Value.thrown,4}, over 3 ft {q.Value.over3,4}, over 15 ft {q.Value.over15,4}, on its roof {q.Value.roof,4}, stood still {q.Value.stood,4}, highest {F(q.Value.top)} ft");
            foreach (var q in sorts.OrderByDescending(q => q.Value)) Say($"  PUSH {q.Value,4} thrown cars, {q.Key}");
        }
    }
}
