using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.Town
{
    /// <summary>
    /// TONY'S CEILING LIGHTS (12-30, seen in PC151's pictures: at 11 PM the shop was as good as black). The room kept the
    /// hour's own ambient and had no lamp of its own; by day that is a bright room, at night it is a hundredth of it.
    ///
    /// The shop's model has its ceiling panels as pieces of their own ("Light", "Light.001" ...: two over the booths, two
    /// before the counter, one in the kitchen). Panels that hang together share one lamp of the lamp table
    /// (StreetLights, kind Point: every wall, prop and person is lit by it like by any other), so three lamps in all.
    /// At DUSK and NIGHT only, and only while the eye is inside the room: from the street the table's places belong to
    /// the cars; what the street sees of the open shop is ShopWindow's. LAB row "tonyslights", live. By day nothing here
    /// is on, and the picture is the one it was.
    /// </summary>
    public sealed class ShopLamps : MonoBehaviour
    {
        /// <summary>LAB row "tonyslights". Off: the dark room of before.</summary>
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_TONYSLIGHTS") != "0";

        /// <summary>A shop's fluorescent tubes of the nineties: white, a little yellow.</summary>
        public static Color Tube = new Color(1.00f, 0.95f, 0.82f);
        public static float Intensity = 0.42f;
        /// <summary>The pool's reach; how far under the panel the lamp stands (a Point lamp gives nothing within 0.9 m of
        /// itself, and the ceiling is to get its light as well); how near panels share a lamp; how long they take.</summary>
        const float Radius = 8.5f, Drop = 1.25f, Together = 2.6f, Seconds = 0.35f;
        /// <summary>_PSXNight: night 1, dusk 0.75, dawn 0.5, sunset 0.3.</summary>
        const float FromNight = 0.7f;
        static readonly int NightId = Shader.PropertyToID("_PSXNight"), EmissionId = Shader.PropertyToID("_Emission");

        readonly List<Renderer> panels = new List<Renderer>();
        readonly List<Vector3> at = new List<Vector3>();
        readonly List<int> lamps = new List<int>();
        MaterialPropertyBlock glow;
        Bounds room;
        ShopWindow window;
        float level, shown = -1f;

        /// <summary>The room behind the glass, wall to wall, and its floor.</summary>
        public Bounds Room => room;
        public float Floor { get; private set; }
        public bool IsPanel(Renderer r) => panels.Contains(r);

        /// <summary>Panels found, lamps they share, and how far they are up, 0 to 1 (the picture tool).</summary>
        public int Panels => panels.Count;
        public int Lamps => at.Count;
        public float Level => level;

        void Start()
        {
            var shop = GameObject.Find("Pizzeria");
            if (shop != null)
                foreach (var r in shop.GetComponentsInChildren<MeshRenderer>())
                    if (r.name == "Light" || r.name.StartsWith("Light.")) panels.Add(r);
            if (panels.Count == 0) { enabled = false; return; }
            room = panels[0].bounds; Floor = room.min.y - 3.55f;   // (the panels hang 3.58 m over the shop's floor)
            var sum = new List<Vector4>();
            foreach (var r in panels)
            {
                room.Encapsulate(r.bounds);
                Vector3 c = r.bounds.center;
                int k = sum.FindIndex(s => ((Vector3)s / s.w - c).sqrMagnitude < Together * Together);
                if (k < 0) sum.Add(new Vector4(c.x, c.y, c.z, 1f)); else sum[k] += new Vector4(c.x, c.y, c.z, 1f);
            }
            foreach (var s in sum) at.Add((Vector3)s / s.w + Vector3.down * Drop);
            // the room itself, measured on the model: the panels keep 0.95 m from the side walls and 2.7 m from the front
            // and the back one (the shop's shelter box is the whole building with the unit next door and the awning)
            bool deep = room.size.z > room.size.x;
            room.Expand(new Vector3(deep ? 1.9f : 5.4f, 0f, deep ? 5.4f : 1.9f));
            room.Encapsulate(new Vector3(room.center.x, room.max.y - 3.9f, room.center.z));
            glow = new MaterialPropertyBlock();
            window = ShopWindow.Begin(this, shop);
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            bool dark = Shader.GetGlobalFloat(NightId) >= FromNight;
            bool want = On && dark && cam != null && room.Contains(cam.transform.position);
            level = Mathf.MoveTowards(level, want ? 1f : 0f, Time.unscaledDeltaTime / Seconds);
            window.Tick(dark, level);
            float up = window.Open ? 1f : level;
            if (shown != up)
            {
                shown = up;
                glow.SetFloat(EmissionId, up);
                foreach (var r in panels) if (r != null) r.SetPropertyBlock(up > 0f ? glow : null);
            }
            if (level <= 0f && lamps.Count == 0) return;
            for (int i = 0; i < at.Count; i++)
            {
                if (lamps.Count <= i) lamps.Add(StreetLights.Add(this, at[i], Radius, Tube, 0f, StreetLights.Kind.Point));
                StreetLights.Set(lamps[i], at[i], Intensity * level, level > 0f);
            }
            if (level <= 0f) Out();
        }

        void Out()
        {
            foreach (int h in lamps) StreetLights.Remove(h);
            lamps.Clear();
        }

        void OnDisable() { level = 0f; Out(); }
    }
}
