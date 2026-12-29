// THE WORLD IN THE WATER (2026-10-17): PSX/Lit's second pass, "PSXWetSSR".
//
// The wet road's first pass mirrors the hour's sky - right from every pixel,
// the sky being infinitely far - and nothing else. Houses, trees and cars are
// near, so what a road pixel mirrors depends on WHERE it is: the one view the
// car paint uses (CarReflections, from the player's roof) slid houses across
// the road (owner, 2026-10-17). The one picture that already holds the world
// seen from the camera is the frame itself, so this pass reads it: screen-
// space reflections, for wet road pixels only.
//
// SpeedBlurFeature's WetPass, after the opaques and the sky and before the
// transparents, copies the frame (_PSXSSRColour) and draws the WET renderers
// again (WetReflections tags them with a rendering layer) through this pass,
// with the camera's own depth attachment bound as _PSXSSRDepth. Per pixel:
//   1 there is no hardware depth test (the depth buffer is being READ), so a
//     fragment goes on only if the depth buffer agrees it is what the camera
//     sees here - a car or a wall in front of the road discards it;
//   2 how wet, how much mirror and how much fog: PSXWet.cginc's numbers, the
//     very ones the first pass used;
//   3 the mirrored ray marched across the screen against the depth buffer;
//   4 where it meets something, the sky the first pass laid down is traded
//     for what it met: colour = frame + (met - sky) x mirror x (1 - fog) x
//     confidence. Where it meets nothing (it left the screen, or it reached
//     the sky), the fragment is discarded and the sky stays.
// So without this pass - a phone, REFLECTIONS off, any other camera - the
// picture is the first pass's alone, exactly as before.
#ifndef PSX_WET_SSR_INCLUDED
#define PSX_WET_SSR_INCLUDED

#include "UnityCG.cginc"
#include "PSXTone.cginc"

#ifndef PSX_BLOCK_WETCULL   // (in the material block of a shader that has one: tools/srpbatch.py)
float _Wet;
float _Cull;
#endif
fixed4 _PSXLightColor;
fixed4 _PSXAmbient;
fixed4 _PSXFogColor;
float _PSXFogNear;
float _PSXFogFar;
float _PSXFogCurve;
float _PSXWetness;
#include "PSXWet.cginc"
// (night-r1 12-07, wetspecocc) the sky the first pass laid down was scaled by the point's sky visibility
// (PSXWet.cginc, PSXWetSpecOcc): the same map here, so the world replaces exactly that sky
float4 _PSXLightDir;
float _PSXSunModel;
#include "PSXSunShadow.cginc"

#ifdef PSX_WETSSR2
// (wet-ssr2) the frame copy and its half-size mip chain (_PSXSSRMips, the rough tap's) share the copy's ONE sampler:
// the WetPass makes the copy trilinear and anisotropic while the row is on, so this pass keeps its 6 samplers
UNITY_DECLARE_TEX2D(_PSXSSRColour);
UNITY_DECLARE_TEX2D_NOSAMPLER(_PSXSSRMips);
#else
sampler2D _PSXSSRColour;   // the frame so far (opaques + sky): what the water can mirror
#endif
sampler2D _PSXSSRDepth;    // the camera's own depth attachment
float4 _PSXSSRParams;      // x: strength (1 in the game; tools may turn it), yzw unused
#ifndef PSX_RAINLOOK_DECL
#define PSX_RAINLOOK_DECL
float4 _PSXRainLookOff;    // (rainlook, RainLook.cs) z 0: the march's halvings never settle on a near occluder
#endif
float _PSXCabinSplit;      // (rainlook round 2, tools only) 1: the reflection half of the cabin mask off (never set in the game)

