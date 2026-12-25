using System.IO;
using UnityEngine;
using UnityEngine.Audio;

namespace PSXRacing.EditorTools
{
    /// <summary>The mixer (SoundMix): it is there with every place and value the game asks for, and no sound source is
    /// made that forgets its way into it (it would play past the fader and the limiter).</summary>
    public static partial class LifeSimSelfTest
    {
        /// <summary>SOUNDS-1224: with the clips staged every car has every sound; without them nobody waits for one.</summary>
        static void TestPackSounds()
        {
            Line("SOUNDS: doors, tyres, menus from the owner's packs (PackSounds, RollAudio, UiSounds)");
            bool on = PackSounds.On;
            try
            {
                PackSounds.On = true;
                if (!PackSounds.Here)
                {
                    Line("  the clips are not staged here (tools/sound-packs.ps1): the game must do without");
                    Check(PackSounds.Of("city1", "shut") == null && PackSounds.Door(null, true) == null && !PackSounds.Live, "without the clips every sound is the old one");
                }
                else
                {
                    foreach (var c in PackSounds.Classes)
                        foreach (var p in new[] { "open", "shut", "hoodopen", "hoodshut", "trunkopen", "trunkshut", "pull", "set", "free" })
                            Check(PackSounds.Of(c, p) != null, "the " + c + " car has its " + p);
                    foreach (var n in new[] { "roll_low", "roll_high", "roll_dirt" })
                    {
                        var c = PackSounds.One(n);
                        Check(c != null && c.channels == 2 && c.length > 8f, n + " is there, long enough not to be heard turning", c != null ? c.length.ToString("0.0") + " s" : "none");
                    }
                    foreach (var n in new[] { "ui_move", "ui_click", "ui_back", "ui_no", "ui_money", "cooling" }) Check(PackSounds.One(n) != null, n + " is there");
                    foreach (var n in new[] { "thump", "stones", "wipe", "flap_open", "flap_shut" }) Check(PackSounds.Set(n).Length > 1, n + " has more than one take", PackSounds.Set(n).Length);
                    AudioClip was = null; bool twice = false;
                    for (int i = 0; i < 200; i++) { var c = PackSounds.Pick("thump"); twice |= c == was; was = c; }
                    Check(!twice, "no take plays twice running");
                    PackSounds.On = false;
                    Check(PackSounds.Door(null, true) == null, "OLD: the old door");
                }
            }
            finally { PackSounds.On = on; }
            var used = new System.Collections.Generic.HashSet<string>();
            foreach (var s in CarCatalog.All) used.Add(PackSounds.ClassOf(s));
            Check(used.Count == PackSounds.Classes.Length && used.IsSubsetOf(PackSounds.Classes), "the catalog's cars use all six classes", string.Join(" ", used));
            bool rises = true; float before = -99f;
            for (float v = 1f; v < 90f; v += 1f) { float l = RollAudio.RoadLevel(v); rises &= l >= before; before = l; }
            Check(rises && RollAudio.RoadLevel(27.8f) < -24f && RollAudio.RoadLevel(70f) <= -16f, "the road gets louder with speed and stays under the engine");
            Check(RollAudio.Fast(8f) == 0f && RollAudio.Fast(40f) == 1f, "a town is the slow loop, a highway the fast one");
            foreach (var b in new[] { "BACK", "< BACK", "\u2190 BACK TO THE MAP", "CLOSE", "RESUME", "Cancel" }) Check(UiClick.IsBack(b), "\"" + b + "\" sounds like a way back");
            foreach (var b in new[] { "START", "BUY", "BACKFIRE KIT", "NOTES", "" }) Check(!UiClick.IsBack(b), "\"" + b + "\" does not");
            TestPavedGround();
        }

