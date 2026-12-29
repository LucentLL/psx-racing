using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE BODY'S FINISH ON ITS PANELS (147b; the exe: hood, door and door glass mirrored the sky beside a dull body). How a
    /// car's paint looks is a set of numbers on the body's RENDERER, not on its material: its shine (PaintGloss), its lamps
    /// (CarLights), its scrapes and broken glass (DamageLook), its snow, the air over it, its raised arches, the cockpit's
    /// cut. Most are written once and again only when they change, on the renderers there are at that moment, and a panel is
    /// made later. A panel is a piece of the body on the same sheet, and its mesh lies in the body mesh's own frame, so every
    /// one of those numbers is true for it as it stands: it takes them all from the body, every frame it is drawn. Its own
    /// are only whether ITS mesh is a bent one (CrashBody) and the air, which blows past a door that stands open.
    /// </summary>
    public partial class CarParts
    {
        /// <summary>Off for the pictures' "before" and the test's cross-check, never in the game.</summary>
        public static bool BodysLook = true;

        static MaterialPropertyBlock bodyBlock, panelBlock;
        static readonly int DentOnId = Shader.PropertyToID("_PSXDentOn"), DentRubId = Shader.PropertyToID("_PSXDentRub"),
            CabinOwnId = Shader.PropertyToID("_PSXCabinOwn"), RunningId = Shader.PropertyToID("_RunningLights"), BrakeId = Shader.PropertyToID("_Brake"),
            HeadId = Shader.PropertyToID("_HeadLights"), OwnLampId = Shader.PropertyToID("_PSXOwnLampCol");

        void TakeLook()
        {
            if (!BodysLook || bodyR == null || CarPartsStandIn.IsStandIn(pdef)) return;
            if (bodyBlock == null) { bodyBlock = new MaterialPropertyBlock(); panelBlock = new MaterialPropertyBlock(); }
            bool has = bodyR.HasPropertyBlock();
            if (has) bodyR.GetPropertyBlock(bodyBlock); else bodyBlock.Clear();
            Vector4 air = bodyBlock.GetVector(PaintGloss.CarWindId);
            Vector3 airW = bodyR.transform.TransformDirection(air);
            bool cut = bodyBlock.GetFloat(CabinOwnId) > 0.5f;
            uint layers = bodyR.renderingLayerMask;      // (the speed blur's mark for a car)
            foreach (var p in parts)
            {
                if (p.cover != null)
                {
                    if (p.cover.renderingLayerMask != layers) p.cover.renderingLayerMask = layers;
                    if (cut) CabinClip.Mark(p.cover);
                }
                if (p.r == null) continue;
                if (p.r.renderingLayerMask != layers) p.r.renderingLayerMask = layers;
                float dent = 0f; Vector4 rub = Vector4.zero;
                if (p.r.HasPropertyBlock())
                {
                    p.r.GetPropertyBlock(panelBlock);
                    dent = panelBlock.GetFloat(DentOnId); rub = panelBlock.GetVector(DentRubId);
                    if (!has && dent < 0.5f) { p.r.SetPropertyBlock(null); continue; }
                }
                else if (!has) continue;
                bodyBlock.SetFloat(DentOnId, dent);
                bodyBlock.SetVector(DentRubId, rub);
                if (air != Vector4.zero)
                {
                    Vector3 a = p.part.InverseTransformDirection(airW);
                    bodyBlock.SetVector(PaintGloss.CarWindId, new Vector4(a.x, a.y, a.z, air.w));
                }
                p.r.SetPropertyBlock(bodyBlock);
            }
        }

        /// <summary>CarLights has written this frame's lamps, shine, air and snow on this body: its panels have them in the same frame.</summary>
        public static void LookOf(Renderer body)
        {
            for (int i = 0; i < live.Count; i++) if (live[i] != null && !live[i].disposed && live[i].bodyR == body) live[i].TakeLook();
        }

        /// <summary>A panel that flew off keeps its paint, its scrapes and its snow; it is no longer wired to the car, nor in its wind,
        /// nor cut away for the driver's eye.</summary>
        static void CutLoose(CrashDebris d)
        {
            if (d == null || !d.TryGetComponent(out Renderer r) || !r.HasPropertyBlock()) return;
            if (panelBlock == null) panelBlock = new MaterialPropertyBlock();
            r.GetPropertyBlock(panelBlock);
            foreach (int id in new[] { RunningId, BrakeId, HeadId, CabinOwnId }) panelBlock.SetFloat(id, 0f);
            foreach (int id in new[] { OwnLampId, PaintGloss.CarWindId, PaintGloss.CarRunId }) panelBlock.SetVector(id, Vector4.zero);
            r.SetPropertyBlock(panelBlock);
        }
    }
}