#define SSR_STEPS        24      // march steps, evenly along the ray's line ON THE SCREEN
#define SSR_REFINE       5       // halvings of the step that crossed behind a surface
#define SSR_START_M      0.10    // the march starts this far up the ray: the road's own depth is no hit
#define SSR_MAX_M        250.0   // how far up the ray the water looks
#define SSR_FADE_FROM    0.70    // ...fading out from this share of it
#define SSR_THICK_M      0.40    // a surface the ray passed behind counts as met within this...
#define SSR_THICK_K      0.02    //   ...plus this share of its distance
#define SSR_EDGE         0.08    // at the screen's edges the mirror fades out over this share of the frame
#define SSR_SELF_K       0.004   // this fragment IS what the camera sees when the depth agrees within this share...
#define SSR_SELF_M       0.05    //   ...plus this many metres
#define SSR_MIN_K        0.004   // below this much mirror nothing is worth marching for

#ifndef PSX_BLOCK_ROADLANE   // (in the material block of a shader that has one: tools/srpbatch.py)
float4 _RoadLane, _RoadLane2;   // (PSXAsphalt.cginc's: the road's lanes)
#endif

struct appdata_ssr
{
    float4 vertex : POSITION;
    float3 normal : NORMAL;
    float2 uv : TEXCOORD0;      // RAIN 2: the gutter pan's atlas band
#ifdef PSX_SKYVIS
    float4 color : COLOR;       // (wetspecocc) the baked sky share in r, as the first pass reads it (PSX_BAKEDSKY)
#endif
};

struct v2f_ssr
{
    float4 pos : SV_POSITION;
    float3 wpos : TEXCOORD0;
    float3 wnrm : TEXCOORD1;
    float fog : TEXCOORD2;
    float2 uv : TEXCOORD3;
#ifdef PSX_SKYVIS
    float sky : TEXCOORD4;
#endif
};

v2f_ssr vertSSR(appdata_ssr v)
{
    v2f_ssr o;
    o.pos = UnityObjectToClipPos(v.vertex);
    float3 wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
    // the first pass's normal, guarded and turned to the side seen
    float3 rawN = UnityObjectToWorldNormal(v.normal);
    float nl2 = dot(rawN, rawN);
    float3 n = nl2 > 1e-8 ? rawN * rsqrt(nl2) : float3(0, 1, 0);
    if (_Cull < 0.5 && dot(n, _WorldSpaceCameraPos - wpos) < 0.0) n = -n;
    o.wpos = wpos;
    o.wnrm = n;
    o.uv = v.uv;
#ifdef PSX_SKYVIS
    o.sky = _PSXSunModel < 0.5 ? 1.0 : v.color.r;
#endif
    // the first pass's fog, by view distance
    float dist = length(mul(UNITY_MATRIX_MV, v.vertex).xyz);
    float fogT = saturate((dist - _PSXFogNear) / max(_PSXFogFar - _PSXFogNear, 1.0));
    o.fog = pow(fogT, max(_PSXFogCurve, 1.0));
    // A dry material this hour (a tagged renderer's grass beside its
    // pavement, or every surface on a dry day): every vertex outside the
    // clip volume, so no triangle reaches the rasterizer.
    if (_Wet * _PSXWetness <= WET_MIN) o.pos = float4(-2.0, -2.0, -2.0, 1.0);
    return o;
}

// eye depth (metres along the view) of what the camera sees at uv
float SSRSeenZ(float2 uv)
{
    return LinearEyeDepth(tex2Dlod(_PSXSSRDepth, float4(uv, 0.0, 0.0)).r);
}

// NDC (as the projection left it) to the frame's uv - ComputeScreenPos's flip
float2 SSRUV(float2 ndc)
{
    return float2(ndc.x, ndc.y * _ProjectionParams.x) * 0.5 + 0.5;
}

