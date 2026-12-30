// R1a PART 2a (2026-11-13): THE CAR SHOWS THE HIT, on PSX/CarPaint.
// Per renderer from DamageLook.cs (a MaterialPropertyBlock on the player's career car only:
// AI and traffic never get one, so _PSXDmgOn is 0 and none of this runs - the paint is the
// signed-off paint bit for bit). It shows the car's damage rows: panel_damage per zone (1/3 a
// scrape and a cracked cover, 2/3 a dent, 1 crumpled; a crushed bar only deepens a cover that
// already shows), roof_glass (1/3 cracked glass, 2/3 a dented roof, 1 crushed) and lamp_out (a
// dark lens and no glow). Included after _LightMask is declared.
//   _PSXDmgA     x front, y rear, z left side, w right side (0..1)
//   _PSXDmgB     x roof and glass, y / z where on the nose / tail it was struck (-1 left .. 1 right), w seed
//   _PSXDmgF R U xyz the car's forward / right / up in the body's frame, w 1 / the box's half extent
//   _PSXDmgC     xyz the collider box's centre in the body's frame (m)
//   _PSXLampOut  x head L, y head R, z tail L, w tail R (1 = broken and dark, 0.5 = broken glass, the lamp still lights)
#ifndef PSX_CAR_DAMAGE_INCLUDED
#define PSX_CAR_DAMAGE_INCLUDED

float _PSXDmgOn;
float _PSXGlsEdge;   // DAMAGE-1224, the row "crashbody": what a car's glass and lamps look like broken (PSXCarGlass.cginc)
float _PSXGlsOn;   // damage round 2 (PSXCarGlass.cginc): 1 = the panes and the lenses break there, not here
// DAMAGE ROUND 3 (owner, 11-17: "The wavy lines when glass breaks also appear on the car body. I don't
// like them, but otherwise the deformation and cracked glass looks decent"). The wavy lines were two
// noise CONTOURS drawn dark on the paint: the "cracked cover" (iso-line 0.5 of a 6.5/m noise, on every
// face that met the hit - a door, a wing, not only a plastic cover) and the creases' dark line (the
// same noise's zero of the fold, 5 cm of it). Both are pictures of lines on the body, not of a bent
// panel. Global (DamageGlass.Write): 1 = round 2's lines (PSX_DMG_NOWAVY=0); 0 (unset) = none - the
// folds stay in the reflections and the light (the normal, the vertex dents), the scrapes stay.
float _PSXDmgLines;
float4 _PSXDmgA, _PSXDmgB, _PSXDmgF, _PSXDmgR, _PSXDmgU, _PSXDmgC, _PSXLampOut;
// a wheel's rash (WheelScuff.cs; PSXCarGlass.cginc PSXWheelRash draws it): x amount, y where (rad), z radius (m), w seed
float4 _PSXWheelRash;
// DAMAGE-1219 global (DamageSides.PushGlobal): the rim's rash reads and a gouged wheel is bent; 0 = before
float _PSXDmgSides;

// DAMAGE-1224 (Scripts/Crash, LAB "crashbody"): 1 on a car whose body mesh is its own bent copy. Its vertices already
// stand where the blow put them; TEXCOORD3 has each one's rest place (xyz: the glass, the lamps, the snow and the drops
// keep to it) and how scraped it is (w). The zone push and the zone folds below then stay out of it. 0 (unset) = before.
float _PSXDentOn;
static float psxDentLens = 0.0;     // DAMAGE-1224: a broken headlamp's shell, 0..1 how much of it is gone (the vertex' second number, 3 to 4)
static float psxDentScrape = 0.0;   // the pixel's w, set by the paint's frag
// how far a turned face is drawn by its own facet: creased steel, not a smooth cloth
#define DENT_FACET 0.90
// Buckled lacquer is no clear mirror: on creased metal the picture in it is this many mips softer, its horizon this much
// wider (12-25: the hard edge between road and sky ran along the mesh's triangles and read as torn paper).
#define DENT_MIRROR_LOD 2.6
#define DENT_HORIZON 0.30
#define DISH_GLASS_LOD 5.5            // ...and in a hollow of dark paint the sheet rule takes for glass (its mirror has no horizon to widen)
float4 _PSXDentRub;                 // the colour that rubbed off on it, w 1 = known