        // <paved>
        /// <summary>SOUNDS-1224: on a city tile's ground a lot or a sidewalk is road to the ear, lawn and beds are not
        /// (PavedGround). A patch of cells of mixed kinds, cooked as the city cooks its tiles, with triangles of no size in
        /// front of every part (the cooking drops them: the ray must still name the mesh's own triangle), whole and with
        /// the kinds a tile may lack.</summary>
        static void TestPavedGround()
        {
            var made = new System.Collections.Generic.List<Object>();
            try
            {
                var w = new GameObject("~paved world"); made.Add(w);
                var world = w.AddComponent<City.CityWorld>();
                world.materials = new Material[(int)City.CityMeshes.Slot.COUNT];
                var kinds = new[] { City.CityMeshes.Slot.Ground, City.CityMeshes.Slot.Pavement, City.CityMeshes.Slot.Sidewalk, City.CityMeshes.Slot.MedianBed, City.CityMeshes.Slot.WalkPaver };
                foreach (var k in kinds) { var m = new Material(Shader.Find("Hidden/Internal-Colored")) { name = "~" + k }; made.Add(m); world.materials[(int)k] = m; }
                foreach (int lacks in new[] { -1, 0, 3 })
                {
                    const int N = 40; const float S = 2f;
                    var used = new System.Collections.Generic.List<City.CityMeshes.Slot>();
                    for (int k = 0; k < kinds.Length; k++) if (k != lacks) used.Add(kinds[k]);
                    var v = new System.Collections.Generic.List<Vector3>(); var parts = new System.Collections.Generic.List<int>[used.Count];
                    for (int k = 0; k < parts.Length; k++) { parts[k] = new System.Collections.Generic.List<int>(); for (int d = 0; d < 7; d++) { int z = v.Count; v.Add(new Vector3(k, 0f, d)); parts[k].AddRange(new[] { z, z, z }); } }
                    for (int x = 0; x < N; x++)
                        for (int z = 0; z < N; z++)
                        {
                            int o = v.Count; var t = parts[(x * 7 + z * 3) % used.Count];
                            v.Add(new Vector3(x * S, 0f, z * S)); v.Add(new Vector3(x * S, 0f, z * S + S)); v.Add(new Vector3(x * S + S, 0f, z * S + S)); v.Add(new Vector3(x * S + S, 0f, z * S));
                            t.AddRange(new[] { o, o + 1, o + 2, o, o + 2, o + 3 });
                        }
                    var mesh = new Mesh { name = "~paved" }; made.Add(mesh);
                    mesh.SetVertices(v); mesh.subMeshCount = parts.Length;
                    for (int k = 0; k < parts.Length; k++) mesh.SetTriangles(parts[k], k, false);
                    mesh.RecalculateBounds();
                    var g = new GameObject("~paved ground"); made.Add(g); g.transform.position = new Vector3(0f, 5000f, 0f);
                    g.AddComponent<MeshRenderer>().sharedMaterials = used.ConvertAll(k => world.materials[(int)k]).ToArray();
                    var mc = g.AddComponent<MeshCollider>(); mc.cookingOptions = City.CityMeshes.CookOptions; mc.sharedMesh = mesh;
                    Physics.SyncTransforms();
                    int asked = 0, wrong = 0, earth = 0;
                    for (int x = 0; x < N; x++)
                        for (int z = 0; z < N; z++)
                            foreach (var at in new[] { new Vector2(0.5f, 1.5f), new Vector2(1.5f, 0.5f) })
                            {
                                var k = used[(x * 7 + z * 3) % used.Count]; bool soil = k == City.CityMeshes.Slot.Ground || k == City.CityMeshes.Slot.MedianBed;
                                asked++; if (soil) earth++;
                                if (!mc.Raycast(new Ray(new Vector3(x * S + at.x, 5000.25f, z * S + at.y), Vector3.down), out var hit, 0.6f) || PavedGround.Paved(world, hit.collider, hit.triangleIndex) == soil) wrong++;
                            }
                    Check(wrong == 0, "a city tile's lots and walks are road to the ear, its lawn and beds are not" + (lacks < 0 ? "" : " (a tile without " + kinds[lacks] + ")"), asked + " asked, " + earth + " of them soil, " + wrong + " wrong");
                    Object.DestroyImmediate(mc);
                }
            }
            finally { foreach (var o in made) if (o != null) Object.DestroyImmediate(o); }
        }
        // </paved>

        static void TestSoundMix()
        {
            var mixer = Resources.Load<AudioMixer>("SoundMix");
            Check(mixer != null, "Resources/SoundMix.mixer is there");
            if (mixer == null) return;
            foreach (var n in new[] { "World", "Cars", "Air", "Music", "Tape", "Level", "Mic" })
                Check(System.Array.Exists(mixer.FindMatchingGroups(""), g => g.name == n), "the mixer has " + n);
            foreach (var v in new[] { "Cars", "Air", "Tape", "Direct", "ToTape", "Rev.Room", "Rev.RoomHF", "Rev.Decay", "Rev.DecayHF", "Rev.Refl", "Rev.ReflDelay",
                                      "Rev.Level", "Rev.Delay", "Rev.Diffusion", "Rev.Density", "Echo.Delay", "Echo.Wet", "Echo.Decay" })
                Check(mixer.GetFloat(v, out _), "the mixer lets the game set " + v);
            foreach (var f in Directory.GetFiles(Path.Combine(Application.dataPath, "PSXRacing/Scripts"), "*.cs", SearchOption.AllDirectories))
            {
                if (f.Replace('\\', '/').Contains("/Dev/")) continue;
                string s = File.ReadAllText(f);
                int made = Count(s, "AddComponent<AudioSource>("), sent = Count(s, "SoundMix.Route");
                if (made > 0) Check(sent >= made, Path.GetFileName(f) + ": every AudioSource it makes is routed (SoundMix.Route)", made + " made, " + sent + " routed");
            }
        }

        static int Count(string s, string what)
        {
            int n = 0;
            for (int i = s.IndexOf(what, System.StringComparison.Ordinal); i >= 0; i = s.IndexOf(what, i + 1, System.StringComparison.Ordinal)) n++;
            return n;
        }
    }
}
