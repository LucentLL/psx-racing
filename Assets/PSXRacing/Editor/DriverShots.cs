using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;
using PSXRacing.People;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// The pictures, the measures and the cost of DRIVERS IN THE CARS (people151, Scripts/People/Drivers.cs), in edit mode at a venue.
    ///   PSX_DRV_PARTS "two,broken,cost,list" (all); PSX_DRV_CARS "shell:figure,shell:figure"; PSX_DRV_OUT the folder.
    ///   two     each car alone: chase view, both sides, from the front, a trackside camera near and far, day and night, wheel straight and turned.
    ///           And in numbers: how far his skin stays inside the shell's (roof, sides), and whether anything of him stands outside.
    ///   broken  the left glass shattered (DamageCabin's own way) with him in it; a door open.
    ///   cost    eight cars at one venue: the paint shader as it was before (PSX/CarPaintBefore, laid into the test project only), row OFF, row ON.
    ///   all     every shell with a glass mask, by day: somebody at its wheel from the side and from the front, then the player's own figure; the measures.
    ///   panes   in numbers, no card needed: where the side glass of every shell begins and ends along the car at the driver's height, where his eye is,
    ///           which of the mesh's parts have glass at all, and how much air is over the hair or the hat of everybody who can sit there.
    ///   list    every shell without a glass mask: nobody is seen in those.
    /// </summary>
    public static class DriverShots
    {
        static readonly StringBuilder log = new StringBuilder(); static string dir; static Camera cam; static Light sun; static PSXGlobals globals;
        static void L(string s) { log.AppendLine(s); Debug.Log("[Drivers] " + s); File.WriteAllText(Path.Combine(dir, "drivers.txt"), log.ToString()); }
        static string Env(string n, string d) { var v = System.Environment.GetEnvironmentVariable(n); return string.IsNullOrEmpty(v) ? d : v; }

        /// <summary>Opens the project and closes it: scripts compiled and imported, before a run takes the graphics card.</summary>
        public static void Nothing() => Debug.Log("PREP READY");

        [MenuItem("PSX Racing/People/Driver Shots")]
        public static void Run()
        {
            log.Clear(); dir = Env("PSX_DRV_OUT", Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "drivers")); Directory.CreateDirectory(dir);
            System.Environment.SetEnvironmentVariable("PSX_CAR_HD", "1"); CarHD.ResetMap(); var parts = Env("PSX_DRV_PARTS", "list,two,broken,cost").Split(',');
            try
            {
                if (parts.Contains("list")) List();
                if (parts.Any(p => p != "list")) Venue(parts);
                L("DONE");
            }
            catch (System.Exception e) { L("FAIL " + e); }
            finally { Drivers.Clear(); Drivers.On = false; DriveSide.Override = null; PSXScreenshotTool.AspectOverride = 0f; }
        }

        static void List()
        {
            var with = new List<string>(); var none = new List<string>(); var specs = CarCatalog.All.GroupBy(s => CarModelLibrary.KeyFor(s)).ToDictionary(g => g.Key ?? "", g => g.Count());
            foreach (var k in specs.Keys.OrderBy(k => k))
            {
                var def = CarModelLibrary.Load(k); if (def == null) { none.Add(k + " (no shell)"); continue; }
                var go = CarShell.Spawn(new GameObject("list").transform, def, 0, out _, solid: false, spec: null, owned: null); PSXTexDecode.StampTree(go != null ? go.gameObject : null);
                var m = go != null ? go.GetComponentsInChildren<Renderer>().SelectMany(r => r.sharedMaterials).FirstOrDefault(x => x != null && x.shader != null && x.shader.name == "PSX/CarPaint" && x.GetFloat(CarMatMask.OnId) > 0f) : null; float on = m != null && m.HasProperty(CarMatMask.OnId) ? m.GetFloat(CarMatMask.OnId) : 0f;
                (on > 0.5f ? with : none).Add($"{k} ({specs[k]} cars{(on > 0f && on <= 0.5f ? ", lamps only" : "")})"); if (go != null) Object.DestroyImmediate(go.parent.gameObject);
            }
            L($"SHELLS WITH A GLASS MASK, {with.Count}: {string.Join(", ", with)}"); L($"WITHOUT ONE, nobody is seen in them, {none.Count}: {string.Join(", ", none)}");
        }

        static void Hour(string h) { TimeOfDay.Apply(h == "night" ? TimeOfDay.Night : h == "dusk" ? TimeOfDay.Dusk : TimeOfDay.Noon, sun); if (globals != null) globals.Apply(); }

        static void Venue(string[] parts)
        {
            string only = Env("PSX_SHOT_VENUE", "BeechGap"); var vdef = TrackCatalog.At(TrackCatalog.CheckVenue); foreach (var d in TrackCatalog.All) if (d.id == only) { vdef = d; break; }
            if (!PSXScreenshotTool.Open(vdef, out cam, out var player)) { L("FAIL the venue did not open"); return; }
            L("the venue is open"); foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) c.enabled = false;
            var output = Object.FindFirstObjectByType<PSXCameraOutput>(); if (output != null) output.height = 1080; globals = Object.FindFirstObjectByType<PSXGlobals>(); sun = GameObject.Find("Sun")?.GetComponent<Light>(); PSXScreenshotTool.AspectOverride = 16f / 9f;
            L("the camera is set"); CockpitModel.Request(); L($"people kit {PeopleKit.Ready}, cockpit model {CockpitModel.State}, PSX/BehindGlass {(Shader.Find("PSX/BehindGlass") != null ? "there" : "MISSING")}");
            var mine = player.GetComponent<CarController>(); var field = Object.FindObjectsByType<CarController>(FindObjectsSortMode.None).Where(c => c != mine && c.GetComponentInChildren<CarBody>() != null).OrderBy(c => c.name).ToList();
            L($"venue {vdef.id}: the player's car and {field.Count} others"); Drivers.On = true; cam.nearClipPlane = 0.05f;
            var pairs = Env("PSX_DRV_CARS", "rx7_fd_93:8,civic_eg:47").Split(',').Select(s => s.Split(':')).Select(s => (key: s[0], id: int.Parse(s[1]))).ToArray();
            if (parts.Contains("two") || parts.Contains("broken"))
                for (int i = 0; i < pairs.Length; i++)
                {
                    var car = i == 0 || field.Count == 0 ? mine : field[(i - 1) % field.Count]; var away = new List<GameObject>();
                    foreach (var o in Object.FindObjectsByType<CarController>(FindObjectsSortMode.None)) if (o != car && Vector3.Distance(o.transform.position, car.transform.position) < 14f) { o.gameObject.SetActive(false); away.Add(o.gameObject); }
                    try { One(car, pairs[i].key, pairs[i].id, i == 0 ? "player" : "rival", parts); } catch (System.Exception e) { L("FAIL " + pairs[i].key + ": " + e); }
                    Drivers.Clear(); DriveSide.Override = null; foreach (var g in away) g.SetActive(true);
                }
            if (parts.Contains("cost")) Cost(mine, field, pairs);
            if (parts.Contains("made")) Extremes(mine);
            if (parts.Contains("all")) All(mine);
            if (parts.Contains("dark")) Dark(mine);
            if (parts.Contains("panes")) foreach (var key in Keys()) Panes(mine, key);
        }

        static IEnumerable<string> Keys() { string only = Env("PSX_DRV_KEYS", ""); return only != "" ? only.Split(',') : AllKeys(); }
        static IEnumerable<string> AllKeys() => CarCatalog.All.Select(s => CarModelLibrary.KeyFor(s)).Where(k => !string.IsNullOrEmpty(k)).Distinct().OrderBy(k => k);

        /// <summary>The side glass on his side along the car, at a hand under his eye, in 1 cm steps, read off the shell's own mask; the roof over everybody's head.</summary>
        static void Panes(CarController car, string key)
        {
            var mask = new Texture2D(2, 2, TextureFormat.RGBA32, false, true); var baked = new Mesh();
            try
            {
                var body = Shell(car, key); if (body == null || !Drivers.Masked(body)) return; Steer(car, 0f); var seat = Drivers.Put(car, 8); if (seat == null || seat.Root == null) { L("FAIL nobody sits in " + key); return; } Drivers.Step(0f); var eye = seat.Root.localPosition; float side = DriveSide.IsRHD(car) ? 1f : -1f;
                mask.LoadImage(File.ReadAllBytes(Path.Combine(Application.dataPath, "PSXRacing/Resources/CarMatMask/" + key + "_matmask.png")));
                var m = body.bodyFilter.sharedMesh; var v = m.vertices; var uv = m.uv; var t = m.triangles; var at = car.transform.worldToLocalMatrix * body.bodyFilter.transform.localToWorldMatrix; for (int i = 0; i < v.Length; i++) v[i] = at.MultiplyPoint3x4(v[i]);
                var line = new System.Text.StringBuilder();
                foreach (float down in new[] { 0.05f, 0.15f, 0.25f })
                {
                    float y = eye.y - down; var glass = new bool[500]; var outer = new float[500];   // z from -2.5 m, the outermost skin on his side wins
                    for (int k = 0; k < t.Length; k += 3)
                    {
                        Vector3 a = v[t[k]], b = v[t[k + 1]], c = v[t[k + 2]]; if (Mathf.Min(a.y, Mathf.Min(b.y, c.y)) > y || Mathf.Max(a.y, Mathf.Max(b.y, c.y)) < y) continue; float z0 = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), z1 = Mathf.Max(a.z, Mathf.Max(b.z, c.z)); float d = (b.z - c.z) * (a.y - c.y) + (c.y - b.y) * (a.z - c.z); if (Mathf.Abs(d) < 1e-9f) continue;
                        for (int i = Mathf.Max(0, Mathf.CeilToInt((z0 + 2.5f) * 100f)); i < 500 && i * 0.01f - 2.5f <= z1; i++)
                        {
                            float z = i * 0.01f - 2.5f, p = ((b.z - c.z) * (y - c.y) + (c.y - b.y) * (z - c.z)) / d, q = ((c.z - a.z) * (y - c.y) + (a.y - c.y) * (z - c.z)) / d; if (p < 0f || q < 0f || p + q > 1f) continue; float x = (p * a.x + q * b.x + (1f - p - q) * c.x) * side; if (x < 0.3f || x <= outer[i]) continue;
                            outer[i] = x; var w = p * uv[t[k]] + q * uv[t[k + 1]] + (1f - p - q) * uv[t[k + 2]]; glass[i] = mask.GetPixelBilinear(w.x, w.y).r > 0.5f;
                        }
                    }
                    var runs = new List<string>(); int s0 = -1; for (int i = 0; i <= 500; i++) { bool g = i < 500 && glass[i]; if (g && s0 < 0) s0 = i; else if (!g && s0 >= 0) { if (i - s0 >= 5) runs.Add($"{s0 * 0.01f - 2.5f:0.00}..{i * 0.01f - 2.5f:0.00}"); s0 = -1; } }
                    line.Append($" | {down * 100f:0} cm under: {string.Join(" ", runs)}");
                }
                L($"panes {key}: eye z {eye.z:0.00} y {eye.y:0.00}, moved {seat.Shift:F3}{line}");
                // the parts of the mesh: how much glass each has
                var parts = new List<string>(); for (int s = 0; s < m.subMeshCount; s++) { var ts = m.GetTriangles(s); int n = 0; for (int k = 0; k < ts.Length; k += 3) foreach (var (p, q) in new[] { (0.34f, 0.33f), (0.6f, 0.2f), (0.2f, 0.6f), (0.2f, 0.2f) }) { var w = p * uv[ts[k]] + q * uv[ts[k + 1]] + (1f - p - q) * uv[ts[k + 2]]; if (mask.GetPixelBilinear(w.x, w.y).r > 0.5f) { n++; break; } } parts.Add($"{s}: {ts.Length / 3} triangles, {n} with glass"); }
                L($"  parts: {string.Join("; ", parts)}; materials {body.bodyRenderer.sharedMaterials.Length}, all parts one sheet {body.bodyRenderer.sharedMaterials.Distinct().Count() == 1}");
                // the shell's highest skin over the cabin, on a 2 cm grid
                const int GX = 100, GZ = 200; var roof = new float[GX * GZ];
                for (int k = 0; k < t.Length; k += 3)
                {
                    Vector3 a = v[t[k]], b = v[t[k + 1]], c = v[t[k + 2]]; if (Mathf.Max(a.y, Mathf.Max(b.y, c.y)) < eye.y - 0.15f) continue; float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z); if (Mathf.Abs(d) < 1e-9f) continue;
                    int x0 = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) + 1f) * 50f)), x1 = Mathf.Min(GX - 1, Mathf.FloorToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) + 1f) * 50f)), z0 = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.z, Mathf.Min(b.z, c.z)) + 2f) * 50f)), z1 = Mathf.Min(GZ - 1, Mathf.FloorToInt((Mathf.Max(a.z, Mathf.Max(b.z, c.z)) + 2f) * 50f));
                    for (int xi = x0; xi <= x1; xi++) for (int zi = z0; zi <= z1; zi++) { float x = xi * 0.02f - 1f, z = zi * 0.02f - 2f, p = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / d, q = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / d; if (p < -0.001f || q < -0.001f || p + q > 1.001f) continue; float y = p * a.y + q * b.y + (1f - p - q) * c.y; if (y > roof[xi * GZ + zi]) roof[xi * GZ + zi] = y; }
                }
                // the row of Drivers.Table.cs: where the front side window begins behind him, its upper edge at his brow, the roof over his head (the shell's own metres, before the car's stretch and lift)
                {
                    var e0 = seat.Fit.eye; bool Glass(float z, float y, out float x0)
                    {
                        x0 = 0f; bool g = false; for (int k = 0; k < t.Length; k += 3)
                        {
                            Vector3 a = v[t[k]], b = v[t[k + 1]], c = v[t[k + 2]]; if (Mathf.Min(a.y, Mathf.Min(b.y, c.y)) > y || Mathf.Max(a.y, Mathf.Max(b.y, c.y)) < y || Mathf.Min(a.z, Mathf.Min(b.z, c.z)) > z || Mathf.Max(a.z, Mathf.Max(b.z, c.z)) < z) continue; float d = (b.z - c.z) * (a.y - c.y) + (c.y - b.y) * (a.z - c.z); if (Mathf.Abs(d) < 1e-9f) continue;
                            float p = ((b.z - c.z) * (y - c.y) + (c.y - b.y) * (z - c.z)) / d, q = ((c.z - a.z) * (y - c.y) + (a.y - c.y) * (z - c.z)) / d; if (p < 0f || q < 0f || p + q > 1f) continue; float x = (p * a.x + q * b.x + (1f - p - q) * c.x) * side; if (x < 0.3f || x <= x0) continue; x0 = x; var w = p * uv[t[k]] + q * uv[t[k + 1]] + (1f - p - q) * uv[t[k + 2]]; g = mask.GetPixelBilinear(w.x, w.y).r > 0.5f;
                        }
                        return g;
                    }
                    float y0 = e0.y - 0.05f, z0 = e0.z + 0.2f; while (z0 < e0.z + 0.45f && !Glass(z0, y0, out _)) z0 += 0.01f; float rear = z0; int gap = 0; for (float z = z0; z > e0.z - 0.8f && gap < 2; z -= 0.01f) if (Glass(z, y0, out _)) { rear = z; gap = 0; } else gap++;
                    float ez = Mathf.Max(e0.z, rear + Drivers.BehindM), top = 9f; foreach (float dz in new[] { 0f, -0.05f, -0.1f }) { float y = e0.y - 0.05f, last = y; int miss = 0; for (; y < e0.y + 0.3f && miss < 3; y += 0.01f) if (Glass(ez + dz, y, out _)) { last = y; miss = 0; } else miss++; top = Mathf.Min(top, last); }
                    float over = 9f; for (float x = e0.x - 0.09f; x <= e0.x + 0.091f; x += 0.02f) for (float z = ez - 0.2f; z <= ez + 0.021f; z += 0.02f) over = Mathf.Min(over, roof[Mathf.RoundToInt((x + 1f) * 50f) * GZ + Mathf.RoundToInt((z + 2f) * 50f)]);
                    float ls = body.LengthScale, up = body.BodyLift; L($"TABLE            [\"{key}\"] = new Cab({rear / ls:0.00}f, {top - up:0.00}f, {over - up:0.000}f),   // eye {e0.z:0.00}, {e0.y:0.00}; stretch {ls:0.000}, lift {up:0.000}");
                }
                var tight = new List<(float air, int id, float down)>();
                foreach (int id in PeopleCast.Select)
                {
                    var s = Drivers.Put(car, id); if (s == null || s.Root == null) continue; Drivers.Step(0f); s.Man.BakeMesh(baked, true); var to = car.transform.worldToLocalMatrix * s.Man.transform.localToWorldMatrix; var w = baked.vertices; float air = 9f, up = s.Root.localPosition.y - 0.05f;
                    for (int i = 0; i < s.Corners; i++) { var p = to.MultiplyPoint3x4(w[i]); if (p.y < up) continue; int xi = Mathf.Clamp(Mathf.RoundToInt((p.x + 1f) * 50f), 0, GX - 1), zi = Mathf.Clamp(Mathf.RoundToInt((p.z + 2f) * 50f), 0, GZ - 1); air = Mathf.Min(air, roof[xi * GZ + zi] - p.y); }
                    tight.Add((air, id, -s.Shift.y));
                }
                L($"  air over the head, of {tight.Count}: median {tight.OrderBy(q => q.air).ElementAt(tight.Count / 2).air * 100f:0.0} cm; lowered {tight.Min(q => q.down) * 100f:0}..{tight.Max(q => q.down) * 100f:0} cm; under 0.8 cm: {string.Join(" ", tight.Where(q => q.air < 0.008f).OrderBy(q => q.air).Select(q => $"{q.id:000}({q.air * 100f:0.0})"))}");
            }
            catch (System.Exception e) { L("FAIL panes " + key + ": " + e); }
            finally { Drivers.Clear(); DriveSide.Override = null; Object.DestroyImmediate(mask); Object.DestroyImmediate(baked); }
        }

        /// <summary>Made people for the tool (People/Wear.cs), by number: 1001 the tallest and heaviest, 1002 the smallest and leanest, 1003 one as anybody makes him, 1004 tall and lean, 1005 small and heavy.</summary>
        static void MadeOnes()
        {
            if (!Wear.Ready) return; Wear.Look L_(string of, int frame, int cm, int kg) { var l = Wear.Start(System.Array.FindIndex(Wear.ReadyLooks, q => q.name == of)); l.frame = frame; l.height = cm; l.weight = kg; return l; }
            var all = new[] { L_("GARAGE", 2, Wear.HighCm, Wear.HeavyBy), L_("CLUB", 1, Wear.LowCm, Wear.LeanBy), L_("STREET", 0, 178, 5), L_("TRACKSIDE", 1, Wear.HighCm, Wear.LeanBy), L_("DOWNTOWN", 2, Wear.LowCm, Wear.HeavyBy), L_("CLUB", 1, 172, 14), L_("STREET", 0, 181, 14) }; Wear.Shaped(all[5], 4); Wear.Shaped(all[6], 6);   // (1006 and 1007: two of the shapes of Creator_v22)
            for (int i = 0; i < all.Length; i++) if (!PeopleKit.Has(Wear.Id + 1 + i) || PeopleKit.Load(Wear.Id + 1 + i) == null) Wear.Aside(all[i], Wear.Id + 1 + i); Wear.Close();
        }

        /// <summary>The extremes in every car that has a driver: the measures, and a look at the ones named in PSX_DRV_ONLY.</summary>
        static void Extremes(CarController car)
        {
            foreach (var o in Object.FindObjectsByType<CarController>(FindObjectsSortMode.None)) if (o != car && Vector3.Distance(o.transform.position, car.transform.position) < 30f) o.gameObject.SetActive(false);
            Hour("day"); var see = Env("PSX_DRV_ONLY", "rx7_fd_93").Split(','); foreach (var key in Keys())
            {
                try
                {
                    var body = Shell(car, key); if (body == null || !Drivers.Masked(body)) continue; Steer(car, 0f); float side = DriveSide.IsRHD(car) ? 1f : -1f; var t = car.transform; Vector3 P(float x, float y, float z) => t.TransformPoint(new Vector3(x, y, z));
                    foreach (int id in Env("PSX_DRV_IDS", "8,1001,1002,1004,1005").Split(',').Select(int.Parse))
                    {
                        MadeOnes(); var seat = Drivers.Put(car, id); if (seat == null || seat.Root == null) { L($"FAIL {id} does not sit in {key}"); continue; } Drivers.Step(0f); L($"made: {key} {id} at {seat.Root.localPosition:F2} moved {seat.Shift:F2}, reaches {seat.Broad:0.000}, fit {seat.Fit.scale:0.000} x {seat.Fit.ScaleY / seat.Fit.scale:0.000} x {seat.Fit.widthFit:0.000}"); Inside(seat, body, 0f); float eye = seat.Root.localPosition.y;
                        if (see.Contains(key)) { Small($"made_{key}_{id}_side", P(side * 3.3f, eye + 0.1f, -0.1f), P(0f, eye - 0.25f, -0.15f), 34f); Small($"made_{key}_{id}_front", P(side * 1.3f, eye + 0.35f, 4.6f), P(0f, eye - 0.25f, 0f), 24f); if (id != 8) { Drivers.Clear(); CarBodyShown(body, false); seat = Drivers.Put(car, id); Drivers.Step(0f); Small($"made_{key}_{id}_bare", P(side * 2.6f, eye + 0.1f, 0.6f), P(side * 0.35f, eye - 0.3f, 0f), 34f); CarBodyShown(body, true); } }
                    }
                }
                catch (System.Exception e) { L("FAIL " + key + ": " + e); }
                finally { Drivers.Clear(); DriveSide.Override = null; }
            }
        }
        static void CarBodyShown(CarBody b, bool on) => b.bodyRenderer.enabled = on;

        /// <summary>One look into every car that has a driver.</summary>
        static void All(CarController car)
        {
            foreach (var o in Object.FindObjectsByType<CarController>(FindObjectsSortMode.None)) if (o != car && Vector3.Distance(o.transform.position, car.transform.position) < 30f) o.gameObject.SetActive(false);
            Hour("day"); int n = 0, mine = int.Parse(Env("PSX_DRV_MINE", "8")); var some = Env("PSX_DRV_ONLY", "").Split(',').Where(s => s != "").ToList();
            foreach (var key in Keys())
            {
                if (some.Count > 0 && !some.Contains(key)) continue;
                try
                {
                    var body = Shell(car, key); if (body == null || !Drivers.Masked(body)) { L($"all: {key} stays empty"); continue; } Steer(car, 0f); int id = Drivers.FigureFor(key, new[] { mine }); var seat = Drivers.Put(car, id); if (seat == null || seat.Root == null) { L("FAIL nobody sits in " + key); continue; }
                    Drivers.Step(0f); bool rhd = DriveSide.IsRHD(car); float side = rhd ? 1f : -1f; var t = car.transform; Vector3 P(float x, float y, float z) => t.TransformPoint(new Vector3(x, y, z)); L($"all: {key}, {(rhd ? "right" : "left")} hand drive, figure {id:000}, eye {seat.Root.localPosition:F2}"); Inside(seat, body, 0f); float eye = seat.Root.localPosition.y;
                    void Two(string w, bool front) { cam.fieldOfView = 30f; Small($"all_{key}_{w}side", P(side * 3.3f, eye + 0.1f, -0.1f), P(0f, eye - 0.25f, -0.15f), 34f); if (front) Small($"all_{key}_{w}front", P(side * 1.3f, eye + 0.35f, 4.6f), P(0f, eye - 0.3f, 0.2f), 27f); }
                    Two("", true); Drivers.Put(car, mine); Drivers.Step(0f); Two("mine_", false); Drivers.Clear(); n++;
                }
                catch (System.Exception e) { L("FAIL " + key + ": " + e); }
                finally { Drivers.Clear(); DriveSide.Override = null; }
            }
            L($"all: {n} shells");
        }
        /// <summary>The figure in black, the darkest and the lightest face in the same car, by the hour, with the numbers of the shader as they are or as PSX_DRV_LOOKS gives them
        /// ("floor:lift:window:edge", several with a comma).</summary>
        static void Dark(CarController car)
        {
            foreach (var o in Object.FindObjectsByType<CarController>(FindObjectsSortMode.None)) if (o != car && Vector3.Distance(o.transform.position, car.transform.position) < 30f) o.gameObject.SetActive(false);
            var by = PeopleCast.Select.Select(i => (id: i, skin: Drivers.FaceOf(i))).OrderBy(x => x.skin).ToList(); L("faces, dark to light: " + string.Join(", ", by.Select(x => $"{x.id:000} {x.skin:0.000}")));
            var who = Env("PSX_DRV_WHO", "") is { Length: > 0 } w ? w.Split(',').Select(int.Parse).ToArray() : new[] { 20, by[0].id, by[by.Count - 1].id }; var looks = Env("PSX_DRV_LOOKS", "").Split(',');
            foreach (var key in Env("PSX_DRV_ONLY", "rx7_fd_93").Split(','))
            {
                var body = Shell(car, key); if (body == null) continue; Steer(car, 0f); float side = DriveSide.IsRHD(car) ? 1f : -1f; var t = car.transform; Vector3 P(float x, float y, float z) => t.TransformPoint(new Vector3(x, y, z));
                foreach (var h in Env("PSX_DRV_HOURS", "day,dusk").Split(','))
                {
                    Hour(h);
                    for (int k = 0; k < looks.Length; k++) foreach (int id in who)
                    {
                        var seat = Drivers.Put(car, id); if (seat == null || seat.Root == null) { L($"FAIL {id} does not sit in {key}"); continue; }
                        Drivers.Step(0f); var f = looks[k].Split(':'); string[] names = { "_OwnFloor", "_OwnLift", "_FarWindow", "_FarEdge" }; if (f.Length == 4) foreach (var m in seat.Man.sharedMaterials) for (int i = 0; i < 4; i++) if (m.HasProperty(names[i])) m.SetFloat(names[i], float.Parse(f[i], System.Globalization.CultureInfo.InvariantCulture));
                        float eye = seat.Root.localPosition.y; string n = $"dark_{key}_{h}_{k}_{id:000}"; Small(n + "_side", P(side * 3.3f, eye + 0.1f, -0.1f), P(0f, eye - 0.25f, -0.15f), 34f); if (Env("PSX_DRV_FRONT", "1") == "1") Small(n + "_front", P(side * 1.3f, eye + 0.35f, 4.6f), P(0f, eye - 0.3f, 0.2f), 27f); Drivers.Clear();
                    }
                }
                DriveSide.Override = null;
            }
        }
        static void Small(string name, Vector3 eye, Vector3 at, float fov) { cam.fieldOfView = fov; File.WriteAllBytes(Path.Combine(dir, name + ".png"), Pixels(eye, Quaternion.LookRotation(at - eye, Vector3.up), 960, 540)); }

        /// <summary>The RX-7 the owner drove when he asked (12-31): the Japanese one, its wheel on the right.</summary>
        internal const string HisRx7 = "mazda_rx_7_type_r_s__fd__j___95";
        static CarSpec SpecFor(string key) => CarCatalog.All.FirstOrDefault(s => s.id == HisRx7 && CarModelLibrary.KeyFor(s) == key) ?? CarCatalog.All.FirstOrDefault(s => CarModelLibrary.KeyFor(s) == key);

        /// <summary>The glass of one side broken, as a hit there leaves it.</summary>
        internal static void Smash(CarController car, CarSpec spec, int side, string id, int hit)
        {
            var body = car.GetComponentInChildren<CarBody>(); var t = car.transform; var box = car.GetComponent<BoxCollider>(); var st = new LifeState(); var owned = CarMarket.MakeOwnedCar(st, spec, 90, 60000f, spec.price); owned.id = id;
            LifeSimSelfTest.DvCrash(st, owned, hit, DamageModel.ZSide, side, 7f, (DamageModel.PanelId, 3, DamageModel.ZSide, side)); var radii = new float[4]; for (int i = 0; i < 4; i++) radii[i] = car.WheelRadiusOf(i);
            var look = DamageView.LookOf(owned); DamageView.Dress(t, body.bodyRenderer, box.center, box.size, owned, body.Def, body.LengthScale, body.wheelRenderers, radii); DamageCabin.ForCar(car, body, look); DamageCabin.Step(true);
        }

        static CarBody Shell(CarController car, string key)
        {
            var spec = SpecFor(key); var def = CarModelLibrary.Load(key); var body = car.GetComponentInChildren<CarBody>(); if (def == null || body == null) return null; DriveSide.Override = spec != null && DriveSide.IsRHD(spec.id); body.Apply(def, 0); PSXTexDecode.StampTree(car.gameObject); Physics.SyncTransforms(); return body;
        }

        static void Steer(CarController car, float deg) { for (int k = 0; k < 2 && car.wheelHubs != null && k < car.wheelHubs.Length; k++) if (car.wheelHubs[k] != null) car.wheelHubs[k].localRotation = Quaternion.Euler(0f, deg, 0f); }

        static void Shot(string name, Vector3 eye, Vector3 at, float fov, Vector3 up) { cam.fieldOfView = fov; Shoot(name, eye, Quaternion.LookRotation(at - eye, up)); }

        /// <summary>1080 lines and sorted for this camera, as in the game (in edit mode nobody else calls Drivers.ForCamera).</summary>
        static void Shoot(string name, Vector3 eye, Quaternion rot) => File.WriteAllBytes(Path.Combine(dir, name + ".png"), Pixels(eye, rot, 1920, 1080));

        static byte[] Pixels(Vector3 eye, Quaternion rot, int w, int h, bool png = true)
        {
            cam.transform.SetPositionAndRotation(eye, rot); StreetLights.Push(eye, rot * Vector3.forward); Drivers.ForCamera(cam); var rt = RenderTexture.GetTemporary(w, h, 32, RenderTextureFormat.ARGB32);
            RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt }); var was = RenderTexture.active; RenderTexture.active = rt; var t = new Texture2D(w, h, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            RenderTexture.active = was; RenderTexture.ReleaseTemporary(rt); byte[] b = null; if (png) { t.Apply(); b = t.EncodeToPNG(); } Object.DestroyImmediate(t); return b;
        }

        static void One(CarController car, string key, int id, string who, string[] parts)
        {
            var body = Shell(car, key); if (body == null) { L("FAIL no shell " + key); return; }
            var spec = SpecFor(key); bool rhd = DriveSide.IsRHD(car); var box = car.GetComponent<BoxCollider>(); var t = car.transform; L($"{who}: {key} as {(spec != null ? spec.id : "-")}, {(rhd ? "right" : "left")} hand drive, figure {id:000}, {CarHD.Diag(body.bodyRenderer.sharedMaterial)}");
            Steer(car, 0f); MadeOnes(); var seat = Drivers.Put(car, id); if (seat == null || seat.Root == null) { L($"FAIL nobody sits in {key} (mask {Drivers.Masked(body)}, kit loop of the seat {(PeopleKit.Load(id) != null ? PeopleKit.Load(id).LoopOf(Drivers.SeatKind) : -9)})"); return; }
            L($"  sits at {seat.Root.localPosition:F3}, fit {seat.Fit.scale:0.000} x {seat.Fit.ScaleY / seat.Fit.scale:0.000} high x {seat.Fit.widthFit:0.000} wide, {seat.Man.sharedMesh.vertexCount} corners, {seat.Man.sharedMesh.GetIndexCount(0) / 3} triangles; shell {body.bodyFilter.sharedMesh.triangles.Length / 3}");
            foreach (float s in new[] { 0f, 10f, -10f }) { Steer(car, s); Drivers.Step(0f); Inside(seat, body, s); }
            if (parts.Contains("two"))
                foreach (var h in new[] { "day", "night" })
                {
                    Hour(h); Steer(car, 0f); Drivers.Step(0f);
                    ChaseCamera.SteadyPose(ChaseCamera.View.Chase, 16f / 9f, 0f, 40f, t, ChaseCamera.FrameOf(car.gameObject), ChaseCamera.LiveDials(), out var ce, out var cr, out var cf, out _); cam.fieldOfView = cf; Shoot($"{who}_{h}_1chase", ce, cr);
                    float side = rhd ? 1f : -1f; Vector3 P(float x, float y, float z) => t.TransformPoint(new Vector3(x, y, z)); var mid = P(0f, 0.85f, -0.1f);
                    Shot($"{who}_{h}_2side_his", P(side * 3.4f, 1.25f, 0.2f), mid, 34f, Vector3.up); Shot($"{who}_{h}_3side_other", P(-side * 3.4f, 1.25f, 0.2f), mid, 34f, Vector3.up);
                    Shot($"{who}_{h}_4front", P(side * 1.6f, 1.45f, 4.4f), P(0f, 0.8f, 0.3f), 30f, Vector3.up); Shot($"{who}_{h}_5rear", P(-side * 2.2f, 1.5f, -4.4f), P(0f, 0.8f, 0f), 30f, Vector3.up);
                    Shot($"{who}_{h}_6track", P(side * 7f, 1.0f, 6f), mid, 26f, Vector3.up); Vector3 Open(float x, float z) { var e = P(x, 0f, z); if (Physics.Raycast(e + Vector3.up * 30f, Vector3.down, out var g, 60f, ~(1 << 2), QueryTriggerInteraction.Ignore)) e.y = g.point.y; return e + Vector3.up * 1.7f; }
                    var far = Open(side * 15f, 16f); if (Physics.Linecast(far, mid + Vector3.up * 0.9f)) far = Open(side * 2f, 21f); Shot($"{who}_{h}_7far", far, mid, 16f, Vector3.up);
                    Steer(car, side * 10f); Drivers.Step(0f); Shot($"{who}_{h}_8turned", P(side * 2.6f, 1.35f, 1.3f), P(side * 0.2f, 0.9f, 0f), 34f, Vector3.up);
                    if (h == "day") { Drivers.On = false; Drivers.Clear(); Steer(car, 0f); Shot($"{who}_{h}_9empty", P(side * 3.4f, 1.25f, 0.2f), mid, 34f, Vector3.up); Drivers.On = true; seat = Drivers.Put(car, id); }
                }
            if (parts.Contains("broken")) Broken(car, body, spec, who, id, rhd);
        }

        /// <summary>Is he inside his car: for each corner of his skin, how far the shell is over him and beside him; a corner with no shell over it and none beside it is outside.</summary>
        static void Inside(Drivers.Seat seat, CarBody body, float steer)
        {
            var baked = new Mesh(); seat.Man.BakeMesh(baked, true); var m = body.bodyFilter.transform.worldToLocalMatrix * seat.Man.transform.localToWorldMatrix; var scale = body.bodyFilter.transform.lossyScale; var shell = body.bodyFilter.sharedMesh; var v = shell.vertices; var tr = shell.triangles;
            for (int i = 0; i < v.Length; i++) v[i] = Vector3.Scale(v[i], scale); var pts = baked.vertices.Take(seat.Corners).Select(p => Vector3.Scale(m.MultiplyPoint3x4(p), scale)).ToArray(); Object.DestroyImmediate(baked);
            float roof = 9f, beside = 9f; int bareUp = 0, bareSide = 0; Vector3 worstUp = default, worstSide = default; float top = pts.Max(p => p.y);
            foreach (var p in pts)
            {
                float up = 99f, l = 99f, r = 99f;
                for (int k = 0; k < tr.Length; k += 3)
                {
                    var a = v[tr[k]]; var b = v[tr[k + 1]]; var c = v[tr[k + 2]];
                    if (Mathf.Max(a.y, Mathf.Max(b.y, c.y)) > p.y && Hit(p.x, p.z, a.x, a.z, b.x, b.z, c.x, c.z, a.y, b.y, c.y, out float y) && y > p.y) up = Mathf.Min(up, y - p.y);
                    if (Hit(p.y, p.z, a.y, a.z, b.y, b.z, c.y, c.z, a.x, b.x, c.x, out float x)) { if (x > p.x) r = Mathf.Min(r, x - p.x); else l = Mathf.Min(l, p.x - x); }
                }
                if (up > 50f) bareUp++; if (l > 50f || r > 50f) bareSide++; if (up < roof) { roof = up; worstUp = p; } float s = Mathf.Min(l, r); if (s < beside) { beside = s; worstSide = p; }
            }
            L($"  wheel at {seat.WheelDeg:0} (road {steer:0}): the shell is at least {roof * 100f:0.0} cm over him (corner {worstUp:F2}), {beside * 100f:0.0} cm beside him (corner {worstSide:F2}); his top at {top:0.00} m; corners with no shell over them {bareUp}, with none on a side {bareSide} of {pts.Length}");
        }

        static bool Hit(float px, float py, float ax, float ay, float bx, float by, float cx, float cy, float az, float bz, float cz, out float z)
        {
            z = 0f; float d = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy); if (Mathf.Abs(d) < 1e-12f) return false; float u = ((by - cy) * (px - cx) + (cx - bx) * (py - cy)) / d, w = ((cy - ay) * (px - cx) + (ax - cx) * (py - cy)) / d; if (u < 0f || w < 0f || u + w > 1f) return false; z = u * az + w * bz + (1f - u - w) * cz; return true;
        }

        static void Broken(CarController car, CarBody body, CarSpec spec, string who, int id, bool rhd)
        {
            Hour("day"); Steer(car, 0f); var t = car.transform; float side = rhd ? 1f : -1f; Vector3 P(float x, float y, float z) => t.TransformPoint(new Vector3(x, y, z)); var box = car.GetComponent<BoxCollider>();
            var st = new LifeState(); var owned = CarMarket.MakeOwnedCar(st, spec, 90, 60000f, spec.price); owned.id = "drv_" + who; int hit = 94000;
            LifeSimSelfTest.DvCrash(st, owned, hit++, DamageModel.ZSide, (int)side, 7f, (DamageModel.PanelId, 3, DamageModel.ZSide, (int)side)); var radii = new float[4]; for (int i = 0; i < 4; i++) radii[i] = car.WheelRadiusOf(i);
            var look = DamageView.LookOf(owned); DamageView.Dress(t, body.bodyRenderer, box.center, box.size, owned, body.Def, body.LengthScale, body.wheelRenderers, radii); DamageCabin.ForCar(car, body, look); DamageCabin.Step(true); Drivers.Step(0f);
            var dc = car.GetComponent<DamageCabin>(); L($"  broken: panes {look.panes}, the cockpit through it {(dc != null && dc.HasCabin ? "drawn" : "not drawn")}");
            foreach (var h in new[] { "day", "dusk", "night" }) { Hour(h); Shot($"{who}_{h}_b1broken", P(side * 2.8f, 1.35f, 0.4f), P(0f, 0.85f, -0.1f), 36f, Vector3.up); Shot($"{who}_{h}_b2broken_front", P(side * 2.4f, 1.4f, 3.4f), P(0f, 0.85f, 0f), 34f, Vector3.up); }
            Hour("day"); Drivers.Clear(); Shot($"{who}_day_b3broken_empty", P(side * 2.8f, 1.35f, 0.4f), P(0f, 0.85f, -0.1f), 36f, Vector3.up); owned.faults.Clear(); if (owned.history != null) owned.history.Clear(); DamageView.Dress(t, body.bodyRenderer, box.center, box.size, owned, body.Def, body.LengthScale, body.wheelRenderers, radii); DamageCabin.ForCar(car, body, DamageView.LookOf(owned));
            int door = rhd ? CarParts.DoorR : CarParts.DoorL; if ((CarParts.Available(body.Def) & door) == 0) { L("  " + body.Def.name + " has no door that opens"); return; }
            var cp = CarParts.Set(body.bodyFilter, body.Def, door, true); Drivers.Put(car, id); Drivers.Step(0f); L("  door " + (cp != null ? "open" : "REFUSED")); Shot($"{who}_day_d1door", P(side * 3.4f, 1.45f, -0.5f), P(0f, 0.75f, 0.1f), 36f, Vector3.up); Shot($"{who}_day_d2door_front", P(side * 2.4f, 1.4f, 3.4f), P(0f, 0.85f, 0f), 34f, Vector3.up);
            CarParts.Set(body.bodyFilter, body.Def, CarParts.Hood, true); Drivers.Step(0f); Shot($"{who}_day_d3hood", P(side * 3.4f, 1.45f, 0.4f), P(0f, 0.85f, 0f), 36f, Vector3.up); CarParts.Set(body.bodyFilter, body.Def, 0, true);
        }

        /// <summary>Eight cars on the screen, three ways, in the order A,B,C,C,B,A over and over; wall clock with the picture read back.</summary>
        static void Cost(CarController mine, List<CarController> field, (string key, int id)[] pairs)
        {
            Drivers.Clear(); Hour("day"); var t = mine.transform; var cars = new List<CarController> { mine }; cars.AddRange(field.Take(7)); var before = Shader.Find("PSX/CarPaintBefore"); var now = Shader.Find("PSX/CarPaint"); if (before == null) L("  (the paint as it was before is not in the project: row OFF and ON only)");
            for (int i = 0; i < cars.Count; i++) { cars[i].gameObject.SetActive(true); Shell(cars[i], pairs[i % pairs.Length].key); if (i > 0) cars[i].transform.SetPositionAndRotation(t.position + t.right * ((i % 2) * 3.2f) + t.forward * (i / 2 * 6.0f), t.rotation); } Physics.SyncTransforms();
            Vector3 eye = t.TransformPoint(new Vector3(-7f, 3.2f, -3f)); var rot = Quaternion.LookRotation(t.TransformPoint(new Vector3(1.5f, 0.6f, 8f)) - eye); cam.fieldOfView = 55f; var figs = PeopleCast.Select; var mats = cars.SelectMany(c => c.GetComponentsInChildren<Renderer>()).SelectMany(r => r.sharedMaterials).Where(m => m != null && m.shader == now).Distinct().ToList();
            string[] ways = before != null ? new[] { "before", "off", "on", "made" } : new[] { "off", "on", "made" }; MadeOnes(); var ms = ways.ToDictionary(w => w, w => new List<double>());
            void Way(string w) { foreach (var m in mats) { var s = w == "before" ? before : now; if (m.shader != s) { int q = m.renderQueue; m.shader = s; m.renderQueue = q; } } if (w == "on" || w == "made") { for (int i = 0; i < cars.Count; i++) Drivers.Put(cars[i], i == 0 && w == "made" && PeopleKit.Has(Wear.Id + 3) ? Wear.Id + 3 : figs[i * 4 % figs.Length]); Drivers.Step(0f); } else Drivers.Clear(); }
            for (int round = 0; round < 8; round++)
                foreach (var w in round % 2 == 0 ? ways : ways.Reverse().ToArray())
                {
                    Way(w); for (int k = 0; k < 4; k++) Pixels(eye, rot, 1920, 1080, false);
                    for (int k = 0; k < 40; k++) { if (w == "on" || w == "made") Drivers.Step(0.016f); var sw = System.Diagnostics.Stopwatch.StartNew(); Pixels(eye, rot, 1920, 1080, false); ms[w].Add(sw.Elapsed.TotalMilliseconds); }
                    if (round == 0) File.WriteAllBytes(Path.Combine(dir, "cost_" + w + ".png"), Pixels(eye, rot, 1920, 1080));
                }
            double At(List<double> l, double q) { var a = l.OrderBy(x => x).ToList(); return a[(int)((a.Count - 1) * q)]; }
            L($"COST, {cars.Count} cars, {Drivers.Seats.Count} drivers at the end, 1920x1080, wall clock with read back"); foreach (var w in ways) L($"  {w,-7} median {At(ms[w], .5):0.00} ms, slow tenth {At(ms[w], .9):0.00}, fast tenth {At(ms[w], .1):0.00}");
            Way("on"); var s2 = System.Diagnostics.Stopwatch.StartNew(); for (int k = 0; k < 500; k++) { Steer(cars[k % cars.Count], (k % 40) - 20f); Drivers.Step(0.016f); Drivers.ForCamera(cam); } L($"  the processor's part: {s2.Elapsed.TotalMilliseconds / 500 * 1000:0} us a frame"); Way("off");
        }
    }
}
