// THE SUN'S SHADOW MAP, the receiving side - the open sky overhead - and the
// sun in the haze (the DAY PASS, 2026-09-21).
//
// The owner, with five daylight frames of Forza Horizon: improved lighting
// "during morning, day, and afternoon. Basically, when headlights and street
// lights are not the major driving factors of the lighting." Those frames were
// MEASURED (tools/day/day_stats.py holds the numbers), and what daylight is
// made of in them is four things this renderer had none of:
//
//   * THINGS CAST SHADOWS. The road in the sun against the road in a car's
//     shadow is 3.5 to 1 in linear light, and the shadow is BLUE - it is lit
//     by the sky alone - where the sunlit tarmac is neutral-warm. Here the
//     sun was a per-vertex lambert and nothing else: a road beside a tower or
//     under a bridge was lit exactly like one in a field.
//   * UNDER A ROOF THERE IS NO SKY EITHER. Deep in a tunnel the wall is 24
//     times darker than the day outside; under a gallery the road between
//     the shafts of light is 18 times darker than in them. A shadow map from
//     the sun cannot say that - shade from a tower still has the whole sky
//     over it - so there is a SECOND, smaller map, looking straight down,
//     that says whether anything is overhead, and the AMBIENT answers to it.
//   * UNDER A TREE THE LIGHT IS DAPPLED. The avenue frame's road is coins of
//     sun on shade. The map keeps TWO depths a texel - the first solid thing
//     and the first leaf - and where only leaves are in the way the sun is
//     not blocked but PATTERNED, by a noise fixed to the world, so the coins
//     stay put on the road as the car drives over them.
//   * THE HAZE IS BRIGHTEST TOWARD THE SUN. The far hills under a low sun
//     measure 0.93 where the near ones are 0.45 and the sky 40 degrees round
//     is 0.53: distance does not fade to one colour, it fades to a colour
//     that depends on which way you are looking. PSXFogTowardSun below.
//
// (The fifth thing - the sun having a colour and a face square-on to it being
// brighter than one half turned away - is PSX/Lit's shoulder, in that file.)
//
// THE MAPS. SunShadows.cs draws the casters near the camera into two square
// RGBA8 textures through PSX/ShadowCaster, which packs two 16-bit ray depths a
// texel (see that file for why not a depth buffer, and why two): the first
// SOLID surface in r,g and the first LEAF in b,a. The sun's map is read with the four texels round the
// point compared and blended by where the point falls between them: the
// hardware cannot filter a packed number, and an unfiltered map is a staircase
// down the edge of every shadow. The sky's map is read once: it is 35 cm a
// texel under a 240-line frame, and what it draws is the soft edge of "under
// something", which nobody sees the steps of.
//
// EVERY NUMBER IS OFF WHEN NOBODY SET IT. The strengths are 0 in any scene that
// never applied an hour (every interior), and at dusk and at night - and at 0
// each function returns 1 before it reads anything, on a branch that is the
// same for every pixel of a frame.
//
// Include AFTER the including shader has declared _PSXLightDir.
#ifndef PSX_SUN_SHADOW_INCLUDED
#define PSX_SUN_SHADOW_INCLUDED

