using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// BLDGMTN round 2 (12-21): ONE Unity run for the mountain towns' proof. First LakeLureTown2Proof.Run (the both-towns
    /// build, frames, counts, the edit tour, the culling drive), then the same scene in PLAY MODE (static batching as the
    /// player does it) and the town's frame cost there: the chase view every T3P_STEP metres through Lake Lure's town and
    /// village (4,900-7,950 m) and Bat Cave (10,900-11,900 m), each pose rendered at the owner's size and timed (submit +
    /// a one-pixel read back, the median of five), OLD and NEW by turns over the same poses, by day and by night, place by place (TownOLD / TownNEW
    /// shown one at a time). Silent (-psx-mute); run WITHOUT -quit (it exits itself).
    ///   -executeMethod PSXRacing.EditorTools.Town3Play.RunAll
    /// Report: T2_OUT/play_cost.txt.
    /// </summary>
    [InitializeOnLoad]
    public static class Town3Play
    {
        const string Key = "town3.play";
        static int frames;
        static string Out => Environment.GetEnvironmentVariable("T2_OUT") ?? Path.Combine(Path.GetDirectoryName(Application.dataPath), "T2Proof");
        static void Say(string s)
        {
            Directory.CreateDirectory(Out);
            File.AppendAllText(Path.Combine(Out, "play_cost.txt"), s + "\n");
            Debug.Log("[Town3Play] " + s);
        }

        static Town3Play()
        {
            if (!SessionState.GetBool(Key, false)) return;
            EditorApplication.update += Tick;
        }

        public static void RunAll()
        {
            try { LakeLureTown2Proof.Run(); }
            catch (Exception e) { Say("edit-mode proof THREW " + e); }
            Begin();
        }

        public static void Begin()
        {
            TrackCatalog.TrackDef def = null;
            foreach (var d in TrackCatalog.Scened) if (d.id == "LakeLure") def = d;
            if (def == null || !PSXScreenshotTool.Open(def, out _, out _)) { Say("no LakeLure scene"); EditorApplication.Exit(1); return; }
            Say($"play: LakeLure opened {DateTime.Now:HH:mm:ss}");
            SessionState.SetBool(Key, true);
            EditorApplication.update += Tick;
            EditorApplication.EnterPlaymode();
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) { if (frames > 0 && !EditorApplication.isPlayingOrWillChangePlaymode) Finish(); return; }
            frames++;
            if (frames < 120) return;
            // one pose a tick (12-23): in one long tick no frame ends, and D3D12 ran out of descriptors after some 3,000 pictures (r6)
            try { run ??= Measure().GetEnumerator(); if (run.MoveNext()) { EditorApplication.QueuePlayerLoopUpdate(); return; } } catch (Exception e) { Say("THREW " + e); }
            EditorApplication.update -= Tick;
            Finish();
        }
        static IEnumerator<int> run;

        static void Finish()
        {
            SessionState.SetBool(Key, false);
            Say("DONE " + DateTime.Now.ToString("HH:mm:ss"));
            EditorApplication.Exit(0);
        }

        static IEnumerable<int> Measure()
        {
            var tOld = GameObject.Find("TownOLD"); var tNew = GameObject.Find("TownNEW");
            if (tOld == null || tNew == null) { Say("no TownOLD / TownNEW in the played scene"); yield break; }
            int inBatch = 0; foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)) if (r.isPartOfStaticBatch) inBatch++;
            var cam = Camera.main;
            var s = new FarForestShots.Scene
            {
                id = "play", cam = cam, path = UnityEngine.Object.FindAnyObjectByType<TrackPath>(), sun = GameObject.Find("Sun")?.GetComponent<Light>(),
                globals = UnityEngine.Object.FindAnyObjectByType<PSXGlobals>(), dressing = UnityEngine.Object.FindAnyObjectByType<SeasonDress>(),
                forest = UnityEngine.Object.FindAnyObjectByType<MeshForest>(), sc = cam != null ? cam.GetComponent<StageCulling>() : null,
            };
            var car = UnityEngine.Object.FindAnyObjectByType<CarController>();
            s.player = car != null ? car.gameObject : null;
            if (cam == null || s.path == null || s.player == null) { Say($"parts missing cam {cam != null} path {s.path != null} car {s.player != null}"); yield break; }
            foreach (var cm in cam.GetComponents<MonoBehaviour>()) if (cm is ChaseCamera) cm.enabled = false;
            FarForestShots.Pose(s, 5000f, out var e0, out _, out _, out _);
            if (s.sc != null) s.sc.Configure(cam);
            int W = int.Parse(Environment.GetEnvironmentVariable("T3P_W") ?? Environment.GetEnvironmentVariable("T2_W") ?? "3840"), H = int.Parse(Environment.GetEnvironmentVariable("T3P_H") ?? "2054");
            float step = float.Parse(Environment.GetEnvironmentVariable("T3P_STEP") ?? "25", System.Globalization.CultureInfo.InvariantCulture);
            // the places by name: the village street is the one that decides
            var places = new[] { ("downtown + lake", 4900f, 6400f), ("inlet + lodge", 6400f, 6880f), ("VILLAGE STREET", 6880f, 7950f), ("Bat Cave", 10900f, 11900f) };
            var poses = new List<(int, Vector3, Quaternion, float)>();
            for (int k = 0; k < places.Length; k++)
                for (float m = places[k].Item2; m <= places[k].Item3; m += step) { FarForestShots.Pose(s, m, out var eye, out var rot, out var fov, out _); poses.Add((k, eye, rot, fov)); }
            var rt = new RenderTexture(W, H, 32, RenderTextureFormat.ARGB32); rt.Create();
            var one = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            var sw = new System.Diagnostics.Stopwatch();
            var rescan = typeof(SunShadows).GetField("scanned", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            var drawnAt = typeof(SunShadows).GetField("renderedFrame", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            var whole = new Dictionary<MeshRenderer, Mesh>(); var cut = new Dictionary<MeshRenderer, Mesh>(); foreach (var q in tNew.GetComponentsInChildren<MeshRenderer>(true)) whole[q] = q.GetComponent<MeshFilter>()?.sharedMesh;
            Mesh Without(MeshRenderer q, Material[] mats)
            {
                if (cut.TryGetValue(q, out var c)) return c; c = UnityEngine.Object.Instantiate(whole[q]);
                for (int k = 0; k < mats.Length && k < c.subMeshCount; k++) if (mats[k] != null && mats[k].name.Contains("Town3K_all_mk_trim")) c.SetTriangles(new int[0], k, false);
                return cut[q] = c;
            }
            var rs = new Dictionary<string, MeshRenderer[]> { ["old"] = tOld.GetComponentsInChildren<MeshRenderer>(true), ["new"] = tNew.GetComponentsInChildren<MeshRenderer>(true) };
            // what a part of the new town costs: the same without it ("new-lawn", "new-trim": the small painted parts, "new-shade": it throws no shadow)
            var lawns = new List<MeshRenderer>(); foreach (var q in rs["new"]) if (q.name.StartsWith("Lawn_")) lawns.Add(q);
            var trims = new List<(MeshRenderer r, Material[] with)>();
            foreach (var q in rs["new"]) { var a = q.sharedMaterials; int k = Array.FindIndex(a, m => m != null && m.name.Contains("Town3K_all_mk_trim")); if (k >= 0) trims.Add((q, a)); }
            var hdOf = new List<Material>(); foreach (var q in rs["new"]) foreach (var m in q.sharedMaterials) if (m != null && m.IsKeywordEnabled("PSX_HD") && !hdOf.Contains(m)) hdOf.Add(m);
            var wear = new Dictionary<MeshRenderer, Material[]>(); foreach (var q in rs["new"]) wear[q] = q.sharedMaterials;
            Material plain = null; foreach (var m in hdOf) if (plain == null && m.name.Contains("mk_stucco")) { plain = new Material(m); plain.DisableKeyword("PSX_HD"); }
            string last = ""; void Show(string t)
            {
                if ((t == "new-hd") != (last == "new-hd")) foreach (var m in hdOf) if (t == "new-hd") m.DisableKeyword("PSX_HD"); else m.EnableKeyword("PSX_HD");
                if (plain != null && (t == "new-plain") != (last == "new-plain")) foreach (var kv in wear) { if (t != "new-plain") { kv.Key.sharedMaterials = kv.Value; continue; } var a = new Material[kv.Value.Length]; for (int k = 0; k < a.Length; k++) a[k] = plain; kv.Key.sharedMaterials = a; }
                foreach (var q in rs["new"]) if (q.name.StartsWith("Walks") || q.name.StartsWith("Mouths") || q.name.StartsWith("Furniture") || q.name.StartsWith("Town2Wires")) q.enabled = t != "new-street";
                tOld.SetActive(t == "old"); tNew.SetActive(t != "old"); foreach (var q in lawns) q.enabled = t != "new-lawn";
                foreach (var q in trims) q.r.GetComponent<MeshFilter>().sharedMesh = t == "new-trim" ? Without(q.r, q.with) : whole[q.r];
                rescan?.SetValue(null, false); bool swap = t == "new-shade" || last == "new-shade"; last = t; if (!swap) return;
                // (the sun's list of what throws a shadow is made anew; who is left out of it is kept in a set)
                var ex = typeof(SunShadows).GetField("excluded", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.GetValue(null) as HashSet<Renderer>;
                var not = typeof(SunShadows).GetField("notCasters", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.GetValue(null) as HashSet<Renderer>;
                var kn = typeof(SunShadows).GetField("known", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.GetValue(null) as System.Collections.IDictionary;
                var ca = typeof(SunShadows).GetField("casters", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.GetValue(null) as System.Collections.IList;
                if (ex != null) foreach (var q in rs["new"]) if (t == "new-shade") ex.Add(q); else ex.Remove(q);
                not?.Clear(); kn?.Clear(); ca?.Clear();
            }
            double submit = 0;
            (double mid, double low, double cpu) Time1(Vector3 eye, Quaternion rot, float fov)
            {
                cam.transform.SetPositionAndRotation(eye, rot); cam.fieldOfView = fov;
                StreetLights.Push(eye, rot * Vector3.forward);
                var best = new double[5]; var cpu = new double[5];
                for (int k = 0; k < best.Length; k++)
                {
                    drawnAt?.SetValue(null, -1);   // (12-23: a frame of the game draws the sun's map once; several pictures in one editor tick drew it only for the first)
                    sw.Restart();
                    RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt }); cpu[k] = sw.Elapsed.TotalMilliseconds;
                    var prev = RenderTexture.active; RenderTexture.active = rt; one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); one.Apply(); RenderTexture.active = prev;
                    best[k] = sw.Elapsed.TotalMilliseconds;
                }
                Array.Sort(best); Array.Sort(cpu); submit = cpu[2]; return (best[2], best[0], cpu[2]);
            }
            double Mid(List<double> l) { l.Sort(); return l[l.Count / 2]; }
            double Mean(List<double> l) { double v = 0; foreach (var x in l) v += x; return v / Math.Max(1, l.Count); }
            Say($"PLAY MODE on {SystemInfo.graphicsDeviceName}, {SystemInfo.processorType}: {inBatch} renderers in static batches; {poses.Count} chase poses every {step:0} m at {W} x {H}; each pose the median of 5 (submit, sun shadows and all, and one pixel read back)");
            // what the town asks of a frame: its renderers in the view, their submeshes and triangles
            foreach (var t in new[] { "old", "new" })
            {
                Show(t); var sum = new double[places.Length, 4]; var most = new long[places.Length, 2];
                foreach (var p in poses)
                {
                    cam.transform.SetPositionAndRotation(p.Item2, p.Item3); cam.fieldOfView = p.Item4; var pl = GeometryUtility.CalculateFrustumPlanes(cam); long dr = 0, tr = 0; int rn = 0;
                    foreach (var r in rs[t]) { if (!r.enabled || !r.gameObject.activeInHierarchy || !GeometryUtility.TestPlanesAABB(pl, r.bounds)) continue; var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue; int sub = r.sharedMaterials.Length; dr += sub; rn++; for (int i = 0; i < sub && r.subMeshStartIndex + i < mf.sharedMesh.subMeshCount; i++) tr += mf.sharedMesh.GetIndexCount(r.subMeshStartIndex + i) / 3; }
                    sum[p.Item1, 0] += dr; sum[p.Item1, 1] += tr; sum[p.Item1, 2] += rn; sum[p.Item1, 3]++; most[p.Item1, 0] = Math.Max(most[p.Item1, 0], dr); most[p.Item1, 1] = Math.Max(most[p.Item1, 1], tr);
                }
                for (int k = 0; k < places.Length; k++) Say($"  IN VIEW {t.ToUpper()} {places[k].Item1}: mean {sum[k, 0] / sum[k, 3]:0} draws, {sum[k, 1] / sum[k, 3]:0} triangles of the town ({sum[k, 2] / sum[k, 3]:0} renderers); most {most[k, 0]} draws, {most[k, 1]} triangles");
            }
            Time.timeScale = 0f; var street = poses.FindAll(p => p.Item1 == 2);   // (nothing moves while the towns take turns)
            if (Environment.GetEnvironmentVariable("T3P_PAIRS") != "0")
            {
                // PAIRS (12-23): whole turns drifted by 5 ms on a busy machine, ten times what is asked for. At every pose the two are timed one straight
                // after the other, the order changing from pose to pose and pass to pass: two unseen pictures, then the middle one and the quickest of seven
                // (the submit time is the processor's own; what is left of the whole is waiting for the graphics card. And the same at a quarter of the width and
                // height: a difference that goes away there is pixels, one that stays is the processor or the corners of the meshes)
                double sub2 = 0; var small = new RenderTexture(W / 4, H / 4, 32, RenderTextureFormat.ARGB32); small.Create(); var full = rt;
                (double mid, double low) One(string t, (int, Vector3, Quaternion, float) p)
                {
                    var cp = new List<double>();
                    Show(t); cam.transform.SetPositionAndRotation(p.Item2, p.Item3); cam.fieldOfView = p.Item4; StreetLights.Push(p.Item2, p.Item3 * Vector3.forward); var ms = new List<double>();
                    for (int k = 0; k < 9; k++)
                    {
                        drawnAt?.SetValue(null, -1); sw.Restart(); RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt }); double c = sw.Elapsed.TotalMilliseconds;
                        var prev = RenderTexture.active; RenderTexture.active = rt; one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); one.Apply(); RenderTexture.active = prev; if (k > 1) { ms.Add(sw.Elapsed.TotalMilliseconds); cp.Add(c); }
                    }
                    ms.Sort(); cp.Sort(); sub2 = cp[3]; return (ms[3], ms[0]);
                }
                var names = new[] { "Draw Calls Count", "Batches Count", "SetPass Calls Count", "Triangles Count", "Shadow Casters Count" }; var rec = new List<Unity.Profiling.ProfilerRecorder>();
                foreach (var n in names) rec.Add(Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, n));
                foreach (var hour in new[] { "noon", "night" })
                {
                    if (s.globals != null && s.sun != null) FarForestShots.Condition(s, "fall", hour, e0); PSXScreenshotTool.SetNightGlow(hour == "night");
                    foreach (var t in new[] { "old", "new" }) { Show(t); foreach (var p in poses) { Time1(p.Item2, p.Item3, p.Item4); yield return 0; } }
                    // what one picture asks for, whole scene: Unity's own counters of the last tick (one picture in it, and one empty tick taken off), and the sun's map
                    foreach (var t in new[] { "old", "new" })
                    {
                        Show(t); var sum = new double[names.Length + 2]; int cnt = 0; var idle = new double[names.Length]; yield return 0; yield return 0; for (int k = 0; k < names.Length; k++) idle[k] = rec[k].LastValue;
                        foreach (var p in street)
                        {
                            cam.transform.SetPositionAndRotation(p.Item2, p.Item3); cam.fieldOfView = p.Item4; StreetLights.Push(p.Item2, p.Item3 * Vector3.forward); drawnAt?.SetValue(null, -1);
                            RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt }); sum[names.Length] += SunShadows.DrawnLast; sum[names.Length + 1] += SunShadows.DrawCallsLast; yield return 0;
                            for (int k = 0; k < names.Length; k++) sum[k] += rec[k].LastValue - idle[k]; cnt++;
                        }
                        var o = new StringBuilder(); for (int k = 0; k < names.Length; k++) o.Append($"{names[k]} {sum[k] / cnt:0} (idle {idle[k]:0}), "); Say($"  COUNTS {hour.ToUpper()} VILLAGE STREET {t.ToUpper()}, a picture: {o}the sun's map: {sum[names.Length] / cnt:0} renderers in {sum[names.Length + 1] / cnt:0} calls");
                    }
                    var jobs = new List<(string a, string b, int place, int passes)> { ("old", "new", 2, 6) };
                    if (Environment.GetEnvironmentVariable("T3P_PARTS") is string pa) { if (hour == "noon") foreach (var v in pa.Split(',')) jobs.Add((v, "new", 2, 3)); jobs.Add(("old", "new", -2, 3)); }
                    else { jobs.Add(("old", "new", 3, 2)); jobs.Add(("old", "new", 0, 1)); jobs.Add(("old", "new", 1, 2)); }
                    foreach (var j in jobs)
                    {
                        var dm = new List<double>(); var dl = new List<double>(); var dc = new List<double>(); double am = 0, bm = 0, ac = 0, bc = 0; int flip = 0, place = Math.Abs(j.place); rt = j.place < 0 ? small : full;
                        for (int n = 0; n < j.passes; n++)
                        {
                            flip = n; foreach (var p in poses)
                            {
                                if (p.Item1 != place) continue; (double mid, double low) a, b; double ca, cb; if ((flip++ & 1) == 0) { a = One(j.a, p); ca = sub2; b = One(j.b, p); cb = sub2; } else { b = One(j.b, p); cb = sub2; a = One(j.a, p); ca = sub2; }
                                dc.Add(cb - ca); ac += ca; bc += cb;
                                dm.Add(b.mid - a.mid); dl.Add(b.low - a.low); am += a.mid; bm += b.mid; yield return 0;
                            }
                        }
                        // (the middle half of the differences: another program's burst in one of a pair is not the town's)
                        string M(List<double> l) { l.Sort(); int q = l.Count / 4; double m = 0, v = 0; for (int k = q; k < l.Count - q; k++) m += l[k]; m /= l.Count - 2 * q; double w = 0; foreach (var x in l) { double y = Math.Max(l[q], Math.Min(l[l.Count - 1 - q], x)); w += y; v += y * y; } w /= l.Count; v = v / l.Count - w * w; return $"{m:+0.00;-0.00} ms (+/- {2 * Math.Sqrt(Math.Max(0, v)) / (0.5 * Math.Sqrt(l.Count)):0.00})"; }
                        Say($"  PAIRS {hour.ToUpper()} {places[place].Item1} at {rt.width} x {rt.height}: {j.b} - {j.a} = {M(dm)}, by the quickest pictures {M(dl)}, of it submitting {M(dc)}; submitting takes {ac / dc.Count:0.00} and {bc / dc.Count:0.00} ms of the whole; {dm.Count} pairs; {j.a} {am / dm.Count:0.00} ms, {j.b} {bm / dm.Count:0.00} ms on the busy machine");
                    }
                }
                rt = full; UnityEngine.Object.Destroy(rt); yield break;
            }
            foreach (var hour in new[] { "noon", "night" })
            {
                if (s.globals != null && s.sun != null) FarForestShots.Condition(s, "fall", hour, e0); PSXScreenshotTool.SetNightGlow(hour == "night");
                // warm both (shader and texture uploads); then the street by turns, the parts between; the other places once each way
                foreach (var t in new[] { "old", "new" }) { Show(t); foreach (var p in poses) { Time1(p.Item2, p.Item3, p.Item4); yield return 0; } }
                var all = new Dictionary<string, List<double>[]>(); List<double>[] Of(string t) { if (!all.TryGetValue(t, out var l)) all[t] = l = new[] { new List<double>(), new List<double>(), new List<double>() }; return l; }
                var turns = hour == "noon" ? "old new new old old new new old new-lawn new new-trim new new-shade new new old old new new old old new" : "old new new old old new new old old new";
                foreach (var t in turns.Split(' '))
                {
                    Show(t); Time1(street[0].Item2, street[0].Item3, street[0].Item4); yield return 0; var here = new List<double>(); var low = new List<double>(); var cpu = new List<double>();
                    foreach (var p in street) { var v = Time1(p.Item2, p.Item3, p.Item4); here.Add(v.mid); low.Add(v.low); cpu.Add(v.cpu); yield return 0; }
                    var o = Of(t); o[0].Add(Mean(here)); o[1].Add(Mean(low)); o[2].Add(Mean(cpu));
                    Say($"  {hour} turn {t}: village street mean {Mean(here):0.00} ms, the quickest of five {Mean(low):0.00}, submitted in {Mean(cpu):0.00}");
                }
                foreach (var kv in all)
                {
                    var b = all["old"]; var l = kv.Value; string N(int k) => $"{Mid(new List<double>(l[k])):0.00} ({Mid(new List<double>(l[k])) - Mid(new List<double>(b[k])):+0.00;-0.00})";
                    Say($"  {hour.ToUpper()} VILLAGE STREET {kv.Key}: the middle one of {l[0].Count} turns {N(0)} ms, the quickest of five {N(1)}, submitted in {N(2)}   (in brackets: against OLD)");
                }
                for (int k = 0; k < places.Length; k++)
                {
                    if (k == 2) continue; var a = new Dictionary<string, List<double>>();
                    foreach (var t in new[] { "old", "new" }) { Show(t); a[t] = new List<double>(); foreach (var p in poses) if (p.Item1 == k) { a[t].Add(Time1(p.Item2, p.Item3, p.Item4).low); yield return 0; } }
                    Say($"  {hour.ToUpper()} {places[k].Item1}, one turn each, the quickest of five: OLD {Mean(a["old"]):0.00} ms, NEW {Mean(a["new"]):0.00}, NEW - OLD {Mean(a["new"]) - Mean(a["old"]):+0.00;-0.00}");
                }
            }
            UnityEngine.Object.Destroy(rt);
        }
    }
}
