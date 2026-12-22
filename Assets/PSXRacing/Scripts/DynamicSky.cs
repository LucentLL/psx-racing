using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE DYNAMIC SKY's runtime half (the owner, 2026-09-26: "a dynamic skybox
    /// like the github repo", as a switch - SkyModePrefs). The picture is drawn
    /// by PSX/Sky in its computed mode (Shaders/PSXAtmosphere.cginc); this sets
    /// what that shader reads and keeps the rest of the game looking at the same
    /// sky:
    ///
    ///   * THE SUN WHERE IT REALLY IS. Each hour has one light: the sun by day,
    ///     the MOON at night. The atmosphere needs the sun even when it is down -
    ///     just under the horizon at dusk (the blue hour), well under it at
    ///     night - and the moon drawn where the night's light comes from.
    ///   * CLOUD by the weather's SKY layer (Seasons.Now, 2026-10-25): the
    ///     VOLUMETRIC clouds (VolumetricClouds, PSXVolClouds.cginc) on a
    ///     desktop - a few fair-weather cumulus or none when clear, broken
    ///     cumulus (towering some days) when partly cloudy, a full grey deck
    ///     overcast, a dark one in a storm; the old puffs on a phone.
    ///   * REFLECTIONS. The car paint, the wet road and the sea read the sky
    ///     through PSXSkyIn's panorama globals; they are pointed at a 256 x 128
    ///     equirect of the computed sky (Hidden/PSX/SkyEquirect), re-rendered
    ///     every few seconds so the clouds in the bonnet drift too.
    ///   * THE HORIZON RING, from the computed sky - the scattering is evaluated
    ///     here on the CPU at eight bearings, the ratios made exactly the way
    ///     tools/sky/bake_horizon_rings.py makes the photographs'.
    /// </summary>
    public static class DynamicSky
    {
        /// <summary>Per hour (Dawn, Morning, Noon, Afternoon, Sunset, Dusk,
        /// Night): how bright the computed sky is drawn. NIGHT 0.6 since the
        /// dark-night retune (2026-09-29; it was 2.4): the computed night sky
        /// measured Ycode 40 over the owner's town where the photograph's
        /// measures 17 and real night skies 1-20.</summary>
        static readonly float[] ExposureByHour = { 1.6f, 1.05f, 0.85f, 1.0f, 1.5f, 2.6f, 0.6f };
        /// <summary>The old puffs' cloud cover by the old one-word weather
        /// (Clear, Fog, Rain, Snow) - the look before 2026-10-25, kept for
        /// <see cref="LegacyCover"/>.</summary>
        static readonly float[] CoverByWeather = { 0.42f, 0.74f, 0.88f, 0.82f };
        /// <summary>The old puffs' cover by the SKY layer (Clear, Partly
        /// cloudy, Overcast, Storm): the phones' fallback.</summary>
        static readonly float[] CoverBySky = { 0.22f, 0.45f, 0.88f, 0.92f };
        /// <summary>Tools: the cover the old code gave (the one-word weather),
        /// for a before/after of the same view.</summary>
        public static bool LegacyCover;
        const float RefreshSeconds = 3f;

        static RenderTexture pano;
        static Material equirect;
        static Driver driver;

        public static void Apply(int hour, Weather weather, Light sun, TimeOfDay.Preset p)
        {
            Vector3 light = sun != null ? -sun.transform.forward : -(Quaternion.Euler(p.sunEuler) * Vector3.forward);
            light.Normalize();
            string name = TimeOfDay.At(hour).name;
            bool night = name == "NIGHT";
            bool dusk = name == "DUSK";
            Vector3 flat = new Vector3(light.x, 0f, light.z);
            if (flat.sqrMagnitude < 1e-6f) flat = Vector3.right;
            flat.Normalize();
            // The sun, even when it is down.
            Vector3 sunTrue = night ? (-flat * Mathf.Cos(0.44f) + Vector3.down * Mathf.Sin(0.44f))   // 25 deg under, opposite the moon
                            : dusk ? (flat * Mathf.Cos(0.07f) + Vector3.down * Mathf.Sin(0.07f))     // 4 deg under: the blue hour
                            : light;
            Shader.SetGlobalVector("_PSXSunTrue", sunTrue.normalized);
            Shader.SetGlobalVector("_PSXMoonDir", night ? new Vector4(light.x, light.y, light.z, 1f)
                                                        : new Vector4(0f, -1f, 0f, 0f));
            // THE REAL MOON (moon-1221): the clouds take its light only while it is up
            if (MoonSky.On && night)
            {
                var m = MoonSky.Last;
                Shader.SetGlobalVector("_PSXMoonDir", new Vector4(m.shownDir.x, m.shownDir.y, m.shownDir.z, m.altDeg > 0.0 ? 1f : 0f));
            }
            int w = Mathf.Clamp((int)weather, 0, CoverByWeather.Length - 1);
            var now = Seasons.Now;
            Shader.SetGlobalFloat("_PSXCloudCover", LegacyCover ? CoverByWeather[w] : CoverBySky[Mathf.Clamp((int)now.sky, 0, 3)]);
            Shader.SetGlobalVector("_PSXCloudWind", new Vector4(0.0035f, 0.0012f, 0f, 0f));
            // THE FALLBACK'S DECK (2026-10-26, the owner on a phone in the
            // snow: "Rain or snow, only a few clouds in the sky"). The old
            // puffs are cumulus in cells and can never close a sky: at the
            // overcast cover they were still a blue sky with heaps in it. So
            // the phones draw the volumetric clouds' own overcast and storm
            // (VolumetricClouds.CloudsFor's z and w, one table for both) as a
            // grey deck over everything (PSXAtmosphere.cginc AtmoDeck).
            VolumetricClouds.CloudsFor(now, out var deckCov, out _, out _);
            Shader.SetGlobalVector("_PSXCloudDeck", LegacyCover ? Vector4.zero
                : new Vector4(deckCov.z, deckCov.w, 0f, 0f));
            float exposure = ExposureByHour[Mathf.Clamp(hour, 0, ExposureByHour.Length - 1)] *
                             Seasons.SkyMul(weather);
            Shader.SetGlobalFloat("_PSXDynExposure", exposure);

            // The zenith, single-scattered: what PSXAtmosphere's multiple-
            // scattering stand-in lends the low sky (and this CPU copy too).
            zenith = Scatter(Vector3.up, sunTrue.normalized, false);
            Shader.SetGlobalVector("_PSXZenith", zenith);
            // The ring, from the scattering - under a closed deck nearly
            // neutral: an overcast horizon has no orange side.
            float grey = !LegacyCover && now.sky >= SkyKind.Overcast ? 0.75f : 0f;
            Shader.SetGlobalVectorArray("_PSXFogRing", Ring(sunTrue.normalized, exposure, p.fogColor, grey));
            Shader.SetGlobalFloat("_PSXFogRingOn", TimeOfDay.FogRingAmount);

            // THE VOLUMETRIC CLOUDS, lit by the sun - or at night the moon.
            Vector3 cloudLight = night ? light : sunTrue;
            if (LegacyCover || !VolumetricClouds.Configure(now, cloudLight.normalized)) VolumetricClouds.Off();

            RenderPanorama();
            if (driver == null && Application.isPlaying)
            {
                var go = new GameObject("DynamicSky");
                Object.DontDestroyOnLoad(go);
                go.hideFlags = HideFlags.HideAndDontSave;
                driver = go.AddComponent<Driver>();
            }
            if (driver != null) driver.enabled = true;
        }

        /// <summary>Back to the photograph: the reflection globals are set by
        /// TimeOfDay.ApplySky itself; this only stops the refresh.</summary>
        public static void Stop()
        {
            if (driver != null) driver.enabled = false;
            VolumetricClouds.Stop();
        }

        /// <summary>A tool's still frame: the volumetric clouds marched from
        /// <paramref name="eye"/> to convergence, and the reflection panorama
        /// re-rendered from them.</summary>
        public static void PrimeClouds(Vector3 eye)
        {
            VolumetricClouds.Prime(eye);
            RenderPanorama();
        }

        static void RenderPanorama()
        {
            if (equirect == null)
            {
                var sh = Shader.Find("Hidden/PSX/SkyEquirect");
                if (sh == null) return;
                equirect = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
            }
            if (pano == null)
            {
                pano = new RenderTexture(256, 128, 0, RenderTextureFormat.ARGB32)
                {
                    wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear,
                    useMipMap = true, autoGenerateMips = true, name = "DynamicSkyPano",
                };
                pano.Create();
            }
            Graphics.Blit(null, pano, equirect);
            Shader.SetGlobalTexture("_PSXSkyTex", pano);
            Shader.SetGlobalFloat("_PSXSkyAmount", 1f);
            Shader.SetGlobalFloat("_PSXSkyRotation", 0f);
            Shader.SetGlobalFloat("_PSXSkyTint", 0f);
            Shader.SetGlobalFloat("_PSXSkyExposure", 1f);
        }

        class Driver : MonoBehaviour
        {
            float next;
            void Update()
            {
                // The clouds' dome map, a frame's share of it.
                if (SkyModePrefs.Dynamic) VolumetricClouds.Tick();
                if (Time.unscaledTime < next) return;
                next = Time.unscaledTime + RefreshSeconds;
                if (SkyModePrefs.Dynamic) RenderPanorama();
            }
        }

        // ---- the scattering, on the CPU, for the ring --------------------------
        // A straight port of AtmoScatter in PSXAtmosphere.cginc (without the
        // clouds): eight calls per hour applied.
        const float RGround = 6360e3f, RTop = 6420e3f, HR = 7994f, HM = 1200f, G = 0.76f, BetaM = 21e-6f;
        static readonly Vector3 BetaR = new Vector3(5.8e-6f, 13.5e-6f, 33.1e-6f);
        // ATMO_VIEW_CAP, ATMO_MS, ATMO_BETA_O x ATMO_OZONE - see the cginc.
        const float ViewCap = 60000f, MultiScatter = 0.6f;
        static readonly Vector3 BetaOzone = new Vector3(0.650e-6f, 1.881e-6f, 0.085e-6f) * 3.5f;
        static Vector3 zenith;

        static float RaySphereFar(Vector3 o, Vector3 d, float r)
        {
            float b = Vector3.Dot(o, d);
            float c = Vector3.Dot(o, o) - r * r;
            float h = b * b - c;
            return h < 0f ? -1f : -b + Mathf.Sqrt(h);
        }

        static Vector3 Exp(Vector3 v) => new Vector3(Mathf.Exp(v.x), Mathf.Exp(v.y), Mathf.Exp(v.z));

        static Vector3 Scatter(Vector3 dir, Vector3 sunDir, bool multi = true)
        {
            var o = new Vector3(0f, RGround + 2f, 0f);
            dir.y = Mathf.Max(dir.y, 0f); dir.Normalize();
            float seg = Mathf.Min(RaySphereFar(o, dir, RTop), ViewCap) / 8f;
            float mu = Vector3.Dot(dir, sunDir);
            float phaseR = 3f / (16f * Mathf.PI) * (1f + mu * mu);
            float g2 = G * G;
            float phaseM = 3f / (8f * Mathf.PI) * ((1f - g2) * (1f + mu * mu)) /
                           ((2f + g2) * Mathf.Pow(Mathf.Max(1f + g2 - 2f * G * mu, 1e-4f), 1.5f));
            float odR = 0f, odM = 0f;
            Vector3 sumR = Vector3.zero, sumM = Vector3.zero;
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = o + dir * (seg * (i + 0.5f));
                float h = p.magnitude - RGround;
                float hr = Mathf.Exp(-h / HR) * seg, hm = Mathf.Exp(-h / HM) * seg;
                odR += hr; odM += hm;
                float segL = RaySphereFar(p, sunDir, RTop) / 3f;
                float odRL = 0f, odML = 0f; bool lit = true;
                for (int j = 0; j < 3; j++)
                {
                    Vector3 q = p + sunDir * (segL * (j + 0.5f));
                    float hl = q.magnitude - RGround;
                    if (hl < 0f) { lit = false; break; }
                    odRL += Mathf.Exp(-hl / HR) * segL;
                    odML += Mathf.Exp(-hl / HM) * segL;
                }
                if (!lit) continue;
                Vector3 tau = BetaR * (odR + odRL) + Vector3.one * (BetaM * 1.1f * (odM + odML)) +
                              BetaOzone * (odR + odRL);
                Vector3 att = Exp(-tau);
                sumR += att * hr; sumM += att * hm;
            }
            Vector3 single = 22f * (Vector3.Scale(sumR, BetaR) * phaseR + sumM * (BetaM * phaseM));
            if (!multi) return single;
            float air = 1f - Mathf.Exp(-(BetaR.y * odR + BetaM * odM));
            return single + zenith * (MultiScatter * air);
        }

        /// <summary>The scattered sky's saturation before the grade - the dome's
        /// SKY_PRE_SAT, so the ring is the colour the dome actually shows.</summary>
        const float PreSat = 1.35f;

        /// <summary>
        /// THE RING, IN THE SKY'S OWN COLOURS. The owner, 2026-09-27, of a dawn
        /// in every direction: "Sunset/sunrise shouldn't be 360 degrees." The
        /// band at the horizon and the fog under it were the HOUR's colour
        /// (warm at dawn, afternoon and sunset) with only a ratio per bearing
        /// on top, clamped to 0.7-1.35 a channel and its brightness squashed to
        /// the 0.3 power - so the side away from the sun could never go blue:
        /// it was the same gold, a shade dimmer. Now each bearing is the
        /// computed sky's own colour just above the horizon (exposed and rolled
        /// off exactly as the dome is): orange toward a low sun, the blue-violet
        /// of the earth's shadow opposite, white-blue haze round the rest. Only
        /// the BRIGHTNESS is the hour's - the ring's mean luminance is scaled to
        /// the hour's fog colour, the owner's signed-off value - so the fog does
        /// not lighten or darken, it takes the sky's hue by bearing.
        /// </summary>
        static Vector4[] Ring(Vector3 sunDir, float exposure, Color fog, float grey)
        {
            var c = new Vector3[8];
            float meanLum = 0f;
            float el = 3f * Mathf.Deg2Rad;
            for (int k = 0; k < 8; k++)
            {
                float az = ((k + 0.5f) / 8f - 0.5f) * 2f * Mathf.PI;
                var d = new Vector3(Mathf.Cos(el) * Mathf.Cos(az), Mathf.Sin(el), Mathf.Cos(el) * Mathf.Sin(az));
                Vector3 s = Scatter(d, sunDir);
                float l = 0.2126f * s.x + 0.7152f * s.y + 0.0722f * s.z;
                s = new Vector3(Mathf.Max(l + (s.x - l) * PreSat, 0f), Mathf.Max(l + (s.y - l) * PreSat, 0f),
                                Mathf.Max(l + (s.z - l) * PreSat, 0f)) * exposure;
                c[k] = new Vector3(1f - Mathf.Exp(-s.x), 1f - Mathf.Exp(-s.y), 1f - Mathf.Exp(-s.z));
                meanLum += (0.2126f * c[k].x + 0.7152f * c[k].y + 0.0722f * c[k].z) / 8f;
            }
            float fogLum = 0.2126f * fog.r + 0.7152f * fog.g + 0.0722f * fog.b;
            float scale = fogLum / Mathf.Max(meanLum, 1e-4f);
            var ring = new Vector4[8];
            for (int k = 0; k < 8; k++)
            {
                // As a ratio to the fog colour, because that is what the fog
                // and the band multiply: fog x ratio = this bearing's colour.
                Vector3 want = Vector3.Lerp(c[k] * scale, new Vector3(fog.r, fog.g, fog.b), grey);
                ring[k] = new Vector4(Mathf.Clamp(want.x / Mathf.Max(fog.r, 0.02f), 0.25f, 3f),
                                      Mathf.Clamp(want.y / Mathf.Max(fog.g, 0.02f), 0.25f, 3f),
                                      Mathf.Clamp(want.z / Mathf.Max(fog.b, 0.02f), 0.25f, 3f), 1f);
            }
            return ring;
        }
    }
}
