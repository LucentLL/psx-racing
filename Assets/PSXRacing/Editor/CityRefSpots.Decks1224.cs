using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>THE PARKING DECKS' PICTURES (decks2-1224): eyes given in game metres, so OLD (PSX_CITY_DECKKIT=0) and NEW stand in the same place.
    ///   PSX_DK_SPOTS = "id ex ez eh tx tz th fov;..." (e: the eye, t: what it looks at, h: metres over the ground there); PSX_DK_HOURS = noon,dusk,night; PSX_DK_TAG
    /// Output: Screenshots/decks/ID_HOUR_TAG.png.</summary>
    public static partial class CityRefSpots
    {
        public static void RunDeckPictures()
        {
            var I = CultureInfo.InvariantCulture; int code = 0, shots = 0; var log = new StringBuilder();
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "decks"); Directory.CreateDirectory(dir);
            string tag = System.Environment.GetEnvironmentVariable("PSX_DK_TAG") ?? "new";
            try
            {
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out var cam, out var player)) throw new System.Exception("Charlotte did not open");
                var output = Object.FindFirstObjectByType<PSXCameraOutput>(); if (output != null) output.height = TexShotHeight;
                TexturePrefs.Enhanced = true;
                var world = Object.FindAnyObjectByType<CityWorld>(); var map = CityMap.Get(); var sun = NightLookShots.FindSun(); var car = player.GetComponent<CarController>();
                // (no car in these pictures: the paint shader's many forms need not be made for them)
                foreach (var r in player.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                foreach (var spot in (System.Environment.GetEnvironmentVariable("PSX_DK_SPOTS") ?? "").Split(';'))
                {
                    var q = spot.Split(' '); if (q.Length < 7) continue;
                    float F(int k) => float.Parse(q[k], I);
                    var at = new Vector3(F(1), 0f, F(2)); var to = new Vector3(F(4), 0f, F(5));
                    at.y = CityElevation.GroundY(map, at.x, at.z); world.EnsureRing(at, 2); Physics.SyncTransforms();
                    float Ground(Vector3 p, float up) { float g = CityElevation.GroundY(map, p.x, p.z); return Physics.Raycast(new Vector3(p.x, g + up, p.z), Vector3.down, out var h, up + 20f, 1 << 8) ? h.point.y : g; }
                    at.y = Ground(at, 2.5f) + F(3); to.y = Ground(to, 2.5f) + F(6);
                    // (the car itself out of the picture, behind the eye)
                    var back = at - Vector3.ProjectOnPlane(to - at, Vector3.up).normalized * 9f; if (car != null) car.TeleportTo(back, Quaternion.LookRotation(Vector3.ProjectOnPlane(to - at, Vector3.up)));
                    foreach (var h in Pick("PSX_DK_HOURS", "noon"))
                    {
                        int hour = HourOf(h); RaceHandoff.CalendarDay = 0; TimeOfDay.Apply(hour, sun);
                        var globals = Object.FindAnyObjectByType<PSXGlobals>(); if (globals != null) globals.Apply();
                        var hd = TimeOfDay.At(hour); NightGlow.PreviewAll(hd.lightsOn);
                        foreach (var lights in Object.FindObjectsByType<CarLights>(FindObjectsInactive.Exclude)) lights.PreviewBuild(hd.lightsOn);
                        TextureHD.OffAll(); PSXTexDecode.StampAll(); CarLights.PushGlobals();
                        float was = cam.fieldOfView; if (q.Length > 7) cam.fieldOfView = F(7);
                        PSXScreenshotTool.ShotAs(cam, $"decks/{q[0]}_{h}_{tag}", at, Quaternion.LookRotation(to - at)); cam.fieldOfView = was; shots++;
                        log.Append(string.Format(I, "{0} {1} {2}: eye ({3:0.0}, {4:0.00}, {5:0.0})\n", q[0], h, tag, at.x, at.y, at.z));
                    }
                    world.DropAll();
                }
                log.Append($"{shots} frames; kit {(CityKit.Get() != null && CityKit.Get().slots != null ? CityKit.Get().slots.Length : 0)} slots; {CityMeshes.DeckFrontReport}\nDECK PICTURES OK\n");
            }
            catch (System.Exception ex) { log.Append("DECK PICTURES FAILED: " + ex + "\n"); Debug.LogException(ex); code = 1; }
            finally { File.WriteAllText(Path.Combine(dir, $"log_{tag}.txt"), log.ToString()); Debug.Log("[DeckPics]\n" + log); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
