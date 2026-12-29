using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE CABIN BEHIND AN OPEN DOOR (147b; the dash 148): its lining, its two seats and its dash are there while a door or the hatch is open and only then,
    /// nothing of them stands outside the car, straight, crushed, on a dented roof and repaired, and no collider comes with them.
    /// And the pictures: outdoors and in the garage on foot, on MY CARS, by day and by night, as PC147 had it and as it
    /// is now.
    /// </summary>
    public static class CabinCheck
    {
        static Renderer Of(MeshFilter mf, string name) => CarParts.Find(mf) == null ? null : mf.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name == name);
        static bool Drawn(MeshFilter mf, string name) { var r = Of(mf, name); return r != null && r.enabled && r.GetComponent<MeshFilter>().sharedMesh != null; }
        static Mesh MeshOf(Renderer r) => r.GetComponent<MeshFilter>().sharedMesh;

        public static string State(MeshFilter mf) =>
            CarParts.Find(mf) == null ? "shut" : $"lining {(Drawn(mf, "CabinLining") ? MeshOf(Of(mf, "CabinLining")).GetIndexCount(0) / 3 + " triangles" : "off")}, seats {(Drawn(mf, "Seat_L") && Drawn(mf, "Seat_R") ? "in" : "out")}, dash {(Drawn(mf, "Dash") ? "in" : "out")}";

        public static bool Right(MeshFilter mf, bool seats, bool dashMayGo = false) => Drawn(mf, "CabinLining") && Drawn(mf, "Seat_L") == seats && Drawn(mf, "Seat_R") == seats && (dashMayGo || Drawn(mf, "Dash") == (seats && CarParts.Dash));

        /// <summary>The backs of the doors and the hatch: "" when each is drawn exactly while its panel is and wears its panel's own mesh, bent or not.</summary>
        public static string Backs(MeshFilter mf, bool want)
        {
            var bad = new List<string>(); int n = 0;
            foreach (var t in mf.GetComponentsInChildren<Transform>(true))
            {
                if (t.name != "Back" || t.parent == null || !t.parent.TryGetComponent(out MeshRenderer front)) continue;
                n++; var r = t.GetComponent<MeshRenderer>(); bool up = want && front.enabled;
                if (r.enabled != up) bad.Add($"{t.parent.name}'s back {(r.enabled ? "drawn" : "not drawn")}");
                else if (up && MeshOf(r) != MeshOf(front)) bad.Add($"{t.parent.name}'s back wears another mesh");
                if (r.sharedMaterial == null || r.sharedMaterial.GetFloat("_Cull") != 1f) bad.Add($"{t.parent.name}'s back does not draw backs");
            }
            return n == 0 && want ? "no backs" : string.Join(", ", bad);
        }

        /// <summary>The carpet: how much of the lining lies on the floor the seats stand on (under them, half a centimetre at most), m2.</summary>
        static float CarpetArea(MeshFilter mf)
        {
            var lr = Of(mf, "CabinLining"); var seat = Of(mf, "Seat_R"); if (lr == null || seat == null) return 0f;
            float floor = seat.transform.localPosition.y;
            var m = MeshOf(lr); var v = m.vertices; var t = m.triangles; float area = 0f;
            for (int i = 0; i < t.Length; i += 3) { var x = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]); if (x.y > 0.7f * x.magnitude && v[t[i]].y < floor && v[t[i]].y > floor - 0.005f) area += x.magnitude * 0.5f; }
            return area;
        }

        /// <summary>What of the cabin stands outside the car as it is now (the body it wears, its doors shut): the lining's faces with no skin right
        /// behind them, the seats' points with a skin between them and the middle of the cabin.</summary>
        public static string Outside(Transform shell, MeshFilter mf, CarModelDef def, out int checkedPoints)
        {
            checkedPoints = 0; var made = new List<GameObject>(); var bad = new List<string>();
            bool back = Physics.queriesHitBackfaces; Physics.queriesHitBackfaces = true;
            try
            {
                MeshCollider Wall(Mesh m, string n) { var g = new GameObject(n); g.transform.SetParent(mf.transform, false); made.Add(g); var c = g.AddComponent<MeshCollider>(); c.sharedMesh = m; return c; }
                var body = Wall(mf.sharedMesh, "body");
                var walls = new List<MeshCollider> { body };
                Bounds doors = default; bool any = false;
                foreach (var op in def.openingParts)
                    if (op.name.StartsWith("Door"))
                    {
                        walls.Add(Wall(op.mesh, op.name));
                        if (!any) { doors = op.mesh.bounds; any = true; } else doors.Encapsulate(op.mesh.bounds);
                    }
                Physics.SyncTransforms();
                Vector3 mid = mf.transform.TransformPoint(doors.center);
                var lr = Of(mf, "CabinLining");
                if (lr != null && lr.enabled)
                {
                    var m = MeshOf(lr); var v = m.vertices; var t = m.triangles; int bare = 0; float area = 0f, most = 0f; string at = "";
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        Vector3 a = lr.transform.TransformPoint(v[t[i]]), b = lr.transform.TransformPoint(v[t[i + 1]]), c = lr.transform.TransformPoint(v[t[i + 2]]);
                        var n = Vector3.Cross(b - a, c - a).normalized; var p = (a + b + c) / 3f; checkedPoints++;
                        // (the skin is LiningIn away towards the outside, along the way from the middle)
                        if (n == Vector3.zero || body.Raycast(new Ray(p + n * 0.004f, -n), out _, 0.012f)) continue;
                        // (a face smaller than that hair, or nearly in line with the way from the middle: it slid beside its own skin; then along that way)
                        var way = (p - mid).normalized; if (body.Raycast(new Ray(p - way * 0.002f, way), out _, 0.008f)) continue;
                        float size = Vector3.Cross(b - a, c - a).magnitude * 0.5f * 1e4f; bare++; area += size;
                        if (size > most) { most = size; var l = shell.InverseTransformPoint(p); at = $"the largest {size:0.00} cm2 at right {l.x:0.00}, up {l.y:0.00}, ahead {l.z:0.00}, looks {shell.InverseTransformDirection(n):0.0}"; }
                    }
                    if (bare > 0) bad.Add($"{bare} faces of the lining without the skin behind them, {area:0.0} cm2, {at}");
                }
                foreach (var name in new[] { "Seat_L", "Seat_R" })
                {
                    var r = Of(mf, name); if (r == null || !r.enabled) continue;
                    int through = 0; string where = "";
                    // (from the middle of the cabin at the seat's own height: the seat itself is no wall)
                    foreach (var q in MeshOf(r).vertices)
                    {
                        var w = r.transform.TransformPoint(q); checkedPoints++;
                        foreach (var from in new[] { mid, new Vector3(mid.x, w.y, mid.z) })
                        {
                            var d = w - from; float len = d.magnitude; if (len < 1e-4f) continue;
                            var hit = walls.Where(c => c.Raycast(new Ray(from, d / len), out _, len)).Select(c => c.name).FirstOrDefault();
                            if (hit == null) continue;
                            through++; if (where == "") { var l = shell.InverseTransformPoint(w); where = $"{hit} at right {l.x:0.00}, up {l.y:0.00}, ahead {l.z:0.00}"; }
                            break;
                        }
                    }
                    if (through > 0) bad.Add($"{through} points of {name} through the {where}");
                }
                var dash = Of(mf, "Dash");
                if (dash != null && dash.enabled)
                {
                    // the skins it must stay behind, the hood's too. A point is inside when it is seen from somewhere in the cabin: it has much of its own trim
                    foreach (var op in def.openingParts) if (op.name == "Hood") walls.Add(Wall(op.mesh, op.name));
                    Physics.SyncTransforms();
                    int through = 0; float most = 0f; string where = "";
                    foreach (var q in MeshOf(dash).vertices)
                    {
                        var w = dash.transform.TransformPoint(q); checkedPoints++; bool seen = false; string hit = ""; float far = 0f; Vector3 seat = new Vector3(w.x, w.y, mid.z);
                        foreach (var from in new[] { seat, mid, new Vector3(mid.x, w.y, mid.z), new Vector3(w.x, mid.y, mid.z), new Vector3(mid.x, w.y, w.z), new Vector3(w.x, Mathf.Lerp(w.y, mid.y, 0.5f), Mathf.Lerp(w.z, mid.z, 0.3f)) })
                        {
                            var d = w - from; float len = d.magnitude; if (len < 1e-4f) { seen = true; break; }
                            string name = null; foreach (var c in walls) if (c.Raycast(new Ray(from, d / len), out var h, len)) { name = c.name; if (from == seat) far = len - h.distance; break; }
                            if (name == null) { seen = true; break; }
                            hit = name;
                        }
                        if (seen) continue;
                        through++; if (far >= most) { most = far; var l = shell.InverseTransformPoint(w); where = $"{hit} at right {l.x:0.00}, up {l.y:0.00}, ahead {l.z:0.00}, {far * 1000f:0} mm"; }
                    }
                    if (through > 0) bad.Add($"{through} points of the dash through the {where}");
                }
            }
            finally { Physics.queriesHitBackfaces = back; foreach (var g in made) Object.DestroyImmediate(g); }
            return string.Join("; ", bad);
        }

        public static void Test(Transform anchor, System.Action<bool, string, string> check, System.Action<string> line)
        {
            bool parts = CarParts.On, crash = CrashShape.On;
            try
            {
                CarParts.On = CrashShape.On = CarParts.Lining = CarParts.Seats = CarParts.Dash = CarParts.Backs = CarParts.Carpet = true;
                var shells = CarModelLibrary.RacerKeys.Concat(CarModelLibrary.KeptKeys).Distinct().Select(k => CarModelLibrary.Load(k))
                    .Where(d => d != null && d.HasParts && d.openingParts.Any(o => o.name.StartsWith("Door"))).ToList();
                line("      shells with doors that open: " + string.Join(", ", shells.Select(d => d.key)));
                check(shells.Count > 0, "there is a shell with doors that open", "");
                foreach (var def in shells) One(anchor, def, check, line);
            }
            finally { CarParts.On = parts; CrashShape.On = crash; DriveSide.Override = null; }
        }

        static void One(Transform anchor, CarModelDef def, System.Action<bool, string, string> check, System.Action<string> line)
        {
            var spec = CarCatalog.All.FirstOrDefault(s => CarModelLibrary.KeyFor(s) == def.key);
            var fit = CarModelLibrary.Fit(def, spec != null ? CarModelLibrary.SpecGeometry.Of(spec) : CarModelLibrary.SpecGeometry.WidthOnly(0));
            var shell = CarShell.Spawn(anchor, def, 0, out _, solid: false, spec: spec); var mf = shell.Find("Body").GetComponent<MeshFilter>();
            Matrix4x4 box = EngineCrush.ToBox(shell, mf, def, fit); int avail = CarParts.Available(def);
            void Bend(List<Dent> l) { CrashBody.Apply(mf, box, l, true, true, def); CarParts.Find(mf)?.Step(0.016f); CarParts.Find(mf)?.Step(0.016f); }
            try
            {
                foreach (int bit in new[] { CarParts.DoorL, CarParts.DoorR, CarParts.Trunk })
                {
                    if ((avail & bit) == 0 || bit == CarParts.Trunk && !def.openingParts.Any(o => o.name == "Hatch")) continue;
                    CarParts.Set(mf, def, bit, instant: true);
                    check(Right(mf, true), $"{def.key}: {(bit == CarParts.Trunk ? "hatch" : bit == CarParts.DoorL ? "left door" : "right door")} open: the cabin is lined and has its seats", State(mf));
                    string backs = Backs(mf, true); check(backs == "", $"{def.key}: every door and the hatch shows its back to the cabin", backs);
                    CarParts.Set(mf, def, 0, instant: true);
                    check(CarParts.Find(mf) == null && mf.transform.Find("CarParts") == null, $"{def.key}: shut: all of it gone", State(mf));
                }
                if ((avail & CarParts.Hood) != 0)
                {
                    CarParts.Set(mf, def, CarParts.Hood, instant: true);
                    check(!Drawn(mf, "CabinLining") && !Drawn(mf, "Seat_L") && !Drawn(mf, "Seat_R") && !Drawn(mf, "Dash") && Backs(mf, false) == "", $"{def.key}: only the hood open: no lining, no seats, no backs", State(mf) + " " + Backs(mf, false));
                }
                CarParts.Set(mf, def, CarParts.All, instant: true);
                check(mf.GetComponentsInChildren<Collider>(true).Length == 0, $"{def.key}: no collider under the body", "");
                string o = Outside(shell, mf, def, out int n);
                check(o == "" && n > 0, $"{def.key}: straight: nothing of the cabin outside the car ({n} points)", o == "" ? State(mf) : o);
                bool side = spec != null && DriveSide.IsRHD(spec.id);
                foreach (bool right in new[] { !side, side })
                {
                    DriveSide.Override = right; CarParts.Find(mf)?.Step(0.016f); o = Outside(shell, mf, def, out n); var d = Of(mf, "Dash"); var m = d != null && d.enabled ? MeshOf(d) : null;
                    check(m != null && m.name.EndsWith(right ? "RHD" : "LHD") && o == "", $"{def.key}: driven from the {(right ? "right" : "left")}: the dash is in it and nothing of it outside ({n} points)", o != "" ? o : m == null ? State(mf) : $"{m.triangles.Length / 3} triangles in {m.subMeshCount} draws, {CarParts.DashMs:0} ms beside the game");
                }
                DriveSide.Override = null; CarParts.Find(mf)?.Step(0.016f);
                CarParts.Dash = false; CarParts.Find(mf)?.Step(0.016f); check(!Drawn(mf, "Dash") && Drawn(mf, "Seat_R"), $"{def.key}: the dash's LAB row off: no dash, the seats as before", State(mf)); CarParts.Dash = true; CarParts.Find(mf)?.Step(0.016f);
                float carpet = CarpetArea(mf); check(carpet > 2f, $"{def.key}: the floor under the seats lies under the lining", $"{carpet:0.0} m2 of floor");
                check(StreetLights.AimedTailLamps, "a car's tail lamps light what is behind it, not its cabin", "");
                var seat = Of(mf, "Seat_R"); var rest = MeshOf(Of(mf, "CabinLining"));
                if (seat != null) line($"      {def.key}: seats {seat.transform.localScale.x:0.00} of their size, {seat.bounds.min.y - shell.position.y:0.00} to {seat.bounds.max.y - shell.position.y:0.00} m up, {Mathf.Abs(seat.transform.localPosition.x):0.00} m from the middle; {MeshOf(seat).GetIndexCount(0) / 3} triangles each");
                foreach (var (name, dents) in new (string, List<Dent>)[] {
                    ("straight 45 mph", new List<Dent> { EngineCrush.At(def, fit, "straight", 45f).dent }), ("corner left 45 mph", new List<Dent> { EngineCrush.At(def, fit, "corner left", 45f).dent }),
                    ("corner right 55 mph", new List<Dent> { EngineCrush.At(def, fit, "corner right", 55f).dent }), ("tail 45 mph", new List<Dent> { EngineCrush.At(def, fit, "tail", 45f).dent }),
                    ("straight 120 mph", new List<Dent> { EngineCrush.At(def, fit, "straight", 120f).dent }),
                    ("a scratch on the door", new List<Dent> { new Dent { p = new Vector3(def.colliderSize.x * 0.5f, -0.1f, 0.1f), d = Vector3.left, a = 0.3f, b = 0.2f, depth = 0.01f, seed = 0.9f } }),
                    ("the roof 25 cm down", new List<Dent> { new Dent { p = new Vector3(0f, def.colliderSize.y * 0.5f, 0f), d = Vector3.down, a = 0.9f, b = 0.9f, depth = 0.25f, seed = 1.7f } }) })
                {
                    Bend(dents); double ms = CarParts.LiningMs;
                    o = Outside(shell, mf, def, out n);
                    check(o == "" && Drawn(mf, "CabinLining"), $"{def.key}: {name}: nothing of the cabin outside the car ({n} points)", o == "" ? State(mf) + $", lined again in {ms:0.0} ms beside the game, {CarParts.LiningMainMs:0.0} ms in it (editor)" : o);
                    line($"      {def.key}: {name}: {State(mf)}, body changed {CrashBody.VersionOf(mf) != 0}"); if (name == "a scratch on the door") check(Drawn(mf, "Dash"), $"{def.key}: {name}: the dash stays", State(mf));
                    check(CrashBody.VersionOf(mf) == 0 || MeshOf(Of(mf, "CabinLining")) != rest, $"{def.key}: {name}: lined from the bent body", "");
                    string backs = Backs(mf, true); check(backs == "", $"{def.key}: {name}: the panels' backs bent with them", backs);
                }
                Bend(null); CarParts.Set(mf, def, CarParts.All, instant: true); CarParts.Find(mf)?.Step(0.016f);
                check(Right(mf, true) && MeshOf(Of(mf, "CabinLining")) == rest, $"{def.key}: repaired: the straight lining and the seats again", State(mf));
            }
            finally { CarParts.TearDown(mf); CarEngineBay.Release(mf); Object.DestroyImmediate(shell.gameObject); }
        }

        // ================= the pictures =================

        public static readonly string[] Looks = (System.Environment.GetEnvironmentVariable("PSX_ENG_LOOKS") ?? "1pc147,2now,3dash").Split(',');

        /// <summary>The car with these parts open as one of <see cref="Looks"/>: as PC147 had it, or with what came after, without and with the dash.</summary>
        public static void Wear(MeshFilter mf, CarModelDef def, int mask, string look)
        {
            bool now = look != "1pc147"; CarParts.TearDown(mf);
            CarParts.Backs = CarParts.Carpet = StreetLights.AimedTailLamps = now; CarParts.Dash = look == "3dash";
            ((System.Collections.IDictionary)typeof(CarParts).GetField("cabins", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetValue(null)).Clear();
            if (mask != 0) CarParts.Set(mf, def, mask, instant: true);
            CarParts.Find(mf)?.Step(0.016f); PSXTexDecode.StampTree(mf.gameObject);
        }

        /// <summary>MY CARS: the turntable in the home garage at the angles of z_doors.jpg, and from behind.</summary>
        public static void MyCars(string outDir, int w, int h, System.Action<string> line)
        {
            LifeSimManager.UseScratchSave("cabinlook");
            try
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var cgo = new GameObject("canvas", typeof(Canvas)); var panel = new GameObject("panel").AddComponent<RectTransform>(); panel.SetParent(cgo.transform, false); panel.sizeDelta = new Vector2(w, h);
                var v = new GameObject("viewer").AddComponent<CarViewer>(); v.RoomFor = () => "Home";
                var spec = CarCatalog.All.First(s => CarModelLibrary.KeyFor(s) == "civic_eg"); v.Show(spec); var def = v.Shown;
                foreach (int hour in new[] { TimeOfDay.Noon, TimeOfDay.Night })
                {
                    CarViewer.PreviewHour = hour; CarViewer.PreviewCover = 0f;
                    foreach (Transform c in panel) Object.DestroyImmediate(c.gameObject);
                    v.AttachStudio(panel); v.RenderNow();
                    if (v.Room == null) line("NO ROOM: the black stage");
                    var mf = v.BodyRenderer.GetComponent<MeshFilter>();
                    foreach (var look in Looks)
                    {
                        Wear(mf, def, CarParts.DoorL | CarParts.DoorR, look);
                        foreach (float yaw in new[] { 110f, 250f, 30f, 330f, 111f })
                        {
                            // (111: only the near door open: what is seen over it at 110 is the room behind the car, through both doorways)
                            if (yaw == 111f) { CarParts.Set(mf, def, CarParts.DoorR, instant: true); CarParts.Find(mf)?.Step(0.016f); }
                            v.TurnBy(yaw - v.Yaw); v.Tick(0f, 0f); v.RenderNow();
                            var keep = RenderTexture.active; RenderTexture.active = v.StudioTexture; var t = new Texture2D(v.StudioTexture.width, v.StudioTexture.height, TextureFormat.RGB24, false);
                            t.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0); t.Apply(); RenderTexture.active = keep;
                            File.WriteAllBytes(Path.Combine(outDir, $"cabin_mycars{(hour == TimeOfDay.Night ? "night" : "day")}_{yaw:0}_{look}.png"), t.EncodeToPNG()); Object.DestroyImmediate(t);
                        }
                        line($"MY CARS {(hour == TimeOfDay.Night ? "night" : "day")} {look}: {State(mf)}");
                    }
                    CarParts.TearDown(mf);
                }
            }
            finally { CarViewer.PreviewHour = -1; CarParts.Backs = CarParts.Carpet = CarParts.Dash = StreetLights.AimedTailLamps = true; LifeSimManager.UseCareerSave(); }
        }
    }
}
