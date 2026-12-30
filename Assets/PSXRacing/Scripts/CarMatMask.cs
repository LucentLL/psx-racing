using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE MATERIAL MASK (paintrefl 12-05): which texel of a shell's sheet is glass, bright metal, unpainted trim or
    /// body paint - one RGBA coverage map per SHELL in the sheet's UV layout (R glass, G bright metal, B trim and
    /// tyres, A paint; all 0 = everything else), the format of the vehicle author's <c>&lt;shell&gt;_matmask_hd.png</c>
    /// (Car_Material_Mask_Request_for_Codex_2026-12-01.md).
    ///
    /// ONE run-time path: Resources/CarMatMask/&lt;shell&gt;_matmask.png, at the Classic sheet's size, linear. It is
    /// written by the editor (Editor/CarMatMaskBaker.cs): a downsized copy of a delivered HD mask when the HD stage
    /// has one for the shell, otherwise a FALLBACK derived from the shell itself (its sheets, its lamp map, the
    /// height and facing of every triangle that samples a texel). Every livery of a shell shares its layout, so
    /// the mask goes on every livery material (and the wheels') when <see cref="CarModelLibrary.Load"/> first loads
    /// the shell; copies made from those materials (damage, the cockpit's inside shell) carry it with them.
    /// A mask is shipped only where it is TRUSTED (a delivered mask, or a fallback that passed review: CarMatMaskBaker.Trusted);
    /// a shell with none keeps _CarMatMaskOn 0 and PSX/CarPaint classes it by the old rule (glass, black paint, tyres as
    /// before) with the clear coat on what that rule calls paint. Read only under the LAB row "paintrefl" (<see cref="PaintRefl"/>).
    /// </summary>
    public static class CarMatMask
    {
        public const string ResourceDir = "CarMatMask/";
        public const string Suffix = "_matmask";
        public static readonly int MaskId = Shader.PropertyToID("_CarMatMask");
        public static readonly int OnId = Shader.PropertyToID("_CarMatMaskOn");
        static readonly Dictionary<string, Texture2D> byShell = new Dictionary<string, Texture2D>();

        /// <summary>The shell's mask, or null (none baked or delivered).</summary>
        public static Texture2D For(string shell)
        {
            if (string.IsNullOrEmpty(shell)) return null;
            if (byShell.TryGetValue(shell, out var t)) return t;
            t = Resources.Load<Texture2D>(ResourceDir + shell + Suffix);
            byShell[shell] = t;
            return t;
        }

        /// <summary>(paint-1224) The finer mask a MIXED colour is drawn through (&lt;shell&gt;_paintmask.png, tools/carmodels/paintmask.py),
        /// or null. Loaded when a car first wears a mix, never for a baked livery.</summary>
        public static Texture2D PaintOnly(string shell)
        {
            if (string.IsNullOrEmpty(shell)) return null;
            if (byShell.TryGetValue(shell + "/paint", out var t)) return t;
            t = Resources.Load<Texture2D>(ResourceDir + shell + "_paintmask");
            byShell[shell + "/paint"] = t;
            return t;
        }

        /// <summary>Put the shell's mask on its liveries and wheel material (or mark them as having none).</summary>
        public static void Apply(CarModelDef def)
        {
            if (def == null) return;
            var t = For(def.key);
            // (damage-1229) A shell whose mask was not trusted (coupe_88) still has the finer paint mask: it goes on as "lamps only" (0.4: every
            // rule asks for more than 0.5, except the scuffs', which ran over the amber and the clear parts of its tail lamps)
            var lamps = t == null ? PaintOnly(def.key) : null;
            if (def.skinMaterials != null) foreach (var m in def.skinMaterials) Set(m, t != null ? t : lamps, t != null ? 1f : LampsOnly);
            // A wheel material on a sheet of its own (textures/wheel.png: jdm_pickup, and since cars-1206 the
            // R34 and AE86 stock wheels) has UVs in THAT sheet: the body's mask means nothing there, so none.
            bool ownSheet = def.wheelMaterial != null && def.wheelMaterial.mainTexture != null && def.wheelMaterial.mainTexture.name == "wheel";
            Set(def.wheelMaterial, ownSheet ? null : t);
        }

        /// <summary>TOOLS: forget the loaded masks (after a bake).</summary>
        public static void Forget() => byShell.Clear();

        const float LampsOnly = 0.4f;

        public static void Set(Material m, Texture2D t, float on = 1f)
        {
            if (m == null || !m.HasProperty(MaskId)) return;
#if UNITY_EDITOR
            // a material ASSET must not keep a runtime assignment (TextureTier's rule)
            if (UnityEditor.EditorUtility.IsPersistent(m))
            {
                bool wasDirty = UnityEditor.EditorUtility.IsDirty(m);
                m.SetTexture(MaskId, t);
                m.SetFloat(OnId, t != null ? on : 0f);
                if (!wasDirty) UnityEditor.EditorUtility.ClearDirty(m);
                return;
            }
#endif
            m.SetTexture(MaskId, t);
            m.SetFloat(OnId, t != null ? on : 0f);
        }
    }
}
