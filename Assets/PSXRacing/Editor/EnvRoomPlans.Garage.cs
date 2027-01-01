using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE GARAGE'S THINGS (garage153): the tool chest with the drawer that opens, the gas can, the pile of parts, and what is only there
    /// for who bought it (impact wrench and compressor, shop lamp, borescope, two-post lift). Each stays a thing of its own in the finished
    /// room (Plan.Thing) for the MY CARS page. The chest, the can, the cartons, the compressor and the lift's posts come from the owner's
    /// car-shop pack (tools/garage-props.ps1), the car parts from the game's own running gear and engine.
    /// </summary>
    public static partial class EnvRoomBuilder
    {
        const string Gear = "Assets/PSXRacing/Resources/RunningGearHD/";

        static Bounds Reach(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>(); var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>Puts a piece down with the middle of its foot on <paramref name="at"/>, wherever its own zero is.</summary>
        static GameObject SetDown(GameObject go, Vector3 at)
        {
            var b = Reach(go); go.transform.position += at - new Vector3(b.center.x, b.min.y, b.center.z);
            return go;
        }

        /// <summary>... lying on its broadest side.</summary>
        static GameObject Flat(GameObject go, Vector3 at, float yaw)
        {
            var was = go.transform.rotation; var best = was; float low = float.MaxValue;
            foreach (var e in new[] { Vector3.zero, new Vector3(90f, 0f, 0f), new Vector3(0f, 0f, 90f) })
            {
                go.transform.rotation = Quaternion.Euler(e) * was;
                float h = Reach(go).size.y; if (h < low - 1e-4f) { low = h; best = go.transform.rotation; }
            }
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * best;
            return SetDown(go, at);
        }

        static GameObject Shop(Plan p, string piece, float yaw = 0f, float s = 1f) => p.Put("CarShop/" + piece, 0f, 0f, 0f, yaw, s);

        /// <summary>Parts of one of the game's own cars, as they sit to each other there, as one piece.</summary>
        static GameObject Part(Plan p, string car, Vector3 turn, params string[] names)
        {
            var from = AssetDatabase.LoadAssetAtPath<GameObject>(Gear + car + ".prefab");
            if (from == null) throw new System.Exception("no running gear " + car);
            var top = new GameObject(names[0]); top.transform.SetParent(p.Into, false);
            foreach (var f in from.GetComponentsInChildren<MeshFilter>(true).Where(f => names.Contains(f.name)))
            {
                string id = car + "/" + f.name;
                if (!lit.TryGetValue(id, out var mesh) || mesh == null)
                {
                    mesh = Object.Instantiate(f.sharedMesh); mesh.name = f.sharedMesh.name;
                    Unwrapping.GenerateSecondaryUVSet(mesh); lit[id] = mesh;
                }
                var go = new GameObject(f.name); go.transform.SetParent(top.transform, false);
                go.transform.SetPositionAndRotation(f.transform.position, f.transform.rotation); go.transform.localScale = f.transform.lossyScale;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>(); r.sharedMaterials = f.GetComponent<MeshRenderer>().sharedMaterials; r.scaleInLightmap = 0.6f;
                // (a run that has drawn cars before the bake has let go of the gear's pictures: then the part came out white)
                foreach (var m in r.sharedMaterials)
                {
                    if (m.GetTexture("_MainTex") == null) AssetDatabase.ImportAsset(AssetDatabase.GetAssetPath(m), ImportAssetOptions.ForceUpdate);
                    if (m.GetTexture("_MainTex") == null) throw new System.Exception("no picture on " + m.name + ": bake in a run of its own");
                }
            }
            if (top.transform.childCount == 0) throw new System.Exception("no part " + names[0] + " in " + car);
            top.transform.rotation = Quaternion.Euler(turn);
            return top;
        }

        static void GarageThings(Plan p)
        {
            p.big.Add("Cart"); p.big.Add("CartDrawer01"); p.big.Add("Tirerack_01");
            var steel = Own("ToolSteel", null, new Color(0.50f, 0.51f, 0.52f), 0.62f); steel.SetFloat("_Metallic", 0.6f);
            var tin = Own("Tin", null, new Color(0.36f, 0.37f, 0.38f), 0.5f); var dark = Own("Frame", null, new Color(0.10f, 0.10f, 0.11f), 0.4f);
            var red = Own("JackRed", null, new Color(0.46f, 0.05f, 0.04f), 0.4f); var yellow = Own("LadderYellow", null, new Color(0.62f, 0.44f, 0.07f), 0.3f);

            // the tool chest on the left wall, its front to the car; the top drawer runs out on its own (GarageRoom.OpenDrawer)
            const float BX = -3.80f, BZ = -1.30f;
            GameObject Drawer(float y) => SetDown(Shop(p, "CartDrawer", 90f), new Vector3(BX + 0.014f, y, BZ - 0.0775f));
            p.Thing("box", () =>
            {
                SetDown(Shop(p, "Cart", 90f), new Vector3(BX, 0f, BZ));
                foreach (float y in new[] { 0.155f, 0.318f, 0.476f, 0.643f }) Drawer(y);
            });
            const float DY = 0.802f, IN = DY + 0.012f;
            Vector3 D(float along, float deep) => new Vector3(BX + 0.014f + deep, IN, BZ - 0.0775f + along);
            p.Thing("drawer", () =>
            {
                Drawer(DY);
                for (int i = 0; i < 5; i++) Light(Flat(Shop(p, "Wrench", 0f, 1.05f - 0.11f * i), D(-0.36f + i * 0.055f, 0.02f), 90f - 90f), 0.4f);
                Light(Flat(Shop(p, "Hammer"), D(0.02f, 0.05f), 8f), 0.5f);
                Light(SetDown(Shop(p, "ScrewBox", 90f), D(0.20f, 0.13f)), 0.5f);
                // the sockets on their rail
                for (int i = 0; i < 7; i++) Light(Cyl(p, "Socket", steel, D(0.12f + i * 0.036f, -0.12f), 0.010f + 0.0011f * i, 0.034f + 0.002f * i), 0.3f);
                Light(p.Box("Socket rail", dark, D(0.228f, -0.12f), new Vector3(0.05f, 0.006f, 0.27f)), 0.3f);
                // the ratchet
                Light(Cyl(p, "Ratchet", steel, D(0.13f, -0.03f), 0.008f, 0.20f, Vector3.forward), 0.3f); Light(Cyl(p, "Ratchet head", steel, D(0.115f, -0.03f), 0.018f, 0.018f), 0.3f);
            });
            p.Thing("scope", () =>
            {
                // the borescope: a handset with its little screen, the cable in a coil beside it
                var at = D(0.41f, 0.06f);
                p.Box("Scope", dark, at + Vector3.up * 0.018f, new Vector3(0.17f, 0.034f, 0.075f)); p.Box("Scope screen", Own("ScopeGlass", null, new Color(0.10f, 0.20f, 0.26f), 0.8f), at + new Vector3(0.03f, 0.036f, 0f), new Vector3(0.07f, 0.003f, 0.056f));
                foreach (float r in new[] { 0.040f, 0.052f, 0.064f }) { var ring = Disc(p, "Scope coil", dark, 0f, r, r + 0.007f, 1f); ring.transform.position = D(0.41f, -0.13f) + Vector3.up * 0.012f; }
            }, true);

            // what he puts in her tank from
            p.Thing("gas", () => SetDown(Shop(p, "JerryCan", 14f), new Vector3(3.90f, 0f, -0.55f)));

            // the parts: two cartons and what did not go into them, against the right wall
            p.Thing("parts", () =>
            {
                SetDown(Shop(p, "CardboxBase", 8f), new Vector3(3.93f, 0f, 0.78f));
                SetDown(Shop(p, "CardboxBase", -13f, 1.18f), new Vector3(3.88f, 0f, 1.30f));
                const string C = "fastback_96";
                SetDown(Part(p, C, new Vector3(0f, 34f, 0f), "Eng_Intake"), new Vector3(3.93f, 0.43f, 0.78f));
                SetDown(Part(p, C, new Vector3(0f, 72f, 0f), "Eng_ValveCover"), new Vector3(3.88f, 0.505f, 1.30f));
                SetDown(Part(p, C, new Vector3(0f, 58f, 0f), "RG_Muffler"), new Vector3(3.36f, 0f, 1.42f));
                SetDown(Part(p, C, new Vector3(0f, 0f, 90f), "RG_Hub_FL"), new Vector3(3.45f, 0f, 0.98f)); SetDown(Part(p, C, new Vector3(0f, 40f, 90f), "RG_Hub_FR"), new Vector3(3.46f, 0.085f, 0.99f));
                SetDown(Part(p, C, new Vector3(82f, 25f, 0f), "RG_StrutBody_FL", "RG_Spring_FL", "RG_StrutRod_FL"), new Vector3(3.16f, 0f, 0.72f));
                SetDown(Part(p, C, new Vector3(0f, 70f, 0f), "Eng_Alternator"), new Vector3(3.50f, 0f, 0.62f));
                SetDown(Part(p, C, new Vector3(0f, 205f, 0f), "Eng_ExhaustManifold"), new Vector3(3.06f, 0f, 1.16f));
            });

            // over the counter: only for who bought it
            p.Thing("impact", () =>
            {
                SetDown(Shop(p, "AirCompressor", 90f, 0.9f), new Vector3(1.47f, 0f, 3.50f));
                // the wrench on the chest: motor, nose, grip, trigger, the socket on it
                var at = new Vector3(BX + 0.10f, 0.985f, BZ + 0.12f); var along = Quaternion.Euler(0f, 24f, 0f) * Vector3.right; float yaw = 24f;
                Cyl(p, "Impact body", dark, at + Vector3.up * 0.042f - along * 0.09f, 0.040f, 0.13f, along); Cyl(p, "Impact nose", steel, at + Vector3.up * 0.042f + along * 0.04f, 0.030f, 0.05f, along);
                Cyl(p, "Impact socket", steel, at + Vector3.up * 0.042f + along * 0.09f, 0.017f, 0.05f, along); Cyl(p, "Impact band", red, at + Vector3.up * 0.042f - along * 0.05f, 0.0415f, 0.03f, along);
                p.Box("Impact grip", dark, at + Vector3.up * 0.022f - along * 0.06f + Quaternion.Euler(0f, 24f, 0f) * new Vector3(0f, 0f, -0.095f), new Vector3(0.045f, 0.034f, 0.15f), yaw);
            }, true);
            p.Thing("lamp", () =>
            {
                // the drop light on its hook over the chest, the cable wound up beside it
                const float X = -4.14f, Z = -1.02f;
                Cyl(p, "Lamp hook", tin, new Vector3(-4.19f, 1.80f, Z), 0.006f, 0.07f, Vector3.right);
                Cyl(p, "Lamp grip", yellow, new Vector3(X, 1.40f, Z), 0.019f, 0.15f); Cyl(p, "Lamp bulb", Own("LampWhite", null, new Color(0.88f, 0.88f, 0.86f), 0.3f), new Vector3(X, 1.55f, Z), 0.026f, 0.15f);
                for (int i = 0; i < 6; i++) { var d = Quaternion.Euler(0f, i * 60f, 0f) * Vector3.right * 0.045f; Cyl(p, "Lamp cage", tin, new Vector3(X, 1.55f, Z) + d, 0.003f, 0.20f); }
                Cyl(p, "Lamp cap", tin, new Vector3(X, 1.75f, Z), 0.047f, 0.012f); Cyl(p, "Lamp loop", tin, new Vector3(X, 1.76f, Z), 0.005f, 0.045f);
                for (int i = 0; i < 14; i++)
                {
                    float a = i / 14f * Mathf.PI * 2f, b = (i + 1) / 14f * Mathf.PI * 2f; Vector3 c = new Vector3(X, 1.55f, Z - 0.24f), u = c + new Vector3(0f, Mathf.Sin(a), Mathf.Cos(a)) * 0.13f, v = c + new Vector3(0f, Mathf.Sin(b), Mathf.Cos(b)) * 0.13f;
                    foreach (float o in new[] { 0f, 0.018f }) Cyl(p, "Lamp cable", yellow, u + Vector3.right * o, 0.007f, (v - u).magnitude, (v - u).normalized);
                }
                Cyl(p, "Cable hook", tin, new Vector3(-4.19f, 1.69f, Z - 0.24f), 0.006f, 0.08f, Vector3.right);
            }, true);
            p.Thing("lift", () =>
            {
                // (a little under the lamps' height; the arms down and apart, under both ends of the sill)
                foreach (float s in new[] { -1f, 1f })
                {
                    var post = Shop(p, "LiftBase", s < 0f ? 90f : -90f, 0.9f); post.transform.position = new Vector3(s * 1.64f, 0f, 0f);
                    // (the pack's switch box glows all over when its glow picture is not in the kit)
                    foreach (var r in post.GetComponentsInChildren<MeshRenderer>())
                        r.sharedMaterials = r.sharedMaterials.Select(m => { if (m == null || !m.IsKeywordEnabled("_EMISSION")) return m; var dull = new Material(m) { name = m.name }; dull.DisableKeyword("_EMISSION"); return dull; }).ToArray();
                    foreach (var t in post.GetComponentsInChildren<Transform>())
                    {
                        if (!t.name.StartsWith("Crane")) continue;
                        t.position += Vector3.down * 0.07f;
                        if (t.name.StartsWith("CraneLeg")) t.RotateAround(t.position, Vector3.up, t.localPosition.x < 0f ? -30f : 30f);
                    }
                    Debug.Log("[EnvRooms] lift post " + s + " reaches " + Reach(post));
                }
            }, true);
        }
    }
}
