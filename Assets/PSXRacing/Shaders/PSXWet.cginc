// THE WET ROAD's numbers and its three measurements - how wet a pixel is,
// how much it mirrors, and the sky it mirrors - shared by PSX/Lit's two
// passes: the surface itself (the NIGHT PASS in PSXLit.shader's header) and
// the world in the water (PSXWetSSR.cginc, the "PSXWetSSR" pass). ONE copy, so
// the second pass replaces exactly the sky the first one laid down: two lists
// of constants that must agree, will not.
//
// Include it after the fog/ambient/light uniforms PSXSkyReflect.cginc reads
// (_PSXFogColor, _PSXAmbient, _PSXLightColor) and after PSXTone.cginc.
#ifndef PSX_WET_INCLUDED
#define PSX_WET_INCLUDED

// THE WET ROAD (the NIGHT PASS in the header). Like the car
// paint's, the look lives in these #defines, not in materials,
// so tuning it never means rebuilding a scene. Linear-space.
#define WET_MIN            0.001  // below this a surface is dry: no puddles, no mirror, no spec work
#define WET_UP_GAIN        4.0    // only faces that look UP get wet: saturate(N.y * GAIN - BIAS)
#define WET_UP_BIAS        2.8    //   is 0 at 45 degrees of slope and full by 18, so a wall, a
                                  //   kerb's face and a deck's soffit stay dry under a wet material
#define PUDDLE_SCALE       0.28   // puddle noise frequency on world XZ: cells about 3.6 m
#define PUDDLE_LO          0.30   // contrast on the two-octave noise, so it reads as puddles on
#define PUDDLE_HI          0.70   //   damp tarmac rather than as an even grey film
#define PUDDLE_MIN         0.45   // how wet the driest patch is, as a share of the hour's wet
#define PUDDLE_FADE_M      60.0   // beyond this the pattern fades to its mean: a 3.6 m cell is
#define PUDDLE_FAR         0.50   //   under a pixel out there at 240 lines, and would shimmer
#define WET_DARKEN         0.32   // wet asphalt is darker: albedo x (1 - this x wet)
#define WET_F0             0.03   // water's reflectance face-on (Schlick): the road is a mirror
                                  //   only at the grazing angle a chase camera sees it at
#define WET_SKY_LOD        1.5    // how soft the sky is in the water (the paint's glass value)
#define WET_SKY            1.0    // the sky's weight in it
#define WET_LAMP_POW       80.0   // a street lamp's streak down the road: Blinn-Phong on a flat
#define WET_LAMP_GAIN      1.6    //   plane seen at a grazing angle stretches TOWARD the eye by
                                  //   itself, which is the streak - no anisotropy needed
#define WET_HEAD_POW       60.0   // an oncoming low beam's streak
#define WET_HEAD_GAIN      0.9
#define WET_SPEC_BASE      0.25   // the streaks' floor under the fresnel: a streak is there
                                  //   face-on too, only weaker
// THE LAND BAND, for a road. PSXSkyReflect.cginc's defaults are
// the car paint's (land up to ten degrees), and a road seen from a
// chase camera reflects at R.y 0.03-0.15 - every bit of it inside
// that band, so the wet road would mirror fog x 0.4 instead of the
// blue dusk or the sodium skyglow it is there to show. The land
// stops at the horizon here.
#define LAND_TOP           0.0
#define LAND_SOFT          0.03
#define LAND_REFLECT       0.8
#define GROUND_REFLECT     0.25

