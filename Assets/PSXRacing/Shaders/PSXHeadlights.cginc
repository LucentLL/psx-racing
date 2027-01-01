// HEADLIGHT BEAMS, PER PIXEL, ON EVERY PSX SURFACE.
//
// Until this file existed a headlight was a lens sprite and one additive disc
// laid flat on the road seven metres ahead: a yellow puddle that neither
// reached down the road nor stopped at the kerb, and that lit a wall it was
// pointed at not at all. The owner's ask was the real thing - "projecting
// actual beams to light the road and volume in front of them" - and at 240
// lines the real thing is affordable: a hundred thousand pixels times eight
// lamps is nothing to a phone GPU, and it is the one lighting effect the
// per-vertex world genuinely cannot fake, because a road ribbon has a vertex
// every few metres and a beam has structure every few centimetres.
//
// So the world shaders (PSX/Lit, PSX/LitTransparent, PSX/CarPaint) each add
// this term to their per-vertex light before multiplying by the texture. It
// is the ONLY per-pixel light in the game; the sun stays per vertex, which is
// the look.
//
// What a low beam IS, and what the numbers below say about it:
//   * It is HALOGEN. The game is set in 1999 and every lamp on the grid is a
//     tungsten-halogen bulb: warm, slightly yellow, nothing like the blue-
//     white of an LED. CarLights owns the colour; this file only adds it.
//   * It has a FLAT TOP. A low beam is cut off just under the horizontal so
//     it does not dazzle oncoming traffic: on a garage door it is a bright
//     band at bumper height with a sharp upper edge, on a wall ahead the same.
//     `cut` is that edge - full below 0.57 degrees under the lamp's own
//     level (the ECE low beam's cutoff), gone 0.34 degrees above it -
//     measured against the beam AXIS, which CarLights aims a degree and a
//     half down. It used to be full only 2.4 degrees down: on a level road
//     that is 16 m out from a lamp 0.65 m up, so the flat top was also a
//     distance falloff that took two thirds of the beam off the road at 58 m.
//   * It is WIDE. Halogen low beams spread about thirty degrees either side
//     and are brightest inside ten; `spread` is a smoothstep between the two
//     cosines CarLights packs into the w channels.
//   * It is FLAT, and it REACHES (the colour pass, C5, 2026-09-29). A low
//     beam is aimed so the ROAD it lights reads about evenly from the bumper
//     to fifty-odd metres: the hot spot is thrown at the far road, where it
//     arrives at a grazing angle, and little goes down at the tarmac under
//     the lamp. So the beam here is a plateau - BEAM_NEAR of it at the
//     bumper, full from BEAM_NEAR_TO metres, fading out over the last
//     BEAM_FADE_M of the range - where it used to be t * sqrt(t): three
//     times the plateau at 5 m and nearly gone by 50, the owner's
//     "headlights so bright ... they completely wash out anything in front
//     of the car". His NFS reference measures the headlit road 2.3-3.6x the
//     unlit road beside it, flat within 0.3 stop out to about 65 m.
//     THE DARK-NIGHT RETUNE (2026-09-29): real night drives and NFS Heat
//     (the owner's frames 12-15) have the pool 4-5 stops over a near-black
//     unlit road, and it TAILS OFF - the band 40-50 m out about a third of
//     the near pool, black by the edge of the range. So the plateau now
//     fades over the last BEAM_FADE_M = 45 m of the 75 m range (0.87 of
//     the plateau at 40 m, 0.61 at 49, 0.34 at 58) instead of holding
//     full to 55 m and dropping over 20.
//   * The ROAD lights at a grazing angle. A plain N.L on the tarmac twenty
//     metres out is 0.03 and the road would stay black under a beam that
//     visibly lights it in every night drive anyone has ever taken. Real
//     lamps get away with it by aiming their intensity there; here `facing`
//     is a smoothstep that saturates by 0.02 of N.L (a road 32 m out under a
//     lamp 0.65 m up), so the road takes the whole plateau, a wall facing
//     the car takes all of it, and the BACK of a sign takes none.
//   * It SPILLS. Outside the beam's 34 degrees a real lamp still throws a
//     wide, weak foreground light - the verge beside the car is dim, not
//     black. BEAM_SPILL of the plateau, out to 70 degrees, fading from 10 m
//     to 25 m, under a soft top of its own so it does not light the trees
//     overhead.
//
// Eight slots. CarLights fills them nearest-camera-first, two per car (the
// two lamps are two lobes that merge a few metres out, which is what the
// pattern looks like from behind), and pushes a count of zero the moment the
// last car with lights on goes away - a global that nothing writes is a
// stale one, not an empty one, and a stale count would leave phantom beams
// on the garage floor.
#ifndef PSX_HEADLIGHTS_INCLUDED
#define PSX_HEADLIGHTS_INCLUDED
#include "PSXSpecBend.cginc"

#define PSX_MAX_HEADLIGHTS 16   // (16 since the lightpop round: eight cars on PC; four elsewhere and with PSX_LIGHT_NOPOP=0)

