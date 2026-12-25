using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// WHAT STANDS OUTSIDE THE ROOMS' WINDOWS (envpacks-1224): our own Charlotte, taken from the kerb across the street, three looks side by
    /// side at each hour, and twice more with a plain sky (green, magenta) so the sky can be cut out. tools/env-rooms-street.py stitches
    /// them into one strip an hour; EnvRoom hangs it under the hour's sky photograph.
    ///   PSX_RV_PLACES  id|lat|lon|road|side(1 / -1);...   PSX_RV_HOURS noon,sunset,...   PSX_RV_BACK metres back from the kerb
    ///   PSX_RV_SEASONS winter,summer,fall
    /// Output: Screenshots/roomview/[id]_[season]_[hour]_[0..2]_[sky|green|magenta].png, lens 70 degrees across, turned -60, 0, 60.
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunRoomView
    /// </summary>
    public static partial class CityRefSpots
    {
        public static void RunRoomView()
        {
            var I = CultureInfo.InvariantCulture;
            string E(string k, string d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
            int code = 0;
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "roomview");
            Directory.CreateDirectory(dir);
            var keepBg = Color.black;
            try
            {
                var kitAsset = AssetDatabase.LoadAssetAtPath<CityTreeKit>("Assets/PSXRacing/Resources/CityTreeKit.asset");   // (the project's own, as last made)
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out var cam, out var player)) throw new System.Exception("Charlotte did not open");
                var output = Object.FindFirstObjectByType<PSXCameraOutput>();
                if (output != null) output.height = TexShotHeight;
                TexturePrefs.Enhanced = true;
                var world = Object.FindAnyObjectByType<CityWorld>();
                var map = CityMap.Get();
                if (world == null || map == null) throw new System.Exception("no CityWorld / city data");
                var sun = NightLookShots.FindSun();
                CityMeshTrees.Round1Mode = false;
                var mt = kitAsset != null ? CityMeshTrees.EnsureFor(world) : null;
                Debug.Log($"[RoomView] trees {(mt != null ? "as meshes" : "as cards")} (kit {(kitAsset != null ? "there" : "MISSING")}, PC {PlatformProfile.PC}, compute {SystemInfo.supportsComputeShaders}, on {CityMeshTrees.On})");
                var dressing = Object.FindAnyObjectByType<SeasonDress>(FindObjectsInactive.Include);
                if (dressing == null || dressing.entries == null || dressing.entries.Length == 0)
                {
                    dressing = new GameObject("~roomDress").AddComponent<SeasonDress>(); dressing.entries = PSXRacingBuilder.CitySeasonEntries();
                    typeof(SeasonDress).GetMethod("Register", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.Invoke(dressing, null);
                }
                foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude)) c.enabled = false;   // (the drive's instruments)
                var car = player.GetComponent<CarController>();
                float back = float.Parse(E("PSX_RV_BACK", "6"), I);
                foreach (var ps in E("PSX_RV_PLACES", "noda|35.24790|-80.80560|Davidson|1;central|35.22040|-80.81230|Central|1;central2|35.22040|-80.81230|Central|-1;south|35.20360|-80.86250|South|1").Split(';'))
                {
                    var p = ps.Split('|');
                    if (!Snap(map, LL(double.Parse(p[1], I), double.Parse(p[2], I)), p[3], out var e, out float s, out bool named)) { Debug.LogError("[RoomView] no road at " + ps); continue; }
                    var t2 = e.TangentAt(s);
                    var fh = new Vector3(t2.x, 0f, t2.y).normalized;
                    float side = float.Parse(p[4], I);
                    Vector3 over = Vector3.Cross(Vector3.up, fh) * side;             // toward the frontage across the street
                    Vector2 p2 = e.PointAt(s);
                    var mid = new Vector3(p2.x, e.YAt(s), p2.y);
                    var eye = mid - over * (e.width * 0.5f + back) + Vector3.up * 1.7f;
                    world.EnsureRing(mid, 2);
                    if (mt != null) mt.Flush();
                    // (his car out of the picture: down the road)
                    var away = mid - fh * 400f - Vector3.up * 50f;
                    if (car != null) car.TeleportTo(away, Quaternion.LookRotation(fh)); else player.transform.position = away;
                    Debug.Log(string.Format(I, "[RoomView] {0}: '{1}'{2} cls {3} width {4:0.0}, eye ({5:0.0}, {6:0.0}, {7:0.0}) looking {8:0}", p[0], e.name, named ? "" : " (NOT the named road)", e.cls, e.width, eye.x, eye.y, eye.z, (Mathf.Atan2(over.x, over.z) * Mathf.Rad2Deg + 360f) % 360f));
                    foreach (var season in E("PSX_RV_SEASONS", "fall").Split(','))
                    foreach (var h in E("PSX_RV_HOURS", "noon").Split(','))
                    {
                        int hour = h == "dawn" ? TimeOfDay.Dawn : h == "sunset" ? TimeOfDay.Sunset : HourOf(h);
                        // (a dry day of the season: the calendar says it to everything that asks)
                        RaceHandoff.CalendarDay = season == "winter" ? 15 : season == "summer" ? 191 : 288; RaceHandoff.WeatherOverride = (int)Weather.Clear;
                        TimeOfDay.Apply(hour, sun);
                        var globals = Object.FindAnyObjectByType<PSXGlobals>();
                        if (globals != null) globals.Apply();
                        var hd = TimeOfDay.At(hour);
                        NightGlow.PreviewAll(hd.lightsOn);
                        SetDress(dressing, world, season == "winter" ? (int)Season.Winter : season == "summer" ? (int)Season.Summer : (int)Season.Fall);
                        TextureHD.OffAll(); PSXTexDecode.StampAll();
                        for (int k = 0; k < 3; k++)
                        {
                            var rot = Quaternion.LookRotation(Quaternion.AngleAxis((k - 1) * 60f, Vector3.up) * over);
                            foreach (var bg in new[] { "sky", "green", "magenta" })
                            {
                                var was = cam.clearFlags; keepBg = cam.backgroundColor;
                                float fov = cam.fieldOfView;
                                if (bg != "sky") { cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = bg == "green" ? Color.green : Color.magenta; }
                                cam.fieldOfView = 2f * Mathf.Atan(Mathf.Tan(35f * Mathf.Deg2Rad) * 9f / 16f) * Mathf.Rad2Deg;
                                CarLights.PushGlobals();
                                cam.transform.SetPositionAndRotation(eye, rot);
                                SunShadows.RenderFor(cam);
                                if (mt != null) { MeshForest.MeshTreesOn = true; mt.Forest.DrawNow(cam); }
                                PSXScreenshotTool.ShotAs(cam, $"roomview/{p[0]}_{season}_{h}_{k}_{bg}", eye, rot);
                                cam.clearFlags = was; cam.backgroundColor = keepBg; cam.fieldOfView = fov;
                            }
                        }
                    }
                    world.DropAll();
                }
                Debug.Log("[RoomView] OK");
            }
            catch (System.Exception ex) { Debug.LogError("[RoomView] FAILED " + ex); code = 1; }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
