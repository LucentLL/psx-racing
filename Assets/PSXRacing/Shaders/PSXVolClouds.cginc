// THE VOLUMETRIC CLOUDS (2026-10-25). The owner, of the dynamic sky he plays
// with: "Those clouds need to be overhauled because they look strange and too
// repetitive" - the cumulus were clusters of SPHERES dealt onto a 2.8 km grid
// (AtmoPuff), the same few cotton balls in rows to the horizon. He chose real
// volumetric clouds: 3D cloud bodies ray-marched through a slab of layered
// noise, lit by the sun, drifting; cheap because they are drawn small and
// reused across frames.
//
// THE TECHNIQUE (Schneider's Nubis, sized for WebGL 2):
//   * WHERE CLOUD MAY STAND - a 2D weather map (tools/sky/gen_cloud_noise.py,
//     46 km tile): R coverage (equalised, so a coverage of 0.4 is 40% of the
//     ground), G kind (flat fair-weather humilis .. towering congestus), B a
//     base-height jitter. The day's weather (DynamicSky.Configure from
//     Seasons.Now's SKY layer) sets the threshold, the kind bias, the slab
//     and an overcast DECK.
//   * THE BODY - a 128^3 Perlin-Worley texture, cut by the coverage and a
//     height profile (round base, crown tapering later the taller the kind),
//     eroded by a 64^3 Worley fbm: wisps under the base, billows on top.
//   * THE LIGHT - Beer's law toward the light over five samples (930 m),
//     three scattering octaves (Wrenninge) through a two-lobe phase: a
//     silver lining toward a low sun, bright flanks, dark cores; ambient from
//     the sky above (crowns) and from the ground below (bases, and a lit
//     city's glow at night). Far clouds fade into the haze (aerial).
//   * THE COST - not marched per screen pixel. The clouds live in a DOME MAP
//     (direction -> cloud, 2048 x 512: azimuth across, sqrt(elevation) up so
//     the horizon gets the rows), and each frame marches ONE texel of every
//     4 x 4 block (65k rays, a compact 512 x 128 target - no divergence), the
//     other fifteen reprojected from the last frame by the eye's move and the
//     wind. Every view - the main camera, the mirrors, the reflection faces,
//     the car paint's panorama - reads the same map: one texture fetch.
//
// The map stores the cloud's response, not its colour: R light (sun or moon,
// phase and Beer included), G sky light from above, B light from below, A the
// transmittance of the sky behind. PSXDynamicSky multiplies in the hour's
// colours, so the same map serves any tint.
#ifndef PSX_VOLCLOUDS_INCLUDED
#define PSX_VOLCLOUDS_INCLUDED

sampler2D _PSXVolMap;
float _PSXVolOn;          // 1 = these clouds (VolumetricClouds.Active), 0 = the old puffs
float4 _PSXVolCov;        // x coverage, y kind bias (0 flat .. 1 towering), z overcast deck 0..1, w storm 0..1
float4 _PSXVolSlab;       // x cloud base (m over the eye's ground), y tallest cumulus (m over base), z deck thickness (m), w cirrus 0..1
float4 _PSXVolLightDir;   // xyz toward the light the clouds are lit by (the sun; the moon at night)
float4 _PSXVolEye;        // xz where the map was marched from (world)

// THE CITY'S GLOW, declared here so the clouds can take it on their bases;
// PSX/Sky draws it in the air (CityGlow) - see the note there.
float4 _PSXCityGlow;
float4 _PSXCityGlowCol;

#define VOL_PI          3.14159265
#define VOL_EYE_ALT     2.0
#define VOL_MAX_T       80000.0   // a cloud deck farther than this is haze
#define VOL_AERIAL      30000.0   // e-folding range of a cloud into the haze (m)

/// Dome map layout: u = azimuth (PSXSkyIn's: atan2(z, x)), v = sqrt of the
/// elevation's share of 90 degrees - a quarter of the rows for the lowest
/// 5.6 degrees, where the far clouds are thin lines.
float2 VolUV(float3 dir)
{
    float u = atan2(dir.z, dir.x) * (0.5 / VOL_PI) + 0.5;
    float el = asin(clamp(dir.y, 0.0, 1.0)) * (2.0 / VOL_PI);
    return float2(u, sqrt(el));
}

float3 VolDir(float2 uv)
{
    float az = (uv.x - 0.5) * (2.0 * VOL_PI);
    float el = uv.y * uv.y * (0.5 * VOL_PI);
    float ce = cos(el);
    return float3(ce * cos(az), sin(el), ce * sin(az));
}

/// Roughly how far the clouds are along dir: the range to the middle of the
/// base layer, over a round earth. Reprojection and the city's glow use it.
float VolCloudRange(float3 dir)
{
    float3 o = float3(0.0, 6360e3 + VOL_EYE_ALT, 0.0);
    float r = 6360e3 + _PSXVolSlab.x + 350.0;
    float b = dot(o, dir);
    float c = dot(o, o) - r * r;
    float t = -b + sqrt(max(b * b - c, 0.0));
    return clamp(t, 300.0, VOL_MAX_T);
}

// ==== CLOUDS THAT STAND (clouds-1224; VolumetricClouds.Calm, LAB "cloudcalm"; _PSXVolCalm.x 0 = as it was) ====
// The owner, 12-24: "Clouds are too...detailed? I see individual shadows and clouds actively bubbling. It is rare to see
// on real clouds, and much slower/subtler." What boiled, measured with the eye carried along by the wind, where a cloud
// that only drifts gives the same picture for ever:
//   * the body, its billows and the field it stands in each went at a speed of its own (1.06, 1.12, 1 times the wind) and
//     climbed at 0.7 and 1.1 m/s: the lumps slid through their cloud. NEW: one wind for all three, and a climb of a
//     tenth of that - a heap drifts, and is another heap after a quarter of an hour, not after one minute.
//   * the map's grain: every texel's march began at a new random depth each turn. NEW: each texel has a sequence of its
//     own that fills the step evenly (the golden ratio's), so a few turns are the whole step and nothing is left to crawl.
//   * the map was carried on to the eye's new place every frame, as if every cloud were at the base's own range: at speed
//     the towers were dragged and pulled back. NEW: the map stands for the sixteen frames of a turn, the FETCH leans to
//     where the eye has come (_PSXVolHere), and how far a cloud is comes out of a small march (_PSXVolRange).
//   * the fine edge's billows lay on spheres up to twice as near or far as the cloud and slid over it: NEW: spheres of
//     the cloud's own range, half as far apart, and a gentler cut.
// THE LIGHT ON THEM is a second switch (VolumetricClouds.Soft, LAB "cloudsoft"; _PSXVolLook.x 0 = as it was): "too
// detailed", "I see individual shadows". The body is noise with lumps 1.4 km across, and the light was marched through that
// same noise: every lump had a lit side and a shadow of its own, so one cloud was a heap of pebbles with dark pits. NEW:
//   * ONE LIGHT TO A CLOUD: the light goes 2.6 km through a body melted together over about a kilometre and a half. What
//     is left is the cloud's own lit side, far side and base; the lumps show in the outline only.
//   * fewer, wider forms on one common base; loose scraps with no cloud around them are not there at all.
//   * A CLOUD HAS NO SKIN: its water rises slowly from the rim inward, so the outline is a feather.
//   * its field is a grid 180 m a cell, which stood up as straight walls: a heap leans and narrows toward its crown.
//   * a far heap lies deeper in the air and nearer to the sky's own colour.
#ifndef SHADER_API_MOBILE
#define VOL_CALM 1
float4 _PSXVolTurn;       // the weather map turned: xy cosine and sine, zw the way after it (m); VolumetricClouds.TurnDeg
float4 _PSXVolCalm;       // x 1 = the clouds stand (drift as one piece), y how deep the billows cut the soft look's outline (VOL_EROSION as it was), z how much its lumps of 200 to 500 m push the outline about, w how far they bend the field's own edge (1 = 900 m a unit of noise)
float4 _PSXVolLook;       // x how much wider the lumps are than VOL_SHAPE_TILE (0 = the old light), y the blur of the light's body (mips), z how far the air lets a cloud be seen (m, e-folding), w how much a heap narrows toward its crown
float4 _PSXVolForm;       // x how solid a full field is (0.58 as it was), y the spread of the bases (m, 320), z how far a heap's side leans (1 = 250 m), w 1 = no loose scraps
float4 _PSXVolThin;       // x how thin the rim of a heap is (0 a shell .. 1 a slow rise), y how thick its heart, z a crease between two billows is this much darker, w how thick the cloud is for the light
float4 _PSXVolSoft;       // x how much further the light goes on into the heap (0 as it was .. 1), y the mips far away, z the light from above likewise, w the fine edge's gentleness
float4 _PSXVolBody;       // xy how far the body has slid over its field (m), z how far it has climbed, w how far (m) the billows push the place where it is read; _PSXVolBits: the billows cut out of it, likewise, w how much of the body's smallest lumps is melted together (mips)
float4 _PSXVolBits;
// THE SECOND STRENGTH (12-25; VolumetricClouds.White, LAB "cloudwhite", with CLOUDS THAT STAND only; 0 = as above). Beside two of the
// owner's photographs of fair weather heaps (ART Reference_Photos S3b, S5) ours were gray stones with dark patches, cut out with a
// knife: 37 % of a heap's face was darker than 70 % of its brightest part (theirs: 0 and 6 %) and an outline was 2.4 px of 1280 wide
// (theirs: 3.5 and 8). NEW:
//   * LIGHT FILLS THE HEAP: what the deeper scattering loses is mostly given back, so shade between two lumps is a tint, not a
//     hole. The base stays the darkest part, evenly, by its height alone.
//   * A RIM THINS OUT: below a middling density a heap is thinner still and torn into threads; the fine edge plays on that rim
//     and no longer cuts it.
//   * a scrap with little field under it is torn up: no lone round puffs.
// An overcast deck, a storm and a shower's own cloud keep today's light and edge.
float _PSXVolWhite;
float _PSXVolShade;       // 0 every lump has its shade (today), 1 a heap has one
float4 _PSXVolHere;       // xyz how far the eye and the wind have come since the map's place (m)
sampler2D _PSXVolRange;   // r the sum of weight / km, g the weight: how far the cloud in this direction is