// THE LOW BEAM'S SHAPE (see the header). Distances in metres; the cut is the
// slope over the beam axis (fy / fz), the axis being BeamDipDeg (1.5) down.
#define BEAM_NEAR          0.55    // the tarmac at the bumper, as a share of the plateau...
#define BEAM_NEAR_FROM     3.0     // ...rising from here...
#define BEAM_NEAR_TO       10.0    // ...to the whole plateau here
#define BEAM_FADE_M        45.0    // the plateau fades out over the last this-many metres of the range (from 30 m at the 75 m range)
#define BEAM_CUT_LO        0.016   // the flat top: full below this slope over the axis (0.57 deg under level)...
#define BEAM_CUT_HI        0.032   // ...none above this one (0.34 deg over level)
#define BEAM_FACE_LO       -0.05   // N.L at which a surface starts to take the beam...
#define BEAM_FACE_HI       0.02    // ...and takes all of it (grazing road)
#define BEAM_SPILL         0.12    // the spill lobe, as a share of the plateau
#define BEAM_SPILL_COS     0.342   // cos 70 deg: where the spill ends sideways (whole inside the beam's own 34)
#define BEAM_SPILL_FROM    10.0    // the spill is whole to here...
#define BEAM_SPILL_TO      25.0    // ...and gone by here
#define BEAM_SPILL_CUT_LO  0.05    // its own soft top: whole below 3 deg over the axis...
#define BEAM_SPILL_CUT_HI  0.25    // ...gone by 14

// THE BEAM READS A ROAD AT A REAL ROAD'S REFLECTANCE, AT NIGHT (the dark-night
// retune, round two, 2026-09-29). The owner's roads are painted dark by day -
// fresh asphalt #1e1e22 is linear 0.013, the old asphalt 0.052, where a real
// fresh road reflects about 0.05 and an aged one about 0.10 - and under a
// linear beam that left the pool on fresh asphalt at Ycode 30 (drag strip,
// Sunset City GP, downtown) against the references' 55-80, and dimmer than a
// street lamp's pool on the same road. Raising the beam cannot fix it: the
// concrete of Samuel Street (0.25-0.48) whites out first. So at night the
// beam's diffuse on an UPWARD texel darker than BEAM_ALBEDO_FLOOR is taken as
// if the texel were sqrt(floor x albedo): fresh asphalt 0.013 -> 0.046, old
// asphalt 0.052 -> 0.091 (real roads), concrete and snow untouched. The
// square root keeps each texture's grain (its log contrast halves, and the
// code spread the eye reads holds: the strip's pool p10-p90 was 29-39 and
// is 60-70), and the gain is capped so nothing black is made grey. Measured
// (colour_stats.py night, round two): the pool at 14-22 m on fresh asphalt
// 30-33 -> 60-65, over Sunset City GP's street-lamp pool (53); Blue Ridge's
// old asphalt 65 -> 92; Samuel Street's concrete 188 -> 193. By day the gain is 1
// exactly (_PSXHeadNight is 0 through sunset and dawn - CarLights.BeamNight),
// so no daylight road gets lighter. The street lamps and the sun never take it.
#define BEAM_DROP_M        1.2     // the deepest a lit surface sits under the lamp at the bumper...
#define BEAM_DROP_GRADE    0.17    // ...plus this per metre out (a 17% downgrade: steeper than any road we race)...
#define BEAM_DROP_FADE_M   1.5     // ...fading out over this much more: the ground under a deck is metres deeper
#define BEAM_ALBEDO_FLOOR     0.16    // linear luminance the beam reads a darker upward texel toward
#define BEAM_ALBEDO_GAIN_MAX  4.0     // most it multiplies the beam's light on any texel by

// NIGHT 3 (the city-night round, CarLights.Pools.cs): the lamp fields' textures and sampler
// (PSXLamps.cginc's block, declared here first) and the CAR POOLS - every lit car's low beam on
// the ground, splatted round the eye, x the share the table above does not give it
#ifndef PSX_FIELD_TEX_DECLARED
#define PSX_FIELD_TEX_DECLARED
#ifdef UNITY_SEPARATE_TEXTURE_SAMPLER
Texture2D _PSXLampField, _PSXLampFar, _PSXLampFieldPrev, _PSXLampFarPrev, _PSXCarPool, _PSXHeadVis;
SamplerState sampler_PSXLampField;
#define PSX_FIELD_LOD(t, uv) t.SampleLevel(sampler_PSXLampField, uv, 0.0)
#else
sampler2D _PSXLampField, _PSXLampFar, _PSXLampFieldPrev, _PSXLampFarPrev, _PSXCarPool, _PSXHeadVis;
#define PSX_FIELD_LOD(t, uv) tex2Dlod(t, float4(uv, 0.0, 0.0))
#endif
#endif
float4 _PSXCarPoolST;    // xy window origin (world xz), z 1/span, w on
float4 _PSXCarPoolCol;   // rgb the halogen (linear x the beam's intensity), w the base height
// BEAMS IN A PACK (light-1231, LAB row "beamcap"; CarLights.BeamCap.cs). The owner at Linn Cove by night, the field close together:
// "headlights washing everything out ... completely matte". A beam here is a plateau, as strong at 30 m as at 10, and the beams of all
// cars were added up: five cars' light on one stretch of road was five times what one gives, and road, gravel, grass and paint all ran
// into the top of the picture, one tone. Two cars' lamps on one road are brighter than one car's, but the eye (and a camera) takes its
// measure from the brightest road about it. So the SUM has a ceiling: whole up to what one car gives (y), above it less and less, never
// more than z over that. It is a smooth function of the light alone, so nothing can jump with it, and it is the same light whether a
// car's beams come from the table or from the pools. Paint has its own, lower one (_PSXBeamCapP): what a panel gives back evenly must
// stay under what it mirrors, or there is no lamp and no sky to be seen in it.
float4 _PSXBeamCap;      // x 1 = on (0: the plain sum), y whole up to here, z how far above that it may get (brightest channel); w a pool on paint that looks up
float4 _PSXBeamCapP;     // x, y the same two for a car's paint; z the share that a wall right before the lamps takes (it faces them squarely, a
                         // road never does: the plateau made for the road burnt it white at ten feet; from 50 ft on it takes all); w how much of the bulb's orange is left out: the
                         // eye by night is used to its own lamps, and gray asphalt under them is gray, only a little warm
