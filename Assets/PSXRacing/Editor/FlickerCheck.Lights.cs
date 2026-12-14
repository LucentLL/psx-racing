using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE FLICKER CHECK, the lamps in a race (PSX_FLK_MODE=race, PSX_FLK_VENUE): a night race with
    /// PSX_FLK_RIVALS rivals, the player's car on the autopilot at PSX_FLK_SKILL (0.90: behind the field), the
    /// chase view then the cockpit, PSX_FLK_SECS game seconds each at 30 frames a second. Every frame is drawn as
    /// the player gets it and, for every lit car (the player's, the rivals, the traffic) and every street lamp of
    /// the lamp table, one row goes to lights.csv: what its parts are doing (lens and cone renderers, its weight
    /// in the per-pixel beam table, its rank and score, the cut) and what the PICTURE shows (the brightest pixel
    /// at its lamps, in the camera's own frame and in the frame after the display's blit; the mean of the road
    /// 9 m ahead of its lamps), with whether a solid or another car stands in the way. The round's lights.py
    /// counts the flips and says what kind each is.
    /// </summary>
    public partial class FlickerCheckRunner
    {
        byte[] pixRaw;
        Texture2D readRaw;

        void RenderBoth(Camera cam)
        {
            Render(cam);
            if (readRaw == null) readRaw = new Texture2D(W, H, TextureFormat.RGBA32, false);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            readRaw.ReadPixels(new Rect(0, 0, W, H), 0, 0, false);
            RenderTexture.active = prev;
            var raw = readRaw.GetRawTextureData<byte>();
            if (pixRaw == null || pixRaw.Length != raw.Length) pixRaw = new byte[raw.Length];
            raw.CopyTo(pixRaw);
        }

        /// <summary>The brightest pixel (luma, 0..255) within <paramref name="half"/> pixels of a viewport point.</summary>
        float MaxLum(byte[] px, Vector3 vp, int half)
        {
            int cx = Mathf.RoundToInt(vp.x * W), cy = Mathf.RoundToInt(vp.y * H);
            float best = 0f;
            for (int y = Mathf.Max(0, cy - half); y <= Mathf.Min(H - 1, cy + half); y++)
                for (int x = Mathf.Max(0, cx - half); x <= Mathf.Min(W - 1, cx + half); x++)
                {
                    int i = (y * W + x) * 4;
                    float l = 0.299f * px[i] + 0.587f * px[i + 1] + 0.114f * px[i + 2];
                    if (l > best) best = l;
                }
            return best;
        }

        float MeanLum(byte[] px, Vector3 vp, int hx, int hy)
        {
            int cx = Mathf.RoundToInt(vp.x * W), cy = Mathf.RoundToInt(vp.y * H);
            double s = 0; int n = 0;
            for (int y = Mathf.Max(0, cy - hy); y <= Mathf.Min(H - 1, cy + hy); y++)
                for (int x = Mathf.Max(0, cx - hx); x <= Mathf.Min(W - 1, cx + hx); x++)
                {
                    int i = (y * W + x) * 4;
                    s += 0.299f * px[i] + 0.587f * px[i + 1] + 0.114f * px[i + 2]; n++;
                }
            return n > 0 ? (float)(s / n) : -1f;
        }

        static bool OnScreen(Vector3 vp) => vp.z > 0.3f && vp.x > 0.01f && vp.x < 0.99f && vp.y > 0.01f && vp.y < 0.99f;

        /// <summary>0 clear, 1 a solid in the way, 2 another car in the way.</summary>
        static int Blocked(Vector3 eye, Vector3 p, CarLights self)
        {
            var d = p - eye; float len = d.magnitude;
            if (len < 0.5f) return 0;
            if (!Physics.Raycast(eye, d / len, out var hit, len - 0.25f, ~0, QueryTriggerInteraction.Ignore)) return 0;
            var owner = hit.collider.GetComponentInParent<CarLights>();
            if (owner == null) return 1;
            return owner == self ? 0 : 2;
        }

        IEnumerator RaceLights()
        {
            stage = "race coming up";
            float t0 = Time.realtimeSinceStartup;
            while (RaceManager.Instance == null && Time.realtimeSinceStartup - t0 < 300f) yield return null;
            var rm = RaceManager.Instance;
            if (rm == null) { FlickerCheck.Line("FAIL the race never came up"); yield break; }
            var car = rm.playerCar;
            if (car != null)
            {
                var input = car.GetComponent<PlayerCarInput>();
                if (input != null) { input.inputEnabled = false; input.enabled = false; }
                var auto = car.gameObject.AddComponent<AIDriver>();
                auto.path = rm.path; auto.skill = EnvF("PSX_FLK_SKILL", 0.90f); car.allowReverse = false;
            }
            t0 = Time.realtimeSinceStartup;
            stage = "countdown";
            while (rm.State == RaceManager.RaceState.Countdown && Time.realtimeSinceStartup - t0 < 480f) yield return null;
            FlickerCheck.Line("race " + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name + ": green after " + (Time.realtimeSinceStartup - t0).ToString("0") + " s; " + rm.allCars.Count +
                              " cars; hour " + TimeOfDay.All[RaceHandoff.TimeOfDayIndex].name + " weather " + Seasons.CurrentWeather + "; NoPop " + StreetLights.NoPop + " Night3 " + StreetLights.Night3 + " Night4 " + StreetLights.Night4 +
                              " LightLook " + LightLook.On + "; beam cars " + CarLights.HeadCarsPC + "; far plane " + (Camera.main != null ? Camera.main.farClipPlane.ToString("0") : "-"));
            float secs = EnvF("PSX_FLK_SECS", 20f), lead = EnvF("PSX_FLK_LEAD", 3f);
            int saveEvery = Mathf.Max(1, Mathf.RoundToInt(EnvF("PSX_FLK_SAVEEVERY", 1f)));
            var racers = new HashSet<CarController>(rm.allCars);
            var csv = new StringBuilder("view,frame,t,kind,id,dist,face,blocked,sx,sy,parts,lit,brake,tableW,rank,score,cut,lamp_shown,lamp_raw,road_shown,road_raw,road_blocked,speed\n");
            var chosen = new List<(int handle, float rank, Vector3 pos, bool street)>();
            Time.captureFramerate = 30;
            string rootOut = OutDir;
            foreach (var view in new[] { ChaseCamera.View.Chase, ChaseCamera.View.Cockpit })
            {
                stage = "race " + view;
                string vn = view.ToString().ToLowerInvariant();
                ChaseCamera.PreviewView(view);
                for (int k = 0; k < Mathf.RoundToInt(lead * 30f); k++) yield return null;
                OutDir = Path.Combine(rootOut, vn);
                Directory.CreateDirectory(OutDir);
                int frames = Mathf.RoundToInt(secs * 30f);
                for (int f = 0; f < frames && rm.State != RaceManager.RaceState.Finished; f++)
                {
                    bool done = false; int ff = f;
                    lateWork = () =>
                    {
                        var cam = Camera.main;
                        RenderBoth(cam);   // warm-up (the speed blur's history)
                        RenderBoth(cam);
                        if (ff % saveEvery == 0) SaveJpg("f_" + ff.ToString("0000"), 80);
                        Vector3 eye = cam.transform.position;
                        var all = CarLights.ProbeAll;
                        for (int i = 0; i < all.Count; i++)
                        {
                            var l = all[i];
                            if (l == null || !l.isActiveAndEnabled) continue;
                            var pr = l.ProbeNow();
                            var tr = l.transform;
                            float dist = Vector3.Distance(tr.position, eye);
                            if (dist > 320f) continue;
                            var cc = l.car != null ? l.car : l.GetComponent<CarController>();
                            string kind = cc != null && cc == car ? "P" : cc != null && racers.Contains(cc) ? "R" : "T";
                            bool headSide = Vector3.Dot(tr.forward, eye - tr.position) > 0f;
                            Vector3 a = headSide ? pr.head0 : pr.tail0, b = headSide ? pr.head1 : pr.tail1;
                            Vector3 va = cam.WorldToViewportPoint(a), vb = cam.WorldToViewportPoint(b);
                            float ls = -1f, lr = -1f; int blk = -1; Vector3 vShow = va;
                            for (int k = 0; k < 2; k++)
                            {
                                var vp = k == 0 ? va : vb; var wp = k == 0 ? a : b;
                                if (!OnScreen(vp)) continue;
                                int bk = Blocked(eye, wp, l);
                                if (blk < 0 || bk < blk) blk = bk;
                                if (bk != 0) continue;
                                float s1 = MaxLum(pix, vp, 4), r1 = MaxLum(pixRaw, vp, 4);
                                if (s1 > ls) { ls = s1; vShow = vp; }
                                if (r1 > lr) lr = r1;
                            }
                            // the road 9 m ahead of its lamps
                            float rs = -1f, rr = -1f; int rblk = -1;
                            Vector3 mid = (pr.head0 + pr.head1) * 0.5f + tr.forward * 9f + Vector3.up * 1.5f;
                            if (Physics.Raycast(mid, Vector3.down, out var gh, 6f, ~(1 << 2), QueryTriggerInteraction.Ignore))
                            {
                                var gv = cam.WorldToViewportPoint(gh.point);
                                if (OnScreen(gv))
                                {
                                    rblk = Blocked(eye, gh.point + Vector3.up * 0.05f, null);
                                    if (rblk == 0) { rs = MeanLum(pix, gv, 5, 3); rr = MeanLum(pixRaw, gv, 5, 3); }
                                }
                            }
                            csv.Append(vn).Append(',').Append(ff).Append(',').Append((ff / 30f).ToString("0.000", Inv)).Append(',').Append(kind).Append(',')
                               .Append(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(l)).Append(',').Append(dist.ToString("0.0", Inv)).Append(',').Append(headSide ? 'H' : 'T').Append(',').Append(blk).Append(',')
                               .Append(vShow.x.ToString("0.000", Inv)).Append(',').Append(vShow.y.ToString("0.000", Inv)).Append(',')
                               .Append(pr.parts).Append(',').Append(pr.lit ? 1 : 0).Append(',').Append(pr.braking ? 1 : 0).Append(',')
                               .Append(pr.tableW.ToString("0.000", Inv)).Append(',').Append(pr.rank).Append(',').Append(pr.score.ToString("0.0", Inv)).Append(',').Append(CarLights.ProbeCut.ToString("0.0", Inv)).Append(',')
                               .Append(ls.ToString("0.0", Inv)).Append(',').Append(lr.ToString("0.0", Inv)).Append(',').Append(rs.ToString("0.0", Inv)).Append(',').Append(rr.ToString("0.0", Inv)).Append(',').Append(rblk).Append(',')
                               .Append(cc != null ? cc.speedKmh.ToString("0", Inv) : "0").Append('\n');
                        }
                        StreetLights.ProbeChosen(chosen);
                        foreach (var c in chosen)
                        {
                            if (!c.street) continue;
                            float dist = Vector3.Distance(c.pos, eye);
                            var vp = cam.WorldToViewportPoint(c.pos);
                            float ls = -1f, lr = -1f, rs = -1f, rr = -1f; int blk = -1, rblk = -1;
                            if (OnScreen(vp)) { blk = Blocked(eye, c.pos, null); if (blk == 0) { ls = MaxLum(pix, vp, 3); lr = MaxLum(pixRaw, vp, 3); } }
                            if (Physics.Raycast(c.pos + Vector3.down * 0.6f, Vector3.down, out var gh, 16f, ~(1 << 2), QueryTriggerInteraction.Ignore))
                            {
                                var gv = cam.WorldToViewportPoint(gh.point);
                                if (OnScreen(gv)) { rblk = Blocked(eye, gh.point + Vector3.up * 0.05f, null); if (rblk == 0) { rs = MeanLum(pix, gv, 5, 3); rr = MeanLum(pixRaw, gv, 5, 3); } }
                            }
                            csv.Append(vn).Append(',').Append(ff).Append(',').Append((ff / 30f).ToString("0.000", Inv)).Append(",S,").Append(c.handle).Append(',').Append(dist.ToString("0.0", Inv)).Append(",L,").Append(blk).Append(',')
                               .Append(vp.x.ToString("0.000", Inv)).Append(',').Append(vp.y.ToString("0.000", Inv)).Append(",0,1,0,")
                               .Append(c.rank.ToString("0.000", Inv)).Append(",-1,0,0,")
                               .Append(ls.ToString("0.0", Inv)).Append(',').Append(lr.ToString("0.0", Inv)).Append(',').Append(rs.ToString("0.0", Inv)).Append(',').Append(rr.ToString("0.0", Inv)).Append(',').Append(rblk).Append(",0\n");
                        }
                        done = true;
                    };
                    yield return null;
                    while (!done) yield return null;
                }
                FlickerCheck.Line("recorded " + vn + ": " + frames + " frames; player at " + (car != null ? car.transform.position.ToString("F0") + " " + car.speedKmh.ToString("0") + " km/h" : "-") + "; lit cars " + CarLights.ProbeAll.Count + ", beam table took " + CarLights.ProbeTaken);
            }
            OutDir = rootOut;
            Time.captureFramerate = 0;
            try { File.WriteAllText(Path.Combine(OutDir, "lights.csv"), csv.ToString()); } catch (System.Exception) { }
        }
    }
}
