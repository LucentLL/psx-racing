using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// CURBS AND FLIPS, THE CITY'S TILE SEAMS (physics-1225, "r4 tiles"). Where a freeway passes from one 256 m tile to the
    /// next, two road meshes end against each other; under 122 of I-277's 193 lane crossings an upright face stands buried a
    /// millimetre under the asphalt, facing the car. Does a car feel it? The real tiles' own colliders (PSX_CURBFLIP_TILES: a
    /// folder with seam_plain, seam_wall and control, .bin and .txt), one lane, 20 passes a row: on its wheels, pressed down on
    /// its springs with 200 kg more, landing on the seam, and sliding on its floor. Beside them a bridge's open end, which
    /// must stay a hit.
    /// </summary>
    public partial class CurbFlipRunner
    {
        static readonly System.Reflection.FieldInfo WheelMask = typeof(CarController).GetField("suspensionMask", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        class TileProbe : MonoBehaviour
        {
            public Rigidbody rb; public CurbFlipProbe p; public Vector3 place, dir; public bool on; public float ahead = 1e9f; public int touches, facing; public float push, lost, lostAt; public string worst = ""; Vector3 was; bool has; public bool crossed, ground;
            void OnCollisionEnter(Collision c) { Look(c); } void OnCollisionStay(Collision c) { Look(c); }
            void Look(Collision c)
            {
                if (!on || (c.collider.gameObject.layer != 8 && c.collider.gameObject.layer != 0)) return;
                for (int i = 0; i < c.contactCount; i++)
                {
                    var k = c.GetContact(i); if (k.impulse.sqrMagnitude < 1e-6f) continue; touches++;
                    if (Vector3.Dot(k.normal, dir) > -0.35f) continue; facing++; float m = k.impulse.magnitude / rb.mass; if (m <= push) continue; push = m;
                    float depth = Physics.Raycast(k.point + Vector3.up * 1.2f, Vector3.down, out var h, 3f, (1 << 8) | (1 << 0)) ? h.point.y - k.point.y : float.NaN;
                    worst = $"by {c.collider.name}, n{k.normal.ToString("0.00")}, {(depth * 1000f).ToString("0.0", CultureInfo.InvariantCulture)} mm under the road, {Vector3.Dot(k.point - place, dir).ToString("0.0", CultureInfo.InvariantCulture)} m past the place, push {m.ToString("0.0", CultureInfo.InvariantCulture)} m/s";
                }
            }
            void FixedUpdate()
            {
                Vector3 v = rb.linearVelocity; v.y = 0f; float past = Vector3.Dot(rb.position - place, dir); if (on) crossed |= past > 2.5f;
                if (on && has) { float d = was.magnitude - v.magnitude; if (d > lost) { lost = d; lostAt = past; } }
                was = v; has = true;
            }
        }

        static List<GameObject> LoadTiles(string file)
        {
            var l = new List<GameObject>();
            using (var r = new BinaryReader(File.OpenRead(file)))
            {
                int n = r.ReadInt32();
                for (int i = 0; i < n; i++)
                {
                    string name = System.Text.Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32())); int layer = r.ReadInt32(); var at = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    var v = new Vector3[r.ReadInt32()]; for (int k = 0; k < v.Length; k++) v[k] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    var t = new int[r.ReadInt32()]; for (int k = 0; k < t.Length; k++) t[k] = r.ReadInt32(); if (t.Length < 3) continue;
                    var m = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; m.vertices = v; m.triangles = t; m.RecalculateBounds();
                    var g = new GameObject(name) { layer = layer }; g.transform.position = at; var mc = g.AddComponent<MeshCollider>();
                    mc.cookingOptions = MeshColliderCookingOptions.EnableMeshCleaning | MeshColliderCookingOptions.WeldColocatedVertices | MeshColliderCookingOptions.UseFastMidphase; mc.sharedMesh = m; l.Add(g);   // (as CityMeshes.CookOptions)
                }
            }
            return l;
        }

        IEnumerator R4Tiles()
        {
            string dir = System.Environment.GetEnvironmentVariable("PSX_CURBFLIP_TILES"), row = System.Environment.GetEnvironmentVariable("PSX_CURBFLIP_ROW") ?? "", armList = System.Environment.GetEnvironmentVariable("PSX_CURBFLIP_ARMS");
            var arms = string.IsNullOrEmpty(armList) ? new[] { "OLD", "NEW" } : armList.Split(','); int ground = (1 << 0) | (1 << 8); const int N = 20; Physics.IgnoreLayerCollision(2, 2, true);
            float G(Vector3 p) => Physics.Raycast(p + Vector3.up * 1.5f, Vector3.down, out var h, 60f, ground) ? h.point.y : p.y - 0.3f;
            if (!string.IsNullOrEmpty(dir))
                foreach (var place in new[] { "seam_plain", "seam_wall", "control" }.Where(p => row == "" || row.Split(',').Contains(p)))
                {
                    var tiles = LoadTiles(Path.Combine(dir, place + ".bin")); var pts = File.ReadAllLines(Path.Combine(dir, place + ".txt")).Where(s => s.Length > 3 && s[0] != '#').Select(s => s.Split(' ').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray()).Select(a => new Vector3(a[0], a[1], a[2])).ToArray();
                    yield return null; yield return null; Vector3 spot = pts[60], ahead = (pts[62] - pts[58]).normalized, side = Vector3.Cross(Vector3.up, ahead).normalized;
                    L.AppendLine($"  {place} at ({F(spot.x)}, {F(spot.z)}): {tiles.Count} colliders, road {F(spot.y, "0.000")} m, looked down on {F(G(spot), "0.000")} m");
                    foreach (var (way, before) in new[] { ("on its wheels", 0.55f), ("pressed down, 200 kg more", 0.12f), ("landing on it", 0.14f), ("sliding on its floor", 1.2f) })
                        foreach (var arm in arms)
                        {
                            Arm(arm); var got = new List<(float mph, TileProbe t)>();
                            foreach (float mph in new[] { 70f, 100f, 130f })
                                for (int k = 0; k < N; k++)
                                {
                                    float v = mph * Mph, back = v * (before + (way == "on its wheels" || way.StartsWith("sliding") ? 0f : (k % 5 - 2) * 0.03f)) + 2.2f + k * v / 60f / N; int i = 60; float left = back; while (i > 0 && left > (pts[i] - pts[i - 1]).magnitude) { left -= (pts[i] - pts[i - 1]).magnitude; i--; }
                                    Vector3 fwd = i > 0 ? (pts[i] - pts[i - 1]).normalized : ahead, at = pts[i] - fwd * left + side * ((k % 5 - 2) * 0.25f); at.y = G(at); bool rival = (k & 1) != 0, floor = way.StartsWith("sliding");
                                    var pr = Car("tile", at, 0f, v, rival, (k & 2) == 0 ? 0.22f : 0.14f, G); var rot = Quaternion.LookRotation(fwd); float up = way == "landing on it" ? 1f : floor ? 0.01f - pr.box.center.y + pr.box.size.y * 0.5f : 0.03f;
                                    if (way.StartsWith("pressed")) pr.rb.mass += 200f; if (floor) WheelMask.SetValue(pr.car, 0);   // no wheel finds the road: the car lies on its floor (its stops threw it 1.3 ft up)
                                    pr.transform.SetPositionAndRotation(at + Vector3.up * up, rot); pr.rb.position = at + Vector3.up * up; pr.rb.rotation = rot; pr.rb.linearVelocity = fwd * v + Vector3.down * (way == "landing on it" ? 6.5f : way.StartsWith("pressed") ? 3f : 0f);
                                    var tp = pr.gameObject.AddComponent<TileProbe>(); tp.rb = pr.rb; tp.p = pr; tp.place = spot; tp.dir = ahead; tp.ground = Physics.Raycast(at + Vector3.up, Vector3.down, 3f, ground); tp.on = true; got.Add((mph, tp));
                                    jobs.Add(new Job { what = "", p = pr, mph = 0f, hold = 0.02f });
                                }
                            yield return Drive(before + 0.35f);
                            foreach (var g in got.GroupBy(x => x.mph))
                            {
                                var s = g.Select(x => x.t).ToList(); var w = s.OrderByDescending(x => x.push).First(); var l = s.OrderByDescending(x => x.lost).First();
                                L.AppendLine($"      {way,-26} {g.Key,3:0} mph {arm,-9} crossed {s.Count(x => x.crossed)} of {s.Count} (ground under all: {(s.All(x => x.ground) ? "yes" : "NO")})  floor touches the road in {s.Count(x => x.touches > 0),2}, a push against the travel in {s.Count(x => x.facing > 0),2}  most lost in a step {F(l.lost / Mph)} mph (at {F(l.lostAt)} m), over 22 mph {s.Count(x => x.lost > 10f)}  up {F(s.Max(x => x.p.peak) * Ft)} ft, off the ground {F(s.Max(x => x.p.airS), "0.00")} s, tilt {F(s.Max(x => x.p.tilt), "0")}  book {F(s.Max(x => x.p.BookDv))} m/s{(w.push > 0f ? "   hardest: " + w.worst : "")}");
                                if (arm == "NEW" && s.Count(x => x.lost > 10f) > 0) CurbFlipCheck.failures++;
                            }
                            foreach (var j in jobs) Destroy(j.p.gameObject); jobs.Clear(); made.Clear(); yield return null;
                        }
                    foreach (var t in tiles) Destroy(t); yield return null;
                    File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_curb_flip.txt"), L.ToString());
                }
            // what must stay a hit: the open end of a bridge or a slab standing on the road, on the road's own layer
            if (row == "" || row.Contains("end"))
                foreach (var arm in arms)
                {
                    Arm(arm);
                    foreach (float high in new[] { 0.3f, 1f })
                        foreach (float mph in new[] { 30f, 70f, 130f })
                        {
                            float X = laneX; laneX += 40f; float v = mph * Mph; Sheet("Roads", new[] { X - 10f, X, X + 10f }, -60f, 60f, 4f, (x, z) => 0f, 8, slide);
                            var slab = Block("Roads", new Vector3(X, high * 0.5f, 25f), new Vector3(12f, high, 30f), 0f); slab.layer = 8;
                            for (int k = 0; k < N; k++) jobs.Add(new Job { what = $"open end of a slab {F(high)} m high, {mph:0} mph", p = Car("end", new Vector3(X, 0f, 10f - 2.4f - v * (0.3f + k / 1200f)), 0f, v, (k & 1) != 0, (k & 2) == 0 ? 0.22f : 0.14f, q => 0f), mph = 0f, hold = 0.2f });
                        }
                    yield return Drive(1.4f);
                    foreach (var g in jobs.GroupBy(j => j.what)) { var s = g.Select(j => j.p).ToList(); L.AppendLine($"      {g.Key,-44} {arm,-9} lost in a step {F(Med(s.Select(p => p.dvMax)) / Mph, "0")} mph (least {F(s.Min(p => p.dvMax) / Mph, "0")}), book {F(s.Min(p => p.BookDv))} to {F(s.Max(p => p.BookDv))} m/s, up {F(s.Max(p => p.peak) * Ft)} ft, tilt {F(s.Max(p => p.tilt), "0")}, after {F(Med(s.Select(p => p.endV.magnitude)) / Mph, "0")} mph"); }
                    foreach (var g in made) if (g != null) Destroy(g); made.Clear(); jobs.Clear(); laneX = 0f; yield return null; yield return null;
                }
            Arm("NEW"); Physics.IgnoreLayerCollision(2, 2, false);
        }
    }
}
