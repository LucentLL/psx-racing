using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// GROUND IN THE HEADLIGHTS (leafground-1224, LAB "groundbeam"). The night roads of PC138B were strewn with small black specks: the
    /// forest floor, the snowy verge, the gravel. A surface with a relief handed the beam its tilted normal, and the beam's facing is
    /// nearly a step, so every grain leaning a few degrees away from the lamps got no light at all. Now the surface's own face says
    /// whether the beam reaches it and the relief only shades it (PSXBeamFacing in PSXHeadlights.cginc; PSX/Lit alone asks for it:
    /// roads, ground, rock, brick, snow - not cars, glass or leaves). One global, written when the row turns, never per frame.
    /// THE LITTER'S COLOUR rides on the same row: the fall floor's copper is right by day, and the halogen lamps doubled it.
    /// THE BLACK BAND at the road's edge rides on it too: a shoulder falls away from the lamps and got none of them, however much
    /// grass stands on it (<see cref="Cover"/>).
    /// PSX_GROUNDBEAM=1 / 0; PSX_GROUNDBEAM_TUNE: tools ("1,share,at,colour"); PSX_GROUNDBEAM_COVER ("share,to"; "0,0" = no cover).
    /// </summary>
    public static class GroundBeam
    {
        static readonly int Id = Shader.PropertyToID("_PSXGroundBeam"), CoverId = Shader.PropertyToID("_PSXGroundCover");

        public static readonly bool Default = true;
        static bool on = EnvOr("PSX_GROUNDBEAM", Default);
        /// <summary>LAB "groundbeam": true = no grain of the ground is black in a beam that reaches the ground.</summary>
        public static bool On { get => on; set { on = value; Push(); } }

        /// <summary>HOW STRONG THE RELIEF IS: y the light a grain turned away from the lamp keeps (1 = flat, 0 = black), z the N.L at which it is down to that.
        /// w the share of its colour the fall's copper litter keeps in a lamp's light (1 = all, as by day).</summary>
        public static Vector4 Tune = EnvVec("PSX_GROUNDBEAM_TUNE", new Vector4(1f, 0.25f, -0.10f, 0.60f));

        /// <summary>WHAT STANDS ON THE GROUND: x the share of the beam that planted ground leaning a little away from the lamps still takes, y the N.L where it ends.</summary>
        public static Vector4 Cover = EnvVec("PSX_GROUNDBEAM_COVER", new Vector4(0.55f, -0.40f, 0f, 0f));

        static bool EnvOr(string k, bool d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v != "0"; }
        static Vector4 EnvVec(string k, Vector4 d)
        {
            var v = System.Environment.GetEnvironmentVariable(k);
            if (string.IsNullOrEmpty(v)) return d;
            var p = v.Split(',');
            for (int i = 0; i < 4 && i < p.Length; i++)
                if (float.TryParse(p[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f)) d[i] = f;
            return d;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        public static void Push()
        {
            Shader.SetGlobalVector(Id, on ? new Vector4(1f, Mathf.Clamp01(Tune.y), Mathf.Min(Tune.z, 0f), Mathf.Clamp01(Tune.w)) : Vector4.zero);
            Shader.SetGlobalVector(CoverId, on ? new Vector4(Mathf.Clamp01(Cover.x), Mathf.Min(Cover.y, -0.06f), 0f, 0f) : Vector4.zero);
        }
    }
}
