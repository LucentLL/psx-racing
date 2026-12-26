using System;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using PSXRacing.Devices;
using PSXRacing.LifeSim;
using Object = UnityEngine.Object;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// A CALL OVER THE MODELLED COMPUTER, as a picture: the stage is one picture, and what stands over it - the handset, the
    /// words - is drawn on top of it as the window's own canvas, which no camera of the game sees.
    /// </summary>
    public static partial class PcModelShots
    {
        /// <summary>The computer's page is built and handed to <paramref name="steps"/> with a function that writes a picture of the window as it is then.</summary>
        internal static void ShootOver(string outDir, (string name, int w, int h) size, (string, object)[] fields, Action<LifeHomeScreen, Func<string, Texture2D>> steps)
        {
            var stage = BuildNew(size, fields, out var screen, out var rt);
            if (stage == null) { Debug.LogError("[PhoneOver] NO STAGE (the computer's prefab did not load): " + size.name); MenuKit.ScreenSizeOverride = Vector2.zero; return; }
            var all = new RenderTexture(size.w, size.h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
            var cam = new GameObject("OverCam").AddComponent<Camera>();
            cam.transform.position = new Vector3(0f, -500f, 0f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.orthographic = true;
            cam.targetTexture = all;
            cam.enabled = false;
            var back = MenuKit.Canvas(null, "StagePicture", -50);
            var raw = new GameObject("Stage", typeof(RectTransform)).AddComponent<RawImage>();
            raw.transform.SetParent(back.transform, false);
            raw.rectTransform.anchorMin = Vector2.zero; raw.rectTransform.anchorMax = Vector2.one;
            raw.rectTransform.offsetMin = raw.rectTransform.offsetMax = Vector2.zero;
            raw.texture = rt;
            raw.raycastTarget = false;
            void On(Canvas c)
            {
                if (c.renderMode != RenderMode.ScreenSpaceOverlay) return;
                c.renderMode = RenderMode.ScreenSpaceCamera;
                c.worldCamera = cam;
                c.planeDistance = 10f;
                var cs = c.GetComponent<CanvasScaler>();
                if (cs != null) { cs.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; cs.scaleFactor = size.h / MenuKit.DesignHeight; }
                Canvas.ForceUpdateCanvases();
                MenuKit.Resharpen(c);
            }
            On(back);
            Texture2D Picture(string name)
            {
                stage.Room?.Tick();   // (its own Update: the base is empty during a call)
                int phones = Object.FindObjectsByType<PhoneHandset>(FindObjectsSortMode.None).Length;
                if (phones != 1) Debug.LogError("[PhoneOver] FAIL " + name + "_" + size.name + ": " + phones + " handsets in the picture");
                foreach (var o in Object.FindObjectsByType<PhoneOver>(FindObjectsInactive.Include, FindObjectsSortMode.None)) { On(o.Canvas); o.RenderNow(); }
                Canvas.ForceUpdateCanvases();
                foreach (var v in Object.FindObjectsByType<CarViewer>(FindObjectsSortMode.None)) if (v != null && v.Studio) v.RenderNow();
                stage.RenderNow();
                cam.Render();
                var prev = RenderTexture.active;
                RenderTexture.active = all;
                var tex = new Texture2D(size.w, size.h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, size.w, size.h), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(Path.Combine(outDir, "over_" + name + "_" + size.name + ".png"), tex.EncodeToPNG());
                return tex;
            }
            stage.Frame();   // (for this window before the first step: whether the base is in sight decides where the phone rings)
            try { steps(screen, Picture); }
            finally
            {
                cam.targetTexture = null;
                raw.texture = null;
                all.Release(); Object.DestroyImmediate(all);
                Release(stage.Camera, rt);
            }
        }
    }
}
