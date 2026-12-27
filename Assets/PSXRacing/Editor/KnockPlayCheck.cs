using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PSXRacing;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE CAR DRIVES INTO A SIGN, IN THE RUNNING GAME (knock-1226, LAB row "knockover").
    ///   KNOCK_PLACE = Charlotte (free roam, baked tiles: PSX_TILECACHE=1 PSX_TILECACHE_DIR) or a stage (BeechGap ...)
    ///   KNOCK_PART  = table (default): each kind at 20, 40, 70 and 110 mph, head-on and at the corner. Every run is driven twice, first
    ///                 with the row OFF and then ON, so the road's own bumps are not taken for the sign's: the speed at the hit, the
    ///                 speed a quarter of a second later in both, the highest the car's body stood over its rest height in both, where the
    ///                 thing came to rest. Then the row's own promises: nothing standing is lost by a hit, OFF puts all of it back.
    ///   KNOCK_PART  = pics: 40 mph from the chase camera (a card): before, the hit, a moment later, after, into PSX_SHOT_DIR
    ///   KNOCK_KINDS = StopSign,Mailbox ... (default: what the place has)
    ///   Unity -batchmode [-nographics] -projectPath P -executeMethod PSXRacing.EditorTools.KnockPlayCheck.Run   (no -quit)
    /// -> KNOCK_OUT\knock_&lt;place&gt;_&lt;part&gt;.txt and .csv
    /// </summary>
    public static class KnockPlayCheck
    {
        internal static StringBuilder log = new StringBuilder(), csv = new StringBuilder(), trail = new StringBuilder(), hits = new StringBuilder();
        internal static int fails;
        internal static string place, part, dir;
        internal static string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
        internal static void Line(string s) { log.AppendLine(s); Debug.Log("[KnockCheck] " + s); File.WriteAllText(Path.Combine(dir, "knock_" + place + "_" + part + ".txt"), log.ToString()); }
        internal static void Check(bool ok, string what, object got = null) { if (!ok) fails++; Line((ok ? "  ok    " : "  FAIL  ") + what + (got != null ? "  [" + got + "]" : "")); }

        public static void Run()
        {
            if (Env("KNOCK_COUNT", "0") == "1") Count();
            log.Clear(); csv.Clear(); trail.Clear(); hits.Clear(); fails = 0;
            place = Env("KNOCK_PLACE", "Charlotte"); part = Env("KNOCK_PART", "table"); dir = Env("KNOCK_OUT", "."); Directory.CreateDirectory(dir);
            bool city = place == "Charlotte";
            foreach (LogType t in System.Enum.GetValues(typeof(LogType))) if (t != LogType.Exception) Application.SetStackTraceLogType(t, StackTraceLogType.None);
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) CityMeshTrees.Enabled = false;
            if (city)
            {
                System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(CityTileBake).TypeHandle);
                CityMeshes.PlayerViewForTools = true;
                string d = Env("PSX_TILECACHE_DIR", ""); var m = d.Length > 0 ? CityTileCache.Manifest.Load(d) : null;
                string own = CityTileCache.EditorFingerprint != null ? CityTileCache.EditorFingerprint() : null;
                if (m != null)
                {
                    CityTileCache.EditorFingerprint = () => m.fingerprint; CityTileCache.Reset();
                    bool on = CityTileCache.On; Line((on ? "tiles: " : "NO TILES: ") + CityTileCache.Why + (own == m.fingerprint ? "" : "  (the bake is of " + m.fingerprint + ", this code is " + own + ")"));
                }
                string heights = Env("PSX_RACESTART_HEIGHTS", own); CityTileCache.EditorFingerprint = () => heights;
            }
            EditorSceneManager.OpenScene("Assets/PSXRacing/Scenes/" + place + ".unity");
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true; RaceHandoff.FreeRoam = city;
            RaceHandoff.TrackIndex = TrackCatalog.IndexOf(place);
            RaceHandoff.TimeOfDayIndex = TimeOfDay.Noon; RaceHandoff.TrafficLevel = 0;
            RaceHandoff.CarSpecId = "mazda_rx_7_type_r__fd__j___91"; RaceHandoff.StartFuelPct = 100f;
            EditorSettings.enterPlayModeOptionsEnabled = true; EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        /// <summary>What the finder makes of every stage's sign mesh (edit mode, no card): how many, on one post or two, how high, their distance to the road.</summary>
        public static void Count()
        {
            place = "stages"; part = "count"; dir = Env("KNOCK_OUT", "."); Directory.CreateDirectory(dir); log.Clear();
            foreach (var id in Env("KNOCK_STAGES", "BeechGap,GillespieGap,BlowingRock,LittleSwitzerland,BlueRidge,ChimneyRock,MtMitchell,SwissNC226A,LakeLure,Town").Split(','))
            {
                string path = "Assets/PSXRacing/Scenes/" + id + ".unity"; if (!File.Exists(path)) { Line(id + ": no scene"); continue; }
                EditorSceneManager.OpenScene(path); Physics.SyncTransforms(); int n = 0; var l = new List<KnockThing>(); int drums = 0, tris = 0, mine = 0;
                foreach (var f in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (f.name.StartsWith("MechanicDrum")) drums++;
                    if (f.name != "SideSigns" || f.sharedMesh == null) continue;
                    n++; KnockFind.Quads(f.sharedMesh, f.transform, f.GetComponent<MeshRenderer>().sharedMaterials, l);
                    for (int s = 0; s < f.sharedMesh.subMeshCount; s++) tris += (int)f.sharedMesh.GetIndexCount(s) / 3;
                }
                float lo = 99f, hi = 0f, off = 0f; int two = 0; var some = new StringBuilder();
                foreach (var t in l)
                {
                    lo = Mathf.Min(lo, t.height); hi = Mathf.Max(hi, t.height); if (t.two) two++; foreach (var r in t.runs) mine += r.count / 3;
                    if (Physics.Raycast(t.foot + Vector3.up * 1.5f, Vector3.down, out var h, 6f, ~(1 << 2))) off = Mathf.Max(off, Mathf.Abs(h.point.y - t.foot.y));
                    if (some.Length < 150) some.Append($" ({t.foot.x:0},{t.foot.y:0},{t.foot.z:0})");
                }
                Line($"{id}: {n} sign mesh(es), {l.Count} signs, {two} on two posts, {lo:0.0}-{hi:0.0} m high, foot at most {off:0.00} m off the ground; {mine} of {tris} triangles are a sign's; drums {drums};{some}");
            }
        }

        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            var g = new GameObject("KnockPlayCheckRunner"); Object.DontDestroyOnLoad(g); g.AddComponent<KnockPlayCheckRunner>();
        }

        internal static void Finish()
        {
            Line(fails == 0 ? "ALL HOLD" : fails + " FAIL");
            File.WriteAllText(Path.Combine(dir, "knock_" + place + "_" + part + ".csv"), csv.ToString());
            File.WriteAllText(Path.Combine(dir, "knock_hits_" + place + ".csv"), "kind,mph,ms,loose_piece,push_and_damage,sound,camera_and_pad,of_the_damage_the_book\n" + hits);
            File.WriteAllText(Path.Combine(dir, "knock_path_" + place + ".csv"), "kind,drive,t,along,side,height,v_along,v_up,spin,ground,road,walls,car_along\n" + trail);
            EditorApplication.Exit(fails == 0 ? 0 : 1);
        }
    }

    /// <summary>
    /// The thread's own time, from its cycles: an editor at Idle beside a running game waits for its turn, and that wait is no cost of
    /// the code's. And the compiling of a method before its first run (the exe has none of it: it is compiled when it is built).
    /// </summary>
    static class KnockClock
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern System.IntPtr GetCurrentThread();
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool QueryThreadCycleTime(System.IntPtr h, out ulong cycles);
        static double perMs;
        static double Ms() { QueryThreadCycleTime(GetCurrentThread(), out ulong c); return c / perMs; }
        public static void Start()
        {
            try { perMs = System.Convert.ToDouble(Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "~MHz", 0)) * 1000.0; } catch { perMs = 0.0; }
            if (perMs > 0.0) KnockWorld.Clock = Ms;
            int n = 0;
            foreach (var t in new[] { typeof(KnockWorld), typeof(KnockPiece), typeof(KnockCut), typeof(KnockSound), typeof(DamageLedger), typeof(CollisionResponder), typeof(CarFeel), typeof(SoundTable), typeof(ChaseCamera), typeof(DamageModel), typeof(CrashShape), typeof(VisualOnly), typeof(Incident), typeof(Outcome) })
                foreach (var m in t.GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
                    if (!m.IsAbstract && !m.ContainsGenericParameters) try { System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(m.MethodHandle); n++; } catch { }
            KnockPlayCheck.Line($"clock: {(perMs > 0.0 ? "the thread's own cycles" : "the wall's")}; {n} methods compiled beforehand, as in the exe");
        }
    }

    public class KnockPlayCheckRunner : MonoBehaviour
    {
        CarController car; Rigidbody rb; float born; bool noCard;
        System.Func<Vector3> aim; float drive, hold; bool coast;
        // what the last run saw
        KnockThing hitThing; KnockPiece hitPiece; float hitV, hitLost, hitAt; int others; readonly List<double> costs = new List<double>(); string othersWhat;

        class Late : MonoBehaviour { public System.Action todo; void LateUpdate() { var t = todo; todo = null; t?.Invoke(); } }
        Late late;

        [DefaultExecutionOrder(32000)]
        class NoDraw : MonoBehaviour
        {
            void LateUpdate() { foreach (var c in Camera.allCameras) if (c != null) c.enabled = false; foreach (var r in FindObjectsByType<CarReflections>(FindObjectsSortMode.None)) if (r != null) r.enabled = false; }
        }

        void Update()
        {
            if (Time.realtimeSinceStartup - born < 3000f) return;
            KnockPlayCheck.Check(false, "HUNG: no end after 50 minutes"); KnockPlayCheck.Finish();
        }

        void FixedUpdate()
        {
            if (car == null || rb == null) return;
            // stopped is stopped: a brake held at a standstill is reverse gear to the automatic (12-26: the car came back over the sign at 25 mph)
            if (aim == null) { bool stands = rb.linearVelocity.sqrMagnitude < 1.5f * 1.5f; car.handbrakeInput = stands; if (stands) { car.brakeInput = 0f; car.throttleInput = 0f; } return; }
            Vector3 to = Vector3.ProjectOnPlane(aim() - rb.position, Vector3.up);
            float steer = to.sqrMagnitude > 1f ? Vector3.SignedAngle(Vector3.ProjectOnPlane(car.transform.forward, Vector3.up), to, Vector3.up) / 25f : 0f;
            if (coast) { car.throttleInput = 0f; car.brakeInput = 0f; car.steerInput = Mathf.Clamp(steer, -1f, 1f); return; }
            float slow = hold - rb.linearVelocity.magnitude; car.throttleInput = Mathf.Clamp01(drive + slow * 0.4f); car.brakeInput = slow < -2f ? 0.2f : 0f; car.steerInput = Mathf.Clamp(steer, -1f, 1f); car.handbrakeInput = false;
        }

        IEnumerator Start()
        {
            born = Time.realtimeSinceStartup; noCard = SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null;
            if (noCard) gameObject.AddComponent<NoDraw>();
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = 60;
            bool city = KnockPlayCheck.place == "Charlotte";
            for (int i = 0; i < 20; i++) yield return new WaitForFixedUpdate();
            CityWorld world = null;
            if (city) { var mode = CityMode.Instance; car = mode != null ? mode.player : null; world = mode != null ? mode.world : null; }
            else
            {
                var rm = RaceManager.Instance; car = rm != null ? rm.playerCar : null;
                for (float w = Time.time; rm != null && rm.State == RaceManager.RaceState.Countdown && Time.time - w < 40f;) yield return null;
                if (rm != null) foreach (var c in rm.allCars) if (c != null && c != car) c.gameObject.SetActive(false);
            }
            if (car == null) { KnockPlayCheck.Check(false, "the place has a car"); KnockPlayCheck.Finish(); yield break; }
            rb = car.GetComponent<Rigidbody>(); car.manualMode = false;
            foreach (var mb in car.GetComponents<MonoBehaviour>()) if (mb is PlayerCarInput) mb.enabled = false;
            foreach (var sr in car.GetComponentsInChildren<StuckRecovery>(true)) sr.enabled = false;
            var temp = car.GetComponent<EngineTemp>(); if (temp != null) temp.enabled = false;
            KnockWorld.Knocked += OnKnocked; CollisionResponder.HitReported += OnHit;
            car.throttleInput = 0f; car.brakeInput = 1f;
            KnockPlayCheck.Line(KnockPlayCheck.place + ": " + car.name + ", " + rb.mass.ToString("0") + " kg");

            if (city) for (float w = Time.time; Time.time - w < 6f;) yield return null;   // the first tiles
            // the row as the exe has it, on before the place loads (nothing here has touched it yet): the same things must stand
            for (int i = 0; i < 400; i++) yield return null;
            KnockPlayCheck.Check(KnockWorld.On && KnockWorld.Instance != null, "the row is on by itself");
            int own = KnockWorld.Instance != null ? KnockWorld.Instance.Standing : 0;
            if (own > 0) KnockPlayCheck.Line("ON from the start: " + Counts(KnockWorld.Instance) + ", not to be read " + KnockWorld.Instance.Unreadable);
            // the row put on in the middle of a drive: what stands is found then and there
            KnockWorld.On = false; yield return null;
            KnockWorld.On = true;
            for (int i = 0; i < 400; i++) yield return null;
            var kw = KnockWorld.Instance;
            KnockPlayCheck.Line("ON in the middle of the drive: " + Counts(kw) + ", not to be read " + kw.Unreadable);
            KnockPlayCheck.Check(kw.Standing > 0, "the place has things that give way");
            KnockPlayCheck.Check(own == kw.Standing, "on from the start finds the same as put on later", own + " | " + kw.Standing);
            // what breaks off is drawn with the material it stood in (12-26: the road signs came off in the shops' atlas)
            { int same = 0, other = 0; string names = "";
              foreach (var t in kw.All())
              {
                  if (t.mesh == null || t.tileGo == null) continue;
                  foreach (var f in t.tileGo.GetComponentsInChildren<MeshFilter>(true))
                  {
                      if (f.sharedMesh != t.mesh) continue;
                      var m = f.GetComponent<MeshRenderer>().sharedMaterial; bool ok = m != null && t.mats != null && t.mats.Length > 0 && t.mats[0] == m;
                      if (ok) same++; else other++;
                      string n = t.kind + ": stands in " + (m != null ? m.name : "none") + ", loose in " + (t.mats != null && t.mats.Length > 0 && t.mats[0] != null ? t.mats[0].name : "none"); if (!names.Contains(n)) names += (names == "" ? "" : "; ") + n;
                      break;
                  }
              }
              KnockPlayCheck.Check(other == 0 && (same > 0 || !city), "each comes off in the material it stands in", same + " the same, " + other + " not (" + names + ")"); }

            Book(); KnockClock.Start(); KnockWorld.ResetCosts(); KnockPiece.Watch = true;
            var kinds = new List<KnockKind>();
            foreach (var n in KnockPlayCheck.Env("KNOCK_KINDS", city ? "Mailbox,StopSign,Bin,RoadSign" : "StageSign").Split(','))
                if (System.Enum.TryParse(n.Trim(), out KnockKind k)) kinds.Add(k);
            var spots = new Dictionary<KnockKind, List<Vector3>>();
            foreach (var k in kinds) spots[k] = Places(k);
            KnockPlayCheck.csv.AppendLine("kind,x,z,mph,where,hit_mph,after_mph,control_after_mph,lost_mph,rise_m,control_rise_m,rest_along_m,rest_side_m,piece_top_m,roll_deg,other_hits");
            foreach (var k in kinds)
            {
                KnockPlayCheck.Line(""); KnockPlayCheck.Line(k.ToString().ToUpper());
                bool any = false; bestBump = 9f; tried = 0;
                // KNOCK_AT: a place found by an earlier run ("StopSign:x,y,z,dx,dz|..."): nothing is searched for
                foreach (var r in KnockPlayCheck.Env("KNOCK_AT", "").Split('|'))
                    if (r.StartsWith(k + ":")) { var f = System.Array.ConvertAll(r.Substring(r.IndexOf(':') + 1).Split(','), x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)); bestFoot = new Vector3(f[0], f[1], f[2]); bestDir = new Vector3(f[3], 0f, f[4]).normalized; bestBump = 0f; }
                for (int looked = 0; looked < spots[k].Count && looked < 12 && bestBump > 0.035f; looked++) { yield return Go(world, spots[k][looked]); yield return Level(k, spots[k][looked]); }
                KnockPlayCheck.Line($"  {tried} looked at near its places");
                if (bestBump < 0.5f)
                {
                    yield return Go(world, bestFoot); Vector3 dir = bestDir;
                    if (kw.Nearest(k, bestFoot, 0.5f) == null)
                    {   // (its tile is still on its way, or the car came down on it: beside it, and up to a minute of waiting)
                        rb.isKinematic = true; car.TeleportTo(bestFoot + Vector3.up * 0.8f - dir * 14f, Quaternion.LookRotation(dir, Vector3.up)); if (world != null) world.EnsureRing(bestFoot, 1);
                        KnockWorld.On = false; yield return null; KnockWorld.On = true;
                        for (float w = Time.realtimeSinceStartup; kw.Nearest(k, bestFoot, 0.5f) == null && Time.realtimeSinceStartup - w < 60f;) yield return null;
                        rb.isKinematic = false;
                    }
                    var t = kw.Nearest(k, bestFoot, 0.5f);
                    if (t == null) { KnockPlayCheck.Check(false, "the levellest place stands again"); continue; }
                    KnockPlayCheck.Line($"  the levellest: its ground bends {bestBump * 100f:0} cm at most in 2 m, 26 m before it to 40 m behind it");
                    any = true; if (KnockPlayCheck.part != "pics") KnockPlayCheck.Line("  at (" + t.foot.ToString("0.0") + "), going " + dir.ToString("0.00"));
                    if (KnockPlayCheck.part == "pics") { yield return Pictures(k, t, dir); if (KnockPlayCheck.Env("KNOCK_OVER", "") == "1") { Time.captureFramerate = 0; yield return OverIt(k, t.foot, dir); } continue; }
                    if (KnockPlayCheck.part == "under") { yield return Under(k, t, dir); continue; }
                    if (KnockPlayCheck.part == "over") { yield return OverIt(k, t.foot, dir); if (world != null) yield return TrafficOver(k, t.foot, dir); else yield return Rival(k, t.foot, dir); continue; }
                    string only = KnockPlayCheck.Env("KNOCK_MPH", "");   // (4,20: these first hits and nothing else)
                    foreach (float mph in new[] { 4f, 10f, 20f, 40f, 70f, 110f })
                        foreach (float off in new[] { 0f, 0.62f })
                            if ((mph > 5f || off == 0f) && (only == "" || System.Array.IndexOf(only.Split(','), mph.ToString("0")) >= 0)) yield return Twice(k, t.foot, dir, mph, off);
                    if (only != "") { if (KnockPlayCheck.Env("KNOCK_BACK", "") == "1") yield return OverIt(k, t.foot, dir); continue; }
                    yield return OverIt(k, t.foot, dir);
                    if (world != null) { yield return TrafficOver(k, t.foot, dir); yield return AwayAndBack(world, k, t.foot, dir); }
                    else yield return Rival(k, t.foot, dir);
                }
                KnockPlayCheck.Check(any, "a " + k + " with an open way to it was driven at");
            }
            if (KnockPlayCheck.part == "table" && KnockPlayCheck.Env("KNOCK_MPH", "") == "") yield return Promises(kw, city, world);
            if (disturbed > 0) KnockPlayCheck.Line(disturbed + " drives done again because a car of the traffic got into them");
            var cs = new List<double>(costs); cs.Sort(); if (cs.Count > 0) KnockPlayCheck.Line($"cost of a hit on the main thread, {cs.Count} hits: the first {costs[0]:0.00} ms, the middle one {cs[cs.Count / 2]:0.00}, the worst after the first {(cs.Count > 1 ? costs.GetRange(1, costs.Count - 1).Max() : 0):0.00}");
            var book = car.GetComponent<CollisionResponder>().Damage; if (book != null) { int n = 0; foreach (var i in book.incidents) if (i.dents != null) n += i.dents.Count; KnockPlayCheck.Line($"in the car's book (VISUAL ONLY): {book.incidents.Count} hits, {n} creases, paint -{Paint(book):0.0}"); }
            if (KnockWorld.Clock != null) KnockPlayCheck.Line("(the milliseconds here are this thread's own work; the longest step was " + KnockWorld.WorstWallWhat + ")");
            KnockPlayCheck.Line("cost: the worst step " + KnockWorld.WorstStepMs.ToString("0.00") + " ms, the worst hit " + KnockWorld.WorstHitMs.ToString("0.00") + " ms (blanking " + KnockCut.WorstHideMs.ToString("0.000") + ", copying " + KnockCut.WorstCopyMs.ToString("0.000") + "; " + KnockWorld.WorstHitWhat + "), the worst step: " + KnockWorld.WorstStepWhat + "; steps under 0.05 / 0.1 / 0.2 / 0.5 / 1 / 2 / 5 ms / more: " + string.Join(" / ", KnockWorld.StepsOf) + ", " + (noCard ? "without a card" : "with a card"));
            KnockWorld.Knocked -= OnKnocked; CollisionResponder.HitReported -= OnHit;
            KnockPlayCheck.Finish();
        }

        void OnKnocked(KnockCar k, KnockThing t, KnockPiece p, float v, float lost)
        {
            if (k.car != car || hitThing != null) return;
            hitThing = t; hitPiece = p; hitV = v; hitLost = lost; hitAt = Time.fixedTime; costs.Add(KnockWorld.LastHitMs); KnockPlayCheck.hits.AppendLine($"{t.kind},{v * 2.23694f:0},{KnockWorld.LastHitMs:0.000},{KnockWorld.HitParts[0]:0.000},{KnockWorld.HitParts[1]:0.000},{KnockWorld.HitParts[2]:0.000},{KnockWorld.HitParts[3]:0.000},{KnockWorld.HitParts[4]:0.000}");
        }
        void OnHit(CollisionResponder who, float speed, bool hard, string what) { if (who != null && who.gameObject == car.gameObject && speed > 0.5f) { others++; othersWhat = what + " " + speed.ToString("0.0"); } }

        static string Counts(KnockWorld w)
        {
            var b = new StringBuilder(w.Standing + " stand");
            foreach (KnockKind k in System.Enum.GetValues(typeof(KnockKind))) { int n = w.CountOf(k); if (n > 0) b.Append(", " + n + " " + k); }
            return b.ToString();
        }

        /// <summary>Where the kind stands: the city's from the census of the bake (KNOCK_CENSUS), a stage's from what is found.</summary>
        List<Vector3> Places(KnockKind k)
        {
            var l = new List<Vector3>(); var from = car.transform.position; string c = KnockPlayCheck.Env("KNOCK_SPOTS", "");
            if (KnockPlayCheck.place == "Charlotte" && c.Length > 0 && File.Exists(c))
                foreach (var r in File.ReadAllLines(c)) { var f = r.Split(','); if (f.Length >= 4 && f[0] == k.ToString()) l.Add(new Vector3(float.Parse(f[1]), float.Parse(f[2]), float.Parse(f[3]))); }
            if (l.Count == 0) { var w = KnockWorld.Instance; for (int i = 0; i < 60; i++) { var t = w.Nearest(k, from + new Vector3(Random.Range(-900f, 900f), 0f, Random.Range(-900f, 900f)) * (KnockPlayCheck.place == "Charlotte" ? 1f : 4f), 6000f); if (t != null && !l.Contains(t.foot)) l.Add(t.foot); } }
            return l;
        }

        IEnumerator Go(CityWorld world, Vector3 at)
        {
            if ((at - car.transform.position).sqrMagnitude < 200f * 200f) yield break;
            aim = null;
            car.TeleportTo(at + Vector3.up * 1.2f, car.transform.rotation); rb.linearVelocity = Vector3.zero;
            for (int i = 0; i < 6; i++) yield return null;
            if (world != null) { rb.isKinematic = true; world.EnsureRing(at, 1); for (int i = 0; i < 90; i++) yield return null; rb.isKinematic = false; }
        }

        const int Ground = ~((1 << 2) | (1 << 9) | (1 << 10) | (1 << 11));

        int disturbed;
        float bestBump; Vector3 bestFoot, bestDir; int tried; readonly HashSet<Vector3> seenFeet = new HashSet<Vector3>();

        /// <summary>
        /// Of everything of the kind that stands within 280 m of here, 24 ways each: the line whose ground is the straightest (the most it
        /// bends over 2 m, both wheel tracks) with nothing solid on it. A car must be able to run it out at 70 mph, or the test shows the hill.
        /// </summary>
        IEnumerator Level(KnockKind k, Vector3 round)
        {
            int rays = 0; var y = new float[2, 34];
            foreach (var t in KnockWorld.Instance.All())
            {
                if (t.kind != k || (t.foot - round).sqrMagnitude > 280f * 280f || !seenFeet.Add(t.foot)) continue;
                tried++;
                Vector3 along = Vector3.zero; var map = CityMode.Instance != null && CityMode.Instance.world != null ? CityMode.Instance.world.Map : null;
                if (map != null && map.NearestRoadPoint(new Vector2(t.foot.x, t.foot.z), 30f, false, out int e, out float s, out _))
                { var p = map.edges[e].PointAt(Mathf.Max(0f, s - 3f)); var q = map.edges[e].PointAt(s + 3f); along = new Vector3(q.x - p.x, 0f, q.y - p.y).normalized; }
                for (int a = along == Vector3.zero ? 0 : -14; a < 24; a++)
                {
                    // (along its road both ways, a hair to either side of that; then every 15 degrees)
                    var d = a < 0 ? Quaternion.Euler(0f, (a < -7 ? 180f : 0f) + ((a + 14) % 7 - 3) * 2f, 0f) * along : Quaternion.Euler(0f, a * 15f, 0f) * Vector3.forward; var side = Vector3.Cross(Vector3.up, d); float bump = 0f;
                    for (int i = 0; i < 34 && bump < bestBump; i++)
                    {
                        for (int w = 0; w < 2; w++)
                        {
                            rays++;
                            if (!Physics.Raycast(t.foot + d * ((i - 13) * 2f) + side * (w == 0 ? -0.75f : 0.75f) + Vector3.up * 6f, Vector3.down, out var h, 14f, Ground, QueryTriggerInteraction.Ignore)) { bump = 9f; break; }
                            y[w, i] = h.point.y;
                            if (i > 1) bump = Mathf.Max(bump, Mathf.Abs(y[w, i] - 2f * y[w, i - 1] + y[w, i - 2]));
                            if (i > 0) { float up = Mathf.Abs(y[w, i] - y[w, i - 1]); if (up > 0.24f) bump = 9f; else bump = Mathf.Max(bump, up * 0.4f); }   // (a steady hill counts a little, never steeper than 12 %)
                        }
                        if (bump < 9f && Mathf.Abs(y[0, i] - y[1, i]) > 0.30f) bump = 9f;
                    }
                    if (bump >= bestBump) continue;
                    // the line itself is free: at the height of the hood, along the slope
                    Vector3 p0 = new Vector3(0f, (y[0, 0] + y[1, 0]) * 0.5f, 0f), from = t.foot - d * 26f; from.y = p0.y + 1.25f; bool free = true;
                    for (int i = 1; i < 34 && free; i++)
                    {
                        var to = t.foot + d * ((i - 13) * 2f); to.y = (y[0, i] + y[1, i]) * 0.5f + 1.25f;
                        if (Physics.SphereCast(from, 0.95f, (to - from).normalized, out var q, (to - from).magnitude, 1 << 9, QueryTriggerInteraction.Ignore) && q.collider.name != "Bin") free = false;
                        from = to;
                    }
                    if (!free) continue;
                    bestBump = bump; bestFoot = t.foot; bestDir = d;
                }
                if (rays > 20000) { rays = 0; yield return null; }
            }
        }

        /// <summary>A car of the traffic, in its lane at its own speed, over a thing that lies in its way.</summary>
        IEnumerator TrafficOver(KnockKind k, Vector3 foot, Vector3 dir)
        {
            KnockWorld.On = false; yield return null; KnockWorld.On = true;
            for (int i = 0; i < 60 && KnockWorld.Instance.Nearest(k, foot, 0.4f) == null; i++) yield return null;
            yield return Drive(foot, dir, 30f, 0f, true);
            if (hitPiece == null || CityTraffic.Instance == null) { KnockPlayCheck.Line("  traffic over it: NOT TESTED (no piece or no traffic)"); yield break; }
            var piece = hitPiece; float t0 = Time.time; rb.isKinematic = true; var had = new HashSet<Rigidbody>(); int met = 0, looked = 0;
            while (met < 2 && looked < 12 && Time.time - t0 < 150f)
            {
                Rigidbody other = null;
                CityTraffic.Instance.KnockLoose((b, x, off) => { if (!off && other == null && !had.Contains(b) && new Vector2(b.linearVelocity.x, b.linearVelocity.z).magnitude > 6f && (b.position - rb.position).magnitude > 12f) other = b; }, rb.position, 85f);
                if (other == null) { yield return new WaitForFixedUpdate(); continue; }
                had.Add(other); looked++;
                float High() => Physics.Raycast(other.position + Vector3.up * 0.5f, Vector3.down, out var h, 6f, Ground, QueryTriggerInteraction.Ignore) ? other.position.y - h.point.y : 0f;
                float lo = 9f, hi = -9f, lo2 = 9f, hi2 = -9f, near = 99f;
                for (int i = 0; i < 25; i++) { yield return new WaitForFixedUpdate(); float h = High(); lo = Mathf.Min(lo, h); hi = Mathf.Max(hi, h); }
                Vector3 g = other.linearVelocity; g.y = 0f; float v0 = g.magnitude; if (v0 < 4f) continue;
                Vector3 at = other.position + g.normalized * 7f;   // (just ahead of its nose: it stays in its lane that far)
                if (KnockPiece.Under(at, 3f, 6f, out var gr)) at.y = gr.point.y + 0.08f;
                KnockWorld.Instance.PutForTest(piece, at);
                for (int i = 0; i < 90; i++)
                {
                    yield return new WaitForFixedUpdate();
                    if (other == null || !other.gameObject.activeInHierarchy) break;
                    float h = High(); lo2 = Mathf.Min(lo2, h); hi2 = Mathf.Max(hi2, h); near = Mathf.Min(near, new Vector2(other.position.x - at.x, other.position.z - at.z).magnitude);
                }
                if (near > 0.7f) continue;   // (it went by beside it)
                met++; float moved = (piece.p - at).magnitude;
                KnockPlayCheck.Line($"  a car of the traffic over it at {v0 * 2.237f:0} mph: its height over the road moved {(hi2 - lo2) * 100f:0.0} cm (in the half second before {(hi - lo) * 100f:0.0}); the thing was pushed {moved:0.0} m");
                KnockPlayCheck.Check(hi2 - lo2 < hi - lo + 0.05f, "a car of the traffic does not jump on it");
                KnockPlayCheck.Check(moved > 0.2f, "and it pushes the thing");
            }
            rb.isKinematic = false;
            if (met == 0) KnockPlayCheck.Line($"  traffic over it: NOT TESTED ({looked} moving cars followed, none drove over it)");
        }

        /// <summary>A rival at the same sign: it knocks it down too, pays the same, does not leave the ground.</summary>
        IEnumerator Rival(KnockKind k, Vector3 foot, Vector3 dir)
        {
            var rm = RaceManager.Instance; CarController other = null;
            if (rm != null) foreach (var c in rm.allCars) if (c != null && c != rm.playerCar) { other = c; break; }
            if (other == null) { KnockPlayCheck.Line("  a rival: NOT TESTED (none in this race)"); yield break; }
            var mine = car; var mineRb = rb; mineRb.isKinematic = true; car.TeleportTo(foot + Vector3.up * 40f, car.transform.rotation);
            other.gameObject.SetActive(true); foreach (var a in other.GetComponents<MonoBehaviour>()) if (a is AIDriver) a.enabled = false;
            car = other; rb = other.GetComponent<Rigidbody>();
            for (int i = 0; i < 60; i++) yield return null;
            yield return Twice(k, foot, dir, 40f, 0f);
            car = mine; rb = mineRb; other.gameObject.SetActive(false); car.TeleportTo(foot + Vector3.up * 0.8f - dir * 25f, Quaternion.LookRotation(dir, Vector3.up)); rb.isKinematic = false;
        }

        /// <summary>The way it takes, step by step (KNOCK_OUT\knock_path.csv): why does it stop where it stops?</summary>
        void Trail(Vector3 foot, Vector3 dir, Vector3 side)
        {
            var p = hitPiece; if (p == null) return; var d = p.p - foot;
            KnockPlayCheck.trail.AppendLine($"{p.thing.kind},{drove},{Time.fixedTime - hitAt:0.00},{Vector3.Dot(d, dir):0.00},{Vector3.Dot(d, side):0.00},{d.y:0.00},{Vector3.Dot(p.v, dir):0.0},{p.v.y:0.0},{p.w.magnitude:0.0},{(p.onGround ? 1 : 0)},{(p.onRoad ? 1 : 0)},{p.walls},{Vector3.Dot(rb.position - foot, dir):0.00}");
        }
        string drove = "";

        struct Seen { public int inBody; public float deep; public string riseAt, inAt; public bool hit; public float v, after, lost, rise, along, sideM, top, roll; public int hits, walls; public string what, wall; }

        IEnumerator Twice(KnockKind kind, Vector3 foot, Vector3 dir, float mph, float off)
        {
            // (2 = the same hit with the form before, b71c4b8c: only for what goes into the body)
            var r = new Seen[3]; int runs = KnockPlayCheck.Env("KNOCK_BEFORE", "") == "1" ? 3 : 2;
            for (int on = 0; on < runs; on++)
            {
                KnockPiece.AtCurb = on != 2;
                // (a drive that a car of the traffic got into is driven again: it is the thing that is asked about)
                for (int go = 0; go < 5; go++)
                {
                    // (it stands before the thing when that is put up again: a car still rolling from the last drive took it from behind)
                    aim = null; rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; car.TeleportTo(foot + Vector3.up * 0.7f - dir * 9f, Quaternion.LookRotation(dir, Vector3.up));
                    KnockWorld.On = false; yield return null;
                    KnockWorld.On = on >= 1;
                    for (int i = 0; i < 3; i++) yield return null;
                    if (on >= 1) for (int i = 0; i < 900 && (KnockWorld.Instance == null || KnockWorld.Instance.Nearest(kind, foot, 0.4f) == null); i++) yield return null;   // (two tiles a frame are read after the row went on)
                    yield return Drive(foot, dir, mph, off, on >= 1);
                    r[on] = seen; if (seen.hits == 0) break;
                    disturbed++; for (int i = 0; i < 100; i++) yield return new WaitForFixedUpdate();
                }
            }
            KnockPiece.AtCurb = true;
            var a = r[1]; var c = r[0]; string where = off == 0f ? "head-on" : "corner";
            KnockPlayCheck.Line($"  {mph,3:0} mph {where,-8} hit at {a.v:0.0}, lost {a.lost:0.0} mph; 0.25 s later {a.after:0.0} (without it {c.after:0.0}); body rose {a.rise * 100f:0} cm (without {c.rise * 100f:0}); roll {a.roll:0.0} deg; " +
                                $"the thing: top {a.top:0.0} m, rests {a.along:0.0} m on, {a.sideM:+0.0;-0.0} m aside" + (a.walls > 0 ? $"; stopped {a.walls} times by {a.wall}" : "") + (a.inBody > 0 ? $"; an edge of it INSIDE THE BODY in {a.inBody} steps, {a.deep * 100f:0} cm in ({a.inAt})" : "; never inside the body") + (runs == 3 ? r[2].hit ? $" (b71c4b8c: {r[2].inBody} steps, {r[2].deep * 100f:0} cm in {r[2].inAt}; rests {r[2].along:0.0} m on, {r[2].sideM:+0.0;-0.0} aside)" : " (b71c4b8c: not struck)" : "") + (a.hits + c.hits > 0 ? $"; other hits {a.hits} (without {c.hits}) {a.what}" : ""));
            KnockPlayCheck.csv.AppendLine($"{kind},{foot.x:0.0},{foot.z:0.0},{mph:0},{where},{a.v:0.00},{a.after:0.00},{c.after:0.00},{a.lost:0.00},{a.rise:0.000},{c.rise:0.000},{a.along:0.0},{a.sideM:0.0},{a.top:0.00},{a.roll:0.0},{a.hits}");
            KnockPlayCheck.Check(a.hit, kind + " " + mph + " " + where + " was struck");
            if (!a.hit) yield break;
            if (a.rise > c.rise + 0.04f) KnockPlayCheck.Line($"    highest {a.riseAt} (without it {c.riseAt})");
            KnockPlayCheck.Check(a.rise < c.rise + 0.06f && a.roll < c.roll + 3f, "the car is not thrown up or turned over", $"{a.rise - c.rise:+0.00;-0.00} m, {a.roll - c.roll:+0.0;-0.0} deg");
            float more = (a.v - a.after) - (c.v - c.after); KnockPlayCheck.Check(more < a.lost + 2f, "the car is slowed by what it paid and no more", $"{more:0.0} mph more than the same stretch takes without it, paid {a.lost:0.0}");
            if (mph >= 20f) KnockPlayCheck.Check(a.lost > 0.9f, "it is felt", a.lost.ToString("0.0") + " mph");
        }

        /// <summary>It lies in the road and a car drives over it: the same line with it and without it.</summary>
        IEnumerator OverIt(KnockKind k, Vector3 foot, Vector3 dir)
        {
            KnockWorld.On = false; yield return null; KnockWorld.On = true; var kwNow = KnockWorld.Instance;
            for (int i = 0; i < 60 && kwNow.Nearest(k, foot, 0.4f) == null; i++) yield return null;
            yield return Drive(foot, dir, float.Parse(KnockPlayCheck.Env("KNOCK_FIRST", "30")), float.Parse(KnockPlayCheck.Env("KNOCK_FIRSTOFF", "0")), true);
            if (hitPiece == null) { KnockPlayCheck.Check(false, "a " + k + " lay on the ground to be driven over"); yield break; }
            var piece = hitPiece; Vector3 at = piece.p; var lay = piece.q; var asIs = (Vector3[])piece.pts.Clone(); var skin = piece.mesh != null && !piece.shell.kit ? piece.mesh.vertices : null;
            Vector3 edge = default, along = default, walk = default; bool got = false;
            yield return Curb(k, (a, b, c) => { edge = a; along = b; walk = c; got = true; });
            if (!got) KnockPlayCheck.Line("  at a curb: NOT TESTED (no straight curb with a free way along it near one)");
            else
            {
            KnockPlayCheck.Line($"  a curb at ({edge.x:0.0},{edge.y:0.0},{edge.z:0.0}), along {along.x:0.00},{along.z:0.00}");
            // dropped across it, its post from the road up onto the walk; it settles by itself; then along the curb with two wheels up, and from the road over it
            piece.pts = (Vector3[])asIs.Clone(); if (skin != null) piece.mesh.vertices = skin;
            Vector3 post = lay * Vector3.up; post.y = 0f; if (post.sqrMagnitude < 0.01f) post = walk;
            aim = null; rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; car.TeleportTo(edge - along * 25f + Vector3.up * 0.7f, Quaternion.LookRotation(along, Vector3.up));
            kwNow.DropForTest(piece, edge + Vector3.up * 0.75f, Quaternion.FromToRotation(post.normalized, walk) * lay);
            for (int i = 0; i < 500 && piece.moving; i++) yield return new WaitForFixedUpdate();
            Vector3 at2 = piece.p; var lay2 = piece.q;
            yield return Forms(k, piece, at2, lay2, asIs, skin, along, "across a curb, driven along it", false);
            yield return Forms(k, piece, at2, lay2, asIs, skin, walk, "across a curb, driven up over it", false);
            }
            yield return Back(k, piece, at, lay, asIs, skin, dir);
            // (last, because the drive without it puts the whole row off)
            yield return Forms(k, piece, at, lay, asIs, skin, dir, "where it lies", true);
            KnockPiece.GoesUnder = KnockPiece.AtCurb = true;
            aim = null; car.brakeInput = 1f; car.throttleInput = 0f;
        }

        /// <summary>The same thing from the same place in three forms: as in e52410cd (0), as in b71c4b8c (3), as now (1); then the way without it (2).</summary>
        IEnumerator Forms(KnockKind k, KnockPiece piece, Vector3 at, Quaternion lay, Vector3[] asIs, Vector3[] skin, Vector3 dir, string where, bool bare)
        {
            var kwNow = KnockWorld.Instance; var rise = new Dictionary<float, float>();
            foreach (var (mph, how) in new[] { (40f, 0), (40f, 3), (40f, 1), (70f, 0), (70f, 3), (70f, 1), (40f, 2), (70f, 2) })
            {
                if (how == 2 && !bare) continue;
                int tries = 0;
                again:   // (a drive that a car of the traffic got into is driven again)
                float up = 0f; int hits = 0;
                KnockPiece.GoesUnder = how != 0; KnockPiece.AtCurb = how == 1 || how == 2; rode = default;
                if (how == 2) { KnockWorld.On = false; yield return null; }
                else { kwNow.PutForTest(piece, at); piece.q = piece.q0 = lay; piece.Anew(); piece.pts = (Vector3[])asIs.Clone(); if (skin != null) piece.mesh.vertices = skin; piece.Show(1f); }
                Vector3 st = at - dir * 14f; if (Physics.Raycast(st + Vector3.up * 4f, Vector3.down, out var g, 9f, Ground)) st = g.point;
                rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; aim = null; coast = false; car.brakeInput = 1f; car.throttleInput = 0f;
                car.TeleportTo(st + Vector3.up * 0.55f, Quaternion.LookRotation(dir, Vector3.up));
                for (int i = 0; i < 45; i++) yield return new WaitForFixedUpdate();
                float rest = Over(); others = 0; hold = mph / 2.23694f; drive = mph * 0.005f; rb.linearVelocity = car.transform.forward * hold;
                Vector3 to = at + dir * 30f; aim = () => to;
                for (int i = 0; i < 3000f / mph; i++) { yield return new WaitForFixedUpdate(); up = Mathf.Max(up, Over() - rest); if (how != 2) { Rule(piece); Watch(k, piece, mph, how, i); } }
                hits = others; aim = null; car.brakeInput = 1f; car.throttleInput = 0f;
                if (hits > 0 && ++tries < 5) { for (int i = 0; i < 120; i++) yield return new WaitForFixedUpdate(); goto again; }
                if (how == 2)
                {
                    KnockPlayCheck.Line($"  the same road without it, {mph:0} mph: body rose {up * 100f:0.0} cm");
                    KnockPlayCheck.Check(rise[mph] < up + 0.03f, "nothing jumps when a car drives over it", $"{mph:0} mph"); continue;
                }
                for (int i = 0; i < 700 && piece.moving; i++) { yield return new WaitForFixedUpdate(); Rule(piece); Watch(k, piece, mph, how, 1000 + i); }
                KnockPlayCheck.Line($"  driven over {where}, {mph:0} mph, {(how == 0 ? "e52410cd" : how == 3 ? "b71c4b8c" : "now     ")}: {Rode1()}; as it lies {rode.lies:0.00} m; body rose {up * 100f:0.0} cm, contacts {hits}; kicked {(piece.p - at).magnitude:0.0} m further, {(piece.moving ? "STILL MOVING" : "at rest")}");
                File.WriteAllText(Path.Combine(KnockPlayCheck.dir, "knock_over_" + KnockPlayCheck.place + ".csv"), overs.ToString());
                if (how == 1 && hits > 0 && rode.through == 0) { rise[mph] = up; KnockPlayCheck.Line($"  NOT JUDGED: the car itself ran into something in all five drives  [{where}, {mph:0} mph]"); }
                else if (how == 1) { rise[mph] = up; KnockPlayCheck.Check(rode.steps > 0 && rode.top + rode.topOut > 0.02f && rode.through == 0 && rode.top < 0.55f && rode.own < (k == KnockKind.Mailbox ? 0.65f : k == KnockKind.Bin ? 1.5f : Mathf.Max(0.55f, rode.lies + 0.15f)) && !piece.moving, "run over: never inside the body, under 0.55 m while the car is over it, behind it under 0.55 m or at most 15 cm higher than it lay (a mailbox 0.65: it rolls about its post, its box stands that high; a bin 1.5, below the roof: too thick to go under, it is shoved and tumbles), and comes to rest", $"{where}, {mph:0} mph"); }
            }
        }

        /// <summary>Slowly over it, backwards over it, and forth and back again before it has come to rest (knock it down, stop, reverse).</summary>
        IEnumerator Back(KnockKind k, KnockPiece piece, Vector3 at, Quaternion lay, Vector3[] asIs, Vector3[] skin, Vector3 dir)
        {
            var kwNow = KnockWorld.Instance; float half = 2.2f;
            foreach (var (what, v0, v1) in new[] { ("forward at 4 mph", 1.8f, 0f), ("reversing at 4 mph", -1.8f, 0f), ("reversing at 12 mph", -5.4f, 0f), ("forward at 18 mph and back at once at 10", 8f, -4.5f) })
                foreach (int how in new[] { 3, 1 })
                {
                    int tries = 0;
                    again:
                    KnockPiece.GoesUnder = true; KnockPiece.AtCurb = how == 1; rode = default; others = 0;
                    kwNow.PutForTest(piece, at); piece.q = piece.q0 = lay; piece.Anew(); piece.pts = (Vector3[])asIs.Clone(); if (skin != null) piece.mesh.vertices = skin; piece.Show(1f);
                    Vector3 st = at - dir * Mathf.Sign(v0) * (half + 3f); if (Physics.Raycast(st + Vector3.up * 4f, Vector3.down, out var g, 9f, Ground)) st = g.point;
                    rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; aim = null; coast = true; hold = 0f; drive = 0f; car.brakeInput = 1f; car.throttleInput = 0f; car.steerInput = 0f;
                    car.TeleportTo(st + Vector3.up * 0.55f, Quaternion.LookRotation(dir, Vector3.up));
                    for (int i = 0; i < 45; i++) yield return new WaitForFixedUpdate();
                    float v = v0; car.brakeInput = 0f; float way = 0f;
                    for (int i = 0; i < 700 && way < 2f * half + 6f; i++)
                    {   // (its speed is given to it: the gearbox is not what is asked about)
                        Vector3 f = rb.rotation * Vector3.forward; f.y = 0f; f.Normalize();
                        rb.linearVelocity = f * v + Vector3.up * rb.linearVelocity.y; car.brakeInput = 0f;
                        yield return new WaitForFixedUpdate(); Rule(piece); Watch(k, piece, Mathf.Abs(v) * 2.237f, how, i); way += Mathf.Abs(v) * Time.fixedDeltaTime;
                        if (v1 != 0f && v == v0 && Vector3.Dot(rb.position - piece.p, dir) > half + 1.2f) { v = v1; way = -1f; }
                    }
                    car.brakeInput = 1f; rb.linearVelocity = Vector3.zero;
                    if (others > 0 && ++tries < 4) { for (int i = 0; i < 100; i++) yield return new WaitForFixedUpdate(); goto again; }
                    for (int i = 0; i < 500 && piece.moving; i++) { yield return new WaitForFixedUpdate(); Rule(piece); }
                    KnockPlayCheck.Line($"  {what}, {(how == 3 ? "b71c4b8c" : "now     ")}: {Rode1()}; as it lies {rode.lies:0.00} m; contacts {others}; {(piece.p - at).magnitude:0.0} m from where it lay, {(piece.moving ? "STILL MOVING" : "at rest")}");
                    if (how == 1) KnockPlayCheck.Check(rode.steps > 0 && rode.through == 0 && !piece.moving, "slowly and backwards over it: never inside the body", what);
                }
            KnockPiece.GoesUnder = KnockPiece.AtCurb = true; coast = false;
        }

        static readonly StringBuilder overs = new StringBuilder("kind,mph,form,step,x,z,middle_over_ground,post_up,ground_up,ground,speed,up_speed,car_x,car_z,through\n");
        /// <summary>Step by step: where it is and on what kind of ground.</summary>
        void Watch(KnockKind k, KnockPiece piece, float mph, int how, int step)
        {
            if (!piece.moving || !KnockPiece.Under(piece.p, 1.6f + piece.size, 40f, out var g)) return;
            overs.AppendLine($"{k},{mph:0},{(how == 0 ? "e524" : how == 3 ? "b71c" : "now")},{step},{piece.p.x:0.00},{piece.p.z:0.00},{piece.p.y - g.point.y:0.00},{(piece.q * Vector3.up).y:0.00},{g.normal.y:0.00},{g.collider.name.Replace(',', ' ')}/{g.collider.gameObject.layer},{piece.v.magnitude:0.0},{piece.v.y:0.0},{rb.position.x:0.00},{rb.position.z:0.00},{rode.through}");
        }

        /// <summary>He comes back later: on purpose it still lies where it slid to, and nothing stands where it stood.</summary>
        IEnumerator AwayAndBack(CityWorld world, KnockKind k, Vector3 foot, Vector3 dir)
        {
            KnockWorld.On = false; yield return null; KnockWorld.On = true;
            for (int i = 0; i < 60 && KnockWorld.Instance.Nearest(k, foot, 0.4f) == null; i++) yield return null;
            yield return Drive(foot, dir, 40f, 0f, true);
            var piece = hitPiece; if (piece == null) yield break;
            Vector3 lay = piece.p; long key = CityWorld.KnockKey(Mathf.FloorToInt(foot.x / 256f), Mathf.FloorToInt(foot.z / 256f)); var old = world.KnockTile(key);
            rb.isKinematic = true; car.TeleportTo(foot + new Vector3(3000f, 2f, 1500f), car.transform.rotation); Time.timeScale = 4f;
            float t0 = Time.time, real = Time.realtimeSinceStartup;
            while (Time.time - t0 < 62f && Time.realtimeSinceStartup - real < 150f) yield return null;
            Time.timeScale = 1f;
            for (int i = 0; i < 60; i++) yield return null;
            bool dropped = world.KnockTile(key) == null || world.KnockTile(key) != old, hid = piece.go != null && !piece.go.activeSelf;
            car.TeleportTo(foot + Vector3.up * 1.5f - dir * 12f, car.transform.rotation); world.EnsureRing(foot, 1);
            for (int i = 0; i < 400 && (world.KnockTile(key) == null || !KnockWorld.Instance.Blank(k, foot)); i++) yield return null;
            for (int i = 0; i < 20; i++) yield return null;
            rb.isKinematic = false;
            bool there = piece.go != null && piece.go.activeSelf && (piece.go.transform.position - lay).magnitude < 0.05f;
            KnockPlayCheck.Line($"  away for {Time.time - t0:0} s and back: its tile was {(dropped ? "dropped and stood up again" : "kept")}; the thing {(hid ? "was put away far off and " : "")}{(there ? "lies where it slid to" : "is NOT where it slid to")}");
            KnockPlayCheck.Check(there && KnockWorld.Instance.Blank(k, foot) && KnockWorld.Instance.Nearest(k, foot, 0.4f) == null, "back later: it still lies there and nothing stands in its place");
        }

        Seen seen;
        IEnumerator Drive(Vector3 foot, Vector3 dir, float mph, float off, bool on, bool pics = false, string name = "")
        {
            drove = mph.ToString("0") + (off == 0f ? "h" : "c"); seen = default; rode = default; coast = false; hitThing = null; hitPiece = null; others = 0; othersWhat = "";
            Vector3 side = Vector3.Cross(Vector3.up, dir); float v = mph / 2.23694f, run = Mathf.Clamp(v * 0.55f, 5f, 22f) + 2.5f;
            Vector3 st = foot - dir * run - side * off;
            if (Physics.Raycast(st + Vector3.up * 4f, Vector3.down, out var g, 9f, Ground)) st = g.point;
            aim = null; car.throttleInput = 0f; car.brakeInput = 1f; car.steerInput = 0f;
            rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
            car.TeleportTo(st + Vector3.up * 0.55f, Quaternion.LookRotation(dir, Vector3.up));
            for (int i = 0; i < 45; i++) yield return new WaitForFixedUpdate();
            rb.linearVelocity = car.transform.forward * v; drive = Mathf.Clamp01(0.10f + mph * 0.003f); hold = v;
            foreach (var w in car.GetComponentsInChildren<Rigidbody>()) if (w != rb) w.linearVelocity = rb.linearVelocity;
            aim = () => foot + dir * 30f - side * off;
            float t0 = Time.fixedTime, cross = -1f, over = 0f; var box = car.GetComponent<CarBody>() != null ? car.GetComponent<CarBody>().box : car.GetComponentInChildren<BoxCollider>();
            float half = box.size.z * 0.5f * box.transform.lossyScale.z, rest = Over();
            int shot = 0;
            for (int i = 0; i < 400; i++)
            {
                yield return new WaitForFixedUpdate();
                float ahead = Vector3.Dot(foot - rb.position, dir);
                if (pics && shot == 0 && ahead < half + 5f) { shot++; yield return Take(name + "_1_before"); }
                if (cross < 0f && (on ? hitThing != null : ahead < half + v * 0.02f)) { cross = Time.fixedTime; hold = 0f; drive = 0f; coast = true; if (!on) seen.v = rb.linearVelocity.magnitude * 2.23694f; }
                if (cross >= 0f)
                {
                    if (hitPiece != null)
                    {
                        Trail(foot, dir, side); if (on) Rule(hitPiece);
                        int st0 = Mathf.RoundToInt((Time.fixedTime - cross) / Time.fixedDeltaTime);
                        if (on && ruler != null && KnockPlayCheck.Env("KNOCK_INSIDE", "") == "1" && (mph < 5f || off != 0f && mph < 80f) && st0 % 6 == 1 && st0 < 32)
                        {   // (where its touch points stand in the car's box)
                            var sb = new StringBuilder($"      step {st0}, by {(hitPiece.by == rb ? "it" : hitPiece.by == null ? "nobody" : "another")}, under {hitPiece.under != null}, box {ruler.half.x:0.00} {ruler.half.y:0.00} {ruler.half.z:0.00}, {hitPiece.pts.Length} points, foot {hitPiece.q * Vector3.up:0.00}, v {hitPiece.v:0.00}, inside so far {rode.through}/{rode.deep * 100f:0}:");
                            foreach (var a in hitPiece.pts) { Vector3 l = Quaternion.Inverse(ruler.rot) * (hitPiece.p + hitPiece.q * a - ruler.pos); if (l.z < ruler.half.z + 0.1f && Mathf.Abs(l.x) < ruler.half.x + 0.3f) sb.Append($" ({l.x:0.00} {l.y:0.00} {l.z:0.00} top {ruler.Top(l.z, out _):0.00})"); }
                            KnockPlayCheck.Line(sb.ToString());
                        }
                    }
                    float q = Time.fixedTime - cross;
                    { float o = Over() - rest; if (o > over || seen.riseAt == null) { over = Mathf.Max(over, o); Vector3 w = rb.position - foot; seen.riseAt = $"{Vector3.Dot(w, dir):0.0} m on, {Vector3.Dot(w, side):+0.00;-0.00} m aside, the ground there {rb.position.y - Over() - foot.y:+0.00;-0.00} m, {q:0.00} s after"; } }
                    seen.roll = Mathf.Max(seen.roll, Vector3.Angle(car.transform.up, Vector3.up));
                    if (seen.after == 0f && q >= 0.25f) seen.after = rb.linearVelocity.magnitude * 2.23694f;
                    if (pics) foreach (var (s, at, n) in Moments) if (shot == s && q >= at) { shot++; yield return Take(name + n); }
                    if (q > (pics ? 1.4f : 0.6f)) break;
                }
                else if (Time.fixedTime - t0 > 8f) break;
                if (cross < 0f && ahead < -3f) break;
            }
            seen.rise = over; seen.hits = others; seen.what = othersWhat; seen.inBody = rode.through; seen.deep = rode.deep; seen.inAt = rode.at;
            if (on && hitThing == null)
            {
                var near = new StringBuilder(); foreach (var c in Physics.OverlapSphere(foot + Vector3.up * 0.4f, 0.6f, ~0, QueryTriggerInteraction.Ignore)) near.Append(" ").Append(c.name).Append("/").Append(c.gameObject.layer);
                KnockPlayCheck.Line($"    (not struck: its nose stopped {Vector3.Dot(foot - rb.position, dir) - half:0.00} m before the foot, {rb.linearVelocity.magnitude * 2.237f:0.0} mph, its middle {Vector3.Dot(rb.position - foot, side):+0.00;-0.00} m aside (wanted {-off:+0.00;-0.00}), {others} touches of the traffic; the thing stands {(KnockWorld.Instance.Nearest(KnockKind.Mailbox, foot, 0.4f) ?? KnockWorld.Instance.Nearest(KnockKind.StopSign, foot, 0.4f) ?? KnockWorld.Instance.Nearest(KnockKind.StageSign, foot, 0.4f) ?? KnockWorld.Instance.Nearest(KnockKind.RoadSign, foot, 0.4f)) != null}; colliders at the foot:{near})");
            }
            aim = null; car.throttleInput = 0f; car.brakeInput = 1f; car.steerInput = 0f;
            if (!on || hitThing == null) yield break;
            seen.hit = true; seen.v = hitV * 2.23694f; seen.lost = hitLost * 2.23694f;
            for (int i = 0; i < 700 && hitPiece != null && hitPiece.moving; i++) { yield return new WaitForFixedUpdate(); Trail(foot, dir, side); }
            if (hitPiece != null)
            {
                seen.walls = hitPiece.walls; seen.wall = hitPiece.wall;
                Vector3 d = hitPiece.p - foot; seen.along = Vector3.Dot(d, dir); seen.sideM = Vector3.Dot(d, side); seen.top = hitPiece.highest;
                if (hitPiece.moving) KnockPlayCheck.Check(false, "the thing came to rest", "still " + hitPiece.v.magnitude.ToString("0.0") + " m/s");
            }
            if (pics) { yield return Take(name + "_6_after"); yield return Take(name + "_7_rest", hitPiece != null ? hitPiece.p : foot, dir); }
        }
        static readonly (int, float, string)[] Moments = { (1, 0.02f, "_2_hit"), (2, 0.12f, "_3_moment"), (3, 0.35f, "_4_later"), (4, 0.9f, "_5_away") };

        /// <summary>
        /// THE MEASURE (coordinator, 12-26: a check that passes a sign standing in the cabin is worth nothing). At every step within 5 m
        /// of the car: every corner of what is DRAWN over the ground under the car's four wheels (its slope along the car, not aside),
        /// and whether an edge of it runs through the body between floor and skin.
        /// </summary>
        struct Rode { public float top, topOut, inside, lies, own, deep; public int steps, through; public string at; }
        Rode rode; KnockCar ruler; KnockPiece ruled; int[] edges; string rulesBy = "";
        void Rule(KnockPiece piece)
        {
            var filter = piece.shell.filter; var mesh = filter.sharedMesh; bool open = mesh != null && mesh.isReadable; var verts = open ? mesh.vertices : (Vector3[])piece.pts.Clone();
            if (ruled != piece)
            {
                ruled = piece; rulesBy = open ? "" : " (by its touch points: its mesh is closed to reading)"; var tri = open ? mesh.triangles : new int[0]; var seenE = new HashSet<long>(); var e = new List<int>();
                for (int i = 0; i < tri.Length; i += 3) for (int j = 0; j < 3; j++) { int a = tri[i + j], b = tri[i + (j + 1) % 3]; if (seenE.Add(((long)Mathf.Min(a, b) << 32) | (uint)Mathf.Max(a, b))) { e.Add(a); e.Add(b); } }
                if (!open) for (int a = 0; a < verts.Length; a++) for (int b = a + 1; b < verts.Length; b++) { e.Add(a); e.Add(b); }
                edges = e.ToArray();
            }
            var box = car.GetComponent<CarBody>() != null ? car.GetComponent<CarBody>().box : car.GetComponentInChildren<BoxCollider>();
            if (ruler == null || ruler.rb != rb) ruler = new KnockCar { rb = rb, tr = box.transform, box = box, car = car };
            KnockWorld.Pose(ruler, Time.fixedDeltaTime);
            if ((piece.p - ruler.pos).magnitude > 5f + ruler.half.z) return;
            Vector3 f = ruler.rot * Vector3.forward, s = ruler.rot * Vector3.right, ff = new Vector3(f.x, 0f, f.z).normalized; float wz = ruler.half.z * 0.6f, wx = ruler.half.x * 0.8f, front = 0f, rear = 0f;
            for (int c = 0; c < 4; c++) { if (!KnockPiece.Under(ruler.pos + ruler.rot * new Vector3(0f, 0.15f - ruler.half.y, 0f) + f * (c < 2 ? wz : -wz) + s * (c % 2 == 0 ? wx : -wx), 0f, 6f, out var g)) return; if (c < 2) front += g.point.y * 0.5f; else rear += g.point.y * 0.5f; }
            float Ground4(Vector3 b) => (front + rear) * 0.5f + (front - rear) / (2f * wz) * Vector3.Dot(b - ruler.pos, ff);
            var m = Matrix4x4.TRS(piece.p, piece.q, Vector3.one) * (open ? piece.tr.worldToLocalMatrix * filter.transform.localToWorldMatrix : Matrix4x4.identity); var inv = Quaternion.Inverse(ruler.rot);
            float top = 0f, inside = 0f, own = 0f; bool under = false;
            for (int i = 0; i < verts.Length; i++) { verts[i] = m.MultiplyPoint3x4(verts[i]); Vector3 l = inv * (verts[i] - ruler.pos); if (Mathf.Abs(l.x) < ruler.half.x && Mathf.Abs(l.z) < ruler.half.z) under = true; top = Mathf.Max(top, verts[i].y - Ground4(verts[i])); if (i % 3 == 0 && KnockPiece.Under(verts[i], 0.4f, 9f, out var u)) own = Mathf.Max(own, verts[i].y - u.point.y); }
            for (int i = 0; i < edges.Length; i += 2)
            {
                Vector3 a = verts[edges[i]], b = verts[edges[i + 1]]; int n = 1 + (int)((b - a).magnitude / 0.05f);
                for (int j = 0; j <= n; j++)
                {
                    Vector3 c = Vector3.Lerp(a, b, (float)j / n), l = inv * (c - ruler.pos);
                    if (Mathf.Abs(l.x) > ruler.half.x - 0.06f || Mathf.Abs(l.z) > ruler.half.z - 0.08f || l.y > ruler.Top(l.z, out _) - 0.06f) continue;
                    float h = c.y - Ground4(c); if (h > 0.40f) { inside = Mathf.Max(inside, h); float d = Mathf.Min(ruler.half.x - Mathf.Abs(l.x), ruler.half.z - Mathf.Abs(l.z), ruler.Top(l.z, out _) - l.y); if (d > rode.deep) { rode.deep = d; float z = l.z / ruler.half.z; rode.at = $"{(z > 0.36f ? "hood" : z > 0.04f ? "windshield" : z > -0.42f ? "roof" : z > -0.72f ? "rear window" : "trunk")}, {h:0.00} m up, {(ruler.Top(l.z, out _) - l.y) * 100f:0} cm below its top, {(ruler.half.x - Mathf.Abs(l.x)) * 100f:0} cm in from its side, step {rode.steps}"; } }
                }
            }
            if (rode.steps == 0) rode.lies = top; rode.steps++; if (inside > 0f) rode.through++; rode.inside = Mathf.Max(rode.inside, inside);
            if (!piece.moving) return;   // (as it lay before the car came)
            if (under) rode.top = Mathf.Max(rode.top, top); else { rode.topOut = Mathf.Max(rode.topOut, top); rode.own = Mathf.Max(rode.own, own); }
        }
        string Rode1() => $"highest corner over the ground under the wheels {rode.top:0.00} m while over it, {rode.topOut:0.00} beside or behind it, there {rode.own:0.00} over the ground below it ({rode.steps} steps within 5 m), {(rode.through == 0 ? "never inside the body" : "INSIDE THE BODY in " + rode.through + " steps, up to " + rode.inside.ToString("0.00") + " m high and " + (rode.deep * 100f).ToString("0") + " cm in (" + rode.at + ")")}{rulesBy}";

        /// <summary>A straight curb near a thing of this kind with a free way along it: its edge, the way along it, the way up onto the walk.</summary>
        IEnumerator Curb(KnockKind k, System.Action<Vector3, Vector3, Vector3> found)
        {
            int looked = 0, steps = 0, straights = 0, banks = 0;
            float H(Vector3 a) => KnockPiece.Under(a, 2f, 6f, out var g) ? g.point.y : float.NaN;
            // it rises 5 to 25 cm within half a metre at a, going the way up, and is level before and after
            bool Step(Vector3 a, Vector3 up, out float s, out float y, float wide = 0.65f) { s = y = 0f; for (float x = -wide; x <= wide; x += 0.1f) { float lo = H(a + up * (x - 0.25f)), hi = H(a + up * (x + 0.25f)); if (hi - lo > 0.05f && hi - lo < 0.25f && Mathf.Abs(H(a + up * (x - 0.8f)) - lo) < 0.06f && Mathf.Abs(H(a + up * (x + 0.8f)) - hi) < 0.06f) { s = x; y = hi; return true; } } return false; }
            // (near one of its own kind, or else near any other: what is asked is what the thing does at a curb, not where it stood)
            bool Free(Vector3 a, Vector3 go, Vector3 aside, float back, float on) => !Physics.CapsuleCast(a - go * back + Vector3.up * 1.2f - aside * 0.2f, a - go * back + Vector3.up * 1.2f + aside * 0.2f, 0.75f, go, back + on, Ground, QueryTriggerInteraction.Ignore)
                && !Physics.CapsuleCast(a - go * back + Vector3.up * 0.75f - aside * 0.6f, a - go * back + Vector3.up * 0.75f + aside * 0.6f, 0.4f, go, back + on, Ground, QueryTriggerInteraction.Ignore);
            // (the gentlest way up behind the walk: at one place a bank threw the car itself 94 cm up)
            float Bank(Vector3 a, Vector3 go) { float most = 0f, y = H(a + go * 0.5f); for (float d = 1f; d <= 9f; d += 0.5f) { float h = H(a + go * d); if (float.IsNaN(h)) return 9f; most = Mathf.Max(most, Mathf.Abs(h - y)); y = h; } return most; }
            float best = 9f; Vector3 bestA = default, bestAl = default, bestUp = default;
            for (int any = 0; any < 2; any++) foreach (var t in KnockWorld.Instance.All())
            {
                if (any == 1 && best < 0.2f) break;
                if ((t.kind != k) != (any == 1) || t.down) continue;
                for (int i = 0; i < 16; i++)
                {
                    Vector3 up = Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward;
                    for (float d = 0f; d < 6f; d += 0.6f)
                    {
                        Vector3 a = t.foot - up * d; if (!Step(a, up, out float s, out float y)) continue; steps++;
                        a += up * s; a.y = y; Vector3 al = Vector3.Cross(Vector3.up, up), upHere = up; bool line = true;
                        // turned along the edge itself: by its two sides 1.5 m on, then 6 m on
                        foreach (float reach in new[] { 1.5f, 6f }) { if (!Step(a + al * reach, up, out float sa, out _, 0.9f) || !Step(a - al * reach, up, out float sb, out _, 0.9f)) { line = false; break; } al = (al * (2f * reach) + up * (sa - sb)).normalized; up = Vector3.Cross(al, Vector3.up); }
                        if (!line) { up = upHere; if (++looked % 40 == 0) yield return null; continue; } bool straight = true; int sgn = 0;
                        for (float z = -12f; z <= 12f && straight; z += 3f) { Vector3 b = a + al * z; if (!Step(b, up, out float s2, out _) || Mathf.Abs(s2) > 0.45f) straight = false; }
                        if (straight) straights++; if (straight) foreach (int side in new[] { 1, -1 }) if (Free(a, al * side, up, 16f, 20f) && Free(a, up, al, 15f, 9f)) { sgn = side; banks++; }
                        if (sgn == 0) { up = upHere; if (++looked % 40 == 0) yield return null; continue; }
                        float bank = Bank(a, up); if (bank < best) { best = bank; bestA = a; bestAl = al * sgn; bestUp = up; }
                        up = upHere; if (++looked % 40 == 0) yield return null;
                    }
                }
            }
            if (steps == 0) foreach (var t in KnockWorld.Instance.All()) if (t.kind == k && !t.down) { for (int i = 0; i < 8; i++) { Vector3 u = Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward; var line = new StringBuilder(); for (float d = 0f; d < 6f; d += 0.25f) line.Append(((H(t.foot + u * d) - t.foot.y) * 100f).ToString("0")).Append(' '); KnockPlayCheck.Line($"    (cm over the foot at {t.foot.x:0},{t.foot.z:0}, {i * 45} degrees, every 25 cm: {line})"); } break; }
            if (best < 1f) found(bestA, bestAl, bestUp);
            KnockPlayCheck.Line($"  (curbs near one: {steps} edges, {straights} of them straight, {banks} free; behind the walk it rises {best * 100f:0} cm in half a metre at most)");
        }

        /// <summary>How high the car's body stands over the ground under it.</summary>
        float Over() => Physics.Raycast(rb.position + Vector3.up * 0.5f, Vector3.down, out var h, 12f, Ground & ~(1 << car.gameObject.layer), QueryTriggerInteraction.Ignore) ? rb.position.y - h.point.y : 0f;

        IEnumerator Pictures(KnockKind k, KnockThing t, Vector3 dir)
        {
            Time.captureFramerate = 50;
            KnockWorld.On = true;
            foreach (var f in FindObjectsByType<FpsOverlay>(FindObjectsSortMode.None)) f.gameObject.SetActive(false);
            ChaseCamera.PreviewView(ChaseCamera.View.Chase);
            float mph = float.Parse(KnockPlayCheck.Env("KNOCK_MPH", "40"));
            Book();
            // (the first frames of an editor show a wet sheen that is not there: thrown away)
            aim = null; rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; car.TeleportTo(t.foot + Vector3.up * 0.7f - dir * 20f, Quaternion.LookRotation(dir, Vector3.up));
            for (int i = 0; i < 40; i++) yield return null;
            for (int i = 0; i < 3; i++) yield return Take("throwaway");
            yield return Drive(t.foot, dir, mph, float.Parse(KnockPlayCheck.Env("KNOCK_OFF", "0.35")), true, true, KnockPlayCheck.place + "_" + k + "_" + mph.ToString("0"));
            KnockPlayCheck.Line($"  {mph:0} mph: hit {seen.hit}, lost {seen.lost:0.0} mph, the thing rests {seen.along:0.0} m on, {seen.sideM:+0.0;-0.0} m aside, top {seen.top:0.0} m; at ({t.foot.x:0},{t.foot.z:0})");
            if (hitPiece != null)
            {   // and over it where it lies
                var piece = hitPiece; string name0 = KnockPlayCheck.place + "_" + k + "_" + mph.ToString("0"); Vector3 lay = piece.p; var lie = piece.q; var asIs = (Vector3[])piece.pts.Clone(); var skin = piece.mesh != null && !piece.shell.kit ? piece.mesh.vertices : null;
                // KNOCK_FORMS: the same sign from the same place, as in e52410cd, as in b71c4b8c, as now
                foreach (string form in KnockPlayCheck.Env("KNOCK_FORMS", "now").Split(','))
                {
                string name = form == "now" ? name0 : name0 + "_" + form; Vector3 st = lay - dir * 14f; int how = form == "e524" ? 0 : form == "b71c" ? 3 : 1;
                KnockPiece.GoesUnder = how != 0; KnockPiece.AtCurb = how == 1; rode = default;
                KnockWorld.Instance.PutForTest(piece, lay); piece.q = piece.q0 = lie; piece.Anew(); piece.pts = (Vector3[])asIs.Clone(); if (skin != null) piece.mesh.vertices = skin; piece.Show(1f);
                if (Physics.Raycast(st + Vector3.up * 4f, Vector3.down, out var g, 9f, Ground)) st = g.point;
                aim = null; coast = false; car.brakeInput = 1f; car.throttleInput = 0f; rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
                car.TeleportTo(st + Vector3.up * 0.55f, Quaternion.LookRotation(dir, Vector3.up));
                for (int i = 0; i < 90; i++) yield return new WaitForFixedUpdate();
                yield return Take(name + "_8_lying_ahead");
                hold = mph / 2.23694f; drive = 0.2f; rb.linearVelocity = car.transform.forward * hold; aim = () => lay + dir * 30f;
                for (int i = 0; i < 100 && Vector3.Dot(lay - rb.position, dir) > 0.4f; i++) { yield return new WaitForFixedUpdate(); Rule(piece); Watch(k, piece, mph, how, i); }
                yield return Take(name + "_9_over");
                for (int i = 0; i < 10; i++) { yield return new WaitForFixedUpdate(); Rule(piece); Watch(k, piece, mph, how, 200 + i); if (i == 4) yield return Take(name + "_9a_under"); }
                yield return Take(name + "_9b_out");
                for (int i = 0; i < 8; i++) { yield return new WaitForFixedUpdate(); Rule(piece); Watch(k, piece, mph, how, 300 + i); }
                yield return Take(name + "_10_behind");
                for (int i = 0; i < 40; i++) { yield return new WaitForFixedUpdate(); Rule(piece); Watch(k, piece, mph, how, 400 + i); }
                aim = null; car.brakeInput = 1f; car.throttleInput = 0f;
                KnockPlayCheck.Line($"  PICTURED {form}, {mph:0} mph: {Rode1()}");
                File.WriteAllText(Path.Combine(KnockPlayCheck.dir, "knock_over_" + KnockPlayCheck.place + ".csv"), overs.ToString());
                if (how == 1) KnockPlayCheck.Check(rode.steps > 0 && rode.through == 0 && rode.top < 0.55f && rode.own < 0.65f, "run over it stays out of the body and low", "pictured");
                for (int i = 0; i < 300 && piece.moving; i++) yield return new WaitForFixedUpdate();
                }
                KnockPiece.GoesUnder = KnockPiece.AtCurb = true;
            }
            for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
            yield return Take(KnockPlayCheck.place + "_" + k + "_" + mph.ToString("0") + "_11_front", rb.position, -car.transform.forward + car.transform.right * 0.45f);
            var L = car.GetComponent<CollisionResponder>().Damage; int dents = 0; if (L != null) foreach (var inc in L.incidents) dents += inc.dents != null ? inc.dents.Count : 0;
            KnockPlayCheck.Line("  in the car's book: " + (L == null ? "none" : L.incidents.Count + " hits, " + dents + " creases, paint -" + Paint(L).ToString("0.0")));
            Time.captureFramerate = 0;
        }

        /// <summary>
        /// Pictures of a thing under the car and behind it, from his chase camera and from low beside the car in the same instant. KNOCK_RUNS:
        /// the speeds in mph (-5: in reverse), with ":b71c" as it was in PC145.
        /// </summary>
        IEnumerator Under(KnockKind k, KnockThing t, Vector3 dir)
        {
            Time.captureFramerate = 50; KnockWorld.On = true; float half = 2.05f; Vector3 aside = Vector3.Cross(Vector3.up, dir);
            foreach (var f in FindObjectsByType<FpsOverlay>(FindObjectsSortMode.None)) f.gameObject.SetActive(false);
            ChaseCamera.PreviewView(ChaseCamera.View.Chase); Book();
            aim = null; rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; car.TeleportTo(t.foot + Vector3.up * 0.7f - dir * 20f, Quaternion.LookRotation(dir, Vector3.up));
            for (int i = 0; i < 40; i++) yield return null;
            for (int i = 0; i < 3; i++) yield return Take("throwaway");
            yield return Drive(t.foot, dir, 40f, float.Parse(KnockPlayCheck.Env("KNOCK_OFF", "0.35")), true);
            aim = null; car.brakeInput = 1f; car.throttleInput = 0f; if (hitPiece == null) { KnockPlayCheck.Check(false, "a " + k + " lay on the ground for its picture"); yield break; }
            var piece = hitPiece; for (int i = 0; i < 500 && piece.moving; i++) yield return new WaitForFixedUpdate();
            Vector3 lay = piece.p; var lie = piece.q; var asIs = (Vector3[])piece.pts.Clone(); var skin = piece.mesh != null && !piece.shell.kit ? piece.mesh.vertices : null;
            KnockPlayCheck.Line($"  it lies at ({lay.x:0.0},{lay.y:0.0},{lay.z:0.0}), {Vector3.Dot(lay - t.foot, dir):0.0} m on");
            foreach (string run in KnockPlayCheck.Env("KNOCK_RUNS", "5,40,70,-5").Split(','))
            {
                bool old = run.EndsWith(":b71c"); float mph = float.Parse(old ? run.Substring(0, run.Length - 5) : run), v = mph / 2.23694f, sign = Mathf.Sign(v);
                string name = $"{KnockPlayCheck.place}_{k}_{(mph < 0f ? "reverse" : "")}{Mathf.Abs(mph):0}{(old ? "_PC145" : "")}";
                KnockPiece.GoesUnder = true; KnockPiece.AtCurb = !old; rode = default; others = 0;
                KnockWorld.Instance.PutForTest(piece, lay); piece.q = piece.q0 = lie; piece.Anew(); piece.pts = (Vector3[])asIs.Clone(); if (skin != null) piece.mesh.vertices = skin; piece.Show(1f);
                float away = Mathf.Abs(mph) < 20f ? half + 2.5f : 13f; Vector3 st = lay - dir * (sign * away); if (Physics.Raycast(st + Vector3.up * 4f, Vector3.down, out var g, 9f, Ground)) st = g.point;
                aim = null; coast = true; hold = 0f; drive = 0f; car.brakeInput = 1f; car.throttleInput = 0f; car.steerInput = 0f; rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
                car.TeleportTo(st + Vector3.up * 0.55f, Quaternion.LookRotation(dir, Vector3.up));
                for (int i = 0; i < 80; i++) yield return new WaitForFixedUpdate();
                if (!old && mph == 40f) yield return Both(name + "_1_ahead", aside);
                int shot = 0; float way = 0f;
                for (int i = 0; i < 400 && shot < 3; i++)
                {
                    Vector3 f = rb.rotation * Vector3.forward; f.y = 0f; f.Normalize(); rb.linearVelocity = f * v + Vector3.up * rb.linearVelocity.y; car.brakeInput = 0f;
                    yield return new WaitForFixedUpdate(); Rule(piece); way += Mathf.Abs(v) * Time.fixedDeltaTime;
                    // (by the car's way: what is shoved ahead never comes under it)
                    if (shot == 0 && way > away - half * 0.35f) { shot++; yield return Both(name + "_2_under", aside); }
                    else if (shot == 1 && way > away + half * 0.75f) { shot++; yield return Both(name + "_3_out", aside); }
                    else if (shot == 2 && way > away + half + 3.2f) { shot++; yield return Both(name + "_4_behind", aside); }
                }
                car.brakeInput = 1f; rb.linearVelocity = Vector3.zero;
                KnockPlayCheck.Line($"  PICTURED {name}: {Rode1()}; contacts {others}");
                if (!old) KnockPlayCheck.Check(rode.steps > 0 && rode.through == 0, "never inside the body", name);
                for (int i = 0; i < 200 && piece.moving; i++) yield return new WaitForFixedUpdate();
            }
            KnockPiece.GoesUnder = KnockPiece.AtCurb = true; coast = false; Time.captureFramerate = 0;
        }

        /// <summary>His camera and one low beside the car, in one instant.</summary>
        IEnumerator Both(string name, Vector3 aside)
        {
            if (late == null) late = new GameObject("KnockLate").AddComponent<Late>();
            Vector3 c = rb.position; foreach (float s in new[] { 1f, -1f }) if (!Physics.Linecast(c + Vector3.up * 0.9f, c + Vector3.up * 0.9f + aside * (s * 6.5f), Ground)) { aside *= s; break; }
            bool done = false; late.todo = () => { try { Shot(name, null, default); Shot(name + "_side", rb.position, -aside, 5.6f, 0.75f); } finally { done = true; } };
            while (!done) yield return null;
        }

        /// <summary>The book of damage a free drive keeps (ArcadeDamage.Arm's own), so that what the hit leaves on the car is seen.</summary>
        void Book()
        {
            var resp = car.GetComponent<CollisionResponder>(); if (resp == null || resp.Damage != null) return;
            var L = new DamageLedger(car, resp, false, 1226) { LookOnly = true };
            resp.Damage = L; DamageLook.Attach(car, L, true);
        }
        static float Paint(DamageLedger L) { float p = 0f; foreach (var i in L.incidents) p += i.outcome.paintLoss; return p; }

        IEnumerator Take(string name, Vector3? look = null, Vector3 dir = default)
        {
            if (late == null) late = new GameObject("KnockLate").AddComponent<Late>();
            bool done = false; late.todo = () => { try { Shot(name, look, dir); } finally { done = true; } };
            while (!done) yield return null;
        }

        void Shot(string name, Vector3? look, Vector3 dir, float back = 6.5f, float up = 2.2f)
        {
            var cam = Camera.main; string to = KnockPlayCheck.Env("PSX_SHOT_DIR", "");
            if (noCard)
            {   // a rehearsal: where everything would be
                string w = "none"; if (hitPiece != null) { var d = hitPiece.p - rb.position; w = $"{Vector3.Dot(d, car.transform.forward):0.0} m ahead, {Vector3.Dot(d, car.transform.right):+0.0;-0.0} aside, {d.y:+0.0;-0.0} up, {hitPiece.v.magnitude:0.0} m/s"; }
                KnockPlayCheck.Line($"    {name}: the car {rb.linearVelocity.magnitude * 2.237f:0} mph, the thing {w}"); return;
            }
            if (cam == null || to.Length == 0) return;
            const int W = 1600, H = 900;
            Vector3 p0 = cam.transform.position; var q0 = cam.transform.rotation; var t0 = cam.targetTexture;
            if (look.HasValue) { cam.transform.position = look.Value - dir * back + Vector3.up * up; cam.transform.LookAt(look.Value + Vector3.up * 0.3f); }
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32); cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            RenderTexture.active = prev; Directory.CreateDirectory(to); File.WriteAllBytes(Path.Combine(to, name + ".png"), tex.EncodeToPNG());
            Destroy(tex); cam.targetTexture = t0; cam.transform.SetPositionAndRotation(p0, q0); rt.Release();
        }

        /// <summary>What the row promises besides: OFF puts everything back, a tile that comes back keeps what is down, forty at once.</summary>
        IEnumerator Promises(KnockWorld kw, bool city, CityWorld world)
        {
            KnockPlayCheck.Line(""); KnockPlayCheck.Line("THE ROW'S PROMISES");
            aim = null; rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
            // (the count starts with everything standing: 12-26 the parked car had fallen on a sign before it)
            for (int go = 0; go < 4 && (go == 0 || kw.Down > 0); go++) { KnockWorld.On = false; yield return null; KnockWorld.On = true; for (int i = 0; i < 400; i++) yield return null; }
            KnockPlayCheck.Check(kw.Down == 0, "it starts with everything standing", kw.Down + " down");
            int before = kw.Standing; var sum = Sums();
            // sixty at once: a car that is only a box, at 30 m/s, over the sixty nearest
            var near = new List<KnockThing>();
            for (int i = 0; i < 60; i++) { var t = NearestNot(kw, near); if (t == null) break; near.Add(t); }
            int most = 0; double worst = 0;
            foreach (var t in near)
            {
                car.TeleportTo(t.foot + Vector3.up * 0.6f - car.transform.forward * 3f, car.transform.rotation); rb.linearVelocity = car.transform.forward * 30f;
                for (int i = 0; i < 9 && !t.down; i++) { yield return new WaitForFixedUpdate(); most = Mathf.Max(most, kw.Moving); worst = System.Math.Max(worst, KnockWorld.StepMs); }
            }
            int down = 0; foreach (var t in near) if (t.down) down++;
            KnockPlayCheck.Line($"  {near.Count} driven at one after another: {down} down, at most {most} on the move, the worst step {worst:0.00} ms");
            KnockPlayCheck.Check(most <= KnockWorld.MostMoving, "never more than " + KnockWorld.MostMoving + " on the move", most);
            int up = 0; foreach (var t in near) if (t.down && kw.All().Contains(t)) up++;
            KnockPlayCheck.Check(up == 0 && down > 0, "what is down no longer stands in anyone's way", up + " of " + down);
            for (int i = 0; i < 300; i++) yield return new WaitForFixedUpdate();
            int cut = Differ(sum, out int of);
            KnockPlayCheck.Line($"  {cut} of {of} sign meshes have a gap now");
            KnockPlayCheck.Line("  6 s later " + kw.Moving + " still move; a quiet step costs " + KnockWorld.StepMs.ToString("0.000") + " ms");
            KnockWorld.On = false; yield return null;
            cut = Differ(sum, out of); KnockPlayCheck.Check(cut == 0 && of > 0, "OFF: every triangle is back where it was", (of - cut) + " of " + of + " meshes as before");
            KnockPlayCheck.Check(kw.Lying == 0 && kw.Moving == 0 && GameObject.Find("Knocked") == null, "OFF: nothing lies about");
            KnockWorld.On = true;
            for (int i = 0; i < 400; i++) yield return null;
            KnockPlayCheck.Check(kw.Standing >= before - 40, "ON again: all of it can be driven down again", before + " -> " + kw.Standing);
        }

        KnockThing NearestNot(KnockWorld kw, List<KnockThing> not)
        {
            KnockThing best = null; float d = 1e18f;
            foreach (var t in kw.All()) { float q = (t.foot - car.transform.position).sqrMagnitude; if (q < d && !not.Contains(t)) { d = q; best = t; } }
            return best;
        }

        /// <summary>A number for the index buffer of every mesh the things stand in.</summary>
        static Dictionary<Mesh, long> Sums()
        {
            var o = new Dictionary<Mesh, long>();
            foreach (var t in KnockWorld.Instance.All())
            {
                var m = t.mesh;
                if (m == null || o.ContainsKey(m)) continue;
                long h = 17; for (int i = 0; i < m.subMeshCount; i++) { var ix = m.GetIndices(i); for (int k = 0; k < ix.Length; k++) h = h * 31 + ix[k]; }
                o[m] = h;
            }
            return o;
        }
        static int Differ(Dictionary<Mesh, long> was, out int compared)
        {
            int n = 0; compared = 0;
            foreach (var kv in was)
            {
                if (kv.Key == null) continue;
                compared++; long h = 17; for (int i = 0; i < kv.Key.subMeshCount; i++) { var ix = kv.Key.GetIndices(i); for (int k = 0; k < ix.Length; k++) h = h * 31 + ix[k]; }
                if (h != kv.Value) n++;
            }
            return n;
        }
    }
}
