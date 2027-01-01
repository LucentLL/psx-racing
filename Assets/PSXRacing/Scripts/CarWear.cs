using System.Collections.Generic;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing
{
    /// <summary>
    /// RUST AND PEELING CLEAR COAT (owner, 2026-12-31: "I'd like to add rust and clear coat peal like Engines &amp; Drag Wins session added to
    /// the taxi. This would be great for junkyards, inspecting old cars that have been sitting, beaters, and rat rods").
    /// What a car's save says of its paint (OwnedCar.paint, its dirt, the rows paint_fade, paint_bubble, minor_rust, panel_rust)
    /// as the numbers Shaders/PSXCarWear.cginc draws by. Nothing new is saved: where the spots lie comes from the car's id, so a car
    /// wears the same ones every day, in every view and on every tape. A worn car has a material of its own with the keyword
    /// PSX_CAR_WEAR; a sound one keeps its livery's, and the program it ran before.
    /// </summary>
    public static class CarWear
    {
        public const string Keyword = "PSX_CAR_WEAR";
        static readonly int WearId = Shader.PropertyToID("_PSXWear"), BId = Shader.PropertyToID("_PSXWearB"),
                            CId = Shader.PropertyToID("_PSXWearC"), DId = Shader.PropertyToID("_PSXWearD");

        /// <summary>How a car wears: every share 0..1; coat = the shine the clear coat keeps where it still lies.</summary>
        public struct Look
        {
            public float peel, rust, fade, dirt, coat, seed; public bool plasticBumpers;
            public bool Any => peel > 0.01f || rust > 0.01f;
        }

        /// <summary>Bodies that cannot rust: fibreglass and composite (by the catalog's id).</summary>
        static readonly string[] NoSteel = { "corvette", "lotus_", "tvr_", "viper", "ac_cars_427", "alpine_", "nsx" };   // (the NSX is aluminum)

        public static Look Of(OwnedCar car) => car == null ? default
            : Of(car.paint, car.dirt, Row(car, "paint_fade"), Row(car, "paint_bubble"), Row(car, "minor_rust"), Row(car, "panel_rust"),
                 car.specId, PlasticFrom(car.specId), Seed(car.id));

        // (HIDDEN-1222, as PaintGloss has it: rust that a look missed is not drawn beside "LOOKS FINE TO YOU")
        static bool Row(OwnedCar car, string id) => car.faults != null && car.faults.Exists(f => f != null && f.id == id && FaultView.Known(f));

        public static Look Of(float paint, float dirt, bool faded, bool bubbles, bool rusty, bool rotten, string spec, bool plastic, float seed)
        {
            var k = new Look { seed = seed, plasticBumpers = plastic, dirt = Mathf.Clamp01(dirt) };
            float worn = Mathf.InverseLerp(85f, 8f, paint);
            k.fade = Mathf.Max(Mathf.InverseLerp(95f, 10f, paint), faded ? 0.55f : 0f);
            k.peel = Mathf.Max(worn, faded ? 0.35f : 0f);
            k.rust = rotten ? 0.85f : rusty ? 0.50f : bubbles ? 0.26f : 0f;
            k.rust *= Mathf.Lerp(0.85f, 1.15f, worn);
            if (spec != null) foreach (var s in NoSteel) if (spec.Contains(s)) k.rust = 0f;
            k.coat = Mathf.Lerp(0.55f, 1f, Mathf.InverseLerp(10f, 85f, paint));
            return k;
        }

        /// <summary>The same number for the same car, always (string.GetHashCode is another one in every run).</summary>
        public static float Seed(string id)
        {
            uint h = 2166136261u; if (id != null) foreach (char c in id) h = (h ^ c) * 16777619u;
            return (h % 997u) / 41f;
        }

        /// <summary>Bumpers of painted plastic: about every car from 1975 on ("__95" at the id's end is its year).</summary>
        public static bool PlasticFrom(string spec)
        {
            if (string.IsNullOrEmpty(spec) || spec.Length < 2 || !int.TryParse(spec.Substring(spec.Length - 2), out int y)) return true;
            return y >= 75 || y < 30;
        }

        // ---- the materials ----
        static readonly Dictionary<Material, Material> made = new Dictionary<Material, Material>();

        /// <summary>The livery or mix <paramref name="clean"/>, worn. One material for each car that has wear; asked again with other numbers
        /// it is changed in place (<paramref name="into"/>, the one this car had).</summary>
        public static Material Make(Material clean, CarModelDef def, Look k, Material into = null)
        {
            if (clean == null || def == null || !k.Any) return clean;
            if (into == null) into = new Material(clean) { hideFlags = HideFlags.HideAndDontSave };
            else { into.shader = clean.shader; into.CopyPropertiesFromMaterial(clean); }
            into.name = clean.name + "_worn"; into.EnableKeyword(Keyword);
            // the axles in the body mesh's own frame (ArchFlare has the same sum), in metres as the shader's bpos
            var f = CarModelLibrary.Fit(def, (CarSpec)null); float sgn = Mathf.Abs(def.bodyYaw) < 90f ? 1f : -1f, half = def.wheelbase * 0.5f;
            into.SetVector(WearId, new Vector4(k.peel, k.rust, k.fade, k.seed));
            into.SetVector(BId, new Vector4(sgn * (half - def.bodyZOffset) * f.sz, sgn * (-half - def.bodyZOffset) * f.sz, def.wheelRadius - def.bodyYOffset, def.wheelRadius * 1.16f));
            into.SetVector(CId, new Vector4(0.20f - def.bodyYOffset, def.cowlY - def.bodyYOffset, k.dirt, k.coat));
            into.SetVector(DId, new Vector4(k.plasticBumpers ? 0.64f - def.bodyYOffset : 0f, 0f, 0f, 0f));
            return into;
        }
    }
}