/// How far the cloud along dir is, from the small march; the base layer's range where there is none.
float VolSeenRange(float3 dir)
{
    float2 r = tex2Dlod(_PSXVolRange, float4(VolUV(dir), 0, 0)).rg;
    float deck = VolCloudRange(dir);
    return (r.g + 0.02) / (r.r * 0.001 + 0.02 / deck);
}

/// (the second strength) how much of a small bright disc shows through a cloud that lets t of the sky through.
float VolSeenThrough(float t) { return smoothstep(0.07, 0.40, t); }

/// x the distance of the heap there (evened over four degrees, the open sky beside it not counted), y 1 = it changes too fast for
/// the billows: a near heap's rim before a far one, and the lowest rows, where a degree is kilometres.
float2 VolHeapRange(float3 dir)
{
    float2 uv = VolUV(dir), e = float2(1.0 / 256.0, 1.0 / 64.0);
    float2 a = tex2Dlod(_PSXVolRange, float4(uv.x - e.x, uv.y, 0, 1.0)).rg, b = tex2Dlod(_PSXVolRange, float4(uv.x + e.x, uv.y, 0, 1.0)).rg;
    float2 c = tex2Dlod(_PSXVolRange, float4(uv.x, uv.y - e.y, 0, 1.0)).rg, d = tex2Dlod(_PSXVolRange, float4(uv.x, uv.y + e.y, 0, 1.0)).rg;
    // (the weights are added up, not the distances: where a place begins to have a cloud its distance came in with a jump)
    float2 m = a + b + c + d;
    float mean = (m.g + 0.0005) / (m.r * 0.001 + 0.0005 / VolCloudRange(dir));
    float4 l = log((float4(a.g, b.g, c.g, d.g) + 0.05) / (float4(a.r, b.r, c.r, d.r) * 0.001 + 0.05 / mean));
    // (how many times over it changes in a radian)
    float2 g = float2(l.y - l.x, l.w - l.z) / (2.0 * e * float2(2.0 * VOL_PI * max(sqrt(1.0 - dir.y * dir.y), 0.2), VOL_PI * max(uv.y, 0.05)));
    return float2(mean, smoothstep(1.5, 4.0, length(g)));
}
#endif

// ==== THE EDGE OF A HEAP (eyes 12-21; VolumetricClouds.FineEdges, LAB "cloudedge"; _PSXVolFine.x 0 = as it was) ====
// The map is 0.18 degrees a texel and the fetch below blurs three of them: on the owner's window a cumulus has no feature
// under twelve pixels, and reads as a white soap blob with a soft rim (his PC128 slide 14, PC132 slide 5). The map knows
// where the heap is; its cauliflower edge is cut HERE, per screen pixel, with the erosion noise the march itself uses
// (64^3 Worley fbm): the soft rim is a ramp of opacity, and the noise says where along that ramp the cloud ends. A second
// look a tenth of a degree toward the light shades the billows. Never on an overcast deck (no edge there); what the haze
// takes from a far cloud is taken out first and given back after.
// THE BILLOWS RIDE WITH THE CLOUD: they are read on a sphere round the eye that is moved by the eye's own travel and the
// wind (_PSXVolDrift), 1.5, 3, 6, 12 or 24 km out, the two nearest the cloud's own distance blended - so they slide past at
// the cloud's pace, not the car's. Out to 6 km they are a real cumulus's lumps (58, 29 and 14 m), farther they keep their
// size on the screen (0.55, 0.28 and 0.14 degrees). Two fetches a sphere, at two sizes, so that no tile shows. Not on a
// phone: its shaders do not hold a line of this.
#ifndef SHADER_API_MOBILE
sampler3D _PSXVolFineTex;
float4 _PSXVolFine;       // x 1 = on, y noise tiles a unit of direction (57 degrees), z the noise's low end, w its high end
float4 _PSXVolDrift;      // xyz how far the eye and the wind have come through the cloud field (m)

float VolBillow(float3 d, float r)
{
    float3 p = (d * r + _PSXVolDrift.xyz) * (_PSXVolFine.y / max(r, 6000.0));
    float3 q = float3(p.x * 0.80 - p.z * 0.60, p.y * 0.96 + p.x * 0.28, p.x * 0.60 + p.z * 0.80);
    return tex3Dlod(_PSXVolFineTex, float4(q, 0.0)).r * 0.6 + tex3Dlod(_PSXVolFineTex, float4(q.zxy * 0.37 + 0.31, 0.0)).r * 0.4;
}

float VolBillows(float3 d, float r, float f)
{
    // (the mean of two noises is flatter than one: its contrast is given back)
    float n = lerp(VolBillow(d, r), VolBillow(d, r * 2.0), f);
    n = (n - 0.5) / sqrt(f * f + (1.0 - f) * (1.0 - f)) + 0.5;
    return saturate((n - _PSXVolFine.z) / max(_PSXVolFine.w - _PSXVolFine.z, 0.05));
}

