using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ALL FOUR WHEELS OF A TRAFFIC CAR ON THE ROAD AT EVERY DISTANCE, AND NO DROP AS HE COMES NEAR (2026-12-25, traffic4; the owner:
    /// "I keep seeing traffic cars driving on two wheels, then the drop on four wheels as I approach").
    ///
    /// TrafficStance on real colliders: twelve roads (<see cref="TrafficStanceDrive"/>), the player from 290 m and more to alongside at 100 mph,
    /// through both distances where the car's rays are cast less often (120 and 260 m) and the one where its far level takes over (80 m).
    /// Fails on a wheel more than 2 cm off the road, near level or far, and on more than one degree of roll or pitch in one step.
    /// The body as it stood before 12-25 fails it: a street's climb ending in a junction, the lean at the far level's swap, a ramp over the lane,
    /// the inner wheels over the pavement's edge in a turn (15 cm up, the car on two wheels).
    /// </summary>
    public static partial class LifeSimSelfTest
    {
        const float StanceGapM = 0.02f, StanceSnapDeg = 1f;

        /// <summary>Only this: a few seconds, no scene. Writes PSXRacing_selftest_trafficstance.txt.</summary>
        public static void RunTrafficStance()
        {
            log = new System.Text.StringBuilder(); failures = 0;
            Guard(nameof(TestTrafficStance), TestTrafficStance);
            Line(failures == 0 ? "TRAFFIC STANCE SELF-TEST OK" : "TRAFFIC STANCE SELF-TEST FAILED (" + failures + ")");
            System.IO.File.WriteAllText(System.IO.Path.Combine(Application.dataPath, "../PSXRacing_selftest_trafficstance.txt"), log.ToString());
        }

        static void TestTrafficStance()
        {
            Line("TRAFFIC: four wheels on the road at every distance");
            foreach (TrafficStanceDrive.Road k in System.Enum.GetValues(typeof(TrafficStanceDrive.Road)))
            {
                var drive = new TrafficStanceDrive(k) { up = 1000f };
                GameObject road = StanceRoad(drive, false), ramp = k == TrafficStanceDrive.Road.RampOver ? StanceRoad(drive, true) : k == TrafficStanceDrive.Road.CornerCut || k == TrafficStanceDrive.Road.Ledge ? StanceRoad(drive, false, true) : null, car = null;
                Mesh tyre = null;
                try
                {
                    Physics.SyncTransforms();
                    const float r = 0.33f, swap = 80f;
                    Transform shell = StanceShell(r, swap, out tyre); car = shell.gameObject;
                    var stance = TrafficStance.For(shell);
                    Check(stance != null, "a shell with four wheels has a stance"); if (stance == null) return;
                    float mps = k == TrafficStanceDrive.Road.GradeBreak || k == TrafficStanceDrive.Road.Slant || k == TrafficStanceDrive.Road.CornerCut || k == TrafficStanceDrive.Road.Ledge || k == TrafficStanceDrive.Road.Turnabout ? 13f : k == TrafficStanceDrive.Road.Bank ? 17f : 27f;
                    var o = drive.Drive(stance, shell, r, mps, 44.7f, 2.5f, d => d > swap);
                    string what = TrafficStanceDrive.Names[(int)k];
                    Check(o.steps > 200 && o.gap < StanceGapM, what + ": every wheel within 2 cm of the road", o.ToString());
                    Check(o.pitch < StanceSnapDeg && o.roll < StanceSnapDeg && o.rollSwap < StanceSnapDeg, what + ": no turn of more than a degree in one step",
                          o.pitch.ToString("0.00") + " / " + o.roll.ToString("0.00") + " / " + o.rollSwap.ToString("0.00"));
                }
                finally
                {
                    TrafficStance.FreeEye();
                    foreach (var g in new[] { road, ramp })
                        if (g != null) { var m = g.GetComponent<MeshCollider>().sharedMesh; Object.DestroyImmediate(g); Object.DestroyImmediate(m); }
                    if (car != null) Object.DestroyImmediate(car);
                    if (tyre != null) Object.DestroyImmediate(tyre);
                }
            }
        }

        static GameObject StanceRoad(TrafficStanceDrive d, bool ramp, bool grass = false)
        {
            var g = new GameObject("StanceRoad") { hideFlags = HideFlags.HideAndDontSave, layer = grass ? 0 : 8 };
            g.AddComponent<MeshCollider>().sharedMesh = d.Ground(ramp, grass);
            return g;
        }

        /// <summary>A shell as CarShell and TrafficModels.Dress leave one: body, four wheels, a far level that takes over at <paramref name="swapM"/>.</summary>
        static Transform StanceShell(float r, float swapM, out Mesh tyre)
        {
            var s = new GameObject("StanceShell") { hideFlags = HideFlags.HideAndDontSave }.transform;
            tyre = new Mesh { name = "StanceTyre" };
            tyre.vertices = new[] { new Vector3(-0.1f, -r, -r), new Vector3(0.1f, r, -r), new Vector3(0f, 0f, r) };
            tyre.triangles = new[] { 0, 1, 2 }; tyre.RecalculateBounds();
            new GameObject("Body").transform.SetParent(s, false);
            new GameObject("Far").transform.SetParent(s, false);
            for (int i = 0; i < 4; i++)
            {
                var w = new GameObject("Wheel" + i); w.transform.SetParent(s, false);
                w.transform.localPosition = new Vector3(i % 2 == 0 ? -0.76f : 0.76f, r, i < 2 ? 1.4f : -1.4f);
                w.AddComponent<MeshFilter>().sharedMesh = tyre;
            }
            var lod = s.gameObject.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(0.5f, new Renderer[0]), new LOD(0.0004f, new Renderer[0]) });
            lod.size = 5f;
            var l = lod.GetLODs(); l[0].screenRelativeTransitionHeight = Mathf.Clamp(5f * QualitySettings.lodBias / (2f * swapM * Mathf.Tan(30f * Mathf.Deg2Rad)), 0.02f, 0.6f);
            lod.SetLODs(l);
            return s;
        }
    }
}
