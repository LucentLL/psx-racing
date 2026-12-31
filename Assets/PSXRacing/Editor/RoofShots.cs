using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PSXRacing.City;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;
using PSXRacing.People;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// A STAGED PICTURE (the owner, 2026-12-30: "a demo screenshot. Maybe top floor of a parking lot in uptown with Dynamic sky"): cars and people on the
    /// roof of one of the city's own parking decks, in play, through the game's own camera and screen pass. The GAME has no meet up there: nothing of
    /// this is in the build, it is an editor tool.
    ///   Score : no card needed. From which deck's roof, over which row of spaces, does one see how much of the skyline? roof_score.txt
    ///   Run   : play mode. PSX_ROOF_PLAN = a text file (see Plan), PSX_PEOPLE_OUT = the folder.
    /// </summary>
    public static class RoofShots
    {
        internal static readonly CultureInfo CI = CultureInfo.InvariantCulture;
        internal static string Out => Environment.GetEnvironmentVariable("PSX_PEOPLE_OUT") ?? "Screenshots/roof";

        internal static string LatLon(Vector2 p)
        {
            var o = CityRefSpots.LL(0.0, 0.0); var a = CityRefSpots.LL(1.0, 0.0); var b = CityRefSpots.LL(0.0, 1.0);
            return ((p.y - o.y) / (double)(a.y - o.y)).ToString("0.00000", CI) + " " + ((p.x - o.x) / (double)(b.x - o.x)).ToString("0.00000", CI);
        }

        public static void Score()
        {
            var map = CityMap.Get(); var log = new StringBuilder(); Directory.CreateDirectory(Out); var rows = new List<(float score, string line)>();
            var feet = new List<(Vector2[] p, Vector2 mid, float top, float h)>();
            foreach (var f in map.footprints) { if (f.hidden || f.h < 8f || f.pts.Length < 3) continue; Vector2 m = Vector2.zero; foreach (var q in f.pts) m += q / f.pts.Length; if (m.sqrMagnitude > 9e6f && f.h < 60f) continue; feet.Add((f.pts, m, CityElevation.GroundY(map, m.x, m.y) + f.h, f.h)); }
            foreach (var d in CityDecks.All)
            {
                if (!d.Listed || !CityDecks.Solve(map, d)) continue;
                float hz = d.hv * 0.5f; int top = d.levels - 1;
                foreach (int s in new[] { -1, 1 })
                {
                    float x = 0.5f * (d.x0 + d.x1), y = d.y0 + (s < 0 ? CityDecks.BayA(d, top - 1, x) : CityDecks.BayB(d, top - 1, x)) + 1.71f; var eye = d.W(x, s * hz); var outward = d.V * s;
                    var ang = new float[144]; var dist = new float[144]; var tall = new float[144];
                    foreach (var f in feet)
                    {
                        float md = (f.mid - eye).magnitude; if (md > 2600f || (f.mid - d.c).magnitude < Mathf.Min(d.hu, d.hv) * 0.7f || f.top < y) continue;
                        for (int i = 0; i < f.p.Length; i++)
                        {
                            var a = f.p[i]; var b = f.p[(i + 1) % f.p.Length]; int n = Mathf.Clamp(Mathf.CeilToInt((b - a).magnitude / Mathf.Max(2f, md * 0.02f)), 1, 60);
                            for (int k = 0; k < n; k++) { var q = Vector2.Lerp(a, b, k / (float)n) - eye; float r = q.magnitude, an = Mathf.Atan2(f.top - y, r) * Mathf.Rad2Deg; int c = Mathf.FloorToInt(Mathf.Repeat(Mathf.Atan2(q.x, q.y) * Mathf.Rad2Deg, 360f) / 2.5f) % 144; if (an > ang[c]) { ang[c] = an; dist[c] = r; tall[c] = f.h; } }
                        }
                    }
                    float yawOut = Mathf.Atan2(outward.x, outward.y) * Mathf.Rad2Deg;
                    for (int t = -40; t <= 40; t += 10)
                    {
                        float yaw = Mathf.Repeat(yawOut + t, 360f), sum = 0f, bad = 0f; int towers = 0; var prof = new StringBuilder();
                        for (int k = -12; k <= 12; k++)
                        {
                            int c = Mathf.FloorToInt(Mathf.Repeat(yaw + k * 2.5f, 360f) / 2.5f) % 144; float w = 1f - Mathf.Abs(k) / 20f;
                            if (ang[c] > 21f || dist[c] < 90f && ang[c] > 3f) bad += w; else if (tall[c] > 55f && dist[c] > 150f) { sum += w * Mathf.Min(ang[c], 17f); if (ang[c] > 5f) towers++; }
                            prof.Append(ang[c].ToString("0", CI)).Append(dist[c] < 90f && ang[c] > 3f ? "!" : "").Append(' ');
                        }
                        string ll = LatLon(eye);
                        rows.Add((sum - bad * 9f, string.Format(CI, "{0:0}\tdeck {1}\trow {2}\theading {3:0}\tturn {4}\ttowers {5}\tblocked {6:0.0}\tlevels {7}\troof {8:0.0} m over street\t{9:0} x {10:0} m\tslope {11:0.0}%\t{12}\t{13}", sum - bad * 9f, d.way, s, yaw, t, towers, bad, d.levels, y - 1.71f - d.y0, 2 * d.hu, 2 * d.hv, d.slope * 100f, ll, prof)));
                    }
                }
            }
            rows.Sort((a, b) => b.score.CompareTo(a.score)); foreach (var r in rows.GetRange(0, Mathf.Min(120, rows.Count))) log.AppendLine(r.line);
            File.WriteAllText(Path.Combine(Out, "roof_score.txt"), log.ToString()); Debug.Log("[people] roof score: " + rows.Count); EditorApplication.Exit(0);
        }

        // ---- the picture itself, in play -------------------------------------------------------------------------------------------------------
        internal static readonly StringBuilder log = new StringBuilder(); internal static int bad; internal static string[] plan;
        internal static void Say(string s) { log.AppendLine(s); Debug.Log("[people] " + s); }
        internal static void End() { Say(bad == 0 ? "ROOF: ALL GOOD." : "ROOF: " + bad + " FAILURE(S)."); File.WriteAllText(Path.Combine(Out, "roof.txt"), log.ToString()); EditorApplication.Exit(bad == 0 ? 0 : 1); }
        internal static int Hour(string w) => w == "sunset" ? TimeOfDay.Sunset : w == "dusk" ? TimeOfDay.Dusk : w == "night" ? TimeOfDay.Night : w == "afternoon" ? TimeOfDay.Afternoon : TimeOfDay.Noon;

        public static void Run()
        {
            log.Clear(); bad = 0; Directory.CreateDirectory(Out); foreach (var f in new[] { "roof.txt" }) File.Delete(Path.Combine(Out, f));
            plan = File.ReadAllLines(Environment.GetEnvironmentVariable("PSX_ROOF_PLAN"));
            LifeSimManager.UseScratchSave("RoofShots"); SkyModePrefs.ToolSky = 1; VolumetricClouds.Override = true; DynamicSky.LegacyCover = false;
            foreach (var lt in new[] { LogType.Log, LogType.Warning, LogType.Error, LogType.Assert }) Application.SetStackTraceLogType(lt, StackTraceLogType.None);
            // the shipped build's finished city, taken as this editor's own (only what is drawn on it differs), as the other play checks do
            string dir = Environment.GetEnvironmentVariable("PSX_TILECACHE_DIR"); if (!string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, "manifest.txt")))
                foreach (var l in File.ReadLines(Path.Combine(dir, "manifest.txt"))) if (l.StartsWith("fingerprint=")) { string fp = l.Substring(12).Trim(); CityTileCache.EditorFingerprint = () => fp; CityTileCache.Reset(); Say((CityTileCache.On ? "the finished city is read: " : "NO FINISHED CITY: ") + CityTileCache.Why); break; }
            int hour = TimeOfDay.Sunset; foreach (var l in plan) if (l.StartsWith("hour ")) { hour = Hour(l.Split(' ')[1]); break; }
            EditorSceneManager.OpenScene("Assets/PSXRacing/Scenes/Charlotte.unity");
            if (!CityFrontEnd.FillFreeRoam(CityFrontEnd.DefaultCarId(), hour, 0, out _))
            {   // (a box with a short build list: the same request by hand)
                Say("free roam asked for by hand"); RaceHandoff.ClearAll(); RaceHandoff.FromLifeSim = true; RaceHandoff.CarId = ""; RaceHandoff.CarSpecId = CityFrontEnd.DefaultCarId(); RaceHandoff.StartFuelPct = 100f;
                RaceHandoff.TimeOfDayIndex = hour; RaceHandoff.Picks = WeatherLayers.FromWord(0); RaceHandoff.CalendarDay = 0; RaceHandoff.FreeRoam = true; RaceHandoff.TrackIndex = TrackCatalog.IndexOf("Charlotte");
            }
            EditorSettings.enterPlayModeOptionsEnabled = true; EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState; EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return; EditorApplication.playModeStateChanged -= OnState;
            var go = new GameObject("RoofShotsRunner"); UnityEngine.Object.DontDestroyOnLoad(go); go.AddComponent<RoofShotsRunner>();
        }
    }

    /// <summary>The plan, line by line. Places are in the deck's own frame: x along its long side, z across it, heights over the roof's floor there; yaw 0
    /// looks along +z, 90 along +x. Headings are the compass's.</summary>
    public sealed class RoofShotsRunner : MonoBehaviour
    {
        static float F(string s) => float.Parse(s, NumberStyles.Float, RoofShots.CI);
        static void Say(string s) => RoofShots.Say(s);
        static void Fail(string s) { RoofShots.bad++; Say("FAIL " + s); }
        CityDecks.Deck d; CityMap map; CityWorld world; Transform own; Camera cam; Material blit; GameObject set; Light sun; float fov = 38f, born; bool mirror = true, done, there; float reflX, reflZ;

        /// <summary>The sun's shadows give up for good after 150 slow frames (SunShadows.Govern). A hidden editor is that slow, the game is not: they are held at the
        /// full level for the pictures, as PerfTour.Drag does. (The only saving of the game that goes by the frame rate; the rest is logged with every picture.)</summary>
        static void KeepShadows()
        {
            var F = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public; var S = typeof(SunShadows);
            var l = S.GetProperty("Level", F); if (l != null && (int)l.GetValue(null) != 0) l.SetValue(null, 0);
            S.GetField("govSince", F)?.SetValue(null, Time.unscaledTime); S.GetField("govFrames", F)?.SetValue(null, 0); S.GetField("govSlow", F)?.SetValue(null, 0); S.GetField("govSeconds", F)?.SetValue(null, 0f);
        }
        string Levels() => "sun shadows level " + SunShadows.Level + " (0 = all), strength " + SunShadows.Strength.ToString("0.00") + ", " + SunShadows.HalfExtent.ToString("0") + " m; picture " + PSXQuality.Current + ", scale " + RenderScalePrefs.Percent + "%, reflections " + ReflectionPrefs.On +
            ", clouds " + VolumetricClouds.Active + ", city ring " + world.ring + ", tiles " + world.LiveTiles + ", film grade " + FilmGradePrefs.Amount.ToString("0.00") + ", " + (1f / Mathf.Max(Time.smoothDeltaTime, 1e-4f)).ToString("0") + " fps";

        void Update() { KeepShadows(); if (!done && Time.realtimeSinceStartup - born > 3000f) { done = true; Fail("out of time"); RoofShots.End(); } }

        /// <summary>The top floor there: what the deck's own drawing says, and the solid floor where one answers within a hand of it.</summary>
        Vector3 Floor(float x, float z)
        {
            int top = d.levels - 1; float cx = Mathf.Clamp(x, d.x0, d.x1), y = x < d.x0 ? CityDecks.TurnLo(top) : x > d.x1 ? CityDecks.TurnHi(top - 1) : z < 0f ? CityDecks.BayA(d, top - 1, cx) : CityDecks.BayB(d, top - 1, cx);
            var p = d.W3(x, y, z); float best = 0.5f; var at = p; bool any = false;
            foreach (var h in Physics.RaycastAll(new Vector3(p.x, p.y + 1.4f, p.z), Vector3.down, 2.4f, ~(1 << 2), QueryTriggerInteraction.Ignore))
            { if (h.normal.y < 0.9f || h.transform.IsChildOf(own) || set != null && h.transform.IsChildOf(set.transform)) continue; float e = Mathf.Abs(h.point.y - p.y); if (e < best) { best = e; at = h.point; any = true; } }
            solid = any; return at;
        }
        bool solid;
        /// <summary>What stands under a point of the roof, for the log.</summary>
        string Under(float x, float z)
        {
            var p = d.W3(x, (d.levels + 1) * CityDecks.FloorM, z); var b = new StringBuilder(); var hits = Physics.RaycastAll(new Vector3(p.x, p.y + 3f, p.z), Vector3.down, 40f, ~0, QueryTriggerInteraction.Ignore); Array.Sort(hits, (a, c) => a.distance.CompareTo(c.distance));
            foreach (var h in hits) b.Append((h.point.y - d.y0).ToString("0.00") + " " + h.collider.name + " layer " + h.collider.gameObject.layer + "; "); return b.Length > 0 ? b.ToString() : "nothing";
        }
        Quaternion Turn(float yaw) { float a = yaw * Mathf.Deg2Rad; var w = d.U * Mathf.Sin(a) + d.V * Mathf.Cos(a); return Quaternion.LookRotation(new Vector3(w.x, 0f, w.y), Vector3.up); }

        IEnumerator Start()
        {
            born = Time.realtimeSinceStartup; yield return null; yield return new WaitForFixedUpdate(); yield return null;
            var mode = CityMode.Instance; float t0 = Time.realtimeSinceStartup;
            while ((mode == null || mode.player == null || mode.world == null || mode.world.Map == null) && Time.realtimeSinceStartup - t0 < 300f) { yield return null; mode = CityMode.Instance; }
            if (mode == null || mode.world == null || mode.world.Map == null) { Fail("the city did not start"); done = true; RoofShots.End(); yield break; }
            world = mode.world; map = world.Map; var car = mode.player; own = car.transform; var rb = car.GetComponent<Rigidbody>(); cam = Camera.main;
            foreach (var mb in car.GetComponents<MonoBehaviour>()) if (mb is PlayerCarInput || mb is StuckRecovery) mb.enabled = false;
            var chase = cam.GetComponent<ChaseCamera>() ?? FindAnyObjectByType<ChaseCamera>(); if (chase != null) chase.enabled = false;
            sun = GameObject.Find("Sun")?.GetComponent<Light>(); set = new GameObject("Staged");
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude)) if (c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceCamera) c.enabled = false;
            var outp = cam.GetComponent<PSXCameraOutput>(); if (outp != null && outp.display != null && outp.display.material != null) { blit = new Material(outp.display.material); blit.SetFloat("_Fxaa", 1f); }
            PeopleLife.Look = true;
            // (a run is minutes of loading: further plans, <plan>.1, <plan>.2 ..., are done in the same one; "quit" or eight quiet minutes end it)
            string file = Environment.GetEnvironmentVariable("PSX_ROOF_PLAN"); int turn = 0;
        again:
            for (int i = 0; i < RoofShots.plan.Length && !done; i++)
            {
                var l = RoofShots.plan[i].Trim(); if (l.Length == 0 || l[0] == '#') continue; var w = l.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                switch (w[0])
                {
                    case "deck": yield return Arrive(uint.Parse(w[1]), car, rb); RoofShots.plan = turn == 0 ? File.ReadAllLines(file) : RoofShots.plan; if (d == null) { Fail("deck " + w[1] + " is not there"); done = true; } else { Say("under the roof (heights over the street): bay A " + Under(0f, -d.hv * 0.5f) + " | bay B " + Under(0f, d.hv * 0.5f) + " | drawn: A " + CityDecks.BayA(d, d.levels - 2, 0f).ToString("0.00") + ", B " + CityDecks.BayB(d, d.levels - 2, 0f).ToString("0.00") + "; tile there " + world.TileLive(d.c)); if (!there) { Fail("no solid floor on the roof: no picture"); done = true; } DeckLook(); } break;
                    case "hour": TimeOfDay.Apply(RoofShots.Hour(w[1]), sun); Globals(); mirror = true; Say("hour " + TimeOfDay.Label(TimeOfDay.Current)); yield return Frames(20); break;
                    case "sky": Sky(w); Globals(); mirror = true; yield return Frames(10); break;
                    case "look": PeopleLife.Look = w[1] == "1"; yield return Frames(3); break;
                    case "uptown": UptownFacades.Look = w[1] == "1"; UptownFacades.Sync(); for (int k = 0; k < 3000 && UptownFacades.Loading; k++) { UptownFacades.Sync(); yield return null; } yield return Real(6f); Say("UPTOWN LOOK " + UptownFacades.Look); mirror = true; break;
                    case "clear": Destroy(set); set = new GameObject("Staged"); mirror = true; yield return null; break;
                    case "car": Car(w); break;
                    case "person": Someone(w); break;
                    case "poles": Poles(F(w[1])); break;
                    case "mirror": reflX = F(w[1]); reflZ = F(w[2]); mirror = true; break;
                    case "fov": fov = F(w[1]); break;
                    case "cam": { var e = Floor(F(w[1]), F(w[2])) + Vector3.up * F(w[3]); var to = Floor(F(w[4]), F(w[5])) + Vector3.up * F(w[6]); cam.transform.SetPositionAndRotation(e, Quaternion.LookRotation(to - e, Vector3.up)); break; }
                    case "view": cam.transform.SetPositionAndRotation(Floor(F(w[1]), F(w[2])) + Vector3.up * F(w[3]), Quaternion.Euler(-F(w[5]), F(w[4]), 0f)); break;
                    case "quit": done = true; break;
                    case "wait": yield return Real(F(w[1])); break;
                    case "audit": Audit(); break;
                    case "shot": yield return Shot(w[1], int.Parse(w[2]), int.Parse(w[3])); break;
                    default: Fail("what is this: " + l); break;
                }
            }
            float quiet = Time.realtimeSinceStartup; string more = file + "." + (++turn); File.WriteAllText(Path.Combine(RoofShots.Out, "roof.txt"), RoofShots.log + "WAITS for " + more + "\n");
            while (!done && !File.Exists(more) && Time.realtimeSinceStartup - quiet < 480f) yield return Real(0.5f);
            if (!done && File.Exists(more)) { yield return Real(0.3f); RoofShots.plan = File.ReadAllLines(more); goto again; }
            done = true; RoofShots.End();
        }

        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }
        static IEnumerator Real(float s) { float t = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < t) yield return null; }
        static void Globals() { var g = FindFirstObjectByType<PSXGlobals>(); if (g != null) g.Apply(); }

        void Sky(string[] w)
        {
            Seasons.Forced = null; Seasons.Invalidate(); var n = Seasons.Now; n.fog = false; n.sky = w[1] == "clear" ? SkyKind.Clear : SkyKind.PartlyCloudy; n.precip = PrecipKind.None; n.precipRate = 0f; n.groundWet = 0f; n.snowDepthCm = 0f; n.scenery = SceneryKind.Dry; n.road = default; n.bridge = default;
            if (w.Length > 2) n.day = int.Parse(w[2]); Seasons.Forced = n; TimeOfDay.Apply(TimeOfDay.Current, sun); Say("sky " + n.sky + ", the clouds of day " + n.day + ", dynamic " + SkyModePrefs.Dynamic + ", volumetric " + VolumetricClouds.Active);
        }

        IEnumerator Arrive(uint way, CarController car, Rigidbody rb)
        {
            d = null; foreach (var q in CityDecks.All) if (q.way == way) d = q; if (d == null || !CityDecks.Solve(map, d)) { d = null; yield break; }
            var at = d.W3(0f, CityDecks.TurnHi(d.levels - 2) + 0.6f, d.hv * 0.5f); rb.isKinematic = true; car.TeleportTo(at, Quaternion.identity); cam.transform.position = at + Vector3.up * 2f; float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 420f)
            {
                yield return null; float t = Time.realtimeSinceStartup - t0; cam.transform.position = at + Vector3.up * 2f;
                Floor(0f, d.hv * 0.5f); there = solid; if (t > (there && world.TreesPending == 0 && world.BakedPending == 0 ? 20f : 45f)) break;
            }
            yield return Frames(60);
            // his own car: only what the paint's mirror stands round; not drawn, no lamps
            foreach (Transform c in own) c.gameObject.SetActive(false); foreach (var l in car.GetComponents<CarLights>()) l.enabled = false; reflX = 0f; reflZ = d.hv * 0.5f;
            Say("deck " + way + ": " + d.Label + ", " + d.levels + " levels, " + (2f * d.hu).ToString("0.0") + " x " + (2f * d.hv).ToString("0.0") + " m, bays " + d.x0.ToString("0.0") + " to " + d.x1.ToString("0.0") + ", slope " + (d.slope * 100f).ToString("0.0") + "%, U heading " +
                Mathf.Repeat(Mathf.Atan2(d.U.x, d.U.y) * Mathf.Rad2Deg, 360f).ToString("0") + ", V heading " + Mathf.Repeat(Mathf.Atan2(d.V.x, d.V.y) * Mathf.Rad2Deg, 360f).ToString("0") + ", tiles " + world.LiveTiles + ", there after " + (Time.realtimeSinceStartup - t0).ToString("0") + " s; " + RoofShots.LatLon(d.c));
        }

        /// <summary>The decks' material as the city builder makes it: this box's kit is two slots older than the code (116 of 118), and a deck then draws with the
        /// shader's mid grey - no slab, no oil, no stall lines (CityWorld.MatFor, CityDeckLook.Fallback). The build's kit has it.</summary>
        void DeckLook()
        {
            var made = CityDeckLook.Fallback(); var real = AssetDatabase.LoadAssetAtPath<Material>("Assets/PSXRacing/Materials/CityDeckRoom.mat"); if (made == null || real == null) { Say("(the deck's material was not found)"); return; }
            made.CopyPropertiesFromMaterial(real); Say("deck material: floor sheet " + (made.GetTexture("_DrFloor") != null ? made.GetTexture("_DrFloor").name : "none") + ", on " + made.GetFloat("_DrFloorOn") + ", rooms " + (made.GetTexture("_DrTex") != null ? made.GetTexture("_DrTex").name : "none"));
        }
        /// <summary>A TRIAL, not the game: the roof's own pole lamps times <paramref name="k"/> of what they give now (CityWorld.DeckLightGain, 0.07 of a street lamp for every fixture of a deck).</summary>
        void Poles(float k)
        {
            var F0 = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public; var f = typeof(StreetLights).GetField("entries", F0); var all = (Array)f.GetValue(null); var et = all.GetType().GetElementType();
            var used = et.GetField("used", F0); var pos = et.GetField("pos", F0); var inten = et.GetField("intensity", F0); int n = 0; string was = "";
            for (int i = 0; i < all.Length; i++)
            {
                var e = all.GetValue(i); if (!(bool)used.GetValue(e)) continue; var p = (Vector3)pos.GetValue(e); var o = new Vector2(p.x, p.z) - d.c; float x = Vector2.Dot(o, d.U), z = Vector2.Dot(o, d.V); if (Mathf.Abs(x) > d.hu || Mathf.Abs(z) > d.hv) continue;
                float up = p.y - Floor(x, z).y; if (up < 4f || up > 9f) continue; float v = (float)inten.GetValue(e); inten.SetValue(e, v * k); all.SetValue(e, i); n++; if (n <= 6) was += " (" + x.ToString("0.0") + "," + z.ToString("0.0") + " +" + up.ToString("0.0") + ": " + v.ToString("0.000") + ")";
            }
            Say("TRIAL, not the game: " + n + " roof poles times " + k + ", they gave" + was);
        }

        /// <summary>car key livery x z yaw: the middle of the car there, on its four wheels' floor. One of the owner's HD bodies or it is a fault.</summary>
        void Car(string[] w)
        {
            var def = CarModelLibrary.Load(w[1]); if (def == null || def.key != w[1]) { Fail("no body " + w[1]); return; }
            int skin = Mathf.Clamp(int.Parse(w[2]), 0, Mathf.Max(0, def.SkinCount - 1)); float x = F(w[3]), z = F(w[4]); var turn = Turn(F(w[5])); var mid = Floor(x, z); var f = turn * Vector3.forward; var r = turn * Vector3.right;
            Vector3 G(Vector3 o) { var p = mid + o; float u = Vector2.Dot(new Vector2(p.x, p.z) - d.c, d.U), v = Vector2.Dot(new Vector2(p.x, p.z) - d.c, d.V); return Floor(u, v); }
            float a = def.wheelbase * 0.5f, b = def.trackWidth * 0.5f; Vector3 fl = G(f * a - r * b), fr = G(f * a + r * b), bl = G(-f * a - r * b), br = G(-f * a + r * b);
            var up = Vector3.Cross(fl + fr - bl - br, fr + br - fl - bl).normalized; var go = new GameObject("Car " + w[1]); go.transform.SetParent(set.transform, false);
            go.transform.SetPositionAndRotation((fl + fr + bl + br) * 0.25f, Quaternion.LookRotation(Vector3.ProjectOnPlane(f, up), up));
            var shell = CarShell.Spawn(go.transform, def, skin, out _); if (shell == null) { Fail(w[1] + " was not made"); return; }
            var body = shell.Find("Body").GetComponent<MeshRenderer>(); Contact(shell, def); SunShadows.Register(go); mirror = true;
            Say("car " + w[1] + " livery " + skin + " of " + def.SkinCount + " " + (def.skinNames != null && skin < def.skinNames.Length ? def.skinNames[skin] : "") + " at " + x.ToString("0.0") + "," + z.ToString("0.0") + ", triangles " + def.bodyMesh.triangles.Length / 3 + ", HD " + body.sharedMaterial.IsKeywordEnabled(CarHD.Keyword) + ", sheet " + body.sharedMaterial.mainTexture?.width);
            if (!body.sharedMaterial.IsKeywordEnabled(CarHD.Keyword)) Fail(w[1] + " has no HD set on");
        }

        /// <summary>The soft shade every driven car has on the ground (CarBody.blobShadow), under a parked one.</summary>
        void Contact(Transform shell, CarModelDef def)
        {
            var from = own.GetComponentInChildren<CarBody>(true); var q = from != null ? from.blobShadow : null; if (q == null) { Say("  (no ground shade to copy)"); return; }
            var c = Instantiate(q.gameObject, shell); c.SetActive(true); c.transform.localPosition = new Vector3(0f, 0.012f, 0f); c.transform.localRotation = q.localRotation; c.transform.localScale = new Vector3(def.blobSize.x, def.blobSize.y, 1f); foreach (var r in c.GetComponentsInChildren<Renderer>(true))
            {   // (as dark as under a shoe: what the shader takes off while the sun's shadows are drawn is put on first, PeopleLife.Darken)
                r.enabled = true; r.forceRenderingOff = false; var m = new Material(r.sharedMaterial) { hideFlags = HideFlags.DontSave }; m.SetFloat("_ContactOff", 1f); m.SetFloat("_Strength", CarDark / Mathf.Max(0.25f, 1f - SunShadows.BlobDayFade * SunShadows.Strength)); r.sharedMaterial = m;
            }
            SunShadows.Exclude(c);
        }

        /// <summary>person id loop x z yaw</summary>
        void Someone(string[] w)
        {
            var f = PeopleKit.Load(int.Parse(w[1])); if (f == null) { Fail("nobody " + w[1]); return; }
            if (like == null) like = new Material(Shader.Find("PSX/Lit")) { hideFlags = HideFlags.DontSave }; if (shade == null) shade = PeopleLife.Shade(); if (shade == null) Say("  (no shade for the shoes)");
            int kind = w[2] == "talk" ? PeopleKit.Talk : w[2] == "fold" ? PeopleKit.Fold : w[2] == "hips" ? PeopleKit.Hips : PeopleKit.Stand;
            var p = Person.Put(set.transform, f, kind, Floor(F(w[3]), F(w[4])), Turn(F(w[5])), like, shade, 7, "guest"); if (p == null) Fail("person " + w[1] + " did not come");
        }
        Material like, shade; const float CarDark = 0.75f;

        /// <summary>Feet on the floor, nobody in a car, a wall or another.</summary>
        void Audit()
        {
            Physics.SyncTransforms(); var all = Person.All; Say("people " + all.Count);
            for (int i = 0; i < all.Count; i++)
            {
                var p = all[i]; var at = p.transform.position; var flat = new Vector2(at.x, at.z) - d.c; if (Mathf.Abs(Floor(Vector2.Dot(flat, d.U), Vector2.Dot(flat, d.V)).y - at.y) > 0.01f) Fail(p.name + " is not on the floor");
                foreach (var c in Physics.OverlapCapsule(at + Vector3.up * 0.4f, at + Vector3.up * (p.fig.top - 0.27f), 0.27f, ~(1 << 2), QueryTriggerInteraction.Ignore)) if (!c.transform.IsChildOf(p.transform)) Fail(p.name + " touches " + c.name + " of " + c.transform.root.name);
                float near = 99f; for (int j = 0; j < all.Count; j++) if (j != i) near = Mathf.Min(near, (all[j].transform.position - at).magnitude); if (near < 0.65f) Fail(p.name + " is " + near.ToString("0.00") + " m from the next");
                Say("  " + p.name + " " + near.ToString("0.00") + " m to the next, " + (at - cam.transform.position).magnitude.ToString("0.0") + " m from the camera, new look " + (p.Skin.sharedMaterial.IsKeywordEnabled("PSX_HD")));
            }
        }

        IEnumerator Shot(string name, int w, int h)
        {
            cam.fieldOfView = fov; cam.aspect = w / (float)h; var eye = cam.transform.position; var turn = cam.transform.rotation;
            void Hold() { cam.transform.SetPositionAndRotation(eye, turn); cam.fieldOfView = fov; }
            for (int i = 0; i < 12; i++) { Hold(); yield return null; }
            if (mirror) { own.position = Floor(reflX, reflZ) + Vector3.up * 0.02f; own.rotation = Turn(90f); DynamicSky.PrimeClouds(eye); yield return null; Hold(); CarReflections.StepNow(own, cam, 6, true); mirror = false; }
            DynamicSky.PrimeClouds(eye); float t0 = Time.realtimeSinceStartup; int n = 0; while (n < 25 || Time.realtimeSinceStartup - t0 < 1.2f) { Hold(); n++; yield return null; }
            var rt = new RenderTexture(w, h, 32, RenderTextureFormat.Default) { antiAliasing = 1, filterMode = FilterMode.Bilinear }; var screen = new RenderTexture(w, h, 0, RenderTextureFormat.Default) { antiAliasing = 1 }; rt.Create(); screen.Create();
            var was = cam.targetTexture; cam.targetTexture = rt; Hold(); for (int i = 0; i < 3; i++) { cam.Render(); yield return null; Hold(); } cam.Render();
            RenderTexture glow = null; if (blit != null && Halation.Wanted(blit)) glow = Halation.BuildNow(rt); if (blit != null) { Halation.Apply(blit, glow); Graphics.Blit(rt, screen, blit); } else Graphics.Blit(rt, screen);
            var on = RenderTexture.active; RenderTexture.active = screen; var tex = new Texture2D(w, h, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply(false); RenderTexture.active = on; Halation.Release(ref glow);
            cam.targetTexture = was; File.WriteAllBytes(Path.Combine(RoofShots.Out, name + ".png"), tex.EncodeToPNG()); Destroy(tex); rt.Release(); screen.Release(); Destroy(rt); Destroy(screen);
            Say("picture " + name + ".png " + w + "x" + h + ", " + TimeOfDay.Label(TimeOfDay.Current) + ", heading " + turn.eulerAngles.y.ToString("0") + ", fov " + fov.ToString("0") + ", eye " + eye.ToString("F1") + ", graded " + (blit != null) + ", posed " + Person.PosedLast + " of " + Person.All.Count + "; " + Levels()); File.WriteAllText(Path.Combine(RoofShots.Out, "roof.txt"), RoofShots.log.ToString());
        }
    }
}