// SCUFFS ARE LINES (coordinator, 12-25: they read as pale smears). Each runs the way the two slid - along the car on its
// side, across it on its ends - and is a few millimetres wide: fine ones that only dull the lacquer, the other car's paint
// or the wall's dust over them where it pressed, primer and bright steel only in the core. t = metres along, y = up.
// Lines finer than a pixel fade to what they cover on the whole, so they never crawl.

float DmgHash(float3 p)
{
    p = frac(p * 0.3183099 + 0.1);
    p *= 17.0;
    return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
}

float DmgNoise(float3 x)
{
    float3 i = floor(x);
    float3 f = frac(x);
    f = f * f * (3.0 - 2.0 * f);
    float a = lerp(DmgHash(i), DmgHash(i + float3(1, 0, 0)), f.x);
    float b = lerp(DmgHash(i + float3(0, 1, 0)), DmgHash(i + float3(1, 1, 0)), f.x);
    float c = lerp(DmgHash(i + float3(0, 0, 1)), DmgHash(i + float3(1, 0, 1)), f.x);
    float d = lerp(DmgHash(i + float3(0, 1, 1)), DmgHash(i + float3(1, 1, 1)), f.x);
    return lerp(lerp(a, b, f.y), lerp(c, d, f.y), f.z);
}

float DentLines(float t, float y, float pitch, float runs, float px, float seed)
{
    return (DmgNoise(float3(t / runs, y / pitch, seed)) - 0.5) * saturate(1.5 - px / (0.5 * pitch));
}

void DentScuffs(inout float3 albedo, inout float matte, float t, float y0, float amount, float seed)
{
    // the hand that drew them was not steady: a slow wander, and a slant of its own
    float y = y0 + 0.014 * (DmgNoise(float3(t * 1.3, y0 * 1.7, seed)) - 0.5) + t * 0.045 * (frac(seed * 7.31) - 0.5);
    float px = max(fwidth(y), 1e-5);
    // one field of lines, from bundles a hand wide down to hairs of two millimetres
    // (owner, 12-28: a white side was ruled with dark lines from lamp to lamp, like a smeared picture. What rubs along a car touches it here and
    // there, on what stands out: runs of a hand or two, and clean paint between them)
    float A = 0.5 + 1.55 * (0.27 * DentLines(t, y, 0.0340, 0.34, px, seed + 11.0) + 0.40 * DentLines(t, y, 0.0115, 0.25, px, seed + 19.0) +
                            0.50 * DentLines(t, y, 0.0048, 0.18, px, seed + 29.0) + 0.46 * DentLines(t, y, 0.0021, 0.14, px, seed + 41.0));
    float spot = 0.62 - 0.34 * saturate(amount);
    amount *= smoothstep(spot, spot + 0.16, DmgNoise(float3(t * 2.7, y0 * 8.0, seed + 53.0)));
    // the harder it pressed, the more of them bit; where it eases off they thin out one by one
    float a = saturate(amount * (0.55 + 0.75 * DmgNoise(float3(t * 1.9, y0 * 6.0, seed + 3.7))));
    float s = 0.035 + 0.06 * saturate(px / 0.012);
    float T = lerp(0.98, 0.45, a);
    float dust = smoothstep(T - s, T + s, A) * smoothstep(0.02, 0.10, a);
    float fine = smoothstep(T - 0.24 - s, T - 0.10 + s, A) * smoothstep(0.02, 0.12, a);
    float B = T + 0.13 + 0.16 * (1.0 - smoothstep(0.45, 0.85, a));
    float bare = smoothstep(B - s, B + s, A) * smoothstep(0.35, 0.60, a);
    albedo = lerp(albedo, albedo * 0.78 + 0.05, fine * 0.6);
    albedo = lerp(albedo, _PSXDentRub.rgb * (0.68 + 0.24 * A), dust * (0.45 + 0.45 * smoothstep(T, T + 0.22, A)) * _PSXDentRub.w);
    float3 metal = lerp(float3(0.33, 0.33, 0.32), float3(0.48, 0.45, 0.46), smoothstep(B + 0.05, B + 0.16, A));
    albedo = lerp(albedo, metal, bare * 0.9);
    matte = max(matte, max(fine * 0.35, max(dust * 0.75, bare * 0.5)));
}

