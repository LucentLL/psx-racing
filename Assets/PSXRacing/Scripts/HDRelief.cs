using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// (relief 12-25, LAB "hdrelief") EVERY NORMAL MAP THE RIGHT WAY ROUND. PSX/Lit builds the frame a normal map is read in from the
    /// screen's derivatives; the meshes carry no tangents. That frame lacked the sign of the way the picture is drawn: Unity draws into a
    /// texture bottom to top, the sign is negative there, and both axes pointed backwards. On every HD surface - roads, walls, ground, bark
    /// and leaves - a bump was lit as a dent and a joint as a ridge, and a pane's rim mirrored the sky from the wrong side. The rock of the
    /// cuts has its own frame, turned the wrong way on the faces that look west and north. The switch is one global number (_PSXHDFrame) in
    /// PSX/Lit: no variant, no texture, no baked tile changes, and with it at 0 the picture is the old one to the bit.
    /// </summary>
    public static class HDRelief
    {
        /// <summary>OFF until the pictures are seen (PSX_HDRELIEF=1 = on).</summary>
        public static bool Default => false;
        const string EnvName = "PSX_HDRELIEF";
        static readonly int Id = Shader.PropertyToID("_PSXHDFrame");
        static bool on = Start();
        static bool Start() { var e = System.Environment.GetEnvironmentVariable(EnvName); return string.IsNullOrEmpty(e) ? Default : e != "0"; }

        /// <summary>The switch (the LAB row writes it).</summary>
        public static bool On
        {
            get => on;
            [UnityEngine.Scripting.Preserve]
            set { on = value; Push(); }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Push() => Shader.SetGlobalFloat(Id, on ? 1f : 0f);
    }
}
