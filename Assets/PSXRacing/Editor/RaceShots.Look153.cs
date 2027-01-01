using System.Collections;
using System.Collections.Generic;
using System.Linq;
using PSXRacing.People;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// PC152's slide 14 again (people153): PSX_RS_PLAN "BlueRidge:afternoon:look" = his place on the grid with the starter's arms up, before (rows "peoplelight" and "peoplemove" at OLD) and
    /// after, in the same instant, and the brightness in numbers; "...:film" = every place a camera person stands on that road: how far from the pavement, and pictures.
    /// </summary>
    public partial class RaceShotsRunner
    {
        static Color Mean(Texture2D t, Vector3 world, Camera cam, int r = 2)
        {
            var s = cam.WorldToViewportPoint(world); if (s.z < 0f || s.x < 0.01f || s.x > 0.99f || s.y < 0.01f || s.y > 0.99f) return Color.clear; int x = (int)(s.x * t.width), y = (int)(s.y * t.height); var c = Color.clear; int n = 0;
            for (int i = -r; i <= r; i++) for (int j = -r; j <= r; j++) { c += t.GetPixel(Mathf.Clamp(x + i, 0, t.width - 1), Mathf.Clamp(y + j, 0, t.height - 1)); n++; } return c / n;
        }
        static string Code(Color c) => c.a <= 0f ? "out of the picture" : $"{(c.r * 0.30f + c.g * 0.59f + c.b * 0.11f) * 255f:0}";

        IEnumerator Look153(RaceManager rm, RaceReplay rp, string n)
        {
            Drivers.On = true; float w0 = Time.realtimeSinceStartup; while ((PeopleLife.TheStarter == null || rm.CountdownRemaining - 1f > 0.9f) && Time.realtimeSinceStartup - w0 < 90f && rm.State != RaceManager.RaceState.Racing) yield return null;
            RaceShots.L($"  drivers {Drivers.Seats.Count}, starter {(PeopleLife.TheStarter != null ? "there" : "none")}, state {rm.State}"); Time.timeScale = 0f; for (int i = 0; i < 10; i++) yield return null;
            var cam = Camera.main; var me = rm.playerCar; Vector3 f = me.transform.forward, r = me.transform.right, at = me.transform.position; var left = rm.allCars.Where(c => c != me && Vector3.Dot(c.transform.position - at, r) < -1f).OrderBy(c => (c.transform.position - at).sqrMagnitude).FirstOrDefault() ?? rm.allCars.First(c => c != me);
            var st = PeopleLife.TheStarter;
            for (int k = 0; k < 2; k++)
            {
                PeopleLife.Light = k == 1; yield return null; yield return null; string w = k == 0 ? "before" : "after"; Shoot($"{n}_{w}_chase"); Vector3 lp = left.transform.position, lf = left.transform.forward, lr = left.transform.right;
                Shoot($"{n}_{w}_side", lp + lr * 2.6f + Vector3.up * 1.5f - lf * 1.6f, lp + Vector3.up * 0.95f, 42f); Shoot($"{n}_{w}_front", lp + lr * 1.9f + lf * 4.2f + Vector3.up * 1.35f, lp + Vector3.up * 0.9f, 34f); Shoot($"{n}_{w}_behind", at - f * 4.6f + Vector3.up * 1.45f, at + Vector3.up * 0.95f, 30f);
                var next = rm.allCars.Where(c => c != me && Vector3.Dot(c.transform.position - at, f) > 2f && Mathf.Abs(Vector3.Dot(c.transform.position - at, r)) < 1.4f).OrderBy(c => (c.transform.position - at).sqrMagnitude).FirstOrDefault();
                if (next != null) { Vector3 np = next.transform.position, nr = next.transform.right, nf = next.transform.forward; Shoot($"{n}_{w}_lit", np + nr * 2.5f + Vector3.up * 1.45f - nf * 1.7f, np + Vector3.up * 0.95f, 42f); Shoot($"{n}_{w}_litbehind", np - nf * 3.4f + Vector3.up * 1.5f, np + Vector3.up * 1f, 34f); }
                if (st != null) { var s = st.p.transform.position; Shoot($"{n}_{w}_starter", s - f * 5.5f + r * 1.0f + Vector3.up * 1.5f, s + Vector3.up * 1.2f, 32f); }
            }
            PeopleLife.Light = true; Time.timeScale = 1f;
            // ---- does everybody move in every frame? (how far the head, a hand and a foot went since the frame before)
            foreach (bool smooth in new[] { false, true })
            {
                PeopleLife.Smooth = smooth; for (int i = 0; i < 5; i++) yield return null; int frames = 0, stood = 0; var last = new Vector3[25]; float most = 0f, mean = 0f, fast = 0f; if (st == null) break; var p = st.p;
                for (int i = 0; i < 60; i++) { yield return null; float d = 0f; for (int b = 0; b < 25; b++) { var q = p.Bone(b) != null ? p.Bone(b).position : Vector3.zero; if (i > 0) d = Mathf.Max(d, (q - last[b]).magnitude); last[b] = q; } if (i == 0) continue; frames++; if (d < 1e-5f) stood++; most = Mathf.Max(most, d); mean += d; fast = Mathf.Max(fast, d / Mathf.Max(1e-4f, Time.deltaTime)); }
                if (smooth) yield return Steps153(p, n + "_steps", 25f);
                RaceShots.L($"  starter {(smooth ? "NEW" : "OLD")}: in {frames} frames he did not move at all in {stood}; farthest in one frame {most * 1000f:0} mm, mean {mean / Mathf.Max(1, frames) * 1000f:0.0} mm, fastest {fast:0.0} m/s");
            }
        }

        /// <summary>GO: the starter's arms come down and he leaves, from a place that does not move, a picture every fourth of 60 frames a second; as in PC152 or as now.</summary>
        IEnumerator Go153(RaceManager rm, string n, bool now)
        {
            PeopleLife.Smooth = now; PeopleLife.Light = now; Drivers.On = true; float w0 = Time.realtimeSinceStartup; while ((PeopleLife.TheStarter == null || rm.CountdownRemaining > 3.4f || LaunchGrid.Staging) && Time.realtimeSinceStartup - w0 < 90f && rm.State != RaceManager.RaceState.Racing) yield return null;
            var st = PeopleLife.TheStarter; if (st == null || st.p == null) { RaceShots.Say(false, "a starter"); yield break; } var me = rm.playerCar; Vector3 f = me.transform.forward, r = me.transform.right, s = st.p.transform.position, to = PeopleLife.Roadside, mid = (s + to) * 0.5f;
            Vector3 eye = Floor(mid + f * 6.4f, 1.5f), at = mid + Vector3.up * 0.95f; Time.captureDeltaTime = 1f / 60f; var was = new Vector3[25]; int stood = 0;
            for (int i = 0; i < 165; i++)
            {
                if (i % 7 == 0) Shoot($"{n}_{(now ? "new" : "old")}_{i / 7:00}", eye, at, 46f); float d = 0f; for (int b = 0; b < 25 && st.p != null; b++) { var q = st.p.Bone(b) != null ? st.p.Bone(b).position : Vector3.zero; d = Mathf.Max(d, (q - was[b]).magnitude); was[b] = q; } if (i > 0 && d < 1e-5f) stood++; yield return null;
            }
            Time.captureDeltaTime = 0f; RaceShots.L($"  GO {(now ? "NEW" : "OLD")}: in 179 frames (from before he jogs to half a second after GO) he stood still in {stood}"); PeopleLife.Smooth = PeopleLife.Light = true;
        }
        static Vector3 Floor(Vector3 v, float h) { if (Physics.Raycast(v + Vector3.up * 5f, Vector3.down, out var hit, 20f, ~((1 << 2) | (1 << LayerMask.NameToLayer("Foliage"))), QueryTriggerInteraction.Ignore)) v.y = hit.point.y; v.y += h; return v; }

        /// <summary>Somebody on his way, eight pictures an eighth of a second apart, from beside him and going along.</summary>
        IEnumerator Steps153(Person p, string n, float wait)
        {
            float w = Time.realtimeSinceStartup; while (p != null && p.Speed < 0.25f && Time.realtimeSinceStartup - w < wait) yield return null; if (p == null || p.Speed < 0.25f) { RaceShots.L($"  {n}: he never moved"); yield break; }
            Time.captureDeltaTime = 1f / 40f; Vector3 last = p.transform.position; float far = 0f;
            for (int i = 0; i < 8 && p != null; i++) { var at = p.transform.position; far += (at - last).magnitude; last = at; var way = p.transform.right; Shoot($"{n}_{i}", at + way * 3.4f + Vector3.up * 1.1f, at + Vector3.up * 0.9f, 38f); for (int k = 0; k < 5; k++) yield return null; }
            Time.captureDeltaTime = 0f; RaceShots.L($"  {n}: {far:0.0} m in 0.9 s, {(p != null ? p.Speed : 0f):0.0} m/s");
        }

        /// <summary>His own body in the cockpit: PSX_RS_WHO "14,65,..." one after the other, looked down at from his eye, the feet from beside, and the hands from outside.</summary>
        IEnumerator Cabin153(RaceManager rm, string n)
        {
            float w0 = Time.realtimeSinceStartup; while (rm.CountdownRemaining > 2.5f && rm.State != RaceManager.RaceState.Racing && Time.realtimeSinceStartup - w0 < 60f) yield return null; ChaseCamera.SetView(ChaseCamera.View.Cockpit); for (int i = 0; i < 25; i++) yield return null; Time.timeScale = 0f; for (int i = 0; i < 3; i++) yield return null;
            var ci = FindAnyObjectByType<CockpitInterior>(FindObjectsInactive.Include); var cam = Camera.main; if (ci == null || ci.Person == null) { RaceShots.Say(false, "a cabin"); yield break; } RaceShots.L($"  pedals {(CockpitModel.HasPedals ? "cut out" : "NOT FOUND")}");
            float[] rest = { 0, 0, 0, 0, 0, 0, 0 }, gas = { 0, 0, 0, 1, 0, 0, 0 }, brake = { 0, 0, 0, 0, 1, 1, 0 }, clutch = { 1, 0, 1, 0, 0, 0, 0 }, heel = { 1, 0, 1, 0.7f, 0.9f, 1, 1 }, pull = { 0, 1, 1, 0, 0, 0, 0 };
            void Down(string s, float pitch, float yaw, float fov) { Vector3 e = cam.transform.position; var q = cam.transform.rotation * Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(pitch, 0f, 0f); Shoot(n + s, e, e + q * Vector3.forward, fov); }
            void Feet(string s) { var c = rm.playerCar.transform; Vector3 e = cam.transform.position; float k = ci.Current.scale; Shoot(n + s, e + (c.right * -0.03f - c.up * 0.27f + c.forward * 0.60f) * k, e + (-c.up * 0.80f + c.forward * 1.04f) * k, 66f); }
            var who = RaceShots.Env("PSX_RS_WHO", "14,65,21").Split(','); bool first = true;
            foreach (var w in who)
            {
                CockpitBody.ForTools = int.Parse(w); DriverMoves.Held = rest; for (int i = 0; i < 6; i++) yield return null; string t = "_" + w; RaceShots.L($"  figure {w}: sleeves to {ci.Person.Sleeve} of 20, hands {ci.Person.HandColor * 100f}"); Shoot(n + t + "_eye"); Down(t + "_lap", 48f, 0f, 62f);
                if (first) { Feet(t + "_f0rest"); foreach (var (s, h) in new[] { ("_f1gas", gas), ("_f2brake", brake), ("_f3clutch", clutch), ("_f4heel", heel) }) { DriverMoves.Held = h; yield return null; yield return null; Feet(t + s); } Down(t + "_lapheel", 48f, 0f, 62f); }
                else { DriverMoves.Held = clutch; yield return null; yield return null; Feet(t + "_f3clutch"); }
                first = false;
            }
            CockpitBody.On = false; for (int i = 0; i < 4; i++) yield return null; Shoot(n + "_off_eye"); CockpitBody.On = true; DriverMoves.Held = rest; ChaseCamera.SetView(ChaseCamera.View.Chase); Time.timeScale = 1f; for (int i = 0; i < 6; i++) yield return null; Time.timeScale = 0f; for (int i = 0; i < 6; i++) yield return null;
            {
                var c = rm.playerCar.transform; bool rhd = ci.Current.rhd; float s = rhd ? -1f : 1f; Vector3 at = c.position + Vector3.up * 0.95f;
                foreach (var (nm, h) in new[] { ("_out0wheel", rest), ("_out1shift", clutch), ("_out2brake", pull) }) { DriverMoves.Held = h; for (int i = 0; i < 4; i++) yield return null; Shoot(n + nm + "_side", at + c.right * (s * 2.3f) + Vector3.up * 0.55f - c.forward * 0.1f, at, 30f); Shoot(n + nm + "_behind", at - c.forward * 3.6f + Vector3.up * 0.5f + c.right * (s * 0.5f), at, 26f); }
            }
            Time.timeScale = 1f; DriverMoves.Held = null; CockpitBody.ForTools = 0;
        }

        IEnumerator Film153(RaceManager rm, RaceReplay rp, string n)
        {
            float w0 = Time.realtimeSinceStartup; RacePlan plan = null; while ((plan = RacePlan.For(rm, rp)) == null && Time.realtimeSinceStartup - w0 < 60f) yield return null; if (plan == null) { RaceShots.Say(false, "a plan"); yield break; }
            foreach (var key in PeopleLife.Private) { var cd = TrafficModels.Load(key); RaceShots.Say(cd != null && TrafficModels.KindOf(key) == TrafficModels.Car && (TrafficModels.Entry(key) != null || cd.key == key), "a private car: " + key, cd == null ? "none" : cd.displayName + ", " + cd.SkinCount + " paints: " + string.Join(" ", System.Array.ConvertAll(cd.skinMaterials, mm => mm != null ? mm.name : "-"))); }
            PeopleLife.CarsForTools = true; System.Array.Clear(PeopleLife.NoRoom, 0, 10); var all = FilmSpots.For(plan); int none = 0, i = 0, near = 0, rooms = 0; FilmSpots.Spot byCar = null; float nearest = 99f, roomMs = 0f, roomMost = 0f; var far = new List<float>(); var lens = new List<Vector3>();
            foreach (var s in all.spots) { all.Judge(s); if ((++i & 3) == 0) yield return null; if (!s.Stands) { none++; continue; } Vector3 foot = s.lens[0].pos - Vector3.up * RacePlan.EyeM; var sw = System.Diagnostics.Stopwatch.StartNew(); bool fits = PeopleLife.RoomFor(foot, plan, out var ca, out var cr); float took = (float)sw.Elapsed.TotalMilliseconds; roomMs += took; roomMost = Mathf.Max(roomMost, took); if (fits) { rooms++; float away = (ca - foot).magnitude + Vector3.Angle(cr * Vector3.up, Vector3.up) * 0.2f; if (away < nearest) { nearest = away; byCar = s; } } float how = RacePlan.PavedWithin(foot, 8f, out float d, out _) ? d : 8f; far.Add(how); lens.Add(s.lens[0].pos); if (how < 2.3f) near++; }
            far.Sort(); RaceShots.L($"  {all.spots.Count} places, nobody can stand at {none}; from the pavement: nearest {(far.Count > 0 ? far[0] : 0f):0.0} m, middle {(far.Count > 0 ? far[far.Count / 2] : 0f):0.0} m; nearer than 2.3 m: {near}; room for his car at {rooms} (looking for it {roomMs / Mathf.Max(1, far.Count):0.0} ms, at most {roomMost:0.0}); no room: no road {PeopleLife.NoRoom[0]}, not along the edge {PeopleLife.NoRoom[1]}, his feet {PeopleLife.NoRoom[2]}, steep {PeopleLife.NoRoom[3]}, height {PeopleLife.NoRoom[4]}, leaning {PeopleLife.NoRoom[5]}, uneven {PeopleLife.NoRoom[6]}, solid {PeopleLife.NoRoom[7]}, rail {PeopleLife.NoRoom[8]}, growing {PeopleLife.NoRoom[9]}"); if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                foreach (float lean in new[] { 0.19f, 0.27f, 0.36f }) foreach (float m in new[] { 6f, 12f })
                { PeopleLife.LeanM = lean; PeopleLife.FarM = m; int got = 0; float far0 = 0f; foreach (var l in lens) { if (PeopleLife.RoomFor(l - Vector3.up * RacePlan.EyeM, plan, out var cat, out var crot)) { got++; far0 += Vector3.Angle(crot * Vector3.up, Vector3.up); } } yield return null; RaceShots.L($"    side lower by {lean:0.00} m at most, {m:0} m from him at most: room at {got}, mean lean {(got > 0 ? far0 / got : 0f):0.0} deg"); }
                // the whole road, every 10 m on both sides: is there room for a car and somebody beside it at all?
                foreach (float lean in new[] { 0.19f, 0.27f, 0.36f })
                {
                    PeopleLife.LeanM = lean; PeopleLife.FarM = 3.5f; System.Array.Clear(PeopleLife.NoRoom, 0, 10); int got = 0, tried = 0; var where = ""; var pa = rm.path; int jump = Mathf.Max(1, Mathf.RoundToInt(10f / Mathf.Max(0.5f, pa.spacing)));
                    for (int q = 0; q < pa.Count; q += jump) for (int k = -1; k <= 1; k += 2) { Vector3 c = pa.GetPoint(q), h = pa.GetTangent(q); h.y = 0f; h.Normalize(); var rr = new Vector3(h.z, 0f, -h.x); if (!RacePlan.Stand(c + rr * (k * (pa.HalfAt(q, k) + 3.4f)), c.y, rr * k, false, out var eye)) continue; tried++; if (PeopleLife.RoomFor(eye - Vector3.up * RacePlan.EyeM, plan, out _, out _)) { got++; if (got <= 12) where += $" {q * pa.spacing:0}{(k > 0 ? "R" : "L")}"; } if (tried % 20 == 0) yield return null; }
                    RaceShots.L($"    the whole road, side lower by {lean:0.00} m at most: room at {got} of {tried};{where}; no: edge {PeopleLife.NoRoom[1]}, steep {PeopleLife.NoRoom[3]}, height {PeopleLife.NoRoom[4]}, leaning {PeopleLife.NoRoom[5]}, uneven {PeopleLife.NoRoom[6]}, solid {PeopleLife.NoRoom[7]}, rail {PeopleLife.NoRoom[8]}, growing {PeopleLife.NoRoom[9]}");
                }
                yield break;
            } RaceShots.Say(near == 0 || TrackCatalog.At(RaceHandoff.TrackIndex).city, "nobody films from the road's edge", near);
            // the first few as one sees them from the road, by day
            int shot = 0; Time.timeScale = 0.2f; var car = rm.playerCar; foreach (var s in all.spots)
            {
                if (!s.Stands || shot >= int.Parse(RaceShots.Env("PSX_RS_FILMSHOTS", "4"))) continue; Vector3 e = s.lens[0].pos, c = s.p.pos, h = s.p.heading; Vector3 from = c - h * 7f + Vector3.up * 1.5f; var cam = Camera.main; var keep = cam.transform.position; float w1 = Time.realtimeSinceStartup; Vector3 there = Floor(c + h * Vector3.Dot(e - c, h) - h * 11f, 1.6f);
                while (Time.realtimeSinceStartup - w1 < 6f && !(PeopleLife.TheFilmers != null && PeopleLife.TheFilmers.TryGetValue(s, out var g) && g.g.p != null)) { cam.transform.position = there; yield return null; }
                Shoot($"{n}_film_{shot++}", there, e - Vector3.up * 0.5f, 50f); cam.transform.position = keep;
            }
            if (byCar != null)
            {
                Vector3 e = byCar.lens[0].pos, c = byCar.p.pos, h = byCar.p.heading, there = Floor(c + h * Vector3.Dot(e - c, h) - h * 12f, 1.7f); var cam = Camera.main; var chase = FindAnyObjectByType<ChaseCamera>(); if (chase != null) chase.enabled = false;   // (it would carry the eye back to the player's car, and nobody stands farther than 280 m from the eye)
                float w1 = Time.realtimeSinceStartup; PeopleLife.CarsForTools = true;
                int f1 = Time.frameCount; while ((Time.realtimeSinceStartup - w1 < 40f || Time.frameCount - f1 < 400) && Time.realtimeSinceStartup - w1 < 260f && !(PeopleLife.TheFilmers != null && PeopleLife.TheFilmers.TryGetValue(byCar, out var hisCar) && hisCar.car != null)) { cam.transform.position = there; yield return null; } yield return null; Shoot($"{n}_filmcar", there, e, 46f); Shoot($"{n}_filmcar2", Floor(c + h * (Vector3.Dot(e - c, h) + 9f), 1.7f), e, 46f);
                Vector3 foot = e - Vector3.up * RacePlan.EyeM, mid = c + h * Vector3.Dot(e - c, h), to = mid - foot; to.y = 0f; to.Normalize(); Shoot($"{n}_filmclose", Floor(foot + to * 2.6f - h * 2.2f, 1.5f), foot + Vector3.up * 1.15f, 50f); Shoot($"{n}_filmclose2", Floor(foot + to * 4.2f + h * 1.2f, 1.5f), foot + Vector3.up * 0.9f, 60f); PeopleLife.Filming seen = null; PeopleLife.TheFilmers?.TryGetValue(byCar, out seen); RaceShots.L($"  film cars standing: {PeopleLife.TheFilmCars}; people with camcorders: {PeopleLife.TheFilmers?.Count ?? 0}; here: {(seen == null ? "nobody" : seen.g.p == null ? "no figure" : seen.car == null ? "on foot, looked " + seen.look + ", lean " + seen.lean : "with his car")}, after {Time.frameCount - f1} frames, {Time.realtimeSinceStartup - w1:0} s, eye {(cam.transform.position - there).magnitude:0} m off"); if (chase != null) chase.enabled = true;
            }
            Time.timeScale = 1f;
        }
    }
}