float4 _PSXBeamLook;     // z the soft glow round a lamp's image in the paint; w 1 / (metres)^2: how a beam that is not the driver's own thins out
                         // with the distance (0 not at all); x, y grass in a lamp's light (PSXLit)
// The driver's own beam is a plateau so that he sees where he goes. The beams of the others were the same plateau, thirty metres long and
// side by side: together no beams, one lit field. Theirs now thin out as light does, so each car stands behind a pool of its own.
float PSXBeamThins(float dist) { return 1.0 / (1.0 + dist * dist * _PSXBeamLook.w); }
// `open`: the light that stands before a car's panel whichever way it faces. The ceiling is reckoned from that and not from what the panel
// takes, so a body keeps its shape: cut off panel by panel, every one of them ended at the same tone and the car was cardboard.
float3 PSXBeamSum(float3 c, float paint, float open)
{
    if (_PSXBeamCap.x < 0.5) return c;
    float2 k = paint > 0.5 ? _PSXBeamCapP.xy : _PSXBeamCap.yz;
    float top = max(open, max(c.r, max(c.g, c.b))), over = max(top - k.x, 0.0), span = max(k.y, 1e-3);
    c *= (top - over + span * (1.0 - exp(-over / span))) / max(top, 1e-4);
    return lerp(c, dot(c, float3(0.2126, 0.7152, 0.0722)).xxx, _PSXBeamCapP.w);
}
/// Every other lit car's low beam at `wpos` (0 when off): a surface at its ground's height takes
/// it whole, a kerb or the foot of a wall within a metre and a half some, nothing above or below.
float3 PSXCarPools(float3 wpos, float3 N, float facingOn)
{
    if (_PSXCarPoolST.w < 0.5) return float3(0.0, 0.0, 0.0);
    float2 uv = (wpos.xz - _PSXCarPoolST.xy) * _PSXCarPoolST.z;
    float4 c = PSX_FIELD_LOD(_PSXCarPool, uv);
    if (c.r <= 1e-5) return float3(0.0, 0.0, 0.0);
    float gy = _PSXCarPoolCol.w + c.g / max(c.r, 1e-4);
    float vert = saturate(1.0 - abs(wpos.y - gy) / 1.5);
    float face = facingOn > 0.5 ? smoothstep(-0.05, 0.5, N.y) : 1.0;
    // (light-1231) a pool is light that comes in nearly level: a road takes it whole at any slant (the plateau), a car's roof, bonnet and
    // hatch hardly - they took all of it, whichever way they faced, and shone like the road
    if (facingOn > 1.5 && _PSXBeamCap.x > 0.5) face *= _PSXBeamCap.w;
    float2 e = saturate(min(uv, 1.0 - uv) * 20.0);
    return _PSXCarPoolCol.rgb * (c.r * vert * face * e.x * e.y);
}
float  _PSXHeadCount;
float  _PSXHeadNight;                      // 0 by day (sunset and dawn included) .. 1 at night: CarLights.BeamNight
float4 _PSXHeadPos[PSX_MAX_HEADLIGHTS];    // xyz lamp (world), w = range in metres
float4 _PSXHeadFwd[PSX_MAX_HEADLIGHTS];    // xyz beam axis (unit), w = cos of the outer half-spread
float4 _PSXHeadRight[PSX_MAX_HEADLIGHTS];  // xyz lamp right (unit), w = cos of the inner half-spread
float4 _PSXHeadColor[PSX_MAX_HEADLIGHTS];  // rgb = LINEAR colour x intensity (the plateau), w = the glints' multiplier on it
// NIGHT 4 (CarLights.Occlusion.cs): x the v of the beam's car's row in _PSXHeadVis, y on. The row
// holds the beam's reach (m) on 64 bearings across +-75 degrees: past it, a solid is in the way.
float4 _PSXHeadOcc[PSX_MAX_HEADLIGHTS];
float _PSXN4Tight;   // (night5) StreetLights.N4Tight: the beam ends at the solid's far face, not 1.8 m past it
#define HEAD_OCC_INV2A 0.38197186   // 1 / (2 x 75 degrees in radians)

