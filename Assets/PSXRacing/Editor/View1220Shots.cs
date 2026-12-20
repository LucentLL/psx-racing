using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// VIEW-1220 proof (edit mode, Blue Ridge, the player's car on a straight):
    ///  1. the cockpit at 100 mph through the game's ZOOM blur, OLD (the mask uncut, PC133's HUD) and NEW
    ///     (the mask takes the windscreen cut, the clean cockpit HUD), noon and night; the HUD texts are the
    ///     free-roam ones written by RaceHUD.UpdateCity itself (a stand-in CityMode: street I-77, session
    ///     1'47", the town cue "v/ SLICE HOUSE 4.0 km"); the share of the frame the blur changed is logged;
    ///  2. a replay of a drive with two hits (front left at 4 s, right side and glass at 12 s), read by
    ///     DamageLook.Update through RaceReplay.DriveClock at replay 0 s, 8 s and 20 s, and OLD at 0 s.
    /// Pictures: Screenshots/speedblur_view1220_*.png and Screenshots/view1220_dmg_*.png. Log: [View1220].
    /// </summary>
    public static class View1220Shots
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        [MenuItem("PSX Racing/VIEW-1220 Shots")]
        public static void Capture()
        {
            string outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots");
            Directory.CreateDirectory(outDir);
            var def = TrackCatalog.At(TrackCatalog.IndexOf("BlueRidge"));
            if (!PSXScreenshotTool.Open(def, out var cam, out var player)) { Debug.LogError("[View1220] could not open BlueRidge"); return; }
            var t = player.transform;
            OnStraight(t);
            bool blurWas = SpeedBlur.CockpitThroughGlass, hudWas = RaceHUD.CleanCockpitHud, dmgWas = DamageLook.ReplayInTime;
            if (System.Environment.GetEnvironmentVariable("PSX_V1220_SKIPDMG") != "1") try { Damage(cam, player, outDir); }
            catch (System.Exception e) { Debug.LogError("[View1220] damage FAILED " + e); }
            try { Cockpit(cam, player, outDir); }
            catch (System.Exception e) { Debug.LogError("[View1220] cockpit FAILED " + e); }
            SpeedBlur.CockpitThroughGlass = blurWas; RaceHUD.CleanCockpitHud = hudWas; DamageLook.ReplayInTime = dmgWas;
            Debug.Log("[View1220] done");
        }

        static void OnStraight(Transform t)
        {
            var rm = Object.FindFirstObjectByType<RaceManager>();
            var path = rm != null ? rm.path : null;
            if (path == null || path.Count < 200 || path.curvatures == null || path.curvatures.Length != path.Count) return;
            int grid = path.NearestIndex(t.position);
            float lift = t.position.y - path.GetPoint(grid).y;
            int at = path.Count / 4;
            float best = float.MaxValue;
            for (int i = path.Count / 4; i < path.Count / 2; i += 5)
            {
                float c = path.MaxCurvatureAhead(i, 30);
                if (c < best) { best = c; at = i; }
            }
            Vector3 tan = path.GetTangent(at);
            Vector3 flat = new Vector3(tan.x, 0f, tan.z).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, flat);
            t.SetPositionAndRotation(path.GetPoint(at) + right * (path.roadWidth * 0.25f) + Vector3.up * lift,
                                     Quaternion.LookRotation(tan, Vector3.up));
            // the rest of the field out of the way
            foreach (var cc in Object.FindObjectsByType<CarController>(FindObjectsInactive.Exclude))
                if (cc.transform != t) cc.transform.position = t.position - flat * 400f;
        }

        // ------------------------------------------------------------------ the cockpit
        static void Cockpit(Camera cam, GameObject player, string outDir)
        {
            const int W = 854, H = 480;
            var t = player.transform;
            var car = player.GetComponent<CarController>();
            var box = player.GetComponent<BoxCollider>();
            var body = player.GetComponent<CarBody>();
            var globals = Object.FindFirstObjectByType<PSXGlobals>();
            var blur = SpeedBlurPreview.Wire(cam, player, "view1220");
            if (blur.hudCanvas == null || !blur.SetSplit(true)) { Debug.LogError("[View1220] no HUD to split"); return; }
            var wake = SpeedBlurPreview.Wake;
            wake.Clear();
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include))
            {
                if (!c.isRootCanvas || c == blur.hudCanvas) continue;
                bool cabin = c.GetComponentInChildren<CockpitView>(true) != null || c.GetComponentInChildren<GaugeCluster>(true) != null;
                c.enabled = false;
                if (!cabin) continue;
                c.renderMode = RenderMode.ScreenSpaceCamera;
                c.worldCamera = blur.HudCamera;
                c.planeDistance = 1f;
                c.enabled = true;
                wake.Add(c);
            }
            const float Mph = 100f;
            float v = Mph * SpeedBlur.MpsPerMph;
            ChaseCamera.PreviewView(ChaseCamera.View.Cockpit);
            if (car != null) { car.currentRPM = 5200f; car.speedKmh = Mph * 1.609344f; }
            var cv = Object.FindFirstObjectByType<CockpitView>();
            if (cv != null) cv.PreviewShow(true);
            var ci = player.GetComponentInChildren<CockpitInterior>(true);
            if (ci == null) { Debug.LogError("[View1220] no CockpitInterior on the player"); return; }
            ci.Refit();
            ci.Show(true, true);
            ci.HideShell(true);
            ci.SetSteer(0f, car != null ? car.maxSteerLowSpeedDeg : 34f);
            ci.Tick(0f, null);
            foreach (var gc in Object.FindObjectsByType<GaugeCluster>(FindObjectsSortMode.None)) gc.Build();
            SpeedBlurPreview.OntoHudLayer();
            blur.MarkCar();
            Vector3 c0 = box != null ? box.center : new Vector3(0f, 0.72f, 0.05f);
            Vector3 s0 = box != null ? box.size : new Vector3(1.72f, 1.0f, 4.1f);
            Vector3 eye = ChaseCamera.MountOffset(ChaseCamera.View.Cockpit, c0, s0, body != null ? body.Def : null,
                                                  body != null ? body.LengthScale : 1f, body != null ? body.BodyLift : 0f, false);
            Vector3 pos = t.TransformPoint(eye);
            var rot = t.rotation * Quaternion.Euler(ChaseCamera.MountPitch(ChaseCamera.View.Cockpit), 0f, 0f);
            cam.transform.SetPositionAndRotation(pos, rot);
            cam.aspect = W / (float)H;
            cam.fieldOfView = ChaseCamera.FOVFor(ChaseCamera.View.Cockpit, 58f, 0f, 1f, W / (float)H);
            cam.nearClipPlane = CockpitInterior.NearClipFor(ci.Current.scale, 0f);
            Debug.Log("[View1220] cockpit: GaugesShowing " + CockpitInterior.GaugesShowing + " cabin clip open " + CabinClip.IsOpen);

            // the free-roam HUD, written by the HUD itself
            var hud = Object.FindFirstObjectByType<RaceHUD>();
            var cityGo = new GameObject("View1220_City") { hideFlags = HideFlags.DontSave };
            var city = cityGo.AddComponent<City.CityMode>();
            Prop(city, "CurrentStreet", "I-77");
            Prop(city, "SessionSeconds", 107.298f);
            Prop(city, "Live", true);
            Prop(typeof(Town.TownWorld), "Cue", "v/  SLICE HOUSE  4.0 km");
            if (hud != null && hud.tank == null) hud.tank = player.GetComponent<FuelTank>();
            var updateCity = typeof(RaceHUD).GetMethod("UpdateCity", Any);

            foreach (var (hourName, hour) in new[] { ("noon", TimeOfDay.Noon), ("dusk", TimeOfDay.Dusk) })
            {
                if (globals != null && globals.sun != null) { TimeOfDay.Apply(hour, globals.sun); globals.Apply(); }
                PSXScreenshotTool.SetNightGlow(hour != TimeOfDay.Noon);
                foreach (var lights in Object.FindObjectsByType<CarLights>(FindObjectsInactive.Exclude)) lights.PreviewBuild(hour != TimeOfDay.Noon);
                foreach (var (tag, on) in new[] { ("old", false), ("new", true) })
                {
                    SpeedBlur.CockpitThroughGlass = on;
                    RaceHUD.CleanCockpitHud = on;
                    if (hud != null && updateCity != null)
                    {
                        // twice: the fuel bar's state is decided on the first call and painted on the second
                        updateCity.Invoke(hud, new object[] { city });
                        updateCity.Invoke(hud, new object[] { city });
                        Debug.Log($"[View1220] hud {tag}: lap='{hud.lapText?.text}' time='{hud.timeText?.text}' pos='{hud.posText?.text}' " +
                                  $"line='{hud.lastLapText?.text}' fuel='{hud.fuelText?.text}' cockpitClean={RaceHUD.CockpitClean}");
                    }
                    var off = SpeedBlurPreview.Render(cam, blur, W, H, 0f, blur.Heading(), "view1220_" + hourName + "_" + tag + "_still", outDir, write: true);
                    var on100 = SpeedBlurPreview.Render(cam, blur, W, H, v, blur.Heading(), "view1220_" + hourName + "_" + tag + "_100mph", outDir, write: true);
                    // the windscreen: the upper middle of the frame, above the dash
                    int changed = 0, n = 0, changedAll = 0;
                    for (int y = 0; y < H; y++)
                        for (int x = 0; x < W; x++)
                        {
                            int i = y * W + x;
                            bool d = Mathf.Abs(off[i].r - on100[i].r) + Mathf.Abs(off[i].g - on100[i].g) + Mathf.Abs(off[i].b - on100[i].b) > 6;
                            if (d) changedAll++;
                            if (y > H * 0.45f && y < H * 0.75f && x > W * 0.3f && x < W * 0.95f) { n++; if (d) changed++; }
                        }
                    Debug.Log($"[View1220] blur {hourName} {tag}: 100 mph changes {changedAll * 100f / off.Length:0.0}% of the frame, " +
                              $"{changed * 100f / Mathf.Max(1, n):0.0}% of the windscreen box");
                }
            }
            Prop(typeof(Town.TownWorld), "Cue", null);
            Object.DestroyImmediate(cityGo);
            ci.HideShell(false);
            if (cv != null) cv.PreviewShow(false);
            ChaseCamera.PreviewView(ChaseCamera.View.Chase);
            wake.Clear();
            blur.SetSplit(false);
            cam.ResetAspect();
        }

        // ------------------------------------------------------------------ the replay's damage
        static void Damage(Camera cam, GameObject player, string outDir)
        {
            var car = player.GetComponent<CarController>();
            var resp = player.GetComponent<CollisionResponder>();
            var L = new DamageLedger(car, resp, false, 1220);
            const float T0 = 100f;   // the recorder's first sample on the game clock
            var a = new Incident { hitId = 9001, kind = 0, zone = DamageModel.ZFront, side = -1, t0 = T0 + 4f, tLast = T0 + 4.3f, dv = 7f };
            a.outcome.rows.Add(new Row { id = DamageModel.PanelId, stage = 2, mag = 4f, zone = DamageModel.ZFront, side = -1, corner = -1 });
            a.outcome.rows.Add(new Row { id = DamageModel.LampId, stage = 1, mag = 0f, zone = DamageModel.ZFront, side = -1, corner = -1 });
            var b = new Incident { hitId = 9002, kind = 0, zone = DamageModel.ZSide, side = 1, t0 = T0 + 12f, tLast = T0 + 12.4f, dv = 8f };
            b.outcome.rows.Add(new Row { id = DamageModel.PanelId, stage = 3, mag = 7f, zone = DamageModel.ZSide, side = 1, corner = -1 });
            b.outcome.rows.Add(new Row { id = DamageModel.GlassId, stage = 1, mag = 0f, zone = DamageModel.ZRoof, side = 1, corner = -1 });
            L.incidents.Add(a);
            L.incidents.Add(b);

            var look = player.GetComponent<DamageLook>();
            if (look == null) look = player.AddComponent<DamageLook>();
            typeof(DamageLook).GetMethod("Bind", Any).Invoke(look, new object[] { car, L });
            var update = typeof(DamageLook).GetMethod("Update", Any);

            var rpGo = new GameObject("View1220_Replay") { hideFlags = HideFlags.DontSave };
            var rp = rpGo.AddComponent<RaceReplay>();
            var instProp = typeof(RaceReplay).GetProperty("Instance", Any);
            instProp.SetValue(null, rp);
            Field(rp, "playing", true);
            Field(rp, "recordT0", T0);

            var tr = player.transform;
            Vector3 cW = tr.TransformPoint(new Vector3(0f, 0.7f, 0f));
            var shots = new (string name, bool on, float at)[] { ("old_0s", false, 0f), ("new_0s", true, 0f), ("new_8s", true, 8f), ("new_20s", true, 20f) };
            foreach (var (name, on, at) in shots)
            {
                DamageLook.ReplayInTime = on;
                Field(rp, "replayTime", at);
                bool clock = RaceReplay.DriveClock(out float g);
                update.Invoke(look, null);
                var k = look.Now;
                Debug.Log($"[View1220] replay {name}: clock {clock} game {g:0.0}  front {k.zones.x:0.00} right {k.zones.w:0.00} roof {k.roof:0.00} " +
                          $"lampOut {k.lampOut} panes {k.panes}");
                // front-left three quarters, then the right side
                foreach (var (side, from) in new[] { ("fl", new Vector3(-3.6f, 1.5f, 4.4f)), ("r", new Vector3(5.2f, 1.6f, -0.6f)) })
                {
                    Vector3 p = tr.TransformPoint(from);
                    PSXScreenshotTool.ShotAs(cam, "view1220_dmg_" + name + "_" + side, p, Quaternion.LookRotation(cW - p, Vector3.up));
                }
            }
            Field(rp, "playing", false);
            instProp.SetValue(null, null);
            Object.DestroyImmediate(rpGo);
            DamageLook.ReplayInTime = true;
            // the car back to mint for the cockpit shots
            L.incidents.Clear();
            update.Invoke(look, null);
            Object.DestroyImmediate(look);
        }

        static void Prop(object target, string name, object value)
        {
            var type = target as System.Type ?? target.GetType();
            var p = type.GetProperty(name, Any);
            if (p == null) { Debug.LogWarning("[View1220] no property " + type.Name + "." + name); return; }
            p.SetValue(target is System.Type ? null : target, value);
        }

        static void Field(object target, string name, object value)
        {
            var f = target.GetType().GetField(name, Any);
            if (f == null) { Debug.LogWarning("[View1220] no field " + target.GetType().Name + "." + name); return; }
            f.SetValue(target, value);
        }
    }
}