// The same edge under CLOUDS THAT STAND: the spheres lie at the cloud's own range, a factor 1.41 apart, so what slides is
// a sixth of the parallax at most; the ramp is longer and the billows only touch the light. (dir is the map's own.)
float4 VolFineCalm(float3 dir, float range, float4 m)
{
    float top = exp(-range / _PSXVolLook.z);
    float a = saturate((1.0 - m.a) / max(top, 0.05));
    float k = (1.0 - saturate(_PSXVolCov.z)) * (1.0 - smoothstep(0.70, 0.95, a));   // the heart of a heap is left alone: no pale flecks on it
    [branch] if (k <= 0.001 || a <= 0.004) return m;
    float o = clamp(log2(range / 1060.0) * 2.0, 0.0, 9.999), oi = floor(o), of = smoothstep(0.0, 1.0, o - oi);
    float r = 1060.0 * exp2(oi * 0.5);
    float n = lerp(VolBillow(dir, r), VolBillow(dir, r * 1.41421), of);
    n = (n - 0.5) / sqrt(of * of + (1.0 - of) * (1.0 - of)) + 0.5;
    n = saturate((n - _PSXVolFine.z) / max(_PSXVolFine.w - _PSXVolFine.z, 0.05));
    float e = saturate((a - lerp(lerp(0.55, 0.28, _PSXVolSoft.w), lerp(0.10, 0.06, _PSXVolSoft.w), n)) / lerp(0.45, 0.62, _PSXVolSoft.w));
    e = lerp(a, e * e * (3.0 - 2.0 * e), k);
    return float4(m.rgb * (e / a), 1.0 - (1.0 - m.a) * (e / a));
}

// THE BILLOWS BELONG TO THE CLOUD (12-25; the second strength). On the spheres above they slid over a cloud that only drifted, by as much
// as its distance differs from the sphere's: of the 1.9 px a heap's pattern changed in ten seconds 1.2 were theirs, and what the owner
// calls bubbling. Here they are read at the cloud's own place in the field, on a plane that faces the eye: one plane to every 20
// degrees of the sky, so that a heap's depth hardly counts (read in space, the steep rim of a heap squeezed them into lines).
float VolBillowOn(float3 at, float az, float el, float s)
{
    float2 a = float2(az * (6.2831853 / 18.0), (el + 0.5) * (6.2831853 / 18.0)), sn, cs;
    sincos(a, sn, cs);
    float2 c = float2(dot(at, float3(-sn.x, 0.0, cs.x)), dot(at, float3(-cs.x * sn.y, cs.y, -sn.x * sn.y))) * s;
    float z = frac(az * 0.381966 + el * 0.7236);
    return tex3Dlod(_PSXVolFineTex, float4(c, z, 0.0)).r * 0.6 + tex3Dlod(_PSXVolFineTex, float4(c.yx * 0.37 + 0.31, z + 0.43, 0.0)).r * 0.4;
}
float VolBillowHeld(float3 dir, float range, float ball)
{
    float3 p = float3(frac(atan2(dir.z, dir.x) / 6.2831853) * 18.0, max(asin(saturate(dir.y)) * (18.0 / 6.2831853) - 0.5, 0.0), clamp(log2(range / 1060.0) * 2.0, 0.0, 9.999));
    float3 i = floor(p), f = smoothstep(0.35, 0.65, p - i);
    float n = 0.0, q = 0.0;
    [loop]
    for (int k = 0; k < 8; k++)
    {
        float3 b = float3(k & 1, (k >> 1) & 1, k >> 2), w3 = lerp(1.0 - f, f, b);
        float w = w3.x * w3.y * w3.z;
        [branch] if (w > 0.001)
        {
            float3 c = i + b;
            float r = 1060.0 * exp2(c.z * 0.5);      // (small on the near clouds, a photograph's torn outline; large on the far ones, where small ones are a lace of dots)
            float3 at = dir * lerp(range, r, ball) + _PSXVolDrift.xyz;      // (ball 1: on the sphere of that size, where its own distance will not do)
            n += w * (VolBillowOn(at, c.x >= 18.0 ? 0.0 : c.x, c.y, lerp(24.0, _PSXVolFine.y, smoothstep(2500.0, 9000.0, r)) / max(r, 2700.0)) - 0.5);
            q += w * w;
        }
    }
    return n / sqrt(max(q, 0.01)) + 0.5;
}

// Today's edge and its light on the billows, held to its heap: the spheres stand at the cloud's own range (as above).
float4 VolFineStand(float3 dir, float range, float4 m)
{
    float k = 1.0 - saturate(_PSXVolCov.z);
    float top = exp(-range / VOL_AERIAL);
    float a = saturate((1.0 - m.a) / max(top, 0.05));
    [branch] if (k <= 0.001 || a <= 0.004) return m;
    float white = _PSXVolWhite * (1.0 - saturate(_PSXVolCov.w));
    [branch] if (white > 0.0)
    {
        // (the rim is the march's: the billows only roughen it)
        float2 heap = VolHeapRange(dir);
        float n = 0.0;
        [branch] if (heap.y < 1.0) n = (VolBillowHeld(dir, heap.x, 0.0) - 0.5) * (1.0 - heap.y);
        [branch] if (heap.y > 0.0) n += (VolBillowHeld(dir, heap.x, 1.0) - 0.5) * heap.y;
        n = n / sqrt(heap.y * heap.y + (1.0 - heap.y) * (1.0 - heap.y)) + 0.5;
        float b = saturate((n - _PSXVolFine.z) / max(_PSXVolFine.w - _PSXVolFine.z, 0.05));
        float s = saturate(a + (b - 0.6) * lerp(3.2, 2.4, smoothstep(2500.0, 9000.0, range)) * a * (1.0 - a));
        s = lerp(a, lerp(s, s * s * (3.0 - 2.0 * s), 0.3), k * white);
        return float4(m.rgb * (s / a), 1.0 - (1.0 - m.a) * (s / a));
    }
    float o = clamp(log2(range / 1060.0) * 2.0, 0.0, 9.999), oi = floor(o), of = smoothstep(0.0, 1.0, o - oi);
    float r = 1060.0 * exp2(oi * 0.5), flat = 1.0 / sqrt(of * of + (1.0 - of) * (1.0 - of));
    float3 L = normalize(_PSXVolLightDir.xyz);
    float3 t = L - dir * dot(L, dir), d2 = normalize(dir + t * (0.0022 / max(length(t), 0.05)));
    float2 n = float2(lerp(VolBillow(dir, r), VolBillow(dir, r * 1.41421), of), lerp(VolBillow(d2, r), VolBillow(d2, r * 1.41421), of));
    n = saturate(((n - 0.5) * flat + 0.5 - _PSXVolFine.z) / max(_PSXVolFine.w - _PSXVolFine.z, 0.05));
    float e = saturate((a - lerp(0.55, 0.10, n.x)) / 0.45);
    e = e * e * (3.0 - 2.0 * e);
    e = lerp(a, e, k);
    float lit = lerp(1.0, min(0.80 + 0.40 * saturate(0.5 + (n.x - n.y) * 1.6), 1.05), k * lerp(1.0, 0.40, saturate(a * 2.5 - 1.5)));
    return float4(m.rgb * (e / a) * float3(lit, lerp(1.0, lit, 0.5), 1.0), 1.0 - (1.0 - m.a) * (e / a));
}

float4 VolFine(float3 dir, float4 m)
{
    float range = VolCloudRange(dir);
    float k = 1.0 - saturate(_PSXVolCov.z);
    float top = exp(-range / VOL_AERIAL);
    float a = saturate((1.0 - m.a) / max(top, 0.05));
    [branch] if (k <= 0.001 || a <= 0.004) return m;
    float o = clamp(log2(range / 1500.0), 0.0, 3.999), oi = floor(o), of = smoothstep(0.0, 1.0, o - oi);
    float r = 1500.0 * exp2(oi);
    float3 L = normalize(_PSXVolLightDir.xyz);
    float3 t = L - dir * dot(L, dir);
    float n = VolBillows(dir, r, of);
    float n2 = VolBillows(normalize(dir + t * (0.0022 / max(length(t), 0.05))), r, of);
    float e = saturate((a - lerp(0.55, 0.10, n)) / 0.45);
    e = lerp(a, e * e * (3.0 - 2.0 * e), k);
    // (the body's own light and dark are the march's: inside a heap the billows only touch them)
    float lit = lerp(1.0, min(0.80 + 0.40 * saturate(0.5 + (n - n2) * 1.6), 1.05), k * lerp(1.0, 0.40, saturate(a * 2.5 - 1.5)));
    return float4(m.rgb * (e / a) * float3(lit, lerp(1.0, lit, 0.5), 1.0), 1.0 - (1.0 - m.a) * (e / a));
}
#endif