// LIGHTS STOP AT WALLS (LAB "lightwalls", 12-21; CarLights.Occlusion.cs, TWO FANS; _PSXHeadOcc.y 2). What of a beam
// reaches wpos: the row holds, on each bearing, the plan distance to the nearest solid at the beam's flat top (R) and 5
// degrees over the car's floor (G). The ground and everything up to the lamp's level takes R; from there to 5 degrees up it
// goes over to G (`slope` is over the beam's axis, which points 1.5 degrees down): the grass behind a median barrier is
// dark, the trees and signs that stand over its top are not. The two bearings either side are each asked for themselves
// and blended by the angle between them, so a shadow's edge is a soft line that glides as the car drives, never a step.
//
// THE EDGE IS THE WALL'S (carshade-1223, CarLights.OccView.cs). Beside a rail or a rock face the reach runs from 14 m on one
// bearing to 20 and 31 on the next two, and each asked for itself they drew a row of teeth on the road. Two bearings that met
// one surface (no minus on the first) are joined by the straight line between the two points: along a straight line 1 / reach
// is linear in the bearing, its slope gives the line's own angle, and what counts is how far BEHIND the line the point lies,
// square to it. A minus: a gap (a corner, open road beside a wall); the two are blended by the angle between them.
// _PSXHeadOccF: the car's heading when the rays were cast (occ.zw: where), so a shadow lies still on the ground between two
// casts; z 1: a face or a bank that looks at the lamp is the thing that was met, and may run on by its own slope (0: PC138).
#define HEAD_OCC_ROWS   192.0      // CarLights.OccTexRows
#define HEAD_OCC_HI_FROM 0.036
#define HEAD_OCC_HI_K    12.9      // 1 / (0.1137 - 0.036)
#define HEAD_OCC_ARC     2.6179939 // the 150 degrees in radians
float4 _PSXHeadOccF[PSX_MAX_HEADLIGHTS];
float2 PSXHeadReach(float b, float v)
{
    float fold = floor(b / 64.0);
    return PSX_FIELD_LOD(_PSXHeadVis, float2((b - fold * 64.0 + 0.5) / 64.0, v + fold / HEAD_OCC_ROWS)).rg;
}
float PSXHeadSees(float2 xz, float3 N, float4 occ, float4 occF, float slope)
{
    float2 d0 = xz - occ.zw;
    float ox = d0.x * occF.y - d0.y * occF.x, oz = dot(d0, occF.xy);
    float x = (0.5 + atan2(ox, oz) * HEAD_OCC_INV2A) * occ.y - 0.5;
    float b0 = clamp(floor(x), 0.0, occ.y - 2.0), t = saturate(x - b0);
    float2 r0 = PSXHeadReach(b0, occ.x), r1 = PSXHeadReach(b0 + 1.0, occ.x);
    float2 a0 = max(abs(r0), 0.02), a1 = max(abs(r1), 0.02);
    float dd = length(d0), da = HEAD_OCC_ARC / occ.y;
    float nh = length(N.xz), across = abs(dot(N.xz, d0)) / max(dd, 0.1);
    // over the two fans' planes, on a bank that looks at the lamp: it goes on behind the point it was met at
    float2 over = max((slope - float2(0.013, 0.1137)) * dd + 0.06, 0.0)
                * (occF.z * smoothstep(0.45, 0.65, nh) * step(dot(N.xz, d0), 0.0) * max(N.y, 0.0) / max(nh, 0.3));
    // one surface: how far behind its line
    float2 inv = lerp(1.0 / a0, 1.0 / a1, t), der = (1.0 / a1 - 1.0 / a0) / da;
    // (a face that looks at the lamp may stand back by most of a metre: rock is no plane, and a step in it that falls on
    // this bearing in one frame and on the next one in another drew a dark post that hopped along the wall)
    float wall = saturate(nh * 3.0 - 1.5) * step(dot(N.xz, d0), 0.0);
    float2 one = 1.0 - smoothstep(0.10, 0.40, (dd - 1.0 / inv) * inv * rsqrt(inv * inv + der * der) - over - 0.5 * wall * occF.z);
    // a gap: each bearing for itself (a face at a slant runs on by a bearing's width)
    float2 back = dd - over - saturate(nh * 3.0 - 1.5) * min(dd * da * sqrt(max(nh * nh - across * across, 0.0)) / max(across, 0.05), 3.0 + 7.0 * occF.z);
    float2 gap = lerp(1.0 - smoothstep(a0 + 0.15, a0 + 0.5, back), 1.0 - smoothstep(a1 + 0.15, a1 + 0.5, back), t);
    float2 see = lerp(one, gap, step(r0, 0.0));
    return lerp(see.x, see.y, saturate((slope - HEAD_OCC_HI_FROM) * HEAD_OCC_HI_K));
}

/// What the beam's diffuse is multiplied by on a texel of LINEAR colour
/// `albedo` whose normal is `N` (see BEAM_ALBEDO_FLOOR above): 1 by day, on
/// anything facing sideways or down, and on anything as bright as the floor.
float PSXBeamAlbedoGain(float3 albedo, float3 N)
{
    float a = dot(albedo, float3(0.2126, 0.7152, 0.0722));
    float g = min(sqrt(BEAM_ALBEDO_FLOOR / max(a, 1e-4)), BEAM_ALBEDO_GAIN_MAX);
    float up = saturate(N.y * 3.0 - 1.5);
    return 1.0 + max(g - 1.0, 0.0) * up * _PSXHeadNight;
}

// ---------------------------------------------------------------------------
//  THE SAME BEAMS SEEN IN A WET ROAD, AND IN THE RAIN (2026-09-21, the NFS
//  night pass). Every lit surface adds the diffuse; the shaders that also
//  want a GLINT (the wet road, the car paint) or a light with no surface
//  under it (rain streaks, lit smoke and snow) call the variants below.
//
//  The glint is the oncoming car's lamps smeared down a wet road toward the
//  camera: Blinn-Phong on each lamp, gated by the lamp FACING the point
//  (the same horizontal spread and the nothing-behind-the-lens `front` as
//  the diffuse) but NOT by the low-beam cutoff - the flat top is about what
//  the beam lights, and a mirror image of the lens is seen from above it,
//  which is exactly where a driver's eye is. It reaches 1.6 beam ranges,
//  fading, so a reflection is already there before the beam itself arrives.
//  And it is gated by the lamp being ABOVE the surface's plane (N.l >= 0):
//  a wet deck cannot mirror a car on the road beneath it. A glint is the
//  LENS seen in a mirror, so it takes the table's w on top of the plateau's
//  colour (CarLights.GlintIntensity): the C5 retune dimmed the road the lamp
//  lights, not the lamp.
//
//  One loop per table (the rule PSXLamps.cginc follows too): a shader that
//  wants diffuse AND glints calls PSXHeadlightsBoth and walks the eight slots
//  once; every variant is this one walk with literal switches.
// ---------------------------------------------------------------------------

