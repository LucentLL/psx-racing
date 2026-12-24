using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// Two passes of <see cref="BakedLightShots"/> in one play run each (2026-12-23), PSX_BL_SPOT:
    ///   limbs                 the stage's scanned beeches (<see cref="StageBeechLimbs"/>): of two trees of each species the
    ///                         nearest to the road with a clear view, from the driver's eye on the road at 12 m, old and new,
    ///                         in summer and in fall; then each mesh level and the far card of the first of them at 40 m.
    ///   snowedge@7868,2579    the ploughed snow edge (<see cref="SnowWindrow"/>) at those metres: chase and seat in snow;
    ///                         then fall -> snow three times over, with the frame of the change and the ones after it.
    ///   trunks@8694           a stage tree's trunk in its own crown's shade, off and on (<see cref="Trunks"/>).
    /// Pictures &lt;prefix&gt;_&lt;name&gt;_*.png beside the others.
    /// </summary>
    static class StageLookPasses
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static void Set(object o, string f, object v) => o.GetType().GetField(f, Any).SetValue(o, v);
        static void Call(object o, string m) => o.GetType().GetMethod(m, Any, null, System.Type.EmptyTypes, null).Invoke(o, null);
        static System.Text.StringBuilder L => BakedLightShots.log;

        /// <summary>The forest's own distances as the scene holds them (its start scales them), read before play.</summary>
        static float[] asBuilt; static MeshForest.Variant[] scene;
        public static void BeforePlay()
        {
            foreach (var f in Object.FindObjectsByType<MeshForest>(FindObjectsInactive.Exclude))
            { asBuilt = new[] { f.lod0To, f.lod1To, f.meshRange, f.farRange, f.band0, f.band1, f.band2 }; scene = (MeshForest.Variant[])f.variants.Clone(); }
        }

        static void Restart(MeshForest f, MeshForest.Variant[] from, bool on, Vector3 mul)
        {
            Call(f, "ReleaseGpu");
            f.variants = (MeshForest.Variant[])from.Clone();
            f.lod0To = asBuilt[0]; f.lod1To = asBuilt[1]; f.meshRange = asBuilt[2]; f.farRange = asBuilt[3]; f.band0 = asBuilt[4]; f.band1 = asBuilt[5]; f.band2 = asBuilt[6];
            StageBeechLimbs.On = on; MeshForest.TourLodMul = mul;
            Set(f, "gpuTried", false); Set(f, "lastDress", -2); Set(f, "coniferD2", null);
            Call(f, "Init");
        }

        public static IEnumerator Limbs(MonoBehaviour run, Camera cam, TrackPath path, CarController player, System.Func<string, IEnumerator> grab)
        {
            MeshForest forest = null;
            foreach (var f in Object.FindObjectsByType<MeshForest>(FindObjectsInactive.Exclude)) if (!f.pooled) forest = f;
            if (forest == null || scene == null) { L.AppendLine("  no stage forest"); yield break; }
            var from = scene;
            // where every tall plant stands
            var at = new Vector3[forest.inst.Length]; var tall = new List<int>();
            for (int i = 0; i < at.Length; i++)
            {
                at[i] = forest.transform.TransformPoint(forest.inst[i]);
                if (from[(int)forest.instScaleVar[i].y].height * forest.instScaleVar[i].x > 4f) tall.Add(i);
            }
            var rig = cam.GetComponent<ChaseCamera>();
            float half = path.roadWidth * 0.5f;
            var picks = new List<(string who, int i, int wp)>();
            foreach (var sp in new[] { "beech_tree_07", "beech_tree_03", "beech_tree_06", "beech_tree_02" })
            {
                var c = new List<(float score, int i, int wp)>();
                foreach (int i in tall)
                {
                    if (from[(int)forest.instScaleVar[i].y].lods[0].name != sp + "_LOD0") continue;
                    int w = path.NearestIndex(at[i]); if (w < 14 || w > path.Count - 6) continue;
                    var d = at[i] - path.GetPoint(w); if (Mathf.Abs(d.y) > 2.5f) continue; d.y = 0f;
                    float off = d.magnitude - half; if (off < 1f || off > 9f) continue;
                    // a clear view from 12 m and from 40 m: nothing tall within 0.9 m of the line of sight
                    float block = 0f;
                    foreach (float back in new[] { 12f, 40f })
                    {
                        Vector3 e = path.GetPoint(Mathf.Max(1, w - Mathf.RoundToInt(back / path.spacing))), s = at[i] - e; s.y = 0f; float len = s.magnitude; s /= Mathf.Max(len, 0.1f);
                        foreach (int j in tall)
                        {
                            if (j == i) continue; var q = at[j] - e; q.y = 0f; float t = Vector3.Dot(q, s);
                            if (t < 1f || t > len - 0.5f) continue; if ((q - s * t).sqrMagnitude < 0.81f) block += back < 20f ? 10f : 4f;
                        }
                    }
                    c.Add((off + block, i, w));
                }
                c.Sort((x, y) => x.score.CompareTo(y.score));
                int got = 0;
                foreach (var t in c) { if (got >= (sp == "beech_tree_07" ? 2 : 1)) break; picks.Add((sp.Substring(11) + (char)('a' + got), t.i, t.wp)); got++; L.AppendLine($"  {sp} {got}: plant {t.i} at {t.wp * path.spacing:0} m, score {t.score:0.0} (metres off the road's edge, + 10 a tree in the way)"); }
                if (got == 0) L.AppendLine("  no " + sp + " near this road");
            }
            if (rig != null) rig.enabled = false;
            IEnumerator Look(int i, int wp, float back, float fov, string file)
            {
                int w = Mathf.Max(1, wp - Mathf.RoundToInt(back / path.spacing));
                Vector3 fwd = path.GetPoint(w + 1) - path.GetPoint(w - 1); fwd.y = 0f; fwd.Normalize(); var right = Vector3.Cross(Vector3.up, fwd);
                player.TeleportTo(path.GetPoint(Mathf.Max(1, w - 6)) + right * (half * 0.5f) + Vector3.up * 0.4f, Quaternion.LookRotation(fwd, Vector3.up));   // (the car behind the eye)
                Vector3 eye = path.GetPoint(w) + right * (half * 0.5f) + Vector3.up * 1.25f, look = at[i] + Vector3.up * (back < 20f ? 3.4f : 3.0f);
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye));
                float was = cam.fieldOfView; cam.fieldOfView = fov;
                yield return grab(file);
                cam.fieldOfView = was;
            }
            string stem = BakedLightShots.prefix + "_" + BakedLightShots.name + "_";
            foreach (var season in new[] { Season.Summer, Season.Fall })
            {
                LifeSim.DebugWorldOps.SetDay(LifeSim.DebugWorldOps.DayIn(season));
                yield return new WaitForSecondsRealtime(2f);
                foreach (bool on in new[] { false, true })
                {
                    Restart(forest, from, on, Vector3.one);
                    yield return new WaitForSecondsRealtime(1f);
                    foreach (var p in picks) yield return Look(p.i, p.wp, 12f, 60f, stem + "limb" + p.who + "_" + season + (on ? "_new" : "_old"));
                    if (picks.Count > 0) yield return Look(picks[0].i, picks[0].wp, 40f, 20f, stem + "limb" + picks[0].who + "_40m_" + season + (on ? "_new" : "_old"));
                }
                if (picks.Count == 0) continue;
                // every level of the cured tree at 40 m (the ground it is really shown at is far past that)
                L.AppendLine($"  levels change at {forest.lod0To:0} / {forest.lod1To:0} / {forest.meshRange:0} m here");
                Vector3 real = new Vector3(forest.lod0To, forest.lod1To, forest.meshRange);
                var want = new[] { new Vector3(15f, real.y, real.z), new Vector3(8f, 20f, real.z), new Vector3(5f, 10f, 24f) };
                for (int l = 0; l < 3; l++)
                {
                    Restart(forest, from, true, new Vector3(want[l].x / real.x, want[l].y / real.y, want[l].z / real.z));
                    yield return new WaitForSecondsRealtime(1f);
                    yield return Look(picks[0].i, picks[0].wp, 40f, 20f, stem + "limb" + picks[0].who + "_40m_" + season + "_new_level" + (l + 1));
                }
                Restart(forest, from, true, Vector3.one);
            }
            MeshForest.TourLodMul = Vector3.one; StageBeechLimbs.On = true;
            if (rig != null) rig.enabled = true;
        }

        /// <summary>The city kit's own scanned beeches (their nearest level) stood on this road for the picture, 13 m before the
        /// eye, with the limbs' bark in the sheet's mean (12-20) and in the scan's colour at the seam (12-23).</summary>
        public static IEnumerator CityBark(string at, Camera cam, TrackPath path, CarController player, System.Func<string, IEnumerator> grab)
        {
            var kit = Resources.Load<CityTreeKit>("CityTreeKit"); if (kit == null) { L.AppendLine("  no city tree kit"); yield break; }
            var old = new Dictionary<string, Color> { { "02", new Color(0.403f / 0.425f, 0.394f / 0.426f, 0.377f / 0.403f) }, { "03", new Color(0.332f / 0.425f, 0.317f / 0.426f, 0.286f / 0.403f) },
                                                      { "06", new Color(0.275f / 0.425f, 0.270f / 0.426f, 0.248f / 0.403f) }, { "07", new Color(0.262f / 0.425f, 0.260f / 0.426f, 0.236f / 0.403f) } };
            var now = new Dictionary<string, Color> { { "02", new Color(0.460f / 0.433f, 0.456f / 0.434f, 0.448f / 0.413f) }, { "03", new Color(0.354f / 0.433f, 0.340f / 0.434f, 0.305f / 0.413f) },
                                                      { "06", new Color(0.355f / 0.433f, 0.355f / 0.434f, 0.344f / 0.413f) }, { "07", new Color(0.344f / 0.433f, 0.347f / 0.434f, 0.324f / 0.413f) } };
            int w = Mathf.Clamp(Mathf.RoundToInt(float.Parse(at, System.Globalization.CultureInfo.InvariantCulture) / path.spacing), 8, path.Count - 8);
            Vector3 p0 = path.GetPoint(w), fwd = path.GetPoint(w + 1) - path.GetPoint(w - 1); fwd.y = 0f; fwd.Normalize(); var right = Vector3.Cross(Vector3.up, fwd);
            player.TeleportTo(path.GetPoint(Mathf.Max(1, w - 6)) + Vector3.up * 0.4f, Quaternion.LookRotation(fwd, Vector3.up));
            var rig = cam.GetComponent<ChaseCamera>(); if (rig != null) rig.enabled = false;
            string stem = BakedLightShots.prefix + "_city_bark_";
            foreach (var season in new[] { Season.Summer, Season.Fall })
            {
                LifeSim.DebugWorldOps.SetDay(LifeSim.DebugWorldOps.DayIn(season)); yield return new WaitForSecondsRealtime(1.5f);
                var made = new List<Object>(); int n = 0;
                foreach (var name in new[] { "beech_tree_06_r3_av", "beech_tree_07_r3_av", "beech_tree_03_r3_lb", "beech_tree_02_r3_ln" })
                {
                    int v = System.Array.IndexOf(kit.names, name); if (v < 0) { L.AppendLine("  no " + name); continue; }
                    var vr = kit.variants[v]; var go = new GameObject("citybark " + name); made.Add(go);
                    go.transform.SetPositionAndRotation(p0 + fwd * 13f + right * ((n++ - 1.5f) * 3.4f), Quaternion.Euler(0f, 40f * n, 0f));
                    var q = new GameObject("mesh"); q.transform.SetParent(go.transform, false);
                    q.transform.localPosition = vr.pre.GetColumn(3); q.transform.localRotation = vr.pre.rotation; q.transform.localScale = vr.pre.lossyScale;
                    var ms = (Material[])vr.mats.Clone(); string b = name.Substring(11, 2);
                    for (int s = 0; s < ms.Length; s++)
                    {
                        if (vr.leafSub[s] && vr.leafDress != null && vr.leafDress.Length == 5 && vr.leafDress[(int)season] != null) ms[s] = vr.leafDress[(int)season];
                        else if (ms[s] != null && ms[s].name.Contains("_limbs_")) { ms[s] = new Material(ms[s]) { name = "bark" + b }; made.Add(ms[s]); L.AppendLine($"  {name}: limbs in {vr.mats[s].name}, colour in the kit {vr.mats[s].GetColor("_Color")}"); }
                    }
                    q.AddComponent<MeshFilter>().sharedMesh = vr.lods[0]; q.AddComponent<MeshRenderer>().sharedMaterials = ms;
                }
                Vector3 eye = p0 + Vector3.up * 1.6f; cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(p0 + fwd * 13f + Vector3.up * 4.2f - eye));
                foreach (bool on in new[] { false, true })
                {
                    foreach (var o in made) if (o is Material m) m.SetColor("_Color", (on ? now : old)[m.name.Substring(4)]);
                    yield return grab(stem + season + (on ? "_new" : "_old"));
                }
                foreach (var o in made) Object.Destroy(o);
                yield return null;
            }
            if (rig != null) rig.enabled = true;
        }

        /// <summary>trunks@8694 (trunkshade-1223): the trunks beside the road there with their own crown's shade off and on, one frozen
        /// moment for both: from a driver's eye 15 m before the spot (road) and up at the trunks (up), at noon and in a low sun, 2.5 m
        /// farther on (0.1 s at 90 km/h), in summer; then two proofs: _PSXTrunkShade at 0 is the city's light (no pair needed), and
        /// with the meshes only 24 m deep all behind them is a far card.</summary>
        public static IEnumerator Trunks(string at, Camera cam, TrackPath path, CarController player, System.Func<string, IEnumerator> grab)
        {
            MeshForest forest = null;
            foreach (var f in Object.FindObjectsByType<MeshForest>(FindObjectsInactive.Exclude)) if (!f.pooled) forest = f;
            var sun = Object.FindAnyObjectByType<PSXGlobals>()?.sun; if (forest == null || sun == null || scene == null) { L.AppendLine("  no stage forest or no sun"); yield break; }
            int id = Shader.PropertyToID("_PSXTrunkShade");
            L.AppendLine($"  _PSXTrunkShade as the game sets it here: {Shader.GetGlobalFloat(id)}, bare dress {Shader.GetGlobalFloat("_PSXBareDress")}");
            int w = Mathf.Clamp(Mathf.RoundToInt(float.Parse(at, System.Globalization.CultureInfo.InvariantCulture) / path.spacing), 8, path.Count - 8);
            Vector3 p0 = path.GetPoint(w), fwd = path.GetPoint(w + 1) - path.GetPoint(w - 1); fwd.y = 0f; fwd.Normalize(); var right = Vector3.Cross(Vector3.up, fwd);
            player.TeleportTo(p0 + right * (path.roadWidth * 0.25f) + Vector3.up * 0.4f, Quaternion.LookRotation(fwd, Vector3.up));
            var rig = cam.GetComponent<ChaseCamera>(); if (rig != null) rig.enabled = false;
            Vector3 eye = p0 - fwd * 15f - right * (path.roadWidth * 0.25f) + Vector3.up * 1.25f, road = p0 + right * 14f + Vector3.up * 1.6f, up = p0 + right * 16f + Vector3.up * 8.5f;
            string stem = BakedLightShots.prefix + "_" + BakedLightShots.name + "_trunks_";
            IEnumerator Pair(string what, Vector3 e, Vector3 look)
            {
                cam.transform.SetPositionAndRotation(e, Quaternion.LookRotation(look - e));
                yield return new WaitForSecondsRealtime(0.4f);
                Time.timeScale = 0f;
                Shader.SetGlobalFloat(id, 0f); yield return grab(stem + what + "_old");
                Shader.SetGlobalFloat(id, 1f); yield return grab(stem + what + "_new");
                Time.timeScale = 1f;
            }
            IEnumerator Hour(string h)
            {
                TimeOfDay.Apply(System.Array.FindIndex(TimeOfDay.All, t => t.name == h), sun); yield return new WaitForSecondsRealtime(1.5f);
                L.AppendLine($"  {h}: the sun {-Mathf.Asin(sun.transform.forward.y) * Mathf.Rad2Deg:0} degrees up, shadow strength {Shader.GetGlobalVector("_PSXShadowParams").x:0.00}, sky {Shader.GetGlobalVector("_PSXSkyParams").x:0.00}");
            }
            yield return new WaitForSecondsRealtime(3f);
            yield return Hour("NOON"); yield return Pair("NOON_road", eye, road); yield return Pair("NOON_up", eye, up); yield return Pair("NOON_up_on", eye + fwd * 2.5f, up + fwd * 2.5f);
            yield return Hour("AFTERNOON"); yield return Pair("AFTERNOON_up", eye, up);
            yield return Hour("SUNSET"); yield return Pair("SUNSET_road", eye, road); yield return Pair("SUNSET_up", eye, up); yield return Pair("SUNSET_up_on", eye + fwd * 2.5f, up + fwd * 2.5f);
            yield return Hour("NOON");
            LifeSim.DebugWorldOps.SetDay(LifeSim.DebugWorldOps.DayIn(Season.Summer)); yield return new WaitForSecondsRealtime(2f); yield return Pair("NOON_summer_road", eye, road);
            LifeSim.DebugWorldOps.SetDay(LifeSim.DebugWorldOps.DayIn(Season.Winter)); yield return new WaitForSecondsRealtime(2f); yield return Pair("NOON_winter_up", eye, up);
            LifeSim.DebugWorldOps.SetDay(LifeSim.DebugWorldOps.DayIn(Season.Fall)); yield return new WaitForSecondsRealtime(2f);
            Restart(forest, scene, true, new Vector3(5f / forest.lod0To, 10f / forest.lod1To, 24f / forest.meshRange)); yield return new WaitForSecondsRealtime(1.5f);
            L.AppendLine($"  meshes to {forest.meshRange:0} m now, far cards behind them"); yield return Pair("NOON_cards_road", eye, road);
            Restart(forest, scene, true, Vector3.one);
            if (rig != null) rig.enabled = true;
        }

        static int Ridges(out int meshes)
        {
            meshes = 0; int roots = 0;
            foreach (var m in Resources.FindObjectsOfTypeAll<Mesh>()) if (m.name.StartsWith("windrow")) meshes++;
            foreach (var g in Resources.FindObjectsOfTypeAll<GameObject>()) if (g.name == "~SnowWindrow") roots++;
            return roots;
        }

        public static IEnumerator SnowEdge(string at, Camera cam, TrackPath path, CarController player, System.Func<string, IEnumerator> grab, System.Action<string> now)
        {
            int bad = 0; Application.LogCallback hear = (msg, st, ty) => { if (ty == LogType.Error || ty == LogType.Exception) { bad++; if (bad < 6) L.AppendLine("  " + ty + ": " + msg); } };
            Application.logMessageReceived += hear;
            string stem = BakedLightShots.prefix + "_" + BakedLightShots.name + "_";
            L.AppendLine($"  snow rows: snowhd {SnowHD.Live}, snowbank {SnowHD.Bank}"); SnowHD.Bank = true;
            int fall = LifeSim.DebugWorldOps.DayIn(Season.Fall), winter = LifeSim.DebugWorldOps.DayIn(Season.Winter);
            void Snow() { LifeSim.DebugWorldOps.SetWeather((int)Weather.Snow); LifeSim.DebugWorldOps.SetDay(winter); }
            void Fall() { LifeSim.DebugWorldOps.SetWeather((int)Weather.Clear); LifeSim.DebugWorldOps.SetDay(fall); }
            string[] places = at.Split(',');
            for (int k = 0; k < places.Length; k++)
            {
                int w = Mathf.Clamp(Mathf.RoundToInt(float.Parse(places[k], System.Globalization.CultureInfo.InvariantCulture) / path.spacing), 2, path.Count - 3);
                Vector3 fwd = path.GetPoint(w + 1) - path.GetPoint(w - 1); fwd.y = 0f; fwd.Normalize(); var right = Vector3.Cross(Vector3.up, fwd);
                float lift = player.transform.position.y - path.GetPoint(path.NearestIndex(player.transform.position)).y;
                player.TeleportTo(path.GetPoint(w) + right * (path.roadWidth * 0.25f) + Vector3.up * lift, Quaternion.LookRotation(fwd, Vector3.up));
                if (k == 0)
                {
                    Fall(); yield return new WaitForSecondsRealtime(3f);
                    yield return grab(stem + "edge_0_fall");
                    for (int again = 0; again < 3; again++)
                    {
                        int r0 = Ridges(out int m0); Snow(); now(stem + "edge_1_frame0_" + again);   // (drawn at the end of THIS frame)
                        for (int f = 0; f < 8; f++)
                        {
                            yield return null; int r = Ridges(out int m);
                            L.AppendLine($"  change {again + 1}, {f + 1} frames on: {r} ridges, {m} meshes (before it {r0}, {m0}); dress {SeasonDress.AppliedDress}");
                            if (again == 2 && (f == 0 || f == 1 || f == 4)) now(stem + "edge_1_frame" + (f + 1));
                        }
                        yield return new WaitForSecondsRealtime(1.5f);
                        if (again == 2) break;
                        Fall(); for (int f = 0; f < 7; f++) yield return null;
                        int rf = Ridges(out int mf); L.AppendLine($"  back to fall, 7 frames on: {rf} ridges, {mf} meshes");
                        yield return new WaitForSecondsRealtime(0.5f);
                    }
                }
                yield return new WaitForSecondsRealtime(3f);
                yield return grab(stem + "edge_2_snow_" + places[k] + "_chase");
                ChaseCamera.SetView(ChaseCamera.View.Cockpit); yield return new WaitForSecondsRealtime(1.5f);
                yield return grab(stem + "edge_2_snow_" + places[k] + "_seat");
                ChaseCamera.SetView(ChaseCamera.View.Chase); yield return new WaitForSecondsRealtime(1f);
            }
            Application.logMessageReceived -= hear;
            L.AppendLine($"  errors heard: {bad}");
        }
    }
}