// March the ray from wpos along R across the screen. Returns the confidence
// of a hit (0 = none: off the screen, into the sky, past SSR_MAX_M) and its uv.
float SSRMarch(float3 wpos, float3 R, float2 fragXY, out float2 hitUV)
{
    hitUV = float2(0.0, 0.0);
    // view space: the camera looks down -z, and a perspective clip w is the eye depth
    float3 p0 = mul(UNITY_MATRIX_V, float4(wpos + R * SSR_START_M, 1.0)).xyz;
    float3 d = mul((float3x3)UNITY_MATRIX_V, R);
    float len = SSR_MAX_M;
    // a ray toward the lens stops short of the near plane
    float nearZ = -_ProjectionParams.y * 1.5;
    if (d.z > 1e-4) len = min(len, (nearZ - p0.z) / d.z);
    if (len <= 0.0) return 0.0;
    float3 p1 = p0 + d * len;
    float4 h0 = mul(UNITY_MATRIX_P, float4(p0, 1.0));
    float4 h1 = mul(UNITY_MATRIX_P, float4(p1, 1.0));
    float k0 = 1.0 / h0.w, k1 = 1.0 / h1.w;
    float2 s0 = h0.xy * k0, s1 = h1.xy * k1;
    // Only the part of the line ON the screen is marched. Steps are even on
    // the screen; the depth along them is 1 / lerp(1/w), perspective-correct.
    float2 ds = s1 - s0;
    float tEnd = 1.0;
    if (ds.x > 1e-6) tEnd = min(tEnd, (1.0 - s0.x) / ds.x);
    else if (ds.x < -1e-6) tEnd = min(tEnd, (-1.0 - s0.x) / ds.x);
    if (ds.y > 1e-6) tEnd = min(tEnd, (1.0 - s0.y) / ds.y);
    else if (ds.y < -1e-6) tEnd = min(tEnd, (-1.0 - s0.y) / ds.y);
    if (tEnd <= 0.0) return 0.0;
    // interleaved gradient noise: each pixel starts its steps a little
    // further along, so the steps do not band
    float jitter = frac(52.9829189 * frac(dot(fragXY, float2(0.06711056, 0.00583715))));
    float dt = tEnd / SSR_STEPS;
    float farZ = _ProjectionParams.z * 0.999;
    float tPrev = 0.0, zPrev = 1.0 / k0, tHit = -1.0;
    [loop]
    for (int s = 0; s < SSR_STEPS; s++)
    {
        float t = dt * (s + jitter);
        float rayZ = 1.0 / lerp(k0, k1, t);
        float seenZ = SSRSeenZ(SSRUV(lerp(s0, s1, t)));
        // MET: the ray is now behind what the camera sees there, and that
        // surface lies within the depths the ray swept on this step (plus its
        // thickness). A ray that slipped BEHIND a nearer thing - a car, a
        // trunk - swept depths far past it and is not stopped by it.
        if (rayZ >= seenZ && seenZ < farZ
            && seenZ >= min(zPrev, rayZ) - (SSR_THICK_M + SSR_THICK_K * seenZ))
        {
            tHit = t;
            break;
        }
        tPrev = t;
        zPrev = rayZ;
    }
    if (tHit < 0.0) return 0.0;
    // the crossing, by halving the step that found it
    // (rainlook, RainLook.CabinMask, _PSXRainLookOff.z 0) a halving that lands on something far NEARER than
    // the ray - a cockpit pillar or mirror, the car's own body, a pole - is not the crossing: the ray only passed
    // behind it. Before, the halvings slid onto it and the road mirrored the pillar's torn, dotted outline (the
    // owner: "a pillars and rearview mirror weirdly interacting with reflections outside of the car").
    bool maskNear = _PSXRainLookOff.z < 0.5 && _PSXCabinSplit < 0.5;
    float lo = tPrev, hi = tHit;
    [unroll]
    for (int r = 0; r < SSR_REFINE; r++)
    {
        float m = 0.5 * (lo + hi);
        float rz = 1.0 / lerp(k0, k1, m);
        float sz = SSRSeenZ(SSRUV(lerp(s0, s1, m)));
        // (the depths swept from the last point short of the crossing, the march's own test; the step the
        // march accepted, hi at the start, always passes it)
        float rlo = 1.0 / lerp(k0, k1, lo);
        bool crossed = rz >= sz && (!maskNear || sz >= min(rlo, rz) - (SSR_THICK_M + SSR_THICK_K * sz));
        if (crossed) hi = m; else lo = m;
    }
    hitUV = SSRUV(lerp(s0, s1, hi));
    // fade at the screen's edges, where the next pixel out is unknown...
    float2 e = min(hitUV, 1.0 - hitUV);
    float conf = saturate(min(e.x, e.y) / SSR_EDGE);
    // ...and toward the far end of the ray (world distance along it)
    float u = hi * k1 / lerp(k0, k1, hi);
    conf *= 1.0 - smoothstep(SSR_FADE_FROM, 1.0, u * len / SSR_MAX_M);
    return conf;
}