float3 DmgAxes()
{
    return float3(length(unity_ObjectToWorld._m00_m10_m20), length(unity_ObjectToWorld._m01_m11_m21),
                  length(unity_ObjectToWorld._m02_m12_m22));
}

// A body-frame point in the car's box: x across (-1 left .. 1 right), y up, z along (-1 tail .. 1 nose).
float3 DmgCar(float3 bpos)
{
    float3 p = bpos - _PSXDmgC.xyz;
    return float3(dot(p, _PSXDmgR.xyz) * _PSXDmgR.w, dot(p, _PSXDmgU.xyz) * _PSXDmgU.w, dot(p, _PSXDmgF.xyz) * _PSXDmgF.w);
}

// Each zone's mask x its amount here (nose, tail, left, right; under the beltline), and the roof's share.
float4 DmgZones(float3 c, out float roof)
{
    float low = 1.0 - smoothstep(0.30, 0.55, c.y);           // under the beltline
    float nose = smoothstep(0.42, 0.78, c.z) * saturate(1.3 - abs(c.x - _PSXDmgB.y) * 0.85);
    float tail = smoothstep(0.42, 0.78, -c.z) * saturate(1.3 - abs(c.x - _PSXDmgB.z) * 0.85);
    float doors = 1.0 - smoothstep(0.55, 0.85, abs(c.z));
    float left = smoothstep(0.45, 0.85, -c.x) * doors;
    float right = smoothstep(0.45, 0.85, c.x) * doors;
    roof = smoothstep(0.22, 0.48, c.y) * _PSXDmgB.x;
    // DAMAGE-1219 (_PSXDmgC.w, DamageLook.Look.roofSide): a roof edge struck on one side dents that side
    if (abs(_PSXDmgC.w) > 0.5) roof *= saturate(1.3 - abs(c.x - _PSXDmgC.w) * 0.85);
    return float4(nose * _PSXDmgA.x, tail * _PSXDmgA.y, left * _PSXDmgA.z, right * _PSXDmgA.w) * low;
}

// How struck the body is here (0..1: the worst zone that covers it).
float DmgAmount(float3 c, out float roof)
{
    float4 z = DmgZones(c, roof);
    return max(max(z.x, z.y), max(z.z, z.w));
}

// THE SKIN PUSHED IN: a dent a centimetre or two, crumple up to ~8, a crushed roof ~15
// (the collider does not move). Object space in, object space out.
float3 PSXCarDamageVert(float3 v)
{
    if (_PSXDmgOn < 0.5 || _PSXDentOn > 0.5) return v;
    float3 axisL = max(DmgAxes(), 1e-5);
    float3 bpos = v * axisL;
    float roof;
    float a = DmgAmount(DmgCar(bpos), roof);
    if (a + roof < 0.01) return v;
    float n = DmgNoise(bpos * 3.1 + _PSXDmgB.w);
    float push = a * a * 0.05 * (0.3 + 1.4 * n) + roof * roof * 0.12 * (0.6 + 0.8 * n);
    float3 toC = _PSXDmgC.xyz - bpos;
    bpos += toC * (push / max(length(toC), 0.05));
    return bpos / axisL;
}

// DAMAGE-1219: A GOUGED WHEEL IS BENT (stage 3, "a new wheel"): over the struck arc the rim's lip and the
// tyre's shoulder are pushed in toward the hub by up to 2.5 cm, a flat in the wheel's round. Wheel object
// space: the axle is x, the hub at the origin. Object space in, object space out.
float3 PSXWheelBend(float3 v)
{
    if (_PSXDmgSides < 0.5 || _PSXWheelRash.x < 0.84) return v;
    float3 axisL = max(DmgAxes(), 1e-5);
    float3 b = v * axisL;
    float R = max(_PSXWheelRash.z, 0.1);
    float rho = length(b.yz);
    if (rho < R * 0.5) return v;
    float ang = atan2(b.z, b.y);
    float da = abs(atan2(sin(ang - _PSXWheelRash.y), cos(ang - _PSXWheelRash.y)));
    float arc = 1.0 - smoothstep(0.25, 0.75, da);
    float push = 0.025 * arc * smoothstep(R * 0.5, R * 0.8, rho);
    b.yz *= 1.0 - push / rho;
    return b / axisL;
}

