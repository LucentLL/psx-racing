// THE LAMP CONTROL MAP - the owner's authored lit lamps, shared by
// PSX/CarPaint (the bodywork, the lamps as he painted them) and PSX/CarLens
// (the clear outer covers of a shell's lens variant).
//
// His method (Cars/R32_LightTest v01..v03, 2026-10-15/16): ONE linear map in
// the body atlas's UV layout per model, set per renderer by CarLights through
// a property block, never baked into a livery:
//   R = rear running, G = rear brake (v01),
//   B = headlight projector core, A = clear-lens scatter (v03).
// A legacy R/G map (<key>_lightmask_rg.png) never has its B/A read: CarLights
// leaves _HeadLights at 0 for it.
//
//   rear = max(R * run colour * run strength * max(running, brake * (1 - running)),
//              G * brake colour * brake strength * brake * running) * lens detail,
//   lens detail = lerp(0.55, 1, saturate(atlas.r * 2)),
//   head = (B * core + A * scatter * head detail) * low-beam colour * headlights,
//   head detail = lerp(0.3, 1, saturate(luminance(atlas) * 3)),
// so braking works with the running lights off (on the running texels, owner
// 2026-11-01: the brake texture is too bright by day) and never doubles with them on.
//
// His strengths (running 0.8, brake 7, core 3, scatter 0.65) assume an HDR
// target and a bloom threshold of 1; this camera is LDR (allowHDR false) and
// the halo is PSX/Blit's HALATION, which glows by the excess over 0.57 linear
// times the emitter mask. So, retuned for LDR:
//   * the running ring peaks near 0.5 linear - a dim red glow under the
//     halation's knee, no halo;
//   * the brake clips the red with a little green in the core (a hot lamp),
//     so it halos;
//   * the projector core clips white-hot (and halos), the scatter is a soft
//     warm lens glow under the knee - his 4.6:1 core-to-scatter, about.
// An emitter: the eye's adaptation, no exposure, no curve (PSXTone.cginc),
// added after the paint's shoulder by the caller.
//
// THE LENS SPLIT (his lens test v04, B): on a shell whose lamps sit recessed
// behind separate clear covers, 25% of the headlamp scatter and 20% of the
// rear emission move onto the outer cover; the projector core stays on the
// backing; amber reflects and does not emit (its texels are 0 in R/G). The
// body side multiplies by (1 - share * _LensLayer), the cover by the share.
#ifndef PSX_LAMPMAP_INCLUDED
#define PSX_LAMPMAP_INCLUDED

#define LAMP_RUN_COLOR       float3(1.00, 0.025, 0.010)
#define LAMP_RUN_STRENGTH    0.60
#define LAMP_BRAKE_COLOR     float3(1.00, 0.050, 0.020)
#define LAMP_BRAKE_STRENGTH  1.80
#define LAMP_DETAIL_LO       0.55
#define LAMP_HEAD_COLOR      float3(1.00, 0.86, 0.64)   // his low beam (the beam's Halogen is 1, .86, .62)
#define LAMP_HEAD_CORE       1.60   // B: the projector core - white-hot, clipped, halos
#define LAMP_HEAD_SCATTER    0.45   // A: the clear-lens scatter - a soft glow under the knee
#define LAMP_HEAD_DETAIL_LO  0.30
#define LENS_HEAD_SHARE      0.25   // of the scatter, onto a headlamp cover
#define LENS_REAR_SHARE      0.20   // of the rear emission, onto a tail cover

// THE MAP IS READ AT ITS OWN TEXELS (CARS-1219, owner 12-19 slide 2: "brake lights on headlights", the raised pop-up
// pods glowing red in the hood view). The map is a mask of lamp ROLES in the body atlas. The HD tier's map (CarHD, PC) is
// mipped and trilinear: at a grazing angle, or far off, the GPU reads a smaller mip in which a tail lamp's red texels
// have bled across the atlas onto the islands beside them - the FD's and the midship coupe's pods lie 5-6 texels (of
// 512) from the tail-lamp texels - so the pods lit as brake lamps. With _PSXLampMip0 (LAB "lampmapmip0", CarLights
// pushes it) the map is read at mip 0 only: a texel lights only where the artist painted a lamp.
float _PSXLampMip0;
#define PSX_LAMPMAP(tex, uv) (_PSXLampMip0 > 0.5 ? tex2Dlod(tex, float4((uv), 0.0, 0.0)) : tex2D(tex, (uv)))

/// The rear lamps (running/brake) at one texel, before any lens split.
/// DAYTIME BRAKING (owner, 2026-11-01: "Braking during day should use running
/// light texture, because brake light texture is too bright during day"):
/// with the running lights off, the brake lights the RUNNING texels (R) at the
/// running strength; the brake texels (G) at the brake strength need the
/// running lights on. A lamp fading between the two blends by `running`.
/// RELIEF (12-31, the Type X): a sheet that paints the lens's rings and flutes themselves, dark to light. Under the
/// brake strength above every one of them clips to the same flat red disc; at 1 the light follows the painted lens:
/// its ridges as bright as before, its grooves under half of that. Set per car (CarLights.ReliefFor), 0 = as it was.
inline float3 PSXLampRear(float2 rg, float3 atlas, float running, float brake, float relief)
{
    float lensDetail = lerp(LAMP_DETAIL_LO, 1.0, saturate(atlas.r * 2.0));
    float on = saturate(running), brk = saturate(brake);
    float3 run = rg.x * LAMP_RUN_COLOR * (LAMP_RUN_STRENGTH * max(on, brk * (1.0 - on)));
    float3 stop = rg.y * LAMP_BRAKE_COLOR * (LAMP_BRAKE_STRENGTH * brk * on);
    float3 cut = rg.y * float3(1.00, 0.030, 0.012) * (lerp(0.42, 1.25, saturate((atlas.r - 0.05) * 3.3)) * brk * on);
    return lerp(max(run, stop) * lensDetail, max(run * lensDetail, cut), relief);
}

/// The headlamp's scatter (A) at one texel, before any lens split.
inline float3 PSXLampScatter(float a, float3 atlas, float head)
{
    float detail = lerp(LAMP_HEAD_DETAIL_LO, 1.0, saturate(dot(atlas, float3(0.2126, 0.7152, 0.0722)) * 3.0));
    return a * (LAMP_HEAD_SCATTER * detail * saturate(head)) * LAMP_HEAD_COLOR;
}

/// The headlamp's projector core (B) at one texel: always on the backing.
inline float3 PSXLampCore(float b, float head)
{
    return b * (LAMP_HEAD_CORE * saturate(head)) * LAMP_HEAD_COLOR;
}

#endif
