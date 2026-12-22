using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// (grass-1221) THE CITY'S LAWN AT REAL SIZE. The owner, 12-21: "Grass still looks low res and extremely large
    /// (blades of grass are feet long and inches wide)". Measured: the city ground (CityGround and its winter / spring /
    /// summer dresses) wore grass_7_city through the ENHANCED tier, 512 px over the ground's 24 m UV unit: 21 texels a
    /// metre, one texel 4.7 cm, point-filtered - every "blade" in it was a stroke 5 cm wide and 25-50 cm long.
    ///
    /// NEW (built by PSXRacingBuilder.CityLawnHD when the owner's Grass Flowers pack is staged, PC only): the pack's
    /// photographed lawn Grass01_BigUV (4096 px) at a <see cref="RepeatNote"/> repeat - about 1,000 texels a metre,
    /// blades 4-5 mm wide and 6-10 cm long - with the same sheet at a second, unrelated repeat laid over it in broad
    /// world-space patches (PSX/Lit's PSX_GROUNDBLEND, the cheap one-octave noise) so the 4 m grid does not read over
    /// distance. The season tints stay (the colour is scaled to the old texture's mean).
    ///
    /// The materials are BUILT new; this asset (Resources/CityLawnSet, written by the builder, never committed) keeps
    /// each one's OLD and NEW slots so the LAB row "citylawn" flips them live. A build without the pack has no asset:
    /// the row reads "OLD (BUILD)".
    /// </summary>
    public class CityLawnSet : ScriptableObject
    {
        public const string RepeatNote = "3.25 m";
        public Material[] mats;
        public Texture[] oldTex, newTex, oldBlendTex, newBlendTex, oldHDNormal;
        public Vector2[] oldScale, newScale;
        public Color[] oldColor, newColor;
        public Vector4[] oldBlendParams, newBlendParams;
        public bool[] oldBlend, newBlend, oldHD;

        static CityLawnSet set;
        static bool tried;
        public static CityLawnSet Get()
        {
            if (set == null && !tried) { tried = true; set = Resources.Load<CityLawnSet>("CityLawnSet"); }
            return set;
        }

        /// <summary>The row's default: ONE static (a player-only build flips it).</summary>
        public static readonly bool HDDefault = true;   // (grass-1221 round 2: better at all ten frames, no repeat grid seen; Review\Grass_2026-12-21\ingame)
        static bool hd = EnvOr("PSX_CITY_LAWNHD", HDDefault);
        static bool EnvOr(string k, bool d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v != "0"; }

        /// <summary>LAB "citylawn": true = the real-size lawn; false = OLD (grass_7_city, 24 m a repeat).</summary>
        public static bool HD
        {
            get => hd;
            set { if (hd == value) return; hd = value; Apply(); }
        }
        /// <summary>What the LAB row says when the build has no new lawn.</summary>
        public static string Built => Get() == null ? "OLD (BUILD)" : null;

        // ---- (grass 5.6) THE LAWN SEEN LOW: PSX/Lit _LawnGraze ----
        /// <summary>LAB "lawnlow": where the eye meets a lawn at a shallow angle (a yard falling away from the road, any lawn
        /// past about 6 m) the photograph's patches are drawn many times wider than high and read as streaks; true = they are
        /// softened there and the blades are drawn upright (PSX/Lit _LawnGraze says how it was measured). The city's lawn and
        /// the mountain stages' mown verge, which wear one sheet. PSX_LAWN_LOW=0 / 1 holds it.</summary>
        public static bool Low
        {
            get => low;
            set { if (low == value) return; low = value; PushLow(); StageGrass.PushVerge(); }
        }
        public static readonly bool LowDefault = false;   // (until judged in the game)
        static bool low = EnvOr("PSX_LAWN_LOW", LowDefault);
        /// <summary>x strength, y / z the sine of the eye's angle to the ground where it starts / is whole (17 and 6 degrees), w the
        /// share of the photograph's patches kept there. PSX_LAWN_LOWV="x,y,z,w".</summary>
        public static Vector4 LowParams = ReadLow();
        static Vector4 ReadLow()
        {
            var v = new Vector4(1f, 0.30f, 0.10f, 0.35f);
            var e = System.Environment.GetEnvironmentVariable("PSX_LAWN_LOWV");
            if (string.IsNullOrEmpty(e)) return v;
            var p = e.Split(',');
            for (int i = 0; i < 4 && i < p.Length; i++)
                if (float.TryParse(p[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f)) v[i] = f;
            return v;
        }
        public static readonly int IdGraze = Shader.PropertyToID("_LawnGraze");
        static bool lowOn;
        /// <summary>The city's lawn materials told (the photographed lawn only: the old sheet has no fine grain to keep). The row OFF from the start: nothing written.</summary>
        public static void PushLow()
        {
            bool on = low && hd;
            if (!on && !lowOn) return;
            var s = Get();
            if (s == null || s.mats == null) return;
            foreach (var m in s.mats) if (m != null) m.SetVector(IdGraze, on ? LowParams : Vector4.zero);
            lowOn = on;
        }

        // ---- (grass 12-22) THE LAWN'S PICTURE EVENED, with the real blades (LAB "lawnblades", LawnBlades.cs) ----
        static bool evenOn;
        /// <summary>The city's lawn as LawnBlades says. OFF writes nothing that was not written.</summary>
        public static void PushEven()
        {
            bool on = LawnBlades.On && hd;
            if (!on && !evenOn) return;
            var s = Get();
            if (s == null || s.mats == null) return;
            foreach (var m in s.mats) if (m != null) m.SetVector(LawnBlades.IdEven, on ? LawnBlades.Even : Vector4.zero);
            evenOn = on;
        }

        static bool applied = true;   // (the materials are built NEW)
        /// <summary>Put the wanted state's slots on every lawn material (a no-op when it is on already).</summary>
        public static void Apply()
        {
            var s = Get();
            if (s == null || s.mats == null || applied == hd) return;
            applied = hd;
            for (int i = 0; i < s.mats.Length; i++)
            {
                var m = s.mats[i];
                if (m == null) continue;
                bool n = hd;
                Texture tex = n ? s.newTex[i] : s.oldTex[i];
                if (!n && tex is Texture2D t2) tex = TextureTier.ForTier(t2);
                m.mainTexture = tex;
                m.mainTextureScale = n ? s.newScale[i] : s.oldScale[i];
                m.color = n ? s.newColor[i] : s.oldColor[i];
                if (m.HasProperty("_BlendTex")) m.SetTexture("_BlendTex", n ? s.newBlendTex[i] : s.oldBlendTex[i]);
                if (m.HasProperty("_BlendParams")) m.SetVector("_BlendParams", n ? s.newBlendParams[i] : s.oldBlendParams[i]);
                if (n ? s.newBlend[i] : s.oldBlend[i]) m.EnableKeyword("PSX_GROUNDBLEND"); else m.DisableKeyword("PSX_GROUNDBLEND");
                if (m.HasProperty("_HDNormal")) m.SetTexture("_HDNormal", n ? null : s.oldHDNormal[i]);
                if (!n && s.oldHD[i]) m.EnableKeyword("PSX_HD"); else m.DisableKeyword("PSX_HD");
                PSXTexDecode.Stamp(m);
            }
            PushLow(); PushEven();
        }

        // ---- the far fields (review136) ----------------------------------------------------------------------------
        // CityFar.EnsureLandMaterials measures the far land's open ground off the ground material's TEXTURE alone (its roofs,
        // roads and water are multiplied by their material's colour, its grass is not). The new lawn sheet is darker than the
        // old one (linear 0.083 / 0.108 / 0.035 against 0.108 / 0.144 / 0.050) and the builder put the difference into the
        // material's COLOUR: the lawn beside the car kept its brightness, the fields past the streamed tiles went 23-31 %
        // darker than it. They get the OLD sheet's measured colour, which is what PC135 drew there. (The fix at the cause is
        // one factor in CityFar.cs, a city source: for the next bake; then this goes.)
        static readonly int FarGroundId = Shader.PropertyToID("_FarGround");
        static PSXRacing.City.CityFar farOf;
        static Renderer[] farR;
        static Material farDone;   // the far land's first material as last put right: a new dress makes new ones

        /// <summary>After the city's own update: put new far-land materials right. Two references compared otherwise.</summary>
        static void MatchFarFields()
        {
            var w = PSXRacing.City.CityWorld.Active;
            var far = w != null ? w.Far : null;
            if (far == null) { farOf = null; farR = null; farDone = null; return; }
            if (far != farOf)
            {
                farOf = far; farDone = null;
                farR = System.Array.FindAll(far.GetComponentsInChildren<Renderer>(true), r => r.name.StartsWith("CityFarLand"));
            }
            var first = farR.Length > 0 && farR[0] != null ? farR[0].sharedMaterial : null;
            if (first == null || first == farDone) return;
            farDone = first;
            var s = Get(); var kit = PSXRacing.City.CityKit.Get();
            int slot = (int)PSXRacing.City.CityMeshes.Slot.Ground;
            if (s == null || s.mats == null || kit == null || kit.slots == null || slot >= kit.slots.Length) return;
            var g = SeasonDress.Substitute(kit.slots[slot]);
            int i = g != null ? System.Array.IndexOf(s.mats, g) : -1;
            if (i < 0 || g.mainTexture != s.newTex[i] || !(s.oldTex[i] is Texture2D old)) return;   // (snow's own ground; the OLD lawn: measured right)
            Vector4 grass = MeanLinear(TextureTier.ForTier(old));
            foreach (var r in farR)
                if (r != null) foreach (var m in r.sharedMaterials) if (m != null) m.SetVector(FarGroundId, grass);
            Debug.Log($"[CityLawn] far fields: the old lawn's colour kept ({grass.x:0.000} / {grass.y:0.000} / {grass.z:0.000} linear)");
        }

        /// <summary>A texture's mean colour in linear light, read back off the GPU as CityFar.MeanColour reads it.</summary>
        static Vector4 MeanLinear(Texture tex)
        {
            const int S = 128;
            var rt = RenderTexture.GetTemporary(S, S, 0, RenderTextureFormat.ARGB32, PSXTexDecode.IsRaw(tex) ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
            var prev = RenderTexture.active;
            Graphics.Blit(tex, rt);
            RenderTexture.active = rt;
            var t = new Texture2D(S, S, TextureFormat.RGBA32, false, true);
            t.ReadPixels(new Rect(0, 0, S, S), 0, 0, false);
            t.Apply(false);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            double r = 0, g = 0, b = 0; var px = t.GetPixels32();
            Destroy(t);
            foreach (var p in px) { r += Mathf.GammaToLinearSpace(p.r / 255f); g += Mathf.GammaToLinearSpace(p.g / 255f); b += Mathf.GammaToLinearSpace(p.b / 255f); }
            return new Vector4((float)(r / px.Length), (float)(g / px.Length), (float)(b / px.Length), 1f);
        }

        [DefaultExecutionOrder(32000)]
        sealed class FarFields : MonoBehaviour { void LateUpdate() => MatchFarFields(); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (PlatformProfile.PC)   // (the set itself, and its 4096 px sheet, is loaded only once a city stands)
            {
                var go = new GameObject("CityLawnFarFields") { hideFlags = HideFlags.HideInHierarchy };
                DontDestroyOnLoad(go);
                go.AddComponent<FarFields>();
            }
            if (!hd) Apply(); else { PushLow(); PushEven(); }
            // (the editor: a play session must not leave the material assets in the OLD state)
            Application.quitting += () => { if (!applied) { bool w = hd; hd = true; Apply(); hd = w; } if (lowOn) { bool l = low; low = false; PushLow(); low = l; } if (evenOn) { var g = Get(); if (g != null && g.mats != null) foreach (var m in g.mats) if (m != null) m.SetVector(LawnBlades.IdEven, Vector4.zero); evenOn = false; } };
        }
    }
}