// A sine-free hash (Dave Hoskins' hash12): sin() of a large world
// coordinate loses its fraction on a mobile GPU, this does not.
float PSXLitHash(float2 p)
{
    float3 p3 = frac(p.xyx * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

// Value noise: a hash per lattice corner, smoothly blended.
float PSXLitNoise(float2 p)
{
    float2 c = floor(p);
    float2 f = p - c;
    float2 s = f * f * (3.0 - 2.0 * f);
    float a = PSXLitHash(c);
    float b = PSXLitHash(c + float2(1.0, 0.0));
    float d = PSXLitHash(c + float2(0.0, 1.0));
    float e = PSXLitHash(c + float2(1.0, 1.0));
    return lerp(lerp(a, b, s.x), lerp(d, e, s.x), s.y);
}

// The hour's sky (the _PSXSky* globals and PSXSkyIn). AFTER the
// fog/ambient/light uniforms it reads, and after the band above.
#include "PSXSkyReflect.cginc"

// RAIN 2: where the water STANDS and the rings the rain throws on it
// (PSXRain2.cginc; nothing of it is evaluated unless _PSXRain2 says so).
#include "PSXRain2.cginc"
#ifdef CLT_AIR
#include "PSXCharlotteLight.cginc"
#endif
#include "PSXWetLook.cginc"   // (which of the wet road's looks are on: PSXWetGloss, PSXWetAmount, PSXWetFresnelAt)

// THE WET ROAD, one: how wet THIS pixel is - only if it looks up, more
// in the puddles. wetMat is the material's _Wet times the hour's
// _PSXWetness. 0 on a dry pixel; above 0 (never below WET_MIN x
// PUDDLE_MIN of it) on a wet one.
//
// THE WEATHER'S PATCHES (2026-10-25, weather layers). The road's water and
// snow are not one sheet: low spots and shaded stretches keep them longest,
// so a drying road (or a treated one after snow) is wet in some places and
// dry in others - and the TYRES read the very same mask (RoadSurface.cs ports
// PSXWetPatch and PSXLocalShare line for line; keep the two in step). Set by
// PSXGlobals from TimeOfDay.Apply; _PSXWetPatchOn 0 (any scene or tool that
// never set it) keeps _PSXWetness the one uniform film it always was.
float _PSXWetPatchOn;   // 1 = the layered weather drives the road
float _PSXWetWater;     // 0..1 the open road's water (rain, meltwater, black ice)
float _PSXWetDamp;      // 0..1 the hour's art-licence damp (clear nights), everywhere
float _PSXRoadSnow;     // 0..1 snow lying on the road
float _PSXRoadSlush;    // 0..1 treated snow churned to slush on the road
float _PSXRoadSnowFresh; // 1 while snow is falling on it (fresh), 0 = packed under traffic

#define PATCH_SCALE        0.0263 // drying-patch cells about 38 m: a stretch, not a puddle
#define PATCH_LO           0.25
#define PATCH_HI           0.75
#define PATCH_SPAN         0.85   // a deck at amount a is covered where patch > 1 - a/SPAN..
#define PATCH_EDGE         0.15   //   ..with this soft an edge

// THE COVER, TEXTURED (2026-10-26, the owner from a snowy NoDa start: "The
// roads look terrible during snow. I thought it was broken textures."). The
// first cut was hard-edged value noise at 1-5 cycles a metre, white or
// grey-brown on black wet tarmac: under the PSX dither it read as broken
// texture. Now the cover comes off the owner's pack (Resources/RoadCover.png,
// tools/roadcover/make_cover.py: R fresh snow's grain = PSX Textures v3.1
// snow_2, G slush = snow_melting_1, B packed snow = snow_1, each band-passed
// luminance at mean 0.5; A = snow_melting_1's broad shapes, equalised), laid
// on the WORLD's XZ - so the colour is the shader's (snow bright but not
// lit-up white, slush a matte grey-brown) and the grain is the pack's:
//   EXTENT: the tyres' patch share (PSXLocalShare, untouched: RoadSurface.cs
//     reads the same), broken where it runs out into soft-edged gaps by the
//     sheet's A field at two scales (COVER_FIELD_*); a covered stretch is
//     whole, and only its edge thins. The gaps show the wet road, darkened
//     and barely mirroring (PSXWetAmount: COVER_GAP_MIRROR).
//   GRAIN: the colour channel at two octaves (COVER_FINE_M and x COVER_COARSE),
//     low contrast, faded to its mean with distance by its own mips.
// No wheel tracks: a road's U runs over its painter's layout, not across its
// lanes (CityMeshes.EmitRibbon draws paint columns at fixed U), so nothing
// in the mesh says where a lane's wheels run.
// Linear albedo: Turf_Snow (the snow dress's ground) is 0.72; a road's snow is
// a little greyer, compacted and grimy where it thins; slush is a wet, grimy
// grey-brown at about a third of that (the first cut's 0.56 read as snow).
// THE COVER MUST LOOK LIKE SNOW (2026-10-26, the owner's snowy Chimney Rock:
// the road read "like sand/ice"). Under a warm key and the warm grade a
// neutral 0.55 went beige; snow in shade is BLUE (it is lit by the sky), so
// the snow colours lean cool and the slush keeps its brown only faintly:
//   FRESH  (snow falling, _PSXRoadSnowFresh 1): white-grey, cool, fine grain;
//   PACKED (after the plough, traffic on it): grey-white, its coarse grain
//          darkened into compacted streaks;
//   SLUSH: wet grey-brown lumps in darker watery churn.
// (Measured on the Blue Ridge frames, weather3: fresh road snow came out as
// bright as the verge's snow and a shade cooler than it under the stage's
// warm grade; the city's reads neutral-cool white.)
#define ROAD_SNOW_COLOR    float3(0.59, 0.63, 0.71)   // fresh snow on a road (a touch under the verge's), cool
#define ROAD_SNOW_PACKED   float3(0.44, 0.46, 0.50)   // packed under traffic: grey-white
#define ROAD_SNOW_EDGE     float3(0.30, 0.31, 0.33)   // where it thins: compacted, grimy
#define ROAD_SLUSH_LIGHT   float3(0.32, 0.318, 0.305) // slush lumps: ice in it, grey with grime
#define ROAD_SLUSH_DARK    float3(0.115, 0.112, 0.106) // churned, watery slush between them
#define COVER_PACKED_STREAK 0.45  // how dark packed snow's compacted streaks go (only ever darker:
                                  //   the sheet's B is sd 0.14 about 0.5, so its darkest tenth ~17%)
#define COVER_SLUSH_WATERY 0.45   // the watery churn is half see-through: the wet road under it shows
#define COVER_FINE_M       2.6    // the grain's repeat, m
#define COVER_COARSE       0.29   // and a second octave this many times as fine (~9 m), offset
#define COVER_FIELD_M      17.0   // the extent field's repeat, m ...
#define COVER_FIELD_M2     43.0   //   ...and a second, turned, so neither repeat shows
#define COVER_FIELD_LOD    2.0    // its blobs are tens of texels: a fixed mip, safe in any branch
#define COVER_EDGE         0.30   // how soft a gap's edge is, in the field's units
#define COVER_SNOW_GRAIN   0.22   // the grain's contrast on fresh snow (x (2t - 1), each octave)
#define COVER_SLUSH_LUMPS  1.6    // how far the slush tile's lumps push dark..light
#define DAMP_TOP           0.62   // the most water of a DAMP road (Showers.DampTop, Rain2.FilmFrom): in its pores, no film
#define FILM_WHOLE         0.92   // from here on a film stands on all of it (WeatherLayers.WetFrom, 0.7, is between)
#define DAMP_SHEEN         0.34   // what of the lamps' light a damp road gives back, as a share of a film's
#define DAMP_SKY_AWAY      0.05   // ...and of the sky's, that share again: hardly any looking away from the light,
#define DAMP_SKY_LIGHT     0.60   //   a soft sheen looking toward it (PSXDampSky)
#define DAMP_DARKER        1.40   // a damp road is a quarter darker than a dry one, though it mirrors little
#define COVER_GAP_MIRROR   0.6    // in a slushy stretch the gaps' water mirrors 1 - this of its own
// THE ROAD IN SNOWFALL (snowcar2-1222; Seasons.SnowRoad, LAB "snowroad"). The owner's target is a clear, wet, dark road with
// snow on the verges; the game drew grey lumps half a metre wide over all of it, which read as mottled stone. A global, 0 = as
// it was. 1:
//   * slush lies where wheels do not go: along the edges and the lane lines first, between the tracks next, in the tracks
//     last (the tarmac's lane numbers are known since the asphalt round; a road without them keeps the old patches);
//   * its lumps are a hand wide, not a pace, and closer in tone (SLUSH2_*);
//   * at night what lies on the tarmac takes the lamps and the beams at its own albedo (PSX/Lit, COVER_NIGHT): it took the
//     gain that was worked out for the dark tarmac under it, and shone like day.
float _PSXSnowRoad;
#define SLUSH2_LIGHT     float3(0.235, 0.238, 0.240)
#define SLUSH2_DARK      float3(0.110, 0.112, 0.114)
#define SLUSH2_FINE_M    0.95
#define SLUSH2_LUMPS     1.15
#define COVER_NIGHT      0.15    // the most a covered road's mean reads under a lamp or a beam (NIGHT 4's cap is 0.12)
// where slush gathers across the road, 0 in a wheel track to 1 at an edge or a lane line; -1: this surface has no lanes.
// Set by the pass before anything here asks (both passes, from the road's own u)
static float PSXSnowTrack = -1.0, PSXSnowStreak = 0.0;   // (the second: -0.5..0.5, what breaks it up, drawn out along the road)
float PSXSnowTrackOf(float4 lane, float4 lane2, float2 uv)
{
    if (_PSXSnowRoad < 0.5 || _PSXRoadSlush <= 0.004 || lane.z < 0.5 || lane2.x < 2.0) return -1.0;
    float u = saturate(uv.x);
    float2 m = float2(u * lane2.x, uv.y * lane2.y);
    PSXSnowStreak = PSXLitNoise(m * float2(3.1, 0.23) + 7.3) * 0.55 + PSXLitNoise(m * float2(8.7, 0.94) + 2.9) * 0.30 + PSXLitNoise(m * float2(21.0, 5.3)) * 0.15 - 0.5;
    float lw = max(lane.y, 1.0), lc = (u * lane2.x - lane.x) / lw, x = abs(frac(lc) - 0.5) * lw;
    float in_ = step(0.0, lc) * step(lc, lane.z), ax = x - 0.80;
    float g = (1.0 - exp(-ax * ax * 9.0)) * lerp(0.70, 1.0, saturate((x - 0.8) * 1.6));
    return lerp(1.0, g, in_);
}

sampler2D _PSXRoadCoverTex;
float _PSXRoadCoverOn;            // 1 once PSXGlobals bound the sheet
// (snow 12-21; fleet 5.6) SnowHD's normal map, the road cover's near grain (LAB "snownear"): in the PC's HD variants alone and on
// the HD maps' own sampler - D3D11 has 16 samplers and those variants stand at the limit (PSXLit.shader, THE SAMPLER BUDGET) -
// and nothing of it, not a sampler nor an instruction, in any other variant or on a phone.
#if defined(PSX_HD) && defined(UNITY_SEPARATE_TEXTURE_SAMPLER)
    #define PSX_SNOW_GRAIN 1
    #define SNOW_GRAIN_K 0.35
    Texture2D _PSXSnowGrain;
    float _PSXSnowGrainOn;        // 1 while SnowHD has it bound and its row is on
#endif

float PSXWetPatch(float2 xz)
{
    float2 p = xz * PATCH_SCALE;
    float n = PSXLitNoise(p + 101.3) * 0.65 + PSXLitNoise(p * 2.03 + 47.7) * 0.35;
    return smoothstep(PATCH_LO, PATCH_HI, n);
}

float PSXLocalShare(float amount, float patch)
{
    return saturate((amount - PATCH_SPAN * (1.0 - patch)) / PATCH_EDGE);
}

// The extent field here, 0..1 and about flat in distribution (the sheet's A
// at two scales, the second turned). 0.5 everywhere without the sheet.
float PSXCoverField(float2 xz)
{
    if (_PSXRoadCoverOn < 0.5) return 0.5;
    float2 q = float2(xz.x * 0.8 - xz.y * 0.6, xz.x * 0.6 + xz.y * 0.8);
    float a = tex2Dlod(_PSXRoadCoverTex, float4(xz / COVER_FIELD_M + float2(0.13, 0.71), 0.0, COVER_FIELD_LOD)).a;
    float b = tex2Dlod(_PSXRoadCoverTex, float4(q / COVER_FIELD_M2 + float2(0.52, 0.29), 0.0, COVER_FIELD_LOD)).a;
    // the mean of two flat fields is a triangle: stretched back toward flat
    return saturate(0.5 + (a * 0.62 + b * 0.38 - 0.5) * 1.55);
}

// How much of THIS spot a deck's share s covers, 0..1: ALL of a patch the
// tyres call covered, nothing where they call it bare, and between, the
// field's soft-edged blobs - the cover thins where the field is low first.
float PSXCoverOf(float s, float field)
{
    float c = saturate((s - (1.0 - field) * (1.0 - COVER_EDGE)) / COVER_EDGE);
    return c * c * (3.0 - 2.0 * c);
}

// How much of the road is under SNOW here, 0..1 - only an up-facing material
// that can be wet (roads, pavements, kerbs: wetMask is its _Wet). Same
// patches as the tyres.
float PSXRoadSnowAt(float wetMask, float3 N, float3 wpos)
{
    if (_PSXWetPatchOn < 0.5 || _PSXRoadSnow <= WET_MIN || wetMask <= WET_MIN) return 0.0;
    float up = saturate(N.y * WET_UP_GAIN - WET_UP_BIAS);
    float s = PSXLocalShare(_PSXRoadSnow, PSXWetPatch(wpos.xz));
    return wetMask * up * PSXCoverOf(s, PSXCoverField(wpos.xz));
}

// How much of the road is under SLUSH here, 0..1 (owner, 2026-10-25: "slush
// does not reflect like this"). Treated snow churned with brine is MATTE and
// grey-brown; where it runs out the wet road shows, dark, and barely mirrors.
float PSXRoadSlushAt(float wetMask, float3 N, float3 wpos)
{
    if (_PSXWetPatchOn < 0.5 || _PSXRoadSlush <= WET_MIN || wetMask <= WET_MIN) return 0.0;
    float up = saturate(N.y * WET_UP_GAIN - WET_UP_BIAS);
    if (PSXSnowTrack >= 0.0)
    {
        float need = 0.98 - 0.80 * PSXSnowTrack - 0.25 * (PSXCoverField(wpos.xz + 211.0) - 0.5) - 0.75 * PSXSnowStreak;
        return wetMask * up * smoothstep(need - 0.16, need + 0.16, _PSXRoadSlush);
    }
    float s = PSXLocalShare(_PSXRoadSlush, PSXWetPatch(wpos.xz));
    return wetMask * up * PSXCoverOf(s, PSXCoverField(wpos.xz + 211.0));
}

// Snow and slush are not water: whatever they cover mirrors nothing (both
// passes - PSX/Lit's own sky glint and the PSXWetSSR world - go through
// PSXWetAmount, so they agree).
float PSXRoadCoverAt(float3 N, float3 wpos)
{
    return max(PSXRoadSnowAt(1.0, N, wpos), PSXRoadSlushAt(1.0, N, wpos));
}

// How much of its water a pixel MIRRORS, after it has darkened the albedo
// (both passes multiply PSXWetAmount by it, so they agree): a slushy
// stretch's gaps are wet, dark and churned and hardly mirror. Black ice and
// plain water keep the whole gloss.
//
// (weatherlayers-1223, _PSXWetLook.w, with the row SEPARATE LAYERS) A DAMP ROAD IS DARK, NOT A MIRROR: its water is in the
// tarmac's pores. It is a quarter darker, has a soft sheen of the sky toward the light, and mirrors no thing (PSXWetFilm: the
// second pass, PSXWetSSR.cginc) and holds no puddle (Rain2.LevelFor). The film that stands on the stones comes with WET.
float PSXWetFilm()
{
    if (_PSXWetPatchOn < 0.5 || _PSXWetLook.w < 0.5) return 1.0;
    return smoothstep(DAMP_TOP, FILM_WHOLE, _PSXWetWater + (1.0 - _PSXWetWater) * PSXShRoad);
}
// What a damp road shows of the sky, 1 on a film. Measured on one stretch in one light (12-23): with DAMP_SHEEN alone the damp road
// was 1.8 times as BRIGHT as the dry one some 3 m ahead of a driver and 4.6 times at some 7 m, a pale road and not a dark one.
float PSXDampSky(float3 R, float3 toLight)
{
    float film = PSXWetFilm();
    if (film >= 1.0) return 1.0;
    float2 r = R.xz, l = toLight.xz;
    float t = saturate(dot(r, l) * rsqrt(max(dot(r, r) * dot(l, l), 1e-6)));
    float sheen = lerp(DAMP_SKY_AWAY, DAMP_SKY_LIGHT, t * t * t * t * smoothstep(0.0, 0.12, toLight.y));
    return lerp(sheen, 1.0, film);
}
float PSXWetGloss(float3 wpos)
{
    if (_PSXWetPatchOn < 0.5) return 1.0;
    if (_PSXRoadSlush <= WET_MIN) return lerp(DAMP_SHEEN, 1.0, PSXWetFilm());
    if (PSXSnowTrack >= 0.0) return 1.0 - COVER_GAP_MIRROR * saturate(_PSXRoadSlush * 1.25);
    return 1.0 - COVER_GAP_MIRROR * PSXLocalShare(_PSXRoadSlush, PSXWetPatch(wpos.xz));
}

// THE COVER'S COLOUR over the albedo (PSX/Lit, after the wet darkening):
// snow and slush in their extents, the pack's grain in each. dWx/dWy: the
// world position's screen derivatives, taken outside any branch.
float3 PSXRoadCoverAlbedo(float3 albedo, float wetMask, float3 N, float3 wpos, float3 dWx, float3 dWy)
{
    float cSnow = PSXRoadSnowAt(wetMask, N, wpos);
    float cSlush = PSXRoadSlushAt(wetMask, N, wpos);
    if (cSnow + cSlush <= 0.0) return albedo;
    float4 g = float4(0.5, 0.5, 0.5, 0.5), h = float4(0.5, 0.5, 0.5, 0.5);
    if (_PSXRoadCoverOn > 0.5)
    {
        float fs = 1.0 / (_PSXSnowRoad > 0.5 && cSnow <= 0.0 ? SLUSH2_FINE_M : COVER_FINE_M), cs = fs * COVER_COARSE;
        g = tex2Dgrad(_PSXRoadCoverTex, wpos.xz * fs, dWx.xz * fs, dWy.xz * fs);
        h = tex2Dgrad(_PSXRoadCoverTex, wpos.xz * cs + float2(0.37, 0.61), dWx.xz * cs, dWy.xz * cs);
    }
    // (snow 12-21, SnowHD) THE GRAIN AT THE WHEELS: the 256 px cover sheet at its 2.6 m repeat is ~100 texels a
    // metre - a blur at a driver's eye. The pack's snow relief (SnowHD's normal map, a global, PC only) at a 55 cm
    // repeat moves the snow's grain and the slush's lumps near the camera; its mips run flat by distance.
    float gr = 0.0;
#ifdef PSX_SNOW_GRAIN
    [branch] if (_PSXSnowGrainOn > 0.5)
    {
        float ss = 1.0 / 0.55;
        float4 n = _PSXSnowGrain.SampleGrad(sampler_HDNormal, wpos.xz * ss + float2(0.21, 0.83), dWx.xz * ss, dWy.xz * ss);
        float2 nxy = float2(n.r * n.a, n.g) * 2.0 - 1.0;   // RG or AG packed (as UnpackNormalmapRGorAG)
        gr = (nxy.x * 0.6 + nxy.y * 0.4) * SNOW_GRAIN_K;
    }
#endif
    if (cSnow > 0.0)
    {
        // FRESH: the fresh tile's fine grain over the packed tile's broad
        // streaks, both low contrast. PACKED: the fine grain fainter, the
        // broad streaks only ever DARKER (compacted tracks of grime, never
        // bright blotches). Greyer and grimier where it thins.
        float fresh = saturate(_PSXRoadSnowFresh);
        float kFresh = 1.0 + COVER_SNOW_GRAIN * ((2.0 * g.r - 1.0) * 0.75 + (2.0 * h.b - 1.0) * 0.5);
        float kPacked = 1.0 + COVER_SNOW_GRAIN * 0.5 * (2.0 * g.r - 1.0) - COVER_PACKED_STREAK * saturate(1.0 - 2.0 * h.b);
        kFresh *= 1.0 + gr; kPacked *= 1.0 + gr;
        float3 top = lerp(ROAD_SNOW_PACKED * kPacked, ROAD_SNOW_COLOR * kFresh, fresh);
        float3 snow = lerp(ROAD_SNOW_EDGE * kPacked, top, saturate(cSnow * 2.5 - 1.2));
        albedo = lerp(albedo, snow, cSnow);
    }
    if (cSlush > 0.0)
    {
        // the slush tile's own lumps (light, solid) in its watery churn
        // (dark, half see-through to the wet road and its paint)
        float lumps = saturate(0.5 + COVER_SLUSH_LUMPS * ((g.g - 0.5) * 0.65 + (h.g - 0.5) * 0.35) + gr * 2.0);
        float3 slush = lerp(ROAD_SLUSH_DARK, ROAD_SLUSH_LIGHT, lumps);
        if (_PSXSnowRoad > 0.5)
        {
            lumps = saturate(0.5 + SLUSH2_LUMPS * ((g.g - 0.5) * 0.6 + (h.g - 0.5) * 0.4) + gr * 1.5);
            slush = lerp(SLUSH2_DARK, SLUSH2_LIGHT, lumps);
        }
        albedo = lerp(albedo, slush, cSlush * lerp(COVER_SLUSH_WATERY, 1.0, lumps));
    }
    return albedo;
}

// DAMP IS EVEN (wet-look-1217, LAB row "dampeven"; the owner on PC128: "Damp roads are weirdly repetitive,
// with large section of wet road, then dry, then wet"). The open road's water went through the 38 m drying
// patches (PSXWetPatch) cut at the deck's amount: at a damp 0.45 a patch was all wet above 0.65 and bone dry
// under 0.47 - stretches of tens of metres, wet, dry, wet. Damp asphalt is evenly darker; here the share is the
// deck's amount everywhere, varied by three octaves of world noise (about 18 m, 6 m and 2 m, the middle one
// turned) by at most DAMP_VAR of the amount's room either side, a little less on a surface steep enough to shed
// (a crown's crossfall, a grade). A full deck (rain) stays full: the pools are RAIN 2's. The tyres' grip still
// reads the old patches (RoadSurface.Patch). _PSXWetLook.x 1 = NEW (unset 0 = the old patches).
#define FARKEEP_NEAR    25.0   // (FAR KEEPS ITS LIGHT, PSX/Lit's wet branch) from here...
#define FARKEEP_FAR     70.0   //   ...to here a film's Fresnel rise is held...
#define FARKEEP_FRES    0.22   //   ...to at most this (Schlick at ~75 degrees: a road 4 m off from a 1.2 m eye)
#define DAMP_VAR       0.70   // the field's swing, x water x (1 - water) x 2: +-0.15 at a damp 0.45
#define DAMP_SHED       0.30   // how much drier a shedding face is (x the deck's room to dry)
float PSXDampShare(float water, float3 N, float2 xz)
{
    float2 q = float2(xz.x * 0.8 - xz.y * 0.6, xz.x * 0.6 + xz.y * 0.8);
    float f = PSXLitNoise(xz * 0.055 + 31.7) * 0.45 + PSXLitNoise(q * 0.17 + 7.3) * 0.35 + PSXLitNoise(xz * 0.53 + 91.1) * 0.20;
    // the film shows from little water: a damp 0.45 reads as 0.67 of the wet road's darkening, evenly
    float base = sqrt(saturate(water));
    float room = base * (1.0 - base) * 2.0;
    float slope = length(N.xz) / max(N.y, 0.2);
    float s = base + (f - 0.5) * DAMP_VAR * room;
    s -= DAMP_SHED * room * smoothstep(0.012, 0.06, slope);
    return saturate(s);
}

float PSXWetAmount(float wetMat, float3 N, float3 wpos, float eyeDist)
{
    float w = wetMat * saturate(N.y * WET_UP_GAIN - WET_UP_BIAS);
    // RAIN 2: the hour's water on this face before the drying patches thin it,
    // and what snow or slush leaves open (a pool outlives its patch, not its cover)
    float w0 = w, open2 = 1.0;
    if (w > WET_MIN && _PSXWetPatchOn > 0.5)
    {
        // wetMat is _Wet x _PSXWetness, and _PSXWetness is the larger of the
        // two below: rescale to THIS spot's share.
        // (weatherlayers-1223) the road's own water and what a shower has left on it here, as the tyres count it
        float water = _PSXWetWater + (1.0 - _PSXWetWater) * PSXShRoad;
        float g = max(_PSXWetDamp, _PSXWetLook.x > 0.5 ? PSXDampShare(water, N, wpos.xz)
                                                        : PSXLocalShare(water, PSXWetPatch(wpos.xz)));
        w *= g / max(_PSXWetness, 1e-4);
        open2 = 1.0 - PSXRoadCoverAt(N, wpos);
        w *= open2;
    }
    if (_PSXRain2.x > 0.5 && (_PSXRain2.z > 0.001 || _PSXShower.x > 0.5))
    {
        // RAIN 2 (PSXRain2.cginc; the caller ran PSXRain2At): a film where the
        // patches say water, a full mirror where it stands - in place of the
        // soft noise below, which stays the damp clear night's and every
        // scene's that never set _PSXRain2.
        w = max(w * R2_FILM, w0 * open2 * PSXR2Pool);
        if (w <= WET_MIN) w = 0.0;
    }
    else if (w > WET_MIN)
    {
        float2 p = wpos.xz * PUDDLE_SCALE;
        float n = PSXLitNoise(p) * 0.65 + PSXLitNoise(p * 2.03 + 17.17) * 0.35;
        float puddle = smoothstep(PUDDLE_LO, PUDDLE_HI, n);
        puddle = lerp(puddle, PUDDLE_FAR, saturate(eyeDist / PUDDLE_FADE_M));
        w *= lerp(PUDDLE_MIN, 1.0, puddle);
    }
    else w = 0.0;
    return w;
}

// How much of what it faces the water mirrors: Schlick from WET_F0.
float PSXWetFresnel(float3 N, float3 V)
{
    return WET_F0 + (1.0 - WET_F0) * pow(1.0 - saturate(dot(N, V)), 5.0);
}

// FAR KEEPS ITS LIGHT (wet-look-1217, LAB row "farkeep"; the owner, PC128: "Why do certain distant objects glow
// with the color of the sky when too far from player? ... railroad tracks and sewage manholes"). A film of water
// seen ever flatter goes to a full mirror of the sky (Schlick), and far off every wet face - a rail head, a lid,
// a damp patch - is seen at a few degrees: the sky's colour, brighter than the same face a few metres off. A thin
// film on rough asphalt or iron does not mirror like a lake: past FARKEEP_NEAR its rise is held to FARKEEP_FRES;
// a standing pool (RAIN 2's PSXR2Pool, set by PSXWetAmount's caller first) keeps the whole mirror. Both passes
// (PSX/Lit's sky, PSXWetSSR's world) read this, so the trade stays exact.
float PSXWetFresnelAt(float3 N, float3 V, float eyeDist)
{
    float fres = PSXWetFresnel(N, V);
    if (_PSXWetLook.z > 0.5)
    {
        float farW = smoothstep(FARKEEP_NEAR, FARKEEP_FAR, eyeDist) * (1.0 - saturate(PSXR2Pool * 2.0));
        fres = lerp(fres, min(fres, FARKEEP_FRES), farW);
    }
  #ifdef CLT_AIR
    // Thin films over the aggregate break up a sharp reflection. Preserve
    // standing pools and the near-normal Fresnel floor. Do this in both passes.
    float filmLoss = (0.31*CltLightWeight())*smoothstep(0.045,0.56,fres)
                   * (1.0-saturate(PSXR2Pool*2.0)) * PSXWetFilm();
    return fres * (1.0-filmLoss);
  #else
    return fres;
  #endif
}

// The sky in the water: the hour's own sky through the paint's lookup,
// adapted, never exposed (C3). adapt = PSXAdaptGain().
float3 PSXWetSky(float3 R, float adapt)
{
    return PSXSkyIn(R, WET_SKY_LOD) * (WET_SKY * adapt);
}
#ifdef CLT_AIR
// ...and under Charlotte's night air (PSXCharlotteLight.cginc), as PSX/Sky draws it. Preserve the dark strip of reflected land at
// grazing angles. Both the forward and SSR passes subtract/replace the same base radiance.
float3 PSXWetSkyCity(float3 R, float adapt, float2 sunXZ)
{
    float3 env = PSXSkyIn(R, WET_SKY_LOD);
    float w = saturate(CltLightWeight());
    [branch] if (w > 0.001)
    {
        float openSky = smoothstep(LAND_TOP - LAND_SOFT, LAND_TOP + LAND_SOFT, R.y);
        float3 air = CltAirColour(env,R,sunXZ);
        float3 ground = env * lerp(float3(0.35,0.49,0.77),float3(0.52,0.73,0.94),_PSXCharlotteAir.y/w);
        env = lerp(env,lerp(ground,air,openSky),w);
    }
    return env * (WET_SKY * adapt);
}
#endif

// NO SKY IN THE WATER UNDER COVER (night-r1 12-07, LAB row "wetspecocc"; the Afterdark study, M1). The water
// mirrored the open sky wherever it lay: under a deck, in a bore, under a tree - and in the rain at night the
// sodium skyglow of the horizon band lay as a pale sheen on the road under every structure, where the video's
// undersides and the road beneath them stay black. The sky a point still sees is the ambient's own measure
// (PSXSkyOpen: the top-down sky map, the baked sky share where a stage has it); a mirror sees the sky only along
// its ray, so the occlusion is SHARPER than the ambient's (Lagarde & de Rousiers, "Moving Frostbite to PBR",
// specular occlusion from ambient visibility): saturate((N.V + vis)^e - 1 + vis), e = 2^(-16 r - 1) - at the
// grazing look a chase camera has, a roof's 0.22 keeps about 5 % of the sky and a crown's 0.55 about half - and
// a ray bent under the road's own plane (RAIN 2's rings) sees no sky (horizon occlusion, Filament).
// Both passes take the SAME factor: the "PSXWetSSR" pass trades exactly the sky the first one laid down.
float4 _PSXWetSO;      // x on (NightR1.WetSpecOcc), y the occlusion's roughness r, z the softening cell (m), w 1 = blend
                       // the cell everywhere (else only under cover: PSXSkyOpenSoft); x 0 = OLD
float _PSXWetSOMap;    // 1 while SunShadows draws the sky map for this mirror alone (dusk, night: the ambient takes none)
// the row's test; a tool compiling the shader without the step (NightR1Shots' instruction counts) defines PSX_R1_NO_WSO
#ifdef PSX_R1_NO_WSO
#define PSX_R1_WSO false
#else
#define PSX_R1_WSO (_PSXWetSO.x > 0.5)
#endif
float PSXWetSpecOcc(float vis, float3 N, float3 V, float3 R)
{
    float e = exp2(-16.0 * _PSXWetSO.y - 1.0);
    float so = saturate(pow(max(saturate(dot(N, V)) + vis, 1e-4), e) - 1.0 + vis);
    float hz = saturate(1.0 + 1.1 * dot(R, N));
    return so * hz * hz;
}

#endif
