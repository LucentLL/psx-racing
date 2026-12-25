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
        /// <summary>The rooms' price at one view: whole frames at 1920 x 1080 with a pixel read back after each, off and on in turn, the middle of each.</summary>
        static string DeckCost(Camera cam, Vector3 at, Quaternion rot, int pairs, string what)
        {
            var p0 = cam.transform.position; var r0 = cam.transform.rotation; cam.transform.SetPositionAndRotation(at, rot);
            var rt = new RenderTexture(1920, 1080, 32, RenderTextureFormat.ARGB32); rt.Create(); var px = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            var ms = new[] { new List<double>(), new List<double>() }; var w = new System.Diagnostics.Stopwatch(); bool was = CityDeckLook.Rooms;
            for (int i = -4; i < pairs * 2; i++)
            {
                int on = i & 1; CityDeckLook.Rooms = on == 1; CityDeckLook.Push();
                var q = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = rt };
                w.Restart(); UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, q);
                var a = RenderTexture.active; RenderTexture.active = rt; px.ReadPixels(new Rect(960, 540, 1, 1), 0, 0); RenderTexture.active = a; w.Stop();
                if (i >= 0) ms[on].Add(w.Elapsed.TotalMilliseconds);
            }
            CityDeckLook.Rooms = was; CityDeckLook.Push(); cam.transform.SetPositionAndRotation(p0, r0); Object.DestroyImmediate(rt); Object.DestroyImmediate(px);
            foreach (var l in ms) l.Sort();
            double Q(int k, float f) => ms[k][Mathf.Clamp((int)(ms[k].Count * f), 0, ms[k].Count - 1)];
            return string.Format(CultureInfo.InvariantCulture, "COST {0}: rooms off {1:0.00} ms (quarter {2:0.00} - {3:0.00}), on {4:0.00} ms ({5:0.00} - {6:0.00}), {7} pairs, {8}\n", what, Q(0, 0.5f), Q(0, 0.25f), Q(0, 0.75f), Q(1, 0.5f), Q(1, 0.25f), Q(1, 0.75f), pairs, SystemInfo.graphicsDeviceName);
        }

        public static void RunDeckPictures()
        {
            var I = CultureInfo.InvariantCulture; int code = 0, shots = 0; var log = new StringBuilder();
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "decks"); Directory.CreateDirectory(dir); Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(dir), "bldg"));
            string tag = System.Environment.GetEnvironmentVariable("PSX_DK_TAG") ?? "new"; bool pc = System.Environment.GetEnvironmentVariable("PSX_DK_PC") != "0";   // (as the PC player's window: HmPcShot, Screenshots/bldg/deck_*.jpg)
            try
            {
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out var cam, out var player)) throw new System.Exception("Charlotte did not open");
                var output = Object.FindFirstObjectByType<PSXCameraOutput>(); if (output != null) output.height = TexShotHeight;
                TexturePrefs.Enhanced = true;
                var world = Object.FindAnyObjectByType<CityWorld>(); var map = CityMap.Get(); var sun = NightLookShots.FindSun(); var car = player.GetComponent<CarController>();
                CityDeckLook.Push();   // (in the game CityWorld.OnEnable does; an edit-mode city is never enabled)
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
                        foreach (var lights in Object.FindObjectsByType<CarLights>(FindObjectsInactive.Exclude)) lights.PreviewBuild(hd.lightsOn && System.Environment.GetEnvironmentVariable("PSX_DK_HEAD") != "0");
                        if (!pc) TextureHD.OffAll(); PSXTexDecode.StampAll(); CarLights.PushGlobals(); CityDeckLook.Push();
                        float was = cam.fieldOfView; if (q.Length > 7) cam.fieldOfView = F(7);
                        cam.transform.SetPositionAndRotation(at, Quaternion.LookRotation(to - at)); CityPropKit.DrawBldg(cam);   // (edit mode runs no LateUpdate)
                        void Shoot(string suffix) { if (pc) HmPcShot(cam, $"deck_{q[0]}_{h}_{tag}{suffix}", at, Quaternion.LookRotation(to - at), log); else PSXScreenshotTool.ShotAs(cam, $"decks/{q[0]}_{h}_{tag}{suffix}", at, Quaternion.LookRotation(to - at)); shots++; }
                        Shoot("");
                        if (System.Environment.GetEnvironmentVariable("PSX_DK_FLAT") == "1")
                        {
                            // (the LAB row's other side, by the row itself)
                            var row = LabSwitches.Find("deckrooms"); log.Append($"LAB deckrooms before {CityDeckLook.Rooms}/{Shader.GetGlobalFloat("_PSXDeckRoom")}");
                            LabSwitches.Set(row, false, false); log.Append($", off {CityDeckLook.Rooms}/{Shader.GetGlobalFloat("_PSXDeckRoom")}");
                            CityPropKit.DrawBldg(cam);
                            Shoot("_flat");
                            LabSwitches.Set(row, true, false); log.Append($", on {CityDeckLook.Rooms}/{Shader.GetGlobalFloat("_PSXDeckRoom")}\n");
                        }
                        if (int.TryParse(System.Environment.GetEnvironmentVariable("PSX_DK_COST"), out int pairs) && pairs > 0) log.Append(DeckCost(cam, at, Quaternion.LookRotation(to - at), pairs, q[0] + " " + h));
                        cam.fieldOfView = was;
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
