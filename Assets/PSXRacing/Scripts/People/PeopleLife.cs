using System.Collections.Generic;
using PSXRacing.OnFoot;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PSXRacing.People
{
    /// <summary>
    /// PEOPLE AT THE STRIP, TONY'S AND THE MEETS (owner, 2026-12-30: "Yes, add them to the drag strip, car meets and Tony's"). This object looks
    /// at what scene is loaded and puts the people there; the places' own files do not know it. One switch for all (LAB row "people").
    /// Where they stand and who they are: PeopleTown.cs, PeopleStrip.cs, PeopleCast.cs.
    /// </summary>
    public sealed partial class PeopleLife : MonoBehaviour
    {
        /// <summary>The LAB row. Live: off takes them away, on puts them back.</summary>
        public static bool On { get; set; } = System.Environment.GetEnvironmentVariable("PSX_PEOPLE") is string v ? v == "1" : PlatformProfile.PC;
        /// <summary>The LAB row "peoplelook": round bodies lit round, calmer colors, sheen on leather, skin and shoes. Live.</summary>
        public static bool Look { get => look; set { if (look == value) return; look = value; foreach (var p in Person.All) if (p.like != null) p.Dress(); } }
        static bool look = System.Environment.GetEnvironmentVariable("PSX_PEOPLELOOK") is string v ? v == "1" : PlatformProfile.PC;
        /// <summary>The LAB row "peoplelight" (owner, 2026-12-31, PC152 slide 14: "Characters are too bright, especially when driving inside cars"): a cabin's light on who sits in
        /// a car, and people outside as dark as the ground and the cars beside them. Live.</summary>
        public static bool Light { get => light; set { light = value; Lit(); foreach (var m in outside) if (m != null) m.SetColor("_Color", Paint()); } }
        static bool light = System.Environment.GetEnvironmentVariable("PSX_PEOPLELIGHT") is string v ? v == "1" : PlatformProfile.PC;
        /// <summary>The LAB row "peoplemove" (the same slide: "Their animations are very stiff and low frame rate"): every frame, along curves, with steps, breath and looks of their own.</summary>
        public static bool Smooth { get; set; } = System.Environment.GetEnvironmentVariable("PSX_PEOPLEMOVE") is string v ? v == "1" : PlatformProfile.PC;
        static readonly int CabinOldId = Shader.PropertyToID("_PSXCabinOld"); static readonly HashSet<Material> outside = new HashSet<Material>();
        /// <summary>A wall that stands upright beside them, a door, a fender, gets this share of the light an upright face of theirs got (PSX/CarPaint: SIDE_AMBIENT x PAINT_AMBIENT, and a little of the sun).</summary>
        public const float OutsideKeep = 0.70f;
        static Color Paint() { float k = light ? Mathf.LinearToGammaSpace(OutsideKeep) : 1f; return new Color(k, k, k, 1f); }
        internal static void Lit() => Shader.SetGlobalFloat(CabinOldId, light ? 0f : 1f);
        /// <summary>Past this many meters nobody moves (a shoulder's sway is under a pixel there).</summary>
        public const float MoveM = 70f;

        static PeopleLife me;
        GameObject root;
        bool stood;
        SceneHandle seenScene; int wait;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (me != null) return;
            var go = new GameObject("People") { hideFlags = HideFlags.DontSave }; DontDestroyOnLoad(go); me = go.AddComponent<PeopleLife>(); Lit();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Fresh() { me = null; Person.All.Clear(); cloths.Clear(); shades.Clear(); outside.Clear(); }

        void OnDestroy() { if (me == this) me = null; }

        void Update()
        {
            var s = SceneManager.GetActiveScene().handle;
            if (s != seenScene) { seenScene = s; stood = false; wait = 1; greeters = null; if (root != null) Destroy(root); root = null; StripForget(); RaceForget(); Forget(); }
            if (!On) { if (stood) Send(); RaceForget(); return; }
            // (one frame after the scene: its own first frame parks the cars they stand by)
            if (!stood && wait-- <= 0) { stood = true; if (PeopleKit.Ready) Stand(); }
            if (root != null) StripTick();   // (the strip's city comes and goes under him: PeopleStrip.cs)
            MeetTick(); RaceTick();          // (cheers at the meet after a race won; starter, finish line, camera people: RacePeople.cs)
        }

        /// <summary>Everybody goes, and may come back (the switch, a block of the day that passed).</summary>
        void Send() { if (root != null) Destroy(root); root = null; stood = false; wait = 0; RaceForget(); }
        public static void Again() { if (me != null) me.Send(); }

        void Stand()
        {
            root = new GameObject("People here");
            var town = FindFirstObjectByType<Town.TownWorld>(); if (town != null) StandInTown(town);
        }

        void LateUpdate()
        {
            Person.PosedLast = 0;
            if (Person.All.Count == 0) return;
            var cam = Camera.main; if (cam == null) return;
            Vector3 eye = cam.transform.position; Vector3? walker = ForecourtMode.OnFoot && FirstPersonWalk.Current != null ? eye : (Vector3?)null;
            Darken(); var sun = ToSun(); if ((sun - sunSeen).sqrMagnitude > 1e-6f) { sunSeen = sun; foreach (var p in Person.All) p.Sunward(sun); }
            float now = Time.time, dt = Time.deltaTime, lens = Smooth ? Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / 0.55f : 1f;   // (a long lens brings them near)
            for (int i = 0; i < Person.All.Count; i++) { var p = Person.All[i]; p.Tick(now, dt, (p.transform.position - eye).magnitude * lens, walker); }
        }

        // ---- what they are drawn with ----------------------------------------------------------------------------------------------------
        static readonly Dictionary<(int, Material, bool), Material> cloths = new Dictionary<(int, Material, bool), Material>();
        static readonly Dictionary<Material, Material> shades = new Dictionary<Material, Material>();

        static void Forget()
        {
            foreach (var m in cloths.Values) if (m != null) Destroy(m); cloths.Clear(); outside.Clear();
            foreach (var m in shades.Values) if (m != null) Destroy(m); shades.Clear();
            PeopleKit.Clear();
        }

        /// <summary>One figure and what it was drawn with (NEW GAME's page holds one at a time).</summary>
        internal static void Drop(int id)
        {
            var gone = new List<(int, Material, bool)>(); foreach (var c in cloths) if (c.Key.Item1 == id) gone.Add(c.Key);
            foreach (var k in gone) { var m = cloths[k]; if (m != null) { if (Application.isPlaying) Destroy(m); else DestroyImmediate(m); } cloths.Remove(k); }
            PeopleKit.Free(id);
        }

        /// <summary>A figure's material: a copy of one the place itself is drawn with, so it takes the same light, lamps, fog and grade.</summary>
        internal static Material Cloth(PeopleKit.Figure f, Material like, bool onStage = false)
        {
            if (f == null || like == null) return null;
            bool nu = (Look || onStage) && f.HasLook; if (cloths.TryGetValue((f.id, like, nu), out var m) && m != null) return m;
            m = new Material(like) { name = "Person " + f.id, hideFlags = HideFlags.DontSave };
            m.DisableKeyword("PSX_HD"); m.SetFloat("_MainTexRaw", 0f); m.SetFloat("_Affine", 0f); m.SetFloat("_Cutoff", 0f); m.SetFloat("_Emission", 0f);
            m.mainTexture = nu ? f.color : f.Sheet; m.mainTextureScale = Vector2.one; m.mainTextureOffset = Vector2.zero; m.SetColor("_Color", onStage ? Color.white : Paint()); if (!onStage) outside.Add(m);
            if (nu)
            {
                m.SetTexture("_HDNormal", f.relief); m.SetTexture("_HDRough", f.rough); m.SetTexture("_HDAO", f.shade); m.EnableKeyword("PSX_HD");
            }
            cloths[(f.id, like, nu)] = m; return m;
        }

        /// <summary>
        /// How dark it is under a sole. The cars' mask gives up a good half of itself while the sun's own shadows are drawn (SunShadows.Cars.cs), indoors
        /// too; under a shoe there is no light at any hour, so what the shader will take off is put on first.
        /// </summary>
        public const float SoleDark = 0.62f;
        static void Darken()
        {
            float k = SoleDark / Mathf.Max(0.25f, 1f - SunShadows.BlobDayFade * SunShadows.Strength);
            foreach (var m in shades.Values) if (m != null && Mathf.Abs(m.GetFloat(StrengthId) - k) > 0.01f) m.SetFloat(StrengthId, k);
        }
        static readonly int StrengthId = Shader.PropertyToID("_Strength"), LightDirId = Shader.PropertyToID("_PSXLightDir");
        static Vector3 sunSeen;
        /// <summary>The way to the sun (or the moon) that everything is lit by.</summary>
        internal static Vector3 ToSun() { Vector3 d = Shader.GetGlobalVector(LightDirId); return d.sqrMagnitude > 0.01f ? d.normalized : Vector3.up; }

        /// <summary>The soft dark spot under a pair of shoes: the cars' own contact shade, round.</summary>
        public static Material Shade()
        {
            Material like = null;
            foreach (var b in FindObjectsByType<CarBody>(FindObjectsInactive.Include, FindObjectsSortMode.None)) { var r = b.blobShadow != null ? b.blobShadow.GetComponent<MeshRenderer>() : null; if (r != null && r.sharedMaterial != null) { like = r.sharedMaterial; break; } }
            if (like == null) return null;
            if (shades.TryGetValue(like, out var m) && m != null) return m;
            m = new Material(like) { name = "Person shade", hideFlags = HideFlags.DontSave }; m.SetFloat("_Ground", 1f); m.SetFloat("_ContactOff", 1f);
            shades[like] = m; return m;
        }
    }
}
