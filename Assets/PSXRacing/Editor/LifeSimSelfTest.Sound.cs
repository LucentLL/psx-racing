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
                    foreach (var n in new[] { "scr_scrub", "scr_slide", "scr_lock", "scr_spin" }) Check(PackSounds.One(n) != null, n + " is there");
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
            TestSoundTable();
            TestPavedGround();
        }

        /// <summary>SOUND MIX 2 (12-25): what the owner heard wrong in PC141, as rules on the table, the tyres and the gutted cabin.</summary>
        static void TestSoundTable()
        {
            Line("SOUND MIX 2: camera x sound (SoundTable), the tyre's voice by its slip (Screech)");
            float L(SoundTable.Src s, SoundTable.Place p, int w = 0) => SoundTable.Level(s, p, w);
            const SoundTable.Place seat = SoundTable.Place.Cockpit, close = SoundTable.Place.Close;
            bool pipe = true, lever = true, outside = true;
            for (var p = SoundTable.Place.Cockpit; p < SoundTable.Place.COUNT; p++)
            {
                pipe &= L(SoundTable.Src.Exhaust, p) <= L(SoundTable.Src.Exhaust, close);
                lever &= p == seat || L(SoundTable.Src.Lever, p) <= L(SoundTable.Src.Lever, seat) - 10f;
                for (var s = SoundTable.Src.Engine; s < SoundTable.Src.COUNT; s++) outside &= p == seat || L(s, p) == L(s, p, 4) && SoundTable.CutOff(s, p, 4) == SoundTable.Open;
            }
            Check(pipe && L(SoundTable.Src.Exhaust, SoundTable.Place.Hood) < L(SoundTable.Src.Exhaust, SoundTable.Place.Chase) - 6f, "the exhaust is loudest right behind the car, never from the hood");
            Check(lever, "the handbrake's lever is a sound of the seat");
            Check(L(SoundTable.Src.Screech, seat) < L(SoundTable.Src.Screech, close), "...and the slide it causes is louder outside");
            // (the owner's first remark: the screech without the brake. The lift is the corner's alone)
            bool up = true, only = true;
            for (var p = SoundTable.Place.Cockpit; p < SoundTable.Place.World; p++)
            {
                up &= SoundTable.CornerUp(p, 1f, 0f) >= 1f && SoundTable.CornerUp(p, 0.5f, 0f) < SoundTable.CornerUp(p, 1f, 0f);
                only &= SoundTable.CornerUp(p, 0f, 0f) == 0f && SoundTable.CornerUp(p, 1f, 1f) == 0f;
            }
            Check(up && SoundTable.CornerUp(SoundTable.Place.World, 1f, 0f) == 0f, "in a corner the tires come up from every camera on the car");
            Check(only, "...not straight ahead, and not while the handbrake is pulled");
            Check(L(SoundTable.Src.Screech, seat) + SoundTable.CornerUp(seat, 1f, 0f) < L(SoundTable.Src.Screech, close) + SoundTable.CornerUp(close, 1f, 0f)
                  && L(SoundTable.Src.Screech, SoundTable.Place.Chase) + SoundTable.CornerUp(SoundTable.Place.Chase, 1f, 0f) < L(SoundTable.Src.Screech, close) + SoundTable.CornerUp(close, 1f, 0f), "...and they stay loudest right behind the car");
            Check(outside, "a gutted interior changes nothing outside the car");
            Check(L(SoundTable.Src.Roll, seat, 1) >= L(SoundTable.Src.Roll, seat) + 3f && L(SoundTable.Src.Roll, seat, 2) == L(SoundTable.Src.Roll, seat, 1)
                  && L(SoundTable.Src.Wind, seat, 3) > L(SoundTable.Src.Wind, seat, 2) && L(SoundTable.Src.Roll, seat, 4) > L(SoundTable.Src.Roll, seat, 3), "stripping it is the big step, wheels none, glass the wind, panels all of it");
            Check(SoundTable.Under(-10f, -20f, 1f, 0) <= -28f && SoundTable.Under(-10f, -20f, 1f, 4) <= -28f && SoundTable.Under(-10f, -20f, 0f, 0) > SoundTable.Under(-10f, -20f, 1f, 0), "foot down: road and ground at least 8 dB under the engine; off it they come forward");
            bool known = true; string which = "";
            foreach (var s in CarCatalog.All) { var f = EngineVoiceLibrary.Resolve(s); if (f != EngineVoiceLibrary.DefaultFamily && SoundTable.TakesAre(f, false) == SoundTable.TakesAre("~", false)) { known = false; which = f; } }
            Check(known, "every engine's loudness is known", which);

            Screech.Tyre T(float use, float along = 0f, float across = 0f, bool spins = false, bool hard = true, float wet = 0f) => new Screech.Tyre { use = use, along = along, across = across, load = 1f, wet = wet, hard = hard, spins = spins };
            float Of(Screech.Tyre t, float v = 25f, float turn = 1f) => Screech.Axle(t, t, v, turn, Screech.OnsetStreet).Sum;
            Check(Of(T(0.5f)) == 0f, "cruising the tyres are silent");
            Check(Of(T(0.8f)) > 0f && Of(T(0.8f)) < Of(T(0.95f)) && Of(T(0.95f)) < Of(T(1f, 0f, 2f)) && Of(T(1f, 0f, 2f)) < Of(T(1f, 0f, 7f)), "a corner: soft near the limit, louder at it, louder yet as it slides");
            Check(Of(T(1f, 12f, 4f, false, false)) == 0f, "silent on grass and earth");
            Check(Of(T(1f, 0f, 5f, false, true, 1f)) < 0.4f * Of(T(1f, 0f, 5f)), "far quieter in the wet");
            Check(TireAudio.OnsetBySlip(TireAudio.OnsetStreet) == Screech.OnsetStreet && TireAudio.OnsetBySlip(TireAudio.OnsetSlick) == Screech.OnsetSlick
                  && Screech.Axle(T(0.78f), T(0.78f), 25f, 1f, Screech.OnsetSlick).Sum == 0f && Screech.Axle(T(0.9f), T(0.9f), 25f, 1f, Screech.OnsetSlick).Sum > 0f, "a slick begins later than a street tyre, and it does begin");
            var lk = Screech.Axle(T(1f, 15f), T(1f, 15f), 18f, 0f, 0.7f); var sp = Screech.Axle(T(1f, 9f, 0f, true), T(1f, 9f, 0f, true), 3f, 0f, 0.7f);
            Check(lk.lockUp > 0.1f && lk.spin == 0f && lk.slide == 0f && sp.spin > 0.1f && sp.lockUp == 0f, "a locked wheel, a spinning one and a slide are three sounds");
            Check(Mathf.Abs(Screech.Axle(T(1f, 0f, 3f), default, 25f, 1f, 0.7f).side + 1f) < 0.01f, "the tyre that slides is where it is heard");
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
            Check(EngineAudio.PriorityOf(false) > 1 && EngineAudio.PriorityOf(false) < 100 && EngineAudio.PriorityOf(true) == 128, "when voices are short: the music, the player's engine, then the rest", EngineAudio.PriorityOf(false) + " / " + EngineAudio.PriorityOf(true));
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
