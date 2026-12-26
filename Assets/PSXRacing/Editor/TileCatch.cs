using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// DOES A CAR CATCH ON THE BURIED END OF A ROAD SLAB? (physics-1225) The owner's log of 12-24, PC140, University City
    /// Circuit: two rivals retired "into Roads" at 39.4 and 36.5 m/s, each within 1.5 m of an upright end wall under the
    /// asphalt, its top level with the road. The city's real colliders of both places (written by GROUND), the game's own cars
    /// (CarCard), driven along the lap line in every way a race has. Counted: contacts on "Roads" whose face looks at the car,
    /// with push and without, the speed they took, what the retirement counts, and how low the body came. Then the same with
    /// those walls taken out of the mesh. Knows nothing of the physics branch: it runs on any release's scripts.
    /// </summary>
    public static class TileCatch
    {
        public static void Run()
        { if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("PSX_CURBFLIP_CARDS"))) CarCard.Head(System.Environment.GetEnvironmentVariable("PSX_CURBFLIP_CARDS"));   // (throws, and the editor ends, when a card is refused)
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSettings.enterPlayModeOptionsEnabled = true; EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            new GameObject("runner").AddComponent<TileCatchRunner>(); EditorApplication.EnterPlaymode();
        }
    }

    public class TileCatchRunner : MonoBehaviour
    {
        const float Mph = 0.44704f; const int Ground = (1 << 0) | (1 << 8);
        static string F(float f, string s = "0.0") => f.ToString(s, CultureInfo.InvariantCulture);
        static string Env(string k) => System.Environment.GetEnvironmentVariable(k) ?? "";
        static float Med(IEnumerable<float> v) { var a = v.OrderBy(x => x).ToArray(); return a.Length == 0 ? float.NaN : a[a.Length / 2]; }

        static readonly System.Reflection.FieldInfo Compression = typeof(CarController).GetField("suspensionCompression", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        class Ear : MonoBehaviour
        {
            public Rigidbody rb; public CarController car; public CollisionResponder resp; public BoxCollider box; public Vector3 place, dir; public Vector3[] line; public float mph, side; public System.Action<Ear, float> hands; public string card;
            public int pushed, unpushed, road, ground; public float mass; public float lost, lostAt, push, low = 1e9f, lowHere = 1e9f, up, tilt; public string worst = "", worstGround = "", story = ""; readonly List<string> trail = new List<string>(); string touch = ""; int after = -1; public bool keepTrail = true; public int shoved, shovedFar; public float firstGap; public readonly List<float> gaps = new List<float>(); public string Trail => story != "" ? story : string.Join("", trail); public bool crossed, noGround; Vector3 was; bool has; float t; int j;
            public float Past => Vector3.Dot(rb.position - place, dir);
            void OnCollisionEnter(Collision c) => Hear(c, true); void OnCollisionStay(Collision c) => Hear(c, false);
            void Hear(Collision c, bool enter)
            {
                if (c.rigidbody != null || c.gameObject.layer != 8 && c.gameObject.layer != 0) return; road++; if (keepTrail) for (int i = 0; i < c.contactCount; i++) { var k = c.GetContact(i); float m0 = k.impulse.magnitude / rb.mass; if (m0 < 0.02f) continue; Vector3 q = transform.InverseTransformPoint(k.point); gaps.Add(k.separation); touch += $"\n                {(enter ? "NEW " : "")}{c.collider.name} point {F(Vector3.Dot(k.point - place, dir), "0.00")} m, {F(Vector3.Dot(k.point - place, Vector3.Cross(Vector3.up, dir)), "0.00")} right, on the car {F(q.x, "0.00")} {F(q.y, "0.00")} {F(q.z, "0.00")}, n({F(k.normal.x, "0.00")},{F(k.normal.y, "0.00")},{F(k.normal.z, "0.00")}), GAP {F(k.separation * 1000f, "0")} mm, push {F(m0, "0.00")} m/s"; if (Vector3.Dot(k.normal, dir) < -0.2f && m0 > 0.5f) { shoved++; if (k.separation > 0.005f) { shovedFar++; } if (firstGap == 0f) firstGap = k.separation; if (after < 0) after = 4; } } bool against = false; float p = 0f; string s = "";
                for (int i = 0; i < c.contactCount; i++)
                {
                    var k = c.GetContact(i); if (Vector3.Dot(k.normal, rb.linearVelocity.sqrMagnitude > 25f ? was.normalized : dir) > -0.35f) continue; against = true; float m = k.impulse.magnitude / rb.mass; p += m;
                    if (s == "" || m > 0.01f) { float deep = Physics.Raycast(k.point + Vector3.up * 1.2f, Vector3.down, out var h, 3f, Ground) ? h.point.y - k.point.y : float.NaN; Vector3 q = transform.InverseTransformPoint(k.point); s = $"{c.collider.name} n({F(k.normal.x, "0.00")},{F(k.normal.y, "0.00")},{F(k.normal.z, "0.00")}) {F(deep * 1000f, "0")} mm under the road, {F(Vector3.Dot(k.point - place, dir))} m past the place, gap {F(k.separation * 1000f, "0")} mm, on the car {F(q.x, "0.00")} {F(q.y, "0.00")} {F(q.z, "0.00")}, push {F(m)} m/s"; }
                }
                if (!against) return; if (c.gameObject.layer == 0) { ground++; if (p > 0.05f && worstGround == "") worstGround = s; return; } if (p > 0.05f) pushed++; else unpushed++; if (p > push || worst == "") { push = Mathf.Max(push, p); worst = (enter ? "first touch " : "") + s; }
            }
            void FixedUpdate()
            {
                t += Time.fixedDeltaTime; Vector3 v = rb.linearVelocity; float past = Past; crossed |= past > 3f; Vector3 lv = v; lv.y = 0f;
                if (has) { float d = new Vector3(was.x, 0f, was.z).magnitude - lv.magnitude; if (d > lost) { lost = d; lostAt = past; } } was = v; has = true; tilt = Mathf.Max(tilt, Vector3.Angle(transform.up, Vector3.up));
                for (int i = 0; i < 6; i++)
                {
                    Vector3 c = transform.TransformPoint(box.center + Vector3.Scale(box.size * 0.5f, new Vector3(i % 3 - 1, -1f, i < 3 ? 1f : -1f))); if (!Physics.Raycast(c + Vector3.up * 0.8f, Vector3.down, out var h, 6f, Ground)) { noGround = true; continue; }
                    float gap = c.y - h.point.y; low = Mathf.Min(low, gap); if (Mathf.Abs(past) < 6f) { lowHere = Mathf.Min(lowHere, gap); } if (i == 1) up = Mathf.Max(up, gap);
                }
                // the second before the catch and three steps after it, one line a step
                if (keepTrail)
                {
                    float On(Vector3 p, int mask) => Physics.Raycast(p + Vector3.up * 0.8f, Vector3.down, out var q, 4f, mask, QueryTriggerInteraction.Ignore) ? (p.y - q.point.y) * 100f : float.NaN; string cr = "", cg = "", wl = ""; var press = (float[])Compression.GetValue(car);
                    for (int i = 0; i < 4; i++) { Vector3 c = transform.TransformPoint(box.center + Vector3.Scale(box.size * 0.5f, new Vector3((i & 1) == 0 ? -1f : 1f, -1f, i < 2 ? 1f : -1f))); cr += (i > 0 ? " " : "") + F(On(c, 1 << 8)); cg += (i > 0 ? " " : "") + F(On(c, 1 << 0)); }
                    for (int i = 0; i < 4; i++) { var k = car.wheelContacts[i]; string on = "-"; if (k.grounded && Physics.Raycast(k.point + Vector3.up * 0.3f, Vector3.down, out var q, 0.6f, Ground, QueryTriggerInteraction.Ignore)) on = q.collider.name.Substring(0, 2); wl += (i > 0 ? " " : "") + on + F(press[i] * 100f); }
                    Vector3 r = Vector3.Cross(Vector3.up, dir); float pitch = Mathf.DeltaAngle(0f, transform.eulerAngles.x), roll = Mathf.DeltaAngle(0f, transform.eulerAngles.z);
                    trail.Add($"\n            {F(past, "0.00")} m, {F(Vector3.Dot(rb.position - place, r), "0.0")} right, {F(v.magnitude / Mph, "0.0")} mph, climb {F(v.y, "0.00")}, pitch {F(pitch)} roll {F(roll)}; corners over Roads {cr} | Ground {cg} cm; wheels {wl}{touch}"); touch = ""; if (trail.Count > 50) trail.RemoveAt(0);
                    if (after > 0 && --after == 0) { story = string.Join("", trail); keepTrail = false; }
                }
                float best = 1e9f; for (int q = Mathf.Max(0, j - 2); q < Mathf.Min(line.Length, j + 12); q++) { float d = (line[q] - rb.position).sqrMagnitude; if (d < best) { best = d; j = q; } }
                int a = Mathf.Min(line.Length - 2, j + 4 + Mathf.RoundToInt(v.magnitude * 0.12f)); Vector3 f = (line[a + 1] - line[a]).normalized, to = transform.InverseTransformPoint(line[a] + Vector3.Cross(Vector3.up, f) * side);
                car.steerInput = Mathf.Clamp(Mathf.Atan2(to.x, Mathf.Max(1f, to.z)) * 3.5f, -1f, 1f); car.throttleInput = v.magnitude < mph * Mph ? 0.6f : 0f; car.brakeInput = 0f; hands?.Invoke(this, past);
            }
        }

        // the colliders of one place; walls out: the upright triangles of the road's own colliders whose top lies no higher than the road
        internal static List<GameObject> Load(string file, bool wallsOut, StringBuilder log)
        {
            var l = new List<GameObject>(); int cut = 0; var said = new List<string>();
            using (var r = new BinaryReader(File.OpenRead(file)))
            {
                int n = r.ReadInt32(); var raw = new List<(string name, int layer, Vector3 at, Vector3[] v, int[] t)>();
                for (int i = 0; i < n; i++) { string name = Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32())); int layer = r.ReadInt32(); var at = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); var v = new Vector3[r.ReadInt32()]; for (int k = 0; k < v.Length; k++) v[k] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); var t = new int[r.ReadInt32()]; for (int k = 0; k < t.Length; k++) t[k] = r.ReadInt32(); if (t.Length >= 3) raw.Add((name, layer, at, v, t)); }
                GameObject Make(string name, int layer, Vector3 at, Vector3[] v, List<int> t) { var m = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; m.vertices = v; m.triangles = t.ToArray(); m.RecalculateBounds(); var g = new GameObject(name) { layer = layer }; g.transform.position = at; var mc = g.AddComponent<MeshCollider>(); mc.cookingOptions = MeshColliderCookingOptions.EnableMeshCleaning | MeshColliderCookingOptions.WeldColocatedVertices | MeshColliderCookingOptions.UseFastMidphase; mc.sharedMesh = m; return g; }
                foreach (var (name, layer, at, v, t) in raw)
                {
                    var keep = t.ToList();
                    if (wallsOut && layer == 8)
                    {
                        // (the flat triangles alone, as a floor to measure from)
                        Vector3 N(int k) => Vector3.Cross(v[t[k + 1]] - v[t[k]], v[t[k + 2]] - v[t[k]]).normalized; keep.Clear();
                        for (int k = 0; k + 2 < t.Length; k += 3) { var nn = N(k); if (Mathf.Abs(nn.y) < 0.35f) cut++; else { keep.Add(t[k]); keep.Add(t[k + 1]); keep.Add(t[k + 2]); } }
                    }
                    l.Add(Make(name, layer, at, v, keep));
                }
            }
            if (wallsOut) log.AppendLine($"    {cut} upright triangles taken out of the road's colliders"); return l;
        }

        IEnumerator Start()
        {
            Application.runInBackground = true; QualitySettings.vSyncCount = 0; Time.fixedDeltaTime = 1f / 60f; Time.captureDeltaTime = 1f / 60f; AudioListener.volume = 0f;
            var log = new StringBuilder(); string outFile = Env("PSX_TILECATCH_OUT"), dir = Env("PSX_CURBFLIP_TILES"); void Save() => File.WriteAllText(outFile, log.ToString());
            File.Delete(outFile + ".steps.txt"); File.Delete(outFile + ".pass.txt"); log.AppendLine("THE BURIED END OF A ROAD SLAB, scripts: " + Env("PSX_TILECATCH_WHAT")); log.AppendLine(CarCard.Head(Env("PSX_CURBFLIP_CARDS")));
            var cards = Directory.GetFiles(Env("PSX_CURBFLIP_CARDS"), "game_*.txt").OrderBy(f => f).Select(f => (name: Path.GetFileNameWithoutExtension(f).Substring(5), card: CarCard.Load(f).Where(s => !s.StartsWith("count.AIDriver")).Prepend("count.AIDriver=1").ToList())).ToArray();
            foreach (var c in cards) log.AppendLine($"  {c.name}: {CarCard.Value(c.card, "rb.mass")} kg, floor {CarCard.Value(c.card, "stands.floorOverRoad")} m over the road at rest");
            string only = Env("PSX_TILECATCH_ONLY"); var ways = new[] { "steady", "bouncing", "braking hard", "sunk on its springs", "swerving", "touched at the side", "hit from behind", "landing from 1 ft", "landing from 3 ft", "landing from 5 ft", "landing nose first", "nose down 6 deg", "sliding on its floor" }; int per = int.TryParse(Env("PSX_TILECATCH_N"), out int n0) ? n0 : 16; var kinds = Env("PSX_TILECATCH_KINDS") == "" ? new[] { "rival" } : Env("PSX_TILECATCH_KINDS").Split(','); var told = new HashSet<string>();
            foreach (string place in Env("PSX_TILECATCH_PLACES").Split(','))
                foreach (bool wallsOut in Env("PSX_TILECATCH_WALLSOUT") == "1" ? new[] { false, true } : new[] { false })
                {
                    log.AppendLine($"  {place}, {(wallsOut ? "WALLS TAKEN OUT" : "as it is")}"); var tiles = Load(Path.Combine(dir, place + ".bin"), wallsOut, log);
                    var line = File.ReadAllLines(Path.Combine(dir, place + ".txt")).Where(s => s.Length > 3 && s[0] != '#').Select(s => s.Split(' ').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray()).Select(a => new Vector3(a[0], a[1], a[2])).ToArray(); Vector3 spot = line[60], ahead = (line[62] - line[58]).normalized; Physics.SyncTransforms(); yield return null; yield return null;
                    {
                        // the upright faces across the lane near the place, as a car's nose would meet them
                        var seen = new List<string>(); foreach (float lat in new[] { -5f, -2.5f, 0f, 2.5f, 5f }) { Vector3 o = spot + Vector3.Cross(Vector3.up, ahead) * lat; if (!Physics.Raycast(o + Vector3.up * 2f, Vector3.down, out var h, 6f, Ground)) { seen.Add($"{F(lat)}: no road"); continue; } bool hit = Physics.Raycast(new Vector3(o.x, h.point.y - 0.05f, o.z) - ahead * 8f, ahead, out var w, 16f, 1 << 8); seen.Add($"{F(lat)} m: {(hit ? $"wall {F(Vector3.Dot(w.point - spot, ahead))} m past, n({F(w.normal.x, "0.00")},{F(w.normal.y, "0.00")},{F(w.normal.z, "0.00")})" : "none")}"); }
                        log.AppendLine("    5 cm under the asphalt, across the lanes: " + string.Join("; ", seen));
                    }
                    // the offsets from the lap line at which a car has nothing but road under both sides for the whole run
                    var free = new List<float>();
                    for (float lat = -14f; lat <= 14f; lat += 0.5f)
                    {
                        bool ok = true; for (int i = 20; i < line.Length - 12 && ok; i++) { Vector3 fwd = (line[i + 1] - line[i]).normalized, right = Vector3.Cross(Vector3.up, fwd).normalized; for (float o = -1.2f; o <= 1.2f && ok; o += 0.4f) ok = Physics.Raycast(line[i] + right * (lat + o) + Vector3.up * 1.5f, Vector3.down, out var h, 4f, Ground) && h.collider.gameObject.layer == 8; }
                        if (ok) free.Add(lat);
                    }
                    if (Env("PSX_TILECATCH_LATS") != "") free = Env("PSX_TILECATCH_LATS").Split(',').Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToList();   // (asked for: on the verge too)
                    log.AppendLine("    offsets from the lap line with road under the whole car all the way: " + string.Join(" ", free.Select(f => F(f)))); if (free.Count == 0) { Save(); continue; }
                    foreach (string kind in kinds) foreach (string way in ways)
                    {
                        bool rival = kind != "player";   // rival: as the game has it; swept: the same with the player's kind of collision; player: his car
                        if (only != "" && !only.Split(',').Contains(way)) continue; bool pair = way == "touched at the side" || way == "hit from behind"; Physics.IgnoreLayerCollision(2, 2, !pair);
                        var ears = new List<Ear>(); var all = new List<(BoxCollider b, int pairNo)>(); int no = 0;
                        foreach (float mph in (Env("PSX_TILECATCH_MPH") == "" ? new[] { 60f, 70f, 80f, 88f, 95f } : Env("PSX_TILECATCH_MPH").Split(',').Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToArray()))
                            for (int k = 0; k < per; k++)
                            {
                                float v = mph * Mph, side = Env("PSX_TILECATCH_LATS") != "" ? free[k % free.Count] : free[(k * 7 + 3) % free.Count], run = way.StartsWith("landing") ? v * (way.Contains("5 ft") ? 0.53f : way.Contains("3 ft") ? 0.40f : way.Contains("nose") ? 0.35f : 0.27f) + 2f - (k * 5 % 16) * v / 60f * 0.45f : way.StartsWith("sunk") ? v * 0.16f + 2f + (k % 8) * v / 60f / 8f : way.StartsWith("nose down") || way.StartsWith("sliding") ? v * 0.5f + 2f + k * v / 60f / per : 62f + k * v / 60f / per;
                                Ear One(float back, float lat, float speed, int carNo, int pairNo)
                                {
                                    int i = 60; float left = back; while (i > 1 && left > (line[i] - line[i - 1]).magnitude) { left -= (line[i] - line[i - 1]).magnitude; i--; } Vector3 fwd = (line[i] - line[i - 1]).normalized, right = Vector3.Cross(Vector3.up, fwd).normalized, at = line[i] - fwd * left + right * lat;
                                    if (!Physics.Raycast(at + Vector3.up * 1.5f, Vector3.down, out var h, 6f, Ground)) return null; at = h.point; Vector3 along = Vector3.ProjectOnPlane(fwd, h.normal).normalized; var rot = Quaternion.LookRotation(along, h.normal); var (cn, card) = cards[carNo % cards.Length]; if (!rival) card = card.Where(x => !x.StartsWith("count.AIDriver")).ToList();
                                    float over = 0.0f; Vector3 vel = along * speed;
                                    if (way == "bouncing") vel += Vector3.up * (((k * 5) % 7) / 7f * 2.4f - 1.2f); if (way == "sunk on its springs") vel += Vector3.down * 2.2f; if (way == "landing from 1 ft") { over = 0.3f; vel += Vector3.down * 0.5f; } if (way == "landing from 3 ft") { over = 0.9f; vel += Vector3.down * 1f; } if (way == "landing from 5 ft") { over = 1.5f; vel += Vector3.down * 1f; } if (way == "landing nose first") { over = 0.35f; rot *= Quaternion.Euler(9f, 0f, 0f); vel += Vector3.down * 1.5f; } if (way == "nose down 6 deg") { rot *= Quaternion.Euler(6f, 0f, 0f); over = 0.1f; }
                                    var go = CarCard.Build("car", card, at + h.normal * over, rot, null); string twice = CarCard.Doubled(go); if (twice != null) throw new System.InvalidOperationException("not the game's car: " + twice);
                                    var box = go.GetComponent<BoxCollider>(); var c = go.GetComponent<CarController>(); if (way == "sliding on its floor") { typeof(CarController).GetField("suspensionMask", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(c, 0); go.transform.position = at + h.normal * (0.01f - box.center.y + box.size.y * 0.5f); go.GetComponent<Rigidbody>().position = go.transform.position; }
                                    c.SetRolling(speed); var rb = go.GetComponent<Rigidbody>(); rb.linearVelocity = vel; if (kind == "swept") rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic; if (told.Add(kind)) log.AppendLine($"    {kind}: collision mode {rb.collisionDetectionMode}, contact offset {F(box.contactOffset * 1000f)} mm, depenetration at most {F(rb.maxDepenetrationVelocity)} m/s, step {F(Time.fixedDeltaTime * 1000f)} ms, ghost filter on the box {box.hasModifiableContacts}"); var e = go.AddComponent<Ear>(); e.rb = rb; e.car = c; e.box = box; e.resp = go.GetComponent<CollisionResponder>(); e.place = spot; e.dir = ahead; e.line = line; e.mph = mph; e.side = lat; e.card = cn; ears.Add(e); all.Add((box, pairNo)); return e;
                                }
                                var a = One(run, side, v, k, ++no); if (a == null) continue;
                                if (way == "braking hard") a.hands = (e, past) => { if (past > -v * 0.45f) { e.car.throttleInput = 0f; e.car.brakeInput = 1f; } };
                                if (way == "swerving") a.hands = (e, past) => { if (past > -v * 0.6f && past < 4f) e.car.steerInput = Mathf.Sin((past / v + 0.6f) * 9f) * ((k & 1) == 0 ? 0.6f : -0.6f); };
                                if (pair)
                                {
                                    Ear b = way == "hit from behind" ? One(run + 6.2f, side, v + 7f, k + 1, no) : One(run, side + 2.0f, v, k + 1, no);
                                    if (b != null && way == "hit from behind") { b.mph = mph + 16f; b.hands = (e, past) => e.car.throttleInput = 1f; } if (b != null && way != "hit from behind") b.hands = (e, past) => { if (past > -v * 0.7f && past < 2f) e.rb.AddForce(-e.transform.right * 9f, ForceMode.Acceleration); };
                                }
                            }
                        if (pair) for (int x = 0; x < all.Count; x++) for (int y = x + 1; y < all.Count; y++) if (all[x].pairNo != all[y].pairNo) Physics.IgnoreCollision(all[x].b, all[y].b, true);
                        Physics.SyncTransforms(); for (int s = 0; s < 260 && ears.Any(e => e.Past < 12f && e.rb.linearVelocity.magnitude > 3f); s++) { yield return new WaitForFixedUpdate(); foreach (var e in ears) if (e.gameObject.activeSelf && e.Past > 14f) e.gameObject.SetActive(false); }
                        foreach (var g in ears.GroupBy(e => Mathf.Round(e.mph) > 96f ? e.mph - 16f : e.mph).OrderBy(g => g.Key))
                        {
                            var s = g.ToList(); var hit = s.Where(e => e.pushed > 0).ToList(); var w = s.OrderByDescending(e => e.push).First(); var no0 = s.FirstOrDefault(e => e.unpushed > 0);
                            log.AppendLine($"    {(kind == "rival" ? way : kind + " " + way),-21} {g.Key,3:0} mph  passes {s.Count(e => e.crossed),3} of {s.Count,3}  floor on the road {s.Count(e => e.road > 0),3}  CAUGHT with push {hit.Count,3}, without {s.Count(e => e.unpushed > 0 && e.pushed == 0),3}  lost at most {F(s.Max(e => e.lost) / Mph),5} mph a step  (shoved back by Roads or Ground {s.Count(e => e.shoved > 0)}, with a gap still open {s.Count(e => e.shovedFar > 0)}) (against the verge {s.Count(e => e.ground > 0)})  retired {s.Count(e => e.resp.WorstHit >= 17f),3}, worst counted {F(s.Max(e => e.resp.WorstHit)),4} m/s  air under the floor at the place: least {F(s.Min(e => e.lowHere) * 100f)} cm, median {F(Med(s.Select(e => e.lowHere)) * 100f)}{(s.Any(e => e.noGround) ? "  (over no ground: " + s.Count(e => e.noGround) + ")" : "")}");
                            foreach (var e in s.Where(e => e.shoved > 0).Take(way == "sliding on its floor" ? 0 : 3)) File.AppendAllText(outFile + ".steps.txt", $"\n{place}, {kind}, {way}, {F(e.mph, "0")} mph, {e.card}, {F(e.side)} m from the lap line, SHOVED BACK{e.Trail}\n"); if (way == "steady" && g.Key > 87f) foreach (var e in s.Where(e => e.shoved == 0).Take(5)) File.AppendAllText(outFile + ".pass.txt", $"\n{place}, {kind}, {way}, {F(e.mph, "0")} mph, {e.card}, {F(e.side)} m from the lap line, PASSED{e.Trail}\n");
                            if (hit.Count > 0) log.AppendLine($"        hardest, {w.card}, {F(w.side)} m from the lap line: {w.worst}"); else if (no0 != null) log.AppendLine($"        without push, {no0.card}, {F(no0.side)} m from the lap line: {no0.worst}");
                        }
                        foreach (var e in ears) Destroy(e.gameObject); Save(); yield return null; yield return null;
                    }
                    foreach (var t in tiles) Destroy(t); yield return null; Save();
                }
            log.AppendLine("done"); Save(); EditorApplication.Exit(0);
        }
    }
}