// ---------------------------------------------------------------------------
//  THE MIRROR IMAGE OF A LAMP, for the car paint (the night-paint pass,
//  2026-10-26). The owner, behind a purple rival in his low beams at Linn
//  Cove: "headlights ... do not reflect in the paint, but instead make objects
//  appear matte and flat". Its rear bumper wore ONE flat beige panel, and the
//  beige was the glint above, measured off his own frame: linear (0.78, 0.56,
//  0.27) is Halogen.linear exactly, at the paint's shoulder. Blinn-Phong at
//  pow 120 is a lobe about fourteen degrees across in the mirror direction,
//  and a car's rear 10 m ahead is ten degrees wide - with the lamp beside the
//  eye (chase and bumper cams sit on the lamp line) every texel of a flat
//  panel facing it is "at the mirror angle", so the whole panel took the
//  lamp's colour at full gain, the paint's own colour nowhere.
//
//  A mirror shows the LENS: a disc lensR / dist radians across (a headlamp
//  at 10 m: half a degree), blurred by the coat's roughness, at the lens's own
//  brightness. So this is a lobe on the angle between the mirror ray R and
//  the lamp, of radius a = sqrt(lens^2 + rough^2), keeping its energy (the
//  peak goes as lens^2 / a^2): a clean coat shows a small hot spot, a dull one
//  a wide faint glow of the same total light. The lobe is Trowbridge-Reitz's
//  (GGX's) shape, 1 / (1 + t^2/a^2)^2, not a Gaussian: a Gaussian that sharp
//  never lands on a low-poly panel (measured: a rival's flat rear, whose
//  normals are a degree or two off square, showed no image at all), and the
//  long tail is what a real coat's haze draws - a hot spot with a soft glow
//  round it that dies across the panel, never one tone over it. Returns the
//  share of the lens's brightness seen (<= 1); the includer's gain is the
//  lens's brightness. Shared with PSXLamps.cginc (guarded).
// ---------------------------------------------------------------------------
#ifndef PSX_LAMP_IMAGE_DEFINED
#define PSX_LAMP_IMAGE_DEFINED
float PSXLampImage(float3 R, float3 l, float dist, float lensR, float rough)
{
    float aL = lensR / max(dist, 0.05);
    float a2 = max(aL * aL + rough * rough, 1e-7);
    float3 dv = R - l;   // |R - l|^2 = 2 - 2 cos: the angle squared, without cos's cancellation
    float q = 1.0 + dot(dv, dv) / a2;
    return (aL * aL / a2) / (q * q);
}
#endif

// A headlamp lens's radius (m) as the paint mirrors it (PSXLampImage).
#define HEAD_LENS_R  0.09

// GROUND IN THE HEADLIGHTS (leafground-1224, GroundBeam.cs, LAB "groundbeam"). A surface that carries a relief handed the beam its
// tilted normal, and the beam's facing is nearly a step (none at N.L -0.05, all of it at 0.02): flat ground 15 m ahead stands at
// 0.043, so every grain leaning five degrees away from the lamps was pitch black - the owner's roads were strewn with black specks.
// Now the surface's OWN face says whether the beam reaches it, and the relief only shades it: a grain that looks at the lamp takes all
// of it as before, one that leans away loses light softly, down to a share (y) it always keeps, reached at N.L = z.
// x 1 = on (0: as before, to the bit). A shader whose N carries a relief says so by writing _PSXReliefFace before the walk (PSXLit);
// one that never writes it - cars, glass, lenses, rain - compiles this away.
// PLANTED GROUND (w 2). A road's shoulder falls away from it at 1V:6H, ten degrees; the lamps come in at two and a half. On the
// outside of a bend that whole slope faced away from them and stood as a hard black band between the lit gravel and the lit litter
// (Lake Lure, sheet 16). A bare plane would be dark there, but this ground wears grass, leaves and stones, and what stands on it
// takes the light that passes over it: a share of it (_PSXGroundCover.x) still finds ground that leans away a little, less and
// less, none from N.L = y on. What leans away has its relief measured from its own face, or every grain of it would count as dark.
float4 _PSXGroundBeam, _PSXGroundCover;
static float4 _PSXReliefFace = float4(0.0, 0.0, 0.0, 0.0);   // xyz the surface's own face, w 1 = this fragment has a relief, 2 = it is planted ground
float PSXBeamFacing(float3 N, float3 l)
{
    float nl = dot(N, l);
    if (_PSXReliefFace.w > 0.5)
    {
        float own = dot(_PSXReliefFace.xyz, l), reach = smoothstep(BEAM_FACE_LO, BEAM_FACE_HI, own);
        if (_PSXReliefFace.w > 1.5)
        {
            reach = max(reach, _PSXGroundCover.x * smoothstep(_PSXGroundCover.y, BEAM_FACE_LO, own));
            nl -= min(own - BEAM_FACE_HI, 0.0);
        }
        return reach * lerp(_PSXGroundBeam.y, 1.0, smoothstep(_PSXGroundBeam.z, BEAM_FACE_HI, nl));
    }
    return smoothstep(BEAM_FACE_LO, BEAM_FACE_HI, nl);
}

