using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// LEAVES IN THE HEADLIGHTS (leafbeam-1223, LAB "leafbeam"). The owner, 12-23, after a night on Mt Mitchell, Beech Gap, Gillespie
    /// Gap and Lake Lure: "I've noticed trees and foliage seems too bright when headlights illuminate them. They look like they're
    /// radioactive." At full night a leaf wore its raw sheet under the daylight gains (a fern 0.39 of white, the lit asphalt 0.09), and
    /// every leaf took the whole beam, whichever way it faced. Now the light of headlights and street lamps - and only that - falls on
    /// a real leaf's colour, by the way the leaf faces, in the shade of its own clump. An unlit wood, dusk's sky and the day are the
    /// same picture as before. All of it is in PSX/Lit under _PSXLeafBeam (see LEAVES IN A LIGHT BY NIGHT there); this only says on,
    /// and marks the city's roadside plants, which no forest draws.
    /// PSX_LEAFBEAM=1 / 0; PSX_LEAFBEAM_TUNE, PSX_LEAFBEAM_TUNE2: tools ("a,b,c,d").
    /// </summary>
    public static class LeafBeam
    {
        static readonly int Id = Shader.PropertyToID("_PSXLeafBeam"), Id2 = Shader.PropertyToID("_PSXLeafBeam2"), FrameId = Shader.PropertyToID("_PSXCrownFrame");

        public static readonly bool Default = true;
        static bool on = EnvOr("PSX_LEAFBEAM", Default);
        /// <summary>LAB "leafbeam": true = a leaf in a beam is a leaf.</summary>
        public static bool On { get => on; set { on = value; Push(); } }

        /// <summary>y the ceiling of a green leaf's luminance (linear), z of a dry or turned one, w the share of a clump's light that does
        /// not ask how a leaf faces.</summary>
        public static Vector4 Tune = EnvVec("PSX_LEAFBEAM_TUNE", new Vector4(1f, 0.20f, 0.26f, 0.55f));
        /// <summary>x the gain under the ceiling, y the saturation kept, z the clump's own shade, w the share of the sheets' own difference that stays.</summary>
        public static Vector4 Tune2 = EnvVec("PSX_LEAFBEAM_TUNE2", new Vector4(3.2f, 0.72f, 0.6f, 0.45f));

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

        /// <summary>The city's roadside plants and tree cards (CityKit: no forest draws them, so nothing on them says what they are) get
        /// the mark PSX/Lit asks for, a crown frame; without PSX_LODFADE the shader reads it nowhere else. Written once, at the scene's dress.</summary>
        public static void City()
        {
            var kit = PSXRacing.City.CityKit.Get();
            if (kit == null) return;
            Mark(kit.understory); Mark(kit.trees);
        }
        static void Mark(Material[] mats)
        {
            if (mats == null) return;
            foreach (var m in mats) if (m != null && m.HasProperty(FrameId) && m.GetVector(FrameId).w <= 0f) m.SetVector(FrameId, new Vector4(0f, 0f, 0f, 1f));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        public static void Push()
        {
            Shader.SetGlobalVector(Id, on ? new Vector4(1f, Mathf.Max(Tune.y, 0.01f), Mathf.Max(Tune.z, 0.01f), Mathf.Clamp01(Tune.w)) : Vector4.zero);
            Shader.SetGlobalVector(Id2, Tune2);
        }
    }
}
