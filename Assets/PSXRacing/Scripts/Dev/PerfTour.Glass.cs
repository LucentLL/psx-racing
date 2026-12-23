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
    ///              [&amp;cars=gt_liftback_88,gt_coupe_92][&amp;faces=2][&amp;crop=820x560][&amp;views=chase,front]"
    ///
    /// views: two of chase (from behind), turn (swung 38 degrees), side (90) and front (180: the windscreen); chase,turn if
    /// none is asked.
    /// The frames stay in memory; written are a table (_glass.txt: every shell's differences), pages of eight shells at half
    /// size (_glass_pageN.png: a row a shell in the table's order; first view cam, shared, own, second view cam, shared, own) and the six
    /// pictures whose "own" is furthest from "cam", at full size (_glass_worst.png: cam, shared, own).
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

            string[] views = (ShotLink.Query(q, "views") ?? "chase,turn").Split(',');
            if (views.Length != 2) views = new[] { "chase", "turn" };
            float Yaw(string v) => v == "turn" ? 38f : v == "side" ? 90f : v == "front" ? 180f : 0f;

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

            const int PerPage = 8;
            var page = new List<Color32[]>();       // the page's small pictures, six a shell
            var worst = new List<GlassPair>();
            var table = new System.Text.StringBuilder("own - cam: the largest difference of any pixel (0..255), the mean, the share over 8; the same for shared - cam and, the noise, cam2 - cam\nshell                view   own-cam                 shared-cam              cam2-cam\n");
            int pages = 0, rw = 0, rh = 0;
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
                    swing.yaw = Yaw(views[v]);
                    var shot = new Color32[4][];
                    for (int w = 0; w < 4; w++)
                    {
                        CarReflections.Direct = w == 1 || w == 2;
                        FaceDrawer.OwnPose = w != 1;
                        PictureClock.Settle(60f, "the glass sheet");   // (a stopped clock keeps the paint's panorama: made anew at each flip. One second was too short on a loaded machine: noon 12-23 showed old panoramas)
                        for (int i = 0; i < 16; i++) yield return null;
                        shot[w] = GlassCrop(view.blitMat != null ? screen : full, cam, car.transform.position + Vector3.up * 0.7f, cw, ch, out rw, out rh);
                    }
                    var own = GlassPair.Of(shot[2], shot[0]); var sh = GlassPair.Of(shot[1], shot[0]); var no = GlassPair.Of(shot[3], shot[0]);
                    table.AppendLine($"{key,-20} {views[v],-6} {own.Text,-23} {sh.Text,-23} {no.Text}{(Same(shot[1], shot[2]) ? "   STALE: own is the very picture of shared, not drawn anew" : "")}");
                    for (int w = 0; w < 3; w++) page.Add(GlassHalf(shot[w], rw, rh));
                    own.cam = shot[0]; own.shared = shot[1]; own.own = shot[2]; own.name = key + " " + views[v];
                    worst.Add(own);
                    worst.Sort((x, y) => y.mean.CompareTo(x.mean));
                    if (worst.Count > 6) worst.RemoveAt(6);
                }
                swing.Back();
                Time.timeScale = wasScale; VolumetricClouds.Paused = wasPaused;
                done++;
                Say("GLASS " + key + " (" + wears + ") drawn");
                if (page.Count >= PerPage * 6) { GlassWrite(id + "_glass_page" + (++pages) + ".png", page, 6, rw / 2, rh / 2); page.Clear(); }
            }
            if (page.Count > 0) GlassWrite(id + "_glass_page" + (++pages) + ".png", page, 6, rw / 2, rh / 2);
            var big = new List<Color32[]>();
            table.AppendLine("worst: ");
            foreach (var w in worst) { big.Add(w.cam); big.Add(w.shared); big.Add(w.own); table.AppendLine("   " + w.name + " " + w.Text); }
            if (big.Count > 0) GlassWrite(id + "_glass_worst.png", big, 3, rw, rh);
            Post(id + "_glass.txt", table.ToString());
            CarReflections.Direct = wasDirect; FaceDrawer.OwnPose = wasPose; ViewRatePrefs.ForceFaces = wasForce;
            Say("GLASS DONE " + id + ": " + done + " of " + keys.Count + " shells, " + ViewRatePrefs.ForceFaces + " / " + faces + " faces a frame");
            Destroy(holder);
            yield return null;
            full.Release(); screen.Release(); Destroy(full); Destroy(screen);
            FrameRatePrefs.Apply();
        }

        static bool Same(Color32[] a, Color32[] b)
        {
            for (int i = 0; i < a.Length; i++) if (a[i].r != b[i].r || a[i].g != b[i].g || a[i].b != b[i].b) return false;
            return true;
        }

        static Color32[] GlassCrop(RenderTexture from, Camera cam, Vector3 at, int w, int h, out int rw, out int rh)
        {
            var c = cam.WorldToViewportPoint(at);
            rw = w = Mathf.Min(w, from.width) & ~1; rh = h = Mathf.Min(h, from.height) & ~1;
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
            var px = tex.GetPixels32();
            Destroy(tex);
            return px;
        }

        struct GlassPair
        {
            public string name; public Color32[] cam, shared, own; public int most; public float mean, share;
            public string Text => most + " / " + mean.ToString("0.000") + " / " + share.ToString("0.00") + " %";
            public static GlassPair Of(Color32[] a, Color32[] b)
            {
                var g = new GlassPair(); double sum = 0; int over = 0;
                for (int i = 0; i < a.Length; i++)
                {
                    int d = Mathf.Max(Mathf.Abs(a[i].r - b[i].r), Mathf.Max(Mathf.Abs(a[i].g - b[i].g), Mathf.Abs(a[i].b - b[i].b)));
                    sum += d; if (d > 8) over++; if (d > g.most) g.most = d;
                }
                g.mean = (float)(sum / a.Length); g.share = 100f * over / a.Length;
                return g;
            }
        }

        static Color32[] GlassHalf(Color32[] a, int w, int h)
        {
            int hw = w / 2, hh = h / 2;
            var o = new Color32[hw * hh];
            for (int y = 0; y < hh; y++)
                for (int x = 0; x < hw; x++)
                {
                    Color32 p = a[2 * y * w + 2 * x], q = a[2 * y * w + 2 * x + 1], r = a[(2 * y + 1) * w + 2 * x], t = a[(2 * y + 1) * w + 2 * x + 1];
                    o[y * hw + x] = new Color32((byte)((p.r + q.r + r.r + t.r + 2) / 4), (byte)((p.g + q.g + r.g + t.g + 2) / 4), (byte)((p.b + q.b + r.b + t.b + 2) / 4), 255);
                }
            return o;
        }

        /// <summary>Pictures of one size in a grid, the first at the top left, as one PNG.</summary>
        void GlassWrite(string name, List<Color32[]> pics, int cols, int w, int h)
        {
            int rows = (pics.Count + cols - 1) / cols;
            var tex = new Texture2D(cols * w, rows * h, TextureFormat.RGB24, false);
            for (int i = 0; i < pics.Count; i++) tex.SetPixels32(i % cols * w, (rows - 1 - i / cols) * h, w, h, pics[i]);
            tex.Apply();
            var png = tex.EncodeToPNG();
            Destroy(tex);
            PSXPerfTour_Post(tag + "_" + name, png, png.Length);
        }
    }
}
