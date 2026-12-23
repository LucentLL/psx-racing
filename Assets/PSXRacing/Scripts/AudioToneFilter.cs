using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// OLD: <see cref="AudioToneChain"/>'s stages as a filter written in C#. Its first call ties the sound card's
    /// mixer thread to the game's memory clean-ups for the rest of the session (the note there), so it is a component
    /// of its own that is never switched on under NEW. Never called on Web.
    /// </summary>
    public sealed class AudioToneFilter : MonoBehaviour
    {
        internal AudioToneChain chain;

        // (added to a live object: without this it would run once before it can be switched off)
        void Awake() { if (AudioToneChain.Native) enabled = false; }

        void OnAudioFilterRead(float[] data, int channels)
        {
            var c = chain;
            if (c is null || !c.ready) return;
            var L = c.chainL; var R = c.chainR;
            float drive = c.drive, trim = c.outputTrim;
            int stages = L.Length;

            for (int n = 0; n < data.Length; n += channels)
            {
                float l = data[n];
                for (int s = 0; s < stages; s++) l = L[s].Process(l);
                l = (float)System.Math.Tanh(l * drive) * trim;
                data[n] = l;

                if (channels > 1)
                {
                    float r = data[n + 1];
                    for (int s = 0; s < stages; s++) r = R[s].Process(r);
                    r = (float)System.Math.Tanh(r * drive) * trim;
                    data[n + 1] = r;

                    // Any further channels just mirror the right, rather than
                    // being left unprocessed and sounding detached.
                    for (int c2 = 2; c2 < channels; c2++) data[n + c2] = r;
                }
            }
        }
    }
}