// THE SAMPLER BUDGET (12-07, coordinator): a D3D11 pixel shader has 16 sampler states, and PSX/Lit's HD rock face
// (PSX_HD PSX_ROCKFACE) went over when bridge shade 3 added _PSXSkyOpenMap (PC103: the variant shipped uncompiled
// through PC105). The four maps here are all point-filtered, clamped, without mips (SunShadows: packed numbers that
// no filter may blend) and only ever read at LOD 0, so on D3D one inline point-clamp sampler serves all four - the
// same texels as their own four samplers, three sampler states fewer in every shader that reads them
// (Editor/SamplerBudgetCheck.cs). Elsewhere each keeps its own sampler2D, as before - and so does a shader that
// defines PSX_SHADOWMAP_COMBINED first (PSX/ShadowCaster's SKYOPEN pass, which hands its own sampler2D _MainTex,
// the sky map blitted, to PSXSkyOpenPrep).
#if (defined(SHADER_API_D3D11) || defined(SHADER_API_D3D12)) && !defined(PSX_SHADOWMAP_COMBINED)
Texture2D _PSXShadowMap, _PSXSkyMap, _PSXCarShadowMap, _PSXSkyOpenMap;
SamplerState psx_point_clamp_sampler;
#define PSX_SHADOWMAP_T Texture2D
#define PSX_SHADOWMAP_LOD0(map, uv) map.SampleLevel(psx_point_clamp_sampler, uv, 0.0)
#else
sampler2D _PSXShadowMap, _PSXSkyMap, _PSXCarShadowMap, _PSXSkyOpenMap;
#define PSX_SHADOWMAP_T sampler2D
#define PSX_SHADOWMAP_LOD0(map, uv) tex2Dlod(map, float4(uv, 0.0, 0.0))
#endif
// World -> each map: xy the texel (0..1), z the ray depth (0..1).
float4x4 _PSXShadowMatrix;
float4x4 _PSXSkyMatrix;
// x = strength 0..1 (0 = off), y = the map's resolution in texels,
// z = the normal offset in METRES for a face edge-on to the rays,
// w = the constant depth bias, in ray-depth units.
float4 _PSXShadowParams;
float4 _PSXSkyParams;
// THE CARS' OWN MAP (SunShadows.Cars.cs, 2026-10-15): the nearest cars, and
// nothing else, down the same rays at 3.9 cm a texel (5.5 on a touch device),
// so a car's shadow is its silhouette and not the big map's 17.6 cm lozenge.
// Those cars are left out of the big map. Same packing, same params layout.
// (_PSXCarShadowMap is declared with the others at the top: the sampler budget)
float4x4 _PSXCarShadowMatrix;
float4 _PSXCarShadowParams;
// x = the depth bias for a receiver that is not PSX/Lit (a car's paint), in
// ray units: 0.45 m. A car does not shade ITSELF from this map - at 3.9 cm a
// texel its own trunk lip cut a staircase into its rear bumper's highlight -
// but a car beside it, a metre or more along the ray, still does.
// y = one texel of this map in ray units (the world receiver's slope bias).
// z, w = one metre in ray units of the cars' map and of the sun's map.
float4 _PSXCarShadowBias;
// 1 = nine texels round the point in place of four (carshade-1223, SunShadows.SoftCarEdge; his PC138B at noon: the edge of the
// shadow under the car a staircase of 4 cm steps). Four blend over ONE texel, and an edge that crosses the texels at a slant
// is then a row of steps at any size of screen over 480 lines. Nine, weighted by a round bump of a texel and a half
// (the quadratic B-spline), blend over three. The texels are 2 cm then, not 4 (SunShadows.CarResolutionFine): a line, 4 cm soft.
float _PSXCarShadowSoft;
// NO CAR SHADES ITSELF (cars4, 12-23: a row of slanted teeth along the 22B's
// rear bumper). x above keeps a car's paint clear of what is under 0.45 m up
// the ray, and a boot lid, a wing or a roof is further than that from the
// bumper it stands over: its edge came back at 3.9 cm a texel, one step every
// 20 cm. So the paint says how far up the ray its own body reaches (metres;
// PSXCarOwnReach there) and nothing nearer than that shades it. Another car, a wall
// or a bridge is further away and shades it as before. 0 = not a car's body.
static float psxCarOwnReach = 0.0;
// (trunkline-1224) A LEAF'S EDGE ON BARK IS NOT A RULER'S. The stages' mesh trees cast nothing: their old cards stand in in both
// maps (SunShadows.ShadowStandIns), and one card of each lies LEVEL in the crown. Every trunk inside such a card's square, its own or
// a neighbour's, was cut by the card's plane: shade under it, sun over it, a line as straight as a ruler (Lake Lure 8,694 m, noon).
// PSX/Lit sets these two on a stage tree's bark, in metres along the ray: how much nearer to or further from the light this point is
// taken to be when it is asked against the LEAVES (never against a solid), and over how many metres the answer goes from lit to
// shaded. 0 = asked as everywhere else, a plain compare; no other shader sets them, so nothing else changes.
static float psxLeafShift = 0.0, psxLeafSoft = 0.0;
// 1 = no leaf before ray depth z in this texel (leafZ), 0 = one is; perM = one metre in the map's ray units.
float PSXLeafClear(float z, float leafZ, float perM)
{
    return psxLeafSoft > 0.0 ? saturate(0.5 + ((leafZ - z) / max(perM, 1e-6) + psxLeafShift) / psxLeafSoft) : step(z, leafZ);
}
// rgb = what the haze gains looking straight at the sun (linear),
// a = how tight that glow is (the exponent). Alpha under 1 = off.
float4 _PSXFogSun;

// How much of a map's rim fades it out, as 1/width: 12.5 is the outer 8%. Past
// the rim there is no information, and no information is lit - but a shadow
// must not END at a line on the road, so it fades to lit instead.
#define PSX_SHADOW_RIM     12.5
// THE DAPPLE under leaves. Two octaves of value noise on world XZ, cells 2.2 m
// and 0.9 m; the sun comes through where the noise is over LO (all of it by
// HI). The first cut, 0.50 / 0.60, let it through over 38% of the ground (the
// avenue frame); under GT4 Trial Mountain's tunnel of trees the floor is
// mostly shade with a few hard coins of sun, and the owner chose "less sun
// through the leaves" (2026-10-15): 0.62 / 0.69 lets it through over about a
// SIXTH (0.17, measured over 400k world points of this very noise). The coins
// stay whole - inside one the sun is all there - there are just fewer, and
// smaller. MEAN is that sixth, so the far pattern fades to the same light.
// Past FADE_M the pattern is under a pixel at 240 lines and would shimmer, so
// it goes to its mean. A cutout receiver (a tree card, a fence) is not
// dappled at all (`leaf` below), so the trees themselves are not darkened.
#define PSX_DAPPLE_SCALE   0.45
#define PSX_DAPPLE_LO      0.62
#define PSX_DAPPLE_HI      0.69
#define PSX_DAPPLE_MEAN    0.17
#define PSX_DAPPLE_FADE_M  70.0
// What is left of the AMBIENT with a solid roof overhead, and how much of a
// roof a tree's crown is. 0.22: the tunnel frame's 24 to 1 is a camera
// exposed for the dark, and the game does not re-expose - 0.22 of a 0.2
// ambient against a sunlit 1.2 is 27 to 1 in the light, which the film
// grade's lifted floor then shows as about 3 to 1 on the screen.
#define PSX_SKY_ROOFED     0.22
#define PSX_SKY_LEAVES     0.55

