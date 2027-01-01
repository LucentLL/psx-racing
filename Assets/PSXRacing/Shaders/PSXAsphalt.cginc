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
//   * THREE AGES (the owner, 12-22: the pale road is an OLD one, "new asphalt would be darker with fewer damages"): NEW is
//     dark, even and whole; MIDDLE greyer with a few cracks and cuts; OLD pale, blotched, cracked and patched. The age is
//     a road's, or a stretch's of several hundred metres (AsphaltRoads.cs numbers the city's roads), and turns only at a
//     straight joint across the whole pavement or at a junction's mouth; the tone drifts over tens of metres besides;
//   * in each lane two paler polished wheel paths and a darker oil line; older, browner shoulders; grit at a kerb;
//   * tar-sealed and open cracks, utility cuts with their sealed edge, the joints between paving jobs;
//   * A STAGE'S SIDE ROADS AND OVERLOOK LOTS (12-22, the final build's Blue Ridge 1,276 m: a flat pale lot, hard-edged, beside
//     a new road): the race road's crew paves into the mouth up to a straight sawn joint where the corners have closed, so
//     the race road's own age and mix run on into it; past the joint the side road is as old as it is. An overlook's lot is
//     the race road's job all through, as the Parkway's are. All with cracks, cuts and stains of their own.
// Night keeps the old mean (the lamps, the beams and the dark were tuned on it); water darkens it further.
//
// _RoadLane / _RoadLane2 are per material (AsphaltLook.LaneOf, set by TextureHD's road path). _PSXAsph.x 0 = off:
// one uniform branch, nothing below is evaluated.
#ifndef PSX_ASPHALT_INCLUDED
#define PSX_ASPHALT_INCLUDED

float4 _PSXAsph;       // GLOBAL: x 1 = on (and both sheets bound), y tone gain (0 = 1), z grain contrast gain (0 = 1), w bits: 1 tools' view, 2 the ages OFF, 4 the road numbers OFF
#ifndef PSX_BLOCK_ROADLANE   // (in the material block of a shader that has one: tools/srpbatch.py)
float4 _RoadLane;      // x the left shoulder (m), y a lane's width (m), z lanes (0 a slab, -1 a stage's side road), w kind: 0 not asphalt, 1 new, 2 old, 3 sun-bleached
#endif
#ifndef PSX_BLOCK_ROADLANE2   // (in the material block of a shader that has one: tools/srpbatch.py)
float4 _RoadLane2;     // x the road's width (m), y metres a v unit, z the centre turn lane's number (-1 none), w a seed
#endif

// how far the night's road has come: its lamps, beams and dark were tuned on the old, darker mean. Dusk (0.75: stars out, lamps
// lit) is half way there, dawn and sunset (0.5 and less) are day
inline float PSXAsphNightK() { return smoothstep(0.5, 1.0, _PSXNight); }

// the far land's roads and lots (CityFar: one mean colour, the old asphalt's) with the near ones; 1 while the switch is off
inline float PSXAsphFarGain()
{
    return _PSXAsph.x > 0.5 ? lerp(2.1, 1.0, PSXAsphNightK()) : 1.0;
}

#ifdef PSX_HD
#ifdef UNITY_SEPARATE_TEXTURE_SAMPLER
Texture2D _PSXAsphCracks, _PSXAsphNoise;     // read through the HD set's own sampler (THE SAMPLER BUDGET)
#else
sampler2D _PSXAsphCracks, _PSXAsphNoise;
#endif