// THE PIXEL: scrapes to the primer, a dented or crumpled panel's waves in its reflections and
// its creases, cracked glass, a broken lamp's dark lens. Returns how much of the lamp here
// still lights (0 on a broken one); matte = how much of the lacquer's mirror the damage took.
float PSXCarDamage(inout float3 albedo, inout float3 N, out float matte, float3 bpos, float3 bnrm, float2 uv, float dull)
{
    matte = 0.0;
    float3 c = DmgCar(bpos);
    float seed = _PSXDmgB.w;
    float alive = 1.0;
    float4 m = tex2D(_LightMask, uv);
    float lens = saturate(max(max(m.r, m.g), max(m.b, m.a)) * 2.5);
    if (dot(_PSXLampOut, float4(1, 1, 1, 1)) > 0.0)
    {
        float dead = c.z > 0.0 ? (c.x < 0.0 ? _PSXLampOut.x : _PSXLampOut.y)
                               : (c.x < 0.0 ? _PSXLampOut.z : _PSXLampOut.w);
        alive = saturate(2.0 - 2.0 * dead);      // 0 -> 1, 0.5 -> 1, 1 -> 0 (VisualOnly.cs)
        if (dead > 0.0 && _PSXGlsEdge * _PSXGlsOn < 0.5)      // (else its shards keep their own color, PSXCarGlass2)
        {
            float shard = DmgNoise(bpos * 55.0 + seed);
            albedo *= lerp(1.0, lerp(0.10, 0.40, shard * shard), lens);
        }
    }
    float roof;
    float4 zw = DmgZones(c, roof);
    float a = max(max(zw.x, zw.y), max(zw.z, zw.w)) * (1.0 - dull);
    roof *= 1.0 - dull;
    if (_PSXDentOn > 0.5) { a = psxDentScrape * (1.0 - dull); roof = 0.0; }   // DAMAGE-1224: scraped where it rubbed, nowhere else
    if (a + roof < 0.004) return alive;
    float3 axisL = max(DmgAxes(), 1e-5);
    // glass: the sheet's dark, colourless texels (the paint's own test, roughly)
    float lum = dot(albedo, float3(0.30, 0.59, 0.11));
    float hi3 = max(albedo.r, max(albedo.g, albedo.b)), lo3 = min(albedo.r, min(albedo.g, albedo.b));
    float glassM = saturate((0.16 - lum) / 0.16) * (1.0 - saturate((hi3 - lo3) / max(hi3, 0.04) * 2.5 - 0.75));
    // SCRAPES: scuffed along the panel, down to bare steel, over more of it as it worsens
    float along = dot(bpos, _PSXDmgF.xyz), across = dot(bpos, _PSXDmgR.xyz);
    // ...on the faces that met it: the nose's front, a door's side
    float3 nB = normalize(bnrm);
    float fF = dot(nB, _PSXDmgF.xyz), fR = dot(nB, _PSXDmgR.xyz);
    float4 align = saturate(float4(fF, -fF, -fR, fR) * 1.8 - 0.35);
    float hitFace = _PSXDentOn > 0.5 ? 1.0 : dot(zw, align) / max(dot(zw, float4(1, 1, 1, 1)), 1e-3);
    // (12-29: a body that was rubbed and not bent had flat gray strips here, 4 cm high and 70 long, one of them from lamp to lamp on a tail; at
    // night they were red in its own lamps and read as stretched lights. It gets the lines of a bent one, by how struck the zone is)
    float3 was = albedo;
    float rubbed = _PSXDentOn > 0.5 ? a : saturate(a * 1.6) * hitFace;
    DentScuffs(albedo, matte, along + across, dot(bpos, _PSXDmgU.xyz), rubbed, seed);
    // a lamp's lens is scratched, its mirror shows it: no paint on it. The light map knows only the parts that burn; the amber, the clear and the
    // smoked ones (12-29: the scratches ran on over them) are what the shell's material mask calls neither glass, metal, trim nor paint
    float whole = max(lens, psxDentLens > 0.0 ? 1.0 : 0.0);
    #ifdef PSX_CAR_HAS_MATMASK
    if (_CarMatMaskOn > 0.2) { float4 k = tex2D(_CarMatMask, uv); whole = max(whole, saturate(1.0 - 2.5 * max(max(k.r, k.g), max(k.b, k.a)))); }
    #endif
    albedo = lerp(albedo, was, max(glassM, whole)); matte *= 1.0 - max(glassM, 0.6 * whole);
    if (_PSXDentOn > 0.5) hitFace = 0.0;      // (the cracks below are the unbent body's)
    // CRACKS: thin dark lines on the faces that met it (a cracked cover) - round 2 only (_PSXDmgLines)
    if (_PSXDmgLines > 0.5)
    {
        float r0 = DmgNoise(bpos * 6.5 + seed * 3.1);
        float crack1 = 1.0 - smoothstep(0.0, 0.022, abs(r0 - 0.5));
        albedo *= 1.0 - crack1 * hitFace * saturate(a * 3.0) * 0.5 * (1.0 - glassM);
    }
    // A BODY WITHOUT A BENT MESH: a struck zone has a hollow or two, wide and shallow, no ridge in them (12-29: folds a hand wide hung in a
    // flat tail like a curtain, nobody took them for a dent)...
    float hollow = _PSXDentOn > 0.5 ? 0.0 : saturate(a * 1.5 - 0.3);
    if (hollow > 0.0)
    {
        float3 q = bpos * 2.3 + seed * 0.7;
        float n0 = DmgNoise(q);
        float3 gB = float3(DmgNoise(q + float3(0.2, 0, 0)), DmgNoise(q + float3(0, 0.2, 0)), DmgNoise(q + float3(0, 0, 0.2))) - n0;
        N = normalize(N - mul((float3x3)unity_ObjectToWorld, gB / axisL) * (hollow * 0.29));      // (2.5 cm deep at the worst)
        matte = max(matte, hollow * 0.15);
    }
    // ...and a crushed roof its folds, sharper and closer as it worsens; the reflections show them
    float dent = _PSXDentOn > 0.5 ? 0.0 : saturate(roof * 1.5 - 0.45);   // (a bent body has its folds)
    if (dent > 0.0)
    {
        float upw = dot(bpos, _PSXDmgU.xyz);
        float ends = (zw.x + zw.y) / max(dot(zw, float4(1, 1, 1, 1)), 1e-3);
        float fine = saturate(roof * 1.5 - 0.5);
        float3 fq = float3(lerp(6.0, 1.6, ends), 3.0, lerp(1.6, 6.0, ends)) * lerp(0.8, 1.4, fine);
        float3 q = float3(across, upw, along) * fq + seed;
        float n0 = abs(DmgNoise(q) - 0.5);
        float3 g = float3(abs(DmgNoise(q + float3(0.15, 0, 0)) - 0.5), abs(DmgNoise(q + float3(0, 0.15, 0)) - 0.5),
                          abs(DmgNoise(q + float3(0, 0, 0.15)) - 0.5)) - n0;
        g *= fq;
        float3 gB = _PSXDmgR.xyz * g.x + _PSXDmgU.xyz * g.y + _PSXDmgF.xyz * g.z;
        float3 gW = mul((float3x3)unity_ObjectToWorld, gB / axisL);
        N = normalize(N - gW * (dent * 0.5));
        // (the crease's dark line: round 2 only, _PSXDmgLines; the fold itself is the normal above)
        albedo *= 1.0 - (1.0 - smoothstep(0.0, 0.05, n0)) * dent * 0.35 * (1.0 - glassM) * _PSXDmgLines;
        matte = max(matte, dent * 0.35);
    }
    // CRACKED GLASS: a web of pale lines across the windows of a struck roof
    float crack = saturate(roof * 3.0) * glassM * step(_PSXGlsOn, 0.5);
    if (crack > 0.0)
    {
        float w1 = DmgNoise(bpos * 9.0 + seed * 5.0), w2 = DmgNoise(bpos * 23.0 + seed * 7.0);
        float web = max(1.0 - smoothstep(0.0, 0.035, abs(w1 - 0.5)), (1.0 - smoothstep(0.0, 0.05, abs(w2 - 0.5))) * 0.6);
        albedo = lerp(albedo, float3(0.55, 0.57, 0.58), web * crack * 0.85);
        matte = max(matte, web * crack);
    }
    return alive;
}

#endif
