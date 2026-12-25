using UnityEngine;

namespace PSXRacing.EditorTools
{
    public static partial class LifeSimSelfTest
    {
        /// <summary>Every pop-up car with opening parts OF ITS OWN (the Type X v20, 12-24): hood and lamps in every order, on the
        /// car the game builds. (TestCarParts does the same on a sawn stand-in.) Called there, with the row on.</summary>
        static void TestOpenPopUps()
        {
            bool wasLit = CarLights.AllOn;
            foreach (var m in CarModelLibrary.Models)
            {
                var def = CarModelLibrary.Load(m.key);
                if (def == null || def.bodyOpenUpMesh == null || !def.HasParts) continue;
                var go = new GameObject("CP_PopUp");
                try
                {
                    var shell = new GameObject("Body", typeof(MeshFilter), typeof(MeshRenderer));
                    shell.transform.SetParent(go.transform, false);
                    var car = go.AddComponent<CarBody>();
                    car.bodyRoot = shell.transform;
                    car.bodyFilter = shell.GetComponent<MeshFilter>();
                    car.bodyRenderer = shell.GetComponent<MeshRenderer>();
                    var lights = go.AddComponent<CarLights>();
                    var mf = car.bodyFilter;
                    CarLights.SetAll(false);
                    car.Apply(def, 0);
                    lights.PreviewBuild(false);
                    var seen = new System.Text.StringBuilder();
                    bool ok = true;
                    void Step(string what, Mesh want)
                    {
                        bool fits = want != null && CrashBody.Rest(mf.sharedMesh) == want;
                        ok &= fits;
                        seen.Append(what).Append(fits ? " ok; " : " WRONG (" + (mf.sharedMesh != null ? mf.sharedMesh.name : "none") + "); ");
                    }
                    Step("shut, lamps down", def.bodyMesh);
                    bool opened = CarParts.Set(mf, def, CarParts.Hood, instant: true) != null;
                    Step("hood up", def.bodyOpenMesh);
                    CarLights.SetAll(true); lights.PreviewBuild(true);
                    Step("lamps turned up under the open hood", def.bodyOpenUpMesh);
                    var lamp = lights.ProbeNow();
                    CarLights.SetAll(false); lights.PreviewBuild(false);
                    Step("lamps down again", def.bodyOpenMesh);
                    CarLights.SetAll(true); lights.PreviewBuild(true);
                    CarParts.Set(mf, def, 0, instant: true);
                    Step("hood shut over raised lamps", def.lampsUpMesh);
                    CarParts.Set(mf, def, CarParts.Hood, instant: true);
                    Step("hood up over raised lamps", def.bodyOpenUpMesh);
                    CarParts.Set(mf, def, 0, instant: true);
                    CarLights.SetAll(false); lights.PreviewBuild(false);
                    Step("shut, lamps down", def.bodyMesh);
                    Check(CarParts.Find(mf) == null, m.key + ": all shut, nothing of the parts is left on the car");
                    Check(opened && ok, m.key + ": a pop-up car with a hood of its own wears the right body at every step", seen.ToString());
                    Check(lamp.head0.z > 0.5f && lamp.tail0.z < -0.5f, m.key + ": hood up, lamps on: head lamps ahead, tail lamps behind", $"head {lamp.head0.z:0.00}, tail {lamp.tail0.z:0.00}");
                    Check(Mathf.Abs(def.bodyOpenUpMesh.bounds.size.x - def.lampsUpMesh.bounds.size.x) < 0.001f && Mathf.Abs(def.bodyOpenUpMesh.bounds.center.x - def.lampsUpMesh.bounds.center.x) < 0.001f,
                          m.key + ": the open body with raised lamps stands in the closed one's frame", $"{def.bodyOpenUpMesh.bounds} / {def.lampsUpMesh.bounds}");
                }
                finally { CarParts.ShutAllNow(); Object.DestroyImmediate(go); CarLights.SetAll(wasLit); }
            }
        }
    }
}
