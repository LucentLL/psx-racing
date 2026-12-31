using System.Collections.Generic;
using PSXRacing.People;
using UnityEngine;

namespace PSXRacing.Town
{
    /// <summary>
    /// TONY'S IS OPEN, seen from the street (12-30, the coordinator after ShopLamps' pictures: the lamps burn only while the
    /// eye is in the room, so from outside the shop stood as black as before). At DUSK and NIGHT the room behind the glass
    /// shows itself: its walls, floor, ceiling and things carry a part of their own colour as light (PSX/Lit _Emission, warm
    /// by _Color), so no place of the lamp table is used, from however far away. One lamp of the street's own kind hangs
    /// outside over the window: the warm patch on the sidewalk, and what else stands in it. As he comes in, ShopLamps'
    /// three lamps come up and this light goes down by the same share.
    ///
    /// The room's materials are COPIES, made once at dark and put back by day: a property block on some two hundred pieces
    /// would take every one of them out of the SRP batcher. (PeopleTown.LitOf looks for a plain material of the shop and
    /// takes the first: that is the building's street side, which is never touched here.) LAB row "tonyswindow", live.
    /// </summary>
    public sealed class ShopWindow : MonoBehaviour
    {
        /// <summary>LAB row "tonyswindow", OFF until its pictures are accepted. Off: a dark shop from the street.</summary>
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_TONYSWINDOW") == "1";

        /// <summary>The share of its own colour the room shows, and the pool under the window.</summary>
        public static float Share = 0.26f, PatchIntensity = 0.9f;
        const float PatchRadius = 6.5f, PatchHigh = 2.7f, PatchOut = 1.1f;
        /// <summary>The shell is one piece, room and street side together; these of its materials are the room's alone.</summary>
        static readonly string[] RoomOnly = { "Tiles_0", "TilesPlain", "wood_planks", "Office_Ceiling" };
        static readonly int EmissionId = Shader.PropertyToID("_Emission"), ColorId = Shader.PropertyToID("_Color");

        ShopLamps lamps;
        sealed class Piece { public Renderer r; public Material[] was, lit; }
        readonly List<Piece> pieces = new List<Piece>();
        readonly Dictionary<Material, Material> copies = new Dictionary<Material, Material>();
        MaterialPropertyBlock block;
        Vector3 patchAt;
        int patch = -1;
        bool open, hasPatch;
        float shown = -1f;
        int dressed = -1;
        Person newest;

        /// <summary>The shop's own light is up (the ceiling panels ask).</summary>
        public bool Open => open;
        /// <summary>Pieces and materials the room took (the picture tool).</summary>
        public int Pieces => pieces.Count;
        public int Copies => copies.Count;
        /// <summary>What the last change between dark and open took, once, in ms (the picture tool).</summary>
        public float SwitchMs { get; private set; }

        internal static ShopWindow Begin(ShopLamps lamps, GameObject shop)
        {
            var w = lamps.gameObject.AddComponent<ShopWindow>();
            w.lamps = lamps; w.block = new MaterialPropertyBlock();
            var room = lamps.Room; room.Expand(0.3f);
            foreach (var r in shop.GetComponentsInChildren<MeshRenderer>())
            {
                if (lamps.IsPanel(r)) continue;
                bool inside = room.Contains(r.bounds.min) && room.Contains(r.bounds.max);
                var mats = r.sharedMaterials; bool any = false;
                foreach (var m in mats) any |= Takes(m, inside);
                if (any) w.pieces.Add(new Piece { r = r, was = mats });
                if (r.name == "Glass" && !inside)
                {
                    // the shopfront's pane: the patch lies before it, on the side away from the room
                    Vector3 c = r.bounds.center, o = c - lamps.Room.center; o.y = 0f;
                    o = Mathf.Abs(o.x) > Mathf.Abs(o.z) ? new Vector3(Mathf.Sign(o.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(o.z));
                    w.patchAt = new Vector3(c.x, lamps.Floor + PatchHigh, c.z) + o * PatchOut; w.hasPatch = true;
                }
            }
            return w;
        }

        static bool Takes(Material m, bool inside)
        {
            if (m == null || m.shader == null || m.shader.name != "PSX/Lit") return false;
            if (inside) return true;
            foreach (var n in RoomOnly) if (m.name.Contains(n)) return true;
            return false;
        }

        /// <summary>Called by ShopLamps, which knows the hour and how far its own lamps are up.</summary>
        internal void Tick(bool dark, float lampsUp)
        {
            bool want = On && dark;
            if (want != open)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                open = want; if (open) Light(); else Dark();
                SwitchMs = (float)watch.Elapsed.TotalMilliseconds;
            }
            if (!open) return;
            float k = Share * (1f - lampsUp);
            if (k != shown)
            {
                shown = k; dressed = -1;
                var tint = Color.Lerp(Color.white, ShopLamps.Tube, 1f - lampsUp);
                foreach (var m in copies) { m.Value.SetFloat(EmissionId, k); m.Value.SetColor(ColorId, m.Key.GetColor(ColorId) * tint); }
                block.SetFloat(EmissionId, k); block.SetColor(ColorId, tint);
            }
            // the people in the room are not the shop's pieces: they come a frame later, and may go
            var last = Person.All.Count > 0 ? Person.All[Person.All.Count - 1] : null;
            if (dressed != Person.All.Count || newest != last) { dressed = Person.All.Count; newest = last; Dress(k > 0f ? block : null); }
        }

        void Dress(MaterialPropertyBlock with)
        {
            foreach (var p in Person.All) if (p != null && p.Skin != null && lamps.Room.Contains(p.transform.position + Vector3.up)) p.Skin.SetPropertyBlock(with);
        }

        void Light()
        {
            var room = lamps.Room; room.Expand(0.3f);
            foreach (var p in pieces)
            {
                if (p.r == null) continue;
                bool inside = room.Contains(p.r.bounds.min) && room.Contains(p.r.bounds.max);
                p.was = p.r.sharedMaterials; p.lit = (Material[])p.was.Clone();
                for (int i = 0; i < p.lit.Length; i++)
                {
                    var m = p.was[i];
                    if (!Takes(m, inside)) continue;
                    if (!copies.TryGetValue(m, out var c)) { c = new Material(m) { name = m.name + " (open)", hideFlags = HideFlags.DontSave }; copies.Add(m, c); }
                    p.lit[i] = c;
                }
                p.r.sharedMaterials = p.lit;
            }
            shown = -1f;
            if (hasPatch) patch = StreetLights.Add(this, patchAt, PatchRadius, ShopLamps.Tube, PatchIntensity, StreetLights.Kind.Street);
        }

        void Dark()
        {
            foreach (var p in pieces) if (p.r != null && p.lit != null) { p.r.sharedMaterials = p.was; p.lit = null; }
            foreach (var m in copies.Values) if (m != null) Destroy(m);
            copies.Clear();
            Dress(null);
            if (patch >= 0) { StreetLights.Remove(patch); patch = -1; }
            dressed = -1; newest = null;
        }

        void OnDisable() { if (open) { open = false; Dark(); } }
    }
}
