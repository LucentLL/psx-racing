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
        /// <summary>THE NINE TOWERS TWICE, as their tile draws them and as the far skyline does: every triangle with what the shader reads at its corners
        /// (place, normal, tint, uv, wall), for a comparison without a graphics card (CITYSIM or -nographics; farnear.py). PSX_UP_TILES = tiles,
        /// PSX_UP_PICK = other buildings too, by number. PSX_UP_OUT = a file, little-endian: tower, copy (0 tile, 1 far), slot, count, then 3 x 14 numbers a triangle; -1 at the end. Beside it .txt: the towers.</summary>
        public static void RunUptownFarNear()
        {
            var I = CultureInfo.InvariantCulture; const System.Reflection.BindingFlags NP = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;
            string at = System.Environment.GetEnvironmentVariable("PSX_UP_TILES"), to = System.Environment.GetEnvironmentVariable("PSX_UP_OUT"); if (System.Environment.GetEnvironmentVariable("PSX_UP_SIM") == "1") typeof(CityPropKit).GetField("BldgAssume")?.SetValue(null, true);
            var map = CityMap.Get(); CityMeshes.HouseMixPrime(map); var trims = CityMeshes.NodeTrims(map); CityBuildings.Precompute(map); var said = new StringBuilder();   // (Precompute: the low-rise heights and classes, as the game has them before its skyline)
            // the far skyline's own choice and mesh
            var made = System.Activator.CreateInstance(typeof(CitySkyline).GetNestedType("Made", NP), map, trims); var elems = (List<int>)made.GetType().GetField("elems", NP).GetValue(made); var sky = CityMeshes.BuildSkyline(map, trims, elems);
            using (var w = new BinaryWriter(File.Create(to)))
            {
                void Put(int tower, int copy, int slot, Mesh m, Vector3 off, IList<int> tri, List<Vector4> fac)
                {
                    if (tri.Count == 0) return; var v = m.vertices; var nn = m.normals; var c = m.colors32; var uv = m.uv; w.Write(tower); w.Write(copy); w.Write(slot); w.Write(tri.Count / 3);
                    foreach (int k in tri)
                    {
                        var p = v[k] + off; var n = nn.Length == v.Length ? nn[k] : Vector3.zero; var q = c.Length == v.Length ? c[k] : new Color32(128, 128, 128, 0); var u = uv.Length == v.Length ? uv[k] : Vector2.zero; var g = fac.Count == v.Length ? fac[k] : Vector4.zero;
                        foreach (float x in new[] { p.x, p.y, p.z, n.x, n.y, n.z, q.r * 65536f + q.g * 256f + q.b, q.a, u.x, u.y, g.x, g.y, g.z, g.w }) w.Write(x);
                    }
                }
                var facS = new List<Vector4>(); sky.mesh.GetUVs(1, facS);
                var picks = (System.Environment.GetEnvironmentVariable("PSX_UP_PICK") ?? "").Split(',').Where(x => x.Length > 0).Select(int.Parse).ToArray();   // (other buildings by their number on the map: "towers" 101, 102 ..)
                for (int m0 = 1; m0 <= UptownFacades.Towers + picks.Length; m0++)
                {
                    bool pick = m0 > UptownFacades.Towers; int n = pick ? 100 + m0 - UptownFacades.Towers : m0;
                    int host = pick ? picks[n - 101] : System.Array.FindIndex(map.footprints, x => !(x.part && x.outline >= 0) && UptownFacades.Tower(x) == n); if (host < 0) { said.Append($"tower {n}: not on the map\n"); continue; }
                    var f = map.footprints[host]; var own = new HashSet<int> { host }; for (int i = 0; i < map.footprints.Length; i++) if (map.footprints[i].part && map.footprints[i].outline == host) own.Add(i);
                    float foot = CityElevation.GroundY(map, f.centre.x, f.centre.y); var far = new int[sky.slots.Length]; int farElems = 0;
                    for (int s = 0; s < sky.slots.Length; s++)
                    {
                        var tri = new List<int>(); for (int e = 0; e < elems.Count; e++) if (own.Contains(elems[e])) { if (s == 0) farElems++; for (int k = 0; k < sky.ranges[s][e * 2 + 1]; k++) tri.Add(sky.indices[s][sky.ranges[s][e * 2] + k]); }
                        Put(n, 1, (int)sky.slots[s], sky.mesh, Vector3.zero, tri, facS); far[s] = tri.Count / 3;
                    }
                    // its tile, and the tiles it reaches into: its own number, and what has none within four meters of its walls
                    bool At(Vector3 p) { foreach (int i in own) { var q = map.footprints[i].pts; bool inside = false; var P = new Vector2(p.x, p.z); for (int a = 0, b = q.Length - 1; a < q.Length; b = a++) { if ((q[a].y > P.y) != (q[b].y > P.y) && P.x < (q[b].x - q[a].x) * (P.y - q[a].y) / (q[b].y - q[a].y) + q[a].x) inside = !inside; var d = q[a] - q[b]; float t = Mathf.Clamp01(Vector2.Dot(P - q[b], d) / Mathf.Max(d.sqrMagnitude, 1e-6f)); if ((P - q[b] - d * t).sqrMagnitude < 16f) return true; } if (inside) return true; } return false; }
                    int near = 0; int tx = Mathf.FloorToInt(f.centre.x / CityMeshes.TileSize), tz = Mathf.FloorToInt(f.centre.y / CityMeshes.TileSize);
                    for (int z = tz - 1; z <= tz + 1; z++) for (int x = tx - 1; x <= tx + 1; x++)
                        {
                            if (!File.Exists(CityTileCache.PathOf(at, x, z))) continue; var d = CityTileCache.Read(at, x, z, false); if (d == null || d.error != null) throw new System.Exception($"tile {x},{z}: {d?.error}"); var tm = CityTileCache.Apply(d); var m = tm.buildings; if (m == null) continue;
                            var v = m.vertices; var fac = new List<Vector4>(); m.GetUVs(1, fac); bool has = fac.Count == v.Length;
                            for (int s = 0; s < m.subMeshCount; s++)
                            {
                                var all = m.GetTriangles(s); var tri = new List<int>();
                                for (int i = 0; i + 2 < all.Length; i += 3)
                                {
                                    var g = has ? fac[all[i]] : Vector4.zero; bool wall = has && tm.buildingSlots[s] == CityMeshes.Slot.FacadeGlass && g.z > -3900f && g.w >= 4095f;
                                    if (wall && !pick ? Mathf.FloorToInt((g.w + 0.5f) / 4096f) != n : !At((v[all[i]] + v[all[i + 1]] + v[all[i + 2]]) / 3f + tm.origin)) continue; tri.Add(all[i]); tri.Add(all[i + 1]); tri.Add(all[i + 2]);
                                }
                                Put(n, 0, (int)tm.buildingSlots[s], m, tm.origin, tri, fac); near += tri.Count / 3;
                            }
                        }
                    said.Append(string.Format(I, "tower {0} at {1:0.00} {2:0.00} ground {3:0.00} height {4:0.00} parts {5} landmark {6} style {7}: tile {8} triangles, far copy {9} of {10} pieces, {11}\n", n, f.centre.x, f.centre.y, foot, f.h, own.Count - 1, f.landmark, f.style, near, string.Join(" + ", far), farElems, string.Join(" ", f.pts.Select(p => string.Format(I, "{0:0.0},{1:0.0}", p.x, p.y)))));
                }
                w.Write(-1);
            }
            // THE WHOLE SKYLINE: which buildings wear another wall far away than near (the lower buildings' far copies go through the tiles' own choice, so they are the
            // measure), and which parts of a tower nobody draws far away (under 45 m: not the skyline, and not the lower buildings either)
            var census = new StringBuilder(); var sv = sky.mesh.vertices; var sc = sky.mesh.colors32; var po = new CityMeshes.ProxyOut(); int fs0 = System.Array.IndexOf(sky.slots, CityMeshes.Slot.FacadeGlass), looked = 0; var inSky = new HashSet<int>(elems); var partOf = new HashSet<int>(elems.Where(q => map.footprints[q].part).Select(q => map.footprints[q].outline));
            (int col, Color32 c, float m2) Most(Dictionary<Color32, float> by) { if (by.Count == 0) return (-1, default, 0f); var b = by.OrderByDescending(q => q.Value).First(); return ((b.Key.a >> 5) + 8 * (b.Key.r & 1), b.Key, by.Values.Sum()); }
            for (int e = 0; e < elems.Count; e++)
            {
                float foot = CityElevation.GroundY(map, map.footprints[elems[e]].centre.x, map.footprints[elems[e]].centre.y);   // (the skirts under the ground do not count)
                var a = new Dictionary<Color32, float>(); var b = new Dictionary<Color32, float>(); void Add(Dictionary<Color32, float> by, Color32 c, Vector3 p, Vector3 q, Vector3 r) { by.TryGetValue(c, out float was); float hi = Mathf.Max(p.y, q.y, r.y), lo = Mathf.Min(p.y, q.y, r.y); by[c] = was + Vector3.Cross(q - p, r - p).magnitude * 0.5f * Mathf.Clamp01((hi - foot) / Mathf.Max(hi - lo, 0.01f)); }
                for (int k = sky.ranges[fs0][e * 2], n = k + sky.ranges[fs0][e * 2 + 1]; k < n; k += 3) { int i = sky.indices[fs0][k]; Add(a, sc[i], sv[i], sv[sky.indices[fs0][k + 1]], sv[sky.indices[fs0][k + 2]]); }
                po.Clear(); CityMeshes.EmitProxy(map, trims, elems[e], po, Vector2.zero); var t = po.t[(int)CityMeshes.Slot.FacadeGlass]; if (t != null) for (int k = 0; k + 2 < t.Count; k += 3) Add(b, po.v[t[k]].col, po.v[t[k]].pos, po.v[t[k + 1]].pos, po.v[t[k + 2]].pos);
                var A = Most(a); var B = Most(b); if (A.col < 0 || B.col < 0) continue; looked++; var f = map.footprints[elems[e]]; float only = b.Where(q => !a.ContainsKey(q.Key)).Sum(q => q.Value) / Mathf.Max(b.Values.Sum(), 1f); if (only < 0.1f) continue;
                census.Append(string.Format(I, "look {0} at {1:0} {2:0} height {3:0} from_uptown {4:0} use {5} far {6}:{7},{8},{9} near {10}:{11},{12},{13} other {14:0.00}\n", elems[e], f.centre.x, f.centre.y, f.h, (f.centre - map.uptown).magnitude, f.use, A.col, A.c.r, A.c.g, A.c.b, B.col, B.c.r, B.c.g, B.c.b, only));
            }
            for (int i = 0; i < map.footprints.Length; i++)
            {
                var f = map.footprints[i]; if (!f.part || f.outline < 0 || inSky.Contains(i) || f.hidden || f.propKind != 0 || f.h < 12f) continue; var host = map.footprints[f.outline]; bool drawn = inSky.Contains(f.outline); if (!drawn && !partOf.Contains(f.outline)) continue;
                float area = 0f; for (int a = 0, b = f.pts.Length - 1; a < f.pts.Length; b = a++) area += f.pts[b].x * f.pts[a].y - f.pts[a].x * f.pts[b].y; census.Append(string.Format(I, "part {0} of {1} at {2:0} {3:0} from {4:0} to {5:0} plan {6:0} from_uptown {7:0} outline_drawn {8} outline_height {9:0}\n", i, f.outline, f.centre.x, f.centre.y, f.minH, f.h, Mathf.Abs(area) * 0.5f, (f.centre - map.uptown).magnitude, drawn, host.h));
            }
            census.Append(string.Format(I, "looked {0} of {1} pieces, the skyline's mesh {2} triangles\n", looked, elems.Count, sky.triangles)); File.WriteAllText(to + ".census.txt", census.ToString());
            File.WriteAllText(to + ".txt", said.ToString()); System.Console.WriteLine("[UptownFarNear]\n" + said); Debug.Log("[UptownFarNear]\n" + said);
        }

        /// <summary>UPTOWN IN THE WHOLE CITY (uptown-1224, for PC144): the map with its heights, the far copies (CitySkyline, CityProxies) and a
        /// bake's own tiles four out each way, as the PC game stands. Edit mode on the card, silent, no trees.
        ///   PSX_UP_TILES = the bake (only read)   PSX_UP_TAG   PSX_UP_JOBS = jobs one after the other, "kind@..;kind@..":
        ///   wait@go@                         stands still until the file PSX_UP_GO is there
        ///   cost@spots@hours@ways@sizes[@rounds]   what UpCost measures, at drive5 (Tryon), shops (Independence Boulevard) or fwy (I-77 beside Uptown)
        ///   arrive@views@hours               the drive toward Uptown where a tile takes a tower over from its far copy, night and day:
        ///     up_arrN_HOUR_STATE_WHAT_TAG    one place, one tower, drawn by its tile (WHAT = tile) and by its far copy (far). The difference is
        ///                                    what jumps in the drive. farold = the far copy before its cure. STATE on = the look, off = without it
        ///     up_arrN_HOUR_STATEfK_TAG       (STATEoldfK: with the far copies before their cure) ten frames a tenth of a second apart at 60 mph over that line; "late" = the tile stands up in frame 3
        ///                                    and fades in over half a second (night only)
        ///   mask@views@hours@metres@WxH@step  the lit windows' mask (nightmask-1225): a tower or block that far ahead, ten places step metres apart,
        ///     up_mskN_WxH_HOUR_STATE_hardK / _softK    the levels of the mask jump as before | mixed
        /// The log says where in the picture the tower stands (BOX). arrive.py reads both.</summary>
        public static void RunUptownWhole()
        {
            var I = CultureInfo.InvariantCulture; int code = 0; var log = new StringBuilder(); var clock = System.Diagnostics.Stopwatch.StartNew();
            string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable("PSX_UP_" + k); return string.IsNullOrEmpty(v) ? d : v; }
            string root = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots"), dir = Path.Combine(root, "uptown"), tag = Env("TAG", "w"), bake = Env("TILES", "");
            Directory.CreateDirectory(dir); Directory.CreateDirectory(Path.Combine(root, "bldg"));
            void Save() => File.WriteAllText(Path.Combine(dir, $"log_{tag}.txt"), log.ToString());
            void Say(string t) { log.Append($"{clock.Elapsed.TotalSeconds:0} s: {t}\n"); Save(); }
            void Free() { if (Env("HOLD", "") != "" && File.Exists(Env("HOLD", ""))) throw new System.OperationCanceledException("his game runs: this editor ends, the run goes on later"); }
            float wasFar = 0f;
            try
            {
                Free(); if (!File.Exists(Path.Combine(bake, "manifest.txt"))) throw new System.Exception("no bake at " + bake);
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/PSXRacing/Scenes/Charlotte.unity");
                var cam = GameObject.Find("PSXCamera").GetComponent<Camera>(); var player = GameObject.Find("RX-7 Player");
                foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude)) c.enabled = false;
                foreach (var r in player.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                foreach (var c in player.GetComponentsInChildren<Collider>(true)) c.enabled = false;
                foreach (var cv in Object.FindObjectsByType<CockpitView>(FindObjectsInactive.Exclude)) cv.PreviewShow(false);
                var output = Object.FindAnyObjectByType<PSXCameraOutput>(); if (output != null) output.height = TexShotHeight;
                TexturePrefs.Enhanced = true; hmTreesHidden = true;
                var world = Object.FindAnyObjectByType<CityWorld>(); var map = CityMap.Get(); var sun = NightLookShots.FindSun(); if (map == null) throw new System.Exception("no map");
                Say($"map with its heights, {map.footprints.Length} footprints");
                typeof(CityWorld).GetMethod("OnEnable", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(world, null);
                typeof(CityWorld).GetMethod("EnsureInit", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(world, null);   // (it waits for the first tile it builds itself)
                if (world.Skyline == null || world.Proxies == null || world.Far == null) throw new System.Exception("the far copies are not there");
                // the far skyline before its cure stands ready beside the new one (farcopies-1225; a branch without it has one skyline only)
                var skies = new[] { world.Skyline, null, null }; var cures = new[] { "SameWalls", "SameFlats" }.Select(x => typeof(CitySkyline).GetField(x)).Where(x => x != null).ToArray();
                if (cures.Length > 0)
                {
                    var matFor = typeof(CityWorld).GetMethod("MatFor", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    try
                    {
                        for (int k = 1; k <= cures.Length; k++)
                        {
                            for (int c = 0; c < cures.Length; c++) cures[c].SetValue(null, k == 2 && c == 0);
                            skies[k] = CitySkyline.Create(world.transform, map, CityWorld.SharedTrims, slot => (Material)matFor.Invoke(world, new object[] { slot })); skies[k].gameObject.SetActive(false);
                        }
                    }
                    finally { foreach (var x in cures) x.SetValue(null, true); }
                    Say("the far skyline, triangles: now " + skies[0].Triangles + ", before its cure " + skies[1].Triangles + (skies[2] != null ? ", towers cured only " + skies[2].Triangles : ""));
                }
                void Sky(int k)
                {
                    var s = skies[k] != null ? skies[k] : skies[0]; if (world.Skyline == s) return; typeof(CityWorld).GetProperty("Skyline").SetValue(world, s);
                    foreach (var o in skies) if (o != null) o.gameObject.SetActive(o == s); s.LiveVersion++; UpLook(); world.RefreshSkyline(cam);
                }
                upSky = Sky;
                CarLights.OccAsync = false; CarLights.ToolOccSnap = true; StreetLights.N4ToolEdit = true; wasFar = cam.farClipPlane;
                const int Ring = 4; cam.farClipPlane = Ring * CityMeshes.TileSize - 12f;   // (CityWorld.RingFarM with a bake)
                cam.aspect = float.Parse(System.Environment.GetEnvironmentVariable("PSX_HM_W") ?? "1916", I) / float.Parse(System.Environment.GetEnvironmentVariable("PSX_HM_H") ?? "1027", I);   // (as the picture: BOX asks it)
                CityPropKit.Prime(); UptownFacades.Look = true; UpLook();
                Say($"city up; tier {UptownFacades.Tier} on {SystemInfo.graphicsDeviceType} {SystemInfo.graphicsDeviceName}");
                if (UptownFacades.Tier != 2) throw new System.Exception("the HD wall arrays are not on (kit staged? PSX_HD=1?)");

                var up = new HashSet<Vector2Int>(); var files = Directory.GetFiles(bake, "t*_*.bin");
                var few = files.Length > 100 ? null : new HashSet<Vector2Int>(files.Select(x => Path.GetFileNameWithoutExtension(x).Substring(1).Split('_')).Select(q => new Vector2Int(int.Parse(q[0], I), int.Parse(q[1], I))));
                var fewAll = few;
                void Stand(Vector3 eye)
                {
                    int cx = Mathf.FloorToInt(eye.x / CityMeshes.TileSize), cz = Mathf.FloorToInt(eye.z / CityMeshes.TileSize); var want = new HashSet<Vector2Int>();
                    for (int z = cz - Ring; z <= cz + Ring; z++) for (int x = cx - Ring; x <= cx + Ring; x++) want.Add(new Vector2Int(x, z));
                    if (few != null) want = few;   // (a folder of a few tiles stands whole, once)
                    if (want.SetEquals(up)) return;
                    foreach (var t in up) CityTileFade.TileDown(t.x, t.y); world.DropFiles(); up.Clear(); int n = 0;
                    foreach (var t in want)
                    {
                        Free(); if (!File.Exists(CityTileCache.PathOf(bake, t.x, t.y))) continue;
                        var d = CityTileCache.Read(bake, t.x, t.y, false); if (d == null || d.error != null) throw new System.Exception($"tile {t.x},{t.y}: {(d == null ? "not there" : d.error)}");
                        world.StandFile(t.x, t.y, CityTileCache.Apply(d)); var go = world.transform.Find($"Tile_{t.x}_{t.y}").gameObject;
                        CityTileFade.MarkTile(go, CityTileFade.ModeObject, "Buildings"); CityTileFade.TileUp(t.x, t.y, false); n++;
                    }
                    up = want; Physics.SyncTransforms(); UpLook(); world.Skyline.LiveVersion++; Say($"{n} tiles stand round {cx},{cz}");
                }
                bool Ground(Vector2 q, out float y)
                {
                    y = 0f; var hits = Physics.RaycastAll(new Vector3(q.x, 700f, q.y), Vector3.down, 900f); if (hits.Length == 0) return false;
                    float low = hits.Min(h => h.point.y); y = hits.Where(h => h.point.y < low + 0.8f).Max(h => h.point.y); return true;
                }
                void At(int hour)
                {
                    Free(); RaceHandoff.CalendarDay = 0; RaceHandoff.WeatherOverride = (int)Weather.Clear; TimeOfDay.Apply(hour, sun);
                    var g = Object.FindAnyObjectByType<PSXGlobals>(); if (g != null) g.Apply();
                    NightGlow.PreviewAll(TimeOfDay.At(hour).lightsOn); PSXTexDecode.StampAll(); CarLights.PushGlobals(); CityDeckLook.Push(); UpLook();
                }
                void Eye(Vector3 eye, Quaternion rot, int hour, bool lamps)
                {
                    cam.fieldOfView = 62f; cam.transform.SetPositionAndRotation(eye, rot);
                    if (lamps && TimeOfDay.At(hour).lightsOn) StreetLights.N4PrepareNow(true, false);
                    StreetLights.Push(eye, rot * Vector3.forward); CarLights.PushGlobals(); world.RefreshSkyline(cam);
                }
                bool partsSeen = false;
                void Parts()   // (every far copy has the HD arrays as the tiles have: a picture where they have not shows a jump the game does not)
                {
                    if (partsSeen) return; partsSeen = true;
                    foreach (var m in Resources.FindObjectsOfTypeAll<Material>().Where(m => m.HasProperty("_FacadePartsOn") && m.name.StartsWith("CityFacadeGlass")))
                        Say($"PARTS {m.name}: HD arrays {m.GetFloat("_FacadeHDArr"):0}, keywords {string.Join(" ", m.shaderKeywords)}");
                }
                void Shot(string name, Vector3 eye, Quaternion rot) { HmPcShot(cam, $"up_{name}_{tag}", eye, rot, log); Save(); Parts(); }

                var from = LL(35.22235, -80.85016); var to = LL(35.22862, -80.84100);
                var spots = new Dictionary<string, (Vector2 at, string road, float hdg, float up)>
                {
                    ["drive5"] = (Vector2.Lerp(from, to, 0.015f + 0.97f * 5f / 8f), "Tryon", 50f, 0.09f),
                    ["shops"] = (LL(35.16804, -80.74309), "Independence", 334f, 0.02f),
                    ["fwy"] = (LL(35.22700, -80.86208), "I-77", 46f, 0.05f),
                };
                foreach (var job in Env("JOBS", "").Split(';').Where(j => j.Length > 0).Select(j => j.Split('@')))
                {
                    Say("JOB " + string.Join("@", job)); var hours = job[2].Split(',');
                    if (job[0] == "wait")   // everything stands and nothing is drawn until the file is there (a measurement needs a quiet machine; the map takes minutes to load)
                    {
                        string go = Env("GO", ""); Say("READY, waiting for " + go); while (!File.Exists(go)) { Free(); System.Threading.Thread.Sleep(1000); }
                        Say("go");
                    }
                    else if (job[0] == "cost")
                    {
                        few = fewAll; if (job.Length > 5) System.Environment.SetEnvironmentVariable("PSX_UP_ROUNDS", job[5]);
                        System.Environment.SetEnvironmentVariable("PSX_UP_COSTWAYS", job[3]); System.Environment.SetEnvironmentVariable("PSX_UP_COSTSIZE", job[4]);
                        foreach (var id in job[1].Split(','))
                        {
                            var s = spots[id]; if (!Snap(map, s.at, s.road, out var e, out float arc, out bool named) || !named) { Say($"{id}: no {s.road}"); continue; }
                            var t = e.TangentAt(arc).normalized; if (t.x * Mathf.Sin(s.hdg * Mathf.Deg2Rad) + t.y * Mathf.Cos(s.hdg * Mathf.Deg2Rad) < 0f) t = -t; var q = e.PointAt(arc) + new Vector2(t.y, -t.x) * 4f;
                            Stand(new Vector3(q.x, 0f, q.y)); if (!Ground(q, out float y)) { Say(id + ": no ground under it"); continue; }
                            var eye = new Vector3(q.x, y + 1.25f, q.y); var rot = Quaternion.LookRotation(new Vector3(t.x, s.up, t.y));
                            foreach (var h in hours)
                            {
                                UptownFacades.Look = true; At(HourOf(h)); Eye(eye, rot, HourOf(h), true); Shot($"{id}_{h}_whole", eye, rot);
                                string cost = UpCost(cam, $"{id} {h}, the whole city, no trees", Path.Combine(dir, $"cost_{id}_{h}_{tag}_")); System.Threading.Thread.Sleep(7000); Free();
                                log.Append(cost); Save();
                            }
                        }
                        UptownFacades.Look = true; UpLook();
                    }
                    else if (job[0] == "arrive" || job[0] == "mask")
                    {
                        // the line where a tile's walls give way to the far copy, as PSX/Lit has it
                        At(TimeOfDay.Night); cam.transform.position = new Vector3(from.x, 250f, from.y); world.RefreshSkyline(cam); float line = Mathf.Min(Shader.GetGlobalFloat("_PSXFogNear"), cam.farClipPlane * 0.997f - 30f);
                        Say($"a tile hands its walls over {line:0} m from the eye");
                        bool mask = job[0] == "mask"; float ahead = mask ? float.Parse(job[3], I) : line + 10f; string size = mask ? job[4] : "";
                        if (mask) { var wh = size.Split('x'); System.Environment.SetEnvironmentVariable("PSX_HM_W", wh[0]); System.Environment.SetEnvironmentVariable("PSX_HM_H", wh[1]); cam.aspect = float.Parse(wh[0], I) / float.Parse(wh[1], I); }
                        if (Env("BOX", "") != "")   // PSX_UP_BOX=x0,z0,x1,z1: these tiles of the bake stand once and for all places
                        {
                            var q = Env("BOX", "").Split(',').Select(k => int.Parse(k, I)).ToArray(); few = new HashSet<Vector2Int>();
                            for (int z = q[1]; z <= q[3]; z++) for (int x = q[0]; x <= q[2]; x++) if (File.Exists(CityTileCache.PathOf(bake, x, z))) few.Add(new Vector2Int(x, z));
                        }
                        bool There(Vector2 p) { int x = Mathf.FloorToInt(p.x / CityMeshes.TileSize), z = Mathf.FloorToInt(p.y / CityMeshes.TileSize); return few != null ? few.Contains(new Vector2Int(x, z)) : File.Exists(CityTileCache.PathOf(bake, x, z)); }
                        var tried = new List<(float cos, CityMap.Footprint f, int tower, Vector2 p, Vector2 t, string road)>();
                        var blocks = Env("BLOCKS", "").Split(new[] { ',' }, System.StringSplitOptions.RemoveEmptyEntries).Select(q => map.footprints[int.Parse(q, I)]).ToList();   // PSX_UP_BLOCKS = lower buildings by number, 101, 102 ..: the first two of them with a view
                        foreach (var f in map.footprints)
                        {
                            int block = blocks.IndexOf(f), n = block >= 0 ? 101 + block : f.part && f.outline >= 0 ? 0 : UptownFacades.Tower(f); if (n == 0) continue;
                            foreach (var e in map.edges)
                            {
                                if (string.IsNullOrEmpty(e.name) || e.link || e.tunnel) continue;
                                for (float a = 5f; a < e.length; a += 8f)
                                {
                                    var p = e.PointAt(a); float d = (f.centre - p).magnitude; if (d < ahead || d > ahead + 10f) continue;
                                    var t = e.TangentAt(a).normalized; var dirTo = (f.centre - p) / d; if (Vector2.Dot(t, dirTo) < 0f) t = -t; float cos = Vector2.Dot(t, dirTo); if (cos > (block >= 0 ? 0.72f : 0.80f) && There(p) && There(f.centre)) tried.Add((cos, f, n, p, t, e.name));
                                }
                            }
                        }
                        Say($"{tried.Count} places on a road with a tower {ahead:0} to {ahead + 10f:0} m ahead"); int views = int.Parse(job[1], I), v = 0, looked = 0; var had = new HashSet<string>(); var hadTower = new HashSet<int>(); int blocksIn = 0; var per = new Dictionary<int, int>(); var asked = new HashSet<string>();
                        // how much of the tower is in sight from there: rays to seven heights and five places across it
                        float Seen(Vector3 eye, CityMap.Footprint f, float foot)
                        {
                            int n = 0; var to = new Vector3(f.centre.x - eye.x, 0f, f.centre.y - eye.z).normalized; var across = new Vector3(to.z, 0f, -to.x);
                            for (int i = 0; i < 7; i++) for (int k = -2; k <= 2; k++)
                                {
                                    var at = new Vector3(f.centre.x, foot + f.h * (0.35f + 0.1f * i), f.centre.y) + across * (k * 7f);
                                    if (!Physics.Raycast(eye, at - eye, out var hit, 1500f) || (new Vector2(hit.point.x, hit.point.z) - f.centre).magnitude < 70f) n++;
                                }
                            return n / 35f;
                        }
                        var good = new List<(float seen, float cos, CityMap.Footprint f, int tower, Vector2 q, Vector2 t, string road, Vector3 eye, Vector3 near, float foot)>();
                        var wish = Env("TOWERS", "").Split(new[] { ',' }, System.StringSplitOptions.RemoveEmptyEntries).Select(q => int.Parse(q, I)).ToList(); int Rank(int tower) { int k = wish.IndexOf(tower); return k >= 0 ? k : tower > 100 ? 50 : 99; }   // PSX_UP_TOWERS=8,5,1: these first
                        foreach (var x in tried.OrderBy(x => wish.Count == 0 || Rank(x.tower) < 99 ? 0 : x.tower > 100 ? 1 : 2).ThenByDescending(x => x.cos))
                        {
                            if (few == null && looked >= 12) break; if (few == null && !asked.Add(x.road + x.tower)) continue; per.TryGetValue(x.tower, out int tries); if (tries >= 150) continue; per[x.tower] = tries + 1; looked++;
                            var q = x.p + new Vector2(x.t.y, -x.t.x) * 3f; Stand(new Vector3(q.x, 0f, q.y)); if (!Ground(q, out float y) || !Ground(x.f.centre + (x.p - x.f.centre).normalized * 60f, out float foot)) continue;
                            var eye = new Vector3(q.x, y + 1.6f, q.y); var near = eye + new Vector3(x.t.x, 0f, x.t.y) * 85f; if (Ground(new Vector2(near.x, near.z), out float yn) && Mathf.Abs(yn - y) < 12f) near.y = yn + 1.6f;
                            if (Physics.Linecast(eye, near) || Physics.Raycast(near, Vector3.up, 60f) || Physics.Raycast(eye, Vector3.up, 60f)) continue;
                            float seen = Mathf.Min(Seen(eye, x.f, foot), Seen(near, x.f, foot)); if (seen > (x.tower > 100 ? 0.12f : 0.25f)) good.Add((seen, x.cos, x.f, x.tower, q, x.t, x.road, eye, near, foot));
                        }
                        Say($"{looked} places looked at, {good.Count} with a free road and a tower in sight");
                        foreach (var x in good.OrderBy(x => Rank(x.tower)).ThenByDescending(x => x.seen + 0.5f * x.cos))
                        {
                            if (v >= views) break; bool low = x.tower > 100; if (hadTower.Contains(x.tower) || (low ? blocksIn >= 2 : had.Contains(x.road))) continue; if (low) blocksIn++; Stand(new Vector3(x.q.x, 0f, x.q.y)); var q = x.q; var eye = x.eye; var near = x.near; float foot = x.foot;
                            had.Add(x.road); hadTower.Add(x.tower); v++; var go3 = new Vector3(x.t.x, 0f, x.t.y); var rot = Quaternion.LookRotation(new Vector3(x.t.x, 0.10f, x.t.y));
                            var tile = new Vector2Int(Mathf.FloorToInt(x.f.centre.x / CityMeshes.TileSize), Mathf.FloorToInt(x.f.centre.y / CityMeshes.TileSize)); var walls = world.transform.Find($"Tile_{tile.x}_{tile.y}/Buildings").GetComponent<Renderer>();
                            Say($"VIEW arr{v}: tower {x.tower} (tile {tile.x},{tile.y}) from {x.road}, {(x.f.centre - q).magnitude:0} m ahead at the first of the ten frames, {x.f.h:0} m high, {x.seen * 100f:0} % of it in sight, {Mathf.Acos(x.cos) * Mathf.Rad2Deg:0} degrees beside the road");
                            void Share(float s, bool own) { CityTileFade.Set(tile.x, tile.y, CityTileFade.R, s); CityTileFade.Set(tile.x, tile.y, CityTileFade.G, own ? s : 1f); CityTileFade.Tick(); world.Skyline.LiveVersion++; }
                            if (mask)
                            {
                                float step = float.Parse(job[5], I);
                                foreach (var h in hours) foreach (var state in new[] { "off", "on" })
                                    {
                                        int hour = HourOf(h); UptownFacades.Look = state == "on"; At(hour);
                                        for (int n = 0; n < 10; n++)
                                        {
                                            var at = eye + go3 * (step * n); if (Ground(new Vector2(at.x, at.z), out float ya) && Mathf.Abs(ya - at.y) < 8f) at.y = ya + 1.6f; Eye(at, rot, hour, n == 0);
                                            foreach (bool hard in new[] { true, false }) { Shader.SetGlobalFloat("_PSXMaskHard", hard ? 1f : 0f); Shot($"msk{v}_{size}_{h}_{state}_{(hard ? "hard" : "soft")}{n}", at, rot); }
                                        }
                                    }
                                Shader.SetGlobalFloat("_PSXMaskHard", 0f); continue;
                            }
                            foreach (var h in hours)
                            {
                                int hour = HourOf(h); bool night = TimeOfDay.At(hour).lightsOn;
                                foreach (var state in new[] { "on", "off" })
                                {
                                    Sky(0); UptownFacades.Look = state == "on"; At(hour);
                                    // one place, 70 m past the line: all of the tower is the tile's; then its tile's walls away, and the far copy stands there
                                    Eye(near, rot, hour, true); Shot($"arr{v}_{h}_{state}_tile", near, rot);
                                    float x0 = 1f, x1 = 0f, y0 = 1f, y1 = 0f; foreach (var c in x.f.pts) foreach (float hy in new[] { foot + Mathf.Min(10f, x.f.h * 0.2f), foot + x.f.h }) { var s = cam.WorldToViewportPoint(new Vector3(c.x, hy, c.y)); x0 = Mathf.Min(x0, s.x); x1 = Mathf.Max(x1, s.x); y0 = Mathf.Min(y0, s.y); y1 = Mathf.Max(y1, s.y); }
                                    if (state == "on") Say(string.Format(I, "BOX arr{0}_{1} {2:0.0000} {3:0.0000} {4:0.0000} {5:0.0000}", v, h, x0, 1f - y1, x1, 1f - y0));
                                    walls.enabled = false; Share(0f, false); world.RefreshSkyline(cam); Shot($"arr{v}_{h}_{state}_far", near, rot);
                                    if (skies[1] != null) { Sky(1); world.Skyline.LiveVersion++; world.RefreshSkyline(cam); Shot($"arr{v}_{h}_{state}_farold", near, rot); Sky(0); }
                                    walls.enabled = true; Share(1f, true); world.RefreshSkyline(cam);
                                    if (!night) continue;
                                    foreach (bool old in skies[1] != null ? new[] { false, true } : new[] { false })
                                    {
                                        if (state == "off" && !old && skies[1] != null) continue;   // (without the look: the game as it is)
                                        Sky(old ? 1 : 0); for (int n = 0; n < 10; n++) { var at = eye + go3 * (2.6822f * n); Eye(at, rot, hour, n == 0); Shot($"arr{v}_{h}_{state}{(old ? "old" : "")}f{n}", at, rot); }
                                    }
                                    Sky(0);
                                    if (state != "on" || low) continue;
                                    // ...and a tile that comes late: the far copy alone, the tile up in frame 3, whole half a second later
                                    for (int n = 0; n < 10; n++) { var at = near + go3 * (2.6822f * n); Share(Mathf.Clamp01((n - 3) * 0.2f), true); Eye(at, rot, hour, n == 0); Shot($"arr{v}_{h}_latef{n}", at, rot); }
                                    Share(1f, true);
                                }
                            }
                        }
                        if (v < views) Say($"only {v} of {views} views");
                        UptownFacades.Look = true; UpLook();
                    }
                    else throw new System.Exception("no such job: " + job[0]);
                }
                Say("UPTOWN OK");
            }
            catch (System.OperationCanceledException ex) { log.Append(ex.Message + "\n"); code = 7; }
            catch (System.Exception ex) { log.Append("UPTOWN FAILED " + ex + "\n"); Debug.LogException(ex); code = 1; }
            finally { upSky = null; RaceHandoff.WeatherOverride = -1; hmTreesHidden = false; Save(); Debug.Log("[Uptown]\n" + log); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
