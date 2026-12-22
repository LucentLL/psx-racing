// THE ROAD SURFACE (asphalt-1221, 2026-12-21; Scripts/AsphaltLook.cs, LAB row "asphalt").
//
// The road is a third to a half of a driving frame, and it was one flat, nearly black sheet: linear 0.040 (new)
// and 0.052 (old) where worn asphalt in daylight is 0.10 to 0.20, stones 2 to 4 cm across where they are about
// 1 cm, no wear, no repairs, the same everywhere. Measured on the owner's own photographs (sunlit two-lane road,
// 12-15 no. 7: road 0.31 against its white line 0.93 and its grass 0.20; I-485 under cloud: lane 0.109, the older
// shoulder 0.130 and browner, grass 0.096): a road is a third of its paint and as bright as its grass, or brighter.
//
// What this draws instead, on the HD tier's road base only (PSX_HD, _RoadBaseOn: the Windows build; every other
// tier is the picture it was, not one instruction different):
//   * the grain in WORLD metres, two turned copies of the owner's HD set at a real stone's size, so it is never
//     stretched, never turns at a joint between two road pieces, and has no tile to see;
//   * the tone by kind (new, old, the sun-bleached mountain road), drifting over tens of metres, and by paving job;
//   * in each lane two paler polished wheel paths and a darker oil line; older, browner shoulders; grit at a kerb;
//   * tar-sealed and open cracks, utility cuts with their sealed edge, the joints between paving jobs.
// Night keeps the old mean (the lamps, the beams and the dark were tuned on it); water darkens it further.
//
// _RoadLane / _RoadLane2 are per material (AsphaltLook.LaneOf, set by TextureHD's road path). _PSXAsph.x 0 = off:
// one uniform branch, nothing below is evaluated.
#ifndef PSX_ASPHALT_INCLUDED
#define PSX_ASPHALT_INCLUDED

float4 _PSXAsph;       // GLOBAL: x 1 = on (and both sheets bound), y tone gain (0 = 1), z grain contrast gain (0 = 1), w tools' view
float4 _RoadLane;      // x the left shoulder (m), y a lane's width (m), z lanes, w kind: 0 not asphalt, 1 new, 2 old, 3 sun-bleached
float4 _RoadLane2;     // x the road's width (m), y metres a v unit, z the centre turn lane's number (-1 none), w a seed

// how far the night's road has come: its lamps, beams and dark were tuned on the old, darker mean. Dusk (0.75: stars out, lamps
// lit) is half way there, dawn and sunset (0.5 and less) are day
inline float PSXAsphNightK() { return smoothstep(0.5, 1.0, _PSXNight); }

// the far land's roads and lots (CityFar: one mean colour, the old asphalt's) with the near ones; 1 while the switch is off
inline float PSXAsphFarGain()
{
    return _PSXAsph.x > 0.5 ? lerp(2.5, 1.0, PSXAsphNightK()) : 1.0;
}

#ifdef PSX_HD
#ifdef UNITY_SEPARATE_TEXTURE_SAMPLER
Texture2D _PSXAsphCracks, _PSXAsphNoise;     // read through the HD set's own sampler (THE SAMPLER BUDGET)
#else
sampler2D _PSXAsphCracks, _PSXAsphNoise;
#endif

#define ASPH_TONE_NEW    float3(0.0950, 0.0962, 0.0980)
#define ASPH_TONE_OLD    float3(0.1355, 0.1360, 0.1345)
#define ASPH_TONE_BLEACH float3(0.1730, 0.1740, 0.1740)
#define ASPH_TONE_SHOULD float3(0.1330, 0.1270, 0.1165)   // a shoulder: older than its lanes, browner
#define ASPH_MEAN_NEW    0.0400   // the HD set's own mean, the night's level
#define ASPH_MEAN_OLD    0.0517
#define ASPH_TILE_A      1.63     // metres a copy of the 2048 sheet: its 2 to 3.5 cm stones come out near 1 cm
#define ASPH_TILE_B      2.21
#define ASPH_LOW_LOD     7.0      // the sheet's own blotches, divided out (they are what shows a tile)
#define ASPH_PANEL_M     14.63    // a crack panel's length along the road
#define ASPH_PATCH_M     27.0     // one candidate repair every so many metres of road
#define ASPH_JOB_M       118.0    // a paving job
#define ASPH_GRID_M      420.0    // the seeds' world cell (two roads never share their cracks)
#define ASPH_TAR         float3(0.0290, 0.0290, 0.0305)
#define ASPH_WET         0.45     // the pale road loses this much more once it is soaked (PSXAsphWet)
#define ASPH_POOL        0.30     // and this much more again under standing water
#define ASPH_FILM_W      0.76     // the wetness of a road that is soaked but carries no pool (PSXRain2.cginc: R2_FILM)

