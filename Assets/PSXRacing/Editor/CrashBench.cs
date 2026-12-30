using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// DAMAGE-1224's bench (LAB row "crashbody": the body gives way where it was struck).
    ///
    /// <see cref="Capture"/> (edit mode, the graphics card): two cars, the R33 (gtr_97, HD set) and a traffic saloon
    /// (sedan_98), each with a light, a medium and a heavy blow on the nose, a pole, a car in the door, a blow on the
    /// tail, a roof, and a CRUSH between two things; every one through the game's own path (contact patch ->
    /// DamageModel.Classify / Band / Resolve -> the incident's dent -> DamageBank -> DamageView.Dress), from four sides
    /// at the player's picture size, OLD (row off) beside NEW for three of them. Then: does the save keep the shape, does a
    /// repair make the car straight, what did it cost (read, prepare, work, send, draw).
    /// PSX_CB_OUT = where the pictures go; PSX_CB_CASES, PSX_CB_CARS (key:up = pop-up lamps raised), PSX_CB_VIEWS narrow it,
    /// PSX_CB_SIDES=1 bends the doors the new way too (CrashBody.SidesBend), for d20 and d30, view "door" or RL;
    /// PSX_CB_COST=0 leaves the frame times out (a renderer without a card). Report PSXRacing_crashbench.txt.
    ///
    /// <see cref="Run"/> (play mode, -nographics): the same by REAL contacts - rams into the player's R33 and into a
    /// traffic car, a pole, and a truck that presses each against a wall. Report PSXRacing_crashbench_play.txt.
    /// </summary>
    public static partial class CrashBench
    {
        static readonly int W = int.Parse(Env("PSX_CB_W", "1916")), H = int.Parse(Env("PSX_CB_H", "1027"));
        static StringBuilder log;
        static void L(string s) { log.AppendLine(s); Debug.Log("[CrashBench] " + s); }
        static string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }

        internal struct Case { public string id, word; public Vector3 p, d; public float a, b, dv; public bool narrow; public int crush; }

        /// <summary>The blows on a body box: a patch (from its centre) and the push on the car.</summary>
        internal static List<Case> Cases(DamageModel.Shell sh)
        {
            Vector3 h = sh.half;
            float low = -0.15f * h.y;
            return new List<Case>
            {
                new Case { id = "light",  word = "nose, front right, 4 m/s", p = new Vector3(0.45f * h.x, low, h.z), d = new Vector3(-0.1f, 0f, -1f), a = 0.35f, b = 0.28f, dv = 4f },
                new Case { id = "medium", word = "nose, front left, 7.5 m/s", p = new Vector3(-0.4f * h.x, low, h.z), d = new Vector3(0.15f, 0f, -1f), a = 0.45f, b = 0.35f, dv = 7.5f },
                new Case { id = "heavy",  word = "nose, full width, 13 m/s", p = new Vector3(0f, low, h.z), d = Vector3.back, a = 0.85f, b = 0.45f, dv = 13f },
                new Case { id = "pole",   word = "nose, a pole, 9 m/s", p = new Vector3(0.1f * h.x, low, h.z), d = Vector3.back, a = 0.11f, b = 0.6f, dv = 9f, narrow = true },
                new Case { id = "side",   word = "a car in the left door, 9 m/s", p = new Vector3(-h.x, -0.3f * h.y, 0.05f * h.z), d = new Vector3(1f, 0f, -0.1f), a = 0.7f, b = 0.28f, dv = 9f },
                new Case { id = "rear",   word = "tail, right, 8 m/s", p = new Vector3(0.35f * h.x, low, -h.z), d = new Vector3(-0.1f, 0f, 1f), a = 0.5f, b = 0.35f, dv = 8f },
                new Case { id = "roof",   word = "roof, 8 m/s", p = new Vector3(0f, h.y, -0.05f * h.z), d = Vector3.down, a = 0.7f, b = 0.8f, dv = 8f },
                new Case { id = "crush",  word = "crushed side to side, wall and truck", p = new Vector3(-h.x, -0.1f * h.y, 0f), d = Vector3.right, a = 1.1f, b = 0.5f, dv = 7f, crush = 1 },
                new Case { id = "crushend", word = "crushed end to end, wall and truck", p = new Vector3(0f, -0.1f * h.y, h.z), d = Vector3.back, a = 0.85f, b = 0.5f, dv = 9f, crush = 1 },
                // (only when PSX_CB_CASES names them: 45 and 30 mph, a wall and one corner, and the tail)
                // (20 and 25: the hood has to stay shut)
                new Case { id = "n20",    word = "nose, full width, 9 m/s", p = new Vector3(0f, low, h.z), d = Vector3.back, a = 0.95f, b = 0.46f, dv = 9.2f },
                new Case { id = "n25",    word = "nose, full width, 11 m/s", p = new Vector3(0f, low, h.z), d = Vector3.back, a = 0.95f, b = 0.46f, dv = 11.5f },
                new Case { id = "r25",    word = "nose, front left corner, 11 m/s", p = new Vector3(-0.7f * h.x, low, h.z), d = new Vector3(0.05f, 0f, -1f), a = 0.36f, b = 0.5f, dv = 11.5f },
                new Case { id = "n30",    word = "nose, full width, 13 m/s", p = new Vector3(0f, low, h.z), d = Vector3.back, a = 0.95f, b = 0.46f, dv = 13.4f },
                new Case { id = "r30",    word = "nose, front left corner, 13 m/s", p = new Vector3(-0.7f * h.x, low, h.z), d = new Vector3(0.05f, 0f, -1f), a = 0.36f, b = 0.5f, dv = 13.4f },
                new Case { id = "t30",    word = "tail, full width, 13 m/s", p = new Vector3(0f, low, -h.z), d = Vector3.forward, a = 0.95f, b = 0.46f, dv = 13.4f },
                new Case { id = "n45",    word = "nose, full width, 20 m/s", p = new Vector3(0f, low, h.z), d = Vector3.back, a = 0.95f, b = 0.46f, dv = 20.1f },
                new Case { id = "r45",    word = "nose, front left corner, 20 m/s", p = new Vector3(-0.7f * h.x, low, h.z), d = new Vector3(0.05f, 0f, -1f), a = 0.36f, b = 0.5f, dv = 20.1f },
                // (12-28, his picture: another car into the right rear corner at 20, 35, 45 mph; and the dents of his own car)
                new Case { id = "k20",    word = "a car in the right rear corner, 20 mph", p = new Vector3(0.7f * h.x, low, -h.z), d = new Vector3(-0.45f, 0f, 0.89f), a = 0.36f, b = 0.4f, dv = 4.9f },
                new Case { id = "k35",    word = "a car in the right rear corner, 35 mph", p = new Vector3(0.7f * h.x, low, -h.z), d = new Vector3(-0.45f, 0f, 0.89f), a = 0.36f, b = 0.4f, dv = 8.6f },
                new Case { id = "k45",    word = "a car in the right rear corner, 45 mph", p = new Vector3(0.7f * h.x, low, -h.z), d = new Vector3(-0.45f, 0f, 0.89f), a = 0.36f, b = 0.4f, dv = 11.1f },
                // (12-29: the same car into a wall, and into a corner of one, at 20, 35, 45, 55 mph: does each step of speed show)
                new Case { id = "kf20",   word = "a wall, full width, 20 mph", p = new Vector3(0.08f, low, h.z), d = Vector3.back, a = 0.81f, b = 0.55f, dv = 8.9f },
                new Case { id = "kf35",   word = "a wall, full width, 35 mph", p = new Vector3(0.08f, low, h.z), d = Vector3.back, a = 0.81f, b = 0.55f, dv = 15.6f },
                new Case { id = "kf45",   word = "a wall, full width, 45 mph", p = new Vector3(0.08f, low, h.z), d = Vector3.back, a = 0.81f, b = 0.55f, dv = 20.1f },
                new Case { id = "kf55",   word = "a wall, full width, 55 mph", p = new Vector3(0.08f, low, h.z), d = Vector3.back, a = 0.81f, b = 0.55f, dv = 24.6f },
                new Case { id = "kc20",   word = "a wall's corner, front left, 20 mph", p = new Vector3(-0.7f * h.x, low, h.z), d = new Vector3(0.05f, 0f, -1f), a = 0.36f, b = 0.5f, dv = 8.9f },
                new Case { id = "kc35",   word = "a wall's corner, front left, 35 mph", p = new Vector3(-0.7f * h.x, low, h.z), d = new Vector3(0.05f, 0f, -1f), a = 0.36f, b = 0.5f, dv = 15.6f },
                new Case { id = "kc45",   word = "a wall's corner, front left, 45 mph", p = new Vector3(-0.7f * h.x, low, h.z), d = new Vector3(0.05f, 0f, -1f), a = 0.36f, b = 0.5f, dv = 20.1f },
                new Case { id = "own0",   word = "the dents of a saved car (PSX_CB_ROW)", p = new Vector3(0.7f * h.x, low, -h.z), d = new Vector3(-0.45f, 0f, 0.89f), a = 0.36f, b = 0.4f, dv = 11.1f },
                new Case { id = "d20",    word = "a car in the left door, 9 m/s", p = new Vector3(-h.x, -0.3f * h.y, 0.05f * h.z), d = new Vector3(1f, 0f, -0.1f), a = 0.8f, b = 0.3f, dv = 9f },
                new Case { id = "d30",    word = "a car in the left door, 13 m/s", p = new Vector3(-h.x, -0.3f * h.y, 0.05f * h.z), d = new Vector3(1f, 0f, -0.1f), a = 0.8f, b = 0.3f, dv = 13.4f },
            };
        }

        static int hit;

        /// <summary>One blow onto a career car: the tables, the shape, the bank.</summary>
        static bool Strike(LifeState st, OwnedCar car, DamageModel.Shell sh, Case c, Vector3 p, Vector3 d)
        {
            d = d.normalized;
            if (!DamageModel.Classify(sh, p, d, true, out int zone, out int side, out int corner, p.y - c.b, d.y)) { L("FAIL " + c.id + ": not classified"); return false; }
            var inc = new Incident { hitId = ++hit, kind = DamageModel.KHit, zone = zone, side = side, corner = corner, dv = c.dv, narrow = c.narrow, what = "bench" };
            var dr = new float[DamageModel.Dice]; for (int i = 0; i < dr.Length; i++) dr[i] = 0.1f;
            inc.draws = dr;
            inc.band = DamageModel.Band(zone, c.dv, CrashStopGap.Bumper.Plastic, c.narrow, false, false);
            DamageModel.Resolve(inc, CrashStopGap.Bumper.Plastic);
            var k = new CrashShape.Blow { on = true, ix = -1, p = p, d = d, a = c.a, b = c.b };
            if (CrashShape.On)
            {
                if (c.crush == 0) CrashShape.Grow(inc, ref k, c.dv, c.narrow, false);
                else
                {
                    float along = 2f * (Mathf.Abs(d.x) * sh.half.x + Mathf.Abs(d.y) * sh.half.y + Mathf.Abs(d.z) * sh.half.z);
                    CrashShape.Put(inc, ref k, DentRules.SqueezeDepth(along, c.dv, 1.2f), along * 0.5f, 1);
                }
            }
            DamageBank.ApplyIncident(st, car, DamageBank.Record(inc));
            L($"  {c.id}: {DamageModel.ZoneName(zone)}{(corner >= 0 ? " " + DamageModel.CornerNames[corner] : side < 0 ? " L" : side > 0 ? " R" : "")} band {inc.band}, dent {(inc.dents != null && inc.dents.Count > 0 ? inc.dents[0].depth.ToString("0.000") + " m" : "none")}, rows {string.Join(", ", inc.outcome.rows.Select(r => r.id + " s" + r.stage))}");
            return true;
        }

        static void StrikeCase(LifeState st, OwnedCar car, DamageModel.Shell sh, Case c)
        {
            Strike(st, car, sh, c, c.p, c.d);
            if (c.crush != 0) Strike(st, car, sh, c, new Vector3(-c.p.x, c.p.y, -c.p.z), new Vector3(-c.d.x, c.d.y, -c.d.z));
        }

        static void Wipe(OwnedCar car)
        {
            car.faults.Clear();
            if (car.history != null) car.history.Clear();
            car.carHP = car.paint = 92f;
        }

        public static void Capture()
        {
            log = new StringBuilder();
            string root = Directory.GetParent(Application.dataPath).FullName;
            string outDir = Env("PSX_CB_OUT", Path.Combine(root, "Screenshots", "crashbench"));
            Directory.CreateDirectory(outDir);
            string report = Path.Combine(outDir, "PSXRacing_crashbench.txt");
            bool keep = CrashShape.On, sides = CrashBody.SidesBend, tautWas = CrashWork.TautOn, tearWas = CrashShape.Tear, frontWas = CrashShape.Front, rowOnly = Env("PSX_CB_OLD", "") == "row";      // (row: "old" is the row off, not the game of PC147)
            if (Env("PSX_CB_SIDES", "0") == "1") CrashBody.SidesBend = true;
            try
            {
                Random.InitState(1999);
                LifeSimManager.UseScratchSave("crashbench");
                TitleScreen.Skip = true;
                LifeSimManager.StartNewGame("CRASH", 25, LifeRules.DefaultJobIndex);
                var st = LifeSimManager.State;
                LifeRules.SeedFallbackCar(st);
                string venue = Env("PSX_CB_VENUE", "BeechGap");
                var vdef = TrackCatalog.All.FirstOrDefault(d => d.id == venue);
                if (vdef == null || !PSXScreenshotTool.Open(vdef, out var cam, out var player)) { L("FAIL venue " + venue); return; }
                PCLook.On(log);
                foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) c.enabled = false;
                var sun = GameObject.Find("Sun")?.GetComponent<Light>();
                TimeOfDay.Apply(TimeOfDay.Noon, sun);
                var globals = Object.FindFirstObjectByType<PSXGlobals>();
                if (globals != null) globals.Apply();
                var t = player.transform;
                foreach (var o in Object.FindObjectsByType<CarController>(FindObjectsSortMode.None))
                    if (o != null && o.gameObject != player && (o.transform.position - t.position).magnitude < 40f) o.gameObject.SetActive(false);
                NoPink();
                var body = player.GetComponent<CarBody>();
                var box = player.GetComponent<BoxCollider>();
                var car = player.GetComponent<CarController>();
                ChaseCamera.PreviewView(ChaseCamera.View.Chase);
                var ci = player.GetComponentInChildren<CockpitInterior>(true);
                if (ci != null) ci.Show(false, false);
                float near0 = cam.nearClipPlane;
                cam.nearClipPlane = 0.05f;
                var only = Env("PSX_CB_CASES", "").Split(',').Where(x => x.Length > 0).ToArray();
                var views = Env("PSX_CB_VIEWS", "FR,FL,RL,RR").Split(',');
                bool stretch = Env("PSX_CB_STRETCH", "0") == "1"; stretchFails = stretchCars = stretchNone = coversHeld = coversLost = paneHits = paneFails = 0; worstPane = 0f; worstPaneAt = "-"; worstLamp = worstMetal = 1f; worstStrip = 0f; worstLampAt = worstMetalAt = worstStripAt = "-";
                foreach (var named in StretchCars(Env("PSX_CB_CARS", "gtr_97,sedan_98")))
                {
                    bool up = named.EndsWith(":up");      // (its lights are on: the pop-up lamps are raised)
                    string key = up ? named.Substring(0, named.Length - 3) : named, shot = up ? key + "_up" : key;
                    var def = CarModelLibrary.Load(key);
                    if (def == null || def.key != key) { L("FAIL no shell " + key); continue; }
                    var spec = CarCatalog.All.FirstOrDefault(x => CarModelLibrary.KeyFor(x) == key) ?? CarCatalog.All[0];
                    var owned = CarMarket.MakeOwnedCar(st, spec, 92, 60000f, spec.price);
                    owned.id = "cb_" + shot;
                    st.cars.Add(owned);
                    CrashBody.Apply(body.bodyFilter, Matrix4x4.identity, null);
                    body.Apply(def, Mathf.Min(1, Mathf.Max(0, def.SkinCount - 1)));
                    Physics.SyncTransforms();
                    var lights = player.GetComponent<CarLights>();
                    if (lights != null) { lights.shellDef = def; lights.PreviewBuild(up); }
                    var wheels = body.wheelRenderers;
                    var radii = new float[4];
                    for (int i = 0; i < 4; i++) radii[i] = car.WheelRadiusOf(i);
                    var sh = DamageModel.Shell.FromDef(def);
                    sh.half = box.size * 0.5f;
                    L($"== {shot}, box {box.size}, mesh readable {def.bodyMesh.isReadable}, {def.bodyMesh.vertexCount} vertices");
                    void Dress() => DamageView.Dress(t, body.bodyRenderer, box.center, box.size, owned, def, body.LengthScale, wheels, radii);
                    void Picture(string name, string view)
                    {
                        if (There(Path.Combine(outDir, name + "_" + view + ".png"))) return;
                        // four corners, a standing man's eye; then one square on the struck place
                        float x = view.EndsWith("R") ? 1f : -1f, z = view.StartsWith("F") ? 1f : -1f;
                        Vector3 eye = new Vector3(x * 3.1f, 1.45f, z * 4.6f), at = new Vector3(0f, 0.55f, z * 0.35f);
                        float fov = 34f;
                        if (view == "top") { eye = new Vector3(-1.2f, 4.6f, 3.4f); at = new Vector3(0f, 0.5f, 0.4f); fov = 40f; }
                        if (view == "low") { eye = new Vector3(-1.45f, 0.75f, 4.3f); at = new Vector3(-0.35f, 0.55f, 1.8f); fov = 28f; }
                        if (view == "door") { eye = new Vector3(-4.6f, 1.35f, 1.9f); at = new Vector3(-0.6f, 0.6f, 0.05f); fov = 34f; }
                        if (view == "tail") { eye = new Vector3(1.7f, 1.25f, -4.7f); at = new Vector3(0.15f, 0.55f, -1.4f); fov = 32f; }
                        if (view == "back") { eye = new Vector3(0f, 1.15f, -5.4f); at = new Vector3(0f, 0.6f, -1.4f); fov = 30f; }
                        if (view == "ahead") { eye = new Vector3(0f, 1.15f, 5.6f); at = new Vector3(0f, 0.6f, 1.4f); fov = 30f; }
                        if (view == "flank") { eye = new Vector3(-4.2f, 1.1f, 2.6f); at = new Vector3(-0.6f, 0.55f, 1.35f); fov = 34f; }      // (from the next car, its driver's eye)
                        if (view[0] == '@')      // (a place on the shell, from three meters, a standing man's eye: "@x_y_z", its nose at -z)
                        {
                            var q = view.Substring(1).Split('_').Select(n => float.Parse(n, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); at = new Vector3(-q[0], q[1], -q[2]);
                            float up3 = 1.62f - at.y, flat = Mathf.Sqrt(9f - up3 * up3); eye = at + new Vector3(Mathf.Sign(at.x) * 0.55f, 0f, Mathf.Sign(at.z) * 0.835f) * flat + Vector3.up * up3; fov = 40f;
                        }
                        if (view == "nose") { eye = new Vector3(-1.5f, 1.35f, 4.3f); at = new Vector3(-0.1f, 0.6f, 1.6f); fov = 34f; }
                        Vector3 g = new Vector3(0f, box.center.y - def.colliderCenter.y, 0f);
                        cam.fieldOfView = fov;
                        cam.transform.SetPositionAndRotation(t.TransformPoint(eye + g), Quaternion.LookRotation(t.TransformPoint(at + g) - t.TransformPoint(eye + g), Vector3.up));
                        PCLook.Trees(cam);
                        var tex = PCLook.Shot(cam, W, H);
                        Keep(Path.Combine(outDir, name + "_" + view + ".png"), tex);
                        Object.DestroyImmediate(tex);
                    }
                    if (Env("PSX_CB_LAMPS", "0") == "1") { try { Lamps(key, outDir, cam, t, body, box, def, lights, st, owned, sh, sun, globals, Dress); } catch (System.Exception e) { L($"FAIL {key}: {e}"); } st.cars.Remove(owned); continue; }
                    if (Env("PSX_CB_SAME", "0") == "1") { try { SameLoops(key, body, def, st, owned, sh, Dress); } catch (System.Exception e) { sameFails++; L($"FAIL {key}: {e}"); } st.cars.Remove(owned); continue; }
                    if (stretch) { try { StretchOf(key, body, st, owned, sh, Dress, Env("PSX_CB_STRIPS", "0") == "1" ? Picture : (System.Action<string, string>)null); Covers(key, body, def, st, owned, sh, Dress); } catch (System.Exception e) { stretchFails++; L($"FAIL {key}: {e}"); } st.cars.Remove(owned); continue; }
                    // ---- undamaged first, row on: nothing may change on a car nobody hit
                    Vector3[] Stand() { var o = new Vector3[8]; for (int i = 0; i < 4 && wheels != null; i++) { var w = wheels[i].transform.parent; o[2 * i] = w.position; o[2 * i + 1] = w.forward; } return o; }
                    var stood = Stand();
                    CrashShape.On = true;
                    Dress();
                    L("  undamaged: bent body " + (body.bodyFilter.sharedMesh != def.BodyMeshFor(up) ? "YES - FAIL" : "none, the shared mesh"));
                    if (only.Length == 0 || only.Contains("mint")) foreach (var v in views) Picture(shot + "_mint", v);
                    foreach (var c in Cases(sh))
                    {
                        if (only.Length > 0 ? !only.Contains(c.id) : char.IsDigit(c.id[c.id.Length - 1])) continue;
                        if (only.Length > 0 && views.All(v => There(Path.Combine(outDir, shot + "_" + c.id + "_new_" + v + ".png")))) continue;
                        bool old = c.id == "medium" || c.id == "heavy" || c.id == "side" || c.id == "crush", taut = c.id[0] == 'k' || c.id == "own0";
                        foreach (bool on in old || taut ? new[] { false, true } : new[] { true })
                        {
                            if (taut) { Wipe(owned); Dress(); CrashWork.TautOn = on || rowOnly; CrashShape.Tear = CrashShape.Front = on; }
                            CrashShape.On = on || taut;
                            Wipe(owned);
                            StrikeCase(st, owned, sh, c);
                            int s0 = CrashBody.Sends;
                            var sw = System.Diagnostics.Stopwatch.StartNew();
                            Dress();
                            if (c.id == "own0") CrashBody.Apply(body.bodyFilter, CrashShape.ToBox(t, box.center, body.bodyRenderer.transform.localToWorldMatrix), RowDents(key), true, true, def);
                            double ms = sw.Elapsed.TotalMilliseconds;
                            var cb = body.bodyFilter.GetComponent<CrashBody>();
                            if (on && (cb == null || !cb.Showing)) L("FAIL " + key + " " + c.id + ": the body is not bent");
                            if (taut && cb != null) L($"    {(on ? "new" : "old")}: the skin's pull {cb.Work.tautMs:0.0} ms, {cb.Work.pull.lines} lines; job {CrashBody.LastJobMs:0.0} ms beside the game, send {CrashBody.LastSendMs:0.00} ms on its main thread");
                            if (taut && on && cb != null && cb.Showing)
                            {
                                var given = c.id == "own0" ? RowDents(key) : new List<Dent>(); if (c.id != "own0") CrashShape.DentsOf(owned, null, float.PositiveInfinity, sh.half, given);
                                Times(body.bodyFilter, def, CrashShape.ToBox(t, box.center, body.bodyRenderer.transform.localToWorldMatrix), given, c.word);
                            }
                            if (on && cb != null && cb.Showing)
                                L($"    shape: {cb.Work.movedPlaces} of {cb.Source.wpos.Length} places moved, deepest {cb.Work.deepest:0.00} m; whole call {ms:0.0} ms = work {CrashBody.LastJobMs:0.0} + send {CrashBody.LastSendMs:0.00} + the rest; once per model: read {CrashBody.LastReadMs:0.0}, prepare {CrashBody.LastPrepMs:0}; sends {CrashBody.Sends - s0}");
                            // (the measuring above put other meshes on the body; in the game the cabin behind a gone window looks every frame)
                            DamageCabin.Step(true);
                            foreach (var v in on || taut ? views : new[] { c.id == "side" || c.id == "crush" ? "FL" : views[0] }) Picture(shot + "_" + c.id + "_" + (on ? "new" : "old"), v);
                            if (on && (c.id == "heavy" || c.id == "crush")) Picture(shot + "_" + c.id + "_new", "top");
                        }
                    }
                    // ---- the save keeps it; a repair makes it straight
                    CrashShape.On = true;
                    Wipe(owned);
                    var all = Cases(sh);
                    StrikeCase(st, owned, sh, all[1]); StrikeCase(st, owned, sh, all[4]);
                    int sig = CrashShape.Signature(owned);
                    var a = new List<Dent>(); var b = new List<Dent>();
                    var back = JsonUtility.FromJson<OwnedCar>(JsonUtility.ToJson(owned));
                    CrashShape.DentsOf(owned, null, float.PositiveInfinity, sh.half, a);
                    CrashShape.DentsOf(back, null, float.PositiveInfinity, sh.half, b);
                    L($"  {(a.Count == 2 && CrashBody.Signature(a) == CrashBody.Signature(b) ? "ok  " : "FAIL")} saved and loaded: {a.Count} dents, {b.Count} after, the same shape {CrashBody.Signature(a) == CrashBody.Signature(b)}; {JsonUtility.ToJson(owned.history[0]).Length} characters for one");
                    owned.faults.RemoveAll(f => f.zone1 == DamageModel.ZFront);
                    CrashShape.DentsOf(owned, null, float.PositiveInfinity, sh.half, b);
                    L($"  {(b.Count == 1 && b[0].p.x < 0f ? "ok  " : "FAIL")} the nose repaired, the door not: {b.Count} dent left");
                    owned.faults.Clear();
                    Dress();
                    L($"  {(body.bodyFilter.sharedMesh == def.BodyMeshFor(up) ? "ok  " : "FAIL")} repaired: the shared mesh again");
                    {
                        bool f0 = CrashShape.Front; CrashShape.Front = true; Wipe(owned); StrikeCase(st, owned, sh, Cases(sh).First(c => c.id == "kf45")); Dress();
                        var gone = Stand(); float far = 0f, left = 0f; for (int i = 0; i < 8; i++) far = Mathf.Max(far, (gone[i] - stood[i]).magnitude);
                        CrashShape.Front = false; Dress(); var off = Stand(); float rowOff = 0f; for (int i = 0; i < 8; i++) rowOff = Mathf.Max(rowOff, (off[i] - stood[i]).magnitude);
                        CrashShape.Front = true; Dress(); owned.faults.Clear(); Dress(); var again = Stand(); for (int i = 0; i < 8; i++) left = Mathf.Max(left, (again[i] - stood[i]).magnitude);
                        L($"  {(far > 0.05f && rowOff < 1e-4f && left < 1e-4f ? "ok  " : "FAIL")} wheels, a wall at 45 mph: driven {far * 100f:0.0} cm, row off {rowOff * 100f:0.00}, repaired {left * 100f:0.00}");
                        CrashShape.Front = f0; Wipe(owned); Dress();
                    }
                    if (Env("PSX_CB_COST", "1") != "0") Cost(cam, t, box, def, () => { Wipe(owned); Dress(); }, () => { Wipe(owned); StrikeCase(st, owned, sh, all[2]); Dress(); });
                    Wipe(owned); Dress();
                }
                if (Env("PSX_CB_SAME", "0") == "1") L($"{(sameFails > 0 ? "FAIL" : "ok  ")} SAME LOOPS: {sameFails} shells differ"); if (stretch) StretchSum();
                cam.nearClipPlane = near0;
            }
            catch (System.Exception e) { L("FAIL " + e); }
            finally
            {
                CrashShape.On = keep; CrashBody.SidesBend = sides; CrashWork.TautOn = tautWas; CrashShape.Tear = tearWas; CrashShape.Front = frontWas;
                L("CRASH BENCH DONE");
                File.WriteAllText(report, log.ToString());
                File.WriteAllText(Path.Combine(root, "PSXRacing_crashbench.txt"), log.ToString());
                LifeSimManager.UseCareerSave();
                TitleScreen.Skip = false;
            }
        }

        /// <summary>The same frame with the whole car and with the bent one, in turns; medians.</summary>
        static void Cost(Camera cam, Transform t, BoxCollider box, CarModelDef def, System.Action whole, System.Action bent)
        {
            var rt = new RenderTexture(1920, 1080, 24);
            var px = new Texture2D(1, 1, TextureFormat.RGB24, false);
            var was = cam.targetTexture;
            cam.transform.SetPositionAndRotation(t.TransformPoint(new Vector3(-2.4f, 1.3f, 4.2f)), Quaternion.identity);
            cam.transform.LookAt(t.TransformPoint(new Vector3(0f, 0.5f, 0.8f)));
            cam.targetTexture = rt;
            var ms = new[] { new List<double>(), new List<double>() };
            for (int round = 0; round < 6; round++)
                for (int k = 0; k < 2; k++)
                {
                    if (k == 0) whole(); else bent();
                    for (int i = 0; i < 24; i++)
                    {
                        var sw = System.Diagnostics.Stopwatch.StartNew();
                        cam.Render();
                        RenderTexture.active = rt; px.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); RenderTexture.active = null;
                        if (i > 3) ms[k].Add(sw.Elapsed.TotalMilliseconds);
                    }
                }
            cam.targetTexture = was;
            Object.DestroyImmediate(rt); Object.DestroyImmediate(px);
            double M(List<double> l) { l.Sort(); return l[l.Count / 2]; }
            L($"  a close-up frame at 1920x1080 (editor, median of {ms[0].Count}): whole car {M(ms[0]):0.00} ms, bent car {M(ms[1]):0.00} ms");
        }

        // =====================================================================
        //  play mode, real contacts
        // =====================================================================
        public static void Run()
        {
            var scenes = EditorBuildSettings.scenes;
            // (the strip is its own, 4 km up: any venue the sandbox has will do)
            if (!TrackCatalog.TryIndexOf(Env("PSX_CB_VENUE", "EmeraldIsle"), out int venue)) venue = TrackCatalog.CheckVenue;
            int s = TrackCatalog.SceneIndex(venue);
            if (s < 0 || s >= scenes.Length || !File.Exists(scenes[s].path)) { Debug.LogError("[CrashBench] no check venue"); EditorApplication.Exit(1); return; }
            LifeSimManager.UseScratchSave("crashbenchplay");
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(scenes[s].path);
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.TrackIndex = venue;
            RaceHandoff.CalendarDay = 0;
            RaceHandoff.TimeOfDayIndex = TimeOfDay.Noon;
            RaceHandoff.Solo = true;
            var spec = CarCatalog.All.FirstOrDefault(x => CarModelLibrary.KeyFor(x) == "gtr_97");
            if (spec != null) RaceHandoff.CarSpecId = spec.id;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        /// <summary>A bench's steps one inside the other, run flat: a throw anywhere ends the bench instead of hanging it.</summary>
        internal static IEnumerator Flat(IEnumerator run, System.Action<System.Exception> threw)
        {
            var on = new Stack<IEnumerator>();
            on.Push(run);
            while (on.Count > 0)
            {
                object cur = null; bool more;
                try { more = on.Peek().MoveNext(); if (more) cur = on.Peek().Current; }
                catch (System.Exception e) { threw(e); yield break; }
                if (!more) { on.Pop(); continue; }
                if (cur is IEnumerator inner) { on.Push(inner); continue; }
                yield return cur;
            }
        }

        static void OnState(PlayModeStateChange st)
        {
            if (st != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("CrashBenchRunner").AddComponent<CrashBenchRunner>();
        }
    }

    public class CrashBenchRunner : MonoBehaviour
    {
        readonly StringBuilder rep = new StringBuilder();
        int fails;
        CarController car;
        CollisionResponder resp;
        Rigidbody rb;
        float surfaceY, zNext = -12000f;
        const float XLane = 600f;
        bool still;

        void Say(string s) { rep.AppendLine(s); Debug.Log("[CrashBench] " + s); }
        void Check(bool ok, string s) { if (!ok) fails++; Say((ok ? "  ok   " : "  FAIL ") + s); }
        static float[] Low() { var d = new float[DamageModel.Dice]; for (int i = 0; i < d.Length; i++) d[i] = 0.1f; return d; }

        void FixedUpdate()
        {
            if (car == null) return;
            car.throttleInput = 0f; car.steerInput = 0f;
            car.brakeInput = still ? 1f : 0f; car.handbrakeInput = still;
        }

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            yield return CrashBench.Flat(Body(), e => { fails++; Say("THREW: " + e); });
            Say(fails == 0 ? "CRASH BENCH (play): ALL HOLD." : fails + " FAILURE(S).");
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_crashbench_play.txt"), rep.ToString());
            EditorApplication.Exit(fails == 0 ? 0 : 1);
        }

        GameObject Box(string name, Vector3 at, Quaternion rot, Vector3 size, float mass, Vector3 v)
        {
            var g = new GameObject(name);
            g.transform.SetPositionAndRotation(at, rot);
            g.AddComponent<BoxCollider>().size = size;
            if (mass > 0f)
            {
                var r = g.AddComponent<Rigidbody>();
                r.mass = mass; r.useGravity = false; r.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic; r.linearVelocity = v;
                r.constraints = RigidbodyConstraints.FreezeRotation | RigidbodyConstraints.FreezePositionY;
            }
            return g;
        }

        IEnumerator Body()
        {
            for (int i = 0; i < 5; i++) yield return null;
            foreach (var cam in Camera.allCameras) cam.enabled = false;
            CrashShape.On = true;
            DamageRules.FailOn = false;      // (a car that cannot go on is towed home: g1, 12-24, the crush ended the scene)
            CrashShape.Flip();
            var rm = RaceManager.Instance;
            car = rm != null ? rm.playerCar : null;
            var applier = DebugCarOps.LiveApplier();
            if (car == null || applier == null) { fails++; Say("FAIL no player car"); yield break; }
            var strip = new GameObject("CrashStrip") { layer = car.roadLayer };
            strip.transform.position = new Vector3(0f, 4000f, 0f);
            strip.AddComponent<BoxCollider>().size = new Vector3(3000f, 2f, 30000f);
            surfaceY = 4001f;
            var s = LifeSimManager.State;
            var spec = CarCatalog.All.FirstOrDefault(x => CarModelLibrary.KeyFor(x) == "gtr_97");
            var owned = CarMarket.MakeOwnedCar(s, spec, 80, 40000f, spec.price);
            DamageBank.DropFiles("crashbench#1");
            owned.id = "crashbench#" + System.DateTime.Now.ToString("HHmmss"); owned.faults.Clear();   // (not the car an earlier run's damage files wait for)
            s.cars.Add(owned); s.activeCar = owned.id;
            RaceHandoff.CarSpecId = spec.id; RaceHandoff.CarId = owned.id;
            applier.SwapCar();
            for (int f = 0; f < 4; f++) yield return null;
            foreach (var cam in Camera.allCameras) cam.enabled = false;
            car = RaceManager.Instance.playerCar;
            resp = car.GetComponent<CollisionResponder>();
            rb = car.GetComponent<Rigidbody>();
            var input = car.GetComponent<PlayerCarInput>(); if (input != null) input.enabled = false;
            foreach (var sr in car.GetComponentsInChildren<StuckRecovery>(true)) sr.enabled = false;
            var bodyF = car.GetComponent<CarBody>().bodyFilter;
            Say($"the player's {spec.name}, {rb.mass:0} kg, shell {car.GetComponent<CarBody>().Def.key}, mesh readable {CrashBody.Rest(bodyF.sharedMesh).isReadable}");

            // (a new game tows a car crushed to a wreck home: the home was loaded in the middle of the checks and the car
            // they ask about was gone, 12-25)
            foreach (var cd in FindObjectsByType<NewGameIntro>(FindObjectsSortMode.None)) cd.enabled = false;
            yield return new WaitForSecondsRealtime(4f);      // (its body is prepared beside the game, as behind a loading screen)
            // ---- blows
            yield return Blow("a 1,400 kg block at 6 m/s, nose", 1400f, new Vector3(1.7f, 0.9f, 4.2f), Vector3.forward, 0f, 6f, 1, 0.02f, 0.25f, bodyF);
            yield return Blow("the same at 14 m/s", 1400f, new Vector3(1.7f, 0.9f, 4.2f), Vector3.forward, 0f, 14f, 1, 0.10f, 0.54f, bodyF);
            yield return Blow("the same at 28 m/s", 1400f, new Vector3(1.7f, 0.9f, 4.2f), Vector3.forward, 0f, 28f, 1, 0.20f, 0.75f, bodyF);
            yield return Blow("a block in the left door at 14 m/s", 1400f, new Vector3(1.7f, 0.9f, 4.2f), Vector3.left, 0f, 14f, 1, 0.05f, 0.40f, bodyF);
            yield return Blow("a 5 kg cone at 20 m/s", 5f, new Vector3(0.3f, 0.7f, 0.3f), Vector3.forward, 0f, 20f, 0, 0f, 0f, bodyF);
            // ---- crushed: against a wall, a truck pressing
            yield return Crush("side to side: a 12 t truck at 5 m/s, a wall behind", Vector3.left, 5f, bodyF);
            yield return Crush("end to end: the same on the nose", Vector3.forward, 5f, bodyF);
            // ---- driving on: does anything run?
            var cb = bodyF.GetComponent<CrashBody>();
            for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate();
            int sends = CrashBody.Sends;
            var led0 = resp.Damage;
            string Shape() => string.Join("; ", led0.incidents.Select(Show));
            string s0 = Shape();
            for (int i = 0; i < 100; i++) yield return new WaitForFixedUpdate();
            Check(cb != null && !cb.enabled && CrashBody.Sends == sends, $"after the hit: the component is switched off ({cb != null && !cb.enabled}), sent in two seconds: {CrashBody.Sends - sends}" +
                  $"; {CrashBody.Tell(bodyF)}" + (Shape() != s0 ? "; THE SHAPE CHANGED from " + s0 + " TO " + Shape() : "; the shape is the same"));
            // ---- the bank and the next look
            var led = resp.Damage;
            int inc = led.incidents.Count(x => x.dents != null && x.dents.Count > 0);
            DamageLedger.FoldNow(led);
            var car2 = s.cars.FirstOrDefault(c => c.id == owned.id);
            int saved = car2 != null && car2.history != null ? car2.history.Count(e => e.dents != null && e.dents.Count > 0) : -1;
            Check(saved == inc && inc > 0, $"banked: {inc} incidents with a shape on the road, {saved} in the career car's history");
            float bill = 0f;
            if (car2 != null) foreach (var f in car2.faults) bill++;
            Say("  note the crush left " + bill + " rows on the car: " + (car2 != null ? string.Join(", ", car2.faults.Select(f => f.id + " s" + f.stage + " z" + f.zone1)) : "-"));

            // ---- traffic
            var def = CarModelLibrary.Load("sedan_98");
            var go = new GameObject("BenchTraffic") { layer = 2 };
            Vector3 at = new Vector3(XLane, surfaceY, zNext); zNext += 160f;
            go.transform.position = at;
            var shell = PSXRacing.OnFoot.CarShell.Spawn(go.transform, def, 0, out _, solid: false);
            var tb = go.AddComponent<BoxCollider>();
            tb.center = new Vector3(0f, def.colliderCenter.y + 0.05f, 0f); tb.size = new Vector3(def.colliderSize.x * CarModelLibrary.WidthScale(def, 0), def.colliderSize.y, def.colliderSize.z);
            var trb = go.AddComponent<Rigidbody>(); trb.mass = 1400f; trb.useGravity = false;
            trb.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            var lights = go.AddComponent<CarLights>(); lights.box = tb; lights.shellDef = def; lights.shellZ = -def.colliderCenter.z;
            CrashContact.For(lights);
            for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
            Check(go.GetComponent<CrashContact>() != null && go.GetComponent<CrashTraffic>() == null, "a traffic car: its reader is there, no book before a hit");
            var ram = Box("Ram", at + new Vector3(0.3f, 0.7f, tb.size.z * 0.5f + 5f), Quaternion.identity, new Vector3(1.7f, 0.9f, 4.2f), 1400f, Vector3.back * 16f);
            for (int i = 0; i < 80; i++) yield return new WaitForFixedUpdate();
            Destroy(ram);
            for (int i = 0; i < 40; i++) yield return null;
            var ct = go.GetComponent<CrashTraffic>();
            Check(ct != null && ct.Incidents.Count > 0, "traffic struck on the nose at 16 m/s: " + (ct != null ? string.Join("; ", ct.Incidents.Select(Show)) : "NO BOOK"));
            if (ct != null)
            {
                var tcb = ct.Body.GetComponent<CrashBody>();
                Check(tcb != null && tcb.Showing, $"...and its body is bent: deepest {(tcb != null ? tcb.Work.deepest : 0f):0.00} m; read {CrashBody.LastReadMs:0.0} ms and send {CrashBody.LastSendMs:0.00} ms on the main thread, prepare {CrashBody.LastPrepMs:0} ms and work {CrashBody.LastJobMs:0.0} ms beside it");
                go.SetActive(false); go.SetActive(true);
                yield return null;
                Check(ct.Incidents.Count == 0 && ct.Body.sharedMesh == def.bodyMesh, "the pool put it away: whole again, the shared mesh");
            }
            Destroy(go);
        }

        static string Show(Incident i) =>
            DamageModel.ZoneName(i.zone) + (i.corner >= 0 ? " " + DamageModel.CornerNames[i.corner] : i.side < 0 ? " L" : i.side > 0 ? " R" : "") +
            $" dv {i.dv:0.0} b{i.band} [" + string.Join(",", i.outcome.rows.Select(r => r.id + r.stage)) + "] dents " +
            (i.dents == null ? "-" : string.Join(" ", i.dents.Select(d => $"{(d.kind == 1 ? "CRUSH " : "")}{d.depth:0.00} m at ({d.p.x:0.00},{d.p.y:0.00},{d.p.z:0.00}) patch {d.a:0.00}x{d.b:0.00}")));

        IEnumerator Ready()
        {
            var at = new Vector3(XLane, surfaceY + 0.6f, zNext);
            zNext += 160f;
            car.TeleportTo(at, Quaternion.identity);
            still = true;
            if (resp.Damage != null) DamageLedger.FoldNow(resp.Damage);      // (its file is gone before the car is wiped)
            resp.Damage = null; resp.Ledger = null;
            resp.ResetDamage();
            car.faultAccelMult = 1f;
            var st = LifeSimManager.State;
            var own = st.cars.FirstOrDefault(c => c.id == RaceHandoff.CarId);
            if (own != null) { own.faults.Clear(); if (own.history != null) own.history.Clear(); }
            CrashStopGap.Arm(car);
            if (resp.Damage != null) resp.Damage.DrawOverride = Low;
            for (int i = 0; i < 25; i++) yield return new WaitForFixedUpdate();
        }

        IEnumerator Blow(string word, float mass, Vector3 size, Vector3 from, float off, float v, int want, float lo, float hi, MeshFilter bodyF)
        {
            yield return Ready();
            var L = resp.Damage;
            if (L == null) { Check(false, word + ": no ledger"); yield break; }
            var box = car.GetComponent<BoxCollider>();
            var t = car.transform;
            Vector3 dir = t.TransformDirection(from), mid = t.TransformPoint(box.center);
            float reach = Mathf.Abs(from.x) * box.size.x * 0.5f + Mathf.Abs(from.z) * box.size.z * 0.5f;
            var at = mid + dir * (reach + 1.5f + size.z * 0.5f);
            at.y = surfaceY + 0.25f + size.y * 0.5f;
            var ram = Box("Ram", at, Quaternion.LookRotation(-dir, Vector3.up), size, mass, -dir * v);
            still = false;
            for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
            Destroy(ram);
            rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
            still = true;
            for (int i = 0; i < 60; i++) yield return null;
            float deep = 0f; int n = 0;
            foreach (var i in L.incidents) if (i.dents != null) foreach (var d in i.dents) { deep = Mathf.Max(deep, d.depth); n++; }
            var cb = bodyF.GetComponent<CrashBody>();
            bool shown = cb != null && cb.Showing;
            Say(word + ": " + string.Join("; ", L.incidents.Select(Show)));
            // (nothing but a blow into the side: the old dents draw it, the body stays as it is, CrashBody.SidesBend)
            bool old = !CrashBody.SidesBend && Mathf.Abs(from.x) > 0.7f;
            var mb = new MaterialPropertyBlock(); bodyF.GetComponent<Renderer>().GetPropertyBlock(mb);
            Vector4 zones = mb.GetVector(DamageLook.AId); float zone = from.x < 0f ? zones.z : zones.w, dentOn = mb.GetFloat("_PSXDentOn"), dmgOn = mb.GetFloat(DamageLook.OnId);
            Check(want == 0 ? n == 0 && !shown : n >= want && deep >= lo && deep <= hi && shown != old,
                  $"{n} dents, deepest {deep:0.00} m (expected {lo:0.00}..{hi:0.00}), body bent {shown}" + (old && want > 0 ? " (a side: the old dents)" : "") +
                  (shown ? $" by {cb.Work.deepest:0.00} m; send {CrashBody.LastSendMs:0.00} ms, work {CrashBody.LastJobMs:0.0} ms" : "") + $"; crushes {L.Crushes}");
            // (REVIEW, 12-25: "body not bent" alone would pass a door hit that shows nothing at all)
            if (old && want > 0) Check(dmgOn > 0.5f && dentOn < 0.5f && zone > 0.05f, $"  and the paint draws the old dents on that side: damage {dmgOn:0}, bent body {dentOn:0}, that side {zone:0.00}");
        }

        IEnumerator Crush(string word, Vector3 from, float v, MeshFilter bodyF)
        {
            yield return Ready();
            var L = resp.Damage;
            var box = car.GetComponent<BoxCollider>();
            var t = car.transform;
            Vector3 dir = t.TransformDirection(from), mid = t.TransformPoint(box.center);
            float reach = Mathf.Abs(from.x) * box.size.x * 0.5f + Mathf.Abs(from.z) * box.size.z * 0.5f;
            var rot = Quaternion.LookRotation(-dir, Vector3.up);
            var wall = Box("Wall", mid - dir * (reach + 0.05f + 0.5f) + Vector3.up * 0.4f, rot, new Vector3(12f, 3f, 1f), 0f, Vector3.zero);
            var at = mid + dir * (reach + 1f + 4f); at.y = surfaceY + 0.35f + 1.2f;
            var truck = Box("Truck", at, rot, new Vector3(2.4f, 2.4f, 8f), 12000f, -dir * v);
            still = false;
            for (int i = 0; i < 80; i++) yield return new WaitForFixedUpdate();
            Destroy(truck); Destroy(wall);
            rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
            still = true;
            for (int i = 0; i < 60; i++) yield return null;
            int sides = 0; float deep = 0f;
            foreach (var i in L.incidents) if (i.dents != null) foreach (var d in i.dents) if (d.kind == 1) { sides++; deep = Mathf.Max(deep, d.depth); }
            var cb = bodyF.GetComponent<CrashBody>();
            Say("CRUSHED " + word + ": " + string.Join("; ", L.incidents.Select(Show)));
            Check(L.Crushes >= 1 && sides >= 2 && deep > 0.12f && cb != null && cb.Showing, $"found {L.Crushes} crush(es), {sides} sides gave way, {deep:0.00} m each side");
        }
    }
}
