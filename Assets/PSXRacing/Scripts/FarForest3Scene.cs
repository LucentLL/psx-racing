using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// FAR FOREST 3's parts in one stage scene (lure-far3 fix 12-07, review D9: the row OFF must cost nothing after a
    /// stage rebuild). Made by PSXRacingBuilder.FarForest3 and SAVED OFF: the treeline's renderers disabled, and no
    /// material carrying a crown sheet. Only while the LAB row "farforest3" is on does this turn the treeline's
    /// renderers on and bind each dressed material's sheet (FarForest3.Push / PushDress call it).
    /// Row OFF: the treeline is neither culled nor drawn, and no far-forest-3 texture is bound to any draw. (The five
    /// sheets this holds are loaded with the scene: about 3.4 MB of memory a stage, never bound while OFF.)
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class FarForest3Scene : MonoBehaviour
    {
        /// <summary>The treeline's renderers (FarForest3Treeline).</summary>
        public Renderer[] lines;
        /// <summary>The treeline's one material (its sheet and mean set per dress here).</summary>
        public Material lineMat;
        /// <summary>The far land's dressed materials, and the dress each one is.</summary>
        public Material[] mats;
        public int[] matDress;
        /// <summary>The crown sheets and their means, per dress (Winter, Spring, Summer, Fall, Snow).</summary>
        public Texture2D[] sheets;
        public Vector4[] means;

        static readonly int CrownsId = Shader.PropertyToID("_FF3Crowns");
        static readonly int MeanId = Shader.PropertyToID("_FF3Mean");
        static readonly List<FarForest3Scene> live = new List<FarForest3Scene>();

        /// <summary>Every loaded scene's parts to the row's state.</summary>
        public static void ApplyAll(bool on, int dress)
        {
            for (int i = live.Count - 1; i >= 0; i--)
            {
                if (live[i] == null) { live.RemoveAt(i); continue; }
                live[i].Apply(on, dress);
            }
        }

        void OnEnable()
        {
            if (!live.Contains(this)) live.Add(this);
            Apply(FarForest3.On, SeasonDress.AppliedDress);
        }

        void OnDisable()
        {
            live.Remove(this);
        }

        Texture2D Sheet(int d) => sheets != null && d >= 0 && d < sheets.Length ? sheets[d] : null;

        public void Apply(bool on, int dress)
        {
            if (lines != null)
                foreach (var r in lines)
                {
                    if (r == null) continue;
                    if (r.enabled != on) r.enabled = on;
                    r.forceRenderingOff = !on;
                }
            if (mats != null)
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null) continue;
                    int d = matDress != null && i < matDress.Length ? matDress[i] : (int)Season.Fall;
                    var want = on ? Sheet(d) : null;
                    if (m.GetTexture(CrownsId) != want) m.SetTexture(CrownsId, want);
                }
            if (lineMat != null)
            {
                int d = Mathf.Clamp(dress < 0 ? (int)Season.Fall : dress, 0, Seasons.DressCount - 1);
                var want = on ? Sheet(d) : null;
                if (lineMat.GetTexture(CrownsId) != want) lineMat.SetTexture(CrownsId, want);
                if (on && means != null && d < means.Length) lineMat.SetVector(MeanId, means[d]);
            }
        }
    }
}
