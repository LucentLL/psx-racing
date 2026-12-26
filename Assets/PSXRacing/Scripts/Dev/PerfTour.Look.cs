using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing
{
    /// <summary>
    /// A SAVED RECORDING AND DAMAGE: VISUAL ONLY IN THE FINISHED GAME (owner, 2026-12-26: cars that drive backwards in his
    /// saved replays; a crash that only shows). Two pages' worth of words for the hidden run (PerfTour.Home.cs, PerfTour.Still.cs):
    ///
    ///   -perftour "home=tape&amp;tape=C:\copies\x.tape&amp;offscreen=1920x1080&amp;still=noses:40:old;noses:40;field:a:0:old;field:b:0"
    ///   -perftour "home=crash&amp;offscreen=1920x1080&amp;still=car:new;wall:15;wall:0;car:full15;damage:visual;wall:70;wall:0;car:look70;go:3"
    ///
    /// home=tape   the recording tape= names (a COPY: a file in the player's own folder is refused) on its own road, with its own
    ///             field, standing still; then the words of still=
    /// noses:N[:old]        N moments of it: for every car that moves, how far its drawn nose (from its tail lamps to its
    ///                      headlamps) points away from the way it goes. old = drawn as PC144 did
    /// field:NAME:K[:old]   the K-th fullest moment of the race (0, 1, ...; or tSECONDS), the cars from the side, one picture
    /// damage:visual|full   SETTINGS &gt; GAMEPLAY &gt; DAMAGE turned to it here, in the middle of the drive
    /// car:NAME             what the car is worth at this moment: power, pull, radiator, faults, body, paint, the hits so far
    /// go:SECONDS           full throttle from where it stands: does it still drive
    /// </summary>
    public partial class PerfTour
    {
        [DefaultExecutionOrder(1400)]   // after every lens of the replay, as PopRig
        class FieldRig : MonoBehaviour
        {
            public Camera cam; public Vector3 pos; public Quaternion rot; public float fov = 45f;
            void LateUpdate() { if (cam == null) return; cam.transform.SetPositionAndRotation(pos, rot); cam.fieldOfView = fov; }
        }

        IEnumerator HomeTape(int hour)
        {
            string file = ShotLink.Query(Request() ?? "", "tape") ?? "";
            if (file.Length == 0) file = System.Environment.GetEnvironmentVariable("PSX_TAPE_FILE") ?? "";
            string full = "";
            try { full = Path.GetFullPath(file); } catch { }
            if (!File.Exists(full)) { Say("FAIL home tape: no file " + file); yield break; }
            if (full.StartsWith(Path.GetFullPath(Application.persistentDataPath), System.StringComparison.OrdinalIgnoreCase))
            { Say("FAIL home tape: " + full + " is in the player's own folder; give a copy"); yield break; }
            Tapes.DirOverride = Path.GetDirectoryName(full);      // (whatever looks for the shelf in this run finds the copies)
            var h = Tapes.Load(full, out _, out _, out string why);
            if (h == null) { Say("FAIL home tape: " + why); yield break; }
            h.path = full;
            if (!TapePlayback.Prime(h, out int scene, out why)) { Say("FAIL home tape: " + why); yield break; }
            if (hour >= 0) RaceHandoff.TimeOfDayIndex = hour;
            Say($"TAPE {Path.GetFileName(full)}: {h.Spine}, {h.cars.Count} cars, version {h.version}, hour {RaceHandoff.TimeOfDayIndex}");
            SceneGate.Load(scene);
            for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 420f && !(TapePlayback.Active && RaceReplay.Playing);) yield return null;
            var rr = RaceReplay.Instance;
            if (rr == null || !RaceReplay.Playing || Camera.main == null) { Say("FAIL home tape: it never played"); yield break; }
            car = RaceManager.Instance != null ? RaceManager.Instance.playerCar : null;
            for (int i = 0; i < 10; i++) yield return null;
            rr.ToolLens(RaceReplay.CamMode.Trackside);
            rr.ToolPause(true);
            int w = 1920, hh = 1080;
            var wh = (offscreenArg ?? "").ToLowerInvariant().Split('x');
            if (wh.Length == 2 && int.TryParse(wh[0], out int ow) && int.TryParse(wh[1], out int oh) && ow >= 16 && oh >= 16) { w = ow; hh = oh; }
            var rt = new RenderTexture(w, hh, 32, RenderTextureFormat.Default) { antiAliasing = 1, name = "PerfTourTape" };
            rt.Create();
            var holder = new GameObject("PerfTourTape"); holder.SetActive(false);
            var off = holder.AddComponent<OffscreenView>(); off.cam = Camera.main; off.rt = rt;
            holder.SetActive(true);
            yield return StillCheck("tape", off);
            RaceReplay.FaceShell = true;
            Destroy(holder);
            yield return null;
            rt.Release();
        }

        // ---- the recording ----
        static Vector3 TapeWay(RaceReplay rr, int i, float t)
        {
            var f = rr.TrackFrames(i);
            int k = 0, n = Mathf.Min(f.Count, rr.FrameCount);
            while (k < n - 2 && rr.SampleClock(k + 1) <= t) k++;
            int a = Mathf.Max(0, k - 1), b = Mathf.Min(n - 1, k + 2);
            float dt = rr.SampleClock(b) - rr.SampleClock(a);
            if (dt <= 0f || dt > 1f) return Vector3.zero;
            Vector3 d = (f[b].pos - f[a].pos) / dt; d.y = 0f;
            return d;
        }

        /// <summary>The nose as it is DRAWN: from the tail lamps to the headlamps, which hang on the shell. Zero: no lamps found.</summary>
        static Vector3 DrawnNose(CarController c)
        {
            Vector3 head = Vector3.zero, tail = Vector3.zero; int h = 0, t = 0;
            foreach (var x in c.GetComponentsInChildren<Transform>(true))
            {
                if (x.name == "Headlight0" || x.name == "Headlight1") { head += x.position; h++; }
                else if (x.name == "Taillight0" || x.name == "Taillight1") { tail += x.position; t++; }
            }
            if (h == 0 || t == 0) return Vector3.zero;
            Vector3 d = head / h - tail / t; d.y = 0f;
            return d;
        }

        static string TapeWho(RaceReplay rr, int i)
        {
            var c = rr.TrackCar(i); var b = c != null ? c.GetComponent<CarBody>() : null;
            return rr.TrackName(i) + (b != null && b.Def != null ? " (" + b.Def.key + ", model turned " + b.Def.bodyYaw.ToString("0", SCI) + ")" : "");
        }

        IEnumerator StillNoses(int moments, bool old)
        {
            var rr = RaceReplay.Instance;
            if (rr == null || !RaceReplay.Playing) { StillSay("NOSES: no recording plays"); yield break; }
            RaceReplay.FaceShell = !old;
            rr.ToolPause(true);
            var offs = new List<float>[rr.TrackCount];
            for (int i = 0; i < offs.Length; i++) offs[i] = new List<float>();
            int dark = 0;
            for (int m = 0; m < moments; m++)
            {
                float t = rr.Duration * (m + 0.5f) / moments;
                rr.Seek(t, hard: true);
                yield return null;
                for (int i = 0; i < offs.Length; i++)
                {
                    var c = rr.TrackCar(i);
                    Vector3 way = TapeWay(rr, i, t);
                    if (c == null || way.magnitude < 5f) continue;
                    Vector3 nose = DrawnNose(c);
                    if (nose.sqrMagnitude < 0.25f) { dark++; continue; }
                    offs[i].Add(Vector3.Angle(nose, way));
                }
            }
            int back = 0, good = 0, cars = 0;
            for (int i = 0; i < offs.Length; i++)
            {
                var o = offs[i]; o.Sort();
                if (o.Count == 0) { StillSay("  " + TapeWho(rr, i) + ": never seen moving"); continue; }
                cars++;
                int ok = 0, rev = 0; foreach (float a in o) { if (a < 10f) ok++; if (a > 90f) rev++; }
                if (rev * 2 > o.Count) back++; else if (o[o.Count / 2] < 10f) good++;
                StillSay($"  {TapeWho(rr, i)}: {o.Count} moments, nose within 10 deg of its way in {ok}, backwards in {rev}, middle {o[o.Count / 2].ToString("0.0", SCI)} deg, most {o[o.Count - 1].ToString("0.0", SCI)}");
            }
            StillSay($"NOSES {(old ? "as PC144" : "now")}: {good} of {cars} cars drive nose first, {back} backwards ({moments} moments of {rr.Duration.ToString("0", SCI)} s{(dark > 0 ? ", " + dark + " times no lamps to tell by" : "")})");
            RaceReplay.FaceShell = true;
        }

        /// <summary>The fullest moments of the race: most cars on the move within 24 m of one of them; ten seconds apart.</summary>
        static List<(float t, int seed, int n)> FieldMoments(RaceReplay rr)
        {
            var all = new List<(float t, int seed, int n, float wide)>();
            for (float t = 4f; t < rr.Duration - 2f; t += 0.5f)
            {
                int k = 0; while (k < rr.FrameCount - 2 && rr.SampleClock(k + 1) <= t) k++;
                (float t, int seed, int n, float wide) best = (t, -1, 0, 0f);
                for (int i = 0; i < rr.TrackCount; i++)
                {
                    if (TapeWay(rr, i, t).magnitude < 9f) continue;
                    int n = 1; float wide = 0f;
                    for (int j = 0; j < rr.TrackCount; j++)
                    {
                        if (j == i || TapeWay(rr, j, t).magnitude < 9f) continue;
                        float d = (rr.TrackFrames(j)[k].pos - rr.TrackFrames(i)[k].pos).magnitude;
                        if (d < 24f) { n++; wide += d; }
                    }
                    if (n > best.n || n == best.n && wide < best.wide) best = (t, i, n, wide);
                }
                if (best.seed >= 0) all.Add(best);
            }
            all.Sort((a, b) => a.n != b.n ? b.n.CompareTo(a.n) : a.wide.CompareTo(b.wide));
            var l = new List<(float, int, int)>();
            foreach (var a in all) if (!l.Exists(x => Mathf.Abs(x.Item1 - a.t) < 10f)) l.Add((a.t, a.seed, a.n));
            return l;
        }

        IEnumerator StillField(string name, string which, bool old, OffscreenView off)
        {
            var rr = RaceReplay.Instance;
            if (rr == null || !RaceReplay.Playing) { StillSay("FIELD: no recording plays"); yield break; }
            var moments = FieldMoments(rr);
            if (moments.Count == 0) { StillSay("FIELD: nobody moves on it"); yield break; }
            float t; int seed;
            if (which.StartsWith("t") && float.TryParse(which.Substring(1), System.Globalization.NumberStyles.Float, SCI, out float asked))
            { t = asked; seed = 0; for (int i = 1; i < rr.TrackCount; i++) if (TapeWay(rr, i, t).magnitude > TapeWay(rr, seed, t).magnitude) seed = i; }
            else { int.TryParse(which, out int k); var m = moments[Mathf.Clamp(k, 0, moments.Count - 1)]; t = m.t; seed = m.seed; }
            RaceReplay.FaceShell = !old;
            rr.ToolPause(true);
            rr.Seek(t, hard: true);
            yield return null; yield return null;
            var cars = new List<int>(); Vector3 at = Vector3.zero;
            for (int i = 0; i < rr.TrackCount; i++)
                if (rr.TrackCar(i) != null && (rr.TrackCar(i).transform.position - rr.TrackCar(seed).transform.position).magnitude < 24f) { cars.Add(i); at += rr.TrackCar(i).transform.position; }
            at /= Mathf.Max(1, cars.Count);
            Vector3 way = TapeWay(rr, seed, t); if (way.sqrMagnitude < 0.01f) way = rr.TrackCar(seed).transform.forward; way.y = 0f; way.Normalize();
            // from the side, where most of them are free to be seen
            Vector3 eye = at + Vector3.up * 6f; float bestScore = float.NegativeInfinity; float fov = 50f; int seen = 0;
            int mask = ~((1 << 2) | (1 << 10));
            foreach (float az in new[] { 90f, -90f, 65f, -65f, 115f, -115f, 40f, -40f, 140f, -140f })
                foreach (float dist in new[] { 8f, 11f, 15f, 20f })
                    foreach (float up in new[] { 1.6f, 2.6f, 4.2f })
                    {
                        Vector3 e = at + Quaternion.AngleAxis(az, Vector3.up) * way * dist; e.y = at.y + up;
                        if (Physics.Raycast(e + Vector3.up * 40f, Vector3.down, out var g, 90f, mask, QueryTriggerInteraction.Ignore) && g.point.y > e.y - 0.5f) continue;   // (in the ground, or under it)
                        int free = 0; float wide = 0f;
                        foreach (int i in cars)
                        {
                            Vector3 p = rr.TrackCar(i).transform.position + Vector3.up * 0.8f;
                            wide = Mathf.Max(wide, Vector3.Angle(at + Vector3.up * 0.6f - e, p - e));
                            if (!Physics.Linecast(e, p, out var hit, mask, QueryTriggerInteraction.Ignore) || hit.collider.GetComponentInParent<CarController>() != null) free++;
                        }
                        float score = free * 10f - Mathf.Abs(Mathf.Abs(az) - 90f) * 0.06f - dist * 0.25f - Mathf.Max(0f, wide - 32f) * 0.8f;
                        if (score > bestScore) { bestScore = score; eye = e; seen = free; fov = Mathf.Clamp(wide * 1.25f + 8f, 24f, 62f); }
                    }
            var go = new GameObject("FieldRig"); var rig = go.AddComponent<FieldRig>();
            rig.cam = off.cam; rig.pos = eye; rig.rot = Quaternion.LookRotation(at + Vector3.up * 0.5f - eye, Vector3.up); rig.fov = fov;
            for (float r0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - r0 < 2.5f;) yield return null;
            for (int i = 0; i < 4; i++) yield return null;
            StillPng(name, StillRead(off.rt), off.rt.width, off.rt.height, true);
            StillSay($"FIELD {name} ({(old ? "as PC144" : "now")}): {t.ToString("0.0", SCI)} s into it, {cars.Count} cars within 24 m, {seen} of them free to be seen");
            foreach (int i in cars)
            {
                Vector3 v = TapeWay(rr, i, t), nose = DrawnNose(rr.TrackCar(i));
                StillSay($"  {TapeWho(rr, i)}: {(v.magnitude * 3.6f).ToString("0", SCI)} km/h, nose {(nose.sqrMagnitude < 0.25f ? "unknown" : Vector3.Angle(nose, v).ToString("0", SCI) + " deg off its way")}");
            }
            Destroy(go);
            RaceReplay.FaceShell = true;
        }

        // ---- the damage ----
        void StillDamage(string to)
        {
            int want = to == "full" ? DebugCarOps.DamageIsOn : DebugCarOps.DamageIsLook;
            for (int i = 0; i < 3 && DebugCarOps.DamageRule(S) != want; i++) DebugCarOps.NextDamageRule(S);
            var cr = car != null ? car.GetComponent<CollisionResponder>() : null;
            StillSay("DAMAGE is " + VisualOnly.Label + " from now on; this car's hits: " + (cr == null || cr.Damage == null ? "no damage book here" : VisualOnly.Drives(cr) ? "only what can be seen" : "real"));
        }

        void StillCarSay(string name)
        {
            var cr = car != null ? car.GetComponent<CollisionResponder>() : null; var led = cr != null ? cr.Damage : null;
            var temp = car != null ? car.GetComponent<EngineTemp>() : null; var look = car != null ? car.GetComponent<DamageLook>() : null;
            var mine = S.FindCar(RaceHandoff.CarId);
            if (car == null) { StillSay("CAR " + name + ": no car"); return; }
            string s = $"CAR {name}: {car.speedKmh.ToString("0", SCI)} km/h, power x {car.faultAccelMult.ToString("0.00", SCI)}, pull {car.hitSteerPull.ToString("0.00", SCI)} deg" +
                       (temp == null ? "" : $", radiator {temp.radiatorCond.ToString("0.0", SCI)} leaking {temp.radiatorWeep.ToString("0.000", SCI)}, engine {(temp.Seized ? "SEIZED" : "runs")}") +
                       (CarOut.Is(car) ? ", OUT" : "") + (CareerDrive.NeedsTow(car) ? ", needs the truck" : "") + (InjuryFx.Active != null ? ", the driver is hurt" : "");
            if (cr != null) s += $"; scrapes {cr.DamageScore.ToString("0.0", SCI)}, of them only to look at {cr.LookScore.ToString("0.0", SCI)}";
            if (led != null)
            {
                int looks = 0; string rows = "";
                foreach (var i in led.incidents) { if (i.look) looks++; foreach (var r in i.outcome.rows) rows += " " + r.id; }
                s += $"; hits {led.incidents.Count}, of them only to look at {looks}, fail {led.Failed}, rows:{(rows == "" ? " none" : rows)}";
            }
            if (look != null) s += $"; seen: front {look.Now.zones.x.ToString("0.00", SCI)} rear {look.Now.zones.y.ToString("0.00", SCI)}, lamps out {look.Now.lampOut}, lamp glass broken {look.Now.lampGlass}, panes {look.Now.panes}";
            if (mine != null) { s += $"; in the career: body {mine.carHP.ToString("0.0", SCI)}, paint {mine.paint.ToString("0.0", SCI)}, engine {mine.engine.ToString("0.0", SCI)}, faults"; foreach (var f in mine.faults) s += " " + f.id; if (mine.faults.Count == 0) s += " none"; }
            StillSay(s);
        }

        IEnumerator StillGo(float secs)
        {
            if (car == null) { StillSay("GO: no car"); yield break; }
            Vector3 from = car.transform.position; float top = 0f;
            for (float t0 = Time.time; Time.time - t0 < secs;) { car.throttleInput = 1f; car.brakeInput = 0f; car.handbrakeInput = false; car.steerInput = 0f; top = Mathf.Max(top, car.speedKmh); yield return null; }
            for (float t0 = Time.time; Time.time - t0 < 4f && Mathf.Abs(car.speedKmh) > 2f;) { car.throttleInput = 0f; car.brakeInput = 1f; yield return null; }
            StillSay($"GO {secs.ToString("0.0", SCI)} s at full throttle: up to {top.ToString("0", SCI)} km/h, {(car.transform.position - from).magnitude.ToString("0", SCI)} m");
        }
    }
}
