using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// Q. DO ROLLING RIMS BLUR (RimBlur; the owner 12-22: the wheels "don't seem
    /// to rotate at the accurate speeds"). Painted and open rims at 20, 40 and
    /// 70 mph, the row off and on: eight pictures in a row, each 1/60 s after
    /// the last, of the front wheel (PSX_Q_SNAP = folder), and one whole
    /// picture of the car. Then the rules: a parked, slow or locked wheel is
    /// sharp, 40 mph is a disc, and nothing is left on when the row goes off.
    /// PSX_HANDLING_ONLY=Q, PSX_Q_CARS=a|b.
    /// </summary>
    public partial class HandlingPlayCheckRunner
    {
        const int QCrop = 340, QFrames = 8;

        Camera qCam;
        /// <summary>A camera beside the car, following it: both wheels of one side, the front one crossing the middle.</summary>
        void QAim(float side, float ahead, float up, float fov)
        {
            if (qCam == null)
            {
                qCam = new GameObject("Q side cam").AddComponent<Camera>();
                qCam.nearClipPlane = 0.1f; qCam.farClipPlane = 3000f; qCam.enabled = false;
            }
            qCam.fieldOfView = fov;
            var t = car.transform;
            Vector3 hub = car.wheelHubs[side < 0f ? 0 : 1].position;
            qCam.transform.position = hub + t.right * side + t.forward * ahead + Vector3.up * up;
            qCam.transform.LookAt(hub - t.forward * 0.35f, Vector3.up);
        }

        static Color32[] QCut(Texture2D tex, Camera c, Vector3 at, out int w)
        {
            c.aspect = tex.width / (float)tex.height;
            Vector3 vp = c.WorldToViewportPoint(at);
            w = QCrop;
            int x = Mathf.Clamp(Mathf.RoundToInt(vp.x * tex.width) - w / 2, 0, tex.width - w), y = Mathf.Clamp(Mathf.RoundToInt(vp.y * tex.height) - w / 2, 0, tex.height - w);
            var all = tex.GetPixels32();
            var o = new Color32[w * w];
            for (int r = 0; r < w; r++) System.Array.Copy(all, (y + r) * tex.width + x, o, r * w, w);
            return o;
        }

        IEnumerator TestQ(System.Func<string, CarSpec> pick, RaceHandoffApplier applier)
        {
            float capWas = Time.captureDeltaTime; bool onWas = RimBlur.On;
            Application.targetFrameRate = -1; QualitySettings.vSyncCount = 0;
            Time.captureDeltaTime = 1f / 60f;
            HandlingPlayCheck.Check(RimBlur.FadeAt(0f, 5, 1f / 60f) == 0f, "Q: a parked wheel is sharp");
            // five spokes, 0.31 m, 60 pictures a second: half way to the next spoke is where the eye sees it run backwards
            float back = 0.5f * 360f / 5f * 60f;
            HandlingPlayCheck.Check(RimBlur.FadeAt(back * 0.85f, 5, 1f / 60f) >= 0.999f, "Q: five spokes are all blur before they can seem to run backwards",
                                    (back * Mathf.Deg2Rad * 0.31f * 2.237f).ToString("0") + " mph at 60 a second");
            HandlingPlayCheck.Check(RimBlur.FadeAt(back, 5, 1f / 200f) >= 0.999f, "Q: more pictures a second do not bring the spokes back");
            string dir = System.Environment.GetEnvironmentVariable("PSX_Q_SNAP");
            string env = System.Environment.GetEnvironmentVariable("PSX_Q_CARS");
            RDraw(false);
            float lane = 4200f;
            foreach (var name in !string.IsNullOrEmpty(env) ? env.Split('|') : new[] { "ACCORD Coupe", "SKYLINE GT-R (R34)", "SUPRA 3.0GT Turbo A", "CHARGER 440", "MX-5 Miata (NA)" })
            {
                var spec = pick(name);
                HandlingPlayCheck.Check(spec != null, "Q: " + name + " is in the catalog with a model");
                if (spec == null) continue;
                lane += 60f; xLane = lane;
                yield return RSwap(spec, new RollRun { tag = "Q", rates = true, damper = 1f }, applier);
                string file = RSlugQ(spec.id);
                RimBlur rims = null;
                foreach (int mph in new[] { 20, 40, 70 })
                {
                    float v = mph * 0.44704f;
                    foreach (bool on in new[] { false, true })
                    {
                        RimBlur.On = on;
                        yield return Place(-14000f, 0f, v);
                        drive = true; steer = 0f;
                        for (float t = 0f; t < 1.4f; t += step) { throttle = HoldThrottle(v); yield return new WaitForFixedUpdate(); }
                        rims = car.GetComponent<RimBlur>();
                        float shown = rims != null ? rims.Shown(1) : -1f;
                        HandlingPlayCheck.Note("Q: " + spec.name + " at " + mph + " mph, blur " + (on ? "ON" : "off") + ": " + (shown * 100f).ToString("0") + " % (" +
                                               (rims != null && rims.SpokesOf(1) > 0 ? rims.SpokesOf(1) + " spokes, " + (rims.OpenRim(1) ? "open rim" : "closed face") : "rim not looked at") + ")");
                        if (!on) HandlingPlayCheck.Check(shown <= 0f, "Q: " + spec.name + ", row off: sharp at " + mph + " mph");
                        else if (mph >= 40) HandlingPlayCheck.Check(shown >= 0.999f, "Q: " + spec.name + ": all blur at " + mph + " mph", shown.ToString("0.00"));
                        if (string.IsNullOrEmpty(dir)) continue;
                        Directory.CreateDirectory(dir);
                        var strip = new Color32[QCrop * QFrames * QCrop];
                        for (int f = 0; f < QFrames; f++)
                        {
                            throttle = HoldThrottle(v);
                            yield return null;
                            QAim(2.6f, 0.7f, 0.25f, 34f);
                            var tex = CarDotsShots.Render(qCam, Object.FindFirstObjectByType<PSXCameraOutput>(), true);
                            var cut = QCut(tex, qCam, car.wheelHubs[1].position, out int w);
                            for (int r = 0; r < w; r++) System.Array.Copy(cut, r * w, strip, r * w * QFrames + f * w, w);
                            if (f == 0 && mph != 20)
                            {
                                QAim(5.4f, 2.6f, 0.75f, 40f);
                                Object.Destroy(tex);
                                tex = CarDotsShots.Render(qCam, Object.FindFirstObjectByType<PSXCameraOutput>(), true);
                                File.WriteAllBytes(Path.Combine(dir, file + "_" + mph + (on ? "_NEW" : "_OLD") + "_car.png"), tex.EncodeToPNG());
                            }
                            Object.Destroy(tex);
                        }
                        var s = new Texture2D(QCrop * QFrames, QCrop, TextureFormat.RGB24, false);
                        s.SetPixels32(strip); s.Apply();
                        File.WriteAllBytes(Path.Combine(dir, file + "_" + mph + (on ? "_NEW" : "_OLD") + "_wheel.png"), s.EncodeToPNG());
                        Object.Destroy(s);
                    }
                }
                // locked at 70 mph: sharp again, at once
                throttle = 0f; brake = 1f;
                float locked = 0f, left = 1f;
                for (float t = 0f; t < 3f && VFwd() > 3f && locked < 0.3f; t += step)
                {
                    yield return new WaitForFixedUpdate();
                    locked = car.WheelLocked(1) ? locked + step : 0f;
                    if (locked > 0.2f) left = Mathf.Min(left, rims.Shown(1));
                }
                brake = 0f;
                if (locked > 0.2f) HandlingPlayCheck.Check(left <= 0f, "Q: " + spec.name + ": a locked wheel is sharp", left.ToString("0.00"));
                yield return Place(-14000f, 0f, 30f);
                for (float t = 0f; t < 0.6f; t += step) yield return new WaitForFixedUpdate();
                RimBlur.On = false;
                yield return null; yield return null;
                HandlingPlayCheck.Check(rims.Shown(1) <= 0f, "Q: " + spec.name + ": the row off mid-drive, sharp at once");
                drive = false;
            }
            HandlingPlayCheck.Note("Q: " + RimBlur.Baked + " rim pictures made");
            RimBlur.On = onWas;
            if (qCam != null) Object.Destroy(qCam.gameObject);
            RSet(false, true); RDraw(true);
            Time.captureDeltaTime = capWas;
        }

        static string RSlugQ(string id)
        {
            var b = new System.Text.StringBuilder();
            foreach (char c in id) b.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : '_');
            return b.ToString();
        }
    }
}