// A PALE ROAD IS NOT A PALE WET ROAD: what the surface keeps under water, on top of the shader's own WET_DARKEN. Stone and
// binder are dark once soaked, however thin the film, and darker again under a pool, or its rim cannot be seen. Goes out
// where the day's tone does (PSXAsphaltAt: the night keeps the old mean, and the old mean's wet road).
inline float PSXAsphWet(float w)
{
    float day = 1.0 - PSXAsphNightK();
    float soak = saturate(w / ASPH_FILM_W), pool = saturate((w - ASPH_FILM_W) / (1.0 - ASPH_FILM_W));
    return lerp(1.0, (1.0 - ASPH_WET * soak) * (1.0 - ASPH_POOL * pool), day);
}

struct PSXAsph
{
    float3 alb;                    // the surface, linear
    float2 uvA, axA, ayA;          // the first grain copy and its derivatives (the normal's frame)
    float2 uvB, axB, ayB;          // the second, turned
    float mixB;                    // its share
    float tar, slit, polish;       // tar over a crack or a rim, an open crack, a wheel path: 0..1
    float wear;                    // what the paint has lost here
    float rag;                     // how ragged its edge is, -0.5..0.5
    float meanK;                   // the surface's mean over the HD set's own
};

float2 PSXAsphHash(float2 q)
{
    float3 p3 = frac(q.xyx * float3(0.1031, 0.1030, 0.0973));
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.xx + p3.yz) * p3.zy);
}
// the turned copy's axes: a 3-4-5 turn, and back
float2 PSXAsphTurn(float2 p) { return float2(0.6 * p.x - 0.8 * p.y, 0.8 * p.x + 0.6 * p.y); }
float2 PSXAsphBack(float2 p) { return float2(0.6 * p.x + 0.8 * p.y, -0.8 * p.x + 0.6 * p.y); }

// a grain copy as a ratio to its own neighbourhood, contrast eased by `k` (a paler road's stones are not paler too)
float3 PSXAsphGrain(float2 uv, float2 dx, float2 dy, float k)
{
    float3 c = PSX_RB_GRAD(_RoadBaseTex, uv, dx, dy).rgb;
    float3 l = PSX_RB_LOD(_RoadBaseTex, uv, ASPH_LOW_LOD).rgb;
    return pow(max(c / max(l, 1e-3), 0.02), k);
}

// THE PAINT'S EDGE. The mask is the painter's own texture (256 texels a road: 3 to 9 cm each), so up close a line was a
// soft ramp a whole texel wide. Here a texel is flat and only its border is filtered, over one screen pixel: a straight
// line, square dash ends; a little ragged, as thermoplastic is. Where a pixel covers a texel it is the uv as it was.
float4 _RoadPaint_TexelSize;
float2 PSXAsphPaintUV(float2 uv, float2 rdx, float2 rdy, float rag)
{
    float2 size = max(_RoadPaint_TexelSize.zw, 1.0);
    float2 tpp = max(abs(rdx), abs(rdy)) * size;                       // texels a pixel
    float2 k = clamp(1.0 / max(tpp, 1e-4), 1.0, 64.0);
    float2 t = uv * size - 0.5, i0 = floor(t), f = t - i0;
    f = saturate((f - 0.5 + rag * 0.16) * k + 0.5);
    return (i0 + 0.5 + f) / size;
}

// The ground one pixel covers (m2), from the camera's own numbers: the derivatives of a world position 10 km out are
// worth a millimetre, which is a third of a pixel at the bumper.
float PSXAsphArea(float3 wpos, float3 nrm)
{
    float3 e = _WorldSpaceCameraPos - wpos;
    float d = max(length(e), 0.05), z = max(abs(dot(e, UNITY_MATRIX_V[2].xyz)), 0.02);
    float p = 2.0 / max(abs(UNITY_MATRIX_P[1][1]) * _ScreenParams.y, 1.0);
    return p * p * z * z * z / max(abs(dot(e, normalize(nrm))), 1e-3);
}