/// The cloud along dir, as the map holds it (no mips: a plain fetch has no
/// seam at the azimuth wrap).
/// SOFTENED (owner, 2026-11-02: the clouds look "too pixelated, like they're
/// being viewed through a microscope... you can see the individual particles
/// from far away"). A map texel is ~0.18 degrees - five or six screen pixels
/// - and each holds ONE jittered march of its ray, refreshed one frame in
/// sixteen: neighbouring texels hit and missed a thin cloud on different
/// slices, and the sky drew that grain texel by texel as soft dots. Four
/// bilinear taps half a texel off each way (a 1-2-1 tent over 3 x 3 texels):
/// the grain averages out at the size a texel is drawn, the cloud's shape -
/// tens of texels across - stays. (A wider 0.75 texel tent smeared the small
/// far cumulus: three blind judges all chose this one.)
float4 VolFetch(float3 dir)
{
#ifdef VOL_CALM
    float range = 0.0;
    [branch] if (_PSXVolCalm.x > 0.5)
    {
        range = VolSeenRange(dir);
        dir = normalize(dir * range + _PSXVolHere.xyz);
    }
#endif
    float2 uv = VolUV(dir);
    float2 o = float2(0.5 / 2048.0, 0.5 / 512.0);   // the map: VolumetricClouds.MapW x MapH
    float4 m = 0.25 * (tex2D(_PSXVolMap, uv + float2( o.x,  o.y)) + tex2D(_PSXVolMap, uv + float2(-o.x,  o.y)) +
                       tex2D(_PSXVolMap, uv + float2( o.x, -o.y)) + tex2D(_PSXVolMap, uv + float2(-o.x, -o.y)));
#ifndef SHADER_API_MOBILE
    [branch] if (_PSXVolFine.x > 0.5)
    {
        [branch] if (_PSXVolCalm.x > 0.5) { [branch] if (_PSXVolLook.x > 0.0) m = VolFineCalm(dir, range, m); else m = VolFineStand(dir, range, m); } else m = VolFine(dir, m);
    }
#endif
    return m;
}

/// A lit city lights the cloud over it: the glow's colour by how far the
/// cloud's base along dir lies from the city's heart, in its radii.
float3 VolCityUnder(float3 dir)
{
    if (_PSXCityGlow.w <= 0.0) return float3(0, 0, 0);
    float2 p = _PSXVolEye.xz + dir.xz * VolCloudRange(dir);
    float r = length(p - _PSXCityGlow.xz) / max(_PSXCityGlow.y, 1.0);
    return _PSXCityGlowCol.rgb * (_PSXCityGlow.w * exp(-r * r));
}

#ifdef PSX_VOLCLOUDS_MARCH
// ---- the march (Hidden/PSX/VolClouds only) -------------------------------
sampler3D _PSXVolShape;
sampler3D _PSXVolDetail;
sampler2D _PSXVolWeather;
float4 _PSXVolWind;       // xy the field's drift (m), z the shapes' slow rise (m), w frame
float4 _PSXVolSteps;      // x view steps, y step floor (m), z march span cap (m), w jitter on

#define VOL_WEATHER_TILE 46000.0
#define VOL_SHAPE_TILE   5750.0    // 46 km / 8: one cell of the body ~1.4 km
#define VOL_DETAIL_TILE  821.0     // the body's tile / 7
#define VOL_SHAPE_UP     0.77      // the body's noise stretched 1.3x upward: heaps, not layers
#define VOL_SIGMA        0.04      // extinction per metre at density 1
#define VOL_EROSION      0.30
#define VOL_MAX_STEPS    64
// The erosion's detail (13 m cells) is sampled without mips: past a few km a
// march step and a map texel span hundreds of its cells, and it read as
// glitter - the "individual particles" seen from far away. It fades to its
// AVERAGE between these ranges (m) - to nothing, the far clouds lost no
// density to it and came out fuller than the same clouds near; the body's
// billows (45 m cells) stay.
#define VOL_DETAIL_NEAR  5000.0
#define VOL_DETAIL_FAR   20000.0

struct VolColumn
{
    float cov;      // 0..1 how much of a cloud field this column is
    float kind;     // 0 flat humilis .. 1 towering congestus
    float baseAlt;  // its base (m)
    float thick;    // base to crown (m)
    float fill;     // 1 in the middle of a shower's cloud: one solid mass, broken only toward its edge
};

// THE CLOUDS THAT RAIN (weatherlayers-1223; ShowersDriver.Sky): under each shower the field is filled up, its base lower and
// its crown up to _PSXVolCells.z over it, so a shower's cloud is the thickest and the darkest about, in the same noise and the
// same drift as the rest.
float4 _PSXVolCells;      // x on, y how much lower its base (m), z base to crown (m)
float4 _PSXShowerC0, _PSXShowerC1, _PSXShowerC2, _PSXShowerC3, _PSXShowerC4, _PSXShowerC5;
float VolCell(float2 xz, float4 c)
{
    float2 d = (xz - c.xy) * c.z;
    float k = saturate((1.0 - dot(d, d)) * 1.7);
    return k * k * (3.0 - 2.0 * k) * c.w;
}

/// at: where its field is read (xz, or beside it where a heap leans); spread: how far apart the bases of two clouds are (m)
VolColumn VolColumnFrom(float2 xz, float2 at, float spread, float mip)
{
    float2 q = at + _PSXVolWind.xy;
    #ifdef VOL_CALM
    // TURNED by 23.5 degrees, with CLOUDS: SLOW DRIFT only, and not under a deck (it hides the lines). The map's few heaps stood in
    // lines to the north, up to six behind each other from where his races start (over the road at I-485). Turned about this point the
    // longest line from there has four, in any direction (chance makes five); and on no day of the year does a start's sky
    // hold a tenth more or less cloud than it did (counted offline from the map, 12-25). Showers' cells stay where they are.
    if (_PSXVolCalm.x > 0.5 && _PSXVolCov.z <= 0.0) q = float2(dot(q, _PSXVolTurn.xy * float2(1, -1)), dot(q, _PSXVolTurn.yx)) + _PSXVolTurn.zw;
    #endif
    float4 wm = tex2Dlod(_PSXVolWeather, float4(q * (1.0 / VOL_WEATHER_TILE), 0, mip));
    VolColumn c;
    float C = _PSXVolCov.x;
    c.cov = smoothstep(1.0 - C - 0.12, 1.0 - C + 0.16, wm.r);
    c.kind = saturate(wm.g * 0.6 + _PSXVolCov.y * 0.7 - 0.15);
    c.baseAlt = _PSXVolSlab.x + (wm.b - 0.5) * spread;
    c.thick = lerp(400.0, max(_PSXVolSlab.y, 400.0), c.kind) * (0.6 + 0.4 * c.cov);
    c.fill = 0.0;
    [branch] if (_PSXVolCells.x > 0.5)
    {
        float k = max(max(max(VolCell(xz, _PSXShowerC0), VolCell(xz, _PSXShowerC1)), max(VolCell(xz, _PSXShowerC2), VolCell(xz, _PSXShowerC3))),
                      max(VolCell(xz, _PSXShowerC4), VolCell(xz, _PSXShowerC5)));
        [branch] if (k > 0.0)
        {
            c.fill = k; c.cov = max(c.cov, k); c.kind = lerp(c.kind, max(c.kind, 0.85), k);
            c.baseAlt -= k * _PSXVolCells.y; c.thick = lerp(c.thick, max(c.thick, _PSXVolCells.z), k);
        }
    }
    return c;
}
VolColumn VolColumnAt(float2 xz) { return VolColumnFrom(xz, xz, 320.0, 0.0); }

