using System.Collections.Generic;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    public static partial class CityRefSpots
    {
        /// <summary>
        /// (MEDIANS-1222) Console pictures only: the five-lane one-way roads (LANES-9) have no texture in the committed art before the scene build has painted
        /// them, and wore the four-lane one: two sets of lane lines in every picture of North Tryon's approaches. This paints them as the build will.
        /// </summary>
        public static void FiveLaneHook()
        {
            var done = new Dictionary<int, Material>();
            CityWorld.ToolMat = slot =>
            {
                if (!CityMeshes.RoadSlot((int)slot, out int p, out int s) || (p != RoadProfiles.Ow5 && p != RoadProfiles.Xw5)) return null;
                if (done.TryGetValue((int)slot, out var m)) return m;
                var kit = CityKit.Get(); int like = (int)CityMeshes.SlotOf(p == RoadProfiles.Ow5 ? 8 : 14, (CityMeshes.Surface)s); var src = kit != null && kit.slots != null && like < kit.slots.Length ? kit.slots[like] : null;
                var tex = src != null ? PSXRacingBuilder.ToolProfileTex(p, (CityMeshes.Surface)s) : null; if (tex != null) { m = new Material(src) { mainTexture = tex, name = src.name + "_5" }; }
                done[(int)slot] = m; return m;
            };
        }
    }
}
