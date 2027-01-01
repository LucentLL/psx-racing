using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// WHOSE ARMS THEY ARE (owner, 2026-12-31, PC152 slide 2: "the current rigged arms need to be modifiable to match each character's skin and outfit"). The hands stay
    /// these, with their posed fingers; they take the color of the person's own hands, and as far as his sleeves reach they are not drawn: there it is his own body's arm
    /// (People/CockpitBody.cs), hung between his shoulder and this wrist.
    /// </summary>
    public sealed partial class CockpitArms
    {
        Material worn; readonly Vector3?[] sewn = new Vector3?[2]; float cutAt = -1f;
        static readonly int TintId = Shader.PropertyToID("_AtlasTint");
        /// <summary>The bare arm's mean color in hands_skin.png (linear): what a person's own is measured against.</summary>
        public static readonly Vector3 SkinMean = new Vector3(0.351f, 0.186f, 0.097f);

        /// <summary>The arm from the wrist to its elbow, and from there to its upper end, meters.</summary>
        public float ForeLen => (data.elbow - data.right.wrist).magnitude;
        public float UpperLen => (data.shoulderEnd - data.elbow).magnitude;

        /// <summary><paramref name="color"/> (linear) for the skin; drawn from the fingers to <paramref name="cut"/> meters behind the wrist and no farther.</summary>
        public void Dress(Vector3 color, float cut)
        {
            var skin = CockpitModel.Mat("skin"); if (skin == null) return; if (worn == null) worn = new Material(skin) { name = "Cockpit_skin_person", hideFlags = HideFlags.HideAndDontSave }; CarDots.CabinMark(worn);
            worn.SetVector(TintId, new Vector4(color.x / SkinMean.x, color.y / SkinMean.y, color.z / SkinMean.z, 1f)); foreach (var a in arms) a.mr.sharedMaterial = worn; Cut(cut);
        }

        /// <summary>The arms as they were, nobody's.</summary>
        public void Undress()
        {
            var skin = CockpitModel.Mat("skin"); foreach (var a in arms) if (a != null && a.mr != null && skin != null) a.mr.sharedMaterial = skin; Cut(99f); sewn[0] = sewn[1] = null; if (worn != null) Object.DestroyImmediate(worn); worn = null;
        }

        void Cut(float cut)
        {
            if (Mathf.Abs(cut - cutAt) < 1e-4f) return; cutAt = cut;
            foreach (var a in arms)
            {
                if (a == null || a.mesh == null) continue; float z = a.geo.wrist.z - cut; var t = a.geo.tris; var keep = new List<int>(t.Length); for (int i = 0; i < t.Length; i += 3) if (a.geo.pos[t[i]].z > z || a.geo.pos[t[i + 1]].z > z || a.geo.pos[t[i + 2]].z > z) { keep.Add(t[i]); keep.Add(t[i + 1]); keep.Add(t[i + 2]); }
                a.mesh.SetTriangles(keep, 0, false);
            }
        }

        /// <summary>The elbow and the wrist as they are now, in the model's frame (0 the model's left arm).</summary>
        public void Joints(int i, out Vector3 elbow, out Vector3 wrist)
        {
            var a = arms[i]; wrist = a.pos + a.rot * a.geo.wrist; elbow = Shoulders && a.chained ? wrist + a.foreRot * (ElbowL(a.hand.left) - a.geo.wrist) : a.forePos + a.foreRot * ElbowL(a.hand.left);
        }

        /// <summary>The upper arm points to his own shoulder (null: to the one the chain was solved with).</summary>
        public void SewTo(int i, Vector3? shoulder) => sewn[i] = shoulder;
    }
}
