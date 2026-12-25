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
    /// <summary>
    /// HDBLDG'S PICTURES (2026-12-21): Charlotte's buildings with today's PC tier (OLD: the HD tier without the building
    /// sets) and with them (NEW), live-switched in one process at every place (<see cref="TextureHD.BuildingsHD"/>, the LAB
    /// row "bldgmat"), as the PC player draws them: HD tier, Enhanced under it, the trees as models, the player's
    /// occlusion, FXAA, 1916 x 1027.
    ///   PSX_HB_SPOT   = "id|lat|lon|road or bearing[|metres on];..."   the driver's eye (1.2 m up, the right lane): "ahead",
    ///                    "right" and "left" (38 degrees: the frontages passing)
    ///   PSX_HB_CHURCH = "id|lat|lon;..."         the nearest church, from the nearest street
    ///   PSX_HB_LOOK   = "id|lat|lon|look[|radius];..." the building of that facade column with the widest wall near the
    ///                    point, seen from the street in front of it (a driver's eye turned to it)
    ///   PSX_HB_HOURS (noon,night), PSX_HB_TAG, PSX_HB_IMPORT=0 (the sets are in already)
    ///   PSX_HB_TILES = a baked city's folder (a build's StreamingAssets/CityTiles; only read): its tiles stand in seconds where building
    ///                    them takes minutes each. For a change of materials only: its fingerprint is taken as this code's.
    ///   PSX_HB_STREET = "id|lat|lon;..."  a row of houses on the street nearest to it, from the lane: poses h10 h20 h40 (metres to the
    ///                    nearest house's wall, PSX_HB_HOUSEDIST) and row (along the houses). These come first.
    ///   PSX_HB_DIST = "10,25,50"   for CHURCH and LOOK: also the eye so many metres in front of the wall
    ///   PSX_HB_POSE = names of the poses to take (all when empty), PSX_HB_LATE = those also taken at the hours after the first; PSX_HB_COST=0: no price
    ///   PSX_HB_SWITCH=relief   OLD / NEW is the LAB row "hdrelief" (HDRelief.On), the buildings as PSX_BLDGMAT says; a SPOT then also has
    ///                    "down" (the road from the driver's eye, 7 m ahead) and "curb" (the curb and the walk beside the car)
    ///   PSX_HB_SWITCH=partfoot   OLD / NEW is CityMeshes.PartFootOn: the tiles are built live, once with each (no PSX_HB_IMPORT needed). With PSX_HB_TILES: OLD is
    ///                    the baked city, NEW the same but for the tiles the poses look at, which are built live
    ///   PSX_HB_SWITCH=newbld   (with PSX_CITY_NEWBLD=1 and PSX_HB_TILES) the same for the missing buildings: OLD the baked city, NEW with the tiles they stand on built live
    ///                    (an id that starts with "pf_": partfoot, "ss_": CityMeshes.SideSeamOn alone, in the same run; ss_ also works with PSX_HB_SWITCH=partfoot)
    ///   PSX_HB_CAM = "id|x,z|up|x,z|up;..."   a free camera in map metres: the eye and its height over the ground there ("road": the driver's eye on the nearest
    ///                    street), what it looks at and that point's height over its ground. The same id again = another pose there (c1, c2 ...)
    ///   PSX_HB_BRICK = "id|lat|lon|brickold, bricknew or paint[|radius];..."  the front wall of the nearest such house that faces southeast: w03 w10 w30
    ///   PSX_HB_TREE = "id|lat|lon|normal map of its bark"   the nearest such tree, from 5 m and 2.3 m: t05 t02 (PSX_HB_TREESTAND=1: as an object, for a run without the card)
    ///   relief: ids that start with "grn_" wear a green-down map (turned for ON), "ctl_" are controls; a SPOT's sixth field = its poses (down+curb)
    ///   "bar" in PSX_HB_POSE: a SPOT's nearest concrete barrier from 4 m; hours also "morning" (sun 24 degrees up) and "sunset" (7)
    ///   PSX_HB_DUMP=1   the building sets as Unity imported and compressed them, back as PNG (Screenshots/hdbldg/imported)
    /// Output Screenshots/hdbldg/&lt;id&gt;_&lt;pose&gt;_&lt;hour&gt;_&lt;OLD|NEW&gt;.png and hdbldg_log.txt.
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunHdBldg   (PSX_PROFILE=PC, PSX_HD=1, PSX_TEX=enhanced)
    /// </summary>
    public static partial class CityRefSpots
    {
        const int HbW = 1916, HbH = 1027;

        /// <summary>PSX_HB_PAUSE = a file: while it is there the job waits between two tiles or pictures (another agent measures).</summary>
        static void HbWait(System.Action<string> say)
        {
            string f = System.Environment.GetEnvironmentVariable("PSX_HB_PAUSE");
            if (string.IsNullOrEmpty(f) || !File.Exists(f)) return;
            say("PAUSED"); while (File.Exists(f)) System.Threading.Thread.Sleep(1000); say("goes on");
        }

        /// <summary>EnsureRing tile by tile, so that the job can wait between two of them.</summary>
        static void HbRing(CityWorld world, Vector3 at, int ring, System.Action<string> say)
        {
            const float T = CityMeshes.TileSize;
            for (int z = -ring; z <= ring; z++) for (int x = -ring; x <= ring; x++) { HbWait(say); world.EnsureRing(at + new Vector3(x * T, 0f, z * T), 0); }
            world.EnsureRing(at, ring);
        }

        public static void RunHdBldg()
        {
            var I = CultureInfo.InvariantCulture;
            var log = new StringBuilder("HDBLDG SHOTS " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\n");
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "hdbldg");
            Directory.CreateDirectory(dir);
            int code = 0, shots = 0;
            var t0 = System.Diagnostics.Stopwatch.StartNew();
            void Say(string s) { log.Append($"[{t0.Elapsed.TotalSeconds:0} s] {s}\n"); Debug.Log("[HdBldg] " + s); File.WriteAllText(Path.Combine(dir, "hdbldg_log.txt"), log.ToString()); }
            try
            {
                System.Environment.SetEnvironmentVariable("PSX_HD", "1");
                System.Environment.SetEnvironmentVariable("PSX_CAR_HD", "1");
                System.Environment.SetEnvironmentVariable("PSX_TEX", "enhanced");
                TexturePrefs.Enhanced = true;
                string bakedCity = System.Environment.GetEnvironmentVariable("PSX_HB_TILES");
                if (!string.IsNullOrEmpty(bakedCity))
                {
                    var bm = CityTileCache.Manifest.Load(bakedCity) ?? throw new System.Exception("no baked city at " + bakedCity);
                    System.Environment.SetEnvironmentVariable("PSX_TILECACHE_DIR", bakedCity);
                    CityTileCache.EditorFingerprint = () => bm.fingerprint; CityTileCache.Enabled = CityTileCache.Force = true; CityTileCache.Reset();
                    Say($"tiles: {(CityTileCache.On ? "BAKED" : "live")}, {CityTileCache.Why}");
                }
                if (System.Environment.GetEnvironmentVariable("PSX_HB_KIT") != "0" && !PSXRacingBuilder.HouseMixKitBuild()) Say("the city kit did not build (housemix_kit_log.txt)");
                if (System.Environment.GetEnvironmentVariable("PSX_HB_IMPORT") != "0")
                {
                    string err = TextureHDTool.Import(out int sets);
                    Say($"HD import: {(err ?? "ok")}, {sets} sets");
                }
                TextureHD.ResetMap();
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out var cam, out var player)) throw new System.Exception("Charlotte did not open");
                var world = Object.FindAnyObjectByType<CityWorld>();
                var map = CityMap.Get();
                CityMeshes.HouseMixPrime(map);
                var sun = NightLookShots.FindSun();
                var car = player.GetComponent<CarController>();
                var mt = CityMeshTrees.EnsureFor(world);
                TextureHD.BuildingsHD = true; PSXTexDecode.StampAll();
                Say($"[PCLook] profile {(PlatformProfile.PC ? "PC" : "NOT PC")}, HD {TextureHD.SetCount} sets + {TextureHD.RoadCount} roads, buildings {TextureHD.BuildingSetCount()}, live on {TextureHD.Applied} materials, enhanced {TextureTier.WantEnhanced}, HD car {CarHD.Want}, mesh trees {(mt != null ? "on" : "OFF")}, SMALLBLDG2 {CityMeshes.SmallBldg2On} SB2BRICK {CityMeshes.SmallBldg2BrickOn}, target {EditorUserBuildSettings.activeBuildTarget}");
                HbMemory(Say);
                if (System.Environment.GetEnvironmentVariable("PSX_HB_DUMP") == "1") HbDump(Path.Combine(dir, "imported"), Say);
                // the night as play has it: the world active, every lamp's view found in the push (as Night4ProdShots)
                typeof(CityWorld).GetMethod("OnEnable", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(world, null);
                CarLights.OccAsync = false; CarLights.ToolOccSnap = true; StreetLights.N4ToolEdit = true;
                foreach (var r in player.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                int ring = int.TryParse(System.Environment.GetEnvironmentVariable("PSX_HB_RING"), out int rg) ? rg : 2;
                string[] allHours = Pick("PSX_HB_HOURS", "noon,night"), hours = allHours;
                bool costDone = System.Environment.GetEnvironmentVariable("PSX_HB_COST") == "0";
                string only = System.Environment.GetEnvironmentVariable("PSX_HB_POSE") ?? "", late = System.Environment.GetEnvironmentVariable("PSX_HB_LATE") ?? "";
                bool[] sides = { false, true }; bool up = false;   // (up: the green-down maps are turned)
                bool relief = System.Environment.GetEnvironmentVariable("PSX_HB_SWITCH") == "relief";
                bool Has(string list, string name) => list.Length == 0 || System.Array.IndexOf(list.Split(','), name) >= 0;

                bool newBld = System.Environment.GetEnvironmentVariable("PSX_HB_SWITCH") == "newbld", partFoot = newBld || System.Environment.GetEnvironmentVariable("PSX_HB_SWITCH") == "partfoot";
                var liveAt = new List<Vector2>();   // the places whose tiles NEW builds live (partfoot and newbld on a baked city)
                if (newBld) Say(CityMeshes.NewBldReport.Length > 0 ? CityMeshes.NewBldReport : "NO NEW BUILDINGS: set PSX_CITY_NEWBLD=1");
                void Place(string id, Vector3 at, List<(string name, Vector3 eye, Quaternion r)> poses, bool cost)
                {
                    // (PSX_HB_SHAKE=1: the far poses, 60 m and more, a second time from 3 cm further right: what flickers differs between the two)
                    if (System.Environment.GetEnvironmentVariable("PSX_HB_SHAKE") == "1")
                        foreach (var ps in poses.ToArray()) if ((ps.name[0] == 'd' || ps.name[0] == 'h') && int.TryParse(ps.name.Substring(1), out int far) && far >= 60) poses.Add((ps.name + "s", ps.eye + ps.r * new Vector3(.03f, 0f, 0f), ps.r));
                    if (!partFoot) { PlaceOnce(id, at, poses, cost); return; }
                    // (the tiles themselves differ: built live, once with each, in this one process)
                    foreach (var on in new[] { false, true })
                    {
                        world.DropAll(); bool seam = id.StartsWith("ss_"); CityMeshes.PartFootOn = on && !seam && (!newBld || id.StartsWith("pf_")); CityMeshes.SideSeamOn = on && seam; CityMeshes.PartFeet = CityMeshes.PartFeetOwn = 0; sides = new[] { on };
                        if (on && !string.IsNullOrEmpty(bakedCity))
                        {
                            var done = new HashSet<long>(); CityTileCache.Enabled = false; var tl = System.Diagnostics.Stopwatch.StartNew();
                            foreach (var q in liveAt.Count > 0 ? liveAt : (from ox in new[] { 0f, -60f, 60f } from oz in new[] { 0f, -60f, 60f } select new Vector2(at.x + ox, at.z + oz)).ToList())
                            {
                                long k = ((long)Mathf.FloorToInt(q.x / CityMeshes.TileSize) << 32) ^ (uint)Mathf.FloorToInt(q.y / CityMeshes.TileSize);
                                if (done.Add(k)) { HbWait(Say); world.EnsureRing(new Vector3(q.x, 0f, q.y), 0); }
                            }
                            CityTileCache.Enabled = true; Say($"{id}: {done.Count} tiles built live in {tl.Elapsed.TotalSeconds:0} s");
                        }
                        PlaceOnce(id, at, poses, false);
                        if (on && newBld) foreach (var kv in CityMeshes.NewBldCut) Say($"new building {kv.Key} (line {kv.Key - CityMeshes.NewBldFirst + 1} of the list): {(kv.Value < 0 ? "LEFT OUT, it stands on a street" : kv.Value + " cuts off a pavement")}");
                        if (on) CityMeshes.NewBldCut.Clear();
                        if (on) Say($"{id}: {CityMeshes.PartFeet} upright parts on their building's foot, {CityMeshes.PartFeetOwn} on their own");
                    }
                    CityMeshes.PartFootOn = CityMeshes.SideSeamOn = false;
                }
                void PlaceOnce(string id, Vector3 at, List<(string name, Vector3 eye, Quaternion r)> poses, bool cost)
                {
                    HbRing(world, at, ring, Say); Physics.SyncTransforms();
                    if (mt != null) mt.Flush();
                    if (car != null) car.TeleportTo(at - Vector3.up * 0.8f, Quaternion.identity);   // (its own body is not drawn)
                    foreach (var h in hours)
                    {
                        int hour = h == "sunset" ? TimeOfDay.Sunset : h == "morning" ? TimeOfDay.Morning : HourOf(h);
                        RaceHandoff.CalendarDay = 0;
                        TimeOfDay.Apply(hour, sun);
                        var globals = Object.FindAnyObjectByType<PSXGlobals>(); if (globals != null) globals.Apply();
                        var hd = TimeOfDay.At(hour);
                        NightGlow.PreviewAll(hd.lightsOn);
                        foreach (var on in sides)
                        {
                            TextureHD.BuildingsHD = relief || partFoot ? TextureHD.BuildingsHDDefault : on;
                            if (relief) HDRelief.On = on; else HDRelief.Push();
                            PSXTexDecode.StampAll();
                            foreach (var ps in poses) { if (!Has(only, ps.name) || (h != allHours[0] && !Has(late, ps.name))) continue; HbWait(Say); if (hd.lightsOn) StreetLights.N4PrepareNow(true, false); StreetLights.Push(ps.eye, ps.r * Vector3.forward); HbProbe(world, id + "_" + ps.name, on ? "NEW" : "OLD", ps.eye, ps.r, Say); HbShot(cam, mt, Path.Combine(dir, $"{id}_{ps.name}_{h}_{(on ? "NEW" : relief && up ? "MIX" : "OLD")}.png"), ps.eye, ps.r); shots++; Debug.Log($"[HdBldg] {id} {ps.name} {h} {on} at {t0.Elapsed.TotalSeconds:0} s"); }
                        }
                        if (cost && !costDone && h == "noon") { costDone = true; HbCost(cam, mt, id, poses[0].eye, poses[0].r, Say); }
                    }
                    Say($"{id}: {poses.Count} poses x {hours.Length} hours, HD live on {TextureHD.Applied} materials");
                    world.DropAll();
                }

                // (the first hour at every place, then the later hours: a run cut short still has seen every wall by day)
                // (relief: hour by hour, and in each hour 0 the places nothing is imported for, OFF | ON at each; 1 and 2 the "grn_" ones, whose maps
                // have green down: all OFF as drawn, then all ON turned, and MIX: turned, but the row switched OFF; 3 the "ctl_" ones, which the row must not change. A run cut short has pairs.)
                double turnS = 0;
                void Want(bool to) { if (to == up) return; var tw = System.Diagnostics.Stopwatch.StartNew(); Say(HDReliefMaps.Turn(to)); up = to; turnS = tw.Elapsed.TotalSeconds; Say($"the green maps imported again in {turnS:0} s"); }
                int steps = relief ? 4 : 1, groups = relief ? allHours.Length : allHours.Length > 1 ? 2 : 1;
                for (int pass = 0; pass < groups * steps; pass++)
                {
                int step = pass % steps, grp = pass / steps;
                hours = relief ? new[] { allHours[grp] } : grp == 0 ? allHours.Take(1).ToArray() : allHours.Skip(1).ToArray();
                if (relief)
                {
                    if (step == 1 || step == 2) { bool on = step == 2; Want(on); sides = on ? new[] { true, false } : new[] { false }; }
                    else { sides = new[] { false, true }; if (turnS < 120) Want(false); }
                }
                bool Mine(string id) => !relief || step == (id.StartsWith("ctl_") ? 3 : id.StartsWith("grn_") ? (step == 2 ? 2 : 1) : 0);
                // ---- a row of houses from the lane: one house at 10, 20 and 40 m (the nearest the street allows), and the row behind it
                foreach (var item in (System.Environment.GetEnvironmentVariable("PSX_HB_STREET") ?? "").Split(';'))
                {
                    var p = item.Split('|');
                    if (p.Length < 3 || !Mine(p[0])) continue;
                    Vector2 near = LL(double.Parse(p[1], I), double.Parse(p[2], I));
                    if (!map.NearestRoadPoint(near, 250f, true, out int ei, out float s0, out _)) { Say($"{p[0]}: no road"); continue; }
                    var e = map.edges[ei]; var mid = e.PointAt(s0);
                    HbRing(world, new Vector3(mid.x, e.YAt(s0), mid.y), ring, Say); Physics.SyncTransforms();
                    Vector3 At(float s, float side) { s = Mathf.Clamp(s, 1f, e.length - 1f); var q = e.PointAt(s); var tg = e.TangentAt(s).normalized; return new Vector3(q.x, e.YAt(s) + 1.2f, q.y) + new Vector3(tg.y, 0f, -tg.x) * (side * Mathf.Min(1.8f, e.width * .25f)); }
                    // the house with the most houses behind it: walls 8 to 22 m off the lane, every 4 m along
                    float best = -1f, bs = 0f, bside = 1f, bway = 1f; Vector3 wall = Vector3.zero; var hits = new Dictionary<int, float>();
                    foreach (float side in new[] { 1f, -1f })
                    {
                        hits.Clear();
                        for (int k = -30; k <= 30; k++)
                        {
                            float s = s0 + k * 4f; if (s < 2f || s > e.length - 2f) continue;
                            var tg = e.TangentAt(s).normalized; var o = At(s, 1f) + Vector3.up * 1.2f; var d = new Vector3(tg.y, 0f, -tg.x) * side;
                            foreach (var h in Physics.RaycastAll(o, d, 26f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
                                if (h.collider.name.IndexOf("uilding", System.StringComparison.OrdinalIgnoreCase) >= 0) { if (h.distance > 7f && h.distance < 22f) hits[k] = h.distance; break; }
                        }
                        foreach (var kv in hits)
                            foreach (float way in new[] { 1f, -1f })
                            {
                                float n = 0f; for (int j = 1; j <= 15; j++) if (hits.ContainsKey(kv.Key + j * (int)way)) n++;
                                float room = way > 0f ? s0 + kv.Key * 4f : e.length - (s0 + kv.Key * 4f); if (room < 38f) n -= 6f;   // (40 m back from it, on this street)
                                n -= Mathf.Abs(kv.Value - 11f) * .3f;
                                if (n > best) { best = n; bs = s0 + kv.Key * 4f; bside = side; bway = way; var tg = e.TangentAt(bs).normalized; wall = At(bs, 1f) + new Vector3(tg.y, 0f, -tg.x) * (side * kv.Value); }
                            }
                    }
                    if (best < 0f) { Say($"{p[0]}: no row of houses on '{e.name}' ({hits.Count} walls)"); world.DropAll(); continue; }
                    var poses = new List<(string, Vector3, Quaternion)>(); var aim = wall + Vector3.up * 1.6f; string say = "";
                    foreach (var t in (System.Environment.GetEnvironmentVariable("PSX_HB_HOUSEDIST") ?? "10,20,40").Split(','))
                    {
                        float want = float.Parse(t, I), bd = 1e9f; Vector3 eye = Vector3.zero;
                        for (float x = 0f; x <= 60f; x += .5f) { var q = At(bs - bway * x, 1f); float d = Vector2.Distance(new Vector2(q.x, q.z), new Vector2(wall.x, wall.z)); if (Mathf.Abs(d - want) < bd) { bd = Mathf.Abs(d - want); eye = q; } }
                        var to = aim - eye; say += $" h{want:00} = {new Vector2(to.x, to.z).magnitude:0.0} m"; poses.Add(($"h{want:00}", eye, Quaternion.LookRotation(to)));
                    }
                    { var a = At(bs - bway * 14f, 1f); var b = At(bs + bway * 34f, 1f); var tg = e.TangentAt(bs).normalized; b += new Vector3(tg.y, 0f, -tg.x) * (bside * 9f); poses.Add(("row", a, Quaternion.LookRotation(b + Vector3.up * 1.4f - a))); }
                    Say($"{p[0]}: '{e.name}' {LatLonOf(wall.x, wall.z)}, walls behind it {best:0.0};{say}");
                    Place(p[0], poses[0].Item2, poses, false);
                }
                // ---- driver's seat on a street
                bool first = true;
                foreach (var g in (System.Environment.GetEnvironmentVariable("PSX_HB_CAM") ?? "").Split(';').Select(z => z.Split('|')).Where(z => z.Length >= 5).GroupBy(z => z[0]))
                {
                    var seat = new List<(string, Vector3, Quaternion)>(); liveAt.Clear();
                    Vector2 XZ(string z) { var w = z.Split(','); return new Vector2(float.Parse(w[0], I), float.Parse(w[1], I)); }
                    foreach (var p in g)
                    {
                        Vector2 a = XZ(p[1]), b = XZ(p[3]); float ay;
                        if (p[2] == "road" && map.NearestRoadPoint(a, 200f, true, out int ri, out float rs, out _)) { a = map.edges[ri].PointAt(rs); ay = map.edges[ri].YAt(rs) + 1.2f; }
                        else ay = CityElevation.GroundY(map, a.x, a.y) + (p[2] == "road" ? 1.2f : float.Parse(p[2], I));
                        var eye = new Vector3(a.x, ay, a.y); var aim = new Vector3(b.x, CityElevation.GroundY(map, b.x, b.y) + float.Parse(p[4], I), b.y);
                        seat.Add(("c" + (seat.Count + 1), eye, Quaternion.LookRotation(aim - eye)));
                        foreach (float dx in new[] { 0f, -40f, 40f }) foreach (float dz in new[] { 0f, -40f, 40f }) liveAt.Add(b + new Vector2(dx, dz));
                    }
                    Place(g.Key, seat[0].Item2, seat, false);
                }
                liveAt.Clear();
                foreach (var item in (System.Environment.GetEnvironmentVariable("PSX_HB_SPOT") ?? "").Split(';'))
                {
                    var p = item.Split('|');
                    if (p.Length < 4 || !Mine(p[0])) continue;
                    Vector2 at = LL(double.Parse(p[1], I), double.Parse(p[2], I));
                    if (!map.NearestRoadPoint(at, 200f, true, out int ei, out float s, out _)) { Say($"{p[0]}: no road"); continue; }
                    if (p[3] == "freeway")
                    {
                        // the nearest road that has a median barrier
                        float bf = 1e9f;
                        for (int k = 0; k < map.edges.Length; k++)
                        {
                            var ek = map.edges[k]; if (!CityMeshes.Barriered(ek)) continue;
                            for (int q0 = 0; q0 < ek.pts.Length; q0++) { float d = Vector2.Distance(ek.pts[q0], at); if (d < bf) { bf = d; ei = k; s = ek.s[q0]; } }
                        }
                        if (bf > 2000f) { Say($"{p[0]}: no freeway"); continue; }
                    }
                    var e = map.edges[ei]; s = Mathf.Clamp(s + (p.Length > 4 ? float.Parse(p[4], I) : 0f), 1f, e.length - 1f);
                    Vector2 q = e.PointAt(s); var tg = e.TangentAt(s).normalized;
                    Vector3 fw = new Vector3(tg.x, 0f, tg.y);
                    if (p[3] != "road" && p[3] != "freeway") { float br = float.Parse(p[3], I) * Mathf.Deg2Rad; var want = new Vector3(Mathf.Sin(br), 0f, Mathf.Cos(br)); if (Vector3.Dot(want, fw) < 0f) fw = -fw; }
                    Vector3 eye = new Vector3(q.x, e.YAt(s) + 1.2f, q.y) + Vector3.Cross(Vector3.up, fw) * (e.width * 0.25f);
                    Quaternion Turn(float deg, float up) => Quaternion.LookRotation(Quaternion.AngleAxis(deg, Vector3.up) * fw * 30f + Vector3.up * up);
                    Say($"{p[0]}: '{e.name}' cls {e.cls} {CityMeshes.SurfaceOf(e, false)} heading {Mathf.Repeat(Mathf.Atan2(fw.x, fw.z) * Mathf.Rad2Deg, 360f):0} eye ({eye.x:0.0}, {eye.y:0.0}, {eye.z:0.0}) {LatLonOf(eye.x, eye.z)}");
                    var seat = new List<(string, Vector3, Quaternion)> { ("ahead", eye, Turn(0f, 1.2f)), ("right", eye, Turn(38f, 2f)), ("left", eye, Turn(-38f, 2f)),
                        ("down", eye, Quaternion.LookRotation(fw * 7f - Vector3.up * 1.2f)), ("curb", eye, Quaternion.LookRotation(Quaternion.AngleAxis(52f, Vector3.up) * fw * (e.width * .25f + 1.5f) - Vector3.up * 1.1f)) };
                    if (Has(only, "bar") && (p.Length < 6 || p[5].Contains("bar")))
                    {
                        // "bar": the nearest concrete barrier, the eye 4 m from it, looking along it a little
                        world.EnsureRing(eye, ring); float bd = 60f * 60f; Vector3 bv = Vector3.zero;
                        foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude))
                            if (mf.name == "Barriers" && mf.sharedMesh != null) foreach (var v in mf.sharedMesh.vertices) { var w = mf.transform.TransformPoint(v); var d = w - eye; if (Mathf.Abs(d.y) > 2.5f) continue; d.y = 0f; if (d.sqrMagnitude < bd) { bd = d.sqrMagnitude; bv = w; } }
                        if (bd < 60f * 60f) { var d = bv - eye; d.y = 0f; float far = d.magnitude; d /= Mathf.Max(far, .01f); var be = new Vector3(bv.x, eye.y, bv.z) - d * Mathf.Min(4f, far); seat.Add(("bar", be, Quaternion.LookRotation(Quaternion.AngleAxis(40f, Vector3.up) * d * 5f - Vector3.up * .8f))); Say($"{p[0]}: a barrier {far:0.0} m from the eye"); }
                        else Say($"{p[0]}: no barrier within 60 m");
                    }
                    if (p.Length > 5) seat = seat.Where(z => System.Array.IndexOf(p[5].Split('+'), z.Item1) >= 0).ToList();
                    if (seat.Count > 0) Place(p[0], eye, seat, first);
                    first = false;
                }
                // ---- a brick house's front wall, facing where the sun comes from in the morning and at noon (relief is seen in raking light)
                foreach (var item in (System.Environment.GetEnvironmentVariable("PSX_HB_BRICK") ?? "").Split(';'))
                {
                    var p = item.Split('|');
                    if (p.Length < 4 || !Mine(p[0])) continue;
                    var used = new HashSet<Vector2>(); var sunSide = new Vector2(Mathf.Sin(2.36f), Mathf.Cos(2.36f)); Vector2 hc = Vector2.zero, fn = Vector2.zero, ft = Vector2.zero; float hd = 0f, hw = 0f; string kind = ""; bool ok = false;
                    for (int k = 0; k < 60 && !ok; k++)
                    {
                        if (!HmPickHouse(map, LL(double.Parse(p[1], I), double.Parse(p[2], I)), p.Length > 4 ? float.Parse(p[4], I) : 1500f, p[3], used, out hc, out fn, out ft, out hd, out hw, out kind)) break;
                        used.Add(hc); ok = Vector2.Dot(fn, sunSide) > .75f;
                    }
                    if (!ok) { Say($"{p[0]}: no '{p[3]}' house that faces southeast ({used.Count} looked at)"); continue; }
                    Vector2 mid = hc + fn * hd; float gw = CityElevation.GroundY(map, mid.x + fn.x * .5f, mid.y + fn.y * .5f);
                    var poses = new List<(string, Vector3, Quaternion)>();
                    foreach (float m in new[] { 3f, 10f, 30f })
                    {
                        var q = mid + fn * m + ft * (m * .2f); var eye = new Vector3(q.x, CityElevation.GroundY(map, q.x, q.y) + 1.4f, q.y);
                        poses.Add(($"w{m:00}", eye, Quaternion.LookRotation(new Vector3(mid.x, gw + 1.5f, mid.y) - eye)));
                    }
                    Say($"{p[0]}: {p[3]} house, {kind}, {LatLonOf(hc.x, hc.y)}, its front faces {Mathf.Repeat(Mathf.Atan2(fn.x, fn.y) * Mathf.Rad2Deg, 360f):0} deg, {hw * 2f:0.0} m wide, the {used.Count}. looked at");
                    Place(p[0], poses[1].Item2, poses, false);
                }
                // ---- a tree's bark: the nearest drawn tree whose trunk wears that normal map, from its sunny side
                foreach (var item in (System.Environment.GetEnvironmentVariable("PSX_HB_TREE") ?? "").Split(';'))
                {
                    var p = item.Split('|');
                    if (p.Length < 4 || !Mine(p[0])) continue;
                    var kit = CityTreeKit.Get(); var at = LL(double.Parse(p[1], I), double.Parse(p[2], I));
                    if (mt == null || kit == null) { Say($"{p[0]}: no trees as models"); continue; }
                    world.EnsureRing(new Vector3(at.x, CityElevation.GroundY(map, at.x, at.y), at.y), ring); Physics.SyncTransforms(); mt.Flush();
                    int BarkOf(int v) { var ms = kit.variants[v].mats; for (int k = 0; ms != null && k < ms.Length; k++) if (ms[k] != null && ms[k].HasProperty("_HDNormal") && ms[k].GetTexture("_HDNormal") is Texture nt && nt != null && nt.name == p[3]) return k; return -1; }
                    var f = mt.Forest; float bd = 1e9f; Vector3 foot = Vector3.zero, eye5 = Vector3.zero; int bv = -1, seen = 0;
                    for (int k = 0; f != null && f.inst != null && k < f.inst.Length; k++)
                    {
                        var q = f.inst[k]; int v = (int)f.instScaleVar[k].y; if (f.instScaleVar[k].y < 0f || v >= kit.variants.Length || BarkOf(v) < 0) continue;
                        var w = f.transform.TransformPoint(new Vector3(q.x, q.y, q.z)); if (w.y < -500f) continue;
                        float d = Vector2.Distance(new Vector2(w.x, w.z), at); if (d > 700f) continue; seen++; if (d >= bd) continue;
                        // (the eye 5 m off, 55 degrees round from the morning sun, nothing between)
                        float az = (110f + 55f) * Mathf.Deg2Rad; var o = w + new Vector3(Mathf.Sin(az), 0f, Mathf.Cos(az)) * 5f; o.y = CityElevation.GroundY(map, o.x, o.z) + 1.5f;
                        if (Mathf.Abs(o.y - 1.5f - w.y) > 1.2f || Physics.CheckSphere(o, .5f) || Physics.Raycast(o, (w + Vector3.up * 1.5f - o).normalized, 4f, ~0, QueryTriggerInteraction.Ignore)) continue;
                        bd = d; foot = w; eye5 = o; bv = v;
                    }
                    if (bv < 0) { Say($"{p[0]}: no tree with {p[3]} stands free ({seen} within 700 m)"); world.DropAll(); continue; }
                    var bm = kit.variants[bv].mats[BarkOf(bv)]; var near = Vector3.Lerp(foot + Vector3.up * 1.5f, eye5, .45f);
                    Say($"{p[0]}: {kit.names[bv]}, {bm.name} ({bm.shader.name}, PSX_HD {bm.IsKeywordEnabled("PSX_HD")}), {bd:0} m from the point, {seen} such trees; {LatLonOf(foot.x, foot.z)}");
                    // (a run drawn by the processor has no forest: its trees are GPU instances. The same model with the same materials stands there as an object.)
                    GameObject stand = null;
                    if (System.Environment.GetEnvironmentVariable("PSX_HB_TREESTAND") == "1")
                    {
                        var vr = kit.variants[bv]; stand = new GameObject("bark stand"); stand.transform.SetPositionAndRotation(foot, Quaternion.identity);
                        var qm = new GameObject("mesh"); qm.transform.SetParent(stand.transform, false);
                        qm.transform.localPosition = vr.pre.GetColumn(3); qm.transform.localRotation = vr.pre.rotation; qm.transform.localScale = vr.pre.lossyScale;
                        qm.AddComponent<MeshFilter>().sharedMesh = vr.lods[0]; qm.AddComponent<MeshRenderer>().sharedMaterials = vr.mats;
                        Say($"{p[0]}: the tree stands as an object, {vr.lods[0].vertexCount} corners");
                    }
                    Place(p[0], eye5, new List<(string, Vector3, Quaternion)> { ("t05", eye5, Quaternion.LookRotation(foot + Vector3.up * 2f - eye5)), ("t02", near, Quaternion.LookRotation(foot + Vector3.up * 1.5f - near)) }, false);
                    if (stand != null) Object.DestroyImmediate(stand);
                }
                // ---- a church, from the nearest street
                foreach (var item in (System.Environment.GetEnvironmentVariable("PSX_HB_CHURCH") ?? "").Split(';'))
                {
                    var p = item.Split('|');
                    if (p.Length < 3 || !Mine(p[0])) continue;
                    if (!CityMeshes.Sb2ChurchNear(map, LL(double.Parse(p[1], I), double.Parse(p[2], I)), 1500f, out var f)) { Say($"{p[0]}: no church"); continue; }
                    HbFront(map, f.centre, Mathf.Max(f.hu, f.hv), out var poses, out string note);
                    Say($"{p[0]}: church {f.hu * 2f:0} x {f.hv * 2f:0} m {LatLonOf(f.centre.x, f.centre.y)} {note}");
                    Place(p[0], poses[0].Item2, poses, false);
                }
                // ---- a building by its facade column
                foreach (var item in (System.Environment.GetEnvironmentVariable("PSX_HB_LOOK") ?? "").Split(';'))
                {
                    var p = item.Split('|');
                    if (p.Length < 4 || !Mine(p[0])) continue;
                    int look = int.Parse(p[3], I);
                    if (!CityMeshes.HbLookNear(map, LL(double.Parse(p[1], I), double.Parse(p[2], I)), p.Length > 4 ? float.Parse(p[4], I) : 1500f, look, out var f)) { Say($"{p[0]}: no building of column {look}"); continue; }
                    HbFront(map, f.centre, Mathf.Max(f.hu, f.hv), out var poses, out string note);
                    Say($"{p[0]}: column {look}, {f.hu * 2f:0} x {f.hv * 2f:0} x {f.h:0} m, use {f.use} style {f.style} {LatLonOf(f.centre.x, f.centre.y)} {note}");
                    Place(p[0], poses[0].Item2, poses, false);
                }
                Say($"==== {string.Join(", ", hours)}: done, {shots} frames");
                }
                Say($"{shots} frames\nHDBLDG SHOTS OK");
            }
            catch (System.Exception ex) { Say("HDBLDG SHOTS FAILED: " + ex); code = 1; }
            TextureHD.BuildingsHD = TextureHD.BuildingsHDDefault; HDRelief.On = HDRelief.Default; if (System.Environment.GetEnvironmentVariable("PSX_HB_SWITCH") == "relief") HDReliefMaps.Turn(HDRelief.Default);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>A building as a driver passes it: the nearest street point to its near side, the eye 16 m before it in
        /// the lane and turned to it, and one square on.</summary>
        static void HbFront(CityMap map, Vector2 centre, float half, out List<(string, Vector3, Quaternion)> poses, out string note)
        {
            poses = new List<(string, Vector3, Quaternion)>(); note = "no street within 160 m";
            if (!map.NearestRoadPoint(centre, 160f, true, out int ei, out float s, out _))
            {
                Vector2 q0 = centre + new Vector2(half + 25f, 0f);
                var eye0 = new Vector3(q0.x, CityElevation.GroundY(map, q0.x, q0.y) + 1.4f, q0.y);
                poses.Add(("front", eye0, Quaternion.LookRotation(new Vector3(centre.x, eye0.y + 2.5f, centre.y) - eye0)));
                return;
            }
            var e = map.edges[ei];
            float gc = CityElevation.GroundY(map, centre.x, centre.y);
            Vector3 aim = new Vector3(centre.x, gc + 4f, centre.y);
            Vector3 Eye(float at)
            {
                at = Mathf.Clamp(at, 1f, e.length - 1f);
                var q = e.PointAt(at);
                return new Vector3(q.x, e.YAt(at) + 1.2f, q.y);
            }
            float back = Mathf.Max(16f, half * 0.9f);
            Vector3 e1 = Eye(s), e2 = Eye(s - back), e3 = Eye(s + back);
            poses.Add(("front", e1, Quaternion.LookRotation(aim - e1)));
            var e23 = (e2 - e1).sqrMagnitude > (e3 - e1).sqrMagnitude ? e2 : e3;
            poses.Add(("coming", e23, Quaternion.LookRotation(aim - e23)));
            // so many metres in front of the wall, toward the street, turned a little along it as a driver's look is
            Vector3 to = e1 - aim; to.y = 0f; float whole = to.magnitude; to /= Mathf.Max(whole, .1f);
            foreach (var t in (System.Environment.GetEnvironmentVariable("PSX_HB_DIST") ?? "").Split(','))
            {
                if (!float.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out float m)) continue;
                var from = new Vector3(centre.x, 0f, centre.y) + to * 200f; var skin = new Vector3(centre.x, 0f, centre.y);
                float face = half; foreach (var hh in Physics.RaycastAll(new Vector3(from.x, gc + 3f, from.z), -to, 200f, ~0, QueryTriggerInteraction.Ignore)) { float f = 200f - hh.distance; if (f < half * 1.6f + 2f && f > 1f) face = Mathf.Max(f, face == half ? f : face); }
                var eye = skin + to * (face + m); eye.y = Mathf.Max(CityElevation.GroundY(map, eye.x, eye.z), Mathf.Min(gc, e1.y)) + 1.2f;
                var wallAt = skin + to * face; wallAt.y = eye.y + Mathf.Clamp(m * .12f, .6f, 4f);
                poses.Add(($"d{m:00}", eye, Quaternion.LookRotation(wallAt - eye) * Quaternion.AngleAxis(12f, Vector3.up)));
            }
            note = $"from '{e.name}' {Vector3.Distance(e1, aim):0} m";
        }

        /// <summary>PSX_HB_PROBE = "place_pose:x,y+x,y;...": every triangle of the city the ray through that pixel meets, or misses by less than 2 cm,
        /// nearest first (what a pixel of sky in a wall looks through).</summary>
        static void HbProbe(CityWorld world, string shot, string side, Vector3 eye, Quaternion rot, System.Action<string> say)
        {
            var I = CultureInfo.InvariantCulture; int locked = 0;
            foreach (var item in (System.Environment.GetEnvironmentVariable("PSX_HB_PROBE") ?? "").Split(';'))
            {
                var w = item.Split(':'); if (w.Length < 2 || w[0] != shot) continue;
                foreach (var px in w[1].Split('+'))
                {
                    var c = px.Split(','); float x = float.Parse(c[0], I) + .5f, y = float.Parse(c[1], I) + .5f, t = Mathf.Tan(25f * Mathf.Deg2Rad);
                    var dir = rot * new Vector3((x / HbW * 2f - 1f) * t * HbW / HbH, (1f - y / HbH * 2f) * t, 1f); var hits = new List<(float d, string s)>();
                    foreach (var f in world.GetComponentsInChildren<MeshFilter>())
                    {
                        var m = f.sharedMesh; if (m == null) continue; if (!m.isReadable) { locked++; continue; }
                        var bb = f.GetComponent<Renderer>(); if (bb == null || !bb.enabled || !bb.bounds.IntersectRay(new Ray(eye, dir))) continue;
                        var v = m.vertices; var o = f.transform.InverseTransformPoint(eye); var r = f.transform.InverseTransformVector(dir);
                        for (int k = 0; k < m.subMeshCount; k++)
                        {
                            var tr = m.GetTriangles(k);
                            for (int i = 0; i < tr.Length; i += 3)
                            {
                                Vector3 a = v[tr[i]], b = v[tr[i + 1]], e = v[tr[i + 2]], n = Vector3.Cross(b - a, e - a); float A = n.magnitude; if (A < 1e-7f) continue; n /= A;
                                float nr = Vector3.Dot(n, r); if (Mathf.Abs(nr) < 1e-5f) continue; float d = Vector3.Dot(a - o, n) / nr; if (d < .5f || d > 60f) continue;
                                var q = o + r * d; float In(Vector3 g, Vector3 h) => Vector3.Dot(Vector3.Cross(n, h - g).normalized, q - g);
                                float inside = Mathf.Min(In(a, b), Mathf.Min(In(b, e), In(e, a))); if (inside < -.02f) continue;
                                var mats = bb.sharedMaterials; hits.Add((d, $"{d:0.000} m {(nr < 0f ? "front" : "back")} {(inside >= 0f ? "HIT" : "misses by")} {Mathf.Abs(inside) * 1000f:0.0} mm {(k < mats.Length && mats[k] != null ? mats[k].name : "?")} at y {q.y:0.0000}, triangle y {Mathf.Min(a.y, Mathf.Min(b.y, e.y)):0.0000}..{Mathf.Max(a.y, Mathf.Max(b.y, e.y)):0.0000} n {n.x:0.00},{n.y:0.00},{n.z:0.00}"));
                            }
                        }
                    }
                    say($"PROBE {shot} {side} pixel {px}: {hits.Count} ({locked} meshes not readable)"); foreach (var h in hits.OrderBy(h => h.d).Take(14)) say("    " + h.s);
                }
            }
        }

        /// <summary>One frame as the PC player shows it (EYES' recipe, SP/fleet56/PC_LOOK.md).</summary>
        static void HbShot(Camera cam, CityMeshTrees mt, string file, Vector3 eye, Quaternion rot)
        {
            var output = Object.FindFirstObjectByType<PSXCameraOutput>();
            int w0 = CarDotsShots.W, h0 = CarDotsShots.H; float a0 = cam.aspect, f0 = cam.fieldOfView;
            CarDotsShots.W = HbW; CarDotsShots.H = HbH;
            try
            {
                cam.transform.SetPositionAndRotation(eye, rot);
                cam.aspect = HbW / (float)HbH; cam.fieldOfView = 50f;   // (the bonnet / cockpit eye's vertical angle)
                CarLights.PushGlobals();
                SunShadows.RenderFor(cam);
                if (mt != null) { MeshForest.MeshTreesOn = true; mt.Forest.DrawNow(cam); }
                CarDotsShots.PlayerAO.Set(true);
                var t = CarDotsShots.Render(cam, output, true);
                File.WriteAllBytes(file, t.EncodeToPNG());
                Object.DestroyImmediate(t);
            }
            finally { CarDotsShots.PlayerAO.Restore(); CarDotsShots.W = w0; CarDotsShots.H = h0; cam.aspect = a0; cam.fieldOfView = f0; }
        }

        /// <summary>The sets as the game reads them: Unity's import, compression and size, decoded by the card at mip 0, in the source's own
        /// encoding (color sRGB, the rest linear; a normal map's two channels with the third made from them).</summary>
        static void HbDump(string to, System.Action<string> say)
        {
            Directory.CreateDirectory(to); int n = 0; var sb = new StringBuilder("imported: ");
            var names = new List<string>();
            foreach (var k in TextureHDMap.BuildingKeys) foreach (var x in new[] { "", TextureHD.NormalSuffix, TextureHD.RoughSuffix, TextureHD.AOSuffix }) names.Add(k + x);
            foreach (int c in new[] { 4, 8, 15 }) foreach (var x in new[] { "", TextureHD.NormalSuffix, "_mask" }) names.Add(TextureHDMap.FacadeColPrefix + c.ToString("00") + x);
            foreach (var name in names)
            {
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>(TextureHD.EditorSrcRoot + name + ".png");
                if (t == null) { say("not imported: " + name); continue; }
                bool colour = GraphicsFormatUtilityIsSRGB(t), normal = name.EndsWith(TextureHD.NormalSuffix);
                var rt = RenderTexture.GetTemporary(t.width, t.height, 0, RenderTextureFormat.ARGB32, colour ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear);
                float bias = t.mipMapBias; t.mipMapBias = -8f; Graphics.Blit(t, rt); t.mipMapBias = bias;
                var keep = RenderTexture.active; RenderTexture.active = rt; var o = new Texture2D(t.width, t.height, TextureFormat.RGB24, false, !colour);
                o.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0); RenderTexture.active = keep; RenderTexture.ReleaseTemporary(rt);
                if (normal)
                {
                    var px = o.GetPixels32();
                    for (int i = 0; i < px.Length; i++) { float a = px[i].r / 127.5f - 1f, b = px[i].g / 127.5f - 1f; px[i].b = (byte)Mathf.RoundToInt((Mathf.Sqrt(Mathf.Clamp01(1f - a * a - b * b)) + 1f) * 127.5f); }
                    o.SetPixels32(px);
                }
                File.WriteAllBytes(Path.Combine(to, name + ".png"), o.EncodeToPNG()); Object.DestroyImmediate(o);
                sb.Append($"{name} {t.width}x{t.height} {t.format} {t.mipmapCount} mips; "); n++;
            }
            say(sb + $"{n} written to {to}");
        }
        static bool GraphicsFormatUtilityIsSRGB(Texture2D t) => UnityEngine.Experimental.Rendering.GraphicsFormatUtility.IsSRGBFormat(t.graphicsFormat);

        /// <summary>What the building sets weigh (the textures the table loads, GPU bytes of every mip).</summary>
        static void HbMemory(System.Action<string> say)
        {
            long all = 0; var sb = new StringBuilder("GPU memory of the building sets, every mip (MB): ");
            foreach (var k in TextureHDMap.BuildingKeys)
            {
                long n = 0;
                foreach (var x in new[] { "", TextureHD.NormalSuffix, TextureHD.RoughSuffix, TextureHD.AOSuffix, TextureHD.NightSuffix })
                {
                    var t = AssetDatabase.LoadAssetAtPath<Texture2D>(TextureHD.EditorSrcRoot + k + x + ".png");
                    if (t != null) n += HbBytes(t.width, t.height, t.format, t.mipmapCount);
                }
                all += n; sb.Append($"{k} {n / 1048576f:0.0}, ");
            }
            long arr = 0; int slices = 0;
            foreach (var x in new[] { "_col", "_nrm", "_mask" })
            {
                var a = AssetDatabase.LoadAssetAtPath<Texture2DArray>(TextureHD.EditorSrcRoot + TextureHDMap.FacadeArrayKey + x + ".asset");
                if (a != null) { arr += HbBytes(a.width, a.height, a.format, a.mipmapCount) * a.depth; slices = a.depth; }
            }
            sb.Append($"facade arrays {arr / 1048576f:0.0} ({slices} slices, 3 of them there before), in all {(all + arr) / 1048576f:0.0}");
            say(sb.ToString());
        }
        static long HbBytes(int w, int h, TextureFormat f, int mips)
        {
            long n = 0;
            for (int m = 0; m < mips; m++) { int a = Mathf.Max(1, w >> m), b = Mathf.Max(1, h >> m); n += f == TextureFormat.RGBA32 ? a * b * 4L : Mathf.Max(1, (a + 3) / 4) * Mathf.Max(1, (b + 3) / 4) * (f == TextureFormat.BC4 || f == TextureFormat.DXT1 ? 8L : 16L); }
            return n;
        }

        /// <summary>The frame's cost, OLD against NEW, swapped ABBA in one process: each frame waited for (a 1-pixel read
        /// back), median of 40. The editor's CPU cost is in it on both sides; only the difference means anything.</summary>
        static void HbCost(Camera cam, CityMeshTrees mt, string id, Vector3 eye, Quaternion rot, System.Action<string> say)
        {
            var rt = new RenderTexture(2560, 1440, 32, RenderTextureFormat.ARGB32); rt.Create();
            var probe = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            var res = new[] { new List<double>(), new List<double>() };
            cam.transform.SetPositionAndRotation(eye, rot);
            if (mt != null) mt.Forest.DrawNow(cam);
            foreach (int st in new[] { 0, 1, 1, 0, 0, 1 })
            {
                TextureHD.BuildingsHD = st == 1; PSXTexDecode.StampAll();
                var times = new List<double>();
                for (int f = 0; f < 50; f++)
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    var keep = cam.targetTexture; cam.targetTexture = rt; cam.Render(); cam.targetTexture = keep;
                    var prev = RenderTexture.active; RenderTexture.active = rt; probe.ReadPixels(new Rect(0, 0, 1, 1), 0, 0, false); RenderTexture.active = prev;
                    if (f >= 10) times.Add(sw.Elapsed.TotalMilliseconds);
                }
                times.Sort(); res[st].Add(times[times.Count / 2]);
            }
            say(string.Format(CultureInfo.InvariantCulture, "COST at {0}, 2560x1440, ms a frame (median of 40, three blocks each, ABBA): OLD {1:0.00} {2:0.00} {3:0.00} | NEW {4:0.00} {5:0.00} {6:0.00}",
                id, res[0][0], res[0][1], res[0][2], res[1][0], res[1][1], res[1][2]));
            rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(probe);
        }
    }
}