#ifdef VOL_CALM
/// The body for CLOUDS THAT STAND: it goes with its field. mip: how much of its smallest lumps is melted together; wide:
/// how much wider than the noise's own tile.
float VolShapeCalm(float2 xz, float alt, float mip, float wide)
{
    float2 q = xz + _PSXVolWind.xy + _PSXVolBody.xy;
    q = float2(q.x * 0.917 - q.y * 0.399, q.x * 0.399 + q.y * 0.917);
    float k = 1.0 / (VOL_SHAPE_TILE * wide);
    return tex3Dlod(_PSXVolShape, float4(q.x * k, (alt + _PSXVolBody.z) * VOL_SHAPE_UP * k, q.y * k, mip)).r;
}

/// The column under a heap that leans: the field is read up to 380 m beside, by a slow wave of place and height, and by
/// push (m), the body's own noise. mip: how blurred the field is read (its cells of 180 m: the light
/// would show them; nor does it follow the short wave, which drew patches of light and shade inside a heap).
VolColumn VolColumnSoft(float2 xz, float alt, float2 push, float mip)
{
    float2 p = xz + _PSXVolWind.xy;
    float2 way = 250.0 * sin(p.yx * 0.0021 + alt * float2(0.0019, -0.0016)) + (mip > 0.0 ? 0.0 : 130.0) * sin(p * 0.0053 + alt * float2(-0.0035, 0.0041) + 1.7);
    return VolColumnFrom(xz, xz + way * _PSXVolForm.z + push, _PSXVolForm.y, mip);
}
#endif

float VolShapeAt(float2 xz, float alt)
{
    // The shapes ride a touch faster than their fields, and off the world's
    // axes (23.5 degrees), so no tile edge ever lines up with a road.
    float2 q = xz + _PSXVolWind.xy * 1.06;
    q = float2(q.x * 0.917 - q.y * 0.399, q.x * 0.399 + q.y * 0.917);
    return tex3Dlod(_PSXVolShape, float4(q.x * (1.0 / VOL_SHAPE_TILE), (alt + _PSXVolWind.z) * (VOL_SHAPE_UP / VOL_SHAPE_TILE),
                                         q.y * (1.0 / VOL_SHAPE_TILE), 0)).r;
}

/// A cumulus' density with height (hf = 0 base .. 1 crown): a round base
/// over the bottom 8%, a body, a crown that tapers - later for a tall kind.
float VolProfile(float hf, float kind)
{
    float b = saturate(hf * 12.0);
    float t = 1.0 - smoothstep(lerp(0.22, 0.6, kind), 1.0, hf);
    return b * (2.0 - b) * t;
}

/// Density at a point (no erosion), and how far up its cloud it is.
float VolDensity(VolColumn c, float alt, float shape, out float hf)
{
    hf = (alt - c.baseAlt) / c.thick;
    float d = 0.0;
    if (hf > 0.0 && hf < 1.0 && c.cov > 0.0)
    {
        // Coverage carves the noise: a thin field leaves only the noise's
        // peaks (small separate clouds), a full one merges them.
        float lo = 1.0 - c.cov * 0.58;
        d = saturate((shape * VolProfile(hf, c.kind) - lo) / (1.0 - lo));
        // (the carving above leaves holes in the fullest field: no rain falls out of blue sky)
        if (c.fill > 0.0) d = max(d, smoothstep(0.0, 1.0, (c.fill * 1.5 + shape - 1.0) * 1.3) * VolProfile(hf, c.kind) * (0.30 + 0.45 * shape));
    }
    // THE OVERCAST DECK: a layer with a lumpy base (the same noise), as
    // thick as the weather says, under or around the cumulus.
    if (_PSXVolCov.z > 0.0)
    {
        float db = _PSXVolSlab.x - 120.0 + (shape - 0.5) * 300.0;
        float dt = _PSXVolSlab.x + _PSXVolSlab.z;
        float deck = smoothstep(db, db + 160.0, alt) * (1.0 - smoothstep(dt - 280.0, dt + 60.0, alt));
        float dd = deck * _PSXVolCov.z * (0.22 + 0.5 * shape);
        if (dd > d) { d = dd; hf = saturate((alt - db) / max(dt - db, 1.0)); }
    }
    return d;
}

/// Henyey-Greenstein, scaled so isotropic is 1.
float VolHG(float c, float g)
{
    float g2 = g * g;
    return (1.0 - g2) / pow(max(1.0 + g2 - 2.0 * g * c, 1e-4), 1.5);
}