#ifdef PSX_WETSSR2
// ---------------------------------------------------------------------------
// WET SSR v2 (wet-ssr2 12-07; LAB row "wetssr2", WetSSR2.cs; the Afterdark study, step 3 items 1, 2 and 4).
// The mirror above is SHARP: one LOD-0 tap where the ray met something. Wet asphalt is a ROUGH mirror - a
// film over grit - and at a driver's grazing look its lobe is long down the screen: a lamp, a tail lamp or a
// lit shopfront lies in the water as a long soft vertical streak, and no building is mirrored sharp except
// where it meets the road. ONLY THIS VARIANT (the global keyword PSX_WETSSR2, set by SpeedBlurFeature's
// WetPass around its draw while the row is on) carries any of it; with the row off the pass is the code above.
//   1 CONTACT HARDENING. The WetPass makes a half-size copy of the frame with a mip chain (_PSXSSRMips, this
//     variant only), and the tap's footprint is the cone's width where the ray met: the film's cone
//     (_PSXWetSSR2.x, blur radius per metre
//     of ray) or a standing pool's (.y) x how far up the ray it met. A wall's foot on the road stays sharp, its
//     top blurs.
//   2 THE STREAK. The footprint is that width across the screen and up to z times it down the screen (fully
//     at a grazing look, round looking straight down): ONE tex2Dgrad, the texture unit's anisotropic filter
//     (up to 16:1) walking the long axis at the mip of the short one. The far half of a lamp's streak is that
//     long footprint round a hit on its pole or the wall behind it; the half toward the lens is a ray that
//     MISSES - it passes over the lamp head into the sky - so on a miss the march's nearest pass over something
//     standing up off the water (never the road itself) is taken, by how much of the cone it fills (.w 1),
//     and only as far as it is a light (the emitter mask): the sky beyond a deck's edge stays the sky.
//   4 THE EMITTERS. The tap filters the frame's alpha (the emitter mask) with its colour, so a reflected lamp's
//     streak still glows in PSX/Blit's halation, as the lamp does; and an emitter's light is lifted back over
//     the 8-bit clip (_PSXWetSSR2b.x) so that, smeared down a streak, it stays a light.
// ---------------------------------------------------------------------------
float4 _PSXWetSSR2;            // x the film's cone, y a pool's (blur radius per metre of ray), z the stretch down the screen, w 1 = near passes
float4 _PSXWetSSR2b;           // x an emitter's light over the 8-bit frame's clip, z the footprint's half-length at most this
                               // share of the frame's height (y, w unused)
#define SSR2_HMAX      0.03    // the footprint's half-width at most this share of the frame's height
#define SSR2_NEAR_A    4.0     // a near pass shows as far as the emitter mask x this covers its tap (only a light streaks)
#define SSR2_NEAR_G    1.6     // a near pass counts within this many cone half-widths of the ray..
#define SSR2_NEAR_UP   0.25    // ..over a point this many metres above the water's plane..
#define SSR2_NEAR_UPK  0.30    //   ..plus this share of the ray's own height there (the road ahead is not a lamp)

// The rough tap at uv: rH pixels either side across the screen, rV up and down it - ONE gradient tap on the
// HALF-SIZE copy's mip chain (_PSXSSRMips: Unity's GenerateMips costs 0.29 ms on the full 3832 x 2054 frame and
// 0.09 on half of it, r2\a7-a10), which the texture unit's anisotropic filter (the shared sampler's anisoLevel
// follows the stretch, WetSSR2.AnisoLevel; the PC quality level forces anisotropy on) walks down the long axis at
// the mip of the short one (12 explicit trilinear taps were tried on 12-07: wider and softer across, 12 times the
// fetches). The gradients are in uv, so the half size is the same footprint one level down. An emitter's light is
// multiplied back up from the 8-bit frame's clip (_PSXWetSSR2b.x, by the emitter mask the tap filtered): smeared
// down a long streak, a lamp head written at 1.0 would fade to nothing; it stays a light.
float4 SSR2Tap(float2 uv, float rH, float rV)
{
    float2 gx = float2(2.0 * rH / _ScreenParams.x, 0.0), gy = float2(0.0, 2.0 * rV / _ScreenParams.y);
#if defined(UNITY_SEPARATE_TEXTURE_SAMPLER)
    float4 c = _PSXSSRMips.SampleGrad(sampler_PSXSSRColour, uv, gx, gy);
#else
    float4 c = tex2Dgrad(_PSXSSRMips, uv, gx, gy);
#endif
    c.rgb *= 1.0 + (max(_PSXWetSSR2b.x, 1.0) - 1.0) * c.a;
    return c;
}