#define ASPH_TONE_NEW    float3(0.0560, 0.0568, 0.0585)   // laid in the last two years: the binder still black on the stones
#define ASPH_TONE_MID    float3(0.0965, 0.0975, 0.0985)
#define ASPH_TONE_OLD    float3(0.1355, 0.1360, 0.1345)
#define ASPH_TONE_BLEACH float3(0.1730, 0.1740, 0.1740)
#define ASPH_TONE_SHOULD float3(0.1330, 0.1270, 0.1165)   // a shoulder: older than its lanes, browner
#define ASPH_MEAN_NEW    0.0400   // the HD set's own mean, the night's level
#define ASPH_MEAN_MID    0.0460
#define ASPH_MEAN_OLD    0.0517
#define ASPH_TILE_A      1.63     // metres a copy of the 2048 sheet: its 2 to 3.5 cm stones come out near 1 cm
#define ASPH_TILE_B      2.21
#define ASPH_LOW_LOD     7.0      // the sheet's own blotches, divided out (they are what shows a tile)
#define ASPH_PANEL_M     14.63    // a crack panel's length along the road (a lane's own is 0.72 to 1.35 of it)
#define ASPH_PATCH_M     27.0     // one candidate repair every so many metres of road
#define ASPH_JOB_M       118.0    // a paving job, 47 to 189 m of it
#define ASPH_STRETCH     5.0      // jobs in a stretch of one age, 590 m of a street...
#define ASPH_STRETCH_FWY 9.0      // ...and a kilometre of a freeway or a stage
#define ASPH_TAR         float3(0.0290, 0.0290, 0.0305)
#define ASPH_WET         0.45     // the pale road loses this much more once it is soaked (PSXAsphWet)
#define ASPH_BAND0       0.060547 // an unmarked street's texels: the two-lane texture's paint-free band, 15.5 to 120.5 of its
#define ASPH_BAND1       0.470703 // 256 columns, laid across the whole road (AsphaltRoads.Wide)
#define ASPH_POOL        0.30     // and this much more again under standing water
#define ASPH_FILM_W      0.76     // the wetness of a road that is soaked but carries no pool (PSXRain2.cginc: R2_FILM)

