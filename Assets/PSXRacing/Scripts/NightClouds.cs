using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// CLOUDS BY THE MOON (light154, 2026-12-31). The soft white heaps of 12-24 were the sun's alone: at night a heap kept its first light, which reaches
    /// a few hundred metres in and dies - dark blobs with a pale outline (Blowing Rock, 1,308 to 1,400 m). Now a heap is lit through by the moon too, by
    /// this share (_PSXVolMoon, PSXVolClouds.cginc). LAB "CLOUDS AT NIGHT: SOFT", live; PSX_MOONCLOUDS=0 / 1.
    /// </summary>
    public static class NightClouds
    {
        public const string Env = "PSX_MOONCLOUDS";
        public static float Share = 0.65f;
        static bool on = true;
        public static bool On { get => on; set { on = value; Push(); } }
        static readonly int Id = Shader.PropertyToID("_PSXVolMoon");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Start() => On = System.Environment.GetEnvironmentVariable(Env) != "0";

        public static void Push() => Shader.SetGlobalFloat(Id, on ? Share : 0f);
    }
}
