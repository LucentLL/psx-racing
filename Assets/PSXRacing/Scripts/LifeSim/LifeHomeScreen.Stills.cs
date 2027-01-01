using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>Large pictures on a page: the still that lies beside a recording (RaceStill), and a car out of the showroom's light (CarViewer.Portrait).</summary>
    public partial class LifeHomeScreen
    {
        readonly Dictionary<string, Texture2D> raceStills = new Dictionary<string, Texture2D>();
        readonly Dictionary<string, RenderTexture> portraits = new Dictionary<string, RenderTexture>();

        /// <summary>The still of a recording, or null.</summary>
        Texture2D StillOf(Tapes.Header h)
        {
            string f = h != null ? RaceStill.FileOf(h.path) : "";
            if (f.Length == 0) return null;
            if (raceStills.TryGetValue(f, out var have) && have != null) return have;
            if (!File.Exists(f)) return null;
            try
            {
                var t = new Texture2D(2, 2, TextureFormat.RGB24, true) { name = "RaceStill", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
                if (!t.LoadImage(File.ReadAllBytes(f), true)) { KillTex(t); return null; }
                return raceStills[f] = t;
            }
            catch (System.Exception e) { Debug.LogWarning("[Stills] " + e.Message); return null; }
        }

        static void KillTex(Object t) { if (t == null) return; if (Application.isPlaying) Destroy(t); else DestroyImmediate(t); }

        void StillsAway()
        {
            foreach (var t in raceStills.Values) KillTex(t);
            raceStills.Clear();
            foreach (var t in portraits.Values) PhotoKill(t);
            portraits.Clear();
        }

        /// <summary>A picture that fills its box; what is too wide or too tall of it is cut off evenly.</summary>
        static RawImage FillPicture(Transform on, Texture tex, float left, float top, float w, float h)
        {
            var img = PsPicture(on, "Still", tex, left, top, w, h, Color.white, false);
            FillShow(img, tex, left, top, w, h);
            return img;
        }

        static void FillShow(RawImage img, Texture tex, float left, float top, float w, float h)
        {
            PsShow(img, tex, left, top, w, h, Color.white, false);
            var rt = img.rectTransform;
            rt.anchoredPosition = new Vector2(left, top);
            rt.sizeDelta = new Vector2(w, h);
            if (tex == null) return;
            float box = w / Mathf.Max(1f, h), pic = tex.width / (float)Mathf.Max(1, tex.height);
            float u = pic > box ? box / pic : 1f, v = pic > box ? 1f : pic / box;
            img.uvRect = new Rect((1f - u) * 0.5f, (1f - v) * 0.5f, u, v);
        }

        /// <summary>A car as the showroom shows it, still, on a plain ground. The picture comes a frame after the page when it is not taken yet.</summary>
        void CarPortrait(Transform on, OwnedCar car, CarSpec spec, float left, float top, float w, float h, Color ground, float turned = 215f)
        {
            if (spec == null || CarModelLibrary.LoadFor(spec) == null) return;
            float k = canvas != null ? canvas.scaleFactor : 1f;
            int pw = Mathf.Clamp(Mathf.RoundToInt(w * Mathf.Max(1f, k)), 64, 1600), ph = Mathf.Clamp(Mathf.RoundToInt(h * Mathf.Max(1f, k)), 48, 1200);
            string key = (car != null ? car.id + "|" + PhotoLook(car, spec) : spec.id) + "|" + pw + "x" + ph + "|" + ColorUtility.ToHtmlStringRGB(ground) + "|" + Mathf.RoundToInt(turned);
            RenderTexture Take()
            {
                if (portraits.TryGetValue(key, out var have) && have != null && have.IsCreated()) return have;
                if (portraits.Count > 6) { foreach (var t in portraits.Values) PhotoKill(t); portraits.Clear(); }
                if (portraitViewer == null)
                {
                    var go = new GameObject("CarPortraits");
                    go.transform.SetParent(transform, false);
                    portraitViewer = go.AddComponent<CarViewer>();
                    portraitViewer.RigAt = new Vector3(900f, -2000f, 0f);
                }
                return portraits[key] = portraitViewer.Portrait(car, spec, pw, ph, ground, turned);
            }
            bool now = !Application.isPlaying || portraits.TryGetValue(key, out var there) && there != null && there.IsCreated();
            var img = PsPicture(on, "CarPortrait", now ? Take() : null, left, top, w, h, Color.white, false);
            if (now) return;
            var wait = img.gameObject.AddComponent<CarPhotoWait>();
            wait.take = () => { if (img != null) PsShow(img, Take(), left, top, w, h, Color.white, false); };
        }
        CarViewer portraitViewer;
    }
}
