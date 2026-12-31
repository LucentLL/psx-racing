using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE FLICKER CHECK, a picture that stands (round LAMPSTILL-1230, PSX_FLK_MODE=still). The owner on PC150, 12-30:
    /// "Headlights are flickering again (in replays, and usually the car in 1st place when about 30m+ ahead of me". His video
    /// is a PAUSED camcorder replay in which two lights go on and off, each in one frame.
    ///
    /// The race of his (PSX_FLK_VENUE, eight cars, night, his LAB rows in PSX_FLK_ROWS "id:1 id:0"), the player's car on the
    /// autopilot; PSX_FLK_RACE game seconds of it at PSX_FLK_FAST, then PSX_FLK_LEAD seconds logged at the real pace; the live
    /// replay in the camcorder view, PSX_FLK_REPLAY seconds of it logged; a pause at each tape second of PSX_FLK_PAUSE, held for
    /// PSX_FLK_SECS of the real clock. On the real clock throughout (no captureFramerate): what moves in a pause runs on it.
    ///
    /// Every frame: the picture in blocks of 40 pixels against the frame before; every shader global of ours; the lamp field
    /// (each lamp's quad) and the field's texels round the eye; each car's share of the beam table, its road pool, its reach.
    /// frames.csv, cars.csv, changes.txt (what changed, with the frame) and the pictures either side of a jump.
    /// </summary>
    public partial class FlickerCheckRunner
    {
        const BindingFlags AnyStatic = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        const BindingFlags AnyField = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static T Peek<T>(System.Type t, string name, T none = default)
        {
            var f = t.GetField(name, AnyStatic);
            if (f != null) return f.GetValue(null) is T v ? v : none;
            var p = t.GetProperty(name, AnyStatic);
            return p != null && p.GetValue(null) is T w ? w : none;
        }
        static readonly FieldInfo fTableW = typeof(CarLights).GetField("tableW", AnyField), fOccCur = typeof(CarLights).GetField("occCur", AnyField), fOccFrame = typeof(CarLights).GetField("occFrame", AnyField);

        /// <summary>PSX_FLK_DRAW=0 (with -nographics): the lamps' and beams' own numbers only, a sixtieth of a second of the game to
        /// each frame, so that minutes of a race are logged in minutes without a card.</summary>
        static bool Draw => Env("PSX_FLK_DRAW", "1") != "0";
        StringBuilder changes, frames, carsCsv;
        int frameNo; float stillT0;
        readonly Dictionary<string, Vector4> globV = new Dictionary<string, Vector4>();
        readonly Dictionary<string, Vector4[]> globA = new Dictionary<string, Vector4[]>();
        readonly Dictionary<string, int> globT = new Dictionary<string, int>();
        List<string> globNames;
        readonly Dictionary<long, Vector4> lampWas = new Dictionary<long, Vector4>();
        readonly Dictionary<long, Vector4> lampNow = new Dictionary<long, Vector4>();
        float[] blocksWas; float meanWas;
        byte[] pixWas;
        Color[] fieldWas, poolWas;
        Vector4 fieldStWas, poolStWas;
        float splatAtWas = -1f; int meshVerWas = -1;
        int jumpShots;
        Texture2D wasTex;

        void Change(string s) { if (changes.Length < 4000000) changes.Append(frameNo).Append('\t').Append((Time.unscaledTime - stillT0).ToString("0.000", Inv)).Append('\t').Append(s).Append('\n'); }

        void GatherNames()
        {
            var set = new SortedSet<string>();
            foreach (var dir in new[] { "Shaders", "Resources" })
                foreach (var f in Directory.GetFiles(Path.Combine(Application.dataPath, "PSXRacing", dir), "*.*", SearchOption.AllDirectories))
                {
                    if (!f.EndsWith(".cginc") && !f.EndsWith(".shader") && !f.EndsWith(".hlsl")) continue;
                    foreach (Match m in Regex.Matches(File.ReadAllText(f), @"\b_(PSX|Cam|Lamp|Wet|Unity|unity)\w+")) set.Add(m.Value);
                }
            globNames = new List<string>(set);
        }

        /// <summary>Every global of ours against the frame before (the arrays entry by entry).</summary>
        void Globals(bool say, string[] quiet)
        {
            foreach (var n in globNames)
            {
                bool hush = System.Array.IndexOf(quiet, n) >= 0;
                Vector4 v = Shader.GetGlobalVector(n);
                if (v == Vector4.zero) { float f = Shader.GetGlobalFloat(n); if (f != 0f) v = new Vector4(f, 0f, 0f, 0f); }
                if (globV.TryGetValue(n, out var w)) { if (say && !hush && v != w) Change("GLOBAL " + n + " " + w.ToString("G6") + " -> " + v.ToString("G6")); }
                globV[n] = v;
                var a = Shader.GetGlobalVectorArray(n);
                if (a != null)
                {
                    if (globA.TryGetValue(n, out var b) && b.Length == a.Length && say && !hush)
                        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) Change("ARRAY " + n + "[" + i + "] " + b[i].ToString("G6") + " -> " + a[i].ToString("G6"));
                    globA[n] = a;
                }
                var t = Shader.GetGlobalTexture(n);
                int id = t != null ? t.GetHashCode() : 0;
                if (globT.TryGetValue(n, out int was) && was != id && say && !hush) Change("TEXTURE " + n + " another object" + (t != null ? " (" + t.name + ")" : " (none)"));
                globT[n] = id;
            }
        }

        static long LampKey(float x, float z, float y) => ((long)Mathf.RoundToInt(x * 10f) & 0xFFFFFF) << 40 | ((long)Mathf.RoundToInt(z * 10f) & 0xFFFFFF) << 16 | ((long)Mathf.RoundToInt(y) & 0xFFFF);

        /// <summary>The static lamp field's quads against the last gathering's: each lamp within reach of the eye.</summary>
        void Lamps(Vector3 eye, bool say)
        {
            var S = typeof(StreetLights);
            float at = Peek(S, "n3MeshAt", 0f); int ver = Peek(S, "n3MeshVersion", 0);
            if (at == splatAtWas && ver == meshVerWas) return;
            var u0 = Peek<List<Vector4>>(S, "n3U0"); var u1 = Peek<List<Vector4>>(S, "n3U1");
            float baseY = Peek(S, "n3BaseY", 0f);
            var vis = Peek<Vector4[]>(S, "n4Vis"); var known = Peek<bool[]>(S, "n4Known"); var atPos = Peek<Vector3[]>(S, "n4At");
            lampNow.Clear();
            int n = u0 != null ? u0.Count / 4 : 0;
            var pos = new Dictionary<long, Vector3>();
            for (int i = 0; i < n; i++)
            {
                var a = u0[i * 4]; var b = u1[i * 4];
                float d2 = (a.x - eye.x) * (a.x - eye.x) + (a.y - eye.z) * (a.y - eye.z);
                if (d2 > 300f * 300f) continue;
                long key = LampKey(a.x, a.y, 0f);
                while (lampNow.ContainsKey(key)) key++;
                lampNow[key] = new Vector4(b.x, b.y, b.z + baseY, a.z * 4000f + a.w * 1e6f);
                pos[key] = new Vector3(a.x, b.z + baseY, a.y);
            }
            Change("GATHERED mesh version " + meshVerWas + " -> " + ver + ", " + n + " lamps in the field (" + lampNow.Count + " within 300 m); waiting " + Peek(S, "n4Waiting", 0) + ", backlog " + Peek(S, "n4Backlog", false) +
                   ", live tiles " + (City.CityWorld.Active != null ? City.CityWorld.Active.LiveTiles : -1) + ", rays " + Peek(S, "N4Rays", 0));
            if (say && splatAtWas >= 0f)
            {
                int said = 0;
                foreach (var kv in lampNow)
                {
                    if (!lampWas.TryGetValue(kv.Key, out var w)) { if (said++ < 60) Change("  LAMP ON  at " + pos[kv.Key].ToString("F1") + " " + Vector3.Distance(pos[kv.Key], eye).ToString("0", Inv) + " m: pool " + kv.Value.x.ToString("0.00", Inv)); }
                    else if ((w - kv.Value).sqrMagnitude > 1e-6f) { if (said++ < 60) Change("  LAMP CHANGED at " + pos[kv.Key].ToString("F1") + " " + Vector3.Distance(pos[kv.Key], eye).ToString("0", Inv) + " m: " + w.ToString("G5") + " -> " + kv.Value.ToString("G5")); }
                }
                foreach (var kv in lampWas) if (!lampNow.ContainsKey(kv.Key) && said++ < 60) Change("  LAMP OFF (pool " + kv.Value.x.ToString("0.00", Inv) + ", height " + kv.Value.z.ToString("0.0", Inv) + ") key " + kv.Key);
            }
            lampWas.Clear(); foreach (var kv in lampNow) lampWas[kv.Key] = kv.Value;
            splatAtWas = at; meshVerWas = ver;
        }

        /// <summary>A window of a world texture (2 m texels) round the eye, and its greatest change since the last frame.</summary>
        float Window(RenderTexture rtx, Vector4 st, Vector3 eye, ref Color[] was, ref Vector4 stWas, string name, bool say)
        {
            const int N = 64;
            if (rtx == null || !rtx.IsCreated() || st.z <= 0f) { was = null; return 0f; }
            int x = Mathf.Clamp(Mathf.FloorToInt((eye.x - st.x) * st.z * rtx.width) - N / 2, 0, rtx.width - N), y = Mathf.Clamp(Mathf.FloorToInt((eye.z - st.y) * st.z * rtx.height) - N / 2, 0, rtx.height - N);
            var req = AsyncGPUReadback.Request(rtx, 0, x, N, y, N, 0, 1, TextureFormat.RGBAFloat, null);
            req.WaitForCompletion();
            if (req.hasError) return -1f;
            var c = req.GetData<Color>(0).ToArray();
            float best = 0f; int bi = -1; int moved = 0;
            if (was != null && stWas == st)
                for (int i = 0; i < c.Length; i++) { float d = Mathf.Max(Mathf.Abs(c[i].r - was[i].r), Mathf.Abs(c[i].g - was[i].g)); if (d > 0.004f) moved++; if (d > best) { best = d; bi = i; } }
            if (say && best > 0.004f)
            {
                float wx = (x + bi % N + 0.5f) / rtx.width / st.z + st.x, wz = (y + bi / N + 0.5f) / rtx.height / st.z + st.y;
                Change(name + ": " + moved + " of " + c.Length + " texels round the eye changed, most at (" + wx.ToString("0", Inv) + "," + wz.ToString("0", Inv) + "), " + Vector2.Distance(new Vector2(wx, wz), new Vector2(eye.x, eye.z)).ToString("0", Inv) + " m: " +
                       was[bi].ToString("F3") + " -> " + c[bi].ToString("F3"));
            }
            was = c; stWas = st;
            return best;
        }

        // ---- WHICH WAY UP DO THE CAR POOLS LIE? (12-30) Drawn twice a frame: with the cars' LateUpdate, and as the camera begins. ----
        readonly Dictionary<string, int> liesCount = new Dictionary<string, int>();
        readonly Dictionary<string, char> liesWas = new Dictionary<string, char>();
        char liesLate = '-', liesBegin = '-';
        static readonly FieldInfo fBeams = typeof(CarLights).GetField("beams", AnyField);
        /// <summary>'u' the light lies before the cars that have a pool, 'm' it lies there mirrored about the window's middle, '0' neither, '-' no pools.</summary>
        char PoolsLie(string where)
        {
            var st = Shader.GetGlobalVector("_PSXCarPoolST"); char r = '-';
            if (st.w > 0.5f && CarLights.PoolLamps > 0)
            {
                float mid = st.y + 0.5f / st.z, up = 0f, mir = 0f; var all = CarLights.ProbeAll; int asked = 0;
                for (int i = 0; i < all.Count && asked < 6; i++)
                {
                    var l = all[i]; if (l == null || !l.isActiveAndEnabled) continue;
                    var pr = l.ProbeNow(); if (!pr.lit || pr.tableW > 0.5f) continue;
                    asked++;
                    Vector3 lamps = (pr.head0 + pr.head1) * 0.5f, f = l.transform.forward; f.y = 0f; f.Normalize();
                    var at = lamps + f * 10f;
                    if (Mathf.Abs(at.z - mid) < 6f) continue;   // (its mirror would lie on itself)
                    float here = CarLights.PoolAt(at), there = CarLights.PoolAt(new Vector3(at.x, at.y, 2f * mid - at.z));
                    up += here; mir += there;
                    var bt = (fBeams?.GetValue(l) as Component[])?[0]; var bf = bt != null ? bt.transform.forward : Vector3.zero; var cu = l.transform.up; var cf = l.transform.forward;
                    if (poolCsv.Length < 6000000)
                        poolCsv.Append(frameNo).Append(',').Append(where[0] == 'a' && where[1] == 'f' ? "late" : "begin").Append(',').Append(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(l)).Append(',')
                               .Append(string.Format(Inv, "{0:0.0000},{1:0.0000},{2:0.0000},{3:0.0000},{4:0.0000},{5:0.0000},{6:0.0000},{7:0.0000},{8:0.000},{9:0.000},{10:0.000},{11:0.000},{12:0.0000},{13}\n",
                                   CarLights.PoolAt(lamps + f * 5f), here, CarLights.PoolAt(lamps + f * 20f), there, cf.y, cu.y, bf.y, Vector3.Dot(bf, cf), lamps.y, fPoolGround?.GetValue(l), bt != null ? bt.transform.position.y : 0f,
                                   l.transform.position.y, PictureClock.time, Under(bt)));
                }
                r = up > 0.05f && up > mir * 2f ? 'u' : mir > 0.05f && mir > up * 2f ? 'm' : up > 0.05f ? '=' : '0';
            }
            string k = where + " " + r; liesCount[k] = liesCount.TryGetValue(k, out int n) ? n + 1 : 1;
            if (liesWas.TryGetValue(where, out char w) && w != r && changes != null) Change("POOLS LIE " + where + ": " + w + " -> " + r);
            liesWas[where] = r;
            return r;
        }
        void PoolsAtCamera(ScriptableRenderContext ctx, Camera c) { if (watchLie && c == Camera.main) liesBegin = PoolsLie("as the camera begins"); }
        bool watchLie;
        /// <summary>What the game's ray for the ground under a car's lamps meets now (the same start, length and layers).</summary>
        static string Under(Component lamp)
        {
            if (lamp == null) return ",,";
            if (!Physics.Raycast(lamp.transform.position + Vector3.up * 0.2f, Vector3.down, out var h, 6f, ~(1 << 2), QueryTriggerInteraction.Ignore)) return "nothing,,";
            return h.collider.name.Replace(',', ' ') + "," + h.point.y.ToString("0.000", Inv) + "," + h.collider.gameObject.layer;
        }
        StringBuilder poolCsv = new StringBuilder();
        static readonly FieldInfo fPoolGround = typeof(CarLights).GetField("poolGroundY", AnyField);
        string LieLine() { var b = new StringBuilder("pools lie (u right, m mirrored, 0 nowhere):"); foreach (var kv in liesCount) b.Append("  ").Append(kv.Key).Append(" x").Append(kv.Value); return b.ToString(); }

        /// <summary>The picture in blocks of 40 pixels: the greatest change of a block and of the whole since the last frame (levels).</summary>
        Vector3 Blocks()
        {
            const int B = 40;
            int bx = W / B, by = H / B;
            var now = new float[bx * by]; double all = 0;
            for (int j = 0; j < by; j++)
                for (int i = 0; i < bx; i++)
                {
                    long s = 0;
                    for (int y = j * B; y < j * B + B; y += 2)
                    {
                        int o = (y * W + i * B) * 4;
                        for (int x = 0; x < B; x += 2, o += 8) s += 299 * pix[o] + 587 * pix[o + 1] + 114 * pix[o + 2];
                    }
                    now[j * bx + i] = s / 1000f / (B * B / 4); all += now[j * bx + i];
                }
            float mean = (float)(all / now.Length), best = 0f; int at = 0;
            if (blocksWas != null) for (int i = 0; i < now.Length; i++) { float d = Mathf.Abs(now[i] - blocksWas[i]); if (d > best) { best = d; at = i; } }
            float dm = blocksWas != null ? mean - meanWas : 0f;
            blocksWas = now; meanWas = mean;
            return new Vector3(best, dm, at);
        }

        void SaveWas(string name)
        {
            if (pixWas == null) return;
            if (wasTex == null) wasTex = new Texture2D(W, H, TextureFormat.RGBA32, false);
            wasTex.LoadRawTextureData(pixWas); wasTex.Apply(false);
            try { File.WriteAllBytes(Path.Combine(OutDir, name + ".jpg"), wasTex.EncodeToJPG(92)); } catch (System.Exception) { }
        }

        /// <summary>One frame of the log: drawn once as the player gets it, then everything against the frame before.
        /// <paramref name="still"/>: nothing may change, every change is named.</summary>
        void LogFrame(string part, bool still, RaceManager rm, CarController player)
        {
            var cam = Camera.main;
            if (cam == null) return;
            if (pix != null) { if (pixWas == null || pixWas.Length != pix.Length) pixWas = new byte[pix.Length]; System.Buffer.BlockCopy(pix, 0, pixWas, 0, pix.Length); }
            if (Draw) { watchLie = true; liesLate = PoolsLie("after LateUpdate"); Render(cam); watchLie = false; }
            Vector3 eye = cam.transform.position;
            var b = Draw ? Blocks() : Vector3.zero;
            string[] quiet = { "_PSXHeadVis" };
            Globals(still && frameNo > 0, quiet);
            Lamps(eye, still || part == "replay");
            float df = 0f, dp = 0f;
            if (still && Draw)
            {
                df = Window(Peek<RenderTexture>(typeof(StreetLights), "n3Tex"), Shader.GetGlobalVector("_PSXLampFieldST"), eye, ref fieldWas, ref fieldStWas, "FIELD", frameNo > 0);
                dp = Window(Peek<RenderTexture>(typeof(CarLights), "poolTex"), Shader.GetGlobalVector("_PSXCarPoolST"), eye, ref poolWas, ref poolStWas, "POOLS", frameNo > 0);
                if (frameNo > 0 && (b.x > 1f || Mathf.Abs(b.y) > 0.25f))
                {
                    int bx = W / 40;
                    Change("PICTURE a block moved " + b.x.ToString("0.0", Inv) + " levels at column " + ((int)b.z % bx) + " row " + ((int)b.z / bx) + " of " + bx + "x" + (H / 40) + " (from the bottom left), the whole " + b.y.ToString("+0.00;-0.00", Inv));
                    if (jumpShots++ < 14) { SaveWas(part + "_" + frameNo.ToString("00000") + "_before"); SaveJpg(part + "_" + frameNo.ToString("00000") + "_after", 92); }
                }
            }
            var S = typeof(StreetLights);
            var world = City.CityWorld.Active;
            frames.Append(part).Append(',').Append(frameNo).Append(',').Append(Time.unscaledTime.ToString("0.0000", Inv)).Append(',').Append(Time.time.ToString("0.0000", Inv)).Append(',').Append(RaceReplay.Instance != null ? RaceReplay.Instance.ReplayTime.ToString("0.000", Inv) : "0").Append(',')
                  .Append(PictureClock.Standing ? 1 : 0).Append(',').Append(b.x.ToString("0.00", Inv)).Append(',').Append(b.y.ToString("0.000", Inv)).Append(',').Append(meanWas.ToString("0.00", Inv)).Append(',')
                  .Append(Peek(S, "n3Version", 0)).Append(',').Append(Peek(S, "n3MeshVersion", 0)).Append(',').Append(Peek(S, "n3MeshAt", 0f).ToString("0.000", Inv)).Append(',').Append(StreetLights.N3Lamps).Append(',').Append(Peek(S, "n4Waiting", 0)).Append(',')
                  .Append(Peek(S, "n4Backlog", false) ? 1 : 0).Append(',').Append(StreetLights.N4BatchOut ? 1 : 0).Append(',').Append(world != null ? world.LiveTiles : -1).Append(',').Append(StreetLights.Registered).Append(',')
                  .Append(Shader.GetGlobalFloat("_PSXLampCount").ToString("0", Inv)).Append(',').Append(Shader.GetGlobalFloat("_PSXHeadCount").ToString("0", Inv)).Append(',').Append(CarLights.HoldHandOvers).Append(',').Append(CarLights.PoolLamps).Append(',').Append(liesLate).Append(',').Append(liesBegin).Append(',')
                  .Append(df.ToString("0.0000", Inv)).Append(',').Append(dp.ToString("0.0000", Inv)).Append(',').Append(eye.x.ToString("0.00", Inv)).Append(',').Append(eye.y.ToString("0.00", Inv)).Append(',').Append(eye.z.ToString("0.00", Inv)).Append('\n');
            Cars(part, cam, eye, rm, player);
            if (Ground) GroundLog(part, eye, rm, player);
            frameNo++;
        }

        /// <summary>Every lit car within 320 m: its share of the beam table, the reach of its fan straight ahead, and what the
        /// picture shows on the road 9 m and 20 m before its lamps.</summary>
        readonly Dictionary<int, string> litWas = new Dictionary<int, string>();
        void Cars(string part, Camera cam, Vector3 eye, RaceManager rm, CarController player)
        {
            var all = CarLights.ProbeAll;
            var seen = new HashSet<int>();
            for (int i = 0; i < all.Count; i++)
            {
                var l = all[i]; if (l == null) continue;
                float dist = Vector3.Distance(l.transform.position, eye); if (dist > 320f) continue;
                var pr = l.ProbeNow(); int id = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(l);
                string now = (l.isActiveAndEnabled ? "on" : "off") + (pr.lit ? " lit" : " dark") + " slot " + pr.rank + " share " + pr.tableW.ToString("0.00", Inv);
                seen.Add(id);
                if (!litWas.TryGetValue(id, out var w)) { if (frameNo > 0) Change("CAR THERE " + l.name + " " + id + " " + dist.ToString("0", Inv) + " m: " + now); }
                else if (w != now && RaceReplay.HoldsClock) Change("CAR " + l.name + " " + id + " " + dist.ToString("0", Inv) + " m: " + w + " -> " + now);
                litWas[id] = now;
            }
            foreach (var id in new List<int>(litWas.Keys)) if (!seen.Contains(id)) { Change("CAR GONE " + id + ": was " + litWas[id]); litWas.Remove(id); }
            for (int i = 0; i < all.Count; i++)
            {
                var l = all[i];
                if (l == null || !l.isActiveAndEnabled) continue;
                var tr = l.transform;
                float dist = Vector3.Distance(tr.position, eye);
                if (dist > 320f) continue;
                var pr = l.ProbeNow();
                if (!pr.lit) continue;
                var cc = l.car != null ? l.car : l.GetComponent<CarController>();
                bool racer = cc != null && rm.allCars.Contains(cc);
                var cur = fOccCur != null ? fOccCur.GetValue(l) as float[] : null;
                float near = -1f, mean = -1f;
                if (cur != null) { near = 999f; mean = 0f; int n = 0; for (int b = cur.Length * 3 / 8; b < cur.Length * 5 / 8; b++) { near = Mathf.Min(near, cur[b]); mean += Mathf.Min(cur[b], 60f); n++; } mean /= n; }
                carsCsv.Append(part).Append(',').Append(frameNo).Append(',').Append(Time.unscaledTime.ToString("0.0000", Inv)).Append(',').Append(cc != null && cc == player ? 'P' : racer ? 'R' : 'T').Append(',')
                       .Append(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(l)).Append(',').Append(racer ? rm.GetPosition(cc) : 0).Append(',').Append(dist.ToString("0.0", Inv)).Append(',').Append(Vector3.Dot(tr.forward, eye - tr.position) > 0f ? 'H' : 'T').Append(',')
                       .Append(pr.tableW.ToString("0.000", Inv)).Append(',').Append(pr.rank).Append(',').Append(pr.parts).Append(',').Append(near.ToString("0.0", Inv)).Append(',').Append(mean.ToString("0.0", Inv)).Append(',').Append(fOccFrame != null ? Time.frameCount - (int)fOccFrame.GetValue(l) : -1);
                Vector3 lamps = (pr.head0 + pr.head1) * 0.5f;
                foreach (float ahead in new[] { 5f, 9f, 20f })
                {
                    float lum = -1f;
                    if (Draw && Physics.Raycast(lamps + tr.forward * ahead + Vector3.up * 2.5f, Vector3.down, out var gh, 9f, ~(1 << 2), QueryTriggerInteraction.Ignore))
                    {
                        var gv = cam.WorldToViewportPoint(gh.point);
                        if (OnScreen(gv) && Blocked(eye, gh.point + Vector3.up * 0.05f, null) == 0) lum = MeanLum(pix, gv, 4, 2);
                    }
                    carsCsv.Append(',').Append(lum.ToString("0.0", Inv));
                }
                carsCsv.Append(',').Append(cc != null ? cc.speedKmh.ToString("0", Inv) : "0").Append(',').Append(tr.position.x.ToString("0.0", Inv)).Append(',').Append(tr.position.z.ToString("0.0", Inv)).Append('\n');
            }
        }

        void Flush(string name)
        {
            try
            {
                File.WriteAllText(Path.Combine(OutDir, name + "_frames.csv"), "part,frame,real,game,tape,standing,block,dmean,mean,n3ver,n3mesh,n3at,n3lamps,waiting,backlog,batch,livetiles,registered,lampcount,headcount,handovers,poollamps,late,begin,dfield,dpool,ex,ey,ez\n" + frames);
                File.WriteAllText(Path.Combine(OutDir, name + "_cars.csv"), "part,frame,real,kind,id,place,dist,face,tableW,slot,parts,reachmin,reachmean,reachage,road5,road9,road20,speed,x,z\n" + carsCsv);
                File.WriteAllText(Path.Combine(OutDir, name + "_changes.txt"), changes.ToString());
                if (poolCsv.Length > 0) File.WriteAllText(Path.Combine(OutDir, name + "_pools.csv"), "frame,push,car,at5,at10,at20,mirror10,carfwdy,carupy,beamfwdy,beamdotcar,lampy,groundy,beamy,cary,clock,surface,surfacey,layer\n" + poolCsv);
                GroundFlush(name);
            }
            catch (System.Exception e) { FlickerCheck.Line("could not write: " + e.Message); }
        }

        void Fresh() { poolCsv = new StringBuilder(); groundCsv = new StringBuilder(); changes = new StringBuilder(); frames = new StringBuilder(); carsCsv = new StringBuilder(); frameNo = 0; stillT0 = Time.unscaledTime; globV.Clear(); globA.Clear(); globT.Clear(); lampWas.Clear(); splatAtWas = -1f; meshVerWas = -1; blocksWas = null; pixWas = null; pix = null; fieldWas = poolWas = null; jumpShots = 0; litWas.Clear(); }

        IEnumerator Logged(string part, float secs, bool still, RaceManager rm, CarController car, System.Func<bool> go)
        {
            stage = part;
            float t0 = Time.realtimeSinceStartup, out0 = t0, game0 = Time.time;
            int rate = Time.captureFramerate; if (!Draw && !still) Time.captureFramerate = 60;
            while ((!Draw && !still ? Time.time - game0 : Time.realtimeSinceStartup - t0) < secs && (go == null || go()))
            {
                bool done = false;
                lateWork = () => { LogFrame(part, still, rm, car); done = true; };
                yield return null;
                while (!done) yield return null;
                if (Time.realtimeSinceStartup - out0 > (still ? 8f : 60f)) { Flush(part); out0 = Time.realtimeSinceStartup; }   // (a run that is ended leaves its log)
            }
            Time.captureFramerate = rate;
        }

        static void CardLine(string when) => FlickerCheck.Line("card memory at " + when + ": " + (UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver() >> 20) + " MB of this editor's");

        /// <summary>The course preload cut down to the first and the last metres of the route either side of the grid (PSX_FLK_COURSEKM),
        /// for a card that holds other programs too: the test drives no further, and the streaming ring comes as in the game.</summary>
        static bool TrimCourse(TrackPath path, float keepM)
        {
            var w = City.CityWorld.Active; if (w == null || path == null) return false;
            const BindingFlags F = BindingFlags.NonPublic | BindingFlags.Instance;
            var queue = (List<long>)typeof(City.CityWorld).GetField("courseQueue", F).GetValue(w);
            var pinned = (HashSet<long>)typeof(City.CityWorld).GetField("pinned", F).GetValue(w);
            if (queue.Count == 0) return false;
            CardLine("the course's first tiles");
            var keep = new HashSet<long>(); float size = City.CityMeshes.TileSize, len = path.Count * path.spacing;
            for (int i = 0; i < path.Count; i++)
            {
                float m = i * path.spacing; if (m > keepM && m < len - 600f) continue;
                var p = path.GetPoint(i); int tx = Mathf.FloorToInt(p.x / size), tz = Mathf.FloorToInt(p.z / size);
                for (int dz = -City.CityWorld.CourseAround; dz <= City.CityWorld.CourseAround; dz++)
                    for (int dx = -City.CityWorld.CourseAround; dx <= City.CityWorld.CourseAround; dx++) keep.Add(((long)(tx + dx) << 24) | ((long)(tz + dz) & 0xffffff));
            }
            int before = queue.Count; queue.RemoveAll(k => !keep.Contains(k)); pinned.RemoveWhere(k => !keep.Contains(k));
            FlickerCheck.Line("the course preload cut for this run: " + before + " tiles still to come -> " + queue.Count + " (the first " + keepM.ToString("0") + " m and the last 600)");
            return true;
        }

        static Camera[] dryCams = new Camera[16];
        /// <summary>Without graphics Unity falls over at the first particle a camera draws: every camera is given an empty layer to draw,
        /// so that the pipeline still calls the lamps' push for each of them (its mask is not the interface's alone).</summary>
        static void DryCameras()
        {
            int n = Camera.allCamerasCount; if (dryCams.Length < n) dryCams = new Camera[n * 2];
            n = Camera.GetAllCameras(dryCams);
            for (int i = 0; i < n; i++) if (dryCams[i].cullingMask != 1 << 31 && (dryCams[i].cullingMask & ~(1 << 5)) != 0) dryCams[i].cullingMask = 1 << 31;
        }

        IEnumerator StillCheck()
        {
            if (!Draw) { RenderPipelineManager.beginContextRendering += (c, l) => DryCameras(); Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None); foreach (LogType lt in System.Enum.GetValues(typeof(LogType))) Application.SetStackTraceLogType(lt, StackTraceLogType.None); }
            if (Draw) RenderPipelineManager.beginCameraRendering += PoolsAtCamera;   // (after the lamps' own, which the race has just hooked)
            CarLights.ToolPoolOnly = Env("PSX_FLK_POOLONLY", "0") == "1";   // (a small stage has four cars, each with a place in the table: all of them through the pools)
            GatherNames();
            stage = "race coming up";
            float t0 = Time.realtimeSinceStartup;
            while ((RaceManager.Instance == null || RaceReplay.Instance == null) && Time.realtimeSinceStartup - t0 < 300f) yield return null;
            var rm = RaceManager.Instance; var rp = RaceReplay.Instance;
            if (rm == null || rp == null) { FlickerCheck.Line("FAIL the race never came up"); yield break; }
            var car = rm.playerCar;
            if (car != null)
            {
                var input = car.GetComponent<PlayerCarInput>();
                if (input != null) { input.inputEnabled = false; input.enabled = false; }
                var auto = car.gameObject.AddComponent<AIDriver>();
                auto.path = rm.path; auto.skill = EnvF("PSX_FLK_SKILL", 0.90f); car.allowReverse = false;
            }
            stage = "countdown";
            t0 = Time.realtimeSinceStartup;
            float km = EnvF("PSX_FLK_COURSEKM", 0f); bool trimmed = km <= 0f;
            while (rm.State == RaceManager.RaceState.Countdown && Time.realtimeSinceStartup - t0 < 700f) { if (!trimmed) trimmed = TrimCourse(rm.path, km * 1000f); yield return null; }
            CardLine("green");
            FlickerCheck.Line("race " + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name + ": green after " + (Time.realtimeSinceStartup - t0).ToString("0") + " s; " + rm.allCars.Count + " cars; hour " + TimeOfDay.All[RaceHandoff.TimeOfDayIndex].name + " weather " + Seasons.CurrentWeather +
                              "; NoPop " + StreetLights.NoPop + " Night3 " + StreetLights.Night3 + " Night4 " + StreetLights.Night4 + " LightWalls " + StreetLights.LightWalls + "; beam cars " + CarLights.HeadCarsPC + "; globals watched " + globNames.Count);
            {
                var off = new StringBuilder(); int nOff = 0;
                foreach (var r in LabSwitches.Rows()) if (r.when != LabWhen.BuiltIn && LabSwitches.Live(r) != r.Default) { nOff++; off.Append(' ').Append(r.id).Append(LabSwitches.Live(r) ? ":1" : ":0"); }
                FlickerCheck.Line(nOff + " LAB rows not at their default:" + off);
            }
            SunShadows.ResOverride = Mathf.RoundToInt(EnvF("PSX_FLK_SHADOW", 2048f));   // (the moon's map; the lamps do not read it)
            float race = EnvF("PSX_FLK_RACE", 60f), fast = Mathf.Clamp(EnvF("PSX_FLK_FAST", 2f), 1f, 4f), lead = EnvF("PSX_FLK_LEAD", 0f);
            var quality = QualitySettings.vSyncCount; QualitySettings.vSyncCount = 0; Application.targetFrameRate = Mathf.RoundToInt(EnvF("PSX_FLK_FPS", 60f));
            stage = "the race";
            // the cars drawn now and then all the same: the lamp field and the tiles follow the camera's own pictures
            Time.timeScale = Draw ? fast : 1f; float g0 = Time.time; int every = 0; int rate = Time.captureFramerate; if (!Draw) Time.captureFramerate = 60;
            float said = 0f;
            while (Time.time - g0 < race && rm.State != RaceManager.RaceState.Finished) { if (Time.time - g0 > said + 30f) { said += 30f; FlickerCheck.Line("race second " + said.ToString("0") + ", place " + rm.GetPosition(car) + ", " + car.speedKmh.ToString("0") + " km/h"); } if (Draw && every++ % 10 == 0) lateWork = () => { if (Camera.main != null) Render(Camera.main); }; yield return null; }
            Time.timeScale = 1f; Time.captureFramerate = rate;
            FlickerCheck.Line("raced " + (Time.time - g0).ToString("0") + " s; player at " + car.transform.position.ToString("F0") + " " + car.speedKmh.ToString("0") + " km/h, place " + rm.GetPosition(car));
            float free = Draw ? EnvF("PSX_FLK_FREE", 0f) : 0f;
            if (Draw && Env("PSX_FLK_COST", "0") == "1") Cost();
            bool pairsFirst = Env("PSX_FLK_PAIRSFIRST", "0") == "1";   // (while the field is together)
            if (free > 0f && !pairsFirst) yield return Free("race", free);
            if (Ground) PoolLampCases();
            if (lead > 0f)
            {
                Fresh();
                yield return Logged("race", lead, false, rm, car, () => rm.State != RaceManager.RaceState.Finished);
                FlickerCheck.Line("race logged: " + frameNo + " frames; hand-overs " + CarLights.HoldHandOvers);
                FlickerCheck.Line(LieLine()); liesCount.Clear();
                Flush("race");
            }
            int pairs = (int)EnvF("PSX_FLK_PAIRS", 0f);
            if (pairs > 0) yield return Pairs(pairs, Env("PSX_FLK_JUMP", "0") != "0", rm, car);
            if (free > 0f && pairsFirst) yield return Free("race", free);
            // the flag, STAGED (CamcorderShots' way), and the live replay from the grid, as he opened it on the results page
            if (rm.State == RaceManager.RaceState.Finished) { t0 = Time.realtimeSinceStartup; while (!rp.Available && Time.realtimeSinceStartup - t0 < 60f) yield return null; FlickerCheck.Line("the race is over"); }
            else typeof(RaceReplay).GetField("recording", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(rp, false);
            if (!rp.Available) { FlickerCheck.Line("FAIL nothing to replay"); yield break; }
            CardLine("the replay"); stage = "the replay";
            rp.Begin();
            yield return null;
            { var ts = TrafficSystem.Instance; int on = 0; if (ts != null) for (int j = 0; j < ts.PoolCount; j++) if (ts.PoolOn(j)) on++; FlickerCheck.Line("traffic: " + (ts == null ? "none" : "level " + ts.Level + ", pool " + ts.PoolCount + ", " + on + " on now; its first sample at " + rp.TrafficFirstSample)); }
            FlickerCheck.Line("replay " + rp.Duration.ToString("0.0", Inv) + " s, view " + rp.Mode + ", playing " + RaceReplay.Playing);
            if (Draw && EnvF("PSX_FLK_METER", 0f) > 0f) { yield return Meter(rp, EnvF("PSX_FLK_METER", 0f), EnvF("PSX_FLK_METERAT", 4f)); QualitySettings.vSyncCount = quality; Application.targetFrameRate = -1; yield break; }
            string spec = Env("PSX_FLK_PAUSE", "7");
            foreach (var p in spec.Split(new[] { ',' }, System.StringSplitOptions.RemoveEmptyEntries))
            {
                float at = float.Parse(p, Inv);
                stage = "to tape second " + p;
                if (rp.ReplayTime > at) rp.Seek(Mathf.Max(0f, at - 5f), hard: true);
                else if (at - rp.ReplayTime > 20f) rp.Seek(at - 5f, hard: true);
                t0 = Time.realtimeSinceStartup;
                while (rp.ReplayTime < at && Time.realtimeSinceStartup - t0 < 120f) { if (Draw) lateWork = () => { if (Camera.main != null) Render(Camera.main); }; yield return null; }
                if (free > 0f) { rp.Seek(Mathf.Max(0f, at - 2f), hard: true); yield return null; yield return Free("replay" + p, EnvF("PSX_FLK_FREEREPLAY", 4f)); rp.Seek(at, hard: true); }
                rp.ToolPause(true);
                yield return null; yield return null;
                if (free > 0f) yield return Free("pause" + p, free);
                Fresh();
                int gathers0 = Peek(typeof(StreetLights), "n3MeshVersion", 0);
                yield return Logged("pause" + p, EnvF("PSX_FLK_SECS", 60f), true, rm, car, null);
                if (pix != null) SaveJpg("pause" + p + "_last", 92);
                int jumps = 0; foreach (var line in changes.ToString().Split('\n')) if (line.Contains("\tPICTURE ")) jumps++;
                FlickerCheck.Line("PAUSED at tape " + rp.ReplayTime.ToString("0.00", Inv) + " s for " + (Time.unscaledTime - stillT0).ToString("0") + " s, " + frameNo + " frames, eye " + (Camera.main != null ? Camera.main.transform.position.ToString("F1") : "-") + ": PICTURE JUMPS " + jumps + "; the lamp field gathered " + (Peek(typeof(StreetLights), "n3MeshVersion", 0) - gathers0) + " versions");
                FlickerCheck.Line(LieLine()); liesCount.Clear();
                Flush("pause" + p);
                rp.ToolPause(false);
                yield return null; yield return null;
            }
            if (pairs > 0) { rp.Seek(6f, hard: true); rp.ToolLens(RaceReplay.CamMode.Chase); rp.ToolPause(false); yield return null; yield return null; heldGround.Clear(); yield return Pairs(pairs, false, rm, car, rp, "replaypair"); rp.ToolLens(RaceReplay.CamMode.Camcorder); yield return null; }
            if (Draw && EnvF("PSX_FLK_ABBA", 0f) > 0f) yield return Abba((int)EnvF("PSX_FLK_ABBA", 0f), rp);
            float full = EnvF("PSX_FLK_REPLAY", 0f);
            if (full > 0f)
            {
                rp.Seek(0f, hard: true);
                Fresh();
                yield return Logged("replay", full, false, rm, car, () => rp.ReplayTime < rp.Duration - 0.2f);
                FlickerCheck.Line("replay logged: " + frameNo + " frames to tape " + rp.ReplayTime.ToString("0.0", Inv) + " s; hand-overs " + CarLights.HoldHandOvers);
                FlickerCheck.Line(LieLine()); liesCount.Clear();
                Flush("replay");
            }
            QualitySettings.vSyncCount = quality; Application.targetFrameRate = -1;
        }
    }
}
