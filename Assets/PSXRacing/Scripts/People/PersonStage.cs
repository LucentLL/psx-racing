using System.Collections.Generic;
using PSXRacing.LifeSim;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace PSXRacing.People
{
    /// <summary>
    /// ONE FIGURE, LARGE, on the showroom's dark stage: drawn with the game's own PSX/Lit under one key light, in the size it has on the screen and
    /// twice that before it is filtered down (as the cars on their stage, CarViewer.Studio.cs). It turns slowly on its own; a drag, the right stick and
    /// , . turn it. The rig is far below everything; the figure, his neighbors and the last few seen are in memory, and all of it goes when the page goes.
    /// </summary>
    public sealed class PersonStage : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        /// <summary>A little to one side, as somebody stands for a picture; the turn begins after a while of looking at him.</summary>
        public const float FrontDeg = 160f, TurnDegPerSec = 16f, WaitS = 2.5f;
        /// <summary>How much height the stage shows (m): tall and short people keep their size beside each other.</summary>
        const float ShownM = 2.08f, UnderM = 0.10f, WideM = 1.35f, Fov = 20f, PitchDeg = 3f, DeepM = -2300f;
        const int MaxPx = 1920;
        static readonly Color Dark = new Color(0.016f, 0.016f, 0.02f, 1f);

        /// <summary>TOOLS: the scale the page will be photographed in (the editor sets it on the canvas later); 0: the canvas'.</summary>
        public static float ToolScale;
        static int rigs; RawImage view;
        RenderTexture shown, big;
        GameObject rig;
        Transform table;
        Camera cam;
        PSXGlobals globals;
        Material like, shade, floorMat, glowMat;
        Person who;
        int id, wait, want;
        /// <summary>Who is in memory, the one seen last at the end; who is to be fetched next to him.</summary>
        readonly List<int> kept = new List<int>(); int[] beside = System.Array.Empty<int>();
        readonly List<PeopleKit.Coming> coming = new List<PeopleKit.Coming>();
        /// <summary>He, the two on either side and the last few seen.</summary>
        const int Keep = 7;
        float yaw = FrontDeg, coast, spin, startAt, closeM;
        bool held;

        public Person Who => who;
        /// <summary>Who was asked for last (he may still be on his way).</summary>
        public int Asked => want != 0 ? want : id;
        public RenderTexture Picture => shown;
        public float Yaw => yaw;

        void Awake() { view = GetComponent<RawImage>(); view.color = ground; }
        /// <summary>Another dark behind him than the showroom's, and the pale light there (a mirror in a shop). Before he is first drawn.</summary>
        public void Ground(Color behind, Color pool) { ground = behind; glow = pool; if (view != null) view.color = ground; } Color ground = Dark, glow = new Color(0.15f, 0.15f, 0.165f, 1f);

        /// <summary>
        /// This figure as soon as he is here; the one before stays until then. Once he stands, those <paramref name="next"/> to him are fetched while he is
        /// looked at, so that a step finds them loaded.
        /// </summary>
        public void Ask(int figure, params int[] next) { if (figure == Wear.Id) { Dress(); return; } want = figure; beside = next; if (id == figure && who != null) want = 0; }

        /// <summary>THE PAGE OF THE PERSON HE MAKES: Wear.Draft was changed. He is put there anew as soon as its pieces are here, turned as he was;
        /// until then the one before stays.</summary>
        public void Dress() { if (!wearing) { wearing = true; Wear.Users++; } dress = true; want = 0; beside = System.Array.Empty<int>(); }
        bool dress, wearing, taken = true; public bool Dressing => dress;
        /// <summary>The head from near (hair, face, a hat), or the whole figure: a soft move of the eye.</summary>
        public void Near(bool head) => nearWant = head ? 1f : 0f;
        float near, nearWant;
        /// <summary>He fills the stage from his soles to his hat, whatever his size (the page where he is made; the group BODY shows sizes as they are): 0 to 1.</summary>
        public void Fill(bool all) { fillWant = all ? 1f : 0f; if (who == null) fill = fillWant; } float fill, fillWant;
        /// <summary>He turns back to the viewer the short way (another piece, another group, SHUFFLE); <paramref name="always"/> false: not if the player has
        /// turned him himself since the last time (somebody who looks at a ponytail or a bag from behind goes on looking at it).</summary>
        public void Front(bool always) { if (!always && his) return; his = false; home = true; coast = spin = 0f; } bool his, home;
        public bool Homing => home;
        /// <summary>The head alone, standing still (a card's picture).</summary>
        public void Portrait() { portrait = true; near = nearWant = 1f; } bool portrait;

        /// <summary>One frame of the fetching.</summary>
        void Fetch()
        {
            // (a slider that moves asks anew every frame: his skin is there one frame after he is, so between two of him one picture is taken)
            if (dress && (id != Wear.Id || taken) && Wear.Come())
            {
                dress = false; bool first = id != Wear.Id || who == null; float at = yaw, c = coast, s = spin, from = startAt;
                if ((first || who.fig.mesh != who.Skin.sharedMesh) && Show(Wear.Id) && !first) { yaw = at; coast = c; spin = s; startAt = from; taken = false; }
            }
            // (one that was asked for is always finished, also when the player has gone on: he may come back)
            for (int i = 0; i < coming.Count; i++) if (coming[i].Step(coming[i].id == want)) { int k = coming[i].id; coming.RemoveAt(i); Held(k); break; }   // (one set of meshes a frame)
            if (want != 0) { if (PeopleKit.Has(want)) { int k = want; want = 0; Show(k); } else Bring(want); return; }
            if (coming.Count == 0) foreach (int b in beside) if (!PeopleKit.Has(b)) { Bring(b); return; }
        }
        void Bring(int figure) { foreach (var c in coming) if (c.id == figure) return; coming.Add(new PeopleKit.Coming(figure)); }

        /// <summary>He stands, and those beside him are loaded.</summary>
        public bool Settled { get { if (want != 0 || coming.Count > 0) return false; foreach (int b in beside) if (!PeopleKit.Has(b)) return false; return true; } }

        /// <summary>He is the one used last; whoever is too many goes.</summary>
        void Held(int figure)
        {
            kept.Remove(figure); kept.Add(figure);
            for (int i = 0; kept.Count > Keep && i < kept.Count;) { int k = kept[i]; if (k == id || k == want || k == figure || System.Array.IndexOf(beside, k) >= 0) { i++; continue; } kept.RemoveAt(i); PeopleLife.Drop(k); }
        }

        /// <summary>This figure now, facing the viewer. False: the kit has none of that number.</summary>
        public bool Show(int figure)
        {
            if (view == null) Awake();   // (the editor's pictures: no lifecycle there)
            want = 0;
            var f = PeopleKit.Load(figure); if (f == null) return false;
            Rig(); if (like == null) return false;
            if (who != null) Kill(who.gameObject);
            who = Person.Put(table, f, PeopleKit.Stand, table.position, table.rotation, like, shade, 1, "player", casts: false); if (who == null) return false;
            // (his skin is worked out after this frame's LateUpdate: until then the last picture stays)
            who.Skin.updateWhenOffscreen = true; who.Skin.forceMatrixRecalculationPerRender = true;
            id = figure; Held(figure); wait = 1; yaw = FrontDeg; coast = spin = 0f; startAt = Time.unscaledTime + WaitS;
            return true;
        }

        /// <summary>TOOLS: the head alone, this much height of it (m) and turned so; 0: the whole figure again.</summary>
        public void Head(float shownM, float yawDeg) { closeM = shownM; yaw = yawDeg; coast = spin = 0f; startAt = shownM > 0f ? float.MaxValue : Time.unscaledTime + WaitS; }

        void OnEnable() { if (rig != null) { rig.SetActive(true); wait = 1; startAt = Time.unscaledTime + WaitS; } }
        void OnDisable() { held = false; if (rig != null) rig.SetActive(false); }

        void OnDestroy()
        {
            if (rig != null) Kill(rig);
            foreach (var c in coming) c.Leave(); coming.Clear(); foreach (int k in kept) PeopleLife.Drop(k); kept.Clear(); if (wearing && --Wear.Users == 0) Wear.Close();
            foreach (var m in new[] { like, shade, floorMat, glowMat }) if (m != null) Kill(m);
            Targets(0, 0);
        }

        static void Kill(Object o) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }

        void LateUpdate()
        {
            Fetch(); if (who == null) return;
            Turn(Time.unscaledTime, Mathf.Clamp(Time.unscaledDeltaTime, 0f, 0.1f)); who.Move(Time.unscaledTime);
            if (wait > 0) { wait--; return; }
            Draw();
        }

        // ---- the turn --------------------------------------------------------------------------------------------------------------------
        void Turn(float now, float dt)
        {
            if (portrait) return;
            float stick = CarViewer.TurnInput(); if (stick != 0f) { yaw -= stick * 200f * dt; his = true; Rest(now); } if (held || stick != 0f) home = false;
            if (home) { float d = Mathf.DeltaAngle(yaw, FrontDeg); yaw += d * (1f - Mathf.Exp(-10f * dt)); startAt = now + WaitS; if (Mathf.Abs(d) < 0.5f) home = false; }
            if (!held && coast != 0f) { yaw += coast * dt; coast *= Mathf.Exp(-5f * dt); if (Mathf.Abs(coast) < 1f) coast = 0f; }
            spin = Mathf.MoveTowards(spin, !held && now >= startAt ? TurnDegPerSec : 0f, TurnDegPerSec * dt); yaw += spin * dt;
        }

        void Rest(float now) { startAt = now + WaitS; spin = 0f; }
        public void OnBeginDrag(PointerEventData e) { if (portrait) return; held = true; his = true; coast = 0f; Rest(Time.unscaledTime); }
        public void OnDrag(PointerEventData e)
        {
            // (the stage's width is about one turn, on any screen)
            float d = -e.delta.x * 300f / Mathf.Max(400f, shown != null ? shown.width : 800f); yaw += d;
            coast = Mathf.Lerp(coast, d / Mathf.Clamp(Time.unscaledDeltaTime, 1f / 240f, 0.1f), 0.4f); Rest(Time.unscaledTime);
        }
        public void OnEndDrag(PointerEventData e) { held = false; coast = Mathf.Clamp(coast * 0.35f, -180f, 180f); Rest(Time.unscaledTime); }

        // ---- the picture -----------------------------------------------------------------------------------------------------------------
        static readonly int LightDirId = Shader.PropertyToID("_PSXLightDir"), LightColorId = Shader.PropertyToID("_PSXLightColor"), AmbientId = Shader.PropertyToID("_PSXAmbient"),
            SkyAmbientId = Shader.PropertyToID("_PSXSkyAmbient"), FogColorId = Shader.PropertyToID("_PSXFogColor"), BlobFadeId = Shader.PropertyToID("_PSXBlobFade");

        /// <summary>One picture now (LateUpdate; the editor's pictures call it themselves).</summary>
        public void Draw()
        {
            if (who == null || cam == null || view == null) return;
            var r = view.rectTransform.rect; float s = ToolScale > 0f ? ToolScale : view.canvas != null ? view.canvas.rootCanvas.scaleFactor : 1f; if (r.width < 4f || r.height < 4f) return;
            float k = Mathf.Min(s, MaxPx / Mathf.Max(r.width, r.height)); Targets(Mathf.RoundToInt(r.width * k), Mathf.RoundToInt(r.height * k));

            table.localRotation = Quaternion.Euler(0f, yaw, 0f);
            float aspect = (float)shown.width / shown.height, half = Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad), high = Mathf.Max(ShownM, who.fig.top + UnderM + 0.12f), under = UnderM, breadth = WideM; fill = Mathf.MoveTowards(fill, fillWant, Mathf.Clamp(Time.unscaledDeltaTime, 0f, 0.05f) * 3.2f); if (fill > 0f) { float e = fill * fill * (3f - 2f * fill); high = Mathf.Lerp(high, who.fig.top + 0.13f, e); breadth = Mathf.Lerp(breadth, 0.95f, e); under = Mathf.Lerp(under, 0.075f, e); }
            float away = Mathf.Max(high * 0.5f / half, breadth * 0.5f / (half * aspect)); var mid = table.position + Vector3.up * (high * 0.5f - under);
            near = Mathf.MoveTowards(near, nearWant, Mathf.Clamp(Time.unscaledDeltaTime, 0f, 0.05f) * 3.2f);
            if (near > 0f) { float e = near * near * (3f - 2f * near); away = Mathf.Lerp(away, Mathf.Max(0.56f * 0.5f / half, 0.44f * 0.5f / (half * aspect)), e); mid = Vector3.Lerp(mid, table.position + Vector3.up * (who.fig.crown - 0.18f), e); }
            if (closeM > 0f) { away = Mathf.Max(0.6f, closeM * 0.5f / half); mid = table.position + Vector3.up * (who.fig.top - closeM * 0.46f); }
            cam.aspect = aspect; cam.transform.position = mid + Quaternion.Euler(PitchDeg, 0f, 0f) * new Vector3(0f, 0f, -away); cam.transform.rotation = Quaternion.LookRotation(mid - cam.transform.position, Vector3.up);

            // The stage's light for this one picture, then the menu's again.
            globals.Apply(); float blob = Shader.GetGlobalFloat(BlobFadeId);
            Shader.SetGlobalVector(LightDirId, new Vector4(-0.55f, 0.62f, -0.56f, 0f).normalized);
            Shader.SetGlobalColor(LightColorId, new Color(1.02f, 0.97f, 0.90f, 1f)); Shader.SetGlobalColor(AmbientId, new Color(0.33f, 0.33f, 0.36f, 1f));
            Shader.SetGlobalColor(SkyAmbientId, new Color(0.46f, 0.46f, 0.50f, 1f)); Shader.SetGlobalColor(FogColorId, new Color(0.035f, 0.035f, 0.04f, 1f)); Shader.SetGlobalFloat(BlobFadeId, 0f);
            var req = new RenderPipeline.StandardRequest { destination = big };
            if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
            else { cam.targetTexture = big; cam.Render(); cam.targetTexture = null; }
            Graphics.Blit(big, shown);
            Shader.SetGlobalFloat(BlobFadeId, blob); globals.Apply(); taken = true;
            if (view.texture != shown) view.texture = shown; view.color = Color.white;
        }

        void Targets(int w, int h)
        {
            if (shown != null && shown.width == w && shown.height == h) return;
            foreach (var t in new[] { shown, big }) if (t != null) { t.Release(); Kill(t); }
            shown = big = null; if (w < 1 || h < 1) return;
            float up = PlatformProfile.PC || Application.isEditor ? 2f : 1.5f;
            shown = new RenderTexture(w, h, 0, RenderTextureFormat.Default) { name = "PersonStage", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, antiAliasing = 1 };
            big = new RenderTexture(Mathf.RoundToInt(w * up), Mathf.RoundToInt(h * up), 24, RenderTextureFormat.Default) { name = "PersonStage big", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, antiAliasing = 1 };
            shown.Create(); big.Create();
        }

        void Rig()
        {
            if (rig != null) return;
            rig = new GameObject("PersonStageRig") { hideFlags = HideFlags.DontSave }; rig.transform.position = new Vector3(0f, DeepM - 12f * (rigs++ % 16), 0f);
            table = new GameObject("Table").transform; table.SetParent(rig.transform, false);
            var lit = Shader.Find("PSX/Lit"); if (lit != null) like = new Material(lit) { name = "Person stage" };
            if (CarViewer.ShadowMat != null) { shade = new Material(CarViewer.ShadowMat) { name = "Person stage shade" }; shade.SetFloat("_Ground", 1f); shade.SetFloat("_ContactOff", 1f); shade.SetFloat("_Strength", PeopleLife.SoleDark); }

            var c = new GameObject("Eye"); c.transform.SetParent(rig.transform, false); cam = c.AddComponent<Camera>(); cam.enabled = false;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = ground; cam.fieldOfView = Fov; cam.nearClipPlane = 0.3f; cam.farClipPlane = 60f;

            // (PSX/Lit takes its light from shader globals; the menu has none of its own, and a race may have left its night in them)
            var sun = new GameObject("Light"); sun.transform.SetParent(rig.transform, false); sun.transform.rotation = Quaternion.Euler(38f, 44f, 0f);
            var l = sun.AddComponent<Light>(); l.type = LightType.Directional; l.color = new Color(1f, 0.95f, 0.88f); l.intensity = 1f; l.shadows = LightShadows.None;
            globals = sun.AddComponent<PSXGlobals>(); globals.sun = l; globals.ambient = new Color(0.33f, 0.33f, 0.36f); globals.fogColor = new Color(0.035f, 0.035f, 0.04f); globals.fogNear = 400f; globals.fogFar = 800f;

            var ui = Shader.Find("UI/Default"); if (ui == null) return;
            // a pool of light on the floor, and a faint one behind him: black leather is seen against it
            floorMat = new Material(ui) { name = "Person stage floor", color = new Color(0.28f, 0.28f, 0.30f, 0.92f), renderQueue = 1000 }; Disc("Floor", floorMat, new Vector3(0f, 0.002f, 0f), Quaternion.identity, new Vector3(1.5f, 1f, 1.5f));
            glowMat = new Material(ui) { name = "Person stage glow", color = glow, renderQueue = 999 }; Disc("Glow", glowMat, new Vector3(0f, 1.05f, 2.6f), Quaternion.Euler(-90f, 0f, 0f), new Vector3(1.9f, 1f, 1.9f));
        }

        void Disc(string name, Material m, Vector3 at, Quaternion turn, Vector3 size)
        {
            var g = new GameObject(name); g.transform.SetParent(rig.transform, false); g.transform.localPosition = at; g.transform.localRotation = turn; g.transform.localScale = size;
            g.AddComponent<MeshFilter>().sharedMesh = CarViewer.DiscMesh; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        }
    }
}