/// The shared walk. facingOn 0 drops the surface's facing term (a point in
/// the air); 2 makes it a true Lambert (the car paint: a body's panels shade
/// by how square they stand to the lamp - the road's saturating `facing`
/// lit every panel turned even slightly toward a beam with the whole plateau,
/// one flat tone over a curved boot). specOn 0 skips the glints; 2 makes
/// them the LENS'S MIRROR IMAGE (PSXLampImage above) with `power` read as the
/// coat's roughness in radians and `V` read as the MIRROR RAY itself (the
/// paint bends its own: CarPaint's crown). Literals at every call site, so
/// the branches fold at compile time.
void PSXHeadlightsCore(float3 wpos, float3 N, float3 V, float power, float specOn, float facingOn,
                       out float3 diff, out float3 spec)
{
    diff = PSXCarPools(wpos, N, facingOn);   // (NIGHT 3; zero when off)
    spec = float3(0.0, 0.0, 0.0);
    float isPaint = facingOn > 1.5 ? 1.0 : 0.0, open = 0.0, isUp = facingOn > 0.5 ? smoothstep(0.25, 0.75, N.y) : 1.0;
    if (_PSXHeadCount < 0.5) { diff = PSXBeamSum(diff, isPaint, open); return; }
    int count = (int)_PSXHeadCount;
    for (int j = 0; j < PSX_MAX_HEADLIGHTS; j++)
    {
        if (j >= count) break;
        float3 d = wpos - _PSXHeadPos[j].xyz;
        float dist = length(d);
        float3 F = _PSXHeadFwd[j].xyz;
        float3 Rt = _PSXHeadRight[j].xyz;
        float3 U = cross(F, Rt);
        float fz = dot(d, F);
        float fx = dot(d, Rt);
        float fy = dot(d, U);
        // Horizontal spread: the angle off the axis in the lamp's own
        // horizontal plane, as a cosine.
        float hz = fz * rsqrt(fx * fx + fz * fz + 1e-4);
        float spread = smoothstep(_PSXHeadFwd[j].w, _PSXHeadRight[j].w, hz);
        // The low-beam cutoff: a flat top just under the lamp's own level.
        float slope = fy / max(fz, 0.25);
        float cut = 1.0 - smoothstep(BEAM_CUT_LO, BEAM_CUT_HI, slope);
        // Nothing behind the lens.
        float front = saturate(fz * 1.5);
        float range = max(abs(_PSXHeadPos[j].w), 1.0);   // (light-1231: a minus says: not the driver's own lamp)
        // The plateau: BEAM_NEAR of it at the bumper, whole from
        // BEAM_NEAR_TO, gone at the range.
        float att = lerp(BEAM_NEAR, 1.0, smoothstep(BEAM_NEAR_FROM, BEAM_NEAR_TO, dist))
                  * (1.0 - smoothstep(range - BEAM_FADE_M, range, dist));
        if (_PSXHeadPos[j].w < 0.0) att *= PSXBeamThins(dist);
        if (facingOn > 0.5 && facingOn < 1.5 && _PSXBeamCap.x > 0.5) att *= lerp(lerp(_PSXBeamCapP.z, 1.0, smoothstep(4.0, 16.0, dist)), 1.0, isUp);
        // The spill: wide, weak, near the car, under a soft top of its own.
        float spill = BEAM_SPILL * smoothstep(BEAM_SPILL_COS, _PSXHeadFwd[j].w, hz)
                    * (1.0 - smoothstep(BEAM_SPILL_CUT_LO, BEAM_SPILL_CUT_HI, slope))
                    * (1.0 - smoothstep(BEAM_SPILL_FROM, BEAM_SPILL_TO, dist));
        // Grazing surfaces take the whole beam; back faces none.
        // NOT THROUGH A DECK (owner 2026-10-31: "lights go through bridges to
        // the ground below"). The beam casts no shadow, so its lower half lit
        // the ground under a viaduct. It now stops at the drop a road could
        // have: the lamp's height plus a steep grade over the distance.
        float drop = -d.y;
        float roadDrop = BEAM_DROP_M + BEAM_DROP_GRADE * length(d.xz);
        float deck = 1.0 - smoothstep(roadDrop, roadDrop + BEAM_DROP_FADE_M, drop);

        // NIGHT 4: nothing past the first solid on this bearing (a wall, a barrier, a rock face). The bearing
        // and the distance are taken from the fan's own origin (zw, plan) - where the reaches were measured.
        // (4b) Only where this beam gives light at all: the atan2 and the fetch are skipped for every pixel
        // outside the spread, past the range or behind the lens (most of the screen, for most beams).
        // (LightWalls, y 2: also where only the lens's glint would show: no glare of a lamp through a wall)
        if (_PSXHeadOcc[j].y > 1.5)
        {
            [branch] if (((spread * cut * att + spill) + (specOn > 0.5 ? spread : 0.0)) * front > 1e-3 && dist < range * 1.6)
                deck *= PSXHeadSees(wpos.xz, N, _PSXHeadOcc[j], _PSXHeadOccF[j], slope);
        }
        else if (_PSXHeadOcc[j].y > 0.5 && (spread * cut * att + spill) * front > 1e-3)
        {
            float2 d0 = wpos.xz - _PSXHeadOcc[j].zw;
            float ox = dot(d0, Rt.xz), oz = dot(d0, F.xz);
            float occU = 0.5 + atan2(ox, oz) * HEAD_OCC_INV2A;
            float reachM = PSX_FIELD_LOD(_PSXHeadVis, float2(occU, _PSXHeadOcc[j].x)).r;
            // (night5, N4Tight) the two bins either side, the SHORTER: read bilinearly, a bin that hits a building
            // corner and the clear bin beside it averaged to a reach far past the corner - a wedge of beam on the
            // ground behind it (the W Trade corner, +12 Ycode). The shadow's edge is now at most one bin (2.3 deg) wide.
            [branch] if (_PSXN4Tight > 0.5)
            {
                float occT = clamp(floor(occU * 64.0 - 0.5), 0.0, 62.0);
                reachM = min(PSX_FIELD_LOD(_PSXHeadVis, float2((occT + 0.5) / 64.0, _PSXHeadOcc[j].x)).r,
                             PSX_FIELD_LOD(_PSXHeadVis, float2((occT + 1.5) / 64.0, _PSXHeadOcc[j].x)).r);
            }
            // (night5) a Jersey's base is ~0.6 m deep: with N4Tight the light is gone 0.5 m past the face
            // the fan hit (its face stays lit), where round 4 faded it out only 1.8 m past - a strip of the
            // ground behind the barrier took the beam
            float2 occE = _PSXN4Tight > 0.5 ? float2(0.15, 0.5) : float2(0.3, 1.8);
            deck *= 1.0 - smoothstep(reachM + occE.x, reachM + occE.y, sqrt(ox * ox + oz * oz));
        }

        float3 toLamp = -d / max(dist, 0.05);
        float facing = facingOn > 1.5 ? saturate(dot(N, toLamp)) : facingOn > 0.5 ? PSXBeamFacing(N, toLamp) : 1.0;
        diff += _PSXHeadColor[j].rgb * ((spread * cut * att + spill) * front * facing * deck);
        if (facingOn > 1.5) open += _PSXHeadColor[j].r * ((spread * cut * att + spill) * front * deck);

        if (specOn > 0.5)
        {
            float3 l = -d / max(dist, 0.05);
            float nh;
            if (specOn > 1.5)
            {
                nh = PSXLampImage(V, l, dist, HEAD_LENS_R, power);   // (V IS the mirror ray here)
                nh += _PSXBeamLook.z * PSXLampImage(V, l, dist, HEAD_LENS_R, power * 4.0);   // (light-1231: a small soft light, not a needle's point)
            }
            else
            {
                float3 hv = l + V;
                float3 H = hv * rsqrt(max(dot(hv, hv), 1e-6));
                nh = pow(max(saturate(dot(N + _PSXSpecBend, H)), 1e-4), power);   // (+ the water's own tilt: RAIN 2's rings, PSXSpecBend.cginc)
            }
            float reach = 1.0 - saturate(dist / (range * 1.6));
            reach *= reach;
            // Only a lamp on the seen side of the surface is mirrored in it
            // (PSXLampsCore says it at length): without this, the low eye
            // over a wet bridge deck saw the glint of a car's headlights on
            // the road BENEATH the deck, because H still leans toward N for
            // a lamp just under the plane. A hard step - every lamp above the
            // plane keeps its whole grazing streak.
            float seen = step(0.0, dot(N, l));
            spec += _PSXHeadColor[j].rgb * (max(_PSXHeadColor[j].w, 0.0) * nh * spread * front * reach * seen * deck);
        }
    }
    diff = PSXBeamSum(diff, isPaint, open);
}