// A PALE ROAD IS NOT A PALE WET ROAD: what the surface keeps under water, on top of the shader's own WET_DARKEN. Stone and
// binder are dark once soaked, however thin the film, and darker again under a pool, or its rim cannot be seen. Goes out
// where the day's tone does (PSXAsphaltAt: the night keeps the old mean, and the old mean's wet road).
// `pale` 0..1: how far the surface is from the dark road the wet look was first tuned on (new asphalt loses little more)
inline float PSXAsphWet(float w, float pale)
{
    float day = 1.0 - PSXAsphNightK();
    float soak = saturate(w / ASPH_FILM_W), pool = saturate((w - ASPH_FILM_W) / (1.0 - ASPH_FILM_W));
    return lerp(1.0, (1.0 - ASPH_WET * pale * soak) * (1.0 - ASPH_POOL * pale * pool), day);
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
    float pale;                    // 0 a new road .. 1 an old one, for the wet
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
#ifndef PSX_BLOCK_ROADPAINT_TEXELSIZE   // (in the material block of a shader that has one: tools/srpbatch.py)
float4 _RoadPaint_TexelSize;
#endif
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

// THE AGE: 0 new, 1 middle, 2 old. `u` the stretch's own number 0..1; rid.y 0 = nobody numbered this road (a stage's, a slab).
// A city road's texture is already a new one's or an old one's (CityMeshes.SurfaceOf: four roads in ten new, junctions with
// their main road): a new one is NEW or MIDDLE, an old one OLD or MIDDLE. Freeways are resurfaced most often, side streets
// hardly ever: of 100 stretches NEW / MIDDLE / OLD come out 33 / 49 / 18 on a freeway, 25 / 42 / 33 on a main street,
// 13 / 45 / 42 on a side street; on a stage 15 / 35 / 50.
float PSXAsphAge(float kind, float lanes, float4 rid, float u)
{
    if (lanes < 0.5) return kind < 1.5 ? 1.0 : 2.0;                          // a slab: as it was laid
    if (rid.y < 0.5 || rid.z > 200.0) return kind < 1.5 ? step(0.5, u) : step(0.15, u) + step(0.50, u);
    float3 pn = float3(0.82, 0.62, 0.32), po = float3(0.30, 0.55, 0.70);
    float r = rid.z;
    return kind < 1.5 ? step(r < 0.5 ? pn.x : r < 1.5 ? pn.y : r < 2.5 ? pn.z : pn.y, u)
                      : 1.0 + step(u, r < 0.5 ? po.x : r < 1.5 ? po.y : r < 2.5 ? po.z : po.y);
}

// THE PAVING JOBS: 118 m apart, each joint anywhere in the middle six tenths of its place; five jobs to an age, or nine.
// The job at `along`, and how far past its joint that is (in jobs)
float PSXAsphJob(float along, float seed, out float past)
{
    float jv = along / ASPH_JOB_M, jc = floor(jv);
    past = jv - jc - (0.2 + 0.6 * PSXAsphHash(float2(jc * 3.0 + 11.0, seed + 5.0)).x);
    return past < 0.0 ? jc - 1.0 : jc;
}

// wp the world XZ (m) and its derivatives; ruv the road's own uv (u 0..1 across, v along) and its derivatives; area above;
// rid AsphaltRoads.cs: x metres this road has run before this edge's V began, y the road's number (0 none), z its class, w an
// unmarked street's true width (0: the texture's u says where on the road this is).
// A stage's side road (PSXRacingBuilder.StageSideRoads.SideAge): x where on the race road its nearer mouth is (m), y its
// number, z 256 (a lot: the race road's pavement all through) or 512 (a road with a joint) + its width in decimetres,
// w where along it that joint is: s > w is its own pavement, or s < -w at its far end. 1024 + its width: the race road itself where it is
// laid from the photo (StageLineEase.Age): its full traffic
PSXAsph PSXAsphaltAt(float2 wp, float2 wdx, float2 wdy, float2 ruv, float2 rdx, float2 rdy, float area, float4 rid)
{
    PSXAsph s = (PSXAsph)0;
    float kind = _RoadLane.w, lanes = _RoadLane.z;
    float uM = _RoadLane2.x, W = uM, vM = _RoadLane2.y, lw = max(_RoadLane.y, 1.0);
    float acr = ruv.x * uM, along = ruv.y * vM + rid.x;
    float side = step(200.0, rid.z), lot = 0.0, own = 0.0, joint = 1e4;
    [flatten] if (side > 0.5)
    {
        // laid from its own middle; one lane, or two past 4.5 m
        lot = step(rid.z, 511.5); W = max((rid.z - 256.0 * floor(rid.z / 256.0)) * 0.1, 2.0);
        lanes = W > 4.5 ? 2.0 : 1.0; lw = W / lanes; acr += 0.5 * W; along = ruv.y * vM;
        joint = lot > 0.5 ? 1e4 : rid.w >= 0.0 ? along - rid.w : -rid.w - along;
        own = lot > 0.5 ? 0.0 : step(0.0, joint); joint = abs(joint);
    }
    float mark = step(0.5, side + step(rid.w, 0.05));      // 0: an unmarked street, in its own metres: two lanes, or one under 5 m
    [flatten] if (mark < 0.5) { W = rid.w; uM = W / (ASPH_BAND1 - ASPH_BAND0); acr = (ruv.x - ASPH_BAND0) * uM; lanes = W > 5.0 ? 2.0 : 1.0; lw = W / lanes; }
    float3 sw = frac(floor(_PSXAsph.w + 0.5) / float3(2.0, 4.0, 8.0)) >= 0.5;       // the three bits of _PSXAsph.w
    float seed = _RoadLane2.w + rid.y * 61.0;

    // the job, its tone and its age: the race road's own where a side road's mouth or a lot is that road's pavement
    float its = side * (1.0 - own), js = its > 0.5 ? _RoadLane2.w : seed, jd;
    float job = PSXAsphJob(its > 0.5 ? rid.x : along, js, jd);
    float2 jh = PSXAsphHash(float2(job * 5.0 + 2.0, js + 31.0));
    float jn = rid.y < 0.5 || rid.z < 0.5 || side > 0.5 ? ASPH_STRETCH_FWY : ASPH_STRETCH;
    float ju = PSXAsphHash(float2(floor((job + frac(js * 0.137) * jn) / jn) * 7.0 + 3.0, js + 77.0)).y;
    if (own > 0.5) ju = PSXAsphHash(float2(rid.y * 7.0 + 3.0, _RoadLane2.w + 19.0)).y;           // one age to a side road
    float age = own > 0.5 ? step(0.13, ju) + step(0.56, ju) : PSXAsphAge(kind, lanes, rid, ju);
    float jm = min(its > 0.5 ? 1e4 : abs(jd) * ASPH_JOB_M, joint);           // metres to the nearest joint
    if (sw.y > 0.5) age = kind < 1.5 ? 1.0 : 2.0;                             // (LAB asphalt_ages OLD) every road as it was laid
    if (sw.z > 0.5) { along = ruv.y * vM; seed = _RoadLane2.w; }              // (LAB asphalt_vary OLD) every block counts from its own start
    bool isNew = age < 0.5, isOld = age > 1.5, bleached = kind > 2.5;
    float3 toneC = isNew ? ASPH_TONE_NEW : !isOld ? (bleached ? ASPH_TONE_OLD : ASPH_TONE_MID) : bleached ? ASPH_TONE_BLEACH : ASPH_TONE_OLD;
    float grainK = (isNew ? 0.66 : !isOld ? 0.60 : bleached ? 0.50 : 0.56) * (_PSXAsph.z > 0.0 ? _PSXAsph.z : 1.0);
    float worn = isNew ? 0.35 : isOld ? 1.0 : 0.85;                            // how uneven it has become

    // four sizes of patchiness out of one sheet, read twice, on two frames that no street grid lies along (a road along a
    // sheet's own axis saw the same patches come back every 96 m)
    float2 wn = float2(0.9231 * wp.x - 0.3846 * wp.y, 0.3846 * wp.x + 0.9231 * wp.y) / 96.0;
    float4 n = PSX_RB_GRAD(_PSXAsphNoise, wn, wdx / 96.0, wdy / 96.0);
    float2 wm = float2(0.9701 * wp.x + 0.2425 * wp.y, -0.2425 * wp.x + 0.9701 * wp.y) / 11.7;
    float4 m = PSX_RB_GRAD(_PSXAsphNoise, wm + 0.37, wdx / 11.7, wdy / 11.7);
    float2 wt = PSXAsphTurn(wp), tdx = PSXAsphTurn(wdx), tdy = PSXAsphTurn(wdy);
    float brown = 0.0;

    // THE LANES
    // what traffic and paving machines leave runs ALONG the road: the same sheet drawn out eight times as long as it is
    // wide in the road's own frame, each job at a place of its own in it, and never twice the same way past a repeat
    float4 k = m;
    [branch] if (lanes > 0.5)
        k = PSX_RB_GRAD(_PSXAsphNoise, float2(acr / 7.3 + along / 320.0, along / 61.0) + jh, float2(rdx.x * uM / 7.3, rdx.y * vM / 61.0), float2(rdy.x * uM / 7.3, rdy.y * vM / 61.0));
    float tone = 1.0 + worn * (0.30 * (n.a - 0.5) + 0.34 * (n.r - 0.5) + 0.26 * (k.r - 0.5) + 0.19 * (k.g - 0.5) + 0.12 * (m.g - 0.5));
    float shL = side > 0.5 || mark < 0.5 ? 0.0 : _RoadLane.x;
    float lc = (acr - shL) / lw, li = floor(lc), f = lc - li;
    // the footprint of a pixel on the road (m), and how true the road's own frame is here: 1 on a full ribbon, about a
    // half on an unmarked street (its lane-wide band of texels drawn across the whole road), 0 on a mark cut from the
    // paint's own texels (a stop bar, an arrow), which must not take a crack or a wheel path from that one spot; 2 and more
    // where a strip beside a median carries a whole road's worth of u (its lanes came out as fine stripes along the line)
    float2 fa = float2(rdx.x, rdy.x) * uM, fs = float2(rdx.y, rdy.y) * vM;
    float px = max(length(fa), 1e-4), py = max(length(fs), 1e-4);
    float jac = abs(fa.x * fs.y - fa.y * fs.x) / max(area, 1e-10);
    float road = step(0.5, lanes) * step(0.2, jac) * step(jac, 1.8);
    float inL = road * step(0.0, lc) * step(lc, lanes);
    float turn = abs(li - _RoadLane2.z) < 0.5 ? 1.0 : 0.0;
    float traf = inL * lerp(1.0, 0.35, turn) * (1.0 - side * (rid.z > 1023.5 ? 0.0 : lot > 0.5 ? 0.75 : 0.45));   // (a lot, a side road: few wheels, and not in one line)
    float x = (f - 0.5) * lw + (n.r - 0.5) * 0.7;
    float ax = abs(x) - 0.80;
    float path = exp(-ax * ax * 8.0) * traf * (0.72 + 0.56 * k.r);
    float oil = exp(-x * x * 5.6) * traf * (0.66 + 0.68 * k.g);
    tone *= 1.0 + path * (isNew ? 0.10 : 0.15);
    tone *= 1.0 - oil * (isNew ? 0.07 : isOld ? 0.18 : 0.16);
    s.polish = path;

    // THE SHOULDERS, and the grit along a kerb
    float out_ = road * (1.0 - inL);
    float sd = (lc < 0.0 ? -lc : lc - lanes) * lw;                       // metres past the lanes
    float shW = lc < 0.0 ? shL : W - shL - lanes * lw;    // that shoulder's width
    float wide = out_ * step(0.8, shW);
    toneC = lerp(toneC, bleached && !isNew ? toneC * float3(1.02, 1.0, 0.96) : ASPH_TONE_SHOULD * (isNew ? 0.56 : isOld ? 1.0 : 0.84), wide);
    float ed = abs(min(acr, W - acr));                                    // (abs: a side road's mouth opens past its own edges)
    float grit = road * saturate(1.0 - ed / 0.55) * (0.5 + m.g) * (isNew ? 0.5 : 1.0);
    tone *= 1.0 - 0.10 * grit;
    brown += 0.6 * grit;

    // a job's own tone (a new one's next to nothing: one crew, one mix)
    tone *= 1.0 + road * (isNew ? 0.10 : 0.26) * (jh.x + jh.y - 1.0);

    float tar = 0.0, slit = 0.0, patchK = 0.0, patchT = 1.0;
    // (past where a pixel covers a quarter of a metre none of the next can be seen)
    [branch] if (road > 0.5 && py < 0.9)
    {
        float aa = max(0.55 * max(px, py * 0.5), 0.005);

        // CRACKS, more on tired stretches, none on a new road. A crack right across the road: drawn 1.1 to 2.4 lanes long
        // before it turns round and goes on (so it does not come back lane by lane), and a crack in one lane: every lane
        // has its own spacing and its own place to begin (so no two stand abreast twice). Both bend a way of
        // their own, so one panel of the sheet never gives the same line twice
        float cv = along / ASPH_PANEL_M, cr = floor(cv);
        float tired = PSXAsphHash(float2(floor((cr + frac(seed * 0.31) * 6.0) / 6.0) * 11.0 + 3.0, seed + 13.0)).x;
        tired *= tired * (isNew ? 0.0 : !isOld ? 0.9 : bleached ? 1.5 : 2.1);
        float4 c = float4(0.0, 0.0, 0.0, 0.0); float on = 0.0;
        float2 hr = PSXAsphHash(float2(cr * 5.0 + 1.0, seed + 101.0));
        [branch] if (hr.x < 0.26 * tired)
        {
            float2 hs = PSXAsphHash(float2(cr * 13.0 + 7.0, seed + 211.0));
            float len = lw * (1.1 + 1.3 * hs.x), q = acr / len + hs.y * 8.0, qi = floor(q);
            // every other piece stands half a turn round: the crack goes on over the join with its slope and its width
            float odd = step(0.25, frac(qi * 0.5));
            float fl = abs(step(0.5, frac(hr.y * 23.9)) - odd), up = abs(step(0.5, frac(hr.y * 41.3)) - odd);
            float fu = fl > 0.5 ? 1.0 - (q - qi) : q - qi, cw = cv + 0.040 * sin(acr * 0.61 + hs.x * 40.0) + 0.016 * sin(acr * 1.7 + hs.y * 40.0);
            c = PSX_RB_GRAD(_PSXAsphCracks, float2(((hr.y < 0.6 ? 0.0 : 1.0) + clamp(fu, 0.004, 0.996)) * 0.125, up > 0.5 ? -cw : cw),
                            float2(rdx.x * uM / len * 0.125, rdx.y * vM / ASPH_PANEL_M), float2(rdy.x * uM / len * 0.125, rdy.y * vM / ASPH_PANEL_M));
            on = road;                                                        // (it goes on to the edge of the pavement)
        }
        float2 hq = PSXAsphHash(float2(li * 3.0 + 11.0, seed + 47.0));
        float lm = ASPH_PANEL_M * (0.72 + 0.63 * hq.x), lv = along / lm + hq.y * 9.0, cl = floor(lv);
        float2 hl = PSXAsphHash(float2(cl * 7.0 + 5.0, li * 37.0 + seed + 11.0));
        [branch] if (inL > 0.5 && hl.x < 0.46 * tired)
        {
            float2 hs = PSXAsphHash(float2(cl * 19.0 + 3.0, li * 23.0 + seed + 307.0));
            float fu = step(0.5, frac(hl.y * 23.9)) > 0.5 ? 1.0 - f : f;
            fu += (lv - cl - 0.5) * (hs.x - 0.5) * 0.36 + 0.040 * sin(along * 0.53 + hs.x * 40.0) + 0.018 * sin(along * 1.37 + hs.y * 40.0);   // leaning, and bent
            float cw = lv;
            float4 d = PSX_RB_GRAD(_PSXAsphCracks, float2((2.0 + floor(hs.y * 5.999) + clamp(fu, 0.004, 0.996)) * 0.125, hl.y > 0.5 ? -cw : cw),
                                   float2(rdx.x * uM / lw * 0.125, rdx.y * vM / lm), float2(rdy.x * uM / lw * 0.125, rdy.y * vM / lm));
            // a leaning crack that reaches the lane's edge thins out there: cut off by the lane's line it ended as a blunt stub
            d.rg = min(d.rg, 0.75 + 0.25 * saturate(min(f, 1.0 - f) * lw / 0.45));
            c = float4(max(c.rg * on, d.rg), max(c.b * on, d.b), d.g > c.g * on ? d.a : c.a);
            on = 1.0;
        }
        tar = saturate((0.025 * clamp(jac * 1.25, 0.5, 1.0) + 0.012 * (m.b - 0.5) - (1.0 - c.r) * 0.12) / aa + 0.5) * on * min(1.0, 0.040 / aa);
        tar *= 0.60 + 0.80 * saturate(m.r * 0.6 + m.g * 0.4);                 // worn thin in places
        slit = saturate((0.0085 - (1.0 - c.g) * 0.06) / aa + 0.5) * on * min(1.0, 0.012 / aa) * c.a;   // (half a sheet texel is added: between two texels the distance never reads 0; a finer crack is a fainter one, the sheet's alpha)
        tone *= 1.0 - 0.22 * saturate(c.b * 2.0 - 1.0) * traf;                // drips and rubber

        // THE JOINT between the outer lane and a wide shoulder: tar, in lengths
        float jw = 0.016 + 0.014 * (m.b - 0.5);
        float js = abs(sd - 0.34 - 0.05 * (m.g - 0.5));
        tar = max(tar, wide * saturate((jw - js) / aa + 0.5) * smoothstep(0.44, 0.50, n.g) * min(1.0, 0.03 / aa) * (isNew ? 0.0 : 1.0));

        // UTILITY CUTS: one candidate every 27 m - across the road, along a lane, or a box in a lane; none in a new road. A
        // stage's road and a circuit's (seeds past 100) keep the box, a repair of its own; nothing is buried under them, so no
        // trench (the owner's slide 2, 12-22: a thin dark line right across NC 226A)
        float pv = along / ASPH_PATCH_M + 0.31, pc = floor(pv), ps = (pv - pc) * ASPH_PATCH_M;
        float2 h1 = PSXAsphHash(float2(pc * 3.0 + 7.0, seed + 57.0));
        [branch] if (h1.x < (isNew ? 0.0 : !isOld ? 0.15 : bleached ? 0.26 : 0.40) && (h1.y >= 0.38 || _RoadLane2.w < 80.0))
        {
            float2 h2 = PSXAsphHash(float2(pc * 11.0 + 2.0, seed + 9.0)), h3 = PSXAsphHash(float2(pc * 17.0 + 13.0, seed + 149.0));
            float ca = shL + (floor(h2.y * lanes * 0.999) + 0.5 + (h3.x - 0.5) * 0.5) * lw;
            float hw = 0.45 + 0.85 * h3.y, hs = 0.6 + 2.6 * h3.x * h3.x;
            if (h1.y < 0.24) { ca = 0.5 * W; hw = W; hs = 0.32 + 0.3 * h3.y; }        // a trench across
            else if (h1.y < 0.38) { hw = 0.36 + 0.2 * h3.y; hs = 6.0 + 4.0 * h3.x; }   // one along
            float cs = lerp(hs + 0.6, ASPH_PATCH_M - hs - 0.6, h2.x);
            float d = max(abs(acr - ca) - hw, abs(ps - cs) - hs) + (m.b - 0.5) * 0.035;
            patchK = saturate(0.5 - d / aa) * (1.0 - wide);
            float rim = saturate((0.020 + 0.012 * (m.b - 0.5) - abs(d)) / aa + 0.5) * min(1.0, 0.045 / aa) * (1.0 - wide);
            float pt = frac(h3.y * 7.31 + h2.x * 3.7);
            patchT = pt < 0.72 ? lerp(0.56, 0.78, pt / 0.72) : lerp(1.10, 1.22, (pt - 0.72) / 0.28);
            if (!isOld) patchT = lerp(patchT, 1.0, 0.25);
            tar = max(tar, rim * 0.85);
        }

        // a straight joint across the road where the next job begins
        tar = max(tar, saturate((0.010 + 0.008 * side - jm) / aa + 0.5) * min(1.0, 0.02 / aa) * (0.7 + 0.2 * side));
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
    r *= isOld ? 1.024 : 1.040;                         // the eased contrast's own mean, put back to 1

    float lum = dot(toneC, float3(0.2126, 0.7152, 0.0722));
    s.pale = saturate((lum - 0.050) / 0.070);
    float3 a = toneC * tone * lerp(float3(1.0, 1.0, 1.0), float3(1.05, 0.99, 0.90), saturate(brown));
    // the night: the old mean, whatever the day's
    float mean0 = isNew ? ASPH_MEAN_NEW : isOld ? ASPH_MEAN_OLD : ASPH_MEAN_MID;
    float nightK = PSXAsphNightK();
    float keep = lerp(1.0, mean0 / max(lum, 1e-3), nightK);
    a *= keep;
    s.meanK = lum * keep / mean0;
    s.alb = a * r;
    slit *= 1.0 - patchK;
    s.alb = lerp(s.alb, s.alb * 0.28, slit);
    s.alb = lerp(s.alb, ASPH_TAR, tar * 0.92);
    // tools: the ages in flat colours - new blue, middle yellow, old red, a slab grey
    if (sw.x > 0.5) s.alb = lanes < 0.5 ? float3(0.12, 0.12, 0.12) : isNew ? float3(0.03, 0.12, 0.6) : isOld ? float3(0.55, 0.05, 0.03) : float3(0.5, 0.4, 0.03);
    s.tar = tar; s.slit = slit;
    s.rag = (m.b - 0.5) * (isNew ? 0.4 : 1.0);
    s.wear = saturate((isNew ? 0.05 : isOld ? 0.36 : 0.22) * smoothstep(0.50, 0.80, m.g) + 0.85 * tar + 0.6 * slit);
    return s;
}
#endif
#endif
