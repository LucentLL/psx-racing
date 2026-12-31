using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing
{
    /// <summary>
    /// ONE PICTURE OF THE RACE, for the magazine that runs it (coordinator, 2026-12-31: "take a still from that tape"). The picture the game is drawing
    /// anyway, without the HUD for that one frame: behind the car just past the flag, and a better one when a trackside lens of the replay has the car well in
    /// frame. It is shrunk on the card, read back a few frames later and packed on another thread, so nothing waits for it, and lies beside the recording as
    /// "(recording).jpg". No picture (an older recording) = the magazine shows the car in a studio instead.
    /// </summary>
    [DefaultExecutionOrder(20000)]
    public sealed class RaceStill : MonoBehaviour
    {
        const int W = 960, H = 540;
        static RaceStill now;

        public static string FileOf(string tape) => string.IsNullOrEmpty(tape) ? "" : tape + ".jpg";

        RaceManager rm;
        string path = "";
        float best = -1f, coming = -1f, flagAt = -1f, lastAt = -99f;
        byte[] jpg;
        volatile byte[] ready;
        bool waiting;
        Camera cam;

        // what is hidden for the one frame
        int hiddenAt = -1, hudMask;
        Camera hud;
        readonly List<Canvas> off = new List<Canvas>();

        /// <summary>For the check: how often one was taken, and the longest a frame of ours took, ms.</summary>
        public static int Taken { get; private set; }
        public static float WorstMs { get; private set; }

        /// <summary>A race that can be saved, or a recording that is watched and has no picture yet.</summary>
        public static void Attach(RaceManager race, string tape = null)
        {
            if (race == null || !string.IsNullOrEmpty(tape) && File.Exists(FileOf(tape))) return;
            now = race.gameObject.AddComponent<RaceStill>();
            now.rm = race;
            now.path = tape ?? "";
            Taken = 0; WorstMs = 0f;
        }

        /// <summary>The race was saved as this file: its picture goes beside it, now or when there is one.</summary>
        public static void KeepFor(Tapes.Header h)
        {
            if (now == null || h == null || string.IsNullOrEmpty(h.path)) return;
            now.path = h.path;
            now.Write();
        }

        // ---- the file goes where its recording goes ----
        public static void Gone(string tape) { try { string f = FileOf(tape); if (f.Length > 0 && File.Exists(f)) File.Delete(f); } catch (System.Exception e) { Debug.LogWarning("[RaceStill] " + e.Message); } }
        public static void Moved(string from, string to) { Copied(from, to); Gone(from); }
        public static void Copied(string from, string to)
        {
            try { if (File.Exists(FileOf(from)) && !string.IsNullOrEmpty(to)) File.Copy(FileOf(from), FileOf(to), true); }
            catch (System.Exception e) { Debug.LogWarning("[RaceStill] " + e.Message); }
        }

        void OnDestroy() { Show(); if (now == this) now = null; }

        void Update()
        {
            if (ready != null)
            {
                jpg = ready; ready = null; waiting = false;
                best = coming;
                Write();
            }
            if (hiddenAt >= 0 && Time.frameCount > hiddenAt) { var t = System.Diagnostics.Stopwatch.StartNew(); Grab(); Show(); WorstMs = Mathf.Max(WorstMs, (float)t.Elapsed.TotalMilliseconds); }
        }

        void Write()
        {
            if (jpg == null || path.Length == 0) return;
            string to = FileOf(path); var bytes = jpg;
            Task.Run(() => { try { File.WriteAllBytes(to, bytes); } catch (System.Exception) { } });   // (no picture is no loss)
        }

        void LateUpdate()
        {
            if (rm == null || hiddenAt >= 0 || waiting || rm.State != RaceManager.RaceState.Finished && !RaceReplay.Playing) return;
            if (flagAt < 0f) flagAt = Time.unscaledTime;
            if (Time.unscaledTime < flagAt + 0.5f || Time.unscaledTime < lastAt + 2f || PauseMenu.IsOpen || RaceResults.Open) return;
            if (cam == null) { var o = FindFirstObjectByType<PSXCameraOutput>(); cam = o != null ? o.GetComponent<Camera>() : null; }
            if (cam == null || !cam.isActiveAndEnabled || cam.targetTexture == null) return;
            var rp = RaceReplay.Instance;
            bool replay = RaceReplay.Playing;
            var car = replay ? rp.Focus : rm.playerCar;
            if (car == null || replay && rm.playerCar != null && car != rm.playerCar) return;
            if (replay ? rp.Mode != RaceReplay.CamMode.Trackside && rp.Mode != RaceReplay.CamMode.Camcorder : ChaseCamera.Current != ChaseCamera.View.Chase) return;
            float s = (replay ? 2f : 1f) + Framed(cam, car.transform);
            if (s < (replay ? 2f : 0f) || s < best + 0.2f || car.speedKmh < 15f || Blocked(cam.transform.position, car)) return;
            coming = s;
            Hide();
        }

        /// <summary>How well a car stands in the picture, about -1..1.5; far under 0 = it does not.</summary>
        public static float Framed(Camera c, Transform car)
        {
            Vector3 at = car.position + Vector3.up * 0.6f, v = c.WorldToViewportPoint(at);
            if (v.z < 2f || v.x < 0.24f || v.x > 0.76f || v.y < 0.18f || v.y > 0.72f) return -9f;
            Vector3 to = (c.transform.position - at).normalized;
            float side = Mathf.Abs(Vector3.Dot(to, car.right)), front = Vector3.Dot(to, car.forward);
            float wide = (4.4f * side + 1.8f * Mathf.Abs(front)) / (2f * v.z * Mathf.Tan(c.fieldOfView * Mathf.Deg2Rad * 0.5f) * c.aspect);
            if (wide < 0.14f || wide > 0.8f) return -9f;
            return 0.8f + 0.4f * front + 0.3f * side - Mathf.Abs(wide - 0.42f) * 1.4f - Mathf.Abs(v.x - 0.5f);
        }

        static bool Blocked(Vector3 from, CarController car)
        {
            return Physics.Linecast(from, car.transform.position + Vector3.up * 0.7f, out var hit, ~0, QueryTriggerInteraction.Ignore) && hit.rigidbody != car.Body && hit.collider.GetComponentInParent<CarController>() != car;
        }

        void Hide()
        {
            hiddenAt = Time.frameCount;
            var blur = cam.GetComponent<SpeedBlur>();
            hud = blur != null ? blur.HudCamera : null;
            if (hud != null) { hudMask = hud.cullingMask; hud.cullingMask = 0; }
            off.Clear();
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude))
                if (c.enabled && c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceCamera && c.worldCamera == cam) { c.enabled = false; off.Add(c); }
        }

        void Show()
        {
            if (hiddenAt < 0) return;
            hiddenAt = -1;
            if (hud != null) hud.cullingMask = hudMask;
            hud = null;
            foreach (var c in off) if (c != null) c.enabled = true;
            off.Clear();
        }

        void Grab()
        {
            lastAt = Time.unscaledTime;
            var src = cam != null ? cam.targetTexture : null;
            if (src == null) return;
            var half = RenderTexture.GetTemporary(W * 2, H * 2, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var small = RenderTexture.GetTemporary(W, H, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            half.filterMode = FilterMode.Bilinear;
            float box = W / (float)H, pic = src.width / (float)Mathf.Max(1, src.height);
            var part = pic > box ? new Vector2(box / pic, 1f) : new Vector2(1f, pic / box);   // the middle of a wider or a taller window
            Graphics.Blit(src, half, part, (Vector2.one - part) * 0.5f);
            Graphics.Blit(half, small);
            RenderTexture.ReleaseTemporary(half);
            waiting = true;
            Taken++;
            if (SystemInfo.supportsAsyncGPUReadback)
                AsyncGPUReadback.Request(small, 0, TextureFormat.RGBA32, r =>
                {
                    RenderTexture.ReleaseTemporary(small);
                    if (r.hasError) { waiting = false; return; }
                    Pack(r.GetData<byte>().ToArray());
                });
            else
            {
                var was = RenderTexture.active; RenderTexture.active = small;
                var t = new Texture2D(W, H, TextureFormat.RGBA32, false);
                t.ReadPixels(new Rect(0, 0, W, H), 0, 0, false);
                RenderTexture.active = was; RenderTexture.ReleaseTemporary(small);
                Pack(t.GetRawTextureData());
                Destroy(t);
            }
        }

        void Pack(byte[] raw) => Task.Run(() =>
        {
            try { ready = ImageConversion.EncodeArrayToJPG(raw, UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_SRGB, W, H, 0, 88); }
            catch (System.Exception) { waiting = false; }
        });
    }
}
