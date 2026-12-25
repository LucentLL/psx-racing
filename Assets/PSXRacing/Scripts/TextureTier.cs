using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

namespace PSXRacing
{
    /// <summary>
    /// TEXTURES: ENHANCED / CLASSIC (owner, 2026-10-11: "overhauled textures
    /// that should be used at highest graphical setting. the current/lower
    /// resolution textures can be used at lower visual settings").
    ///
    /// ENHANCED is the owner's 2x art; CLASSIC is the untouched originals.
    /// Defaults: ENHANCED on a desktop, CLASSIC on a phone (the 2x set is 4x
    /// the texels, and a phone browser is where memory runs out).
    /// </summary>
    public static class TexturePrefs
    {
        const string PrefKey = "psx.texEnhanced";
        static int cached = -2;   // -1 = never chosen: follow the device

        public static bool Enhanced
        {
            get
            {
                if (cached == -2) cached = PlayerPrefs.GetInt(PrefKey, -1);
                return cached < 0 ? !Application.isMobilePlatform : cached != 0;
            }
            set
            {
                if (Enhanced == value && cached >= 0) return;
                cached = value ? 1 : 0;
                PlayerPrefs.SetInt(PrefKey, cached);
                PlayerPrefs.Save();
                Changed++;
                // Picked again after a failed download: try once more.
                if (value) TextureTier.RetryDownload();
                TextureTier.ApplyAll();
            }
        }

        public static int Changed { get; private set; }
        public static void Toggle() => Enhanced = !Enhanced;
        public static string Label => Enhanced ? "ENHANCED" : "CLASSIC";
    }

    /// <summary>
    /// The switch itself: every texture slot of a material that holds a mapped
    /// original gets the Enhanced twin, or back. It works on the SHARED
    /// material assets, so every renderer that wears one follows, later
    /// spawns included, and runtime copies made from them (the skyline's, the
    /// shadow casters') are swept with everything else in memory.
    ///
    /// It rides on <see cref="PSXTexDecode.Stamp"/>, which already runs on
    /// every material the game shows before it is drawn - scene loads, the
    /// Resources prefabs, CityKit, the season's dresses, the car dressers -
    /// and must run AFTER a swap anyway, because the 16-bit decode flag is
    /// read off the texture the slot holds.
    ///
    /// WHERE THE TWINS COME FROM (2026-10-11). Not the player: they took
    /// MAIN's WebGL.data to 106.6 MB and GitHub refuses 100. They ship as ONE
    /// AssetBundle, StreamingAssets/<see cref="BundleFile"/>, beside the
    /// build, and a player fetches it only when ENHANCED is on - at boot if it
    /// is set, or when it is picked. Until it arrives every material stays
    /// CLASSIC; when it lands, everything in memory is swapped at once. A
    /// failed fetch (offline, 404) stays CLASSIC and logs once; picking
    /// ENHANCED again tries again. CLASSIC puts the originals back and
    /// unloads the bundle with every twin it gave (a phone that never picks
    /// ENHANCED never downloads a byte of it).
    ///
    /// The editor reads the twins straight from Assets/PSXRacing/EnhancedSrc,
    /// so editor play needs no bundle build; PSX_TEX_BUNDLE=1 (or
    /// <see cref="ForceBundle"/>) makes it use the player's path instead.
    ///
    /// The editor never keeps a swap: play mode puts the originals back on
    /// exit, and the .mat save guard puts them back before any save. In edit
    /// mode the batch screenshot tools can ask for ENHANCED with
    /// PSX_TEX=enhanced (that process only).
    /// </summary>
    public static class TextureTier
    {
        /// <summary>The bundle's file name under StreamingAssets.</summary>
        public const string BundleFile = "texenhanced.bundle";
#if UNITY_EDITOR
        /// <summary>Where the twins live in the project (the key is the path
        /// under here, without the .png).</summary>
        public const string EditorSrcRoot = "Assets/PSXRacing/EnhancedSrc/";
#endif

        static TextureTierMap map;
        static bool mapTried;
        static readonly Dictionary<Texture, int> byOriginal = new Dictionary<Texture, int>();
        static readonly Dictionary<Texture, int> byEnhanced = new Dictionary<Texture, int>();
        static Texture2D[] loaded;
        static int loadedCount;
        static readonly List<int> ids = new List<int>();

        enum Fetch { None, Loading, Ready, Failed }
        static Fetch fetch;
        static AssetBundle bundle;
        static bool failLogged;
        static int fetchGen;          // a reset while a fetch is in flight orphans it