// ---------------------------------------------------------------------------
//  RETROREFLECTION (night-r1 12-07, LAB row "retroreflect"; the Afterdark
//  study, M7). Lane paint carries glass beads and a guide sign's face is
//  retroreflective sheeting: each sends the light that reaches it back toward
//  where it came from, in a lobe a degree or two wide, so a driver sees his own
//  low beam come back off the paint and the signs many times brighter than off
//  any diffuse surface - the lines and signs "blaze" in the beam while the
//  asphalt beside them does not. NFS Heat's retroreflector lobe, aimed at the
//  light (the study's source).
//
//  The return is the beam's own light at the point - its spread, its flat top,
//  its plateau and reach, its deck and NIGHT 4 occlusion, its facing - times a
//  lobe on the OBSERVATION ANGLE a (at the surface, between the lamp and the
//  eye): exp2(-K (1 - cos a)). Only the CAMERA'S OWN CAR'S lamps (CarLights
//  pushes their two slots, _PSXRetroOwn; none when the camera follows no car):
//  any other lamp is metres off the eye's line and its lobe is nothing. Above
//  the low beam's flat top a diffuse surface gets nothing, but a sheet still
//  returns RETRO's w of the beam - the light a real low beam throws over its
//  cut-off, which is why an overhead sign glows in low beams at all.
//  _PSXRetro: x on, y gain, z the lobe's K, w the share kept over the cut-off.
// ---------------------------------------------------------------------------
float4 _PSXRetro;
float4 _PSXRetroOwn;   // x, y the own car's slots (-1 none), z how many (0..2)
// the row's test; a tool compiling the shader without the step (NightR1Shots' instruction counts) defines PSX_R1_NO_RETRO
#ifdef PSX_R1_NO_RETRO
#define PSX_R1_RETRO false
#else
#define PSX_R1_RETRO (_PSXRetro.x > 0.5)
#endif
float3 PSXHeadRetro(float3 wpos, float3 N, float3 V)
{
    float3 r = float3(0.0, 0.0, 0.0);
    if (_PSXRetro.x < 0.5 || _PSXRetroOwn.z < 0.5 || _PSXHeadCount < 0.5) return r;
    int n = (int)_PSXRetroOwn.z;
    [loop] for (int k = 0; k < 2; k++)
    {
        if (k >= n) break;
        int j = (int)(k == 0 ? _PSXRetroOwn.x : _PSXRetroOwn.y);
        if (j < 0 || j >= (int)_PSXHeadCount) continue;
        float3 d = wpos - _PSXHeadPos[j].xyz;
        float dist = length(d);
        float3 F = _PSXHeadFwd[j].xyz;
        float3 Rt = _PSXHeadRight[j].xyz;
        float3 U = cross(F, Rt);
        float fz = dot(d, F);
        float fx = dot(d, Rt);
        float fy = dot(d, U);
        float hz = fz * rsqrt(fx * fx + fz * fz + 1e-4);
        float spread = smoothstep(_PSXHeadFwd[j].w, _PSXHeadRight[j].w, hz);
        float slope = fy / max(fz, 0.25);
        float cut = max(1.0 - smoothstep(BEAM_CUT_LO, BEAM_CUT_HI, slope), _PSXRetro.w);
        float front = saturate(fz * 1.5);
        float range = max(abs(_PSXHeadPos[j].w), 1.0);
        float att = lerp(BEAM_NEAR, 1.0, smoothstep(BEAM_NEAR_FROM, BEAM_NEAR_TO, dist))
                  * (1.0 - smoothstep(range - BEAM_FADE_M, range, dist));
        float lit = spread * cut * att * front;
        if (lit <= 1e-4) continue;
        // not through a deck, and (NIGHT 4) not past the first solid on this bearing: the beam's own rules
        float drop = -d.y;
        float roadDrop = BEAM_DROP_M + BEAM_DROP_GRADE * length(d.xz);
        float deck = 1.0 - smoothstep(roadDrop, roadDrop + BEAM_DROP_FADE_M, drop);
        if (_PSXHeadOcc[j].y > 1.5) deck *= PSXHeadSees(wpos.xz, N, _PSXHeadOcc[j], _PSXHeadOccF[j], slope);
        else if (_PSXHeadOcc[j].y > 0.5)
        {
            float2 d0 = wpos.xz - _PSXHeadOcc[j].zw;
            float ox = dot(d0, Rt.xz), oz = dot(d0, F.xz);
            float occU = 0.5 + atan2(ox, oz) * HEAD_OCC_INV2A;
            float reachM = PSX_FIELD_LOD(_PSXHeadVis, float2(occU, _PSXHeadOcc[j].x)).r;
            [branch] if (_PSXN4Tight > 0.5)
            {
                float occT = clamp(floor(occU * 64.0 - 0.5), 0.0, 62.0);
                reachM = min(PSX_FIELD_LOD(_PSXHeadVis, float2((occT + 0.5) / 64.0, _PSXHeadOcc[j].x)).r,
                             PSX_FIELD_LOD(_PSXHeadVis, float2((occT + 1.5) / 64.0, _PSXHeadOcc[j].x)).r);
            }
            float2 occE = _PSXN4Tight > 0.5 ? float2(0.15, 0.5) : float2(0.3, 1.8);
            deck *= 1.0 - smoothstep(reachM + occE.x, reachM + occE.y, sqrt(ox * ox + oz * oz));
        }
        float3 l = -d / max(dist, 0.05);
        float facing = PSXBeamFacing(N, l);
        float lobe = exp2(-_PSXRetro.z * saturate(1.0 - dot(l, V)));
        r += _PSXHeadColor[j].rgb * (lit * deck * facing * lobe);
    }
    return r * _PSXRetro.y;
}

