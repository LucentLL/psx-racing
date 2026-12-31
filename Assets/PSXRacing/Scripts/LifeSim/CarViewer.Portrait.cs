using UnityEngine;

namespace PSXRacing.LifeSim
{
    public partial class CarViewer
    {
        /// <summary>
        /// A still from the showroom's stage (its light, its supersampling, the HD car) on a ground of the page's own color, at the size it is shown at. The
        /// thumbnails (<see cref="Snapshot(OwnedCar, CarSpec)"/>) are 320 x 200 and stand in blocks wherever a car is shown large. A viewer that
        /// is on a page keeps its picture: use one of its own (LifeHomeScreen's photo viewer).
        /// </summary>
        public RenderTexture Portrait(OwnedCar car, CarSpec spec, int w, int h, Color ground, float turned = 215f)
        {
            if (spec == null || studioImage != null) return null;
            EnsureRig();
            SetVisible(true);
            if (car != null) ShowOwned(car, spec); else Show(spec);
            float keepYaw = yaw;
            bool was = studio;
            studio = true;
            yaw = turned;
            ReleaseStudioTargets();
            RenderTexture Make(int x, int y, int depth, string name)
            {
                var t = new RenderTexture(x, y, depth, RenderTextureFormat.Default) { name = name, filterMode = FilterMode.Bilinear, antiAliasing = 1, wrapMode = TextureWrapMode.Clamp };
                t.Create();
                return t;
            }
            float ss = Supersample;
            var picture = Make(w, h, 0, "CarPortrait");
            studioRt = picture;
            studioSs = Make(Mathf.Min(4096, Mathf.RoundToInt(w * ss)), Mathf.Min(4096, Mathf.RoundToInt(h * ss)), 24, "CarPortraitSS");
            fixedStage = true;
            EnsureStudioRig();
            ApplyMode(true);
            cam.backgroundColor = ground;
            stageGround = true;
            RenderStudio();
            stageGround = false;
            fixedStage = false;
            studioRt = null;
            ReleaseStudioTargets();
            studio = was;
            yaw = keepYaw;
            ApplyMode(false);
            SetVisible(false);
            return picture;
        }

        /// <summary>The targets are the ones of a still, not of a panel; and the ground is the still's: no pool of light, no glow.</summary>
        bool fixedStage, stageGround;
    }
}