// SSRMarch, plus how far up the ray it met (m) and that point's eye depth; on a miss, the ray's nearest pass
// over something standing up off the water, weighted by how much of the cone (coneV, per metre) it fills
// (nearPass 1: the caller lets only an emitter show there).
float SSRMarch2(float3 wpos, float3 R, float3 N, float2 fragXY, float coneV, out float2 hitUV, out float hitM, out float hitZ, out float nearPass)
{
    hitUV = float2(0.0, 0.0);
    hitM = 0.0;
    hitZ = 1.0;
    nearPass = 0.0;
    float3 p0 = mul(UNITY_MATRIX_V, float4(wpos + R * SSR_START_M, 1.0)).xyz;
    float3 d = mul((float3x3)UNITY_MATRIX_V, R);
    float len = SSR_MAX_M;
    float nearZ = -_ProjectionParams.y * 1.5;
    if (d.z > 1e-4) len = min(len, (nearZ - p0.z) / d.z);
    if (len <= 0.0) return 0.0;
    float3 p1 = p0 + d * len;
    float4 h0 = mul(UNITY_MATRIX_P, float4(p0, 1.0));
    float4 h1 = mul(UNITY_MATRIX_P, float4(p1, 1.0));
    float k0 = 1.0 / h0.w, k1 = 1.0 / h1.w;
    float2 s0 = h0.xy * k0, s1 = h1.xy * k1;
    float2 ds = s1 - s0;
    float tEnd = 1.0;
    if (ds.x > 1e-6) tEnd = min(tEnd, (1.0 - s0.x) / ds.x);
    else if (ds.x < -1e-6) tEnd = min(tEnd, (-1.0 - s0.x) / ds.x);
    if (ds.y > 1e-6) tEnd = min(tEnd, (1.0 - s0.y) / ds.y);
    else if (ds.y < -1e-6) tEnd = min(tEnd, (-1.0 - s0.y) / ds.y);
    if (tEnd <= 0.0) return 0.0;
    float jitter = frac(52.9829189 * frac(dot(fragXY, float2(0.06711056, 0.00583715))));
    float dt = tEnd / SSR_STEPS;
    float farZ = _ProjectionParams.z * 0.999;
    float tPrev = 0.0, zPrev = 1.0 / k0, tHit = -1.0;
    // the near pass: the water's plane in view space, and a pixel's view-space point from its depth
    // (x = Z (ndc.x + P02) / P00, y = Z (ndc.y + P12) / P11, z = -Z)
    bool nearOn = _PSXWetSSR2.w > 0.5;
    float3 wv = mul(UNITY_MATRIX_V, float4(wpos, 1.0)).xyz;
    float3 nv = mul((float3x3)UNITY_MATRIX_V, N);
    float2 pOff = float2(UNITY_MATRIX_P[0][2], UNITY_MATRIX_P[1][2]);
    float2 pInv = float2(1.0 / UNITY_MATRIX_P[0][0], 1.0 / UNITY_MATRIX_P[1][1]);
    float rise = dot(d, nv);
    float gNear = SSR2_NEAR_G, tNear = -1.0;
    [loop]
    for (int s = 0; s < SSR_STEPS; s++)
    {
        float t = dt * (s + jitter);
        float rayZ = 1.0 / lerp(k0, k1, t);
        float2 sc = lerp(s0, s1, t);
        float seenZ = SSRSeenZ(SSRUV(sc));
        if (rayZ >= seenZ && seenZ < farZ
            && seenZ >= min(zPrev, rayZ) - (SSR_THICK_M + SSR_THICK_K * seenZ))
        {
            tHit = t;
            break;
        }
        // NEAR PASS: the ray is in front of a real surface here (not the sky) - how close it comes to that
        // surface's point, against the cone's half-width that far up the ray; only a point standing up off
        // the water counts (the road ahead, under every grazing ray, would mirror itself)
        if (nearOn && rayZ < seenZ && seenZ < farZ)
        {
            float3 ps = float3((sc + pOff) * pInv * seenZ, -seenZ);
            float3 v = ps - p0;
            float along = max(dot(v, d), 1e-3);
            float g = sqrt(max(dot(v, v) - along * along, 0.0)) / (coneV * along);
            if (g < gNear && dot(ps - wv, nv) > SSR2_NEAR_UP + SSR2_NEAR_UPK * along * rise) { gNear = g; tNear = t; }
        }
        tPrev = t;
        zPrev = rayZ;
    }
    float tUse, cover = 1.0;
    if (tHit >= 0.0)
    {
        // the crossing, by halving the step that found it (SSRMarch's, the cabin's near-occluder rule too)
        bool maskNear = _PSXRainLookOff.z < 0.5 && _PSXCabinSplit < 0.5;
        float lo = tPrev, hi = tHit;
        [unroll]
        for (int r = 0; r < SSR_REFINE; r++)
        {
            float m = 0.5 * (lo + hi);
            float rz = 1.0 / lerp(k0, k1, m);
            float sz = SSRSeenZ(SSRUV(lerp(s0, s1, m)));
            float rlo = 1.0 / lerp(k0, k1, lo);
            bool crossed = rz >= sz && (!maskNear || sz >= min(rlo, rz) - (SSR_THICK_M + SSR_THICK_K * sz));
            if (crossed) hi = m; else lo = m;
        }
        tUse = hi;
    }
    else
    {
        if (tNear < 0.0) return 0.0;
        tUse = tNear;
        cover = exp(-2.0 * gNear * gNear);
        nearPass = 1.0;
    }
    hitUV = SSRUV(lerp(s0, s1, tUse));
    float2 e = min(hitUV, 1.0 - hitUV);
    float conf = saturate(min(e.x, e.y) / SSR_EDGE);
    float u = tUse * k1 / lerp(k0, k1, tUse);
    conf *= 1.0 - smoothstep(SSR_FADE_FROM, 1.0, u * len / SSR_MAX_M);
    hitM = u * len + SSR_START_M;
    hitZ = 1.0 / lerp(k0, k1, tUse);
    return conf * cover;
}
#endif