// A sine-free hash (Dave Hoskins' hash12) - sin() of a large world coordinate
// loses its fraction on a mobile GPU - and value noise on it. PSX/Lit has the
// same pair for its puddles; these are named apart so both can be included.
float PSXShadeHash(float2 p)
{
    float3 p3 = frac(p.xyx * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

float PSXShadeNoise(float2 p)
{
    float2 c = floor(p);
    float2 f = p - c;
    float2 s = f * f * (3.0 - 2.0 * f);
    float a = PSXShadeHash(c);
    float b = PSXShadeHash(c + float2(1.0, 0.0));
    float d = PSXShadeHash(c + float2(0.0, 1.0));
    float e = PSXShadeHash(c + float2(1.0, 1.0));
    return lerp(lerp(a, b, s.x), lerp(d, e, s.x), s.y);
}

// One texel of a map: x = the first SOLID surface's ray depth, y = the first
// LEAF's. (A cleared texel is white and decodes to just past 1: nothing there.)
float2 PSXShadowTexel(PSX_SHADOWMAP_T map, float2 uv)
{
    float4 e = PSX_SHADOWMAP_LOD0(map, uv);
    return float2(dot(e.rg, float2(1.0, 1.0 / 255.0)), dot(e.ba, float2(1.0, 1.0 / 255.0)));
}

// How much sun one texel lets through to depth z: none if something solid is
// in front; else `throughLeaves` if leaves are; else all of it.
float PSXShadowTap(float2 uv, float z, float throughLeaves, float perM)
{
    float2 t = PSXShadowTexel(_PSXShadowMap, uv);
    return step(z, t.x) * lerp(throughLeaves, 1.0, PSXLeafClear(z, t.y, perM));
}

// How much sun one texel of the car map lets through to depth z: a car's
// cutouts (b,a) are as solid as its solids (r,g) - there are no leaves here.
float PSXCarShadowTap(float2 uv, float z)
{
    float2 t = PSXShadowTexel(_PSXCarShadowMap, uv);
    return step(z, min(t.x, t.y));
}

// 1 = no car in the way of the sun, 0 = in a car's shadow. Outside the car
// map's box there is nothing to say (those cars are in the big map). Read with
// the four texels round the point, as the big map is: at 3.9 cm a texel the
// edge is a pixel or two at 480 lines - hard, the way GT's is.
float PSXCarShadow(float3 wpos, float3 N)
{
    float strength = _PSXCarShadowParams.x;
    if (strength <= 0.001) return 1.0;
    float3 L = normalize(_PSXLightDir.xyz);
    float ndl = saturate(dot(N, L));
    // PSX/Lit says it is the WORLD (#define PSX_WORLD_RECEIVER before the
    // include): the road, a wall, a verge are never in this map, so they
    // need next to no offset - and an offset shortens a long shadow (lifting
    // the road 6 cm takes half a metre off a dawn shadow's tip).
    // Its one PSX/Lit surface that IS in this map - a cockpit's dash, under
    // its own car - takes a slope-scaled bias (a texel per unit of the
    // face's tangent to the rays, up to one and a half), which near a caster is a few
    // centimetres and on the open road changes nothing.
#ifdef PSX_WORLD_RECEIVER
    float offsetM = _PSXCarShadowParams.z * 0.33;
    float tanL = min(sqrt(1.0 - ndl * ndl) / max(ndl, 1e-3), 1.5);
    float bias = _PSXCarShadowParams.w + _PSXCarShadowBias.y * tanL;
#else
    float offsetM = _PSXCarShadowParams.z;
    float bias = max(_PSXCarShadowBias.x, psxCarOwnReach * _PSXCarShadowBias.z);
#endif
    float3 p = wpos + N * (offsetM * sqrt(1.0 - ndl * ndl));
    float3 s = mul(_PSXCarShadowMatrix, float4(p, 1.0)).xyz;
    float2 fromMid = abs(s.xy - 0.5) * 2.0;
    if (max(fromMid.x, fromMid.y) >= 1.0 || s.z >= 1.0 || s.z <= 0.0) return 1.0;
    float res = _PSXCarShadowParams.y;
    float2 t = s.xy * res - 0.5;
    float2 f = frac(t);
    float2 uv0 = (floor(t) + 0.5) / res;
    float step1 = 1.0 / res;
    float z = s.z - bias;
    [branch] if (_PSXCarShadowSoft > 0.5)
    {
        float2 mid = floor(s.xy * res), g = s.xy * res - mid;   // (0..1 across the texel the point is in)
        float3 wx = float3(0.5 * (1.0 - g.x) * (1.0 - g.x), 0.75 - (g.x - 0.5) * (g.x - 0.5), 0.5 * g.x * g.x);
        float3 wy = float3(0.5 * (1.0 - g.y) * (1.0 - g.y), 0.75 - (g.y - 0.5) * (g.y - 0.5), 0.5 * g.y * g.y);
        float2 c = (mid + 0.5) / res;
        float3 r0 = float3(PSXCarShadowTap(c + float2(-step1, -step1), z), PSXCarShadowTap(c + float2(0.0, -step1), z), PSXCarShadowTap(c + float2(step1, -step1), z));
        float3 r1 = float3(PSXCarShadowTap(c + float2(-step1, 0.0), z), PSXCarShadowTap(c, z), PSXCarShadowTap(c + float2(step1, 0.0), z));
        float3 r2 = float3(PSXCarShadowTap(c + float2(-step1, step1), z), PSXCarShadowTap(c + float2(0.0, step1), z), PSXCarShadowTap(c + float2(step1, step1), z));
        return lerp(1.0, dot(wy, float3(dot(r0, wx), dot(r1, wx), dot(r2, wx))), strength);
    }
    float s00 = PSXCarShadowTap(uv0, z);
    float s10 = PSXCarShadowTap(uv0 + float2(step1, 0.0), z);
    float s01 = PSXCarShadowTap(uv0 + float2(0.0, step1), z);
    float s11 = PSXCarShadowTap(uv0 + float2(step1, step1), z);
    float lit = lerp(lerp(s00, s10, f.x), lerp(s01, s11, f.x), f.y);
    return lerp(1.0, lit, strength);
}

// 1 = in the sun, 0 = in shadow, for a world point with unit normal N, seen
// from eyeDist metres away. `leaf` is 1 when the RECEIVER is itself a cutout -
// a tree card, a fence - and then leaves do not shade it at all, from either
// map: a crown is two crossed cards standing in each other's shadow, the
// dapple is a pattern on the GROUND (on an upright card it would be stripes),
// and a tree lit the way it always was is the tree the owner signed off.
// Solid things still shade it: a tree behind a tower is in the tower's shadow.
// carVis (out) is the cars' map's own answer, for PSXCarAmbientKeep.
float PSXSunShadowCar(float3 wpos, float3 N, float eyeDist, float leaf, out float carVis)
{
    carVis = 1.0;
    float strength = _PSXShadowParams.x;
    if (strength <= 0.001) return 1.0;
    // The nearest cars' shadows come from their own map; the nearer of the
    // two answers wins (min, not a product: two shadows overlapping are not
    // darker than either).
    float car = PSXCarShadow(wpos, N);
    carVis = car;

    // THE NORMAL OFFSET. One texel of the map covers more and more ray depth
    // the more edge-on a face is to the sun - a road at sunset changes depth
    // by ten texel-widths across one texel - so a plain depth compare shadows
    // a face with itself in stripes ("acne"). Moving the point being tested
    // off the face along its own normal, further the more edge-on it is,
    // lifts it clear of its own texels; a fixed bias big enough to do the
    // same job would float every shadow a metre off its caster.
    float3 L = normalize(_PSXLightDir.xyz);
    float ndl = saturate(dot(N, L));
    float3 p = wpos + N * (_PSXShadowParams.z * sqrt(1.0 - ndl * ndl));

    float3 s = mul(_PSXShadowMatrix, float4(p, 1.0)).xyz;
    float2 fromMid = abs(s.xy - 0.5) * 2.0;
    float rim = saturate((1.0 - max(fromMid.x, fromMid.y)) * PSX_SHADOW_RIM);
    if (rim <= 0.0 || s.z >= 1.0 || s.z <= 0.0) return car;

    // The coins of light, fixed to the world. Worked out whether or not
    // there are leaves overhead: it is two noise lookups, and a branch on a
    // texture read would cost more than it saved.
    float2 q = wpos.xz * PSX_DAPPLE_SCALE;
    float n = PSXShadeNoise(q) * 0.6 + PSXShadeNoise(q * 2.37 + 11.3) * 0.4;
    float dapple = smoothstep(PSX_DAPPLE_LO, PSX_DAPPLE_HI, n);
    dapple = lerp(dapple, PSX_DAPPLE_MEAN, saturate(eyeDist / PSX_DAPPLE_FADE_M));
    dapple = max(dapple, leaf);

    float res = _PSXShadowParams.y;
    float2 t = s.xy * res - 0.5;
    float2 f = frac(t);
    float2 uv0 = (floor(t) + 0.5) / res;
    float step1 = 1.0 / res;
    float z = s.z - max(_PSXShadowParams.w, psxCarOwnReach * _PSXCarShadowBias.w);
    float perM = length(float3(_PSXShadowMatrix[2][0], _PSXShadowMatrix[2][1], _PSXShadowMatrix[2][2]));
    float s00 = PSXShadowTap(uv0, z, dapple, perM);
    float s10 = PSXShadowTap(uv0 + float2(step1, 0.0), z, dapple, perM);
    float s01 = PSXShadowTap(uv0 + float2(0.0, step1), z, dapple, perM);
    float s11 = PSXShadowTap(uv0 + float2(step1, step1), z, dapple, perM);
    float lit = lerp(lerp(s00, s10, f.x), lerp(s01, s11, f.x), f.y);
    return min(lerp(1.0, lit, strength * rim), car);
}

float PSXSunShadow(float3 wpos, float3 N, float eyeDist, float leaf)
{
    float carVis;
    return PSXSunShadowCar(wpos, N, eyeDist, leaf, carVis);
}

// THE GT FLOOR UNDER A CAR'S SHADOW (2026-10-15). A car's shadow takes the
// SUN away, and that is all a shadow does - which on flat ground under a low
// sun is next to nothing: the dawn light's 6 degrees puts a tenth of the sun
// on the road, the sky's ambient is the rest, and the car's long shadow was
// there and could not be seen (the film grade's lifted floor halves what
// contrast there is). GT4's car shadow is the same dark at every hour; it is
// what sets the car ON the road. So inside a CAR's shadow (the cars' map
// only - a tree's shadow is untouched) the ambient goes too, as far as it
// takes for the shade to be 1/PSX_CAR_SHADE_RATIO of the light beside it,
// never under PSX_CAR_SHADE_MIN of the ambient, and only on a face the sun
// is on (a wall turned away from the sun is not "in" a shadow). Where the
// sun alone already makes that contrast (a clear noon: 5.5 to 1 on the deck
// the fill was tuned against) nothing changes. amb and sun are the
// receiver's own lighting terms, before its texture.
#define PSX_CAR_SHADE_RATIO 4.0
#define PSX_CAR_SHADE_MIN   0.35
float PSXCarAmbientKeep(float carVis, float3 amb, float3 sun, float3 N)
{
    if (carVis >= 0.999) return 1.0;
    const float3 Y = float3(0.30, 0.59, 0.11);
    float a = max(dot(amb, Y), 1e-4);
    float keep = clamp((a + dot(sun, Y)) / (PSX_CAR_SHADE_RATIO * a), PSX_CAR_SHADE_MIN, 1.0);
    float ndl = saturate(dot(N, normalize(_PSXLightDir.xyz)));
    keep = lerp(1.0, keep, smoothstep(0.0, 0.08, ndl));
    return lerp(keep, 1.0, carVis);
}

// UNDER A BRIDGE IS NOT A TUNNEL (bridgeshade 12-06, BridgeShade.cs; LAB row
// "bridgeshade"). The owner, on a ramp deck under a flyover: "Shouldn't be
// lighter. Should be same as bridges, but with a potential shadow on it from
// above bridge." The roof term above was written for a tunnel, and it took
// the sky from every point with ANYTHING over it: a narrow deck 6 m up took
// 78% of the ambient off the deck under it - a hard-edged zone of its own,
// apart from the sun's shadow (which a low sun throws metres away from it).
// _PSXBridgeShade 1 (NEW): a roof takes the sky only as far as the point is
// ENCLOSED - a ring of _PSXBridgeTaps taps of the sky map round the point,
// at the roof's own height above it times _PSXBridgeRingK (so the ring
// looks out at a fixed angle, ~27 degrees over the horizon at 2), held to
// _PSXBridgeRingMin.._PSXBridgeRingMax metres. Each tap asks: is something
// over the point's height there? The share of taps closed, through
// smoothstep(_PSXBridgeDarkFrom, _PSXBridgeDarkFull), takes the ambient from
// _PSXBridgeOpenKeep down to PSX_SKY_ROOFED. A deck over a road has open sky
// either side of it: little closes. A tunnel is closed all round: as dark as
// it was. _PSXBridgeOpenKeep is the ambient kept under an open-sided roof
// (1 = exactly a cast shadow's). One float global each (BridgeShade.cs sets
// the defaults; the picture tool's g:<name>:<value> flips any of them).
float _PSXBridgeShade;      // 0 OLD, 1 NEW
float _PSXBridgeOpenKeep;   // ambient kept under an open-sided roof
float _PSXBridgeDarkFrom;   // closed share where the tunnel dark starts
float _PSXBridgeDarkFull;   // closed share where it is all PSX_SKY_ROOFED
float _PSXBridgeTaps;       // ring taps, 4..12
float _PSXBridgeRingK;      // ring radius / the roof's height over the point
float _PSXBridgeRingMin;    // ring radius, metres, at least
float _PSXBridgeRingMax;    // and at most
float _PSXShadeHue;         // how much of the lit hue a shaded point keeps (0..1)
float _PSXBridgeStep;       // (2) march step, metres
float _PSXBridgeNear;       // (2) open both ways this near = fully through
float _PSXBridgeFar;        // (2) march reach; open both ways no nearer = not through
float _PSXBridgeGain;       // (2) through share -> open
float _PSXBridgeMouthFar;   // (2) one-way open within this = mouth light
float _PSXBridgeMouthGain;  // (2) mouth share -> open
// 1 where nothing solid is over (wpos's ray depth z) at map uv, else 0.
float PSXSkyClosedAt(float2 uv, float z)
{
    float2 t = PSXShadowTexel(_PSXSkyMap, uv);
    return 1.0 - step(z, t.x);
}

// 1 where something solid in this packed map is over ray depth z at uv.
float PSXSkyClosedIn(PSX_SHADOWMAP_T map, float2 uv, float z)
{
    float2 t = PSXShadowTexel(map, uv);
    return 1.0 - step(z, t.x);
}

// (bridgeshade 2) the open share for a receiver at ray depth z under map texel uv (see PSXSkyOpen): 0 = a bore's
// middle, 1 = an open-sided roof. uvPerM = map uv a metre.
float PSXSkyMarchOpen(PSX_SHADOWMAP_T map, float2 uv, float z, float uvPerM)
{
        float stepM = max(_PSXBridgeStep, 0.5);
        float farM = max(_PSXBridgeFar, stepM);
        float dk[8];
        float mouth = 0.0;
        [unroll] for (int k = 0; k < 8; k++)
        {
            float a = k * 0.78539816;
            float2 dir = float2(cos(a), sin(a)) * uvPerM;
            float d = farM * 2.0;
            float prev = 0.0;
            [loop] for (float r = stepM * 0.5; r <= farM; r += stepM)
            {
                if (PSXSkyClosedIn(map, uv + dir * r, z) < 0.5)
                {
                    float lo = prev, hi = r;
                    float m = (lo + hi) * 0.5;
                    if (PSXSkyClosedIn(map, uv + dir * m, z) < 0.5) hi = m; else lo = m;
                    m = (lo + hi) * 0.5;
                    if (PSXSkyClosedIn(map, uv + dir * m, z) < 0.5) hi = m; else lo = m;
                    d = (lo + hi) * 0.5;
                    break;
                }
                prev = r;
            }
            dk[k] = d;
            mouth += saturate(1.0 - d / max(_PSXBridgeMouthFar, 0.5));
        }
        float through = 0.0;
        float span = max(farM - _PSXBridgeNear, 0.5);
        [unroll] for (int j = 0; j < 4; j++)
            through += min(saturate((farM - dk[j]) / span), saturate((farM - dk[j + 4]) / span));
    return saturate(max(through * 0.25 * _PSXBridgeGain, mouth * 0.125 * _PSXBridgeMouthGain));
}

// (bridgeshade 3) THE SAME, ONCE A SKY-MAP TEXEL: PSX/ShadowCaster's SKYOPEN pass runs this over the whole sky map
// when it is redrawn (SunShadows), into _PSXSkyOpenMap. The receiver is not known there, so it is taken
// _PSXSkyPrep.z metres under the texel's top surface (a road under a deck, a bore's floor under its hill): a tap is
// closed if its own top stands higher than that. x = map uv a metre, y = ray depth a metre.
float4 _PSXSkyPrep;
float PSXSkyOpenPrep(PSX_SHADOWMAP_T map, float2 uv)
{
    float2 c = PSXShadowTexel(map, uv);
    if (c.x >= 0.999) return 1.0;
    return PSXSkyMarchOpen(map, uv, c.x + _PSXSkyPrep.y * _PSXSkyPrep.z, _PSXSkyPrep.x);
}
// (_PSXSkyOpenMap is declared with the others at the top: the sampler budget)
// How much of the AMBIENT a world point keeps: 1 under open sky, down to
// PSX_SKY_ROOFED with a roof over it, partway under a tree.
// (night-r1 12-07, wetspecocc) the same answer at a given strength: the wet road's mirror reads the map at an hour
// whose ambient takes none of it (SunShadows draws it then for the mirror alone, _PSXSkyParams.x 0). PSXSkyOpen is
// this at the ambient's own strength, the code it always was.
float PSXSkyOpenS(float3 wpos, float3 N, float leaf, float strength)
{
    if (strength <= 0.001) return 1.0;
    // The rays come straight down, so "edge-on" is how far N is from vertical:
    // a wall is moved out from under its own coping, a road is not moved.
    float3 p = wpos + N * (_PSXSkyParams.z * sqrt(saturate(1.0 - N.y * N.y)));
    float3 s = mul(_PSXSkyMatrix, float4(p, 1.0)).xyz;
    float2 fromMid = abs(s.xy - 0.5) * 2.0;
    float rim = saturate((1.0 - max(fromMid.x, fromMid.y)) * PSX_SHADOW_RIM);
    if (rim <= 0.0 || s.z >= 1.0 || s.z <= 0.0) return 1.0;
    float2 t = PSXShadowTexel(_PSXSkyMap, s.xy);
    float z = s.z - _PSXSkyParams.w;
    float roofed = PSX_SKY_ROOFED;
    // (bridgeshade) only with a roof straight over: a uniform switch, then a
    // branch that is coherent over a roof's footprint
    // Only on a full-sun day (the sun map at over half strength): in Fog the sun map runs at 0.2 and the
    // shade there is the hour's own, unchanged.
    if (_PSXBridgeShade > 2.5 && _PSXShadowParams.x > 0.5 && z > t.x)
    {
        // (bridgeshade 3) v2's answer for this texel, worked out once per sky-map redraw: ONE point tap
        roofed = lerp(PSX_SKY_ROOFED, _PSXBridgeOpenKeep, PSX_SHADOWMAP_LOD0(_PSXSkyOpenMap, s.xy).r);
    }
    else if (_PSXBridgeShade > 1.5 && _PSXShadowParams.x > 0.5 && z > t.x)
    {
        // (bridgeshade 2, 12-06 follow-up) HOW FAR TO OPEN SKY, in 8 directions: march the sky map out from
        // the point (_PSXBridgeStep metres a tap, to _PSXBridgeFar) and, at the first tap with nothing over the
        // point's height, halve the last step twice - so the distance is continuous as the point moves, and
        // the shade under a roof changes smoothly (no bands at a mouth). Two answers:
        //   THROUGH: on each of the 4 axes, open both ways within _PSXBridgeNear.._PSXBridgeFar (the lesser
        //   of the two ends): a bridge, however wide, has daylight at both ends; a bore 80 m+ long has not.
        //   MOUTH: open one way within _PSXBridgeMouthFar: the light reaching into a bore from its mouth.
        // open = max(through x _PSXBridgeGain, mouth x _PSXBridgeMouthGain), and the sky kept goes from
        // PSX_SKY_ROOFED (open 0: a bore's middle, as before) to _PSXBridgeOpenKeep (open 1).
        float uvPerM = length(float3(_PSXSkyMatrix[0][0], _PSXSkyMatrix[0][1], _PSXSkyMatrix[0][2]));
        float open = PSXSkyMarchOpen(_PSXSkyMap, s.xy, z, uvPerM);
        roofed = lerp(PSX_SKY_ROOFED, _PSXBridgeOpenKeep, open);
    }
    // (bridgeshade 1, the first cut: _PSXBridgeShade 1) a ring of taps at the roof's height x _PSXBridgeRingK
    else if (_PSXBridgeShade > 0.5 && _PSXShadowParams.x > 0.5 && z > t.x)
    {
        // the roof's height over the point, metres: the sky matrix's z row
        // is 1/(the column's length) a metre, its x row 1/(the square's side)
        float zPerM = length(float3(_PSXSkyMatrix[2][0], _PSXSkyMatrix[2][1], _PSXSkyMatrix[2][2]));
        float hM = (z - t.x) / max(zPerM, 1e-6);
        float rM = clamp(hM * _PSXBridgeRingK, _PSXBridgeRingMin, _PSXBridgeRingMax);
        // metres to map uv: the matrix's x row
        float uvPerM = length(float3(_PSXSkyMatrix[0][0], _PSXSkyMatrix[0][1], _PSXSkyMatrix[0][2]));
        float rUV = rM * uvPerM;
        int n = (int)clamp(_PSXBridgeTaps, 4.0, 12.0);
        float closed = 0.0;
        [loop] for (int k = 0; k < 12; k++)
        {
            if (k >= n) break;
            float a = (k + 0.5) * (6.2831853 / n);
            closed += PSXSkyClosedAt(s.xy + float2(cos(a), sin(a)) * rUV, z);
        }
        closed /= n;
        float dark = smoothstep(_PSXBridgeDarkFrom, max(_PSXBridgeDarkFull, _PSXBridgeDarkFrom + 1e-3), closed);
        roofed = lerp(_PSXBridgeOpenKeep, PSX_SKY_ROOFED, dark);
    }
    float keep = lerp(max(PSX_SKY_LEAVES, leaf), 1.0, PSXLeafClear(z, t.y, length(float3(_PSXSkyMatrix[2][0], _PSXSkyMatrix[2][1], _PSXSkyMatrix[2][2]))));   // leaves overhead, or not
    keep = lerp(roofed, keep, step(z, t.x));                           // a roof has the last word
    return lerp(1.0, keep, strength * rim);
}
float PSXSkyOpen(float3 wpos, float3 N, float leaf)
{
    return PSXSkyOpenS(wpos, N, leaf, _PSXSkyParams.x);
}

// (night-r1, wetspecocc) THE SAME ANSWER, SOFTENED AND LEAN, for the wet road's mirror: four answers at the corners
// of the world-aligned `cell` (m) round the point, blended by where it falls between them. One tap's answer is a step
// at a deck's footprint, a staircase of the map's texels across the road (the first frames: a jagged dark zone
// under I-77 at West Trade); blended it is a ramp `cell` metres wide along the outline, as an occlusion seen in
// water is. Lean: one matrix product (the corners are its columns away), and of the roof rules only the game's -
// the plain roof, and bridgeshade 3's one tap of the openness map under a full sun; its tools-only versions 1 and 2
// (rings and marches, hundreds of instructions inlined four times) are not walked here.
float PSXSkyKeepAt(float3 s, float leaf)
{
    float2 fromMid = abs(s.xy - 0.5) * 2.0;
    float rim = saturate((1.0 - max(fromMid.x, fromMid.y)) * PSX_SHADOW_RIM) * step(s.z, 0.9999) * step(0.0001, s.z);
    float2 t = PSXShadowTexel(_PSXSkyMap, s.xy);
    float z = s.z - _PSXSkyParams.w;
    float roofed = PSX_SKY_ROOFED;
    if (_PSXBridgeShade > 2.5 && _PSXShadowParams.x > 0.5 && z > t.x)
        roofed = lerp(PSX_SKY_ROOFED, _PSXBridgeOpenKeep, PSX_SHADOWMAP_LOD0(_PSXSkyOpenMap, s.xy).r);
    float keep = lerp(max(PSX_SKY_LEAVES, leaf), 1.0, step(z, t.y));
    keep = lerp(roofed, keep, step(z, t.x));
    return lerp(1.0, keep, rim);
}
float PSXSkyOpenSoft(float3 wpos, float3 N, float leaf, float strength, float cell, float full)
{
    if (strength <= 0.001) return 1.0;
    float3 p = wpos + N * (_PSXSkyParams.z * sqrt(saturate(1.0 - N.y * N.y)));
    float3 sp = mul(_PSXSkyMatrix, float4(p, 1.0)).xyz;
    // full 0: the point's own answer first - open sky (most of a wet road) is open, one tap; only a point under
    // something blends its cell's corners, so the ramp runs inward from the outline. full 1: every point blends
    // (the ramp both sides of the outline, four taps everywhere)
    [branch] if (full < 0.5 && PSXSkyKeepAt(sp, leaf) >= 0.999) return 1.0;
    float2 g = p.xz / cell - 0.5;
    float2 c0 = floor(g), f = g - c0;
    float3 dX = float3(_PSXSkyMatrix[0][0], _PSXSkyMatrix[1][0], _PSXSkyMatrix[2][0]);
    float3 dZ = float3(_PSXSkyMatrix[0][2], _PSXSkyMatrix[1][2], _PSXSkyMatrix[2][2]);
    // the cell's first corner, in map space: the point's own, moved by the matrix's x and z columns
    float2 w0 = (c0 + 0.5) * cell - p.xz;
    float3 s0 = sp + dX * w0.x + dZ * w0.y;
    dX *= cell; dZ *= cell;
    float a = PSXSkyKeepAt(s0, leaf), b = PSXSkyKeepAt(s0 + dX, leaf);
    float c = PSXSkyKeepAt(s0 + dZ, leaf), d = PSXSkyKeepAt(s0 + dX + dZ, leaf);
    return lerp(1.0, lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y), strength);
}

// SHADE KEEPS THE LIT SURFACE'S HUE (bridgeshade, the owner's "same as
// bridges, but with a potential shadow on it"): the light a shaded point
// gets (L: the sky as kept and the sun as let through) carries the colour of
// the light the SAME point would get with nothing in the way (Lopen), scaled
// to L's luminance - a shadow is the lit colour scaled down - by
// _PSXShadeHue (0 = the sky's own colour in shade, as before; 1 = the lit
// hue). Off (_PSXBridgeShade 0), or with nothing taken away, L as it was.
float3 PSXShadeKeepHue(float3 L, float3 Lopen)
{
    if (_PSXBridgeShade < 0.5 || _PSXShadeHue <= 0.0 || _PSXShadowParams.x <= 0.5) return L;
    const float3 Y = float3(0.2126, 0.7152, 0.0722);
    float lo = dot(Lopen, Y);
    float l = dot(L, Y);
    if (lo <= 1e-4 || l >= lo * 0.9999) return L;
    return lerp(L, Lopen * (l / lo), _PSXShadeHue);
}

// The fog colour in the direction the eye is looking: the hour's fog, plus
// the sun's glow in the haze. V is the unit vector FROM the pixel TO the eye,
// so -V is the way the eye looks.
//
// Off (the alpha under 1) returns the fog colour UNTOUCHED, before anything is
// normalised: in a scene with no PSXGlobals the light direction is a zero
// vector, normalize(0) is a NaN, and a NaN times a zero glow is still a NaN.
float3 PSXFogTowardSun(float3 fogColor, float3 V)
{
    if (_PSXFogSun.a < 1.0) return fogColor;
    float toward = saturate(dot(-V, normalize(_PSXLightDir.xyz)));
    return fogColor + _PSXFogSun.rgb * pow(toward, _PSXFogSun.a);
}

#endif