#ifdef VOL_CALM
/// CLOUDS THAT STAND: VolMarch with one wind and one slow climb for the field, the body and its billows; the same light.
float4 VolMarchCalm(float3 dir, float jitter)
{
    if (dir.y < 0.0) return float4(0, 0, 0, 1);
    float3 o = float3(0.0, 6360e3 + VOL_EYE_ALT, 0.0);
    float lo = _PSXVolSlab.x - 330.0;
    float hi = max(_PSXVolSlab.x + 170.0 + _PSXVolSlab.y, _PSXVolSlab.x + _PSXVolSlab.z + 80.0);
    if (_PSXVolCells.x > 0.5) { lo -= _PSXVolCells.y; hi = max(hi, _PSXVolSlab.x + 100.0 + _PSXVolCells.z); }
    float t0 = AtmoRaySphere(o, dir, 6360e3 + lo).y;
    float t1 = AtmoRaySphere(o, dir, 6360e3 + hi).y;
    if (t0 > VOL_MAX_T) return float4(0, 0, 0, 1);
    float steps = _PSXVolSteps.x;
    float tEnd = min(min(t1, t0 + _PSXVolSteps.z), VOL_MAX_T);
    float ds = max((tEnd - t0) / steps, _PSXVolSteps.y);
    float t = t0 + ds * jitter;

    float3 L = normalize(_PSXVolLightDir.xyz);
    float cosT = dot(dir, L);
    // Three octaves of scattering (Wrenninge): each dimmer, less peaked and
    // reaching deeper - the soft bright body a single Beer term cannot give.
    float ph0 = lerp(VolHG(cosT, 0.80), VolHG(cosT, -0.25), 0.25);
    float ph1 = lerp(VolHG(cosT, 0.40), VolHG(cosT, -0.12), 0.25);
    float ph2 = lerp(VolHG(cosT, 0.20), VolHG(cosT, -0.06), 0.25);
    float sigma = VOL_SIGMA * (1.0 + _PSXVolCov.w * 0.8);
    // (by the moon a heap is today's: a bright rim round a dark heart. The full white and the one wide shade are the sun's)
    float moonlit = smoothstep(0.10, 0.35, -_PSXSunTrue.y), shade = _PSXVolShade * (1.0 - moonlit);
    float white = _PSXVolWhite * (1.0 - saturate(_PSXVolCov.z)) * (1.0 - saturate(_PSXVolCov.w)) * (1.0 - moonlit);
    float low = lerp(0.67, 1.0, smoothstep(0.10, 0.45, L.y));      // (a low sun keeps a third of the blue shade beside its gold)
    float lit = ph0 * 0.3679 + 0.5 * ph1 * 0.7047 + 0.25 * ph2 * 0.8869;      // a lit side, seen from here: tau 1
    float2 bite = (_PSXVolWhite > 0.0 && moonlit < 0.5 ? float2(0.7, 0.91) : float2(1.0, 1.0)) * (1.0 / VOL_DETAIL_TILE);   // (threads are longer than billows)

    float T = 1.0;
    float4 acc = 0.0;
    [loop]
    for (int i = 0; i < VOL_MAX_STEPS; i++)
    {
        if (i >= (int)steps || t > tEnd || T < 0.02) break;
        float3 pw = o + dir * t;
        float alt = length(pw) - 6360e3;
        float2 xz = _PSXVolEye.xz + dir.xz * t;
        VolColumn c = VolColumnFrom(xz, xz, 320.0, 1.0);     // (one level smoother: the field's 180 m cells drew ribs too)
        if (c.cov <= 0.0 && _PSXVolCov.z <= 0.0) { t += ds * 2.0; continue; }   // clear air: stride
        float hf;
        // Read a little beside its place, by the billows' own noise: the body's finest layer is regular in places and stood there as
        // ribs (the old march hid them in its grain, which crawled). What roughens the heap now belongs to it and goes with it.
        float2 qd = (xz + _PSXVolWind.xy + _PSXVolBits.xy) * bite.x;
        float det = tex3Dlod(_PSXVolDetail, float4(qd.x, (alt + _PSXVolBits.z) * bite.y, qd.y, max(log2(t * (1.0 / 9000.0)), 0.0))).r;
        // Five times as far out at 18 km: there the rows of heaps, seen from below, had smooth bright rims one over the other like
        // shells, and a push the size of a texel does not break them. (The second strength: half of that. The full push drew a lace
        // of worms into its thinner rims, by the moon most.)
        float3 off = float3(0.55, 0.95, -0.35) * ((det - 0.5) * _PSXVolBody.w * (1.0 - saturate(_PSXVolCov.z)) * (1.0 + (_PSXVolWhite > 0.0 ? 1.5 : 4.0) * saturate((t - 6000.0) * (1.0 / 12000.0))));
        // (THE FORM IS TODAY'S: its lumps are neither softened in the distance nor faded where they stand out of their heap, and
        // melted by less than a level. Each of the three made balloons of the heaps, the fade most: seen in the game, 12-25)
        float soft = _PSXVolBits.w;
        float d = VolDensity(c, alt, VolShapeCalm(xz + off.xz, alt + off.y, soft, 1.0), hf);
        float detFade = 1.0 - saturate((t - VOL_DETAIL_NEAR) * (1.0 / (VOL_DETAIL_FAR - VOL_DETAIL_NEAR)));
        // rim: what is thinner than this thins out more. Less for near clouds: an edge is about as wide on the screen near and far.
        float wh = white * (1.0 - c.fill), rim = 0.6 * lerp(0.3, 1.0, saturate((t - 1500.0) * (1.0 / 6500.0)));
        [branch] if (wh > 0.0 && d > 0.0)
        {
            float m = lerp(0.5, lerp(det, 1.0 - det, saturate(hf * 5.0)), detFade) * VOL_EROSION;
            m += wh * (1.2 * (1.0 - saturate(d * (1.0 / 0.6))) * (lerp(0.5, det, detFade) - 0.12) + 1.1 * (1.0 - c.cov));   // (and no scraps: they hung before a heap's shade as bright flecks)
            m = min(m, 0.9);
            d = saturate((d - m) / (1.0 - m));
            d *= lerp(1.0, saturate(d / rim), wh);
        }
        else if (d > 0.0 && detFade <= 0.0)
        {
            float m = 0.5 * VOL_EROSION;
            d = saturate((d - m) / (1.0 - m));
        }
        else if (d > 0.0)
        {
            // wisps under the base, billows over the crown
            float m = lerp(0.5, lerp(det, 1.0 - det, saturate(hf * 5.0)), detFade) * VOL_EROSION;
            d = saturate((d - m) / (1.0 - m));
        }
        if (d > 0.002)
        {
            float sig = d * sigma * (1.0 - 0.5 * wh * (1.0 - saturate(d * 2.0)));
            // Toward the light: five samples over 930 m, the body only.
            float tau = 0.0;
            [unroll]
            for (int j = 0; j < 5; j++)
            {
                float seg = j == 0 ? 40.0 : j == 1 ? 70.0 : j == 2 ? 130.0 : j == 3 ? 240.0 : 450.0;
                float mid = j == 0 ? 20.0 : j == 1 ? 75.0 : j == 2 ? 175.0 : j == 3 ? 360.0 : 705.0;
                float3 q = pw + L * mid;
                float altq = length(q) - 6360e3;
                float2 xzq = xz + L.xz * mid;
                float hq;
                // (one shade to a heap, not one to every lump of it: the light sees the body three levels blurred, 0.10 fuller so
                // that a heap stays a heap, and less deep: today's brightness and the sunset's warmth; under an even cover as it was)
                float wide = (1.0 - saturate(_PSXVolCov.z)) * shade;
                float deep = 1.0 - (1.0 - saturate(_PSXVolCov.z)) * (0.07 + shade * (0.33 + 0.3 * (1.0 - shade)));
                tau += VolDensity(c, altq, VolShapeCalm(xzq + off.xz * (1.0 - wide), altq + off.y * (1.0 - wide), lerp(soft, 3.0, wide), 1.0) + 0.10 * wide, hq) * seg * deep;
            }
            tau *= sigma;
            float e = ph0 * exp(-tau) + 0.5 * ph1 * exp(-tau * 0.35) + 0.25 * ph2 * exp(-tau * 0.12);
            float raw = e;
            // powder: a thin edge facing away from the light keeps less of it
            float powder = 1.0 - exp(-sig * 300.0);
            e *= lerp(powder, 1.0, saturate(cosT * 0.5 + 0.5));
            float h = saturate(hf);
            // The sky's light from above reaches in by diffusion, not by
            // Beer: dimmer under more cloud, never black (the light march's
            // depth stands in for the cloud over the sample).
            float ambTop = lerp(0.32, 1.0, h) * (0.4 + 0.6 / (1.0 + tau * 0.12));
            [branch] if (wh > 0.0)
            {
                float fill = lit * 2.2 * lerp(0.05, 1.0, pow(max(raw / lit, 1e-4), 0.8)) 
                           * lerp(lerp(0.75, 0.45, saturate((c.thick - 600.0) * (1.0 / 1500.0))), 1.0, smoothstep(0.0, 0.5, h));   // an even gray base, the more the bigger the heap
                e = lerp(e, fill, wh * low);
                ambTop = lerp(ambTop, lerp(0.45, 1.0, h), 0.5 * wh * low);
            }
            float ambBot = (1.0 - h) * (1.0 - h);
            float dT = exp(-sig * ds);
            float w = T * (1.0 - dT) * exp(-t * (1.0 / VOL_AERIAL));
            acc += w * float4(e, ambTop, ambBot, 1.0);
            T *= dT;
        }
        t += ds;
    }
    return float4(acc.rgb, 1.0 - acc.a);
}

/// How dense the soft look's cloud is at a height, from its column and its body there. blur: what the melting of the body
/// took from its contrast; the edge of the carving is rounded off by it, so the melted cloud is as thick as the sharp one.
float VolDensitySoft(VolColumn c, float alt, float shape, float blur, out float hf)
{
    hf = (alt - c.baseAlt) / c.thick;
    float d = 0.0;
    if (hf > 0.0 && hf < 1.0 && c.cov > 0.0)
    {
        float lo = 1.0 - c.cov * (1.0 - _PSXVolLook.w * smoothstep(0.1, 1.0, hf)) * _PSXVolForm.x;
        float b = saturate(hf * 7.0);   // (12 in VolProfile: seen from below, the near base was a drawn line)
        float p = b * (2.0 - b) * (1.0 - smoothstep(lerp(0.22, 0.6, c.kind), 1.0, hf)), x = shape * p - lo;
        // (a smooth foot instead of the corner at 0, and nothing at all beyond it: clear air takes no light)
        float f = max(x + blur, 0.0);
        d = saturate((x >= blur ? x : f * f / (4.0 * max(blur, 1e-4))) / (1.0 - lo));
        if (c.fill > 0.0) d = max(d, smoothstep(0.0, 1.0, (c.fill * 1.5 + shape - 1.0) * 1.3) * p * (0.30 + 0.45 * shape));
    }
    if (_PSXVolCov.z > 0.0)   // the overcast deck, as in VolDensity
    {
        float db = _PSXVolSlab.x - 120.0 + (shape - 0.5) * 300.0;
        float dt = _PSXVolSlab.x + _PSXVolSlab.z;
        float dd = smoothstep(db, db + 160.0, alt) * (1.0 - smoothstep(dt - 280.0, dt + 60.0, alt)) * _PSXVolCov.z * (0.22 + 0.5 * shape);
        if (dd > d) { d = dd; hf = saturate((alt - db) / max(dt - db, 1.0)); }
    }
    return d;
}
/// a cloud has no skin: its water rises slowly from the rim inward (an overcast deck keeps its even body: that sky was calm)
float VolThin(float d) { float q = saturate(d * 1.35); return lerp(d, q * q, _PSXVolThin.x * (1.0 - saturate(_PSXVolCov.z))); }
float VolHeart(float v) { return lerp(v, 1.0, saturate(_PSXVolCov.z)); }

