using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor.SceneManagement;
using UnityEngine;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// DAMAGE-1219 (owner, PC132 slide 13: "often I hit one side of car and another side shows
    /// damage. It looks like tires get scuffed, but not the wheels/rims"). In the RUNNING game
    /// (CrashPlayCheck.Run with PSX_DMG_SIDES_CHECK=1), on the check venue's flat strip, real
    /// PhysX: a 1400 kg block the size of a car's body (0.25-1.15 m off the ground) is driven at
    /// 11 m/s into a standing career car from EIGHT directions (nose, front-right, right,
    /// rear-right, tail, rear-left, left, front-left; the diagonals at that corner), on three
    /// cars, each hit twice - DamageSides OFF (before) and ON. Every die at 0.1 (every row that
    /// can come up does). For each hit: the incidents (zone, side, corner, delta-V, rows), and
    /// WHERE IT SHOWS - the paint's own zone masks (PSXCarDamage.cginc DmgZones) read at eight
    /// points round the body under the belt, the broken panes and the scraped rims - against
    /// the direction it came from. A hit FAILS when anything shows on the far half of the car
    /// (135 degrees or more from the blow) or nothing shows within 45 degrees of it.
    /// Pictures: Screenshots/dmgsides/{car}_{dir}_{old|new}_{near|far}.png (from the struck side
    /// and from the opposite side, 40 degrees up). Report PSXRacing_dmgsides.txt.
    /// </summary>
    public class DamageSidesRunner : MonoBehaviour
    {
        internal static readonly string[] Dir = { "F", "FR", "R", "RR", "B", "RL", "L", "FL" };
        internal static readonly string[] DirWord = { "nose", "front-right", "right side", "rear-right", "tail", "rear-left", "left side", "front-left" };
        static readonly string[][] CarNames =
        {
            new[] { "SUPRA RZ `97", "SUPRA RZ" },
            new[] { "CIVIC SiR-II (EG) `91", "CIVIC SiR" },
            new[] { "RX-7 Type R", "RX-7" },
        };

        CarController car;
        CollisionResponder resp;
        Rigidbody rb;
        RaceHandoffApplier applier;
        float surfaceY;
        float zNext = -12000f;
        const float XLane = 600f;
        bool still;
        readonly StringBuilder rep = new StringBuilder();
        int fails, failsOld;
        string shotDir;
        static Camera shotCam;

        static float[] Low() { var d = new float[DamageModel.Dice]; for (int i = 0; i < d.Length; i++) d[i] = 0.1f; return d; }

        void FixedUpdate()
        {
            if (car == null) return;
            car.throttleInput = 0f;
            car.steerInput = 0f;
            car.brakeInput = still ? 1f : 0f;
            car.handbrakeInput = still;
        }

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            IEnumerator body = Body();
            while (true)
            {
                object cur = null;
                bool more;
                try { more = body.MoveNext(); if (more) cur = body.Current; }
                catch (System.Exception e) { more = false; rep.AppendLine("THREW: " + e); fails++; Debug.LogException(e); }
                if (!more) break;
                yield return cur;
            }
            rep.AppendLine(fails == 0 ? "DAMAGE SIDES: ALL HOLD (new)." : fails + " FAILURE(S) (new).");
            rep.AppendLine("before (DamageSides off): " + failsOld + " hit(s) that would fail.");
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_dmgsides.txt"), rep.ToString());
            Debug.Log(rep.ToString());
            UnityEditor.EditorApplication.Exit(fails == 0 ? 0 : 1);
        }

        IEnumerator Body()
        {
            for (int i = 0; i < 5; i++) yield return null;
            // the play frames draw nothing (a stage at BelowNormal beside other jobs ran ~0.3 fps): the shots render on demand
            shotCam = Camera.main;
            foreach (var cam in Camera.allCameras) cam.enabled = false;
            Debug.Log("[DmgSides] started, camera " + (shotCam != null ? shotCam.name : "NONE"));
            shotDir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "dmgsides");
            Directory.CreateDirectory(shotDir);
            applier = DebugCarOps.LiveApplier();
            var strip = new GameObject("DmgSidesStrip");
            var rm = RaceManager.Instance;
            car = rm != null ? rm.playerCar : null;
            if (car == null || applier == null) { rep.AppendLine("FAIL no player car / applier"); fails++; yield break; }
            strip.layer = car.roadLayer;
            strip.transform.position = new Vector3(0f, 4000f, 0f);
            strip.AddComponent<BoxCollider>().size = new Vector3(3000f, 2f, 30000f);
            surfaceY = 4001f;
            // a visible floor under the shots
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(floor.GetComponent<Collider>());
            floor.transform.position = new Vector3(XLane, 4000.98f, 0f);
            floor.transform.localScale = new Vector3(60f, 0.02f, 30000f);
            rep.AppendLine("DAMAGE-1219: eight directions x three cars, a 1400 kg body-height block at 11 m/s, dice 0.1");
            rep.AppendLine("columns: car | from | switch | incidents | WHERE IT SHOWS (paint >= 0.2 at 8 points; glass; rims) | verdict");

            var s = LifeSimManager.State;
            foreach (var names in CarNames)
            {
                CarSpec spec = null;
                foreach (var n in names)
                {
                    spec = CarCatalog.All.FirstOrDefault(c => c.name != null && c.name.Contains(n));
                    if (spec != null) break;
                }
                if (spec == null) { rep.AppendLine("no car named " + names[0]); continue; }
                RaceHandoff.CarSpecId = spec.id;
                RaceHandoff.CarPaintSkin = null;
                RaceHandoff.Setup = null;
                var owned = CarMarket.MakeOwnedCar(s, spec, 80, 40000f, spec.price);
                owned.id = "dmgsides#" + spec.id;
                owned.faults.Clear();
                s.activeCar = owned.id;
                RaceHandoff.CarId = owned.id;
                applier.SwapCar();
                for (int f = 0; f < 4; f++) yield return null;
                if (shotCam == null) shotCam = Camera.main;
                foreach (var cam in Camera.allCameras) cam.enabled = false;
                car = RaceManager.Instance != null ? RaceManager.Instance.playerCar : car;
                resp = car.GetComponent<CollisionResponder>();
                rb = car.GetComponent<Rigidbody>();
                var input = car.GetComponent<PlayerCarInput>();
                if (input != null) input.enabled = false;
                foreach (var sr in car.GetComponentsInChildren<StuckRecovery>(true)) sr.enabled = false;
                var temp = car.GetComponent<EngineTemp>();
                if (temp != null) temp.enabled = false;
                car.manualMode = false;
                rep.AppendLine();
                rep.AppendLine("== " + spec.name + " (" + spec.id + "), " + rb.mass.ToString("0") + " kg");
                string tag = Tag(spec.name);
                for (int k = 0; k < 8; k++)
                    foreach (bool on in new[] { false, true })
                        yield return Hit(tag, k, on);
            }
            DamageSides.On = true;
            DamageSides.PushGlobal();
        }

        static string Tag(string name)
        {
            var sb = new StringBuilder();
            foreach (char c in name.ToLowerInvariant()) if (char.IsLetterOrDigit(c)) sb.Append(c);
            return sb.Length > 14 ? sb.ToString(0, 14) : sb.ToString();
        }

        DamageLedger Fresh()
        {
            if (resp.Damage != null) resp.Damage.Flush();
            resp.Damage = null;
            resp.Ledger = null;
            resp.ResetDamage();
            car.faultAccelMult = 1f;
            CrashStopGap.Arm(car);
            var L = resp.Damage;
            if (L != null) L.DrawOverride = Low;
            return L;
        }

        IEnumerator Hit(string tag, int k, bool on)
        {
            DamageSides.On = on;
            DamageSides.PushGlobal();
            var at = new Vector3(XLane, surfaceY + 0.6f, zNext);
            zNext += 120f;
            car.TeleportTo(at, Quaternion.identity);
            still = true;
            var L = Fresh();
            for (int i = 0; i < 25; i++) yield return new WaitForFixedUpdate();
            if (L == null) { rep.AppendLine("FAIL no ledger armed"); fails++; yield break; }
            var body = car.GetComponent<CarBody>();
            var box = body != null ? body.box : car.GetComponent<BoxCollider>();
            Transform t = car.transform;
            Vector3 half = box != null ? box.size * 0.5f : new Vector3(0.88f, 0.65f, 2.2f);
            Vector3 c0 = box != null ? box.center : Vector3.zero;
            float a = k * 45f * Mathf.Deg2Rad;
            Vector3 dirL = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));            // from the car toward the blow's origin
            Vector3 aimL = k % 2 == 1 ? new Vector3(Mathf.Sign(dirL.x) * half.x * 0.75f, 0f, Mathf.Sign(dirL.z) * half.z * 0.72f) : Vector3.zero;
            aimL += new Vector3(c0.x, 0f, c0.z);
            float groundL = t.InverseTransformPoint(new Vector3(t.position.x, surfaceY, t.position.z)).y;
            Vector3 ramSize = new Vector3(1.7f, 0.9f, 4.2f);
            Vector3 startL = aimL + dirL * (3.2f + ramSize.z * 0.5f);
            startL.y = groundL + 0.25f + ramSize.y * 0.5f;
            var ram = new GameObject("Ram");
            ram.transform.SetPositionAndRotation(t.TransformPoint(startL), Quaternion.LookRotation(t.TransformDirection(-dirL), Vector3.up));
            ram.AddComponent<BoxCollider>().size = ramSize;
            var rrb = ram.AddComponent<Rigidbody>();
            rrb.mass = DamageModel.TrafficKg;
            rrb.useGravity = false;
            rrb.interpolation = RigidbodyInterpolation.None;
            rrb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rrb.linearVelocity = t.TransformDirection(-dirL) * 11f;
            still = false;   // a standing car, brakes off: it is pushed, as a parked car is
            for (int i = 0; i < 70; i++) yield return new WaitForFixedUpdate();
            Destroy(ram);
            rrb.linearVelocity = Vector3.zero;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            still = true;
            L.Flush();
            for (int i = 0; i < 3; i++) yield return null;   // DamageLook reads every 0.2 s (a slow frame is 0.2 s and more)

            var look = DamageLook.Read(null, L);
            string incs = string.Join(" ; ", L.incidents.Where(i => i.outcome.Any || i.kind == DamageModel.KWheel).Select(Show));
            List<string> shows;
            bool near, far;
            Where(look, k, out shows, out near, out far);
            bool ok = near && !far;
            if (!ok) { if (on) fails++; else failsOld++; }
            Debug.Log("[DmgSides] " + tag + " " + Dir[k] + " " + (on ? "new" : "old") + " " + (ok ? "ok" : "FAIL"));
            rep.AppendLine("  " + tag + " | from " + DirWord[k] + " | " + (on ? "NEW" : "OLD") + " | " + (incs.Length > 0 ? incs : "(none)") +
                           " | shows: " + (shows.Count > 0 ? string.Join(", ", shows) : "nothing") +
                           " | " + (ok ? "ok" : (!near ? "NOTHING WHERE STRUCK" : "") + (far ? " SHOWS ON THE FAR SIDE" : "")));
            // pictures: from the struck side and from the far side
            Vector3 cW = t.TransformPoint(c0);
            Vector3 dW = t.TransformDirection(dirL);
            Shoot(cW + (dW * 5.2f + Vector3.up * 3.6f), cW, Path.Combine(shotDir, tag + "_" + Dir[k] + "_" + (on ? "new" : "old") + "_near.png"));
            Shoot(cW + (-dW * 5.2f + Vector3.up * 3.6f), cW, Path.Combine(shotDir, tag + "_" + Dir[k] + "_" + (on ? "new" : "old") + "_far.png"));
        }

        static string Show(Incident i) =>
            DamageModel.KindName(i.kind) + " " + DamageModel.ZoneName(i.zone) +
            (i.corner >= 0 ? " " + DamageModel.CornerNames[i.corner] : i.side < 0 ? " L" : i.side > 0 ? " R" : "") +
            " dv " + i.dv.ToString("0.0") + " b" + i.band + " [" + string.Join(",", i.outcome.rows.Select(r => r.id + r.stage)) + "]";

        static int Steps(int a, int b) { int d = Mathf.Abs(a - b) % 8; return Mathf.Min(d, 8 - d); }

        /// <summary>The paint's own masks (PSXCarDamage.cginc DmgZones) under the belt at eight points
        /// round the body, the panes, the rims: what shows, and whether it is near the blow / on the far half.</summary>
        internal static void Where(DamageLook.Look k, int from, out List<string> shows, out bool near, out bool far)
        {
            shows = new List<string>();
            near = far = false;
            for (int p = 0; p < 8; p++)
            {
                float a = p * 45f * Mathf.Deg2Rad;
                float cx = Mathf.Sin(a) * (p % 2 == 1 ? 0.8f : 0.95f), cz = Mathf.Cos(a) * (p % 2 == 1 ? 0.8f : 0.92f);
                float nose = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.42f, 0.78f, cz)) * Mathf.Clamp01(1.3f - Mathf.Abs(cx - k.biasF) * 0.85f);
                float tail = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.42f, 0.78f, -cz)) * Mathf.Clamp01(1.3f - Mathf.Abs(cx - k.biasR) * 0.85f);
                float doors = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 0.85f, Mathf.Abs(cz)));
                float left = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 0.85f, -cx)) * doors;
                float right = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 0.85f, cx)) * doors;
                float v = Mathf.Max(Mathf.Max(nose * k.zones.x, tail * k.zones.y), Mathf.Max(left * k.zones.z, right * k.zones.w));
                if (v < 0.2f) continue;
                shows.Add("paint " + Dir[p] + " " + v.ToString("0.00"));
                Mark(p, from, ref near, ref far);
            }
            if (k.panes.x > 0.05f)
            {
                int p = k.hitW.x > 0.2f ? 1 : k.hitW.x < -0.2f ? 7 : 0;
                shows.Add("windscreen " + (k.hitW.x > 0.2f ? "right" : k.hitW.x < -0.2f ? "left" : "middle") + " " + k.panes.x.ToString("0.00"));
                if (p == 0) { if (Steps(0, from) <= 1) near = true; else if (Steps(0, from) >= 3) far = true; }
                else Mark(p, from, ref near, ref far);
            }
            if (k.panes.y > 0.05f) { shows.Add("rear glass " + k.panes.y.ToString("0.00")); Mark(4, from, ref near, ref far, true); }
            if (k.panes.z > 0.05f) { shows.Add("left glass " + k.panes.z.ToString("0.00")); Mark(6, from, ref near, ref far, true); }
            if (k.panes.w > 0.05f) { shows.Add("right glass " + k.panes.w.ToString("0.00")); Mark(2, from, ref near, ref far, true); }
            int[] rimAt = { 7, 1, 5, 3 };
            for (int w = 0; w < 4; w++)
                if (k.rash[w] > 0.05f) { shows.Add("rim " + DamageModel.CornerNames[w] + " " + k.rash[w].ToString("0.00")); Mark(rimAt[w], from, ref near, ref far); }
            if (k.roof > 0.05f) shows.Add("roof " + k.roof.ToString("0.00"));
        }

        static void Mark(int p, int from, ref bool near, ref bool far, bool wide = false)
        {
            int d = Steps(p, from);
            if (d <= (wide ? 2 : 1)) near = true;    // a flank's glass is near a blow on that flank's corner too
            else if (d >= 3) far = true;
        }

        static void Shoot(Vector3 eye, Vector3 look, string path)
        {
            var cam = shotCam;
            if (cam == null) return;
            var rt = RenderTexture.GetTemporary(640, 400, 24);
            var was = cam.targetTexture;
            Vector3 p0 = cam.transform.position;
            Quaternion q0 = cam.transform.rotation;
            float fov0 = cam.fieldOfView;
            try
            {
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye, Vector3.up));
                cam.fieldOfView = 50f;
                cam.targetTexture = rt;
                cam.Render();
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(640, 400, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 640, 400), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Destroy(tex);
            }
            catch (System.Exception e) { Debug.LogWarning("[DmgSides] shot failed: " + e.Message); }
            finally
            {
                cam.targetTexture = was;
                cam.transform.SetPositionAndRotation(p0, q0);
                cam.fieldOfView = fov0;
                RenderTexture.ReleaseTemporary(rt);
            }
        }
    }

    /// <summary>
    /// DAMAGE-1219's EDIT-MODE proof (the owner was playing PC132 tonight: no play mode beside his
    /// game). Per car (the '9x Supra of his slide, an EG Civic, an FD RX-7) and per blow, OLD
    /// (DamageSides off) and NEW: the contact patch a car-sized block makes, on the body box in the
    /// car's own frame, with the push on the car, goes through the game's own path - DamageModel.Classify
    /// (zone, side, corner), Band at 6 m/s, Resolve with every die at 0.1, DamageBank.Record +
    /// ApplyIncident onto a career car (its rows banked as a drive's exit banks them) - and the car is
    /// shown on the CAR MENU's turntable (CarViewer -> DamageView: the view of his slide) from the
    /// struck side and from the far side. Blows: the eight directions (the diagonals on the corner's
    /// tip), the four wings at the wheels from the side, a roof edge on each side from above.
    /// WHERE IT SHOWS is read from the look the view draws (DamageLook.Read on the banked rows).
    /// Report PSXRacing_dmgsides_edit.txt, pictures Screenshots/dmgsides/.
    /// </summary>
    public static class DamageSidesShots
    {
        struct Blow { public string id, word; public int from; public Vector3 p, n; }

        public static void Capture()
        {
            var log = new StringBuilder();
            string root = Directory.GetParent(Application.dataPath).FullName;
            string outDir = Path.Combine(root, "Screenshots", "dmgsides");
            if (Directory.Exists(outDir)) Directory.Delete(outDir, true);
            Directory.CreateDirectory(outDir);
            int fails = 0, failsOld = 0;
            bool keep = DamageSides.On;
            try
            {
                LifeSimManager.UseScratchSave("dmgsides");
                UnityEngine.Random.InitState(1999);
                LifeSimManager.StartNewGame("SIDES", 25, LifeRules.DefaultJobIndex);
                var st = LifeSimManager.State;
                LifeRules.SeedFallbackCar(st);
                log.AppendLine("DAMAGE-1219 EDIT-MODE: contact patch -> Classify -> Band (6 m/s) -> Resolve (dice 0.1) -> bank -> CAR MENU turntable");
                log.AppendLine("columns: car | from | switch | rows banked | WHERE IT SHOWS | verdict");
                string[][] names = { new[] { "SUPRA RZ `97", "SUPRA RZ" }, new[] { "CIVIC SiR-II (EG) `91", "CIVIC SiR" }, new[] { "RX-7 Type R", "RX-7" } };
                int hit = 91000;
                foreach (var nm in names)
                {
                    CarSpec spec = null;
                    foreach (var n in nm) { spec = CarCatalog.All.FirstOrDefault(c => c.name != null && c.name.Contains(n)); if (spec != null) break; }
                    if (spec == null) { log.AppendLine("no car " + nm[0]); continue; }
                    var car = CarMarket.MakeOwnedCar(st, spec, 92, 88000f, spec.price);
                    car.id = "dmgsides_" + spec.id;
                    st.activeCar = car.id;
                    var def = CarModelLibrary.LoadFor(spec);
                    if (def == null) { log.AppendLine("no model for " + spec.name); continue; }
                    var sh = DamageModel.Shell.FromDef(def);
                    string tag = Tag(spec.name);
                    log.AppendLine();
                    log.AppendLine("== " + spec.name + " (" + spec.id + "), model " + def.key + ", box half " + sh.half.ToString("0.00"));
                    foreach (var b in Blows(sh))
                        foreach (bool on in new[] { false, true })
                        {
                            DamageSides.On = on;
                            DamageSides.PushGlobal();
                            car.faults.Clear();
                            if (car.history != null) car.history.Clear();
                            car.carHP = car.paint = 92f;
                            bool up = true;
                            DamageModel.Classify(sh, b.p, b.n, up, out int zone, out int side, out int corner, b.p.y, b.n.y);
                            var inc = new Incident { hitId = ++hit, kind = DamageModel.KHit, zone = zone, side = side, corner = corner, dv = 6f, what = "block" };
                            var d = new float[DamageModel.Dice]; for (int i = 0; i < d.Length; i++) d[i] = 0.1f;
                            inc.draws = d;
                            inc.band = DamageModel.Band(zone, inc.dv, CrashStopGap.Bumper.Plastic, false, false, false);
                            DamageModel.Resolve(inc, CrashStopGap.Bumper.Plastic);
                            DamageBank.ApplyIncident(st, car, DamageBank.Record(inc));
                            var look = DamageLook.Read(car.faults, null);
                            List<string> shows;
                            bool near, far;
                            DamageSidesRunner.Where(look, b.from, out shows, out near, out far);
                            bool ok = near && !far;
                            if (!ok) { if (on) fails++; else failsOld++; }
                            string where = DamageModel.ZoneName(zone) + (corner >= 0 ? " " + DamageModel.CornerNames[corner] : side < 0 ? " L" : side > 0 ? " R" : "") + " b" + inc.band;
                            log.AppendLine("  " + tag + " | from " + b.word + " | " + (on ? "NEW" : "OLD") + " | " + where + " [" +
                                           string.Join(",", car.faults.Select(f => f.id + " s" + f.stage + (f.hitSide < 0 ? " L" : f.hitSide > 0 ? " R" : "") + (f.corner1 > 0 ? " c" + (f.corner1 - 1) : ""))) +
                                           "] | shows: " + (shows.Count > 0 ? string.Join(", ", shows) : "nothing") + " | " +
                                           (ok ? "ok" : (!near ? "NOTHING WHERE STRUCK" : "") + (far ? " SHOWS ON THE FAR SIDE" : "")));
                            Shoot(car, spec, outDir, tag + "_" + b.id + "_" + (on ? "new" : "old"), b.from, log, b.id.StartsWith("W") ? System.Array.IndexOf(DamageModel.CornerNames, b.id.Substring(1)) : -1);
                        }
                }
            }
            catch (System.Exception e) { log.AppendLine("THREW " + e); fails++; Debug.LogError("[DmgSides] " + e); }
            finally
            {
                DamageSides.On = keep;
                DamageSides.PushGlobal();
                log.AppendLine(fails == 0 ? "DAMAGE SIDES (edit): ALL HOLD (new)." : fails + " FAILURE(S) (new).");
                log.AppendLine("before (DamageSides off): " + failsOld + " blow(s) that fail.");
                File.WriteAllText(Path.Combine(root, "PSXRacing_dmgsides_edit.txt"), log.ToString());
                Debug.Log(log.ToString());
            }
        }

        static string Tag(string name)
        {
            var sb = new StringBuilder();
            foreach (char c in name.ToLowerInvariant()) if (char.IsLetterOrDigit(c)) sb.Append(c);
            return sb.Length > 14 ? sb.ToString(0, 14) : sb.ToString();
        }

        /// <summary>The blows: a patch on the body box (box frame, from its centre) and the push on the car.</summary>
        static List<Blow> Blows(DamageModel.Shell sh)
        {
            var list = new List<Blow>();
            Vector3 h = sh.half;
            float y = Mathf.Min(sh.beltY - 0.1f, 0.0f);    // a car's body height: under the belt
            for (int k = 0; k < 8; k++)
            {
                float a = k * 45f * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                Vector3 p = k % 2 == 0 ? new Vector3(dir.x * h.x, y, dir.z * h.z)
                                       : new Vector3(Mathf.Sign(dir.x) * h.x * 0.95f, y, Mathf.Sign(dir.z) * h.z * 0.95f);
                list.Add(new Blow { id = DamageSidesRunner.Dir[k], word = DamageSidesRunner.DirWord[k], from = k, p = p, n = -dir });
            }
            string[] wn = { "front-left wing (at the wheel)", "front-right wing (at the wheel)", "rear-left wing (at the wheel)", "rear-right wing (at the wheel)" };
            int[] wf = { 7, 1, 5, 3 };
            for (int i = 0; i < 4; i++)
            {
                float sx = i % 2 == 0 ? -1f : 1f;
                var hub = sh.hubs[i];
                list.Add(new Blow { id = "W" + DamageModel.CornerNames[i].Replace(" ", ""), word = wn[i], from = wf[i],
                                    p = new Vector3(sx * h.x, hub.y + 0.05f, hub.z), n = new Vector3(-sx, 0f, 0f) });
            }
            list.Add(new Blow { id = "TL", word = "roof edge left, from above", from = 6, p = new Vector3(-h.x * 0.8f, h.y, -0.1f), n = Vector3.down });
            list.Add(new Blow { id = "TR", word = "roof edge right, from above", from = 2, p = new Vector3(h.x * 0.8f, h.y, -0.1f), n = Vector3.down });
            return list;
        }

        /// <summary>The CAR MENU's turntable (CarViewer, DamageView dresses it), from the struck side and the far side.</summary>
        static void Shoot(OwnedCar car, CarSpec spec, string outDir, string name, int from, StringBuilder log, int wheel = -1)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var host = new GameObject("DS_Viewer");
            var viewer = host.AddComponent<CarViewer>();
            viewer.width = 640;
            viewer.height = 400;
            viewer.ShowOwned(car, spec);
            viewer.SetVisible(true);
            viewer.RenderNow();
            var cam = host.GetComponentInChildren<Camera>(true);
            if (cam == null || viewer.BodyRenderer == null) { log.AppendLine("  no rig camera"); return; }
            var rig = viewer.BodyRenderer.transform.parent;
            var def = viewer.Shown;
            var fit = CarModelLibrary.Fit(def, spec);
            Vector3 c = rig.TransformPoint(viewer.ShownSlide + fit.P(def.colliderCenter));
            float a = from * 45f * Mathf.Deg2Rad;
            Vector3 dW = rig.TransformDirection(new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)));
            foreach (var side in wheel >= 0 ? new[] { "near", "far", "wheel" } : new[] { "near", "far" })
            {
                Vector3 eye = c + (side == "near" ? dW : -dW) * 5.4f + Vector3.up * 2.6f;
                Vector3 at = c + Vector3.up * 0.1f;
                cam.fieldOfView = 42f;
                if (side == "wheel")
                {
                    Vector3 hub = rig.TransformPoint(viewer.ShownSlide + fit.Hub(wheel));
                    Vector3 outW = rig.TransformDirection(new Vector3(wheel % 2 == 0 ? -1f : 1f, 0f, 0f));
                    Vector3 fwdW = rig.TransformDirection(new Vector3(0f, 0f, wheel < 2 ? 1f : -1f));
                    eye = hub + outW * 1.5f + fwdW * 0.5f + Vector3.up * 0.25f;
                    at = hub;
                    cam.fieldOfView = 32f;
                }
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye, Vector3.up));
                viewer.RenderNow();
                var rt = viewer.Picture;
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(Path.Combine(outDir, name + "_" + side + ".png"), tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
            }
        }
    }

    /// <summary>DAMAGE-1219: the damage, damage-round-3 and LAB self-tests in one batch job.</summary>
    public static class DamageSidesSelfTests
    {
        public static void Run()
        {
            LifeSimSelfTest.RunDamage();
            LifeSimSelfTest.RunDamage3();
            LifeSimSelfTest.RunLab();
        }
    }
}