/// Light arriving at world point `wpos` on a surface with normal `N` from
/// every headlight in the table. Zero-cost when the count is zero (one
/// uniform branch), which is every daylight hour.
float3 PSXHeadlights(float3 wpos, float3 N)
{
    float3 diff, spec;
    PSXHeadlightsCore(wpos, N, float3(0.0, 1.0, 0.0), 1.0, 0.0, 1.0, diff, spec);
    return diff;
}

/// Diffuse (identical to PSXHeadlights) and glints at `power` in one walk.
/// `V` is the unit vector from the surface to the eye.
void PSXHeadlightsBoth(float3 wpos, float3 N, float3 V, float power, float specOn,
                       out float3 diff, out float3 spec)
{
    PSXHeadlightsCore(wpos, N, V, power, specOn, 1.0, diff, spec);
}

/// The car paint's walk: Lambert diffuse on `N`, and each lens's mirror image
/// along the mirror ray `R` in a coat of roughness `rough` (radians) - see
/// PSXLampImage.
void PSXHeadlightsPaint(float3 wpos, float3 N, float3 R, float rough, out float3 diff, out float3 spec)
{
    PSXHeadlightsCore(wpos, N, R, rough, 2.0, 2.0, diff, spec);
}

/// The glare of each lamp seen in a glossy surface (see the block above).
float3 PSXHeadlightsSpec(float3 wpos, float3 N, float3 V, float power)
{
    float3 diff, spec;
    PSXHeadlightsCore(wpos, N, V, power, 1.0, 1.0, diff, spec);
    return spec;
}

/// The beam at a point, with no surface: spread x cutoff x front x falloff,
/// no facing. A raindrop inside a low beam is lit; one above its flat top
/// is not, which is what draws the beam's shape in the rain.
float3 PSXHeadlightsAt(float3 wpos)
{
    float3 diff, spec;
    PSXHeadlightsCore(wpos, float3(0.0, 1.0, 0.0), float3(0.0, 1.0, 0.0), 1.0, 0.0, 0.0, diff, spec);
    return diff;
}
#endif
