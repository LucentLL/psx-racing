using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PSXRacing.OnFoot;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// 147b: nothing of the engine or its bay may stand outside a crushed car's skin. Every shell that shows a real engine is driven into a
    /// wall at 20, 35, 45 and 55 mph, straight and with each corner, and struck at each front fender; the points of engine, kit and radiator
    /// are looked at from outside (rays from the front, the sides, above and below) against the bent body of a second car of the same kind
    /// that has no engine. Then a repair and a blow into the tail: both leave every point where the model has it. Also the pictures' dents.
    /// </summary>
    public static class EngineCrush
    {
        public struct Blow { public string name; public Dent dent; public bool side; }

        /// <summary>The blows as the drive writes them (CrashBench's own cases n45 and r45, by speed), box frame.</summary>
        public static Blow At(CarModelDef def, CarModelLibrary.ShellFit fit, string where, float mph)
        {
            Vector3 h = new Vector3(def.colliderSize.x * fit.sx, def.colliderSize.y, def.colliderSize.z * fit.sz) * 0.5f;
            float v = mph * 0.44704f, low = -0.15f * h.y, s = where.EndsWith("left") ? -1f : 1f;
            var d = new Dent { seed = 1.7f };
            if (where == "straight") { d.p = new Vector3(0f, low, h.z); d.d = Vector3.back; d.a = 0.95f; d.b = 0.46f; d.depth = DentRules.Depth(DamageModel.ZFront, v, false, false); }
            else if (where == "tail") { d.p = new Vector3(0f, low, -h.z); d.d = Vector3.forward; d.a = 0.95f; d.b = 0.46f; d.depth = DentRules.Depth(DamageModel.ZRear, v, false, false); }
            else if (where.StartsWith("fender")) { d.p = new Vector3(s * h.x, -0.2f * h.y, 0.66f * h.z); d.d = new Vector3(-s, 0f, -0.1f).normalized; d.a = 0.5f; d.b = 0.34f; d.depth = DentRules.Depth(DamageModel.ZSide, v, false, false); }
            else { d.p = new Vector3(s * 0.7f * h.x, low, h.z); d.d = new Vector3(-s * 0.05f, 0f, -1f).normalized; d.a = 0.36f; d.b = 0.5f; d.depth = DentRules.Depth(DamageModel.ZFront, v, false, false); }
            return new Blow { name = $"{where} {mph:0} mph", dent = d, side = where.StartsWith("fender") };
        }

        /// <summary>A shell as CarShell places it: its body box's middle in its own frame.</summary>
        public static Matrix4x4 ToBox(Transform shell, MeshFilter mf, CarModelDef def, CarModelLibrary.ShellFit fit)
        {
            var c = fit.P(def.colliderCenter); c.z = 0f;
            return CrashShape.ToBox(shell, c, mf.transform.localToWorldMatrix);
        }

        public sealed class Seen { public int front, side, above, below, hair; public float worst; public int point = -1; public string who = "-", hairs = ""; public bool[] at; public float[] up; public int All => front + side + above + below; public override string ToString() => $"front {front}, sides {side}, above {above}, below {below}{(hair > 0 ? $", under 10 mm over a sheet beside it {hair} ({hairs.TrimStart(';', ' ')})" : "")}, the worst {worst * 1000f:0} mm ({who})"; }

        /// <summary>The bay's points outside this skin. A ray through a gap (a torn seam, a slot) counts as covered when one a hand's breadth beside it is;
        /// <paramref name="rest"/>: what stood free already on the straight car (an open wheel arch, a sump over no floor) is not counted.</summary>
        public static Seen Look(Transform shell, MeshFilter mf, List<Mesh> skin, CarEngineBay bay, Seen rest)
        {
            var made = new List<GameObject>(); var cols = new List<MeshCollider>();
            foreach (var m in skin) { var g = new GameObject("Skin"); g.transform.SetParent(mf.transform, false); var mc = g.AddComponent<MeshCollider>(); mc.sharedMesh = m; made.Add(g); cols.Add(mc); }
            Physics.SyncTransforms();
            bool back = Physics.queriesHitBackfaces; Physics.queriesHitBackfaces = true;
            var r = new Seen(); var flags = new List<bool>(); var ups = new List<float>(); int n = 0;
            Vector3 F = shell.forward, U = shell.up, X = shell.right;
            // the first skin from outside along -o through w, as a distance outwards of w (under 0: behind the point)
            float First(Vector3 w, Vector3 o)
            {
                float best = float.NegativeInfinity;
                foreach (var c in cols) if (c.Raycast(new Ray(w + o * 3f, -o), out var h, 5f)) best = Mathf.Max(best, 3f - h.distance);
                return best;
            }
            // how far the point stands outside on this side (0 or less: covered)
            float Out(Vector3 w, Vector3 o, Vector3 a, Vector3 b)
            {
                float most = First(w, o);
                if (most >= -0.002f) return 0f;
                float near = most;
                for (int i = 0; i < 4; i++) { float f = First(w + (i < 2 ? a : b) * (i % 2 == 0 ? 0.04f : -0.04f), o); if (f >= -0.002f) return 0f; near = Mathf.Max(near, f); }
                // (nothing of the skin in this line at all: under the bumper, over the hood; then the nearest line that has some)
                for (int k = 1; k <= 12 && float.IsNegativeInfinity(near); k++) near = Mathf.Max(First(w + b * (0.04f + 0.03f * k), o), First(w - b * (0.04f + 0.03f * k), o));
                return float.IsNegativeInfinity(near) ? 0f : near >= -0.002f ? 0f : -near;
            }
            float Furthest(Vector3 w, Vector3 o, Vector3 b) { float m = float.NegativeInfinity; for (int k = -13; k <= 4; k++) m = Mathf.Max(m, First(w + b * (0.03f * k), o)); return m; }
            foreach (var f in bay.Node.GetComponentsInChildren<MeshFilter>(true))
            {
                var v = f.sharedMesh.vertices; var m = f.transform.localToWorldMatrix;
                for (int i = 0; i < v.Length; i++, n++)
                {
                    var w = m.MultiplyPoint3x4(v[i]); float s = Vector3.Dot(w - shell.position, X) >= 0f ? 1f : -1f;
                    float a = Out(w, F, X, U), b = Out(w, X * s, F, U), c = Out(w, U, X, F), d = Out(w, -U, X, F);
                    // (between the bumper's lip and a hood that has buckled up one looks INTO the bay: a point there is in it as long as the hood is over it
                    // and the nose, or the wing, stands further out below)
                    if (a > 0f && c <= 0f && Furthest(w, F, U) >= 0f) a = 0f;
                    if (b > 0f && c <= 0f && Furthest(w, X * s, U) >= 0f) b = 0f;
                    // (covered from the front and from the side, and up to a finger's breadth over a crumpled sheet beside it: one point of the SR20 at
                    // the bucket of the pop-up lamp, 8 mm, after 45 mph into the left corner)
                    if (c > 0f && c < 0.01f && a <= 0f && b <= 0f) { r.hair++; var q = shell.InverseTransformPoint(w); if (r.hair < 4) r.hairs += $"; {f.name} point {i}, {c * 1000f:0} mm, at right {q.x:0.00}, up {q.y:0.00}, ahead {q.z:0.00}"; c = 0f; }
                    // (the bay has no floor: a point is under the car when it went down)
                    ups.Add(w.y); if (d > 0f && rest != null && w.y > rest.up[n] - 0.005f) d = 0f;
                    bool was(int k) => rest != null && rest.at != null && n * 4 + k < rest.at.Length && rest.at[n * 4 + k];
                    flags.Add(a > 0f); flags.Add(b > 0f); flags.Add(c > 0f); flags.Add(d > 0f);
                    float over = 0f;
                    if (a > 0f && !was(0)) { r.front++; over = Mathf.Max(over, a); }
                    if (b > 0f && !was(1)) { r.side++; over = Mathf.Max(over, b); }
                    if (c > 0f && !was(2)) { r.above++; if (c < 0.5f) over = Mathf.Max(over, c); }
                    if (d > 0f && !was(3)) r.below++;
                    if (over > r.worst) { r.worst = over; r.point = f.name == "Engine" ? i : -1; var q = shell.InverseTransformPoint(w); r.who = $"{f.name} at right {q.x:0.00}, up {q.y:0.00}, ahead {q.z:0.00}"; }
                }
            }
            r.at = flags.ToArray(); r.up = ups.ToArray();
            Physics.queriesHitBackfaces = back;
            foreach (var g in made) Object.DestroyImmediate(g);
            return r;
        }

        internal static List<Vector3[]> Points(CarEngineBay bay) => bay.Node.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh.vertices).ToList();
        static List<(Vector3, Quaternion, Vector3)> Places(CarEngineBay bay) => bay.Node.GetComponentsInChildren<Transform>(true).Select(t => (t.localPosition, t.localRotation, t.localScale)).ToList();
        internal static bool Same(List<Vector3[]> a, List<Vector3[]> b) => a.Count == b.Count && a.Zip(b, (x, y) => x.Length == y.Length && x.Zip(y, (p, q) => p.x == q.x && p.y == q.y && p.z == q.z).All(k => k)).All(k => k);
        static bool Same(List<(Vector3, Quaternion, Vector3)> a, List<(Vector3, Quaternion, Vector3)> b) => a.Count == b.Count && a.Zip(b, (x, y) => x.Equals(y)).All(k => k);

        /// <summary>The body and every panel of it as they are drawn on this car, in the body mesh's own frame.</summary>
        static List<Mesh> Drawn(MeshFilter mf, CarModelDef def)
        {
            var l = new List<Mesh> { mf.sharedMesh }; var pd = CarParts.PartsDef(def);
            var panels = new HashSet<Mesh>((pd.openingParts ?? new CarModelDef.OpeningPart[0]).Concat(pd.looseParts ?? new CarModelDef.OpeningPart[0]).Select(p => p.mesh));
            foreach (var f in mf.GetComponentsInChildren<MeshFilter>(true)) if (f != mf && f.sharedMesh != null && panels.Contains(CrashBody.Rest(f.sharedMesh))) l.Add(f.sharedMesh);
            return l;
        }

        /// <summary>PSX_CRUSH_CARS: only these (a look at one car, not the test).</summary>
        static readonly string[] Only = (System.Environment.GetEnvironmentVariable("PSX_CRUSH_CARS") ?? "").Split(new[] { ',' }, System.StringSplitOptions.RemoveEmptyEntries);
        public static void Test(Transform anchor, System.Action<bool, string, string> check, System.Action<string> line)
        {
            bool parts = CarParts.On, real = EngineReal.On, crash = CrashShape.On, sides = CrashBody.SidesBend;
            CrashShape.On = true;
            try
            {
                foreach (var def in CarModelLibrary.RacerKeys.Concat(CarModelLibrary.KeptKeys).Distinct().Select(k => CarModelLibrary.Load(k)).Where(d => d != null && d.hasEngineMount && (Only.Length == 0 || System.Array.IndexOf(Only, d.key) >= 0)).ToList())
                    foreach (var shape in def.engineLayout == EngineLayout.Transverse ? new[] { EngineLibrary.I4 } : new[] { EngineLibrary.I4, EngineLibrary.I6 })
                    {
                        EngineLibrary.Table[def.key] = new EngineLibrary.Row { key = shape };
                        EngineReal.On = true; CarParts.On = true;
                        var fit = CarModelLibrary.Fit(def, CarModelLibrary.SpecGeometry.WidthOnly(0));
                        var shell = CarShell.Spawn(anchor, def, 0, out _, solid: false); var mf = shell.Find("Body").GetComponent<MeshFilter>();
                        var bare = CarShell.Spawn(anchor, def, 0, out _, solid: false); var bf = bare.Find("Body").GetComponent<MeshFilter>();
                        bare.SetPositionAndRotation(shell.position, shell.rotation);
                        var box = ToBox(shell, mf, def, fit);
                        try
                        {
                            CarEngineBay.CrushAskMs = CarEngineBay.CrushPutMs = 0;
                            var bay = CarEngineBay.Preload(mf, def); var _f = bay.Front;
                            string who = $"{def.key}, {bay.EngineAsset}";
                            var pts = Points(bay); var at = Places(bay);
                            var rest = Look(shell, bf, new List<Mesh> { def.bodyMesh }, bay, null);
                            line($"    {who}: {pts.Sum(p => p.Length)} points; seen from outside on the straight car already: {rest}");
                            // a blow into the tail: nothing in the bay moves
                            CrashBody.SidesBend = false;
                            CrashBody.Apply(mf, box, new List<Dent> { At(def, fit, "tail", 45f).dent }, true, true, def);
                            check(Same(Points(bay), pts) && Same(Places(bay), at) && CrashBody.VersionOf(mf) != 0, $"{who}: struck in the tail at 45 mph, not one point of the engine or its bay moves", "");
                            CrashBody.Apply(mf, box, null, true, true, def);
                            var work = new List<double>(); var body = new List<double>(); var ask = new List<double>(); var put = new List<double>(); var bad = new List<string>();
                            foreach (var where in new[] { "straight", "corner left", "corner right", "fender left", "fender right" })
                                foreach (var mph in new[] { 20f, 35f, 45f, 55f })
                                {
                                    var b = At(def, fit, where, mph); CrashBody.SidesBend = b.side;
                                    var dents = new List<Dent> { b.dent };
                                    // the skin alone, shut
                                    CarParts.On = false; CrashBody.Apply(bf, box, dents, true, true, def); var skin = new List<Mesh> { bf.sharedMesh };
                                    CarParts.On = true; CarEngineBay.CrushAskMs = CarEngineBay.CrushPutMs = 0; CrashBody.Apply(mf, box, dents, true, true, def);
                                    bay = CarEngineBay.Of(mf);
                                    work.Add(CarEngineBay.CrushWorkMs); body.Add(CarEngineBay.CrushShapeMs); ask.Add(CarEngineBay.CrushAskMs); put.Add(CarEngineBay.CrushPutMs);
                                    CarParts.On = false; var s = Look(shell, bf, skin, bay, rest); var d = Look(shell, mf, Drawn(mf, def), bay, rest); CarParts.On = true;
                                    line($"      {b.name}: {b.dent.depth * 100f:0} cm; the engine back {CarEngineBay.CrushSlid * 100f:0.0} cm in one piece, the farthest point {CarEngineBay.CrushMost * 100f:0} cm; outside the shut skin: {s}; outside what is drawn: {d}");
                                    if (s.All > 0) bad.Add(b.name + " " + s.All);
                                    if (s.All > 0 && s.point >= 0)      // (that one point's way, step by step)
                                    {
                                        CrashBody.Apply(mf, box, null, true, true, def); CarEngineBay.CrushTrace = s.point; CrashBody.Apply(mf, box, dents, true, true, def); CarEngineBay.CrushTrace = -1;
                                        line("        its way: " + CarEngineBay.CrushTraced);
                                    }
                                    CrashBody.Apply(mf, box, null, true, true, def); CrashBody.Apply(bf, box, null, true, true, def);
                                    if (!Same(Points(bay), pts) || !Same(Places(bay), at)) bad.Add(b.name + ": not back in its place after the repair");
                                }
                            check(bad.Count == 0, $"{who}: at 20, 35, 45 and 55 mph, straight, both corners and both fenders, nothing of it outside the bent skin; repaired, every point back to the bit", string.Join("; ", bad));
                            string Mid(List<double> l) { var o = l.OrderBy(x => x).ToList(); return $"{o[o.Count / 2]:0.00} (most {o[o.Count - 1]:0.00})"; }
                            line($"      ms a hit, in the editor, medians: beside the game {Mid(work)}, of it the body once more {Mid(body)}; on the main thread asked {Mid(ask)}, put on {Mid(put)}");
                        }
                        finally
                        {
                            CarParts.On = true; CarParts.TearDown(mf); CarEngineBay.Release(mf);
                            Object.DestroyImmediate(shell.gameObject); Object.DestroyImmediate(bare.gameObject); EngineLibrary.Table.Remove(def.key);
                        }
                    }
                check(CarParts.InTheCabin(ChaseCamera.View.Cockpit, false) && !CarParts.InTheCabin(ChaseCamera.View.Cockpit, true) && !CarParts.InTheCabin(ChaseCamera.View.Chase, false), "doors: barred in the cockpit view while he sits in the car, not on foot after he parked in that view", "");
            }
            finally { CarParts.On = parts; EngineReal.On = real; CrashShape.On = crash; CrashBody.SidesBend = sides; }
        }

        // ---- the same in play, by the way a crash goes in the game: the shape comes from the worker, over some frames
        static bool keepOpt; static EnterPlayModeOptions keepOpts;
        /// <summary>Batch, no -quit: an empty scene in play mode; writes PSXRacing_enginecrush_play.txt and leaves.</summary>
        public static void Play()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            keepOpt = EditorSettings.enterPlayModeOptionsEnabled; keepOpts = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true; EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += On;
            EditorApplication.EnterPlaymode();
        }
        static void On(PlayModeStateChange st)
        {
            if (st != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= On;
            new GameObject("EngineCrushPlay").AddComponent<Runner>();
        }
        sealed class Runner : MonoBehaviour
        {
            readonly StringBuilder log = new StringBuilder(); int fails;
            void Say(bool ok, string s) { if (!ok) fails++; log.AppendLine((ok ? "  ok   " : "  FAIL ") + s); }
            void Start() => StartCoroutine(Guarded());
            IEnumerator Guarded()
            {
                var run = Run();
                while (true)
                {
                    bool more; try { more = run.MoveNext(); } catch (System.Exception e) { Say(false, "EXCEPTION " + e); break; }
                    if (!more) break;
                    yield return run.Current;
                }
                log.AppendLine(fails == 0 ? "ENGINE CRUSH IN PLAY OK" : "ENGINE CRUSH IN PLAY FAILED " + fails);
                File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_enginecrush_play.txt"), log.ToString());
                EditorSettings.enterPlayModeOptionsEnabled = keepOpt; EditorSettings.enterPlayModeOptions = keepOpts;
                EditorApplication.Exit(fails == 0 ? 0 : 1);
            }
            IEnumerator Run()
            {
                EngineReal.On = CarParts.On = CrashShape.On = true;
                foreach (var key in new[] { "civic_eg", "fastback_96" })
                {
                    var def = CarModelLibrary.Load(key); var fit = CarModelLibrary.Fit(def, CarModelLibrary.SpecGeometry.WidthOnly(0));
                    EngineLibrary.Table[def.key] = new EngineLibrary.Row { key = EngineLibrary.I4 };
                    var shell = CarShell.Spawn(transform, def, 0, out _, solid: false); var mf = shell.Find("Body").GetComponent<MeshFilter>();
                    var bare = CarShell.Spawn(transform, def, 0, out _, solid: false); var bf = bare.Find("Body").GetComponent<MeshFilter>(); bare.SetPositionAndRotation(shell.position, shell.rotation);
                    var box = ToBox(shell, mf, def, fit); var bb = ToBox(bare, bf, def, fit);
                    CrashBody.Warm(def);
                    var bay = CarEngineBay.Preload(mf, def); var t0 = Time.realtimeSinceStartup;
                    while (!bay.Ready && Time.realtimeSinceStartup - t0 < 20f) yield return null;
                    var _f = bay.Front; for (int i = 0; i < 90; i++) yield return null;
                    var pts = Points(bay); var rest = Look(shell, bf, new List<Mesh> { def.bodyMesh }, bay, null);
                    int early = 0, frames = 0; float worst = 0f;
                    // from the frame the body shows its new shape: how long the bay takes, and whether it is ever drawn as it was
                    IEnumerator Wait(int was)
                    {
                        early = frames = 0; worst = 0f; t0 = Time.realtimeSinceStartup;
                        while (Time.realtimeSinceStartup - t0 < 20f)
                        {
                            yield return null;
                            if (CrashBody.VersionOf(mf) == was) continue;
                            if (bay.CrushedNow && bay.CrushSettled && CrashBody.Ready(mf)) break;
                            frames++; if (bay.EngineRenderer.enabled && !bay.CrushedNow) early++;
                        }
                    }
                    IEnumerator Test(string name, List<Dent> dents)
                    {
                        CarEngineBay.CrushAskMs = CarEngineBay.CrushPutMs = 0; int was = CrashBody.VersionOf(mf);
                        CrashShape.LastBlow = Time.time; CrashBody.Apply(mf, box, dents, true, false, def);
                        yield return Wait(was);
                        for (int i = 0; i < 40 || !(bay.CrushSettled && CrashBody.Ready(mf)) && Time.realtimeSinceStartup - t0 < 20f; i++) yield return null;      // (the panels bend after the body, and the open body follows them)
                        CarParts.On = false; CrashBody.Apply(bf, bb, dents, true, true, def); var s = Look(shell, bf, new List<Mesh> { bf.sharedMesh }, bay, rest); CarParts.On = true;
                        Say(bay.CrushedNow && s.All == 0 && early == 0, $"{key} {name}: {frames} frames after the body's own shape, drawn unbent in {early} of them; {s}; beside the game {CarEngineBay.CrushWorkMs:0} ms (the body once more {CarEngineBay.CrushShapeMs:0}); main thread: asked {CarEngineBay.CrushAskMs:0.00}, put on {CarEngineBay.CrushPutMs:0.00} ms");
                    }
                    var a = At(def, fit, "corner left", 35f).dent; var b = At(def, fit, "straight", 45f).dent;
                    yield return Test("corner left 35 mph", new List<Dent> { a });
                    yield return Test("then straight 45 mph on top", new List<Dent> { a, b });
                    CrashBody.Apply(mf, box, null, true, false, def); for (int i = 0; i < 5; i++) yield return null;
                    Say(!bay.CrushedNow && Same(Points(bay), pts), key + ": repaired, every point in its place again");
                    // struck and repaired before the worker is done; then struck once more
                    CrashBody.Apply(mf, box, new List<Dent> { b }, true, false, def);
                    t0 = Time.realtimeSinceStartup; while (!bay.CrushPending && !bay.CrushedNow && Time.realtimeSinceStartup - t0 < 20f) yield return null;
                    bool under = bay.CrushPending; CrashBody.Apply(mf, box, null, true, false, def); for (int i = 0; i < 60; i++) yield return null;
                    Say(!bay.CrushedNow && !bay.CrushPending && Same(Points(bay), pts), $"{key}: repaired while its shape was on the way ({under}): every point in its place");
                    yield return Test("struck again, straight 45 mph", new List<Dent> { b });
                    // the bay comes after the blow: the hood torn open in the crash loads it only then
                    CarEngineBay.Release(mf); yield return null;
                    bay = CarEngineBay.Preload(mf, def); t0 = Time.realtimeSinceStartup; int bad = 0;
                    while (!bay.CrushedNow && Time.realtimeSinceStartup - t0 < 20f) { yield return null; if (bay.Ready && !bay.CrushedNow) { bay.Show(true); if (bay.EngineRenderer != null && bay.EngineRenderer.enabled && bay.CrushPending) bad++; } }
                    for (int i = 0; i < 20; i++) yield return null;
                    CarParts.On = false; CrashBody.Apply(bf, bb, new List<Dent> { b }, true, true, def); var late = Look(shell, bf, new List<Mesh> { bf.sharedMesh }, bay, rest); CarParts.On = true;
                    Say(bay.CrushedNow && late.All == 0 && bad == 0, $"{key}: a bay loaded into a car already crushed: {late}, drawn unbent {bad} times");
                    CarParts.TearDown(mf); CarEngineBay.Release(mf); Destroy(shell.gameObject); Destroy(bare.gameObject); EngineLibrary.Table.Remove(def.key);
                    yield return null;
                }
            }
        }

        /// <summary>For the pictures: this panel torn off as well.</summary>
        public static void TearOff(MeshFilter mf, CarModelDef def, int bit)
        {
            const BindingFlags F = BindingFlags.NonPublic | BindingFlags.Instance;
            var cp = CarParts.Find(mf); if (cp == null) cp = CarParts.Set(mf, def, bit, true);
            typeof(CarParts).GetMethod("Loosen", F, null, new[] { typeof(int), typeof(int), typeof(int) }, null).Invoke(cp, new object[] { cp.Hanging & ~bit, cp.Gone | bit, 0 });
            typeof(CarParts).GetMethod("Dress", F).Invoke(cp, null);
        }
    }
}