/// How much cloud lies between a point and the light: 2.6 km through the melted body.
float VolLightSoft(float3 pw, float2 xz, float3 L)
{
    float tau = 0.0;
    [unroll]
    for (int j = 0; j < 5; j++)
    {
        float seg = j == 0 ? 150.0 : j == 1 ? 250.0 : j == 2 ? 400.0 : j == 3 ? 700.0 : 1100.0;
        float mid = j == 0 ? 75.0 : j == 1 ? 275.0 : j == 2 ? 600.0 : j == 3 ? 1150.0 : 2050.0;
        float altq = length(pw + L * mid) - 6360e3, hq;
        float2 xzq = xz + L.xz * mid;
        tau += VolDensitySoft(VolColumnSoft(xzq, altq, 0.0, 2.5), altq, VolShapeCalm(xzq, altq, _PSXVolLook.y, _PSXVolLook.x), 0.22, hq) * seg;
    }
    return tau;
}

/// The same under an overcast deck: as VolMarch has it (a closed deck was calm already, and has its warm places at sunset).
float VolLightDeck(float3 pw, float2 xz, float3 L, VolColumn c)
{
    float tau = 0.0;
    [unroll]
    for (int j = 0; j < 5; j++)
    {
        float seg = j == 0 ? 40.0 : j == 1 ? 70.0 : j == 2 ? 130.0 : j == 3 ? 240.0 : 450.0;
        float mid = j == 0 ? 20.0 : j == 1 ? 75.0 : j == 2 ? 175.0 : j == 3 ? 360.0 : 705.0;
        float altq = length(pw + L * mid) - 6360e3, hq;
        float2 xzq = xz + L.xz * mid;
        tau += VolDensitySoft(c, altq, VolShapeCalm(xzq, altq, 1.0, _PSXVolLook.x), 0.0, hq) * seg;
    }
    return tau;
}

/// VolMarch for the soft look: one light to a cloud.
float4 VolMarchSoft(float3 dir, float jitter)
{
    if (dir.y < 0.0) return float4(0, 0, 0, 1);
    float3 o = float3(0.0, 6360e3 + VOL_EYE_ALT, 0.0);
    float lo = _PSXVolSlab.x - 330.0;
    float hi = max(_PSXVolSlab.x + 170.0 + _PSXVolSlab.y, _PSXVolSlab.x + _PSXVolSlab.z + 80.0);
    if (_PSXVolCells.x > 0.5) { lo -= _PSXVolCells.y; hi = max(hi, _PSXVolSlab.x + 100.0 + _PSXVolCells.z); }
    float t0 = AtmoRaySphere(o, dir, 6360e3 + lo).y;
    float t1 = AtmoRaySphere(o, dir, 6360e3 + hi).y;
    if (t0 > VOL_MAX_T) return float4(0, 0, 0, 1);
    float steps = _PSXVolSteps.x;
    float tEnd = min(min(t1, t0 + _PSXVolSteps.z), VOL_MAX_T);
    float ds = max((tEnd - t0) / steps, _PSXVolSteps.y);
    float t = t0 + ds * jitter;

    float3 L = normalize(_PSXVolLightDir.xyz);
    float cosT = dot(dir, L);
    float even = saturate(_PSXVolCov.z);
    float in01 = _PSXVolSoft.x * (1.0 - even), above = _PSXVolSoft.z * (1.0 - even);
    float3 oct = lerp(float3(1.0, 0.5, 0.25), float3(0.55, 0.65, 0.55), in01)
               * float3(lerp(VolHG(cosT, 0.80), VolHG(cosT, -0.25), 0.25), lerp(VolHG(cosT, 0.40), VolHG(cosT, -0.12), 0.25), lerp(VolHG(cosT, 0.20), VolHG(cosT, -0.06), 0.25));
    float2 deep = lerp(float2(0.35, 0.12), float2(0.25, 0.06), in01);
    float sigma = VOL_SIGMA * (1.0 + _PSXVolCov.w * 0.8);

    float T = 1.0;
    float4 acc = 0.0;
    [loop]
    for (int i = 0; i < VOL_MAX_STEPS; i++)
    {
        if (i >= (int)steps || t > tEnd || T < 0.02) break;
        float3 pw = o + dir * t;
        float alt = length(pw) - 6360e3;
        float2 xz = _PSXVolEye.xz + dir.xz * t;
        VolColumn c = VolColumnSoft(xz, alt, 0.0, 0.0);
        if (c.cov <= 0.0 && _PSXVolCov.z <= 0.0) { t += ds * 2.0; continue; }
        // far away a lump no wider than a few texels of the map is a dot: melted into its neighbours
        float body = VolShapeCalm(xz, alt, saturate(log2(max(t, 1.0) * (1.0 / 7000.0)) * 0.5) * _PSXVolSoft.y, _PSXVolLook.x);
        [branch] if (even < 1.0)
        {
            // the outline's own lumps (the light never sees them), and the field's straight edge bent by the noise
            float lumps = VolShapeCalm(xz + 911.0, alt, max(log2(t * (1.0 / 4000.0)), 0.0), 0.27) - 0.511;
            c = VolColumnSoft(xz, alt, float2(body - 0.511, lumps * 0.6) * (900.0 * _PSXVolCalm.w * (1.0 - even)), 0.0);
            body += lumps * _PSXVolCalm.z * (1.0 - even);
        }
        float hf;
        float d = VolDensitySoft(c, alt, body, 0.0, hf);
        float lump = 1.0;
        if (d > 0.0)
        {
            // a scrap with no cloud around it is not there
            float hs;
            d *= lerp(1.0, smoothstep(0.04, 0.18, VolDensitySoft(c, alt, VolShapeCalm(xz, alt, 3.5, _PSXVolLook.x), 0.15, hs)), _PSXVolForm.w * (1.0 - even));
            float2 qd = (xz + _PSXVolWind.xy + _PSXVolBits.xy) * (1.0 / VOL_DETAIL_TILE);
            float det = tex3Dlod(_PSXVolDetail, float4(qd.x, (alt + _PSXVolBits.z) * (1.0 / VOL_DETAIL_TILE), qd.y, max(log2(t * (1.0 / 4500.0)), 0.0))).r;
            float m = lerp(0.5, lerp(det, 1.0 - det, saturate(hf * 5.0)), 1.0 - saturate((t - VOL_DETAIL_NEAR) * (1.0 / 60000.0)));
            lump = saturate(1.0 + (0.5 - m) * _PSXVolThin.z * (1.0 - even));
            m *= lerp(_PSXVolCalm.y, VOL_EROSION, even);
            d = saturate((d - m) / (1.0 - m));
        }
        if (d > 0.002)
        {
            float sig = VolThin(d) * sigma * VolHeart(_PSXVolThin.y);
            float tau = 0.0;
            [branch] if (even < 1.0) tau += VolLightSoft(pw, xz, L) * _PSXVolThin.w * (1.0 - even);
            [branch] if (even > 0.0) tau += VolLightDeck(pw, xz, L, c) * even;
            tau *= sigma;
            float e = oct.x * exp(-tau) + oct.y * exp(-tau * deep.x) + oct.z * exp(-tau * deep.y);
            float h = saturate(hf);
            float ambTop = lerp(lerp(0.32, 0.50, above), 1.0, h) * lerp(0.4 + 0.6 / (1.0 + tau * 0.12), 0.6 + 0.4 / (1.0 + tau * 0.12), above);
            float ambBot = (1.0 - h) * (1.0 - h);
            float dT = exp(-sig * ds);
            acc += T * (1.0 - dT) * exp(-t / _PSXVolLook.z) * float4(e * lump, ambTop * lump, ambBot, 1.0);
            T *= dT;
        }
        t += ds;
    }
    return float4(acc.rgb, 1.0 - acc.a);
}

