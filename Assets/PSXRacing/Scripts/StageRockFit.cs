using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE CUTS' ROCKS LIE IN THE ROCK (owner 12-31, slide 15, "sides of rocks sticking out from the cliff face"). The scanned pieces stood
    /// upright at the toe, turned up to 30 degrees from the face, while the cut leans back: their upper and far edges stood a metre or
    /// two in the air. Here each piece is turned to the face it stands on and set in until its rim is in the stone (Editor/StageRockFitBaker),
    /// one Resources asset a stage; no rock goes, no stage is built again. The key is the place the piece had, so a stage that is built anew
    /// keeps what still fits and leaves the rest alone. PSX_ROCKFIT=0: as they stood.
    /// </summary>
    public class StageRockFit : ScriptableObject
    {
        public const string Folder = "StageRockFit/";
        /// <summary>The piece's place and turn as the scene has it; as it lies now; its size; its lean (as MeshForest.instTilt).</summary>
        public Vector4[] was = new Vector4[0], now = new Vector4[0]; public float[] scale = new float[0]; public Vector2[] tilt = new Vector2[0];
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_ROCKFIT") != "0";
        static Vector3Int Key(Vector4 p) => new Vector3Int(Mathf.RoundToInt(p.x * 20f), Mathf.RoundToInt(p.y * 20f), Mathf.RoundToInt(p.z * 20f));

        /// <summary>Before a stage's forest reads its plants.</summary>
        public static int Apply(MeshForest f)
        {
            if (!On || f == null || f.pooled || f.inst == null || f.variants == null) return 0;
            var all = Resources.Load<StageRockFit>(Folder + f.gameObject.scene.name); if (all == null || all.was.Length == 0) return 0;
            var by = new Dictionary<Vector3Int, int>(all.was.Length); for (int i = 0; i < all.was.Length; i++) by[Key(all.was[i])] = i;
            int n = 0; Vector4[] inst = null; Vector2[] sv = null, tl = null;
            for (int i = 0; i < f.inst.Length; i++)
            {
                var v = f.variants[(int)f.instScaleVar[i].y]; if (v == null || v.lods == null || v.lods.Length == 0 || v.lods[0] == null || !(v.lods[0].name.StartsWith("cliff_", System.StringComparison.Ordinal) || v.lods[0].name.StartsWith("RB_", System.StringComparison.Ordinal))) continue;
                if (!by.TryGetValue(Key(f.inst[i]), out int k) || Mathf.Abs(Mathf.DeltaAngle(all.was[k].w, f.inst[i].w)) > 0.5f) continue;
                if (inst == null) { inst = (Vector4[])f.inst.Clone(); sv = (Vector2[])f.instScaleVar.Clone(); tl = new Vector2[inst.Length]; if (f.instTilt != null) System.Array.Copy(f.instTilt, tl, Mathf.Min(tl.Length, f.instTilt.Length)); }
                inst[i] = all.now[k]; sv[i].x = all.scale[k]; tl[i] = all.tilt[k]; n++;
            }
            if (n > 0) { f.inst = inst; f.instScaleVar = sv; f.instTilt = tl; Debug.Log($"[MeshForest] {n} rocks laid into their cuts (StageRockFit)"); }
            return n;
        }
    }
}
