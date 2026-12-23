using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// The player's music settings (AUDIO tab): the music on or off, its volume, and the drum and bass in races.
    /// Saved like every other setting; the volume rides under MASTER.
    /// </summary>
    public static class MusicPrefs
    {
        const string VolKey = "psx.volMusic", OnKey = "psx.music", DnbKey = "psx.musicDnb";
        /// <summary>Where the slider stands until it is moved: the engines stay in front.</summary>
        public const int DefaultPercent = 60, StepPercent = 5;

        static int vol = -1, on = -1, dnb = -1;

        public static int Percent
        {
            get { if (vol < 0) vol = Mathf.Clamp(PlayerPrefs.GetInt(VolKey, DefaultPercent), 0, 100); return vol; }
            set
            {
                int v = Mathf.Clamp(Mathf.RoundToInt(value / (float)StepPercent) * StepPercent, 0, 100);
                if (Percent == v) return;
                vol = v;
                Keep(VolKey, v);
            }
        }

        public static bool On
        {
            get { if (on < 0) on = PlayerPrefs.GetInt(OnKey, 1) != 0 ? 1 : 0; return on == 1; }
            set { on = value ? 1 : 0; Keep(OnKey, on); }
        }

        /// <summary>Off: races keep the ambient level.</summary>
        public static bool DnbInRaces
        {
            get { if (dnb < 0) dnb = PlayerPrefs.GetInt(DnbKey, 1) != 0 ? 1 : 0; return dnb == 1; }
            set { dnb = value ? 1 : 0; Keep(DnbKey, dnb); }
        }

        /// <summary>A test run in the built game shares the player's own settings: nothing of it is written.</summary>
        static void Keep(string key, int v)
        {
            if (MasterOut.Muted && !Application.isEditor) return;
            PlayerPrefs.SetInt(key, v);
            PlayerPrefs.Save();
        }

        public static float Gain => Percent / 100f;

        public static void ForgetCache() { vol = on = dnb = -1; }
    }
}