        /// <summary>The tier materials should show right now.</summary>
        public static bool WantEnhanced
        {
            get
            {
#if UNITY_EDITOR
                if (ForceClassic) return false;
                if (!Application.isPlaying)
                    return System.Environment.GetEnvironmentVariable("PSX_TEX") == "enhanced";
#endif
                return TexturePrefs.Enhanced;
            }
        }

#if UNITY_EDITOR
        /// <summary>Set by the editor while it restores the originals.</summary>
        public static bool ForceClassic;

        /// <summary>Editor play: fetch the bundle from StreamingAssets the way
        /// a player does, instead of reading EnhancedSrc.</summary>
        public static bool ForceBundle;

        /// <summary>Editor tests: fetch from here instead (a missing file
        /// is the offline / 404 case).</summary>
        public static string UrlOverride;

        static bool UseBundle => Application.isPlaying &&
            (ForceBundle || System.Environment.GetEnvironmentVariable("PSX_TEX_BUNDLE") == "1");
#else
        static bool UseBundle => true;
#endif

        /// <summary>A player set to ENHANCED asks for the download before the
        /// first scene; it starts as soon as Charlotte's data has settled
        /// (see RequestBundle), so it is usually there before the first race.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            if (fetch == Fetch.Failed) fetch = Fetch.None;   // editor: play mode without a domain reload
            failLogged = false;
            if (UseBundle && WantEnhanced && EnsureMap()) RequestBundle();
        }

        static bool EnsureMap()
        {
            if (map != null) return true;
            if (mapTried) return false;
            mapTried = true;
            map = Resources.Load<TextureTierMap>(TextureTierMap.ResourcePath);
            if (map == null || map.pairs == null) { map = null; return false; }
            loaded = new Texture2D[map.pairs.Length];
            for (int i = 0; i < map.pairs.Length; i++)
                if (map.pairs[i].original != null) byOriginal[map.pairs[i].original] = i;
            altLoaded = new Texture2D[map.alts != null ? map.alts.Length : 0];
            for (int i = 0; i < altLoaded.Length; i++)
                if (map.alts[i].original != null) altByOriginal[map.alts[i].original] = i;
            return true;
        }

        // ---- STREET5 (2026-12-25; LAB "bldgmat"): the buildings' new Enhanced pictures (TextureTierMap.alts) ----
        static readonly Dictionary<Texture, int> altByOriginal = new Dictionary<Texture, int>();
        static readonly Dictionary<Texture, int> byAlt = new Dictionary<Texture, int>();
        static Texture2D[] altLoaded = new Texture2D[0];
        /// <summary>They show while the row says NEW - and not under the HD tier, whose sets cover them: they would only fill memory.</summary>
        static bool AltOn => altByOriginal.Count > 0 && TextureHD.BuildingsHD && !TextureHD.Want;

        /// <summary>What an original shows on ENHANCED: its new picture, its twin, or null (the original itself).</summary>
        static Texture2D Shown(Texture original)
        {
            if (AltOn && altByOriginal.TryGetValue(original, out int a))
            {
                if (altLoaded[a] != null) return altLoaded[a];
                var t = Load(map.alts[a].enhanced);
                if (t != null) { altLoaded[a] = t; loadedCount++; byAlt[t] = a; return t; }
            }
            return byOriginal.TryGetValue(original, out int i) ? Twin(i) : null;
        }

        /// <summary>The Enhanced twin of pair i, loaded on first use; null
        /// (keep the original) when it is missing or still downloading.</summary>
        static Texture2D Twin(int i)
        {
            if (loaded[i] != null) return loaded[i];
            var t = Load(map.pairs[i].enhanced);
            if (t == null) return null;
            loaded[i] = t;
            loadedCount++;
            byEnhanced[t] = i;
            return t;
        }

        static Texture2D Load(string key)
        {
            Texture2D t = null;
            if (UseBundle)
            {
                if (fetch != Fetch.Ready) { RequestBundle(); return null; }
                t = bundle.LoadAsset<Texture2D>(key);
            }
#if UNITY_EDITOR
            else t = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(EditorSrcRoot + key + ".png");
#endif
            return t;
        }

