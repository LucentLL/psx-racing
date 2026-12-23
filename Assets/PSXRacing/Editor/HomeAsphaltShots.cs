using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE STREET AT THE OWNER'S FRONT DOOR, ON THE CITY'S ASPHALT (homeasphalt 12-23; TextureHD.HomeStreet). The Town scene as it
    /// lies here, each view twice in one start: the LAB row "asphalt" off (the photograph, as it was) and on (now). From the
    /// walker's front door, along the kerb, down the street, on the main street, and from the driver's seat at the end of the
    /// drive, noon and night. Says what the road material wears each time, and that nothing of it is left without the HD tier.
    ///
    ///   Unity.exe -batchmode -projectPath ... -executeMethod PSXRacing.EditorTools.HomeAsphaltShots.Run   (PSX_HD=1)
    ///   -> PSXRacing_homeasphalt.txt, Screenshots/homeasphalt_*_[before / now].png
    /// </summary>
    public static class HomeAsphaltShots
    {
        const string Head = "homeasphalt_";

        [MenuItem("PSX Racing/Home Asphalt Shots")]
        public static void Run()
        {
            var log = new StringBuilder();
            int bad = 0;
            try
            {
                EditorSceneManager.OpenScene(PSXRacingBuilder.TownScenePath);
                PSXScreenshotTool.HeightOverride = 1080;
                foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude)) c.enabled = false;
                RaceHandoff.CalendarDay = 0;
                // the car a career puts on the drive
                var car = Object.FindObjectsByType<CarController>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).FirstOrDefault(c => c.GetComponent<CarBody>() != null);
                var shell = CarModelLibrary.Load("rx7_fd_99");
                if (car != null && shell != null) car.GetComponent<CarBody>().Apply(shell, 0);
                TextureTier.ApplyAll();
                foreach (bool on in new[] { false, true })
                {
                    AsphaltLook.On = on;
                    bad += Say(log, on ? "now" : "before", on);
                    Views(on ? "now" : "before", car, log);
                }
                // a phone has no HD tier: the photograph again, and nothing of the road base left on it
                System.Environment.SetEnvironmentVariable("PSX_HD", "0");
                TextureHD.OffAll();
                PSXTexDecode.StampAll();
                bad += Say(log, "without the HD tier", false);
            }
            catch (System.Exception e) { log.AppendLine("EXCEPTION " + e); bad++; }
            log.AppendLine(bad == 0 ? "HOME ASPHALT OK" : "HOME ASPHALT: " + bad + " FAULT(S)");
            File.WriteAllText(Path.Combine(Directory.GetParent(Application.dataPath).FullName, "PSXRacing_homeasphalt.txt"), log.ToString());
            Debug.Log("[HomeAsphalt]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(bad == 0 ? 0 : 1);
        }

        /// <summary>What the town's road material wears, and on what.</summary>
        static int Say(StringBuilder log, string tag, bool wantBase)
        {
            var worn = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .SelectMany(r => r.sharedMaterials.Where(m => m != null && m.name.StartsWith(TextureHD.HomeStreetMaterial)).Select(m => (r, m))).ToList();
            log.AppendLine($"=== {tag}: {worn.Count} surfaces, {worn.Select(w => w.m).Distinct().Count()} material(s): {string.Join(", ", worn.Select(w => w.r.name).Distinct())}");
            int bad = worn.Count == 0 ? 1 : 0;
            foreach (var m in worn.Select(w => w.m).Distinct())
            {
                bool hd = m.IsKeywordEnabled("PSX_HD"), rb = m.GetFloat("_RoadBaseOn") > 0.5f;
                string N(string p) => m.GetTexture(p) != null ? m.GetTexture(p).name + " " + m.GetTexture(p).width : "-";
                log.AppendLine($"  {m.name}: PSX_HD {hd}, road base {rb}; main {N("_MainTex")}, base {N("_RoadBaseTex")}, normal {N("_HDNormal")}, " +
                               $"roughness {N("_HDRough")}, lanes {m.GetVector("_RoadLane")}, {m.GetVector("_RoadLane2")}, tint {m.GetColor("_Color")}, a set is laid {m.GetVector("_RoadBaseRepeat").x} times a uv unit");
                if (hd != wantBase || rb != wantBase) { log.AppendLine("    FAIL it should " + (wantBase ? "" : "not ") + "be on the road base"); bad++; }
            }
            return bad;
        }

        static void Sky(int hour, Weather w)
        {
            RaceHandoff.WeatherOverride = (int)w;
            TimeOfDay.Apply(hour, NightLookShots.FindSun());
            var globals = Object.FindAnyObjectByType<PSXGlobals>();
            if (globals != null) globals.Apply();
            bool night = TimeOfDay.At(hour).lightsOn;
            NightGlow.PreviewAll(night);
            foreach (var l in Object.FindObjectsByType<CarLights>(FindObjectsInactive.Exclude)) l.PreviewBuild(night, false);
        }

        static void Views(string tag, CarController car, StringBuilder log)
        {
            var cam = Camera.main != null ? Camera.main : Object.FindFirstObjectByType<Camera>();
            cam.ResetProjectionMatrix();
            Physics.SyncTransforms();
            Sky(TimeOfDay.Morning, Weather.Clear);
            cam.fieldOfView = 65f;
            var home = Object.FindFirstObjectByType<OnFoot.HomeArrival>();
            if (home != null && home.walkerStart != null)
            {
                var eye = home.walkerStart.position + Vector3.up * 1.62f;
                var look = home.walkerStart.rotation;
                PSXScreenshotTool.ShotAs(cam, Head + "door_" + tag, eye, look * Quaternion.Euler(18f, 40f, 0f));
                PSXScreenshotTool.ShotAs(cam, Head + "curve_" + tag, eye, look * Quaternion.Euler(0f, 90f, 0f) * Quaternion.Euler(12f, 0f, 0f));
            }
            var head = GameObject.Find("NbBulb");
            if (head == null) { log.AppendLine("no turning head here"); return; }
            Vector3 At(float x, float z, float h) => head.transform.TransformPoint(new Vector3(x, 0f, z)) + Vector3.up * h;
            var south = head.transform.rotation * Quaternion.Euler(0f, 180f, 0f);
            Sky(TimeOfDay.Noon, Weather.Clear);
            PSXScreenshotTool.ShotAs(cam, Head + "street_" + tag, At(1.2f, -7f, 1.62f), south * Quaternion.Euler(8f, 0f, 0f));
            var main = GameObject.Find("TownMain");
            if (main != null)
            {
                var b = main.GetComponent<Renderer>().bounds;
                bool alongX = b.size.x > b.size.z;
                var from = new Vector3(b.center.x, b.max.y + 1.62f, b.center.z);
                if (Physics.Raycast(new Vector3(b.center.x, b.max.y + 3f, b.center.z), Vector3.down, out var g, 10f)) from.y = g.point.y + 1.62f;
                PSXScreenshotTool.ShotAs(cam, Head + "main_" + tag, from, Quaternion.LookRotation(alongX ? Vector3.right : Vector3.forward) * Quaternion.Euler(7f, 0f, 0f));
            }
            Sky(TimeOfDay.Noon, Weather.Rain);
            PSXScreenshotTool.ShotAs(cam, Head + "rain_" + tag, At(1.2f, -7f, 1.62f), south * Quaternion.Euler(8f, 0f, 0f));
            if (car != null) Seat(cam, car, At(0f, 11.2f, 0f), south, tag, log, ("seatnoon_", TimeOfDay.Noon), ("seatnight_", TimeOfDay.Night));
            Corners(cam, car, tag, log);
        }

        /// <summary>The two round corners where the street leaves the head: standing on the asphalt, and driving out between them.</summary>
        internal static void Corners(Camera cam, CarController car, string tag, StringBuilder log)
        {
            var head = GameObject.Find("NbBulb");
            if (head == null) return;
            Vector3 At(float x, float z, float h) => head.transform.TransformPoint(new Vector3(x, 0f, z)) + Vector3.up * h;
            var south = head.transform.rotation * Quaternion.Euler(0f, 180f, 0f);
            cam.fieldOfView = 65f;
            Sky(TimeOfDay.Noon, Weather.Clear);
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 from = At(side * 1.6f, -6.6f, 1.62f), to = At(side * 4.9f, -9.2f, 0.1f);
                PSXScreenshotTool.ShotAs(cam, Head + (side < 0 ? "cornerwest_" : "cornereast_") + tag, from, Quaternion.LookRotation(to - from));
            }
            if (car != null) Seat(cam, car, At(0f, -1.5f, 0f), south, tag, log, ("seatout_", TimeOfDay.Noon));
        }

        /// <summary>The ground under a point, whatever part of the car hangs over it.</summary>
        static float Ground(CarController car, Vector3 p)
        {
            var hits = Physics.RaycastAll(p + Vector3.up * 3f, Vector3.down, 10f, ~(1 << 2), QueryTriggerInteraction.Ignore).Where(h => !h.collider.transform.IsChildOf(car.transform)).ToArray();
            return hits.Length > 0 ? hits.Max(h => h.point.y) : p.y;
        }

        /// <summary>From the driver's own seat (the cockpit camera's mount), the car standing at <paramref name="at"/>.</summary>
        static void Seat(Camera cam, CarController car, Vector3 at, Quaternion facing, string tag, StringBuilder log, params (string name, int hour)[] shots)
        {
            var t = car.transform;
            Vector3 keepPos = t.position; Quaternion keepRot = t.rotation;
            float keepFov = cam.fieldOfView, keepNear = cam.nearClipPlane;
            var keepView = ChaseCamera.Current;
            var cv = Object.FindFirstObjectByType<CockpitView>(FindObjectsInactive.Include);
            ChaseCamera.PreviewView(ChaseCamera.View.Cockpit);
            CockpitInterior ci = null;
            try
            {
                float stand = keepPos.y - Ground(car, keepPos);   // the car's origin over the ground it stands on
                at.y = Ground(car, at);
                car.TeleportTo(at + Vector3.up * stand, facing);
                log.AppendLine($"seat {tag}: the car's origin {stand:0.000} m over the ground, at {at}");
                Physics.SyncTransforms();
                PSXScreenshotTool.AspectOverride = 16f / 9f;
                car.currentRPM = 1400f; car.speedKmh = 8f;
                if (cv != null) cv.PreviewShow(true);
                ci = car.GetComponentInChildren<CockpitInterior>(true);
                if (ci != null)
                {
                    ci.Refit(); ci.Show(true, true); ci.HideShell(true);
                    ci.SetSteer(0f, car.maxSteerLowSpeedDeg);
                    ci.Tick(0f, null);
                    foreach (var gc in Object.FindObjectsByType<GaugeCluster>(FindObjectsSortMode.None)) gc.Build();
                    TextureTier.ApplyAll();   // the cabin was built just now
                }
                else log.AppendLine("no cabin on this car: the seat's view is bare");
                var box = car.GetComponent<BoxCollider>();
                var body = car.GetComponent<CarBody>();
                bool rhd = DriveSide.IsRHD(car);
                Vector3 eye = ChaseCamera.MountOffset(ChaseCamera.View.Cockpit, box != null ? box.center : new Vector3(0f, 0.72f, 0.05f), box != null ? box.size : new Vector3(1.72f, 1f, 4.1f),
                                                      body.Def, body.LengthScale, body.BodyLift, rhd);
                var rot = t.rotation * Quaternion.Euler(ChaseCamera.MountPitch(ChaseCamera.View.Cockpit), 0f, 0f);
                cam.fieldOfView = ChaseCamera.FOVFor(ChaseCamera.View.Cockpit, 58f, 0f, 1f, 16f / 9f);
                if (ci != null) cam.nearClipPlane = CockpitInterior.NearClipFor(ci.Current.scale, 0f);
                foreach (var (name, hour) in shots)
                {
                    Sky(hour, Weather.Clear);
                    PSXScreenshotTool.ShotAs(cam, Head + name + tag, t.TransformPoint(eye), rot);
                }
            }
            finally
            {
                PSXScreenshotTool.AspectOverride = 0f;
                if (ci != null) ci.HideShell(false);
                if (cv != null) cv.PreviewShow(false);
                ChaseCamera.PreviewView(keepView);
                cam.fieldOfView = keepFov; cam.nearClipPlane = keepNear;
                car.TeleportTo(keepPos, keepRot);
                Physics.SyncTransforms();
            }
        }
    }
}
