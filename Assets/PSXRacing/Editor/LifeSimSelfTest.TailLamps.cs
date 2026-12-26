using PSXRacing.LifeSim;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    public static partial class LifeSimSelfTest
    {
        /// <summary>The picture tool's: these checks alone.</summary>
        public static bool RunTailLamps(out string text)
        {
            log = new System.Text.StringBuilder(); failures = 0;
            TestTailLampImage();
            Line(failures == 0 ? "TAIL LAMP SELF-TEST OK" : failures + " FAILED");
            text = log.ToString();
            return failures == 0;
        }

        /// <summary>taillamps-1225: a car's two lenses go to the paint in the same slot as its light, only with the row on, and never
        /// for a street lamp.</summary>
        static void TestTailLampImage()
        {
            Line("a car's two tail lamps in another car's paint:");
            bool was = StreetLights.TwoTailLamps;
            var owner = new GameObject("TailLampProbe") { hideFlags = HideFlags.HideAndDontSave };
            Vector3 eye = new Vector3(43000f, 500f, 43000f);
            try
            {
                var at = new[] { eye + new Vector3(-2f, 0.6f, 5f), eye + new Vector3(2f, 0.6f, 9f) };
                var wide = new[] { new Vector4(0.7f, 0f, 0f, 0.6f), new Vector4(0.8f, 0f, 0f, 2.5f) };
                for (int i = 0; i < 2; i++)
                {
                    int h = StreetLights.Add(owner, at[i], 4.5f, new Color(1f, 0.10f, 0.05f), 0.3f, StreetLights.Kind.Point);
                    StreetLights.Set(h, at[i], 0.3f, true); StreetLights.SetWide(h, wide[i]);
                }
                for (int i = 0; i < 3; i++) StreetLights.Add(owner, eye + new Vector3(8f, 8f, i * 10f), 22f, new Color(1f, 0.7f, 0.3f), 1f, StreetLights.Kind.Street);
                (int right, int wrong, int points) Read(bool on)
                {
                    StreetLights.TwoTailLamps = on; StreetLights.Push(eye, Vector3.forward);
                    var p = Shader.GetGlobalVectorArray("_PSXLampPos"); var c = Shader.GetGlobalVectorArray("_PSXLampColor"); var w = Shader.GetGlobalVectorArray("_PSXLampWide");
                    int right = 0, wrong = 0, points = 0;
                    for (int i = 0; i < w.Length; i++)
                    {
                        var want = Vector4.zero;
                        for (int k = 0; k < 2; k++) if (i < StreetLights.PushedCount && c[i].w > 0.5f && ((Vector3)p[i] - at[k]).sqrMagnitude < 1e-4f) { points++; if (on) want = wide[k]; }
                        if (w[i] == want) right++; else wrong++;
                    }
                    return (right, wrong, points);
                }
                var off = Read(false); var two = Read(true);
                Check(off.points == 2 && off.wrong == 0, "row off: the table is as it was", off);
                Check(two.points == 2 && two.wrong == 0, "row on: each tail lamp's own two lenses in its own slot, none for a street lamp or an empty slot", two);
            }
            finally { StreetLights.RemoveAll(owner); Object.DestroyImmediate(owner); StreetLights.TwoTailLamps = was; StreetLights.Push(eye, Vector3.forward); }
        }
    }
}