// wp the world XZ (m) and its derivatives; ruv the road's own uv (u 0..1 across, v along) and its derivatives; area above
PSXAsph PSXAsphaltAt(float2 wp, float2 wdx, float2 wdy, float2 ruv, float2 rdx, float2 rdy, float area)
{
    PSXAsph s = (PSXAsph)0;
    float kind = _RoadLane.w;
    bool isNew = kind < 1.5, bleached = kind > 2.5;
    float3 toneC = isNew ? ASPH_TONE_NEW : bleached ? ASPH_TONE_BLEACH : ASPH_TONE_OLD;
    float grainK = (isNew ? 0.62 : bleached ? 0.50 : 0.56) * (_PSXAsph.z > 0.0 ? _PSXAsph.z : 1.0);

    // four sizes of patchiness out of one sheet, read twice
    float4 n = PSX_RB_GRAD(_PSXAsphNoise, wp / 96.0, wdx / 96.0, wdy / 96.0);
    float2 wt = PSXAsphTurn(wp), tdx = PSXAsphTurn(wdx), tdy = PSXAsphTurn(wdy);
    float4 m = PSX_RB_GRAD(_PSXAsphNoise, wt / 11.7 + 0.37, tdx / 11.7, tdy / 11.7);
    float brown = 0.0;

    // THE LANES
    float W = _RoadLane2.x, vM = _RoadLane2.y, lw = max(_RoadLane.y, 1.0);
    float acr = ruv.x * W, along = ruv.y * vM;
    // what traffic and paving machines leave runs ALONG the road: the same sheet drawn out eight times as long as it is
    // wide in the road's own frame (the slow world drift keeps two roads apart, with no line where it changes)
    float4 k = m;
    [branch] if (_RoadLane.z > 0.5)
        k = PSX_RB_GRAD(_PSXAsphNoise, float2(acr / 7.3, along / 61.0) + wp / 900.0, float2(rdx.x * W / 7.3, rdx.y * vM / 61.0), float2(rdy.x * W / 7.3, rdy.y * vM / 61.0));
    float tone = 1.0 + 0.30 * (n.a - 0.5) + 0.34 * (n.r - 0.5) + 0.26 * (k.r - 0.5) + 0.19 * (k.g - 0.5) + 0.12 * (m.g - 0.5);
    float lc = (acr - _RoadLane.x) / lw, li = floor(lc), f = lc - li;
    float lanes = _RoadLane.z;
    // the footprint of a pixel on the road (m), and how true the road's own frame is here: 1 on a full ribbon, about a
    // half on an unmarked street (its lane-wide band of texels drawn across the whole road), 0 on a mark cut from the
    // paint's own texels (a stop bar, an arrow), which must not take a crack or a wheel path from that one spot; 2 and more
    // where a strip beside a median carries a whole road's worth of u (its lanes came out as fine stripes along the line)
    float2 fa = float2(rdx.x, rdy.x) * W, fs = float2(rdx.y, rdy.y) * vM;
    float px = max(length(fa), 1e-4), py = max(length(fs), 1e-4);
    float jac = abs(fa.x * fs.y - fa.y * fs.x) / max(area, 1e-10);
    float road = step(0.5, lanes) * step(0.2, jac) * step(jac, 1.8);
    float inL = road * step(0.0, lc) * step(lc, lanes);
    float turn = abs(li - _RoadLane2.z) < 0.5 ? 1.0 : 0.0;
    float traf = inL * lerp(1.0, 0.35, turn);
    float x = (f - 0.5) * lw + (n.r - 0.5) * 0.7;
    float ax = abs(x) - 0.80;
    float path = exp(-ax * ax * 8.0) * traf * (0.72 + 0.56 * k.r);
    float oil = exp(-x * x * 5.6) * traf * (0.66 + 0.68 * k.g);
    tone *= 1.0 + path * (isNew ? 0.17 : 0.15);
    tone *= 1.0 - oil * (isNew ? 0.15 : 0.18);
    s.polish = path;

    // THE SHOULDERS, and the grit along a kerb
    float out_ = road * (1.0 - inL);
    float sd = (lc < 0.0 ? -lc : lc - lanes) * lw;                       // metres past the lanes
    float shW = lc < 0.0 ? _RoadLane.x : W - _RoadLane.x - lanes * lw;    // that shoulder's width
    float wide = out_ * step(0.8, shW);
    toneC = lerp(toneC, bleached ? toneC * float3(1.02, 1.0, 0.96) : ASPH_TONE_SHOULD * (isNew ? 0.84 : 1.0), wide);
    float ed = min(acr, W - acr);
    float grit = road * saturate(1.0 - ed / 0.55) * (0.5 + m.g);
    tone *= 1.0 - 0.10 * grit;
    brown += 0.6 * grit;

    float tar = 0.0, slit = 0.0, patchK = 0.0, patchT = 1.0;
    // (past where a pixel covers a quarter of a metre none of the next can be seen)
    [branch] if (road > 0.5 && py < 0.9)
    {
        // the seeds' world cell
        float2 g = floor(wp / ASPH_GRID_M), gf = abs(frac(wp / ASPH_GRID_M) - 0.5);
        float edgeG = saturate((0.5 - max(gf.x, gf.y)) * ASPH_GRID_M * 0.7 - 0.2);   // a crack peters out at the cell's line
        float seed = _RoadLane2.w;

        // CRACKS: a panel a lane every 14.6 m, or one row right across the road; more on tired stretches
        float cv = along / ASPH_PANEL_M, cell = floor(cv);
        float tired = PSXAsphHash(float2(floor(cell / 6.0) + g.x * 11.0 + 3.0, g.y * 7.0 + seed)).x;
        tired *= tired * (isNew ? 0.35 : bleached ? 1.3 : 2.1);
        float2 hr = PSXAsphHash(float2(cell * 5.0 + g.x * 13.0 + 1.0, g.y * 29.0 + 101.0 + seed));
        float2 hl = PSXAsphHash(float2(cell * 7.0 + g.x * 31.0 + 5.0, li * 3.0 + g.y * 17.0 + 11.0 + seed));
        float rowOn = step(hr.x, 0.26 * tired), laneOn = (1.0 - rowOn) * step(hl.x, 0.46 * tired);
        float panel = rowOn > 0.5 ? (hr.y < 0.6 ? 0.0 : 1.0) : 2.0 + floor(hl.y * 5.999);
        // a panel either way round and either way up: four looks each. In a row every other lane stands half a turn round,
        // so the crack goes on over the lane line with its slope and width, and no mirror image stands at the line
        float odd = rowOn * step(0.25, frac(li * 0.5)), hq = rowOn > 0.5 ? hr.y : hl.y;
        float fl = abs(step(0.5, frac(hq * 23.9)) - odd), up = abs(step(0.5, frac(hq * 41.3)) - odd);
        float fu = fl > 0.5 ? 1.0 - f : f;
        if (up > 0.5) cv = -cv;
        float cu = (panel + clamp(fu, 0.004, 0.996)) * 0.125;
        float2 cdx = float2(rdx.x * W / lw * 0.125, rdx.y * vM / ASPH_PANEL_M), cdy = float2(rdy.x * W / lw * 0.125, rdy.y * vM / ASPH_PANEL_M);
        float4 c = PSX_RB_GRAD(_PSXAsphCracks, float2(cu, cv), cdx, cdy);
        float aa = max(0.55 * max(px, py * 0.5), 0.005);
        float on = max(rowOn * road, laneOn * inL) * edgeG;                  // (a row goes on to the edge of the pavement)
        tar = saturate((0.025 * clamp(jac * 1.25, 0.5, 1.0) + 0.012 * (m.b - 0.5) - (1.0 - c.r) * 0.12) / aa + 0.5) * on * min(1.0, 0.040 / aa);
        tar *= 0.60 + 0.80 * saturate(m.r * 0.6 + m.g * 0.4);                 // worn thin in places
        slit = saturate((0.0085 - (1.0 - c.g) * 0.06) / aa + 0.5) * on * min(1.0, 0.012 / aa) * c.a;   // (half a sheet texel is added: between two texels the distance never reads 0; a finer crack is a fainter one, the sheet's alpha)
        tone *= 1.0 - 0.22 * saturate(c.b * 2.0 - 1.0) * traf;                // drips and rubber

        // THE JOINT between the outer lane and a wide shoulder: tar, in lengths
        float jw = 0.016 + 0.014 * (m.b - 0.5);
        float jd = abs(sd - 0.34 - 0.05 * (m.g - 0.5));
        tar = max(tar, wide * saturate((jw - jd) / aa + 0.5) * smoothstep(0.44, 0.50, n.g) * min(1.0, 0.03 / aa));

        // UTILITY CUTS: one candidate every 27 m - across the road, along a lane, or a box in a lane
        float pv = along / ASPH_PATCH_M + 0.31, pc = floor(pv), ps = (pv - pc) * ASPH_PATCH_M;
        float2 h1 = PSXAsphHash(float2(pc * 3.0 + g.x * 19.0 + 7.0, g.y * 23.0 + 57.0 + seed));
        [branch] if (h1.x < (isNew ? 0.13 : bleached ? 0.24 : 0.40))
        {
            float2 h2 = PSXAsphHash(float2(pc * 11.0 + g.x * 5.0 + 2.0, g.y * 3.0 + 9.0 + seed)), h3 = PSXAsphHash(float2(pc * 17.0 + g.x + 13.0, g.y * 41.0 + 3.0 + seed));
            float ca = _RoadLane.x + (floor(h2.y * lanes * 0.999) + 0.5 + (h3.x - 0.5) * 0.5) * lw;
            float hw = 0.45 + 0.85 * h3.y, hs = 0.6 + 2.6 * h3.x * h3.x;
            if (h1.y < 0.24) { ca = 0.5 * W; hw = W; hs = 0.32 + 0.3 * h3.y; }        // a trench across
            else if (h1.y < 0.38) { hw = 0.36 + 0.2 * h3.y; hs = 6.0 + 4.0 * h3.x; }   // one along
            float cs = lerp(hs + 0.6, ASPH_PATCH_M - hs - 0.6, h2.x);
            float d = max(abs(acr - ca) - hw, abs(ps - cs) - hs) + (m.b - 0.5) * 0.035;
            patchK = saturate(0.5 - d / aa) * (1.0 - wide);
            float rim = saturate((0.020 + 0.012 * (m.b - 0.5) - abs(d)) / aa + 0.5) * min(1.0, 0.045 / aa) * (1.0 - wide);
            float pt = frac(h3.y * 7.31 + h2.x * 3.7);
            patchT = pt < 0.72 ? lerp(0.56, 0.78, pt / 0.72) : lerp(1.10, 1.22, (pt - 0.72) / 0.28);
            if (isNew) patchT = lerp(patchT, 1.0, 0.35);
            tar = max(tar, rim * 0.85);
        }

        // A PAVING JOB: its own tone, a straight joint across the road where the next begins
        float jv = along / ASPH_JOB_M + 0.19, jc = floor(jv), jf = min(jv - jc, jc + 1.0 - jv) * ASPH_JOB_M;
        float jt = PSX_RB_LOD(_PSXAsphNoise, float2(jc * 0.377 + seed * 0.13, jc * 0.613) + wp / 2600.0, 0.0).r - 0.5;
        tone *= 1.0 + 0.55 * jt;
        tar = max(tar, saturate((0.010 - jf) / aa + 0.5) * min(1.0, 0.02 / aa) * 0.7);
    }
    else if (road > 0.5)
    {
        float jv = along / ASPH_JOB_M + 0.19, jc = floor(jv);
        tone *= 1.0 + 0.55 * (PSX_RB_LOD(_PSXAsphNoise, float2(jc * 0.377 + _RoadLane2.w * 0.13, jc * 0.613) + wp / 2600.0, 0.0).r - 0.5);
    }
    tone = lerp(tone, tone * patchT, patchK);
    tone *= _PSXAsph.y > 0.0 ? _PSXAsph.y : 1.0;

    // THE GRAIN
    s.uvA = wp / ASPH_TILE_A; s.axA = wdx / ASPH_TILE_A; s.ayA = wdy / ASPH_TILE_A;
    s.uvB = wt / ASPH_TILE_B; s.axB = tdx / ASPH_TILE_B; s.ayB = tdy / ASPH_TILE_B;
    s.mixB = max(smoothstep(0.42, 0.58, m.b * 0.6 + m.g * 0.4), patchK);
    float3 r;
    float gk = grainK * (1.0 - 0.22 * path);
    [branch] if (s.mixB < 0.004) r = PSXAsphGrain(s.uvA, s.axA, s.ayA, gk);
    else
    {
        r = PSXAsphGrain(s.uvB, s.axB, s.ayB, gk);
        [branch] if (s.mixB < 0.996) r = lerp(PSXAsphGrain(s.uvA, s.axA, s.ayA, gk), r, s.mixB);
    }
    r *= isNew ? 1.040 : 1.024;                         // the eased contrast's own mean, put back to 1

    float3 a = toneC * tone * lerp(float3(1.0, 1.0, 1.0), float3(1.05, 0.99, 0.90), saturate(brown));
    // the night: the old mean, whatever the day's
    float mean0 = isNew ? ASPH_MEAN_NEW : ASPH_MEAN_OLD;
    float nightK = PSXAsphNightK();
    float keep = lerp(1.0, mean0 / max(dot(toneC, float3(0.2126, 0.7152, 0.0722)), 1e-3), nightK);
    a *= keep;
    s.meanK = dot(toneC, float3(0.2126, 0.7152, 0.0722)) * keep / mean0;
    s.alb = a * r;
    slit *= 1.0 - patchK;
    s.alb = lerp(s.alb, s.alb * 0.28, slit);
    s.alb = lerp(s.alb, ASPH_TAR, tar * 0.92);
    s.tar = tar; s.slit = slit;
    s.rag = m.b - 0.5;
    s.wear = saturate(0.30 * smoothstep(0.50, 0.80, m.g) + 0.85 * tar + 0.6 * slit);
    return s;
}
#endif
#endif