fixed4 fragSSR(v2f_ssr i) : SV_Target
{
    // this pixel in the frame's copies
    float2 pix = i.pos.xy / _ScreenParams.xy;
    // 1 - the depth test the hardware is not doing
    float ownZ = -mul(UNITY_MATRIX_V, float4(i.wpos, 1.0)).z;
    if (ownZ > SSRSeenZ(pix) * (1.0 + SSR_SELF_K) + SSR_SELF_M) discard;

    // 2 - how much of this pixel is mirror
    float nl2 = dot(i.wnrm, i.wnrm);
    float3 N = nl2 > 1e-8 ? i.wnrm * rsqrt(nl2) : float3(0, 1, 0);
    float3 toEye = _WorldSpaceCameraPos - i.wpos;
    float eyeDist = length(toEye);
    float3 V = toEye / max(eyeDist, 1e-4);
    PSXSnowTrack = PSXSnowTrackOf(_RoadLane, _RoadLane2, i.uv.xy);   // (snowcar2: slush where the first pass lays it)
    // (RAIN 2: the first pass's pools and rings, found the same way)
    if (_PSXShower.x > 0.5) PSXShowerAt(_PSXRain2CoverTex, i.wpos);
    if (_PSXRain2.x > 0.5) PSXRain2At(_Wet * _PSXWetness, i.wpos, N, eyeDist, i.uv);
    float w = PSXWetAmount(_Wet * _PSXWetness, N, i.wpos, eyeDist) * PSXWetGloss(i.wpos) * PSXWetFilm();   // (a damp road mirrors no tree)
    float k =PSXWetFresnelAt(N, V, eyeDist) * w * (1.0 - i.fog) * _PSXSSRParams.x;
    if (k < SSR_MIN_K) discard;

    // 3 - what the mirrored ray meets
    float3 Nw = N;
    if (_PSXRain2.x > 0.5) Nw = PSXRain2Normal(N);
    float3 R = reflect(-V, Nw);
#ifdef PSX_WETSSR2
    // (wet-ssr2) the cone: the film's, or a standing pool's (RAIN 2's); long down the screen at a grazing look
    float pool = _PSXRain2.x > 0.5 ? PSXR2Pool : 0.0;
    float coneH = lerp(_PSXWetSSR2.x, _PSXWetSSR2.y, saturate(pool));
    float coneV = coneH * (1.0 + (max(_PSXWetSSR2.z, 1.0) - 1.0) * (1.0 - saturate(dot(N, V))));
    float2 hitUV;
    float hitM, hitZ, nearPass;
    float conf = SSRMarch2(i.wpos, R, N, i.pos.xy, coneV, hitUV, hitM, hitZ, nearPass);
    if (conf <= 0.0) discard;
    // the footprint where it met: the cone's half-width and half-length there, in the frame's pixels
    float ppm = 0.5 * _ScreenParams.y * abs(UNITY_MATRIX_P[1][1]) / max(hitZ, 0.05);
    float rH = clamp(coneH * hitM * ppm, 0.5, SSR2_HMAX * _ScreenParams.y);
    float rV = clamp(coneV * hitM * ppm, rH, max(_PSXWetSSR2b.z, SSR2_HMAX) * _ScreenParams.y);
#else
    float2 hitUV;
    float conf = SSRMarch(i.wpos, R, i.pos.xy, hitUV);
    if (conf <= 0.0) discard;
#endif

    // 4 - the world for the sky, as far as the march is sure of it. The
    // frame's alpha is the emitter mask (PSXTone.cginc): a lit window met in
    // the water is a light in the water.
#ifdef PSX_WETSSR2
    fixed4 base = UNITY_SAMPLE_TEX2D_LOD(_PSXSSRColour, pix, 0.0);
#else
    fixed4 base = tex2Dlod(_PSXSSRColour, float4(pix, 0.0, 0.0));
#endif
#ifdef PSX_WETSSR2
    // (wet-ssr2) the rough tap of the mip chain: 2 rH across, 2 rV down (colour and emitter alpha); a near pass
    // shows only as far as it is a light
    float4 met = SSR2Tap(hitUV, rH, rV);
    if (nearPass > 0.5)
    {
        conf *= saturate(SSR2_NEAR_A * met.a);
        if (conf <= 0.0) discard;
    }
#else
    fixed4 met = tex2Dlod(_PSXSSRColour, float4(hitUV, 0.0, 0.0));
#endif
  #ifdef CLT_AIR
    float3 sky = PSXWetSkyCity(R, PSXAdaptGain(), _PSXLightDir.xz);
  #else
    float3 sky = PSXWetSky(R, PSXAdaptGain());
  #endif
    // (night-r1, wetspecocc) the sky as the first pass laid it down: scaled by the same visibility (the same map,
    // the same baked share), so the trade is exact; on a miss the fragment is discarded above and that sky stays
    if (PSX_R1_WSO)
    {
        float soStr = _PSXSkyParams.x > 0.001 ? _PSXSkyParams.x : (_PSXWetSOMap > 0.5 ? 1.0 : 0.0);
        float vis = PSXSkyOpenSoft(i.wpos, N, 0.0, soStr, _PSXWetSO.z, _PSXWetSO.w);
    #ifdef PSX_SKYVIS
        vis = min(vis, i.sky);
    #endif
        sky *= PSXWetSpecOcc(vis, N, V, R);
    }
    float kk = k * conf;
    float3 col = max(base.rgb + (met.rgb - sky) * kk, 0.0);
    return fixed4(col, saturate(base.a + met.a * kk));
}

#endif
