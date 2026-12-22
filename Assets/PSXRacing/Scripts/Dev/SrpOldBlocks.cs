using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// TOOLS ONLY (srpbatch-1221): the property block every city renderer carried before the SRP batcher round, put back
    /// (true) and taken away (false) on whatever stands now, so one run can time OLD against NEW at one place:
    /// a perf tour's pv=new=set:SrpBatching.On:1,snap;old=set:SrpOldBlocks.On:1,snap. The block says what the bits say.
    /// </summary>
    public static class SrpOldBlocks
    {
        static readonly List<Renderer> held = new List<Renderer>();
        static bool on;
        public static bool On
        {
            get => on;
            set
            {
                if (on == value) return;
                on = value;
                if (!on)
                {
                    foreach (var r in held) if (r != null) r.SetPropertyBlock(null);
                    held.Clear();
                    return;
                }
                var b = new MaterialPropertyBlock();
                foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include))
                {
                    uint bits = RendererBits.Get(r) & RendererBits.FadeMask;
                    if (bits == 0u || r.HasPropertyBlock()) continue;
                    b.Clear();
                    b.SetFloat(City.CityTileFade.ModeId, bits);
                    r.SetPropertyBlock(b);
                    held.Add(r);
                }
                Debug.Log("[SrpOldBlocks] a property block back on " + held.Count + " renderers");
            }
        }
    }
}