        /// <summary>Put the wanted tier's textures in this material's slots.
        /// True when a slot changed. Cheap when nothing is Enhanced: CLASSIC
        /// with no twin ever loaded never even loads the map.</summary>
        public static bool Swap(Material m)
        {
            if (m == null) return false;
            bool want = WantEnhanced;
            if (!want && loadedCount == 0) return false;
            if (!EnsureMap()) return false;
            ids.Clear();
            m.GetTexturePropertyNameIDs(ids);
            bool changed = false;
            for (int k = 0; k < ids.Count; k++)
            {
                var t = m.GetTexture(ids[k]);
                if (t == null) continue;
                Texture put = null;
                if (want)
                {
                    if (byOriginal.ContainsKey(t)) put = Shown(t);
                    // (the buildings' new pictures: some of their originals have no twin, and the row turns both ways)
                    else if (altByOriginal.Count > 0)
                    {
                        Texture o = byAlt.TryGetValue(t, out int a) ? map.alts[a].original : byEnhanced.TryGetValue(t, out int e) ? map.pairs[e].original : t;
                        if (altByOriginal.ContainsKey(o)) { put = Shown(o); if (put == null) put = o; }
                    }
                }
                else if (byEnhanced.TryGetValue(t, out int j)) put = map.pairs[j].original;
                else if (byAlt.TryGetValue(t, out int b)) put = map.alts[b].original;
                if (put == null || put == t) continue;
                Set(m, ids[k], put);
                changed = true;
            }
            return changed;
        }

        /// <summary>The texture a GLOBAL bound from code should carry on the
        /// wanted tier (Uptown Tier 2, 2026-11-01: Resources/CityRooms and
        /// Resources/TerrainDetail are shader globals, not material slots, so
        /// Swap never sees them): the original's Enhanced twin when ENHANCED is
        /// on and the twin is in, else the original itself.</summary>
        public static Texture2D ForTier(Texture2D original)
        {
            if (original == null || !WantEnhanced || !EnsureMap()) return original;
            var t = Shown(original);
            return t != null ? t : original;
        }

        /// <summary>The CLASSIC original an ENHANCED twin stands in for;
        /// <paramref name="t"/> itself for any other texture (what a texture
        /// IS should not depend on the tier: TerrainDetail.KindOf).</summary>
        public static Texture OriginalOf(Texture t)
        {
            // an HD colour map stands for its original too (TextureHD)
            if (TextureHD.OriginalOf(t, out var hdOriginal)) return hdOriginal;
            if (t != null && map != null && byEnhanced.TryGetValue(t, out int i)) return map.pairs[i].original;
            if (t != null && map != null && byAlt.TryGetValue(t, out int a)) return map.alts[a].original;
            return t;
        }

        static void Set(Material m, int id, Texture t)
        {
#if UNITY_EDITOR
            // A material ASSET swapped in the editor must not become a saved
            // value (the same rule PSXTexDecode keeps for its flag).
            if (UnityEditor.EditorUtility.IsPersistent(m))
            {
                bool wasDirty = UnityEditor.EditorUtility.IsDirty(m);
                m.SetTexture(id, t);
                if (!wasDirty) UnityEditor.EditorUtility.ClearDirty(m);
                return;
            }
#endif
            m.SetTexture(id, t);
        }

        /// <summary>Every material in memory to the wanted tier (and its
        /// decode flag after it); on CLASSIC the twins are then released, so
        /// switching back really gives the memory back.</summary>
        public static void ApplyAll()
        {
            // the terrain detail layer rides on the same row, and both code-bound
            // globals (the detail sheet, the rooms) take the tier's sheet
            TerrainDetail.ApplyGlobals();
            PSXGlobals.BindRooms();
            PSXTexDecode.StampAll();
            if (!WantEnhanced) Release();
        }

        // ---- the bundle --------------------------------------------------

        /// <summary>The bundle's URL: StreamingAssets beside the page (an
        /// http URL in a browser, a file path in the editor), with the
        /// build's content hash as ?v= over http so a cached older bundle is
        /// never reused.</summary>
        public static string BundleUrl
        {
            get
            {
#if UNITY_EDITOR
                if (!string.IsNullOrEmpty(UrlOverride)) return UrlOverride;
#endif
                string url = Application.streamingAssetsPath + "/" + BundleFile;
                if (url.Contains("://"))
                {
                    string v = map != null ? map.bundleVersion : null;
                    if (url.StartsWith("http") && !string.IsNullOrEmpty(v)) url += "?v=" + v;
                    return url;
                }
                return "file:///" + url.TrimStart('/');
            }
        }

