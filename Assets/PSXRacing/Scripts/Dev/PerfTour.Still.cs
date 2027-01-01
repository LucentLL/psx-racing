using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// DOES A PAUSE STAND STILL, DOES A REPLAY REPEAT ITSELF (2026-12-23; PictureClock, RaceReplay). A measuring run
    /// only: <c>-perftour "stage=X&amp;field=1&amp;traffic=3&amp;offscreen=3840x2054&amp;still=STEP;STEP;..."</c>. The race AI drives the
    /// player's car in the field; the steps are taken in order. The picture measured is the game's own view, HUD and all,
    /// as it goes into the framebuffer. Every number goes to &lt;stage&gt;_still.txt.
    ///
    ///  run:S            the game runs S seconds of its own time      wait:S   S real seconds pass
    ///  arm:new|old|-camera|-noise|-clouds|-eases   the cures on; all off with the headlight fix (as PC137); all but one
    ///  reset:N:LEAD     N times: his car stood on the line LEAD seconds in front of a rival at speed, then his reset (ResetDrill.cs;
    ///                   LEAD 0 or left out: 0.6 to 3.4 s in turn); pictures of the first three, waiting and down again
    ///  pause:1|0        the pause menu, opened and closed as the player does
    ///  range:NAME:S:N   N pictures over S seconds: what any two of them differ by, every pixel (map: NAME_moved.png)
    ///  shot:NAME        one picture kept and written                 cmp:A:B  two kept pictures compared
    ///  view:NAME        the driver's view                            hud:M    the HUD at M metres
    ///  lab:ID           a LAB row turned over (again: back)          set:Type.Member:V  a static
    ///  layers:3.1.2.1.1   the weather's five (season.sky.ambient.road.ground, -1 AUTO)
    ///  hudonly:1|0      nothing of the world drawn, the race goes on: what of the HUD moves by itself
    ///  gpuwait:0|1      0 = the frames run as they come, not one by one behind the graphics card
    ///  even:1|0         every frame a 60th of a second of the game   state:NAME  the clocks and the sound, logged
    ///  mark:NAME        this moment of the race: picture, cars, lens
    ///  replay:1|0       the replay begins / is left                  rcam:MODE  its lens    rpause:1|0
    ///  rseek:S          its clock moved by S seconds                 rto:MARK:NAME  played up to a marked moment exactly
    ///  focus:0|1        the window loses / gets the focus
    ///  hit:ZONE:SIDE:MPS   the player's car is struck (DamageLedger.PlantHit: 1 front, 2 rear, 3 side, 5 roof), then what its glass shows
    ///  wall:MPH:YAW:OFF    the car driven into a concrete block, really (PerfTour.Crash.cs)
    ///  back:MPH:YAW:OFF    the same for the tail, backwards into the block     flag:S   to the finish, and S seconds after it who stands there (PerfTour.Look148.cs)
    ///  damage:visual|full  car:NAME  go:S  noses:N[:old]  field:NAME:K[:old]   (PerfTour.Look.cs)
    ///  loose:MPH:YAW:OFF:KG   the same into a loose block of a car's size, KG heavy (1400), which gives way (PerfTour.Crash.cs)
    ///  ask:1               the reset control pressed: on a car that is out the pause menu comes, as on R (PerfTour.Crash.cs)
    ///  menu:NAME           a picture with every overlay canvas in it (the pause menu, the notice), and its rows as text
    ///  rail:MPH:DEG:SIDE:NAME   the car driven into the road's own rail or barrier (PerfTour.RailHit.cs)
    /// </summary>
    public partial class PerfTour
    {
        sealed class StillShot { public byte[] px; public int w, h; public Vector3 lens; public Quaternion turn; public double at; public List<(string who, Vector3 p, Quaternion r, float rpm, float kmh)> cars; }
        readonly Dictionary<string, StillShot> stillShots = new Dictionary<string, StillShot>();
        StringBuilder stillLog;
        int? stillMask; CameraClearFlags stillClear; Color stillBack;
        Texture2D stillTex;
        static readonly CultureInfo SCI = CultureInfo.InvariantCulture;

        void StillSay(string s) { stillLog.AppendLine(s); Say("still: " + s); }

        byte[] StillRead(RenderTexture rt)
        {
            if (stillTex == null || stillTex.width != rt.width || stillTex.height != rt.height)
            { if (stillTex != null) Destroy(stillTex); stillTex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false); }
            var was = RenderTexture.active; RenderTexture.active = rt;
            stillTex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0, false);
            RenderTexture.active = was;
            var raw = stillTex.GetRawTextureData<byte>();
            var a = new byte[rt.width * rt.height * 3];
            Unity.Collections.NativeArray<byte>.Copy(raw, 0, a, 0, a.Length);
            return a;
        }

        void StillPng(string name, byte[] px, int w, int h, bool jpg)
        {
            var t = new Texture2D(w, h, TextureFormat.RGB24, false);
            t.LoadRawTextureData(px); t.Apply(false);
            var b = jpg ? t.EncodeToJPG(93) : t.EncodeToPNG();
            PSXPerfTour_Post(tag + "_" + name + (jpg ? ".jpg" : ".png"), b, b.Length);
            Destroy(t);
        }

        static List<(string, Vector3, Quaternion, float, float)> StillCars()
        {
            var l = new List<(string, Vector3, Quaternion, float, float)>();
            var rm = RaceManager.Instance;
            if (rm != null && rm.allCars != null)
                foreach (var c in rm.allCars) if (c != null) l.Add((c.name, c.transform.position, c.transform.rotation, c.currentRPM, c.speedKmh));
            var ts = TrafficSystem.Instance;
            if (ts != null) for (int j = 0; j < ts.PoolCount; j++) if (ts.PoolOn(j)) l.Add(("traffic" + j, ts.PoolCar(j).position, ts.PoolCar(j).rotation, 0f, 0f));
            return l;
        }

        /// <summary>What a map of differences says: the shares over 0, 2, 8 and 32 levels, the greatest, and the parts of the frame (16 x 9) that hold most of it.</summary>
        static string StillStats(byte[] d, int w, int h)
        {
            long n0 = 0, n2 = 0, n8 = 0, n32 = 0, sum = 0; int max = 0; var cell = new long[16 * 9];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int o = (y * w + x) * 3; int v = Mathf.Max(d[o], Mathf.Max(d[o + 1], d[o + 2]));
                    if (v == 0) continue;
                    n0++; sum += v; if (v > 2) { n2++; cell[(8 - y * 9 / h) * 16 + x * 16 / w]++; } if (v > 8) n8++; if (v > 32) n32++; if (v > max) max = v;
                }
            double all = w * (double)h;
            var s = new StringBuilder();
            s.Append($"pixels that differ at all {n0} ({(100.0 * n0 / all).ToString("0.0000", SCI)} %), over 2 levels {n2} ({(100.0 * n2 / all).ToString("0.0000", SCI)} %), over 8 {n8} ({(100.0 * n8 / all).ToString("0.0000", SCI)} %), over 32 {n32}, greatest {max}, mean {(sum / all).ToString("0.0000", SCI)}");
            var idx = new List<int>(); for (int i = 0; i < cell.Length; i++) if (cell[i] > 0) idx.Add(i);
            idx.Sort((a, b) => cell[b].CompareTo(cell[a]));
            if (idx.Count > 0) { s.Append("; most over 2 in (col of 16, row of 9 from the top):"); for (int i = 0; i < Mathf.Min(6, idx.Count); i++) s.Append($" {idx[i] % 16},{idx[i] / 16}={cell[idx[i]]}"); }
            return s.ToString();
        }

        // ---- (carshade-1223) the car stood somewhere, looked at from somewhere, and what a frame costs there ----
        /// <summary>stand:m:side:yaw - the car set down m metres along the route, side metres right of its line, turned by yaw
        /// degrees, on whatever ground is there; it falls on its springs for two seconds with the brakes on. It stays driven by
        /// nobody until the next run.</summary>
        IEnumerator StillStand(float m, float side, float yaw)
        {
            var path = FindFirstObjectByType<TrackPath>();
            if (path == null) { StillSay("STAND: no path"); yield break; }
            var ai = car.GetComponent<AIDriver>(); if (ai != null) Destroy(ai);
            Vector3 p = PathAt(path, m), t = PathAt(path, m + 2f) - p; t.y = 0f; t.Normalize();
            Vector3 at = p + Vector3.Cross(Vector3.up, t) * side;
            Vector3 up = Vector3.up;
            if (Physics.Raycast(at + Vector3.up * 6f, Vector3.down, out var hit, 40f, ~((1 << 2) | (1 << 10)), QueryTriggerInteraction.Ignore)) { at = hit.point; up = hit.normal; }
            var f = Vector3.ProjectOnPlane(Quaternion.Euler(0f, yaw, 0f) * t, up).normalized;
            car.TeleportTo(at + up * 0.25f, Quaternion.LookRotation(f, up));
            for (float t0 = Time.time; Time.time - t0 < 2f;) { car.throttleInput = 0f; car.brakeInput = 1f; car.steerInput = 0f; car.handbrakeInput = true; yield return null; }
            string w = ""; for (int i = 0; i < 4; i++) w += car.wheelContacts[i].grounded ? "1" : "0";
            var e = car.transform.eulerAngles;
            StillSay($"STAND {m.ToString("0", SCI)} m, {side.ToString("0.0", SCI)} aside: at {car.transform.position.ToString("0.00", SCI)}, on {(hit.collider != null ? hit.collider.name : "nothing")}, wheels on the ground {w}, pitch {Mathf.DeltaAngle(0f, e.x).ToString("0.0", SCI)}, roll {Mathf.DeltaAngle(0f, e.z).ToString("0.0", SCI)}");
        }

        GameObject stillEye;
        /// <summary>eye:right:up:ahead:lookup - the lens at a point beside the car (its heading, world up), looking lookup metres
        /// over its floor; eye:0 gives it back.</summary>
        void StillEye(OffscreenView off, bool free, float right, float up, float ahead, float look)
        {
            if (stillEye != null) { Destroy(stillEye); stillEye = null; }
            if (free) return;
            stillEye = new GameObject("StillEye");
            var rig = stillEye.AddComponent<PopRig>(); rig.cam = off.cam;
            var f = car.transform.forward; f.y = 0f; f.Normalize(); var r = Vector3.Cross(Vector3.up, f);
            var c = car.transform.position;
            rig.pos = c + r * right + Vector3.up * up + f * ahead;
            rig.rot = Quaternion.LookRotation(c + Vector3.up * look - rig.pos, Vector3.up); rig.on = true;
        }

        /// <summary>cost:name:secs - mean and median frame, and the main thread's own ms for the shade under the cars and the beams' rays.</summary>
        IEnumerator StillCost(string name, float secs)
        {
            yield return null; yield return null;
            var ms = new List<float>(); double a = 0, b = 0, c = 0; int rays = 0, cars = 0;
            for (float t0 = Time.realtimeSinceStartup, was = t0; Time.realtimeSinceStartup - t0 < secs;)
            {
                yield return null;
                float now = Time.realtimeSinceStartup; ms.Add((now - was) * 1000f); was = now;
                a += CarContactShade.Ms; b += CarLights.OwnMs; c += CarLights.OccMs; rays += CarContactShade.Rays + CarLights.OwnRays; cars += CarContactShade.CarsDrawn;
            }
            ms.Sort(); double sum = 0; foreach (var x in ms) sum += x; int n = Mathf.Max(1, ms.Count);
            StillSay($"COST {name}: {ms.Count} frames, mean {(sum / n).ToString("0.000", SCI)} ms, median {ms[ms.Count / 2].ToString("0.000", SCI)}, p95 {ms[(int)(ms.Count * 0.95f)].ToString("0.000", SCI)}; main thread: contact shade {(a / n).ToString("0.0000", SCI)}, own beam {(b / n).ToString("0.0000", SCI)}, all beams {(c / n).ToString("0.0000", SCI)} ms; new rays a frame {(rays / (float)n).ToString("0", SCI)}, cars with shade {(cars / (float)n).ToString("0.0", SCI)}");
        }

        static byte[] StillAmp(byte[] d, int k) { var a = new byte[d.Length]; Parallel.For(0, d.Length / 4096 + 1, b => { int e = Mathf.Min(d.Length, (b + 1) * 4096); for (int i = b * 4096; i < e; i++) a[i] = (byte)Mathf.Min(255, d[i] * k); }); return a; }

        IEnumerator StillRange(string name, float secs, int shots, OffscreenView off)
        {
            var cam = off.cam; int w = off.rt.width, h = off.rt.height;
            byte[] lo = null, hi = null, last = null, first = null; int stepMax = 0; long stepMost = 0; var steps = new StringBuilder();
            var poses = new HashSet<(Vector3, Quaternion)>(); Vector3 p0 = cam.transform.position; Quaternion q0 = cam.transform.rotation; float far = 0f, turn = 0f;
            int late0 = CarLights.OccLate, thrown0 = CarLights.OccThrown, set0 = PictureClock.Settles, frames = 0;
            float t0 = Time.realtimeSinceStartup;
            for (int k = 0; k < shots; k++)
            {
                do
                {
                    yield return null;
                    if (frames == 0) { p0 = cam.transform.position; q0 = cam.transform.rotation; }
                    frames++; poses.Add((cam.transform.position, cam.transform.rotation));
                    far = Mathf.Max(far, (cam.transform.position - p0).magnitude); turn = Mathf.Max(turn, Quaternion.Angle(cam.transform.rotation, q0));
                }
                while (Time.realtimeSinceStartup - t0 < secs * k / Mathf.Max(1, shots - 1));
                var a = StillRead(off.rt);
                if (first == null) { first = a; lo = (byte[])a.Clone(); hi = (byte[])a.Clone(); }
                else
                {
                    var L = lo; var H = hi; var P = last; long over = 0, any = 0; int mx = 0; object gate = new object();
                    Parallel.For(0, h, () => (0L, 0, 0L), (y, st, acc) =>
                    {
                        int e = (y + 1) * w * 3;
                        for (int i = y * w * 3; i < e; i++) { byte v = a[i]; if (v < L[i]) L[i] = v; if (v > H[i]) H[i] = v; int dd = v > P[i] ? v - P[i] : P[i] - v; if (dd > 0) acc.Item3++; if (dd > 8) acc.Item1++; if (dd > acc.Item2) acc.Item2 = dd; }
                        return acc;
                    }, acc => { lock (gate) { over += acc.Item1; any += acc.Item3; if (acc.Item2 > mx) mx = acc.Item2; } });
                    stepMost = System.Math.Max(stepMost, over); stepMax = Mathf.Max(stepMax, mx);
                    if (any > 0) steps.Append($" {k}@{(Time.realtimeSinceStartup - t0).ToString("0.00", SCI)}s={any / 3}/{over / 3}/{mx}");
                }
                last = a;
            }
            var d = new byte[lo.Length]; for (int i = 0; i < d.Length; i++) d[i] = (byte)(hi[i] - lo[i]);
            StillSay($"RANGE {name}: {shots} pictures {w}x{h} in {(Time.realtimeSinceStartup - t0).ToString("0.0", SCI)} s, {frames} frames drawn: {StillStats(d, w, h)}; between neighbours at most {stepMost / 3} pixels over 8, {stepMax} levels; pictures that differ from the one before (any/over 8/greatest):{(steps.Length > 0 ? steps.ToString() : " none")}");
            StillSay($"   lens: {poses.Count} different poses, up to {(far * 1000f).ToString("0.000", SCI)} mm and {turn.ToString("0.00000", SCI)} deg apart; headlight reaches late {CarLights.OccLate - late0}, thrown {CarLights.OccThrown - thrown0}; settles {PictureClock.Settles - set0} {PictureClock.SettledBy}; clock x{Time.timeScale}, {PictureClock.Describe()}");
            StillPng(name + "_first", first, w, h, true);
            StillPng(name + "_moved", StillAmp(d, 16), w, h, false);
            stillShots[name] = new StillShot { px = first, w = w, h = h, lens = p0, turn = q0 };
        }

        static void StillArm(string arm)
        {
            bool old = arm == "old";
            PictureClock.On = !old; CarLights.OccHoldReach = !old;
            PictureClock.HoldCamera = arm != "-camera"; PictureClock.HoldNoise = arm != "-noise";
            PictureClock.HoldClouds = arm != "-clouds"; PictureClock.HoldEases = arm != "-eases";
            if (!old) PictureClock.Settle(1.5f, "the tool");
        }

        string StillState() => $"timeScale {Time.timeScale}, sound {(AudioListener.pause ? "PAUSED" : "running")} at {AudioListener.volume.ToString("0.00", SCI)}, menu {(PauseMenu.IsOpen ? "open" : "shut")}, focus notice {(FocusGuard.Frozen ? "UP" : "down")}, " +
            $"replay {(RaceReplay.Playing ? (RaceReplay.Instance.Paused ? "paused" : "playing") + " " + RaceReplay.Instance.Mode + " at " + RaceReplay.Instance.DrawnTime.ToString("0.000", SCI) : "off")}{(RaceReplay.HoldsClock ? " holding the clock" : "")}, game time {Time.time.ToString("0.000", SCI)}, race {(RaceManager.Instance != null ? RaceManager.Instance.State.ToString() : "?")}";

        void StillCompare(string na, string nb)
        {
            if (!stillShots.TryGetValue(na, out var a) || !stillShots.TryGetValue(nb, out var b) || a.w != b.w || a.h != b.h) { StillSay($"CMP {na} {nb}: a picture is missing"); return; }
            var d = new byte[a.px.Length]; for (int i = 0; i < d.Length; i++) d[i] = (byte)Mathf.Abs(a.px[i] - b.px[i]);
            var s = new StringBuilder($"CMP {na} : {nb}: {StillStats(d, a.w, a.h)}; lens {((a.lens - b.lens).magnitude * 1000f).ToString("0.0", SCI)} mm, {Quaternion.Angle(a.turn, b.turn).ToString("0.000", SCI)} deg");
            if (a.cars != null && b.cars != null)
            {
                float far = 0f, ang = 0f, rpm = 0f, kmh = 0f; int met = 0; string who = "";
                foreach (var ca in a.cars) foreach (var cb in b.cars) if (ca.who == cb.who)
                { met++; float m = (ca.p - cb.p).magnitude; if (m > far) { far = m; who = ca.who; } ang = Mathf.Max(ang, Quaternion.Angle(ca.r, cb.r)); if (!ca.who.StartsWith("traffic")) { rpm = Mathf.Max(rpm, Mathf.Abs(ca.rpm - cb.rpm)); kmh = Mathf.Max(kmh, Mathf.Abs(ca.kmh - cb.kmh)); } }
                s.Append($"; cars {a.cars.Count} and {b.cars.Count}, {met} in both: at most {(far * 100f).ToString("0.0", SCI)} cm ({who}), {ang.ToString("0.00", SCI)} deg, {rpm.ToString("0", SCI)} rpm, {kmh.ToString("0.0", SCI)} km/h apart");
            }
            StillSay(s.ToString());
            StillPng("cmp_" + na + "_" + nb, StillAmp(d, 8), a.w, a.h, false);
        }

        IEnumerator StillCheck(string id, OffscreenView off)
        {
            stillLog = new StringBuilder(); stillShots.Clear();
            string script = ShotLink.Query(Request() ?? "", "still") ?? "";
            StillSay($"STILL {id}, {Application.version}, {(Application.isEditor ? "editor" : "built game")}, view {ChaseCamera.Current}, blur {SpeedBlurPrefs.Mode}, {off.rt.width}x{off.rt.height}");
            foreach (var raw in script.Split(';'))
            {
                var q = raw.Trim().Split(':'); string A(int i) => i < q.Length ? q[i] : ""; float F(int i, float dflt) => float.TryParse(A(i), NumberStyles.Float, SCI, out float v) ? v : dflt;
                if (q[0].Length == 0) continue;
                var rr = RaceReplay.Instance;
                switch (q[0])
                {
                    case "run": { float t0 = Time.time, r0 = Time.realtimeSinceStartup; while (Time.time - t0 < F(1, 1f) && Time.realtimeSinceStartup - r0 < 600f) yield return null; break; }
                    case "wait": { float r0 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - r0 < F(1, 1f)) yield return null; break; }
                    case "reset":
                        yield return ResetDrill.Run(Mathf.Max(1, (int)F(1, 1f)), F(2, 0f), StillSay, n => StillPng(n, StillRead(off.rt), off.rt.width, off.rt.height, true));
                        break;
                    case "arm": StillArm(A(1)); StillSay("ARM " + A(1)); break;
                    case "pause": { var pm = FindFirstObjectByType<PauseMenu>(FindObjectsInactive.Include); if (pm != null) pm.ToolOpen(A(1) != "0"); StillSay("PAUSE " + A(1) + ": " + (pm == null ? "no pause menu here; " : "") + StillState()); break; }
                    case "range": yield return StillRange(A(1), F(2, 5f), Mathf.Max(2, (int)F(3, 21f)), off); break;
                    case "shot": case "mark":
                    {
                        var s = new StillShot { w = off.rt.width, h = off.rt.height, at = Time.timeAsDouble, cars = StillCars() };
                        yield return null;   // (the texture holds the frame just drawn)
                        s.lens = off.cam.transform.position; s.turn = off.cam.transform.rotation; s.px = StillRead(off.rt);
                        stillShots[A(1)] = s; StillPng(A(1), s.px, s.w, s.h, true);
                        StillSay($"{q[0].ToUpperInvariant()} {A(1)} at game time {s.at.ToString("0.0000", SCI)}; " + StillState());
                        break;
                    }
                    case "cmp": StillCompare(A(1), A(2)); break;
                    case "stand": yield return StillStand(F(1, 0f), F(2, 0f), F(3, 0f)); break;
                    case "wall": yield return StillWall(F(1, 45f), F(2, 0f), F(3, 0f)); break;   // (PerfTour.Crash.cs)
                    case "loose": yield return StillWall(F(1, 45f), F(2, 0f), F(3, 0f), Mathf.Max(1f, F(4, 1400f))); break;
                    case "behind": yield return StillBehind(F(1, 30f), Mathf.Max(200f, F(2, 1400f))); break;   // (PerfTour.Look146.cs)
                    case "back": yield return StillBack(F(1, 30f), F(2, 0f), F(3, 0f)); break;   // (PerfTour.Look148.cs)
                    case "room": StillRoom(off, new Vector3(F(1, 0f), F(2, 1.6f), F(3, 0f)), new Vector3(F(4, 0f), F(5, 1f), F(6, 0f)), null); yield return null; yield return null; break;   // (PerfTour.Look148.cs)
                    case "thing": StillRoom(off, new Vector3(F(2, 0f), F(3, 0.4f), F(4, 2f)), Vector3.zero, A(1)); yield return null; yield return null; break;
                    case "flag": yield return StillFlag(F(1, 20f)); break;
                    case "sign": yield return StillSign(off, F(1, 35f)); break;
                    case "curb": yield return StillCurb(F(1, 40f), F(2, 0f), F(3, 15f)); break;
                    case "ask": StillSay("ASK: " + (CarOut.Ask(car) ? "the car is out, the menu comes" : "not out, an ordinary reset") + "; " + StillState()); break;
                    case "menu": yield return StillMenu(A(1), off); break;   // (PerfTour.Crash.cs)
                    case "rail": yield return StillRail(F(1, 80f), F(2, 30f), F(3, 1f), A(4)); break;   // (PerfTour.RailHit.cs)
                    case "hit":   // (REVIEW 12-25: the crack in the windshield from the seat, in a finished exe)
                    {
                        var cr = car != null ? car.GetComponent<CollisionResponder>() : null; var led = cr != null ? cr.Damage : null;
                        if (led == null) { StillSay("HIT: this car keeps no damage book here"); break; }
                        led.PlantHit((int)F(1, 5f), (int)F(2, 0f), -1, F(3, 5f), Time.time);
                        for (float r0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - r0 < 1.5f;) yield return null;
                        var look = car.GetComponent<DamageLook>();
                        StillSay("HIT " + A(1) + " " + A(2) + " " + A(3) + " m/s: " + (look == null ? "no look on this car" : "panes " + look.Now.panes + ", crack level from the seat " + look.CrackLevel + ", crack object " + (look.CrackObject != null ? "there" : "none")));
                        break;
                    }
                    case "eye": StillEye(off, A(1) == "0", F(1, 0f), F(2, 1f), F(3, -6f), F(4, 0.4f)); yield return null; yield return null; break;
                    case "film": yield return StillFilm(off, F(1, 300f)); break; case "auto": StillAuto(); break;   // (PC153: a camera person by his parked car, PerfTour.Garage153.cs)
                    case "cost": yield return StillCost(A(1), F(2, 4f)); break;
                    case "reach": CarLights.ViewKeep = true; StillSay("REACH " + A(1) + " " + CarLights.ViewKept); break;
                    case "look": for (int k = 0; k < 4; k++) { CockpitLook.Pose(F(1, 0f), F(2, 0f)); yield return null; } CockpitLook.Pose(F(1, 0f), F(2, 0f)); break;   // (PC153: the free look from the seat)
                    case "view": if (System.Enum.TryParse(A(1), true, out ChaseCamera.View vw)) ChaseCamera.PreviewView(vw); break;
                    case "hud": { var sb = FindFirstObjectByType<SpeedBlur>(); if (sb != null && sb.hudCanvas != null) { sb.hudCanvas.planeDistance = F(1, 50f); if (sb.HudCamera != null) sb.HudCamera.farClipPlane = Mathf.Max(2f, F(1, 50f) * 2f); } StillSay("HUD at " + A(1) + " m" + (sb == null ? ": no SpeedBlur" : ", own camera " + (sb.hudCanvas.worldCamera != off.cam))); break; }
                    case "lab": { var row = LabSwitches.Find(A(1)); if (row != null) LabSwitches.Set(row, !row.chosen, false); StillSay("LAB " + A(1) + (row == null ? ": no such row" : " now " + (row.chosen ? "on" : "off"))); break; }
                    case "layers": StillSay("LAYERS " + SetLayers("x:" + A(1))); break;
                    case "set":
                    {
                        int dot = A(1).LastIndexOf('.'); var ty = dot > 0 ? typeof(PerfTour).Assembly.GetType("PSXRacing." + A(1).Substring(0, dot)) : null;
                        const BindingFlags BF = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic; string mem = dot > 0 ? A(1).Substring(dot + 1) : ""; bool done = false;
                        var fi = ty?.GetField(mem, BF); var pi = fi == null ? ty?.GetProperty(mem, BF) : null; var mt = fi?.FieldType ?? pi?.PropertyType;
                        if (mt != null) { var u = System.Nullable.GetUnderlyingType(mt) ?? mt; object v = u == typeof(bool) ? A(2) == "1" : u.IsEnum ? System.Enum.Parse(u, A(2), true) : System.Convert.ChangeType(A(2), u, SCI); if (fi != null) fi.SetValue(null, v); else pi.SetValue(null, v); done = true; }
                        StillSay("SET " + A(1) + " = " + A(2) + (done ? "" : ": NOT FOUND"));
                        break;
                    }
                    case "hudonly":   // the HUD over black, the race running on behind it
                        if (A(1) != "0") { if (stillMask == null) { stillMask = off.cam.cullingMask; stillClear = off.cam.clearFlags; stillBack = off.cam.backgroundColor; } off.cam.cullingMask = 0; off.cam.clearFlags = CameraClearFlags.SolidColor; off.cam.backgroundColor = Color.black; }
                        else if (stillMask != null) { off.cam.cullingMask = stillMask.Value; off.cam.clearFlags = stillClear; off.cam.backgroundColor = stillBack; stillMask = null; }
                        yield return null; yield return null; StillSay("HUDONLY " + A(1)); break;
                    case "gpuwait": OffscreenView.Wait = A(1) != "0"; StillSay("GPUWAIT " + A(1)); break;
                    case "even": Time.captureDeltaTime = A(1) == "0" ? 0f : 1f / 60f; break;
                    case "state": StillSay("STATE " + A(1) + ": " + StillState()); break;
                    case "replay":
                        if (rr == null) { StillSay("REPLAY: none here"); break; }
                        if (A(1) == "0") rr.End(); else rr.Begin();
                        StillSay("REPLAY " + A(1) + ": " + (RaceReplay.Playing ? rr.FrameCount + " samples, " + rr.Duration.ToString("0.0", SCI) + " s, traffic samples " + rr.TrafficSamples : "not playing") + "; " + StillState());
                        break;
                    case "rcam": if (rr != null && System.Enum.TryParse(A(1), true, out RaceReplay.CamMode cm)) rr.ToolLens(cm); break;
                    case "rpause": if (rr != null) rr.ToolPause(A(1) != "0"); yield return null; yield return null; StillSay("RPAUSE " + A(1) + ": " + StillState()); break;
                    case "rseek": if (rr != null) rr.Seek(rr.ReplayTime + F(1, 5f), hard: true); break;
                    case "rto":
                    {
                        if (rr == null || !RaceReplay.Playing || !stillShots.TryGetValue(A(1), out var mk)) { StillSay("RTO " + A(1) + ": no replay or no such mark"); break; }
                        float want = (float)(mk.at - rr.RecordStartFixedTime), r0 = Time.realtimeSinceStartup;
                        rr.Seek(want - F(3, 4f), hard: true);
                        yield return null; yield return null;
                        while (Time.realtimeSinceStartup - r0 < 180f)
                        {
                            float left = want - rr.DrawnTime;
                            if (left < 0.0008f) break;
                            if (left <= 1.02f / 60f) Time.captureDeltaTime = Mathf.Max(0.0005f, left);   // the last frame ends on the moment itself
                            yield return null;
                        }
                        var s = new StillShot { w = off.rt.width, h = off.rt.height, at = Time.timeAsDouble, cars = StillCars() };
                        float shown = rr.DrawnTime;
                        yield return null;
                        Time.captureDeltaTime = 1f / 60f;
                        s.lens = off.cam.transform.position; s.turn = off.cam.transform.rotation; s.px = StillRead(off.rt);
                        string nm = A(2).Length > 0 ? A(2) : A(1) + "_replay";
                        stillShots[nm] = s; StillPng(nm, s.px, s.w, s.h, true);
                        StillSay($"RTO {A(1)} as {nm}: wanted replay time {want.ToString("0.0000", SCI)}, shown {shown.ToString("0.0000", SCI)} ({((shown - want) * 1000f).ToString("0.0", SCI)} ms off); " + StillState());
                        break;
                    }
                    case "focus": { var fg = FindFirstObjectByType<FocusGuard>(); if (fg != null) fg.ToolFocus(A(1) != "0"); yield return null; yield return null; StillSay("FOCUS " + A(1) + ": " + (fg == null ? "no guard here; " : "") + StillState()); break; }
                    case "noses": yield return StillNoses(Mathf.Clamp((int)F(1, 40f), 1, 400), A(2) == "old"); break;   // (PerfTour.Look.cs)
                    case "field": yield return StillField(A(1), A(2), A(3) == "old", off); break;
                    case "damage": StillDamage(A(1)); break;
                    case "book": StillBook(A(1)); break;   // (PerfTour.Look149.cs)
                    case "car": StillCarSay(A(1)); break;
                    case "parts": { var cb = car != null ? car.GetComponent<CarBody>() : null; yield return PartsTo(cb != null ? cb.bodyFilter : null, cb != null ? cb.Def : null, A(1), StillSay); break; }   // (PerfTour.Parts.cs)
                    case "lift": yield return PartsLift(A(1) != "down"); break;
                    case "under": PartsUnder(off, A(1)); yield return null; yield return null; break;
                    case "go": yield return StillGo(F(1, 3f)); break;
                    default: StillSay("unknown step " + raw); break;
                }
                Post(id + "_still.txt", stillLog.ToString());
            }
            Time.captureDeltaTime = 0f; StillArm("new"); OffscreenView.Wait = true; StillEye(off, true, 0f, 0f, 0f, 0f);
            if (RaceReplay.Playing) RaceReplay.Instance.End();
            Time.timeScale = 1f; AudioListener.pause = false;
            StillSay("STILL DONE " + id);
            Post(id + "_still.txt", stillLog.ToString());
            stillShots.Clear();
        }
    }
}
