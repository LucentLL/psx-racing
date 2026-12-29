using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    public static partial class CityRefSpots
    {
        /// <summary>WHY A STREET HAS NO LAMP: the nine tiles round a place built as the bake builds them, every lamp station's fate and every
        /// light within reach. PSX_U4_LAMPS = lat;lon;metres. No scene, no card (-nographics). Log: Screenshots/uptown/lamps_(tag).txt</summary>
        public static void RunUptown4Lamps()
        {
            var I = CultureInfo.InvariantCulture; var log = new StringBuilder(); int code = 0;
            try
            {
                var a = System.Environment.GetEnvironmentVariable("PSX_U4_LAMPS").Split(';'); float reach = float.Parse(a[2], I);
                var map = CityMap.Get(); var trims = CityMeshes.NodeTrims(map); var buildings = CityBuildings.Precompute(map); PSXRacingBuilder.EnsureCityTextures();
                var at = LL(double.Parse(a[0], I), double.Parse(a[1], I)); int cx = Mathf.FloorToInt(at.x / CityMeshes.TileSize), cz = Mathf.FloorToInt(at.y / CityMeshes.TileSize);
                CityMeshes.LampTrace = (ei, s, w) =>
                {
                    var e = map.edges[ei]; var q = e.PointAt(Mathf.Max(s, 0f)); float d = (q - at).magnitude; if (d > reach) return;
                    log.Append(string.Format(I, "station {0:0} m off, edge {1} class {2} {3:0} m long at {4:0}: {5}\n", d, ei, e.cls, e.length, s, w < 0 ? (s < -1f ? "no sections" : "none") : CityMeshes.LampRejectNames[w]));
                };
                var near = new HashSet<int>();
                for (int k = 0; k < map.edges.Length; k++) { var e = map.edges[k]; for (float s = 0f; s <= e.length; s += 5f) if ((e.PointAt(s) - at).magnitude < reach) { near.Add(k); break; } }
                foreach (int k in near)
                {
                    var e = map.edges[k]; bool plan = CityMeshes.FarLampPlan(map, e, out float gap, out float height, out _);
                    log.Append(string.Format(I, "edge {0} class {1} {2:0} m, link {3}, tunnel {4}, bridge {5}, pole line {6}, acorns {7}: {8}\n", k, e.cls, e.length, e.link, e.tunnel, e.bridge,
                        CityPoles.Enabled && CityPoles.IsPoleEdge(map, e), CityPoles.IsAcornEdge(map, e), plan ? $"a lamp every {gap:0} m, {height:0.0} m high" : "no lamps of its own"));
                }
                for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                {
                    var tm = CityMeshes.Build(map, trims, buildings, cx + dx, cz + dz);
                    foreach (var l in tm.lamps) { var h = tm.origin + l.head; float d = (new Vector2(h.x, h.z) - at).magnitude; if (d < reach) log.Append(string.Format(I, "light {0:0} m off, kind {1}, {2:0.0} m high, at ({3:0}, {4:0})\n", d, l.kind, l.height, h.x, h.z)); }
                    foreach (var f in typeof(CityMeshes.TileMeshes).GetFields()) if (f.FieldType == typeof(Mesh) && f.GetValue(tm) is Mesh m && m != null) Object.DestroyImmediate(m);
                }
            }
            catch (System.Exception e) { log.Append(e); code = 1; }
            finally { CityMeshes.LampTrace = null; }
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "uptown"); Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "lamps_" + (System.Environment.GetEnvironmentVariable("PSX_U4_TAG") ?? "a") + ".txt"), log.ToString()); EditorApplication.Exit(code);
        }

        /// <summary>EVERY STEEL GUARDRAIL (W-beam) OF A BAKED CITY: each run's length, its road, whether a sidewalk or a race lies there. Only reads.
        /// PSX_TILECACHE_DIR = the tiles; no card needed. Writes Screenshots/uptown/rails.tsv, longest first.</summary>
        public static void RunUptown4Rails()
        {
            var I = CultureInfo.InvariantCulture; var log = new StringBuilder("feet\tx\tz\troad\tclass\tramp\tsidewalk\trace\tbridge_within_40m\tpieces\tx0\tz0\tx1\tz1\n"); int code = 0, read = 0, broken = 0;
            try
            {
                var map = CityMap.Get(); string folder = CityTileCache.Dir; var ps = new List<(Vector2 a, Vector2 b, Vector2 o)>(); var seen = new HashSet<(int, int, int, int)>();
                var found = new System.Collections.Concurrent.ConcurrentBag<(Vector2 a, Vector2 b, Vector2 o)>(); int threads = int.TryParse(System.Environment.GetEnvironmentVariable("PSX_U4_THREADS"), out int th) ? th : 6;
                System.Threading.Tasks.Parallel.ForEach(Directory.GetFiles(folder, "t*_*.bin"), new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = threads }, f =>
                {
                    var n = Path.GetFileNameWithoutExtension(f).Substring(1).Split('_'); if (!int.TryParse(n[0], out int tx) || !int.TryParse(n[1], out int tz)) return;
                    var d = CityTileCache.Read(folder, tx, tz, false); if (d.error != null) { System.Threading.Interlocked.Increment(ref broken); d.Release(); return; }
                    if (System.Threading.Interlocked.Increment(ref read) % 4000 == 0) Debug.Log($"[rails] {read} tiles read, {found.Count} pieces");
                    foreach (var w in d.tm.wbeams) found.Add((new Vector2(d.tm.origin.x + w.a.x, d.tm.origin.z + w.a.z), new Vector2(d.tm.origin.x + w.b.x, d.tm.origin.z + w.b.z), w.outA));
                    d.Release();
                });
                foreach (var w in found.OrderBy(w => w.a.x).ThenBy(w => w.a.y).ThenBy(w => w.b.x))
                    if (seen.Add((Mathf.RoundToInt(w.a.x * 10f), Mathf.RoundToInt(w.a.y * 10f), Mathf.RoundToInt(w.b.x * 10f), Mathf.RoundToInt(w.b.y * 10f)))) ps.Add(w);
                // pieces that touch are one run
                var up = Enumerable.Range(0, ps.Count).ToArray(); int Top(int i) { while (up[i] != i) i = up[i] = up[up[i]]; return i; }
                var ends = new Dictionary<(int, int), List<(int i, Vector2 p)>>();
                for (int i = 0; i < ps.Count; i++) foreach (var q in new[] { ps[i].a, ps[i].b })
                {
                    int cx = Mathf.FloorToInt(q.x), cz = Mathf.FloorToInt(q.y);
                    for (int z = -1; z <= 1; z++) for (int x = -1; x <= 1; x++) if (ends.TryGetValue((cx + x, cz + z), out var l)) foreach (var o in l) if ((o.p - q).magnitude < 0.4f) up[Top(i)] = Top(o.i);
                    if (!ends.TryGetValue((cx, cz), out var own)) ends[(cx, cz)] = own = new List<(int, Vector2)>(); own.Add((i, q));
                }
                var segs = new HashSet<int>(); var rows = new List<(float ft, string row)>();
                foreach (var g in Enumerable.Range(0, ps.Count).GroupBy(Top))
                {
                    var l = g.Select(i => ps[i]).ToList(); float m = l.Sum(p => (p.b - p.a).magnitude); var mid = l.OrderBy(p => (p.a - l[0].a).sqrMagnitude).ElementAt(l.Count / 2); var q = 0.5f * (mid.a + mid.b);
                    segs.Clear(); map.EdgeSegsInRect(q - Vector2.one * 45f, q + Vector2.one * 45f, segs); int best = -1, side = 1; float bd = float.MaxValue; bool bridge = false;
                    foreach (int packed in segs)
                    {
                        int ei = packed >> 12, si = packed & 0xFFF; var e = map.edges[ei]; if (si + 1 >= e.pts.Length) continue; Vector2 a = e.pts[si], v = e.pts[si + 1] - a;
                        var at = a + v * Mathf.Clamp01(Vector2.Dot(q - a, v) / Mathf.Max(v.sqrMagnitude, 1e-4f)); float dist = (q - at).magnitude; if (e.bridge && dist < 40f) bridge = true;
                        if (Vector2.Dot(q - at, mid.o) <= 0f || dist >= bd) continue; bd = dist; best = ei; side = v.y * (q - at).x - v.x * (q - at).y > 0f ? 1 : -1;
                    }
                    var far = l.SelectMany(p => new[] { p.a, p.b }).OrderByDescending(p => (p - q).sqrMagnitude).First(); var far2 = l.SelectMany(p => new[] { p.a, p.b }).OrderByDescending(p => (p - far).sqrMagnitude).First();
                    var own = best >= 0 ? map.edges[best] : null;
                    rows.Add((m * 3.28084f, string.Format(I, "{0:0}\t{1:0.0}\t{2:0.0}\t{3}\t{4}\t{5}\t{6}\t{7}\t{8}\t{9}\t{10:0.0}\t{11:0.0}\t{12:0.0}\t{13:0.0}\n", m * 3.28084f, q.x, q.y, own?.name, own?.cls, own != null && own.link,
                        own != null && CityMeshes.WalkSide(map, own, side), own != null && RaceRunOff.OnRoute(map, best), bridge, l.Count, far.x, far.y, far2.x, far2.y)));
                }
                foreach (var r in rows.OrderByDescending(r => r.ft)) log.Append(r.row); log.Append($"# {read} tiles read, {broken} broken, {ps.Count} pieces, {rows.Count} runs\n");
            }
            catch (System.Exception e) { log.Append(e); code = 1; }
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "uptown"); Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "rails.tsv"), log.ToString()); EditorApplication.Exit(code);
        }

        /// <summary>HOW OFTEN A WALL PIXEL IS SHADED (uptown4 12-29), counted on the processor at 643 x 362: every standing tile's wall mesh in its own
        /// triangle order, the tiles from near to far as the pipeline sorts them, back faces out, a pixel counted each time a wall lands in front of
        /// what lies there. With the depth drawn first (WallDepth) the same count is 1.</summary>
        static string WallLayers(Transform city, Vector3 eye, Quaternion rot, float fov, float aspect)
        {
            const int W = 643, H = 362; const float Near = 0.1f; var I = CultureInfo.InvariantCulture; var clock = System.Diagnostics.Stopwatch.StartNew();
            var inv = new float[W * H]; var hit = new byte[W * H]; var over = new byte[W * H]; float ky = 1f / Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad), kx = ky / aspect; var back = Quaternion.Inverse(rot); long tris = 0; int tiles = 0;
            var walls = city.GetComponentsInChildren<MeshFilter>().Where(m => m.name == "Buildings" && m.sharedMesh != null).OrderBy(m => (m.transform.TransformPoint(m.sharedMesh.bounds.center) - eye).sqrMagnitude).ToList();
            var poly = new Vector3[4];
            foreach (var m in walls)
            {
                tiles++; var at = m.transform.position; var v = m.sharedMesh.vertices; for (int i = 0; i < v.Length; i++) v[i] = back * (v[i] + at - eye);
                for (int sub = 0; sub < m.sharedMesh.subMeshCount; sub++)
                {
                    var ix = m.sharedMesh.GetIndices(sub);
                    for (int i = 0; i + 2 < ix.Length; i += 3)
                    {
                        // cut at the near plane, then a fan of one or two triangles
                        int n = 0; for (int k = 0; k < 3; k++) { Vector3 a = v[ix[i + k]], b = v[ix[i + (k + 1) % 3]]; if (a.z >= Near) poly[n++] = a; if (a.z >= Near != b.z >= Near) poly[n++] = Vector3.Lerp(a, b, (Near - a.z) / (b.z - a.z)); }
                        for (int f = 1; f + 1 < n; f++) Fill(poly[0], poly[f], poly[f + 1]);
                    }
                }
            }
            void Fill(Vector3 a, Vector3 b, Vector3 d)
            {
                float X(Vector3 p) => (p.x * kx / p.z * 0.5f + 0.5f) * W; float Y(Vector3 p) => (p.y * ky / p.z * 0.5f + 0.5f) * H;
                float ax = X(a), ay = Y(a), bx = X(b), by = Y(b), dx = X(d), dy = Y(d), area = (bx - ax) * (dy - ay) - (by - ay) * (dx - ax); if (area >= 0f) return;   // (a front face runs clockwise)
                int x0 = Mathf.Max(0, (int)Mathf.Min(ax, Mathf.Min(bx, dx))), x1 = (int)Mathf.Min(W - 1, Mathf.Max(ax, Mathf.Max(bx, dx))), y0 = Mathf.Max(0, (int)Mathf.Min(ay, Mathf.Min(by, dy))), y1 = (int)Mathf.Min(H - 1, Mathf.Max(ay, Mathf.Max(by, dy)));
                if (x1 < 0 || y1 < 0) return; tris++; float ia = 1f / a.z, ib = 1f / b.z, id = 1f / d.z, k = 1f / area;
                for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
                {
                    float px = x + 0.5f, py = y + 0.5f, wb = ((px - ax) * (dy - ay) - (py - ay) * (dx - ax)) * k, wd = ((bx - ax) * (py - ay) - (by - ay) * (px - ax)) * k, wa = 1f - wb - wd; if (wa < 0f || wb < 0f || wd < 0f) continue;
                    float z = wa * ia + wb * ib + wd * id; int at = y * W + x; if (over[at] < 255) over[at]++; if (z < inv[at]) continue; inv[at] = z; if (hit[at] < 255) hit[at]++;
                }
            }
            int seen = hit.Count(q => q > 0); double shaded = hit.Sum(q => (double)q), all = over.Sum(q => (double)q); var by3 = new[] { 1, 2, 3, 4, 6, 9 }.Select(q => $"{q}+: {100.0 * hit.Count(z => z >= q) / Mathf.Max(1, seen):0} %");
            return string.Format(I, "  WALL LAYERS: walls fill {0:0.0} % of the picture; a wall pixel is shaded {1:0.00} times (faces lying there: {2:0.00}); share of them shaded {3}; {4} tiles, {5} triangles on screen, {6:0.0} s", 100.0 * seen / (W * H), shaded / Mathf.Max(1, seen), all / Mathf.Max(1, seen), string.Join(", ", by3), tiles, tris, clock.Elapsed.TotalSeconds);
        }

        /// <summary>THE UPTOWN LOOK WITH R4 IN THE WHOLE CITY (uptown4 12-29): the baked city as the PC game stands it up, trees, signs and
        /// far copies with it, the same place OFF beside ON. Edit mode on the card, silent.
        ///   PSX_TILECACHE=1, PSX_TILECACHE_DIR = a bake of this city (only read)   PSX_U4_TAG
        ///   PSX_U4_SPOTS = a file, a line a place: id lat lon road(_ for a blank, - for any) heading up(slope) fov side(m, right of the line) eye(m) [hours] [states]
        ///   PSX_U4_HOURS noon,dusk,night,nightrain   PSX_U4_STATES (both for the places whose line has none of its own)
        ///     off      both rows off                  on       UPTOWN LOOK on (off2 = off once more: how much two equal pictures differ)
        ///     air      UPTOWN NIGHT AIR on as well    noprof   on, without the towers' profiles
        ///     fill35   on, and 35 % of the light on the walls that no lamp gives (_UptownFillK)
        ///     nocols   on, today's art on the four columns of R4
        ///     key      on, with every branch of the look shut (_UptownOn 0): what its code costs by being there
        ///     one      on, without R4's finish, the building columns and the wall arrays' relief (_UptownOn 1); cols = one with the building columns
        ///     lod      on, with relief, panes and rooms near only (_UptownLod); nobc = on, without the building columns (_UptownNoCols); lodnobc = both
        ///     ...+d    any of them with the walls' depth drawn first (WallDepth)
        ///     rail0    on, the guardrails on the old cell of the structure sheet (CitySteel off)
        ///     plain    on, the profiles in the plain wall material (as Codex's package stands them up)
        ///   PSX_U4_WARM=1 = no pictures kept: every place, hour and state drawn small until each shader it needs is compiled, several at once
        ///                  (a facade's HD variant takes two minutes; run it on the software renderer, the card is not needed)
        ///   PSX_U4_PRICE = passes: no pictures, the price of every place and hour, "off", "on", "noprof" and "off" again in turns (a quiet machine)
        ///   PSX_U4_COST = ids whose price is taken as well (UpCost; PSX_UP_COSTWAYS, _COSTSIZE, _ROUNDS, _COSTRUNS)
        ///   PSX_U4_LAYERS=1 = no pictures, no card: how many times a wall pixel is shaded from each place, counted on the processor (-nographics)
        ///   PSX_U4_DRIVE = road;lat;lon;heading;metres;step: a drive along that road, the tiles coming and going round it, and at every
        ///                  step whether a tower's profiles stand twice or not at all (numbers, no pictures)</summary>
        public static void RunUptown4()
        {
            var I = CultureInfo.InvariantCulture; int code = 0; var log = new StringBuilder(); var clock = System.Diagnostics.Stopwatch.StartNew();
            string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable("PSX_U4_" + k); return string.IsNullOrEmpty(v) ? d : v; }
            string root = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots"), dir = Path.Combine(root, "uptown"), tag = Env("TAG", "a"); Directory.CreateDirectory(dir); Directory.CreateDirectory(Path.Combine(root, "bldg"));
            void Save() => File.WriteAllText(Path.Combine(dir, $"log4_{tag}.txt"), log.ToString());
            void Say(string t) { log.Append($"{clock.Elapsed.TotalSeconds:0} s: {t}\n"); Save(); }
            void Free() { string h = Env("HOLD", ""); if (h != "" && File.Exists(h)) throw new System.OperationCanceledException("held: this editor ends"); }
            try
            {
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/PSXRacing/Scenes/Charlotte.unity");
                var cam = GameObject.Find("PSXCamera").GetComponent<Camera>(); var player = GameObject.Find("RX-7 Player");
                foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude)) c.enabled = false;
                foreach (var r in player.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                foreach (var c in player.GetComponentsInChildren<Collider>(true)) c.enabled = false;
                foreach (var cv in Object.FindObjectsByType<CockpitView>(FindObjectsInactive.Exclude)) cv.PreviewShow(false);
                var output = Object.FindAnyObjectByType<PSXCameraOutput>(); if (output != null) output.height = TexShotHeight;
                TexturePrefs.Enhanced = true; hmTreesHidden = false;
                var world = Object.FindAnyObjectByType<CityWorld>(); var map = CityMap.Get(); var sun = NightLookShots.FindSun(); if (map == null) throw new System.Exception("no map");
                const System.Reflection.BindingFlags NP = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                typeof(CityWorld).GetMethod("OnEnable", NP).Invoke(world, null); typeof(CityWorld).GetMethod("EnsureInit", NP).Invoke(world, null);
                if (world.Skyline == null || world.Proxies == null || world.Far == null) throw new System.Exception("the far copies are not there");
                CarLights.OccAsync = false; CarLights.ToolOccSnap = true; StreetLights.N4ToolEdit = true;
                const int Ring = 4; cam.farClipPlane = Ring * CityMeshes.TileSize - 12f;   // (CityWorld.RingFarM with a bake)
                float W0 = float.Parse(System.Environment.GetEnvironmentVariable("PSX_HM_W") ?? "1916", I), H0 = float.Parse(System.Environment.GetEnvironmentVariable("PSX_HM_H") ?? "1027", I); cam.aspect = W0 / H0;
                CityPropKit.Prime(); State("on");
                Say($"city up; tier {UptownFacades.Tier} on {SystemInfo.graphicsDeviceType} {SystemInfo.graphicsDeviceName}; bake {CityTileCache.DefaultDir()}");
                bool layers = Env("LAYERS", "") == "1"; if (UptownFacades.Tier != 2 && !layers) throw new System.Exception("the HD wall arrays are not on (kit staged? PSX_HD=1?)");

                void State(string s)
                {
                    WallDepth.On = s.EndsWith("+d"); if (WallDepth.On) s = s.Substring(0, s.Length - 2);
                    bool on = s != "off" && s != "off2"; CharlotteAir.Wanted = s == "air"; Shader.SetGlobalFloat("_UptownFillK", s.StartsWith("fill") ? float.Parse(s.Substring(4), I) / 100f : 0f); UptownProfiles.Wanted = s != "noprof"; CitySteel.On = !s.StartsWith("rail0"); UptownFacades.Look = on; UpLook();
                    Shader.SetGlobalFloat("_UptownLod", s.StartsWith("lod") ? 1f : 0f); Shader.SetGlobalFloat("_UptownNoCols", s.EndsWith("nobc") ? 1f : 0f);
                    if (s == "nocols") Shader.SetGlobalFloat("_UptownR4", 0f);
                    if (s != "plain") return;
                    var plain = CityKit.Get().slots.First(m => m != null && m.name.StartsWith("CityFacadeGlass"));
                    foreach (var p in world.GetComponentsInChildren<UptownProfiles>()) p.GetComponent<MeshRenderer>().sharedMaterial = plain;
                }
                void Ring4(Vector3 eye)
                {
                    Free(); int cx = Mathf.FloorToInt(eye.x / CityMeshes.TileSize), cz = Mathf.FloorToInt(eye.z / CityMeshes.TileSize); if (stood == new Vector2Int(cx, cz)) return; stood = new Vector2Int(cx, cz);
                    PCLook.HookTrees(world, eye, 0); world.DropAll(); world.EnsureRing(eye, Ring); Physics.SyncTransforms(); world.Skyline.LiveVersion++; UpLook(); CitySteel.Rewear(world.transform); WallDepth.TileAll(world.transform);
                    Say($"the ring round {cx},{cz} stands");
                }
                void At(string h)
                {
                    Free(); bool rain = h.EndsWith("rain"); int hour = HourOf(rain ? h.Substring(0, h.Length - 4) : h);
                    RaceHandoff.CalendarDay = 0; RaceHandoff.WeatherOverride = rain ? (int)Weather.Rain : (int)Weather.Clear; TimeOfDay.Apply(hour, sun);
                    var g = Object.FindAnyObjectByType<PSXGlobals>(); if (g != null) g.Apply();
                    NightGlow.PreviewAll(TimeOfDay.At(hour).lightsOn); PSXTexDecode.StampAll(); CarLights.PushGlobals(); CityDeckLook.Push(); if (!rain) WeatherFx.PreviewClear();
                }
                void Eye(Vector3 eye, Quaternion rot, float fov, string state)
                {
                    cam.fieldOfView = fov; cam.transform.SetPositionAndRotation(eye, rot); State(state); if (state.EndsWith("+d")) state = state.Substring(0, state.Length - 2);
                    if (TimeOfDay.At(TimeOfDay.Current).lightsOn) StreetLights.N4PrepareNow(true, false);
                    StreetLights.Push(eye, rot * Vector3.forward); CarLights.PushGlobals(); world.RefreshSkyline(cam); if (state != "plain" && state != "nocols") UpLook();   // (the far profiles go by the skyline's own hours)
                    // (the price by parts, over UpLook's own numbers, which it sets again at the next eye)
                    if (state == "key") Shader.SetGlobalFloat("_UptownOn", 0f); else if (state == "one" || state == "cols") Shader.SetGlobalFloat("_UptownOn", 1f);
                    Shader.SetGlobalFloat("_UptownAllCols", state == "cols" || TextureHD.BuildingsHD ? 1f : 0f);
                }
                bool Ground(Vector2 q, bool deck, out float y)   // (deck: the highest road over the place, a bridge's own; else the lowest)
                {
                    y = 0f; var hits = Physics.RaycastAll(new Vector3(q.x, 700f, q.y), Vector3.down, 900f).Where(h => h.collider.gameObject.name == "Roads" || h.collider.gameObject.name == "Ground").ToArray(); if (hits.Length == 0) return false;
                    if (deck) { var up = hits.Where(h => h.collider.gameObject.name == "Roads").ToArray(); if (up.Length == 0) return false; y = up.Max(h => h.point.y); return true; }
                    float low = hits.Min(h => h.point.y); y = hits.Where(h => h.point.y < low + 0.8f).Max(h => h.point.y); return true;
                }
                bool OnRoad(string road, double lat, double lon, float hdg, out Vector2 q, out Vector2 t)
                {
                    q = t = Vector2.zero; CityMap.Edge e = null; float arc = 0f; bool found = false;
                    foreach (var name in road.Split('/')) if (Snap(map, LL(lat, lon), name == "-" ? "" : name.Replace('_', ' '), out e, out arc, out bool named) && (named || name == "-")) { found = true; break; }
                    if (!found) return false;
                    t = e.TangentAt(arc).normalized; if (t.x * Mathf.Sin(hdg * Mathf.Deg2Rad) + t.y * Mathf.Cos(hdg * Mathf.Deg2Rad) < 0f) t = -t; q = e.PointAt(arc); return true;
                }

                bool warm = Env("WARM", "") == "1"; ShaderUtil.allowAsyncCompilation = false;   // (never a stand-in in a picture)

                // THE PRICE: every state in turns, there and back, the same eye; a pass's difference against its own "off". 2572 x 1447 = a 4K
                // screen at 67 %. In the editor the frame is asked for and waited out, so "sent" is the main and render threads' part, "card" the wait.
                void Price(string id, string h, Vector3 eye, Quaternion rot, float fov, int passes)
                {
                    const int Frames = 20, Settle = 4; var ways = Env("PRICEWAYS", "off,on,noprof,off2").Split(','); var size = Env("PRICESIZE", "2572x1447").Split('x');
                    var rt = new RenderTexture(int.Parse(size[0], I), int.Parse(size[1], I), 32, RenderTextureFormat.ARGB32); rt.Create(); var px = new Texture2D(1, 1, TextureFormat.RGBA32, false); var w = new System.Diagnostics.Stopwatch();
                    var card = ways.Select(_ => new List<double>()).ToArray(); var sent = ways.Select(_ => new List<double>()).ToArray(); var whole = ways.Select(_ => new List<double>()).ToArray(); double Mid(List<double> l) { var s = l.OrderBy(v => v).ToList(); return s[s.Count / 2]; }
                    try
                    {
                        for (int pass = 0; pass < passes; pass++) for (int o = 0; o < ways.Length; o++)
                        {
                            int k = pass % 2 == 0 ? o : ways.Length - 1 - o; Eye(eye, rot, fov, ways[k]); var a = new List<double>(); var b = new List<double>(); var c = new List<double>();
                            for (int i = -Settle; i < Frames; i++)
                            {
                                w.Restart(); var q = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = rt }; UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, q); double s = w.Elapsed.TotalMilliseconds;
                                var act = RenderTexture.active; RenderTexture.active = rt; px.ReadPixels(new Rect(rt.width / 2, rt.height / 2, 1, 1), 0, 0); RenderTexture.active = act; w.Stop();
                                if (i >= 0) { b.Add(s); a.Add(w.Elapsed.TotalMilliseconds - s); c.Add(w.Elapsed.TotalMilliseconds); }
                            }
                            card[k].Add(Mid(a)); sent[k].Add(Mid(b)); whole[k].Add(Mid(c));
                        }
                        for (int k = 0; k < ways.Length; k++)
                        {
                            string Diff(List<double>[] m) { var d = m[k].Select((v, n) => v - m[0][n]).OrderBy(v => v).ToList(); return string.Format(I, "{0:+0.00;-0.00} ({1:+0.00;-0.00} to {2:+0.00;-0.00})", d[d.Count / 2], d[0], d[d.Count - 1]); }
                            log.Append(string.Format(I, "PRICE {0} {1} {2}: whole {6:0.00} ms, card {3:0.00} ms, sent {4:0.00} ms{5}\n", id, h, ways[k], Mid(card[k]), Mid(sent[k]), k == 0 ? $"   [{passes} passes of {Frames} frames]" : $"   against off, middle (least to most of the passes): whole {Diff(whole)}, card {Diff(card)}, sent {Diff(sent)}", Mid(whole[k])));
                            log.Append($"  PASSES {id} {h} {ways[k]}: whole {string.Join(" ", whole[k].Select(v => v.ToString("0.00", I)))} | card {string.Join(" ", card[k].Select(v => v.ToString("0.00", I)))} | sent {string.Join(" ", sent[k].Select(v => v.ToString("0.00", I)))}\n");
                        }
                        Eye(eye, rot, fov, "on"); var arrays = new[] { "_UptownColour", "_UptownNormal", "_UptownSurface", "_UptownMass" }.Select(Shader.GetGlobalTexture).Where(x => x != null).ToArray();
                        var meshes = world.GetComponentsInChildren<UptownProfiles>().Select(x => x.GetComponent<MeshFilter>().sharedMesh).Where(m => m != null).ToArray();
                        log.Append(string.Format(I, "MEMORY {0} {1}: the wall arrays {2:0.0} MB, near profiles {3:0.0} MB in {4} tiles, dearest tile {5:0.0} ms\n", id, h, arrays.Sum(x => UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(x)) / 1048576.0,
                            meshes.Sum(x => UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(x)) / 1048576.0, meshes.Length, UptownProfiles.WorstMs)); Save();
                    }
                    finally { rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(px); }
                }
                int price = int.Parse(Env("PRICE", "0"), I);

                GameObject rig = null;
                var hours = Env("HOURS", "noon,dusk,night,nightrain").Split(','); var states = Env("STATES", "off,on").Split(','); var cost = Env("COST", "").Split(',');
                if (Env("SPOTS", "") != "") foreach (var line in File.ReadAllLines(Env("SPOTS", "")))
                {
                    var s = line.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries); if (s.Length < 9 || s[0].StartsWith("#")) continue; float F(int k) => float.Parse(s[k], I);
                    if (!OnRoad(s[3], double.Parse(s[1], I), double.Parse(s[2], I), F(4), out var q, out var t)) { Say($"{s[0]}: no {s[3]} there"); continue; }
                    q += new Vector2(t.y, -t.x) * F(7); At("noon"); Ring4(new Vector3(q.x, 0f, q.y)); if (!Ground(q, s[0].Contains("deck"), out float y)) { Say(s[0] + ": no ground under it"); continue; }
                    var eye = new Vector3(q.x, y + F(8), q.y); var g = s.Length > 11 ? new Vector2(Mathf.Sin(F(11) * Mathf.Deg2Rad), Mathf.Cos(F(11) * Mathf.Deg2Rad)) : t;
                    var rot = Quaternion.LookRotation(new Vector3(g.x, F(5), g.y));   // (column 12: a bearing to look along, not the road's)
                    Say(string.Format(I, "{0}: eye ({1:0.0}, {2:0.0}, {3:0.0}), {4:0} m from Uptown's middle", s[0], eye.x, eye.y, eye.z, (q - new Vector2(-2400f, 4650f)).magnitude));
                    Say("  street lamps within 30, 60, 120, 240 m: " + string.Join(", ", new[] { 30f, 60f, 120f, 240f }.Select(r => StreetLights.CountWithin(eye, r, StreetLights.Kind.Street))));
                    {
                        var see = Matrix4x4.Perspective(F(6), W0 / H0, 0.1f, cam.farClipPlane) * Matrix4x4.Scale(new Vector3(1f, 1f, -1f)) * Matrix4x4.TRS(eye, rot, Vector3.one).inverse; var planes = GeometryUtility.CalculateFrustumPlanes(see);
                        var part = world.GetComponentsInChildren<CitySteelPart>().Where(x => x.steel).Select(x => x.GetComponent<MeshRenderer>()).ToList(); int all = world.GetComponentsInChildren<CitySteelPart>().Length;
                        Say(string.Format(I, "  tiles with steel of their own draw: {0} of {1} that have structure, {2} of them in view; the main thread's longest {3:0.00} ms", part.Count, all, part.Count(x => GeometryUtility.TestPlanesAABB(planes, x.bounds)), CitySteel.WorstMs));
                    }
                    if (layers) { Say(WallLayers(world.transform, eye, rot, F(6), W0 / H0)); continue; }
                    foreach (int side in new[] { -1, 1 }) if (Physics.Raycast(eye, rot * Vector3.right * side, out var wall, 6f)) Say(string.Format(I, "  {0} of the eye: {1} {2:0.0} m off, at ({3:0.0}, {4:0.0}, {5:0.0})", side < 0 ? "left" : "right", wall.collider.name, wall.distance, wall.point.x, wall.point.y, wall.point.z));
                    if (rig != null) Object.DestroyImmediate(rig); rig = null;
                    if (s[0].EndsWith("car"))   // (the driver's own headlights: a car round the eye, its shell not drawn)
                    {
                        var def = CarModelLibrary.Load(CarModelLibrary.Models[0].key); rig = new GameObject("u4 car") { hideFlags = HideFlags.DontSave };
                        rig.transform.SetPositionAndRotation(new Vector3(q.x, y, q.y) + Quaternion.LookRotation(new Vector3(t.x, 0f, t.y)) * new Vector3(0.35f, 0f, 0.25f), Quaternion.LookRotation(new Vector3(t.x, 0f, t.y)));
                        OnFoot.CarShell.Spawn(rig.transform, def, 0, out _, solid: false); var lights = rig.AddComponent<CarLights>(); lights.shellDef = def; lights.shellZ = -def.colliderCenter.z;
                        lights.PreviewBuild(lit: true, brake: false); foreach (var r in rig.GetComponentsInChildren<Renderer>()) r.enabled = false;
                    }
                    for (int turn = 0; warm && turn < 2; turn++)   // (first all asked for, compiled several at once behind stand-ins; then drawn again, waiting for each)
                    {
                        ShaderUtil.allowAsyncCompilation = turn == 0;
                        foreach (var h in s.Length > 9 ? s[9].Split(',') : hours)
                        {
                            At(h); foreach (var state in s.Length > 10 ? s[10].Split(',') : states) { Eye(eye, rot, F(6), state); if (h.EndsWith("rain")) WeatherFx.Preview(Weather.Rain, cam, 2.5f); HmPcShot(cam, "u4_warm", eye, rot, log); Save(); }
                        }
                        Say($"  warm round {turn} done");
                    }
                    if (warm) continue;
                    if (price > 0) { foreach (var h in s.Length > 9 ? s[9].Split(',') : hours) { At(h); foreach (var state in new[] { "off", "on" }) { Eye(eye, rot, F(6), state); HmPcShot(cam, $"u4_{s[0]}_{h}_{state}_{tag}", eye, rot, log); } Price(s[0], h, eye, rot, F(6), price); } continue; }
                    foreach (var h in s.Length > 9 ? s[9].Split(',') : hours)
                    {
                        At(h);
                        foreach (var state in s.Length > 10 ? s[10].Split(',') : states)
                        {
                            Eye(eye, rot, F(6), state); if (h.EndsWith("rain")) WeatherFx.Preview(Weather.Rain, cam, 2.5f);
                            HmPcShot(cam, $"u4_{s[0]}_{h}_{state}_{tag}", eye, rot, log);
                            var near = world.GetComponentsInChildren<UptownProfiles>().Select(x => x.GetComponent<MeshFilter>()).ToList();   // (FindObjectsByType leaves DontSave out)
                            log.Append(string.Format(I, "    air {0} {1:0.00}, near profiles {2} ({3} triangles, dearest tile {4:0.0} ms)\n", CharlotteAir.On ? "on" : "off", CharlotteAir.Weight, near.Count, near.Sum(f => f.sharedMesh != null ? (int)f.sharedMesh.GetIndexCount(0) / 3 : 0), UptownProfiles.WorstMs)); Save();
                        }
                        if (cost.Contains(s[0])) { Eye(eye, rot, F(6), "on"); log.Append(UpCost(cam, $"{s[0]} {h}, trees in", Path.Combine(dir, $"cost4_{s[0]}_{h}_{tag}_"))); Save(); }
                    }
                    CharlotteAir.Wanted = false; UptownProfiles.Wanted = true;
                }

                if (Env("DRIVE", "") != "")
                {
                    var d = Env("DRIVE", "").Split(';'); float metres = float.Parse(d[4], I), step = float.Parse(d[5], I);
                    if (!OnRoad(d[0], double.Parse(d[1], I), double.Parse(d[2], I), float.Parse(d[3], I), out var q, out var t)) throw new System.Exception("no " + d[0]);
                    At("noon"); int bad = 0, steps = 0, swaps = 0; var was = new Dictionary<int, int>(); world.DropAll(); stood = new Vector2Int(int.MinValue, 0);
                    // out and back on a straight line: the tiles within the ring stand, one that leaves it goes, as streaming does
                    foreach (int way in new[] { 1, -1 })
                        for (float m = 0f; m <= metres; m += step)
                        {
                            var p = q + t * (way > 0 ? m : metres - m); var at = new Vector3(p.x, 230f, p.y); int cx = Mathf.FloorToInt(p.x / CityMeshes.TileSize), cz = Mathf.FloorToInt(p.y / CityMeshes.TileSize);
                            for (int z = cz - Ring; z <= cz + Ring; z++) for (int x = cx - Ring; x <= cx + Ring; x++) if (world.EnsureTile(x, z)) world.Skyline.LiveVersion++;
                            Free(); cam.transform.SetPositionAndRotation(at, Quaternion.LookRotation(new Vector3(t.x * way, 0f, t.y * way))); world.RefreshSkyline(cam); UpLook(); steps++;
                            foreach (var c in UptownFarProfiles.Census(cam))
                            {
                                int now = (c.near ? 1 : 0) + (c.far ? 2 : 0); if (was.TryGetValue(c.tower, out int w) && w != now) swaps++; was[c.tower] = now;
                                // inside the line the tile's own walls are drawn, outside it the far copy; both parts may stand at once where the shader cuts them against each other
                                if (now == 0 || c.inside && !c.near || c.inside && c.far && c.near) { bad++; if (bad <= 40) Say(string.Format(I, "  way {0} at {1:0} m: tower {2}, {3:0} m off, inside {4}, near {5}, far {6}", way, m, c.tower, c.metres, c.inside, c.near, c.far)); }
                            }
                        }
                    Say($"DRIVE {steps} steps of {step} m, {was.Count} towers and parts, {swaps} changes of hands, {bad} times twice or not at all");
                }
                Say("UPTOWN4 OK");
            }
            catch (System.OperationCanceledException ex) { log.Append(ex.Message + "\n"); code = 7; }
            catch (System.Exception ex) { log.Append("UPTOWN4 FAILED " + ex + "\n"); Debug.LogException(ex); code = 1; }
            finally { RaceHandoff.WeatherOverride = -1; CharlotteAir.Wanted = false; UptownProfiles.Wanted = true; Shader.SetGlobalFloat("_UptownFillK", 0f); stood = new Vector2Int(int.MinValue, 0); Save(); Debug.Log("[Uptown4]\n" + log); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
        static Vector2Int stood = new Vector2Int(int.MinValue, 0);
    }
}
