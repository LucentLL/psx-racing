using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    public static partial class CityRefSpots
    {
        /// <summary>SMALL BUILDINGS 2 (2026-12-21): PSX_HM_CHURCH = "id|lat|lon;..." - the church
        /// (LowRise class) nearest each point within 1.5 km, from the street in front of its long
        /// side, 1.6 m eye, 22 m out, and three-quarter from its street end. Trees as they stand.</summary>
        static int Sb2ChurchShots(Camera cam, Light sun, CityWorld world, CityMap map, string[] tiers, string tag, StringBuilder log)
        {
            var I = CultureInfo.InvariantCulture;
            string spec = System.Environment.GetEnvironmentVariable("PSX_HM_CHURCH") ?? "";
            int n = 0;
            foreach (var item in spec.Split(';'))
            {
                var p = item.Split('|');
                if (p.Length < 3) continue;
                if (!CityMeshes.Sb2ChurchNear(map, LL(double.Parse(p[1], I), double.Parse(p[2], I)), 1500f, out var f)) { log.Append($"{p[0]}: no church within 1.5 km\n"); continue; }
                Vector2 u = f.u.normalized, v = new Vector2(-u.y, u.x);
                // the long side nearer a street
                Vector2 side = v;
                if (map.NearestRoadPoint(f.centre, 150f, true, out int ei, out float s, out _) && Vector2.Dot(map.edges[ei].PointAt(s) - f.centre, v) < 0f) side = -v;
                Vector2 e2 = f.centre + side * (f.hv + 22f);
                float g = CityElevation.GroundY(map, e2.x, e2.y), gc = CityElevation.GroundY(map, f.centre.x, f.centre.y);
                Vector3 eye = new Vector3(e2.x, g + 1.6f, e2.y), at = new Vector3(f.centre.x, gc + 4f, f.centre.y);
                Vector2 e3 = f.centre + side * (f.hv + 14f) + u * (f.hu + 14f);
                Vector3 eye3 = new Vector3(e3.x, CityElevation.GroundY(map, e3.x, e3.y) + 1.6f, e3.y);
                world.EnsureRing(new Vector3(f.centre.x, gc, f.centre.y), 1);
                var poses = new List<(string name, Vector3 eye, Quaternion r)>
                {
                    ("side", eye, Quaternion.LookRotation(at - eye)),
                    ("three", eye3, Quaternion.LookRotation(at - eye3)),
                };
                log.Append(string.Format(I, "{0}: church at ({1:0.0}, {2:0.0}) {3}, {4:0} x {5:0} m\n", p[0], f.centre.x, f.centre.y, LatLonOf(f.centre.x, f.centre.y), f.hu * 2f, f.hv * 2f));
                n += HmShoot(cam, sun, "hm_" + p[0], poses, Pick("PSX_HM_HOURS", "noon,night"), tiers, tag, log);
                world.DropAll();
            }
            // PSX_HM_SPOT = "id|lat|lon|bearing;..." - a driver's eye (1.2 m) on the road point nearest, looking
            // along the bearing (0 north, 90 east) and 35 degrees to either side (the frontages); bearing "at": from 12 m
            // before that road point, looking AT the place itself (a house's front from the passing car); a place may be "x:123.4|z:567.8"
            spec = System.Environment.GetEnvironmentVariable("PSX_HM_SPOT") ?? "";
            foreach (var item in spec.Split(';'))
            {
                var p = item.Split('|');
                if (p.Length < 4) continue;
                Vector2 at = p[1].StartsWith("x:") ? new Vector2(float.Parse(p[1].Substring(2), I), float.Parse(p[2].Substring(2), I)) : LL(double.Parse(p[1], I), double.Parse(p[2], I));
                if (!map.NearestRoadPoint(at, 200f, true, out int ei, out float s, out _)) { log.Append($"{p[0]}: no road\n"); continue; }
                var e = map.edges[ei]; if (p[3] == "at") s = s > 12f ? s - 12f : s + 12f; Vector2 q = e.PointAt(s);
                Vector3 fw;
                if (p[3] == "at") fw = new Vector3(at.x - q.x, 0f, at.y - q.y).normalized; else
                if (p[3] == "road") { var tg = e.TangentAt(s).normalized; fw = new Vector3(tg.x, 0f, tg.y); }   // along the street
                else { float br = float.Parse(p[3], I) * Mathf.Deg2Rad; fw = new Vector3(Mathf.Sin(br), 0f, Mathf.Cos(br)); }
                Vector3 eye = new Vector3(q.x, e.YAt(s) + 1.2f, q.y) + Vector3.Cross(Vector3.up, fw) * (e.width * 0.25f);
                world.EnsureRing(eye, 2);
                var poses = new List<(string name, Vector3 eye, Quaternion r)>
                {
                    ("chase", eye - fw * 5.5f + Vector3.up * 1.1f, Quaternion.LookRotation(fw * 40f + Vector3.up * 0.2f)),   // (where the chase camera hangs; no car in it)
                    ("ahead", eye, Quaternion.LookRotation(fw * 40f + Vector3.up * 1.5f)),
                    ("right", eye, Quaternion.LookRotation(Quaternion.AngleAxis(35f, Vector3.up) * fw * 30f + Vector3.up * 2.5f)),
                    ("left", eye, Quaternion.LookRotation(Quaternion.AngleAxis(-35f, Vector3.up) * fw * 30f + Vector3.up * 2.5f)),
                };
                log.Append(string.Format(I, "{0}: '{1}' eye ({2:0.0}, {3:0.0}) bearing {4}\n", p[0], e.name, eye.x, eye.z, p[3]));
                n += HmShoot(cam, sun, "hm_" + p[0], poses, Pick("PSX_HM_HOURS", "noon,night"), tiers, tag, log);
                world.DropAll();
            }
            // PSX_HM_STRIP = "id|lat|lon|radius;..." (round 5) - the strip centre with the longest front near the point:
            // "lot" a driver's eye in its car park 15 m off the fronts looking along them, "nose" parked nose-in 6.5 m
            // off, "street" on the nearest street within 120 m
            spec = System.Environment.GetEnvironmentVariable("PSX_HM_STRIP") ?? "";
            var usedFp = new HashSet<int>();
            foreach (var item in spec.Split(';'))
            {
                var p = item.Split('|');
                if (p.Length < 4) continue;
                if (!CityMeshes.Sb3StripNear(map, LL(double.Parse(p[1], I), double.Parse(p[2], I)), float.Parse(p[3], I), usedFp, out int fi, out var fa, out var fc, out var fn, p.Length > 4 ? int.Parse(p[4]) : 0))
                { log.Append($"{p[0]}: no strip centre\n"); continue; }
                usedFp.Add(fi);
                float len = Vector2.Distance(fa, fc); Vector2 dir = (fc - fa) / len, mid = (fa + fc) * 0.5f;
                Vector3 At(Vector2 q, float up) => new Vector3(q.x, CityElevation.GroundY(map, q.x, q.y) + up, q.y);
                Vector2 q1 = mid - dir * Mathf.Min(len * 0.35f, 16f) + fn * 15f, q2 = mid + dir * 3f + fn * 6.5f;
                Vector3 e1 = At(q1, 1.2f), e2 = At(q2, 1.2f);
                world.EnsureRing(At(mid, 0f), 1);
                var poses = new List<(string name, Vector3 eye, Quaternion r)>
                {
                    ("lot", e1, Quaternion.LookRotation(At(mid + dir * 4f, 2.4f) - e1)),
                    ("nose", e2, Quaternion.LookRotation(At(mid - dir * 1.5f, 1.9f) - e2)),
                };
                string street = "none within 120 m";
                if (map.NearestRoadPoint(mid + fn * 8f, 120f, true, out int ei, out float s, out _))
                {
                    var e = map.edges[ei]; Vector2 q = e.PointAt(s);
                    Vector3 eye = new Vector3(q.x, e.YAt(s) + 1.2f, q.y);
                    if (Vector2.Dot(q - mid, fn) > 4f) { poses.Add(("street", eye, Quaternion.LookRotation(At(mid, 2.5f) - eye))); street = $"'{e.name}' {Vector2.Distance(q, mid):0} m"; }
                }
                log.Append(string.Format(I, "{0}: strip footprint {1} front {2:0} m at ({3:0.0}, {4:0.0}) {5}; street {6}\n", p[0], fi, len, mid.x, mid.y, LatLonOf(mid.x, mid.y), street));
                n += HmShoot(cam, sun, "hm_" + p[0], poses, Pick("PSX_HM_HOURS", "noon,night"), tiers, tag, log);
                world.DropAll();
                // (round 8) its copy past the far plane from the last of those eyes, no tile standing: the same building must stand there
                var far = Sb3FarCopy(map, fi, log);
                if (far != null)
                {
                    n += HmShoot(cam, sun, "hm_" + p[0] + "_farcopy", poses.GetRange(poses.Count - 1, 1), Pick("PSX_HM_HOURS", "noon,night"), tiers, tag, log);
                    Object.DestroyImmediate(far.GetComponent<MeshFilter>().sharedMesh); Object.DestroyImmediate(far);
                    world.DropAll();
                }
            }
            // PSX_HM_PIECE = "id|lat|lon|food" or "...|portico" (round 6): the mapped shop nearest the point that is drawn as the
            // drive-through restaurant, or the nearest church with the columned portico (OLD: the same place)
            spec = System.Environment.GetEnvironmentVariable("PSX_HM_PIECE") ?? "";
            foreach (var item in spec.Split(';'))
            {
                var p = item.Split('|');
                if (p.Length < 4) continue;
                Vector2 at = LL(double.Parse(p[1], I), double.Parse(p[2], I)), c = Vector2.zero, fn = Vector2.zero;
                bool got = false;
                if (p[3] == "food")
                {
                    float best = 5000f * 5000f;
                    foreach (var f in map.footprints)
                        if (f != null && (f.centre - at).sqrMagnitude < best && CityMeshes.Sb4FoodSpot(map, f, out var nn)) { best = (f.centre - at).sqrMagnitude; c = f.centre; fn = nn; got = true; }
                }
                else if (sb4PorticoAt.TryGetValue(p[0], out var known)) { c = known.c; fn = known.n; got = true; }
                else
                {
                    bool was3 = CityMeshes.SmallBldg3On; CityMeshes.SmallBldg3On = true;
                    int tried = 0;
                    foreach (var f in CityMeshes.Sb4Churches(map, at, 4000f))
                    {
                        if (tried++ >= 14 || got) break;
                        Vector3 w = new Vector3(f.centre.x, CityElevation.GroundY(map, f.centre.x, f.centre.y), f.centre.y);
                        world.DropAll(); world.EnsureRing(w, 0);
                        if (CityPropKit.BldgNear(CityPropKit.ChurchPortico, w, 60f, out var m)) { Vector3 o = m.GetColumn(3), z = m.GetColumn(2); c = new Vector2(o.x, o.z); fn = new Vector2(z.x, z.z).normalized; got = true; }
                    }
                    world.DropAll(); CityMeshes.SmallBldg3On = was3;
                    if (got) sb4PorticoAt[p[0]] = (c, fn);
                    log.Append($"{p[0]}: {tried} churches looked at\n");
                }
                if (!got) { log.Append($"{p[0]}: no {p[3]} near\n"); continue; }
                Vector2 al = new Vector2(-fn.y, fn.x);
                Vector3 G(Vector2 q, float up) => new Vector3(q.x, CityElevation.GroundY(map, q.x, q.y) + up, q.y);
                world.EnsureRing(G(c, 0f), 1);
                Vector3 e1 = G(c + fn * 19f + al * 9f, 1.4f), look = G(c, 3.0f);
                var poses = new List<(string name, Vector3 eye, Quaternion r)> { ("front", e1, Quaternion.LookRotation(look - e1)) };
                if (map.NearestRoadPoint(c, 120f, true, out int ei, out float s, out _))
                {
                    var e = map.edges[ei]; Vector2 q = e.PointAt(s); var tg = e.TangentAt(s).normalized;
                    Vector2 q2 = e.PointAt(Mathf.Clamp(s - 18f, 0f, e.length));
                    Vector3 eye = new Vector3(q2.x, e.YAt(Mathf.Clamp(s - 18f, 0f, e.length)) + 1.2f, q2.y);
                    poses.Add(("street", eye, Quaternion.LookRotation(look - eye)));
                }
                log.Append(string.Format(I, "{0}: {1} at ({2:0.0}, {3:0.0}) {4}\n", p[0], p[3], c.x, c.y, LatLonOf(c.x, c.y)));
                n += HmShoot(cam, sun, "hm_" + p[0], poses, Pick("PSX_HM_HOURS", "noon,night"), tiers, tag, log);
                world.DropAll();
            }
            string timing = System.Environment.GetEnvironmentVariable("PSX_SB2_TIME");
            if (timing == "1" || timing == "3" && CityMeshes.SmallBldg3On) { if (timing == "3") Sb3Timing(cam, sun, world, map, log); else Sb2Timing(cam, sun, world, map, log); }   // (3: SMALLBLDG3 off / on, its pieces drawn)
            return n;
        }

        static readonly Dictionary<string, (Vector2 c, Vector2 n)> sb4PorticoAt = new Dictionary<string, (Vector2, Vector2)>();

        /// <summary>One footprint's far copy (CityMeshes.EmitProxy) as an object of its own, in the tiles' materials.</summary>
        static GameObject Sb3FarCopy(CityMap map, int fi, StringBuilder log)
        {
            var kit = CityKit.Get(); if (kit == null || kit.slots == null) return null;
            var o = new CityMeshes.ProxyOut();
            CityMeshes.EmitProxy(map, CityMeshes.NodeTrims(map), fi, o, Vector2.zero);
            if (o.v.Count == 0) { log.Append($"  footprint {fi}: no far copy\n"); return null; }
            Vector3 at = o.v[0].pos;
            var v = new List<Vector3>(); var nr = new List<Vector3>(); var col = new List<Color32>(); var uv = new List<Vector2>(); var fac = new List<Vector4>();
            foreach (var q in o.v) { v.Add(q.pos - at); nr.Add(new Vector3(q.nx, q.ny, q.nz).normalized); col.Add(q.col); uv.Add(q.uv); fac.Add(q.fac); }
            var m = new Mesh { name = "far copy " + fi };
            m.SetVertices(v); m.SetNormals(nr); m.SetColors(col); m.SetUVs(0, uv); m.SetUVs(1, fac);
            var use = new List<int>(); var mats = new List<Material>();
            for (int s = 0; s < o.t.Length; s++)
                if (o.t[s] != null && o.t[s].Count > 0 && s < kit.slots.Length && kit.slots[s] != null) { use.Add(s); mats.Add(kit.slots[s]); }
            m.subMeshCount = use.Count;
            for (int k = 0; k < use.Count; k++) m.SetTriangles(o.t[use[k]], k);
            m.RecalculateBounds();
            var go = new GameObject("far copy " + fi); go.transform.position = at;
            go.AddComponent<MeshFilter>().sharedMesh = m; go.AddComponent<MeshRenderer>().sharedMaterials = mats.ToArray();
            log.Append($"  footprint {fi}: far copy {o.v.Count} vertices, {use.Count} materials ({string.Join(", ", use.ConvertAll(s => ((CityMeshes.Slot)s).ToString()))}), plain far walls so far {CityMeshes.Sb3FarWalls}\n");
            return go;
        }

        /// <summary>BLDGCLT-3, THE COST: the main view's render time at the kerb of two dense house streets, the
        /// switch OFF and ON in alternating blocks inside this one process (the tiles dropped and built again for each
        /// block), at 2560x1440 (PC) and 1280x720 (a phone's render size; the Android quality tier itself is not
        /// switched in the editor). Each frame is waited for (a 1-pixel read back), so a frame is CPU submit + GPU.
        /// Noon, chase-height eye looking along the street.</summary>
        /// <summary>Letters h, s, l and p off and on, ms a frame. A batch editor has no player loop, so what is queued for drawing stays queued and is drawn
        /// again by every later render of the same call (the first version of this test ran from 56 to 1,668 ms that way). Therefore: at each place OFF first,
        /// before anything is queued there; ON queues its pieces ONCE; the pieces' box is small, so that a place does not draw the one before it.</summary>
        static void Sb3Timing(Camera cam, Light sun, CityWorld world, CityMap map, StringBuilder log)
        {
            var I = CultureInfo.InvariantCulture;
            var spots = new (string id, double lat, double lon)[] { ("southblvd (s)", 35.173172, -80.875983), ("slide19 (l)", 35.251798, -80.810356), ("dilworth (h)", 35.205589, -80.858297), ("farmpond (p)", 35.206228, -80.738397) };
            bool keep3 = CityMeshes.SmallBldg3On, keepS = CityMeshes.SmallBldg3StripOn, keepL = CityMeshes.SmallBldg3Long, keepP = CityMeshes.SmallBldg3Patio; float keepB = CityPropKit.BldgBoundsM;
            TimeOfDay.Apply(HourOf("noon"), sun);
            var probe = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            log.Append("SMALLBLDG3 TIMING 2 (2560 x 1440, processor and graphics card one after the other: median of 60 after 20, four rounds a state; OFF first, then ON, at each place)\n");
            foreach (var sp in spots)
            {
                if (!map.NearestRoadPoint(LL(sp.lat, sp.lon), 100f, true, out int ei, out float s, out _)) continue;
                var e = map.edges[ei]; Vector2 q = e.PointAt(s); var t2 = e.TangentAt(s).normalized;
                var eye = new Vector3(q.x, e.YAt(s) + 1.6f, q.y);
                var rot = Quaternion.LookRotation(new Vector3(t2.x, 0f, t2.y) * 40f + Vector3.up * 1.0f);
                CityPropKit.BldgBoundsM = 300f;
                for (int st = 0; st < 2; st++)
                {
                    bool on = st == 1;
                    CityMeshes.SmallBldg3On = on; CityMeshes.SmallBldg3StripOn = on && keepS; CityMeshes.SmallBldg3Long = on && keepL; CityMeshes.SmallBldg3Patio = on && keepP; CityMeshes.Sb3StripHeights(map);
                    world.DropAll(); world.EnsureRing(eye, 2);
                    var rt = new RenderTexture(2560, 1440, 32, RenderTextureFormat.ARGB32); rt.Create();
                    cam.transform.SetPositionAndRotation(eye, rot);
                    if (on) CityPropKit.DrawBldg(cam);
                    log.Append(string.Format(I, "  {0} {1}:", sp.id, on ? "ON " : "OFF"));
                    for (int round = 0; round < 4; round++)
                    {
                        var times = new List<double>();
                        for (int f = 0; f < 80; f++)
                        {
                            var sw = System.Diagnostics.Stopwatch.StartNew();
                            var req = new RenderPipeline.StandardRequest { destination = rt };
                            RenderPipeline.SubmitRenderRequest(cam, req);
                            var prev = RenderTexture.active; RenderTexture.active = rt;
                            probe.ReadPixels(new Rect(0, 0, 1, 1), 0, 0, false); RenderTexture.active = prev;
                            if (f >= 20) times.Add(sw.Elapsed.TotalMilliseconds);
                        }
                        times.Sort(); log.Append(string.Format(I, " {0:0.00}", times[times.Count / 2]));
                    }
                    if (on) log.Append($"   ({CityPropKit.BldgInstances} pieces, {CityPropKit.BldgDraws} draws, {CityPropKit.BldgTris} triangles)");
                    log.Append("\n");
                    rt.Release(); Object.DestroyImmediate(rt);
                }
            }
            CityMeshes.SmallBldg3On = keep3; CityMeshes.SmallBldg3StripOn = keepS; CityMeshes.SmallBldg3Long = keepL; CityMeshes.SmallBldg3Patio = keepP; CityMeshes.Sb3StripHeights(map); CityPropKit.BldgBoundsM = keepB;
            world.DropAll(); Object.DestroyImmediate(probe);
        }

        static void Sb2Timing(Camera cam, Light sun, CityWorld world, CityMap map, StringBuilder log, bool three = false)
        {
            var I = CultureInfo.InvariantCulture;
            var spots = three ? new (string id, double lat, double lon)[] { ("southblvd (s)", 35.173172, -80.875983), ("slide19 (l)", 35.251798, -80.810356), ("mill village (h)", 35.243087, -80.805515), ("dilworth (h)", 35.205589, -80.858297) }
                              : new (string id, double lat, double lon)[] { ("dilworth", 35.205589, -80.858297), ("millvillage", 35.244547, -80.800925) };
            var sizes = new (string name, int w, int h)[] { ("pc2560", 2560, 1440), ("small1280", 1280, 720) };
            bool keep = CityMeshes.SmallBldg2On, keep3 = CityMeshes.SmallBldg3On, keepS = CityMeshes.SmallBldg3StripOn, keepL = CityMeshes.SmallBldg3Long;
            TimeOfDay.Apply(HourOf("noon"), sun);
            var probe = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            log.Append((three ? "SMALLBLDG3 " : "SMALLBLDG2 ") + "TIMING (ms a frame: median of 60, after 15 warm-up; blocks OFF/ON alternate, 4 blocks)\n");
            foreach (var sp in spots)
            {
                Vector2 at = LL(sp.lat, sp.lon);
                if (!map.NearestRoadPoint(at, 100f, true, out int ei, out float s, out _)) continue;
                var e = map.edges[ei]; Vector2 q = e.PointAt(s); var t2 = e.TangentAt(s).normalized;
                Vector3 eye = new Vector3(q.x, e.YAt(s) + 1.6f, q.y);
                var rot = Quaternion.LookRotation(new Vector3(t2.x, 0f, t2.y) * 40f + Vector3.up * 1.0f);
                foreach (var sz in sizes)
                {
                    var res = new Dictionary<bool, List<double>> { { false, new List<double>() }, { true, new List<double>() } };
                    var tris = new Dictionary<bool, long>();
                    for (int block = 0; block < 4; block++)
                    {
                        bool on = (block % 2) == 1;
                        if (three) { CityMeshes.SmallBldg3On = on; CityMeshes.SmallBldg3StripOn = on && keepS; CityMeshes.SmallBldg3Long = on && keepL; CityMeshes.Sb3StripHeights(map); } else CityMeshes.SmallBldg2On = on;
                        world.DropAll(); world.EnsureRing(eye, 2);
                        long tc = 0;
                        foreach (var mf in world.GetComponentsInChildren<MeshFilter>())
                            if (mf.sharedMesh != null && (mf.transform.position - eye).sqrMagnitude < 450f * 450f)
                                for (int k = 0; k < mf.sharedMesh.subMeshCount; k++) tc += (long)mf.sharedMesh.GetIndexCount(k) / 3;
                        tris[on] = tc;
                        var rt = new RenderTexture(sz.w, sz.h, 32, RenderTextureFormat.ARGB32); rt.Create();
                        cam.transform.SetPositionAndRotation(eye, rot);
                        var times = new List<double>();
                        for (int f = 0; f < 75; f++)
                        {
                            var sw = System.Diagnostics.Stopwatch.StartNew();
                            if (three) CityPropKit.DrawBldg(cam);
                            var req = new RenderPipeline.StandardRequest { destination = rt };
                            if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
                            else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
                            var prev = RenderTexture.active; RenderTexture.active = rt;
                            probe.ReadPixels(new Rect(0, 0, 1, 1), 0, 0, false); RenderTexture.active = prev;
                            if (f >= 15) times.Add(sw.Elapsed.TotalMilliseconds);
                        }
                        rt.Release(); Object.DestroyImmediate(rt);
                        times.Sort(); res[on].Add(times[times.Count / 2]);
                    }
                    log.Append(string.Format(I, "  {0} {1}: OFF {2:0.00} / {3:0.00} ms, ON {4:0.00} / {5:0.00} ms; triangles within 450 m OFF {6:N0} ON {7:N0}\n",
                        sp.id, sz.name, res[false][0], res[false][1], res[true][0], res[true][1], tris[false], tris[true]));
                }
            }
            CityMeshes.SmallBldg2On = keep; CityMeshes.SmallBldg3On = keep3; CityMeshes.SmallBldg3StripOn = keepS; CityMeshes.SmallBldg3Long = keepL; CityMeshes.Sb3StripHeights(map);
            world.DropAll();
            Object.DestroyImmediate(probe);
        }
    }
}
