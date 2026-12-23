using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE GLASS SHEET (rearglass-1223; owner 12-23: "Reflections on rear windshield only seem to show on the center.
    /// Mitsubishi GTO was even more noticeable"). One hidden run, one place, every shell a player can drive and the
    /// full-size traffic: the car stands at from=, wears each shell in turn, and is drawn from the chase camera and from
    /// a camera swung round it, with the panorama made three ways.
    ///
    ///   -perftour "stage=UptownLoop&amp;from=3060&amp;hour=Night&amp;probe=glass&amp;offscreen=1916x1027&amp;view=chase
    ///              [&amp;cars=gt_liftback_88,gt_coupe_92][&amp;faces=2][&amp;crop=820x560]"
    ///
    /// Pictures: &lt;tag&gt;_&lt;id&gt;_glass_&lt;shell&gt;_&lt;chase|turn&gt;_&lt;cam|shared|own|cam2&gt;.png
    ///   cam     a camera request a face (REFLECTIONS: FAST FACES off)
    ///   shared  the fast faces, the pose read from the shared camera at the submit (as PC137)
    ///   own     the fast faces, each with its own pose (FaceDrawer.OwnPose)
    ///   cam2    as cam, drawn again last: what two draws of one thing differ by
    /// "cam" and "own" must be the same picture. The clock stands while a shell is drawn.
    /// </summary>
    public partial class PerfTour
    {
        [DefaultExecutionOrder(19990)]   // after the chase rig, before the probe's view is drawn
        class SwingCam : MonoBehaviour
        {
            public Camera cam; public Transform about; public float yaw;
            Vector3 pos; Quaternion rot;   // the chase rig's own, kept from the last frame not swung (it may stand still with the clock)
            void LateUpdate()
            {
                if (cam == null || about == null) return;
                if (yaw == 0f) { pos = cam.transform.position; rot = cam.transform.rotation; return; }
                var q = Quaternion.AngleAxis(yaw, Vector3.up);
                var at = about.position;
                cam.transform.SetPositionAndRotation(at + q * (pos - at), q * rot);
            }
            public void Back() { yaw = 0f; cam.transform.SetPositionAndRotation(pos, rot); }
        }

        static readonly string[] GlassTraffic = { "crown_victoria", "fullsize_taxi", "fullsize_police", "fullsize_trooper" };

        IEnumerator GlassSheet(string id)
        {
            var cam = Camera.main;
            var body = car != null ? car.GetComponentInChildren<CarBody>(true) : null;
            if (cam == null || body == null) { Say("GLASS " + id + ": no camera or no car body"); yield break; }
            string q = Request() ?? "";
            int ow = 1916, oh = 1027, cw = 820, ch = 560;
            void Size(string s, ref int w, ref int h)
            {
                var p = (s ?? "").ToLowerInvariant().Split('x');
                if (p.Length == 2 && int.TryParse(p[0], out int a) && int.TryParse(p[1], out int b)) { w = Mathf.Clamp(a, 64, 8192); h = Mathf.Clamp(b, 64, 8192); }
            }
            Size(offscreenArg, ref ow, ref oh);
            Size(ShotLink.Query(q, "crop"), ref cw, ref ch);
            int.TryParse(ShotLink.Query(q, "faces") ?? "2", out int faces);

            var keys = new List<string>();
            string want = ShotLink.Query(q, "cars") ?? "";
            if (want.Length > 0 && want != "all") keys.AddRange(want.Split(','));
            else
            {
                foreach (var m in CarModelLibrary.Models) if (CarModelLibrary.OwnerShell(m.key) && !keys.Contains(m.key)) keys.Add(m.key);
                keys.AddRange(GlassTraffic);
            }

            var full = new RenderTexture(ow, oh, 32, RenderTextureFormat.Default) { antiAliasing = 1, name = "GlassFull" };
            var screen = new RenderTexture(ow, oh, 0, RenderTextureFormat.Default) { antiAliasing = 1, name = "GlassScreen" };
            full.Create(); screen.Create();
            var holder = new GameObject("PerfTourGlass");
            holder.SetActive(false);
            var view = holder.AddComponent<ProbeView>();
            view.cam = cam; view.rt = full; view.screen = screen; view.blit = true; view.halation = true;
            var outp = cam.GetComponent<PSXCameraOutput>();
            if (outp != null && outp.display != null) view.blitMat = outp.display.material;
            var swing = holder.AddComponent<SwingCam>();
            swing.cam = cam; swing.about = car.transform;
            view.Hold();
            holder.SetActive(true);

            bool wasDirect = CarReflections.Direct, wasPose = FaceDrawer.OwnPose, wasPaused = VolumetricClouds.Paused;
            int wasForce = ViewRatePrefs.ForceFaces;
            float wasScale = Time.timeScale;
            ViewRatePrefs.ForceFaces = Mathf.Clamp(faces, 1, 6);
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            for (int i = 0; i < 90; i++) { car.brakeInput = 1f; yield return null; }

            int done = 0;
            foreach (var raw in keys)
            {
                string key = raw.Trim();
                var def = CarModelLibrary.Load(key);
                if (def == null) { Say("GLASS no shell " + key); continue; }
                string wears = "";
                try
                {
                    CarSpec spec = null;
                    foreach (var c in CarCatalog.All) if (CarModelLibrary.KeyFor(c) == key) { spec = c; break; }
                    if (spec != null) { body.ApplySpec(spec); wears = spec.id; } else body.Apply(def, 0);
                }
                catch (System.Exception e) { Say("GLASS FAIL " + key + ": " + e.Message); continue; }
                for (float t = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t < 1.2f;) { car.brakeInput = 1f; car.throttleInput = 0f; yield return null; }
                Time.timeScale = 0f; VolumetricClouds.Paused = true;
                for (int v = 0; v < 2; v++)
                {
                    swing.yaw = v == 0 ? 0f : 38f;
                    for (int w = 0; w < 4; w++)
                    {
                        CarReflections.Direct = w == 1 || w == 2;
                        FaceDrawer.OwnPose = w != 1;
                        PictureClock.Settle(1f, "the glass sheet");   // (a stopped clock keeps the paint's panorama: made anew at each flip)
                        for (int i = 0; i < 16; i++) yield return null;
                        string name = tag + "_" + id + "_glass_" + key + "_" + (v == 0 ? "chase" : "turn") + "_" + (w == 0 ? "cam" : w == 1 ? "shared" : w == 2 ? "own" : "cam2") + ".png";
                        var png = GlassCrop(view.blitMat != null ? screen : full, cam, car.transform.position + Vector3.up * 0.7f, cw, ch);
                        PSXPerfTour_Post(name, png, png.Length);
                    }
                }
                swing.Back();
                Time.timeScale = wasScale; VolumetricClouds.Paused = wasPaused;
                done++;
                Say("GLASS " + key + " (" + wears + ") drawn");
            }
            CarReflections.Direct = wasDirect; FaceDrawer.OwnPose = wasPose; ViewRatePrefs.ForceFaces = wasForce;
            Say("GLASS DONE " + id + ": " + done + " of " + keys.Count + " shells, " + ViewRatePrefs.ForceFaces + " / " + faces + " faces a frame");
            Destroy(holder);
            yield return null;
            full.Release(); screen.Release(); Destroy(full); Destroy(screen);
            FrameRatePrefs.Apply();
        }

        static byte[] GlassCrop(RenderTexture from, Camera cam, Vector3 at, int w, int h)
        {
            var c = cam.WorldToViewportPoint(at);
            w = Mathf.Min(w, from.width); h = Mathf.Min(h, from.height);
            int x = Mathf.Clamp(Mathf.RoundToInt(c.x * from.width - w * 0.5f), 0, from.width - w);
            int y = Mathf.Clamp(Mathf.RoundToInt(c.y * from.height - h * 0.5f), 0, from.height - h);
            var small = RenderTexture.GetTemporary(w, h, 0, from.format);
            Graphics.Blit(from, small, new Vector2(w / (float)from.width, h / (float)from.height), new Vector2(x / (float)from.width, y / (float)from.height));
            var prev = RenderTexture.active;
            RenderTexture.active = small;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(small);
            var png = tex.EncodeToPNG();
            Destroy(tex);
            return png;
        }
    }
}