/// How far the cloud along dir is (VolSeenRange): the same body at half the steps, no light, no billows.
float2 VolMarchRange(float3 dir)
{
    float3 o = float3(0.0, 6360e3 + VOL_EYE_ALT, 0.0);
    dir.y = max(dir.y, 0.0);
    float lo = _PSXVolSlab.x - 330.0;
    float hi = max(_PSXVolSlab.x + 170.0 + _PSXVolSlab.y, _PSXVolSlab.x + _PSXVolSlab.z + 80.0);
    float t0 = AtmoRaySphere(o, dir, 6360e3 + lo).y;
    float t1 = AtmoRaySphere(o, dir, 6360e3 + hi).y;
    if (t0 > VOL_MAX_T) return 0.0;
    float tEnd = min(min(t1, t0 + _PSXVolSteps.z), VOL_MAX_T);
    float ds = (tEnd - t0) / 24.0, step = ds;
    float t = t0 + ds * 0.5, T = 1.0;
    float2 acc = 0.0;
    [loop]
    for (int i = 0; i < 48; i++)
    {
        if (T < 0.02 || t > tEnd) break;
        float alt = length(o + dir * t) - 6360e3;
        float2 xz = _PSXVolEye.xz + dir.xz * t;
        float hf, d;
        [branch] if (_PSXVolLook.x > 0.0) d = VolThin(VolDensitySoft(VolColumnSoft(xz, alt, 0.0, 0.0), alt, VolShapeCalm(xz, alt, 1.5, _PSXVolLook.x), 0.0, hf)) * VolHeart(_PSXVolThin.y);
        else d = VolDensity(VolColumnAt(xz), alt, VolShapeCalm(xz, alt, 1.5, 1.0), hf);
        // (met a cloud: back, and on in steps an eighth as long. At 300 m a step a drifting heap's distance jumped, and its billows with it)
        if (d > 0.0 && step > ds * 0.5) { step = ds * 0.125; t -= ds * 0.875; continue; }
        float dT = exp(-d * VOL_SIGMA * step);
        float w = T * (1.0 - dT);
        acc += w * float2(1000.0 / t, 1.0);
        T *= dT;
        if (d <= 0.0) step = ds;
        t += step;
    }
    return acc;
}
#endif

/// The cloud along dir: rgb = (light, sky above, ground below) responses,
/// a = transmittance of what lies behind.
float4 VolMarch(float3 dir, float jitter)
{
    if (dir.y < 0.0) return float4(0, 0, 0, 1);
    float3 o = float3(0.0, 6360e3 + VOL_EYE_ALT, 0.0);
    float lo = _PSXVolSlab.x - 330.0;
    float hi = max(_PSXVolSlab.x + 170.0 + _PSXVolSlab.y, _PSXVolSlab.x + _PSXVolSlab.z + 80.0);
    if (_PSXVolCells.x > 0.5) { lo -= _PSXVolCells.y; hi = max(hi, _PSXVolSlab.x + 100.0 + _PSXVolCells.z); }
    float t0 = AtmoRaySphere(o, dir, 6360e3 + lo).y;
    float t1 = AtmoRaySphere(o, dir, 6360e3 + hi).y;
    if (t0 > VOL_MAX_T) return float4(0, 0, 0, 1);
    float steps = _PSXVolSteps.x;
    float tEnd = min(min(t1, t0 + _PSXVolSteps.z), VOL_MAX_T);
    float ds = max((tEnd - t0) / steps, _PSXVolSteps.y);
    float t = t0 + ds * jitter;

    float3 L = normalize(_PSXVolLightDir.xyz);
    float cosT = dot(dir, L);
    // Three octaves of scattering (Wrenninge): each dimmer, less peaked and
    // reaching deeper - the soft bright body a single Beer term cannot give.
    float ph0 = lerp(VolHG(cosT, 0.80), VolHG(cosT, -0.25), 0.25);
    float ph1 = lerp(VolHG(cosT, 0.40), VolHG(cosT, -0.12), 0.25);
    float ph2 = lerp(VolHG(cosT, 0.20), VolHG(cosT, -0.06), 0.25);
    float sigma = VOL_SIGMA * (1.0 + _PSXVolCov.w * 0.8);

    float T = 1.0;
    float4 acc = 0.0;
    [loop]
    for (int i = 0; i < VOL_MAX_STEPS; i++)
    {
        if (i >= (int)steps || t > tEnd || T < 0.02) break;
        float3 pw = o + dir * t;
        float alt = length(pw) - 6360e3;
        float2 xz = _PSXVolEye.xz + dir.xz * t;
        VolColumn c = VolColumnAt(xz);
        if (c.cov <= 0.0 && _PSXVolCov.z <= 0.0) { t += ds * 2.0; continue; }   // clear air: stride
        float hf;
        float d = VolDensity(c, alt, VolShapeAt(xz, alt), hf);
        float detFade = 1.0 - saturate((t - VOL_DETAIL_NEAR) * (1.0 / (VOL_DETAIL_FAR - VOL_DETAIL_NEAR)));
        if (d > 0.0 && detFade <= 0.0)
        {
            float m = 0.5 * VOL_EROSION;
            d = saturate((d - m) / (1.0 - m));
        }
        else if (d > 0.0)
        {
            float2 qd = (xz + _PSXVolWind.xy * 1.12) * (1.0 / VOL_DETAIL_TILE);
            float det = tex3Dlod(_PSXVolDetail, float4(qd.x, (alt + _PSXVolWind.z * 1.6) * (1.0 / VOL_DETAIL_TILE), qd.y, 0)).r;
            // wisps under the base, billows over the crown
            float m = lerp(0.5, lerp(det, 1.0 - det, saturate(hf * 5.0)), detFade) * VOL_EROSION;
            d = saturate((d - m) / (1.0 - m));
        }
        if (d > 0.002)
        {
            float sig = d * sigma;
            // Toward the light: five samples over 930 m, the body only.
            float tau = 0.0;
            [unroll]
            for (int j = 0; j < 5; j++)
            {
                float seg = j == 0 ? 40.0 : j == 1 ? 70.0 : j == 2 ? 130.0 : j == 3 ? 240.0 : 450.0;
                float mid = j == 0 ? 20.0 : j == 1 ? 75.0 : j == 2 ? 175.0 : j == 3 ? 360.0 : 705.0;
                float3 q = pw + L * mid;
                float altq = length(q) - 6360e3;
                float2 xzq = xz + L.xz * mid;
                float hq;
                tau += VolDensity(c, altq, VolShapeAt(xzq, altq), hq) * seg;
            }
            tau *= sigma;
            float e = ph0 * exp(-tau) + 0.5 * ph1 * exp(-tau * 0.35) + 0.25 * ph2 * exp(-tau * 0.12);
            // powder: a thin edge facing away from the light keeps less of it
            float powder = 1.0 - exp(-sig * 300.0);
            e *= lerp(powder, 1.0, saturate(cosT * 0.5 + 0.5));
            float h = saturate(hf);
            // The sky's light from above reaches in by diffusion, not by
            // Beer: dimmer under more cloud, never black (the light march's
            // depth stands in for the cloud over the sample).
            float ambTop = lerp(0.32, 1.0, h) * (0.4 + 0.6 / (1.0 + tau * 0.12));
            float ambBot = (1.0 - h) * (1.0 - h);
            float dT = exp(-sig * ds);
            float w = T * (1.0 - dT) * exp(-t * (1.0 / VOL_AERIAL));
            acc += w * float4(e, ambTop, ambBot, 1.0);
            T *= dT;
        }
        t += ds;
    }
    return float4(acc.rgb, 1.0 - acc.a);
}
#endif
#endif
