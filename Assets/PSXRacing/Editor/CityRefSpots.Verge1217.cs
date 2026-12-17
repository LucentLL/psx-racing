using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// VERGE-1217 item 1, the eye: Uptown's kit lamps on a street whose only furniture they are, OLD (the old Lamps mesh
    /// kept whole: PSX_CITY_KITLAMP_STRIP=0, PC130) | NEW (the kit's posts cut out of it), noon and night, from the lane.
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunLamps1217
    /// Output: Screenshots/verge1217/lamps_*.jpg, log.txt
    /// </summary>
    public static partial class CityRefSpots
    {
        /// <summary>The round's one job: the city tree kit with his grass (PSX_V1217_KIT=0: the kit as it is), the grass
        /// OLD | NEW with its cost, the lamps OLD | NEW, the lawn OLD | NEW. Output: Screenshots/verge1217/*.jpg, log.txt</summary>
        public static void RunVerge1217()
        {
            var log = new StringBuilder("VERGE-1217 " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\n");
            string root = Directory.GetParent(Application.dataPath).FullName;
            Directory.CreateDirectory(Path.Combine(root, "Screenshots", "verge1217"));
            int code = 0;
            try
            {
                System.Environment.SetEnvironmentVariable("PSX_PC_CONTENT", "1");
                if (System.Environment.GetEnvironmentVariable("PSX_V1217_KIT") != "0" && PSXRacingBuilder.EnsureCityTreeKit(true) == null) throw new System.Exception("no city tree kit");
                Grass1217(log, root);
                Lamps1217(log, root);
            }
            catch (System.Exception ex) { log.Append("EXCEPTION " + ex + "\n"); Debug.LogException(ex); code = 1; }
            File.WriteAllText(Path.Combine(root, "Screenshots", "verge1217", "log.txt"), log.ToString());
            Debug.Log(log.ToString());
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>VERGE-1217 item 3: I-485 west from the lane (the PLANTS-1217 eye), REAL GRASS OLD (cards) | NEW (his models),
        /// noon summer and fall, the right verge close (24 deg) and from 6 m; the cost OLD, NEW, OLD.</summary>
        static void Grass1217(StringBuilder log, string root)
        {
            var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
            if (!PSXScreenshotTool.Open(def, out var cam, out var player)) throw new System.Exception("Charlotte did not open");
            var output = Object.FindFirstObjectByType<PSXCameraOutput>(); if (output != null) output.height = 1080;
            TexturePrefs.Enhanced = true;
            var world = Object.FindAnyObjectByType<CityWorld>(); var map = CityMap.Get();
            var sun = NightLookShots.FindSun();
            var dressing = Object.FindAnyObjectByType<SeasonDress>();
            CityMeshTrees.ModelsForCards = true;
            CityMeshTrees.RealVerge = false;
            var mt = CityMeshTrees.EnsureFor(world);
            if (mt == null) throw new System.Exception("CityMeshTrees did not start");
            log.Append($"grass: the kit holds his grass: {CityMeshTrees.RealVergeBuilt}\n");
            if (!WdSnapFreeway(map, LL(35.1650, -80.9720), out var e, out float s, out _)) throw new System.Exception("no freeway");
            var p0 = e.PointAt(s); var t2 = e.TangentAt(s);
            var fwd = new Vector3(t2.x, 0f, t2.y).normalized; var right = Vector3.Cross(Vector3.up, fwd);
            var eye = new Vector3(p0.x, e.YAt(s), p0.y) + Vector3.up * 1.15f + right * Mathf.Max(0f, e.width * 0.5f - 4.5f);
            var car = player != null ? player.GetComponent<CarController>() : null;
            if (car != null) car.TeleportTo(eye - fwd * 3f - Vector3.up * 0.8f, Quaternion.LookRotation(fwd));
            world.EnsureRing(eye, 3); mt.Flush();
            world.EnsureRing(eye + fwd * 900f, 1); mt.Flush();
            // the eyes: the lane, the right verge close, and 6 m off the nearest strip's plant
            var lane = Quaternion.LookRotation(Quaternion.AngleAxis(14f, Vector3.up) * fwd + Vector3.up * 0.05f);
            var zoom = Quaternion.LookRotation(Quaternion.AngleAxis(24f, Vector3.up) * fwd + Vector3.up * 0.0f);
            int season = (int)Season.Summer;
            void Look(Vector3 at, Quaternion r, float fov)
            {
                RaceHandoff.CalendarDay = 0; TimeOfDay.Apply(TimeOfDay.Noon, sun);
                var globals = Object.FindAnyObjectByType<PSXGlobals>(); if (globals != null) globals.Apply();
                NightGlow.PreviewAll(false);
                SetDress(dressing, world, season);
                mt.Flush();
                cam.fieldOfView = fov;
                cam.transform.SetPositionAndRotation(at, r);
                SunShadows.RenderFor(cam);
                MeshForest.MeshTreesOn = true; mt.Forest.DrawNow(cam);
            }
            float fov0 = cam.fieldOfView;
            Vector3 nearEye = eye; Quaternion nearRot = lane; bool nearSet = false;
            foreach (string mode in new[] { "old", "new", "old2" })
            {
                bool now = mode == "new";
                if (CityMeshTrees.RealVerge != now) { CityMeshTrees.RealVerge = now; mt.Flush(); }
                season = (int)Season.Summer;
                Look(eye, lane, fov0);
                int grass = 0; MeshForest.PoolPlant best = default; float bd = 1e9f;
                foreach (long key in mt.FittedKeys)
                {
                    var pl = mt.PlantsOf(key); if (pl == null) continue;
                    foreach (var p in pl)
                    {
                        if (!mt.Kit.names[p.variant].StartsWith("RP_")) continue;
                        grass++;
                        if (!mt.Kit.names[p.variant].StartsWith("RP_TallVerge")) continue;
                        var d = p.pos - eye; float dd = d.sqrMagnitude;
                        if (Vector3.Dot(d, right) > 0f && Vector3.Dot(d, fwd) > 10f && dd < bd) { bd = dd; best = p; }
                    }
                }
                log.Append($"  grass {mode}: {mt.LiveTiles} tiles, {mt.LivePlants()} plants of which {grass} his grass; pool {mt.Forest.PoolUsed} of {mt.Forest.PoolSlots} slots; growths {CityMeshTrees.PoolGrowths}\n");
                Cost(cam, mt, "I-485 grass " + mode, eye, lane, log);
                if (mode == "old2") continue;
                if (now && bd < 1e8f && !nearSet)
                {
                    // 6 m off the nearest tall verge on the right, from the road side, looking at it
                    var away = Vector3.ProjectOnPlane(eye - best.pos, Vector3.up).normalized;
                    nearEye = best.pos + away * 6f; nearEye.y = best.pos.y + 1.3f;
                    nearRot = Quaternion.LookRotation(best.pos + Vector3.up * 0.5f - nearEye);
                    nearSet = true;
                    log.Append($"  grass near: tall verge at {Mathf.Sqrt(bd):0} m from the eye\n");
                }
                foreach (var (nm, at, r, fov, fall) in new[] { ("lane", eye, lane, fov0, false), ("lane_fall", eye, lane, fov0, true), ("right24", eye, zoom, 24f, false) })
                {
                    season = fall ? (int)Season.Fall : (int)Season.Summer;
                    Look(at, r, fov);
                    string fn = $"verge1217/grass_{nm}_{(now ? "new" : "old")}";
                    PSXScreenshotTool.ShotAs(cam, fn, at, r);
                    ToJpg(Path.Combine(root, "Screenshots", fn + ".png"));
                }
                cam.fieldOfView = fov0;
            }
            // the near eye in both modes (found in NEW)
            if (nearSet)
                foreach (string mode in new[] { "old", "new" })
                {
                    bool now = mode == "new";
                    if (CityMeshTrees.RealVerge != now) { CityMeshTrees.RealVerge = now; mt.Flush(); }
                    season = (int)Season.Summer;
                    Look(nearEye, nearRot, 55f);
                    string fn = $"verge1217/grass_near6m_{mode}";
                    PSXScreenshotTool.ShotAs(cam, fn, nearEye, nearRot);
                    ToJpg(Path.Combine(root, "Screenshots", fn + ".png"));
                }
            cam.fieldOfView = fov0;
            CityMeshTrees.RealVerge = true;
            world.DropAll();
        }

        static void Lamps1217(StringBuilder log, string root)
        {
            {
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (!PSXScreenshotTool.Open(def, out var cam, out var player)) throw new System.Exception("Charlotte did not open");
                var output = Object.FindFirstObjectByType<PSXCameraOutput>(); if (output != null) output.height = 1080;
                TexturePrefs.Enhanced = true;
                CityPropKit.Prime();
                if (Camera.main == null) cam.tag = "MainCamera";   // (the kit's drawer reads Camera.main)
                log.Append($"Camera.main is the shot camera: {Camera.main == cam}\n");
                var sun = NightLookShots.FindSun();
                var world = Object.FindAnyObjectByType<CityWorld>(); var map = CityMap.Get();
                var c = new Vector3(map.uptown.x, 0f, map.uptown.y);
                if (player != null) player.transform.position = c + Vector3.down * 400f;
                // the eyes: found in the OLD stand-up (a tile whose kit lamps have no furniture mesh: the fault's case)
                var eyes = new List<(Vector3 eye, Vector3 look)>();
                foreach (var mode in new[] { "old", "new" })
                {
                    CityWorld.KitLampStrip = mode == "new";
                    world.DropAll();
                    world.EnsureRing(c, 3);
                    int kitTiles = 0, noMesh = 0, lampsLeft = 0, kitLamps = 0;
                    foreach (var pt in world.LivePoles)
                    {
                        int k = 0; Vector3 first = default;
                        foreach (var q in pt.props) if (CityPropKit.DrawsLamp(q)) { if (k == 0) first = q.pos; k++; }
                        if (k == 0) continue;
                        kitTiles++; kitLamps += k;
                        var tile = world.transform.Find($"Tile_{pt.tx}_{pt.tz}");
                        if (tile != null && tile.Find("Lamps") != null && tile.Find("Lamps").GetComponent<MeshFilter>().sharedMesh != null)
                        {
                            // does the Lamps mesh still hold a post at a kit lamp's foot?
                            var m = tile.Find("Lamps").GetComponent<MeshFilter>().sharedMesh;
                            var vs = m.vertices; var tr = m.triangles;
                            foreach (var q in pt.props)
                            {
                                if (!CityPropKit.DrawsLamp(q)) continue;
                                for (int i = 0; i < tr.Length; i += 3)
                                {
                                    var cc = (vs[tr[i]] + vs[tr[i + 1]] + vs[tr[i + 2]]) / 3f;
                                    if (new Vector2(cc.x - q.pos.x, cc.z - q.pos.z).sqrMagnitude < 0.64f && cc.y > q.pos.y - 0.5f && cc.y < q.pos.y + 9f) { lampsLeft++; break; }
                                }
                            }
                        }
                        if (pt.mesh != null) continue;
                        noMesh++;
                        if (mode != "old" || eyes.Count >= 3) continue;
                        var origin = new Vector3(pt.tx * CityMeshes.TileSize, 0f, pt.tz * CityMeshes.TileSize);
                        var lamp = origin + first;
                        if (!map.NearestRoadPoint(new Vector2(lamp.x, lamp.z), 25f, true, out int ei, out float s, out _)) continue;
                        var e = map.edges[ei]; var rp = e.PointAt(s); var tg = e.TangentAt(s);
                        var f3 = new Vector3(tg.x, 0f, tg.y).normalized;
                        var roadP = new Vector3(rp.x, e.YAt(s), rp.y);
                        var eye = roadP - f3 * 12f + Vector3.up * 1.5f;
                        eye.y = e.YAt(Mathf.Max(0f, s - 12f)) + 1.5f;
                        eyes.Add((eye, lamp + Vector3.up * 2.6f));
                        log.Append($"  eye {eyes.Count}: kit lamp at ({lamp.x:0.0}, {lamp.y:0.0}, {lamp.z:0.0}), tile {pt.tx},{pt.tz}, {k} kit lamps, no furniture mesh\n");
                    }
                    log.Append($"{mode}: {kitTiles} tiles with kit lamps ({kitLamps} lamps), {noMesh} of them with no furniture mesh; kit lamps with an old post still at their foot: {lampsLeft}\n");
                    var globals = Object.FindAnyObjectByType<PSXGlobals>();
                    int n = 0;
                    foreach (var (eye, look) in eyes)
                    {
                        n++;
                        foreach (bool night in new[] { false, true })
                        {
                            RaceHandoff.CalendarDay = 0; TimeOfDay.Apply(night ? TimeOfDay.Night : TimeOfDay.Noon, sun);
                            if (globals != null) globals.Apply();
                            NightGlow.PreviewAll(night);
                            world.EnsureRing(eye, 1);
                            var rot = Quaternion.LookRotation(look - eye);
                            cam.transform.SetPositionAndRotation(eye, rot);
                            float fov0 = cam.fieldOfView; cam.fieldOfView = 50f;
                            DrawKitProps();
                            SunShadows.RenderFor(cam);
                            string fn = $"verge1217/lamps_{n}_{(night ? "night" : "day")}_{mode}";
                            PSXScreenshotTool.ShotAs(cam, fn, eye, rot);
                            cam.fieldOfView = fov0;
                            ToJpg(Path.Combine(root, "Screenshots", fn + ".png"));
                        }
                    }
                }
                CityWorld.KitLampStrip = true;
                world.DropAll();
                Lawn1217(log, cam, world, map, sun, root);
            }
        }

        /// <summary>
        /// VERGE-1217 item 2, the lawn's fair test at I-485 (the PLANTS-1217 lawn spot): OLD = what PC130 draws on PC,
        /// grass_7_city through the ENHANCED tier (EnhancedSrc city_grass.png, 512 px, point filter, scale 1: 24 m a
        /// repeat; the texhd bundle holds no grass set, so the HD tier leaves it so) | NEW = Codex's Piedmont (2 m a
        /// repeat, its HD normal). 3 m and 30 m, summer and fall, noon.
        /// </summary>
        static void Lawn1217(StringBuilder log, Camera cam, CityWorld world, CityMap map, Light sun, string root)
        {
            if (!WdSnapFreeway(map, LL(35.1650, -80.9720), out var e, out float s0, out _)) { log.Append("lawn: no freeway\n"); return; }
            var enh = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/PSXRacing/EnhancedSrc/TexEnhanced/City/Pack/city_grass.png");
            string tp = PSXRacingBuilder.PlantDir + "/Textures/";
            var pied = AssetDatabase.LoadAssetAtPath<Texture2D>(tp + "PiedmontSummer_overhaul1_hd.png");
            var piedN = AssetDatabase.LoadAssetAtPath<Texture2D>(tp + "PiedmontSummer_overhaul1_hd_normal.png");
            log.Append($"lawn: enhanced grass {(enh != null ? enh.width + " px, filter " + enh.filterMode : "MISSING")}; Piedmont {(pied != null ? pied.width + " px" : "MISSING")}\n");
            if (enh == null || pied == null) return;
            var p0 = e.PointAt(s0); var t2 = e.TangentAt(s0);
            var f = new Vector3(t2.x, 0f, t2.y).normalized; var right = Vector3.Cross(Vector3.up, f);
            var o = new Vector3(p0.x, e.YAt(s0), p0.y); float edgeLat = e.width * 0.5f;
            world.EnsureRing(o, 3); world.EnsureRing(o + f * 60f, 2);
            var mt = CityMeshTrees.EnsureFor(world); if (mt != null) mt.Flush();
            float G(Vector3 p)
            {
                float best = float.NegativeInfinity;
                foreach (var h in Physics.RaycastAll(p + Vector3.up * 60f, Vector3.down, 140f))
                    if (h.collider != null && !(h.collider is CapsuleCollider) && h.collider.attachedRigidbody == null && h.point.y > best) best = h.point.y;
                return float.IsNegativeInfinity(best) ? p.y : best;
            }
            var target = o + f * 60f + right * (edgeLat + 3.5f); target.y = G(target);
            var near = o + f * 57f + right * (edgeLat - 0.6f); near.y = G(near) + 1.2f;
            float eyeLat = Mathf.Max(0f, edgeLat - 4.5f), lat = edgeLat + 3.5f - eyeLat, bk = Mathf.Sqrt(Mathf.Max(1f, 900f - lat * lat));
            var far = o + f * (60f - bk) + right * eyeLat; far.y = G(far) + 1.15f;
            var dressing = Object.FindAnyObjectByType<SeasonDress>();
            var globals = Object.FindAnyObjectByType<PSXGlobals>();
            var copies = new Dictionary<string, Material>();
            Material Copy(Material src, bool piedmont)
            {
                string key = src.name + (piedmont ? "|p" : "|e");
                if (copies.TryGetValue(key, out var m)) return m;
                m = new Material(src) { name = src.name + (piedmont ? "_piedmont" : "_enhanced") };
                m.mainTexture = piedmont ? pied : enh; m.mainTextureScale = piedmont ? new Vector2(12f, 12f) : Vector2.one; m.color = Color.white;
                if (m.HasProperty("_HDNormal")) m.SetTexture("_HDNormal", piedmont ? piedN : null);
                return copies[key] = m;
            }
            foreach (bool fall in new[] { false, true })
            {
                RaceHandoff.CalendarDay = 0; TimeOfDay.Apply(TimeOfDay.Noon, sun);
                if (globals != null) globals.Apply();
                NightGlow.PreviewAll(false);
                SetDress(dressing, world, fall ? (int)Season.Fall : (int)Season.Summer);
                if (mt != null) mt.Flush();
                var slots = new List<(Renderer r, int i, Material old)>();
                foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
                {
                    var ms = r.sharedMaterials;
                    for (int i = 0; i < ms.Length; i++) if (ms[i] != null && ms[i].name.StartsWith("CityGround") && !ms[i].name.Contains("Snow")) slots.Add((r, i, ms[i]));
                }
                foreach (var (nm, eye) in new[] { ("3m", near), ("30m", far) })
                    foreach (bool piedmont in new[] { false, true })
                    {
                        foreach (var (r, i, old) in slots) { var ms = r.sharedMaterials; ms[i] = Copy(old, piedmont); r.sharedMaterials = ms; }
                        var rot = Quaternion.LookRotation(target - eye);
                        float fov0 = cam.fieldOfView; cam.fieldOfView = 55f;
                        cam.transform.SetPositionAndRotation(eye, rot);
                        SunShadows.RenderFor(cam);
                        if (mt != null) mt.Forest.DrawNow(cam);
                        string fn = $"verge1217/lawn_{nm}_{(fall ? "fall" : "summer")}_{(piedmont ? "new" : "old")}";
                        PSXScreenshotTool.ShotAs(cam, fn, eye, rot);
                        cam.fieldOfView = fov0;
                        ToJpg(Path.Combine(root, "Screenshots", fn + ".png"));
                    }
                foreach (var (r, i, old) in slots) { var ms = r.sharedMaterials; ms[i] = old; r.sharedMaterials = ms; }
                log.Append($"lawn {(fall ? "fall" : "summer")}: {slots.Count} ground slots swapped\n");
            }
        }

        /// <summary>Edit mode runs no LateUpdate: queue the kit's instanced draws for the next render by hand.</summary>
        static void DrawKitProps()
        {
            foreach (var mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude))
            {
                if (mb == null || mb.GetType().Name != "PropTileDraw") continue;
                mb.GetType().GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.Invoke(mb, null);
            }
        }
    }
}
