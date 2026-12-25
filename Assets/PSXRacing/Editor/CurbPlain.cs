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
    /// A CURB, PLAIN (physics-1225). The game's own car (CarCard) over a 6 inch curb at 20 to 90 mph, square and at an angle,
    /// free, with its right wheels on the grass already, and with the throttle held: how high does it go? This check knows
    /// nothing of the physics branch, so the same file runs on the scripts of any release (PC142's, untouched, first).
    ///   Unity -batchmode -nographics -executeMethod PSXRacing.EditorTools.CurbPlain.Run     PSX_CURBPLAIN_OUT, PSX_CURBFLIP_CARDS
    /// </summary>
    public static class CurbPlain
    {
        public static void Run()
        { if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("PSX_CURBFLIP_CARDS"))) CarCard.Head(System.Environment.GetEnvironmentVariable("PSX_CURBFLIP_CARDS"));   // (throws, and the editor ends, when a card is refused)
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSettings.enterPlayModeOptionsEnabled = true; EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            new GameObject("runner").AddComponent<CurbPlainRunner>(); EditorApplication.EnterPlaymode();
        }
    }

    public class CurbPlainRunner : MonoBehaviour
    {
        class Ear : MonoBehaviour
        {
            public Rigidbody rb; public CarController car; public System.Func<Vector3, float> ground; public float peak, tilt, air, climb, stand = float.NaN, rise, push; public string by = "-"; public float byAt; float t;
            void OnCollisionEnter(Collision c) => Hear(c); void OnCollisionStay(Collision c) => Hear(c);
            void Hear(Collision c) { float m = c.impulse.y / rb.mass; if (Mathf.Abs(m) > push) { push = Mathf.Abs(m); byAt = t; var k = c.contactCount > 0 ? c.GetContact(0).normal : Vector3.zero; by = $"{c.collider.name} n({k.x:0.00},{k.y:0.00},{k.z:0.00})"; } }
            void FixedUpdate()
            {
                t += Time.fixedDeltaTime; if (t < 0.1f) return; float h = rb.position.y - ground(rb.position); peak = Mathf.Max(peak, h); tilt = Mathf.Max(tilt, Vector3.Angle(transform.up, Vector3.up)); climb = Mathf.Max(climb, rb.linearVelocity.y);
                if (car.anyWheelGrounded || float.IsNaN(stand)) stand = rb.position.y; else air += Time.fixedDeltaTime; rise = Mathf.Max(rise, rb.position.y - stand);
            }
        }
        static string F(float f, string s = "0.0") => f.ToString(s, CultureInfo.InvariantCulture);
        PhysicsMaterial Mat(float f, float b) => new PhysicsMaterial("m") { dynamicFriction = f, staticFriction = f, bounciness = b, frictionCombine = PhysicsMaterialCombine.Minimum, bounceCombine = PhysicsMaterialCombine.Minimum };
        void Sheet(string name, float[] xs, float[] ys, float len, float step, int layer, PhysicsMaterial pm)
        {
            var v = new List<Vector3>(); var t = new List<int>(); int nz = Mathf.RoundToInt(2f * len / step), nx = xs.Length;
            for (int j = 0; j <= nz; j++) for (int i = 0; i < nx; i++) v.Add(new Vector3(xs[i], ys[i], -len + j * step));
            for (int j = 0; j < nz; j++) for (int i = 0; i + 1 < nx; i++) { int a = j * nx + i, b = a + 1, c = a + nx, d = c + 1; t.Add(a); t.Add(c); t.Add(b); t.Add(b); t.Add(c); t.Add(d); }
            var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; m.SetVertices(v); m.SetTriangles(t, 0); var g = new GameObject(name) { layer = layer }; var mc = g.AddComponent<MeshCollider>(); mc.sharedMesh = m; mc.sharedMaterial = pm;
        }

        IEnumerator Start()
        {
            Application.runInBackground = true; QualitySettings.vSyncCount = 0; Time.fixedDeltaTime = 1f / 60f; Time.captureDeltaTime = 1f / 60f; AudioListener.volume = 0f; Physics.IgnoreLayerCollision(2, 2, true);
            var car = Mat(0.06f, 0.05f); var slide = Mat(0.04f, 0f); var log = new StringBuilder(); string dir = System.Environment.GetEnvironmentVariable("PSX_CURBFLIP_CARDS"), outFile = System.Environment.GetEnvironmentVariable("PSX_CURBPLAIN_OUT"); const float Mph = 0.44704f, Ft = 3.28084f;
            log.AppendLine("CURB, PLAIN: the game's own cars over a 6 in curb; worst of 6 cars a row (three places in the step, two sides)"); log.AppendLine(CarCard.Head(dir));
            var files = Directory.GetFiles(dir, "game_*.txt").OrderBy(f => f).ToArray(); float X = 0f; bool first = true;
            foreach (var file in files)
            {
                var card = CarCard.Load(file); bool rival = CarCard.Value(card, "count.AIDriver") != null; string who = Path.GetFileNameWithoutExtension(file).Substring(5);
                log.AppendLine($"  {who}: mass {CarCard.Value(card, "rb.mass")} kg, springs {CarCard.Value(card, "CarController.springRateFront")} / {CarCard.Value(card, "CarController.springRateRear")}, {CarCard.Value(card, "stands.floorOverRoad")} m under its floor on the grid");
                foreach (var (curb, px, py) in new[] { ("upright 6 in", new[] { 0f, 0.012f, 0.045f }, new[] { 0f, 0.13f, 0.15f }), ("the city's 6 in", new[] { 0f, 0.22f, 0.40f }, new[] { 0f, 0.11f, 0.15f }) })
                    foreach (string how in new[] { "free", "throttle", "right wheels on the grass" })
                    {
                        var cars = new List<(float mph, float deg, Ear e)>(); var stage = new List<GameObject>();
                        foreach (float mph in new[] { 20f, 40f, 60f, 75f, 90f })
                            foreach (float deg in how.StartsWith("right") ? new[] { 3f, 8f, 15f } : new[] { 5f, 15f, 30f, 45f, 90f })
                            {
                                X += 300f; float x0 = X; float[] xs = new[] { x0 - 60f, x0 - 40f, x0 - 20f, x0 - 7f, x0 }; Sheet("Roads", xs, new float[5], 160f, 6f, 8, slide);
                                var gx = px.Select(p => x0 + p).ToList(); var gy = py.ToList(); for (float d = 2f; d <= 90f; d += 8f) { gx.Add(x0 + d); gy.Add(0.15f); } Sheet("Ground", gx.ToArray(), gy.ToArray(), 160f, 4f, 0, slide);
                                float G(Vector3 p) { float o = p.x - x0; if (o <= 0f) return 0f; for (int i = 1; i < px.Length; i++) if (o < px[i]) return Mathf.Lerp(py[i - 1], py[i], Mathf.InverseLerp(px[i - 1], px[i], o)); return 0.15f; }
                                for (int k = 0; k < 3; k++)
                                {
                                    float v = mph * Mph, yaw = deg; Vector3 dirv = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward; float need = how.StartsWith("right") ? 0.35f : (v * (0.5f + k / 180f) + 2.6f) * dirv.x + 1f;
                                    float yaw0 = how.StartsWith("right") && k == 2 ? -yaw : yaw;   // (one of three steers back down to the road)
                                    var at = new Vector3(x0 - need, how.StartsWith("right") ? 0.16f : 0.02f, -Mathf.Min(60f, need / Mathf.Max(dirv.x, 0.05f) * 0.5f) + k * 30f); var go = CarCard.Build("car", card, at, Quaternion.Euler(0f, yaw0, 0f), car);
                                    string twice = CarCard.Doubled(go); if (twice != null) { log.AppendLine("*** NOT THE GAME'S CAR: " + twice); File.WriteAllText(outFile, log.ToString()); EditorApplication.Exit(9); yield break; }
                                    var c = go.GetComponent<CarController>(); c.SetRolling(v); var e = go.AddComponent<Ear>(); e.car = c; e.rb = go.GetComponent<Rigidbody>(); e.ground = G; if (how == "throttle") c.throttleInput = 1f; cars.Add((mph, deg, e)); stage.Add(go);
                                }
                            }
                        Physics.SyncTransforms(); if (first) { first = false; yield return null; }
                        for (int s = 0; s < 210; s++) { if (how == "throttle") foreach (var q in cars) q.e.car.throttleInput = 1f; yield return new WaitForFixedUpdate(); }
                        foreach (var g in cars.GroupBy(q => q.mph))
                            log.AppendLine($"    {curb,-16} {how,-26} {g.Key,3:0} mph  " + string.Join("   ", g.GroupBy(q => q.deg).Select(a => { var w = a.OrderByDescending(q => q.e.rise).First().e; return $"{a.Key,2:0} deg {F(w.rise * Ft),5} ft{(a.Max(q => q.e.tilt) > 60f ? " TILT " + F(a.Max(q => q.e.tilt), "0") : "")}"; })) + $"   worst push up {F(g.Max(q => q.e.push))} m/s by {g.OrderByDescending(q => q.e.push).First().e.by}");
                        foreach (var g in Object.FindObjectsByType<MeshCollider>(FindObjectsInactive.Include)) Destroy(g.gameObject); foreach (var g in stage) Destroy(g); yield return null; X = 0f; File.WriteAllText(outFile, log.ToString());
                    }
            }
            log.AppendLine("done"); File.WriteAllText(outFile, log.ToString()); EditorApplication.Exit(0);
        }
    }
}