        static void RequestBundle()
        {
            if (fetch != Fetch.None) return;
            // CHARLOTTE'S DATA FIRST (2026-10-28). A scene can wait on that
            // download (SceneGate's LOADING CHARLOTTE), never on this one, so
            // this one starts only once that one has settled and the ~28 MB
            // never shares the line with the ~14 MB a city load may be
            // waiting for. Until then every material simply stays CLASSIC.
            if (!PSXRacing.City.CharlotteData.Settled)
            {
                if (!waitingForCity)
                {
                    waitingForCity = true;
                    PSXRacing.City.CharlotteData.SettledNow += CitySettled;
                }
                return;
            }
            fetch = Fetch.Loading;
            int gen = ++fetchGen;
            string url = BundleUrl;
            float t0 = Time.realtimeSinceStartup;
            UnityWebRequest req;
            try
            {
                req = UnityWebRequestAssetBundle.GetAssetBundle(url);
                req.SendWebRequest().completed += _ => OnBundle(req, url, gen, t0);
            }
            catch (System.Exception e)
            {
                Failed(url, e.Message);
                return;
            }
            Debug.Log("[TexTier] fetching ENHANCED textures: " + url);
        }

        static bool waitingForCity;

        static void CitySettled()
        {
            waitingForCity = false;
            if (UseBundle && WantEnhanced && EnsureMap()) RequestBundle();
        }

        static void OnBundle(UnityWebRequest req, string url, int gen, float t0)
        {
            AssetBundle b = null;
            string err = null;
            ulong bytes = req.downloadedBytes;
            try
            {
                if (req.result == UnityWebRequest.Result.Success) b = DownloadHandlerAssetBundle.GetContent(req);
                else err = req.error;
            }
            catch (System.Exception e) { err = e.Message; }
            finally { req.Dispose(); }

            if (gen != fetchGen)
            {
                // Reset (CLASSIC, or the editor left play) while in flight.
                if (b != null) b.Unload(true);
                return;
            }
            if (b == null) { Failed(url, err ?? "not an AssetBundle"); return; }
            bundle = b;
            fetch = Fetch.Ready;
            float secs = Time.realtimeSinceStartup - t0;
            bool want = WantEnhanced;
            if (want) ApplyAll();
            else Release();
            // the count shows the sweep really swapped (a headless check reads it)
            Debug.Log($"[TexTier] ENHANCED textures ready: {bytes / 1048576f:F1} MB in {secs:F1} s" +
                      (want ? $", {loadedCount} twins on screen" : ", CLASSIC was picked meanwhile"));
        }

        static void Failed(string url, string why)
        {
            fetch = Fetch.Failed;
            if (failLogged) return;
            failLogged = true;
            Debug.LogWarning("[TexTier] ENHANCED textures unavailable (" + url + ": " + why + ") - staying CLASSIC");
        }

        /// <summary>ENHANCED picked again after a failed download: the next
        /// swap fetches once more (logged only the first time).</summary>
        public static void RetryDownload()
        {
            if (fetch == Fetch.Failed) fetch = Fetch.None;
        }

        /// <summary>Downloading, ready, failed or none (logs and tests).</summary>
        public static string BundleState => fetch.ToString();
        public static bool BundleLoaded => bundle != null;

        static void Release()
        {
            if (loaded != null && loadedCount > 0)
            {
                for (int i = 0; i < loaded.Length; i++)
                {
                    if (loaded[i] == null) continue;
                    // A bundle's textures go with the bundle, below.
                    if (bundle == null) Resources.UnloadAsset(loaded[i]);
                    loaded[i] = null;
                }
            }
            for (int i = 0; i < altLoaded.Length; i++)
            {
                if (altLoaded[i] != null && bundle == null) Resources.UnloadAsset(altLoaded[i]);
                altLoaded[i] = null;
            }
            byAlt.Clear();
            byEnhanced.Clear();
            loadedCount = 0;
            // The bundle and every twin it gave. The materials already hold
            // the originals again (ApplyAll swaps before it releases).
            if (bundle != null) { bundle.Unload(true); bundle = null; }
            if (fetch == Fetch.Ready) fetch = Fetch.None;
            else if (fetch == Fetch.Loading) { fetch = Fetch.None; fetchGen++; }
        }

        /// <summary>How many Enhanced twins are in memory (for logs/tests).</summary>
        public static int LoadedCount => loadedCount;

        /// <summary>The map (editor tools and the self-test).</summary>
        public static TextureTierMap Map => EnsureMap() ? map : null;

        /// <summary>Forget the map so a rebuilt one is read again.</summary>
        public static void ResetMap()
        {
            Release();
            map = null;
            mapTried = false;
            byOriginal.Clear();
            altByOriginal.Clear();
        }
    }
}
