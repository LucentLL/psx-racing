using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PSXRacing.City;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.EditorTools
{
    public static partial class CityRefSpots
    {
        // ------------------------------------------------------------------
        //  WHAT EACH PART OF THE NIGHT COSTS THE GRAPHICS CARD (perfbox-1224, for PC142; PERF)
        //
        //  One view at his window's inner size (2572x1424), the city's own night, lit cars on the road. Each part is switched
        //  by its shader global and nothing else, so the main thread and the draws are the same in every variant: what a frame
        //  takes longer is the card. Every frame is waited for (one pixel read back). The variants go round in turn, forwards
        //  and backwards, so that other jobs on the card hit them alike; each round is set against ITS OWN "all" frames.
        //    PSX_NP_OUT folder   PSX_NP_PLACES "name|x|z|look x|look z|cars behind (0/1);..."   PSX_NP_ROUNDS 6
        // ------------------------------------------------------------------
        const string NpPlaces = "southblvd|-5294|-1272|-5283|-1062|0;cleveland|-3865|2604|-3859|2649|1";

        static double NpFrame(Camera c, RenderTexture rt)
        {
            var w = System.Diagnostics.Stopwatch.StartNew();
            RenderPipeline.SubmitRenderRequest(c, new RenderPipeline.StandardRequest { destination = rt });
            AsyncGPUReadback.Request(rt, 0, 0, 1, 0, 1, 0, 1).WaitForCompletion();
            return w.Elapsed.TotalMilliseconds;
        }

        public static void RunNightPrice()
        {
            var I = CultureInfo.InvariantCulture; int code = 0;
            var log = new StringBuilder("NIGHT PRICE " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + $", {SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsDeviceVersion}\n");
            string dir = System.Environment.GetEnvironmentVariable("PSX_NP_OUT"); if (string.IsNullOrEmpty(dir)) dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "nightprice");
            Directory.CreateDirectory(dir); string file = Path.Combine(dir, "nightprice.txt");
            var made = new List<GameObject>(); const int W = 2572, H = 1424; int carsWere = CarLights.HeadCarsPC;
            try
            {
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out var cam, out var player)) throw new System.Exception("Charlotte did not open");
                var world = Object.FindAnyObjectByType<CityWorld>(); var map = CityMap.Get(); var sun = NightLookShots.FindSun();
                if (Camera.main != cam) { if (Camera.main != null) Camera.main.tag = "Untagged"; cam.tag = "MainCamera"; }
                CityPropKit.BldgBoundsM = 300f;
                string spec = System.Environment.GetEnvironmentVariable("PSX_NP_PLACES"); if (string.IsNullOrEmpty(spec)) spec = NpPlaces;
                int.TryParse(System.Environment.GetEnvironmentVariable("PSX_NP_ROUNDS"), out int rounds); if (rounds <= 0) rounds = 6;
                bool looked = false; var clock = System.Diagnostics.Stopwatch.StartNew();
                foreach (var item in spec.Split(';'))
                {
                    var p = item.Split('|'); if (p.Length < 6) continue;
                    Vector2 at = new Vector2(float.Parse(p[1], I), float.Parse(p[2], I)), to = new Vector2(float.Parse(p[3], I), float.Parse(p[4], I)); bool behind = p[5] == "1";
                    float Y(Vector2 q) => map.NearestRoadPoint(q, 200f, true, out int ei, out float s, out _) ? map.edges[ei].YAt(s) : CityElevation.GroundY(map, q.x, q.y);
                    Vector2 f2 = (to - at).normalized, r2 = new Vector2(f2.y, -f2.x);
                    Vector3 eye = new Vector3(at.x, Y(at) + 1.9f, at.y), fw = new Vector3(f2.x, 0f, f2.y);
                    world.EnsureRing(eye, 2);
                    if (!looked) { looked = true; PCLook.On(log); }
                    PSXTexDecode.StampAll();
                    cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(fw * 40f - Vector3.up * 3f));
                    log.Append($"{p[0]}: its tiles stand after {clock.Elapsed.TotalSeconds:0} s\n");
                    // eight lit cars: the own one, six metres ahead of the eye; the others ahead and coming (or: close behind and beside)
                    foreach (var g in made) Object.DestroyImmediate(g); made.Clear();
                    var stand = behind ? new[] { (6f, 0f, 1), (-9f, 3.4f, 1), (-14f, 0f, 1), (-24f, 3.4f, 1), (-32f, 0f, 1), (9f, 3.4f, 1), (28f, 0f, 1), (45f, -7f, -1) }
                                       : new[] { (6f, 0f, 1), (24f, 3.4f, 1), (42f, 0f, 1), (66f, 3.4f, 1), (30f, -7f, -1), (55f, -7f, -1), (85f, -7f, -1), (14f, 3.4f, 1) };
                    foreach (var (ahead, side, way) in stand)
                    {
                        var q = at + f2 * ahead + r2 * side; var g = Object.Instantiate(player.gameObject); made.Add(g);
                        g.transform.SetPositionAndRotation(new Vector3(q.x, Y(q) + 0.35f, q.y), Quaternion.LookRotation(fw * way));
                    }
                    player.gameObject.SetActive(false);
                    RaceHandoff.CalendarDay = 0; TimeOfDay.Apply(HourOf("night"), sun);
                    var globals = Object.FindAnyObjectByType<PSXGlobals>(); if (globals != null) globals.Apply();
                    NightGlow.PreviewAll(TimeOfDay.At(HourOf("night")).lightsOn); SunShadows.RenderFor(cam);
                    var lights = new List<CarLights>(); foreach (var g in made) { var l = g.GetComponentInChildren<CarLights>(); if (l != null) { l.PreviewBuild(true); lights.Add(l); } }
                    CityPropKit.DrawBldg(cam);

                    var rt = new RenderTexture(W, H, 32, RenderTextureFormat.ARGB32); rt.Create(); cam.aspect = W / (float)H;
                    int nHead = Shader.PropertyToID("_PSXHeadCount"), occ = Shader.PropertyToID("_PSXHeadOcc"), lamp = Shader.PropertyToID("_PSXLampCount"), glint = Shader.PropertyToID("_PSXGlintCount"), field = Shader.PropertyToID("_PSXLampFieldST"), pool = Shader.PropertyToID("_PSXCarPoolST");
                    void Push(int cars) { CarLights.HeadCarsPC = cars; CarLights.PushGlobals(); }
                    Push(8); int most = CarLights.PushedCount; Push(4);
                    for (int i = 0; i < 8; i++) NpFrame(cam, rt);
                    var occNow = Shader.GetGlobalVectorArray(occ); int shadowed = 0; if (occNow != null) foreach (var v in occNow) if (v.y > 0.5f) shadowed++;
                    Vector4 fieldNow = Shader.GetGlobalVector(field), poolNow = Shader.GetGlobalVector(pool); float lampsNow = Shader.GetGlobalFloat(lamp), glintNow = Shader.GetGlobalFloat(glint);
                    log.Append($"   {lights.Count} lit cars; the table with four cars {CarLights.PushedCount} beams ({shadowed} with their shadow map), with eight {most}; lamps {lampsNow}, glints {glintNow}, lamp field w {fieldNow.w}, car pools w {poolNow.w}\n");
                    // (a camera's own push would undo a switch that is set before the render: what a variant set is read back after it)
                    var parts = new (string name, System.Action set, System.Func<bool> held)[]
                    {
                        ("all of it, 8 beams", () => { }, () => true),
                        ("no beams (0)", () => Shader.SetGlobalFloat(nHead, 0f), () => Shader.GetGlobalFloat(nHead) == 0f),
                        ("16 beams", () => Push(8), () => Shader.GetGlobalFloat(nHead) == most),
                        ("beams without shadows", () => Shader.SetGlobalVectorArray(occ, new Vector4[CarLights.MaxLights]), () => Shader.GetGlobalVectorArray(occ)[0].y == 0f),
                        ("no lamp field", () => Shader.SetGlobalVector(field, Vector4.zero), () => Shader.GetGlobalVector(field).w == 0f),
                        ("no lamp table", () => { Shader.SetGlobalFloat(lamp, 0f); }, () => Shader.GetGlobalFloat(lamp) == 0f),
                        ("no lamp glints", () => { Shader.SetGlobalFloat(glint, 0f); }, () => Shader.GetGlobalFloat(glint) == 0f),
                        ("no car pools", () => Shader.SetGlobalVector(pool, Vector4.zero), () => Shader.GetGlobalVector(pool).w == 0f),
                    };
                    void Back() { Push(4); Shader.SetGlobalVector(field, fieldNow); Shader.SetGlobalVector(pool, poolNow); Shader.SetGlobalFloat(lamp, lampsNow); Shader.SetGlobalFloat(glint, glintNow); }
                    double Block(int k) { Back(); parts[k].set(); var t = new double[7]; NpFrame(cam, rt); for (int i = 0; i < t.Length; i++) t[i] = NpFrame(cam, rt); System.Array.Sort(t); return t[t.Length / 2]; }
                    var d = new List<double>[parts.Length]; for (int k = 0; k < parts.Length; k++) d[k] = new List<double>();
                    var held = new bool[parts.Length]; for (int k = 0; k < parts.Length; k++) held[k] = true;
                    for (int r = 0; r < rounds; r++)
                        for (int j = 1; j < parts.Length; j++)
                        {
                            int k = r % 2 == 0 ? j : parts.Length - j;
                            double a = Block(0), v = Block(k); held[k] &= parts[k].held(); double b = Block(0);
                            d[0].Add(a); d[k].Add(v - (a + b) * 0.5);
                        }
                    Back(); d[0].Sort();
                    log.Append(string.Format(I, "   a frame at {0}x{1} with all of it: {2:0.00} ms (editor: main thread, driver and card one after the other)\n", W, H, d[0][d[0].Count / 2]));
                    for (int k = 1; k < parts.Length; k++)
                    {
                        d[k].Sort(); double mean = 0; foreach (var x in d[k]) mean += x; mean /= d[k].Count;
                        log.Append(string.Format(I, "   {0,-24} {1,6:+0.00;-0.00} ms in the middle, {2:+0.00;-0.00} on average, from {3:+0.00;-0.00} to {4:+0.00;-0.00}{5}\n", parts[k].name, d[k][d[k].Count / 2], mean, d[k][0], d[k][d[k].Count - 1], held[k] ? "" : "   NOT HELD: a push undid the switch, no price"));
                    }
                    // and the picture they were timed on, at half size
                    var px = PvShot(cam, W, H); var pic = new Texture2D(W, H, TextureFormat.RGB24, false); pic.SetPixels32(px); pic.Apply();
                    File.WriteAllBytes(Path.Combine(dir, $"np_{p[0]}.png"), pic.EncodeToPNG()); Object.DestroyImmediate(pic);
                    rt.Release(); Object.DestroyImmediate(rt); player.gameObject.SetActive(true);
                    File.WriteAllText(file, log.ToString());
                    world.DropAll();
                }
                log.Append("NIGHT PRICE DONE\n");
            }
            catch (System.Exception ex) { log.Append("NIGHT PRICE FAILED: " + ex + "\n"); code = 2; }
            finally { CarLights.HeadCarsPC = carsWere; foreach (var g in made) if (g != null) Object.DestroyImmediate(g); File.WriteAllText(file, log.ToString()); Debug.Log("[NightPrice]\n" + log); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
