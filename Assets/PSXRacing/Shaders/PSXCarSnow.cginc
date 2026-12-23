// THE SNOW ON A CAR, AT THE SIZE OF SNOW (snowcar-1222; Scripts/CarSnow.cs, LAB row "carsnow"; _PSXCarSnow.x 1 = NEW,
// an unset global 0 = the look before it). The owner, PC136, a Charger on the Parkway in the snow: "Snow on car and
// snow sliding over car both look very bad. Need to be updated like rain was to smaller, more realistic."
//
// THE CAUSE (PSXCarDrops.cginc): the rain was brought down to real drops on 11-23 (CARDROPS 2), the snow was left as it
// was first drawn: "metres x CD_SCALE 0.45", so a flake was a flat white disc of 1.2 to 2.9 cm, 92 % opaque, one to a 5 cm
// cell, on every panel alike and never melting; and the snow that slides was a rain runner's column, 7 cm wide and
// 2 m long, a straight white line from the roof to the tail panel.
//
// NOW, from one drawn tile (Resources/CarSnow/CarSnowField.png, tools/car_snow_field.py: 64 cm, seamless):
//   FLAKES    1.6 - 9.5 mm, clumps, broken stars and needles, mostly translucent. Each lands and melts in its own
//             time (a threshold sweeps through its height), fewer on steep panels, on a hot bonnet, in the wind.
//   THE FILM  what has settled (_PSXCarSnowS.x, per car, CarSnow.State): grains first, then a broken film, then a soft
//             cover on what faces the sky. More in the shut lines, above the foot of a pane, in its low corners
//             and on the cowl under it (the shell's material mask read a hand further down or up the panel). The
//             engine's heat thins it from the middle of the bonnet; the wind takes the faces that meet it first.
//   THE WIND  a few flakes and faint wisps of powder streaming back in gusts, 1.5 - 4 cm long, bent; no lines.
//   A driven car's windscreen is wiped: the arcs stay clear, a little snow lies packed along their edge.
// Every field is a texture read with the pixel's own footprint: past about 4 mm a pixel it is the snow's mean cover,
// so a far car neither sparkles nor crawls and a near one shows grains.
#ifndef PSX_CAR_SNOW_INCLUDED
#define PSX_CAR_SNOW_INCLUDED

// _PSXCarSnow           GLOBAL   x 1 = NEW, 2 = and it takes the street lamps' colour; y snow landing now 0..1; z the settled level of a car nobody set; w 1 PC, 0 phones
#ifndef PSX_CARSNOW_DECL
#define PSX_CARSNOW_DECL
float4 _PSXCarSnow;
#endif
float4 _PSXCarSnowS;   // PER CAR  x settled level 0..1; y the engine's heat 0..1; z the bonnet's middle along the mesh (m); w 1 = set
float4 _PSXCarSnowG;   // PER CAR  the windscreen: x its width, + when the nose is the mesh's +z (m, 0 = none); y, z its foot's
                       //          height and place along the mesh (m); w 1 = its wipers run
sampler2D _PSXCarSnowTex;

#define CS_TILE     0.64     // metres a tile (at 0.40 the same few clumps showed five times over a boot lid)
#define CS_LIFE     11.0     // seconds a flake's round takes: it lands, lies, melts
#define CS_FAR_LO   1.1      // millimetres a pixel from which the grains start to give way to their mean...
#define CS_FAR_HI   4.2      // ...and are gone
#define CS_HEIGHT   0.0035   // the film's thickness, for its own light and shade (m)
#define CS_ALB_THIN float3(0.80, 0.84, 0.89)     // one flake or a wet film: some of what is under it shows its colour
#define CS_ALB_DEEP float3(0.90, 0.925, 0.955)   // fresh snow

// One population of flakes: `v` its height here, `fw` how much that changes to the next pixel (its edge is never
// sharper than a pixel: a flake that a moving camera slides across the pixel grid must not blink), `ph` where in its round this place is, `dens` 0..1 how many.
float CSFlakes(float v, float fw, float ph, float dens, float farK)
{
    float f = frac(ph);
    float g = smoothstep(0.0, 0.30, f) * (1.0 - smoothstep(0.50, 1.0, f)) * dens;
    float T = lerp(1.02, 0.28, g);
    float vv = v * (1.0 + farK * 1.5);
    float near = saturate((vv - T - 0.10) / max(0.15, fw) + 0.5) * (0.50 + 0.42 * v);
    return lerp(near, saturate(v * g * 1.3), farK);
}

// How much of the glass's arc the wipers keep clear here (0..1), and the packed line along its edge. `x` across the
// pane from its middle (m, + the car's right), `s` up the pane from its foot (m), `W` its width. The cockpit's own arcs.
float CSWiped(float x, float s, float W, out float edge)
{
    float inside = 0.0;
    edge = 0.0;
    float r1 = 0.42 * W;
    for (int k = 0; k < 2; k++)
    {
        float2 v = float2(x - (k == 0 ? -0.40 : 0.02) * W, s + 0.05);
        float r = length(v);
        float a = atan2(v.y, v.x);
        float d = min(min(r1 - r, r - 0.07), min(a - 0.07, 1.75 - a) * r);      // metres inside the arc
        inside = max(inside, smoothstep(-0.004, 0.012, d));
        edge = max(edge, saturate(1.0 + d / 0.05) * step(d, 0.0));
    }
    edge *= 1.0 - inside;
    return inside;
}

// THE SNOW AT THIS PIXEL. `a` its cover (opacity), `alb` its colour, `relief` its own light and shade (x the light).
// bpos / bn: the body's frame (m, mesh axes); Nw the panel's world normal; dbx.. the pixel's derivatives of bpos and of
// the sheet's uv; glass 0..1; ao the HD sheet's occlusion (1 without); downB gravity in the body's frame.
void PSXCarSnowAt(float3 bpos, float3 bn, float3 Nw, float3 dbx, float3 dby, float2 uvD, float2 uvDx, float2 uvDy,
                  float glass, float ao, float3 downB, float4 windV, float4 run, float3 lightDir, float sunK,
                  out float a, out float3 alb, out float relief)
{
    float fall = _PSXCarSnow.y;
    bool set = _PSXCarSnowS.w > 0.5;
    float L = set ? _PSXCarSnowS.x : _PSXCarSnow.z;
    float heat = set ? _PSXCarSnowS.y : 0.0;
    float wind = saturate(windV.w);
    bool full = _PSXCarSnow.w > 0.5;

    // THE PANEL: its largest axis picks the plane (CarDropsH's), the footprint from the pixel's own derivatives
    float3 ab = abs(bn);
    float topM = step(ab.x, ab.y) * step(ab.z, ab.y);
    float sideM = (1.0 - topM) * step(ab.z, ab.x);
    float endM = 1.0 - topM - sideM;
    float2 q = bpos.xz * topM + bpos.zy * sideM + bpos.xy * endM;
    float2 qx = dbx.xz * topM + dbx.zy * sideM + dbx.xy * endM;
    float2 qy = dby.xz * topM + dby.zy * sideM + dby.xy * endM;
    float lx = length(qx), ly = length(qy);
    float fp = max(min(lx, ly), max(lx, ly) * 0.25) * 1000.0;                 // mm a pixel, as the filter reads it
    float farK = smoothstep(CS_FAR_LO, CS_FAR_HI, fp);

    float4 f0 = tex2Dgrad(_PSXCarSnowTex, q / CS_TILE, qx / CS_TILE, qy / CS_TILE);
    float3 fwd = abs(ddx(f0.rgb)) + abs(ddy(f0.rgb));
    // the same tile turned and 4.7 times as large: what makes one patch of a roof unlike the next
    float2 q1 = float2(q.x * 0.8 - q.y * 0.6, q.x * 0.6 + q.y * 0.8) / (CS_TILE * 4.7) + 0.37;
    float4 f1 = tex2Dlod(_PSXCarSnowTex, float4(q1, 0.0, 3.0));

    // WHERE IT HOLDS: what faces the sky; glass is smoother, and warm on a driven car
    float hold = smoothstep(0.28, 0.88, Nw.y);
    hold *= lerp(1.0, set ? 0.55 : 0.85, glass);
    // the wind: the faces that meet it first, the lee last
    float meets = saturate(dot(bn, -windV.xyz)), lee = saturate(dot(bn, windV.xyz));
    float blown = wind * saturate(0.35 + 1.6 * meets - 0.5 * lee);
    // the engine: warmest over the middle of the bonnet
    float3 hd = float3(bpos.x / 0.62, 0.0, (bpos.z - _PSXCarSnowS.z) / 0.62);
    float hot = heat * exp(-dot(hd, hd)) * topM * (1.0 - glass);

    // THE DRIFT: against the foot of a pane and in its low corners, and on the panel that a pane stands on
    float drift = 0.0;
    if (full && Nw.y > 0.05)
    {
        float3 dn = downB - bn * dot(downB, bn);
        float sl = length(dn);
        dn /= max(sl, 1e-3);
        float3 lat = cross(bn, dn);
        lat *= dot(lat, float3(bpos.x, 0.0, 0.0)) < 0.0 ? -1.0 : 1.0;
        // how deep the drift lies here: 2 to 14 cm along the pane, its edge broken grain by grain
        float rag = 0.015 + 0.110 * f1.a + 0.035 * (1.0 - f0.b);
        float3 D1 = glass > 0.5 ? dn * rag : dn * (-0.8 * rag);
        float3 D2 = lat * (0.9 * rag), D3 = dn * (2.0 * rag + 0.06);
        float xx = dot(dbx, dbx), yy = dot(dby, dby), xy = dot(dbx, dby);
        float dt = max(xx * yy - xy * xy, 1e-16);
        float2 r1 = float2(dot(D1, dbx), dot(D1, dby)), r2 = float2(dot(D2, dbx), dot(D2, dby)), r3 = float2(dot(D3, dbx), dot(D3, dby));
        float2 s1 = float2(r1.x * yy - r1.y * xy, r1.y * xx - r1.x * xy) / dt;
        float2 s2 = float2(r2.x * yy - r2.y * xy, r2.y * xx - r2.x * xy) / dt;
        float2 s3 = float2(r3.x * yy - r3.y * xy, r3.y * xx - r3.x * xy) / dt;
        float2 u1 = uvD + clamp(uvDx * s1.x + uvDy * s1.y, -0.2, 0.2), u2 = uvD + clamp(uvDx * s2.x + uvDy * s2.y, -0.2, 0.2);
        float2 u3 = uvD + clamp(uvDx * s3.x + uvDy * s3.y, -0.2, 0.2);
        float g1, g2 = 1.0, g3 = 1.0;
        if (_CarMatMaskOn > 0.5)
        {
            g1 = tex2Dlod(_CarMatMask, float4(u1, 0.0, 0.5)).r;
            if (glass > 0.5) { g2 = tex2Dlod(_CarMatMask, float4(u2, 0.0, 0.5)).r; g3 = tex2Dlod(_CarMatMask, float4(u3, 0.0, 0.5)).r; }
        }
        else
        {
            g1 = CSGlassTap(u1);
            if (glass > 0.5) { g2 = CSGlassTap(u2); g3 = CSGlassTap(u3); }
        }
        // on the pane: its foot, and its sides only where they come down to the foot; off it: the panel it stands on
        drift = glass > 0.5 ? max(saturate(glass - g1), saturate(glass - g2) * saturate(glass - g3)) : saturate(g1 - glass) * 0.9 * step(0.3, Nw.y);
        drift *= saturate(sl * 8.0) * smoothstep(0.05, 0.45, Nw.y);
    }
    // the shut lines and seams (the HD sheet's occlusion)
    float seam = saturate((1.0 - ao) * 2.2) * smoothstep(0.1, 0.5, Nw.y);

    // THE WIPED ARCS of a driven car's windscreen
    float wiped = 0.0, pack = 0.0;
    if (_PSXCarSnowG.w * abs(_PSXCarSnowG.x) > 0.01 && glass > 0.3)
    {
        float sgn = _PSXCarSnowG.x < 0.0 ? -1.0 : 1.0;
        if (bn.z * sgn > 0.12)
        {
            float2 up = float2((_PSXCarSnowG.z - bpos.z) * sgn, bpos.y - _PSXCarSnowG.y);
            float sUp = length(up) * (up.x < 0.0 ? -1.0 : 1.0);
            wiped = CSWiped(bpos.x * sgn, sUp, abs(_PSXCarSnowG.x), pack) * _PSXCarSnowG.w;
            pack *= _PSXCarSnowG.w;
        }
    }

    // THE FILM
    float d = L * hold * (1.0 - 0.80 * blown) * (0.62 + 0.72 * f1.a + 0.20 * f1.b);
    d += drift * (0.10 * fall + 0.95 * L) * (1.0 - 0.45 * wind);
    d += seam * (0.15 * fall + 0.8 * L) * (1.0 - 0.5 * blown);
    d += pack * (0.12 * fall + 0.5 * L);
    d *= (1.0 - 0.85 * hot) * (1.0 - 0.95 * wiped);
    float w = lerp(max(0.17, fwd.b), 1.0, farK);
    float c = saturate((d - f0.b) / w + 0.5) * saturate(d * 14.0);
    float thick = lerp(saturate((d - f0.b) * 1.5), saturate(d * 0.75), farK);
    float film = c * lerp(0.46, 0.97, thick);

    // THE FLAKES that have just landed
    float dens = fall * lerp(0.14, 1.0, smoothstep(0.05, 0.75, Nw.y)) * (1.0 - 0.65 * hot) * (1.0 - 0.60 * wind) * (1.0 - 0.75 * wiped);
    float ph = _Time.y / CS_LIFE + f1.a * 2.1 + f1.b * 0.6;
    float fl = max(CSFlakes(f0.r, fwd.r, ph, dens, farK), CSFlakes(f0.g, fwd.g, ph + 0.47, dens, farK));

    // THE WIND over the panel
    float st = 0.0, powder = 0.0;
    float2 ad = windV.xz * topM + windV.zy * sideM + windV.xy * endM;
    float al = length(ad);
    if (wind * al > 0.02)
    {
        float2 e = ad / al, s = float2(e.y, -e.x);
        float along = dot(q, e), ac = dot(q, s);
        // (a streak is 1.5 - 4 cm long and moves about its own length between two frames: faster, or shorter, and the
        // eye sees specks blinking, not snow sliding)
        // the air's own path over the panel: flakes follow it, so their streaks bend
        float bend = 0.008 * sin(along * 7.0 + f1.a * 4.0) + 0.0012 * sin(along * 41.0 + ac * 23.0);
        float2 sc = 1.0 / (CS_TILE * float2(4.6, 0.90));
        float blow = run.x + run.z * (_Time.y - run.y);
        // (sheared, so the tile's repeats never stand in line across a pane)
        float2 us = float2(along * sc.x - frac(blow * 0.27), (ac + bend + along * 0.21) * sc.y);
        // (one plain read at the footprint across the streaks: they are smeared along the wind anyway)
        float4 f2 = tex2Dlod(_PSXCarSnowTex, float4(us, 0.0, max(log2(max(fp, 0.01) / 0.56), 0.0)));
        float gust = smoothstep(0.34, 0.80, f2.a * 0.65 + f1.b * 0.20 + f1.a * 0.15);
        float sd = wind * gust * saturate(al * 1.5) * (0.35 * fall + 0.65 * saturate(L * 2.0));
        float T = lerp(1.02, 0.22, sd);
        st = lerp(smoothstep(T, T + 0.30, f2.r) * 0.68, saturate(f2.r * sd * 1.2), farK);
        powder = sd * (1.0 - smoothstep(0.10, 0.80, f2.b)) * (0.05 + 0.24 * L);
        // over the top, less on the flanks and on glass (there it reads as streaks)
        float over = lerp(0.35, 1.0, smoothstep(0.1, 0.6, Nw.y)) * lerp(1.0, 0.45, glass);
        st *= over; powder *= over;
        float keep = 1.0 - 0.8 * wiped;
        st *= keep; powder *= keep;
    }

    a = 1.0 - (1.0 - film) * (1.0 - fl) * (1.0 - st) * (1.0 - powder);
    alb = lerp(CS_ALB_THIN, CS_ALB_DEEP, thick);

    // ITS OWN LIGHT AND SHADE: the film's slope, from its height across the pixel (gone where the grains are)
    relief = 1.0;
    if (full)
    {
        float h = film * (0.6 + 0.4 * f0.b) + fl * 0.35;
        float2 gh = float2(ddx(h), ddy(h));
        float jd = qx.x * qy.y - qx.y * qy.x;
        jd = jd >= 0.0 ? max(jd, 1e-12) : min(jd, -1e-12);
        float2 g = float2(gh.x * qy.y - gh.y * qx.y, gh.y * qx.x - gh.x * qy.x) / jd * CS_HEIGHT;
        g *= (1.0 - farK) / max(length(g), 1.0);
        float3 gb = float3(g.x, 0.0, g.y) * topM + float3(0.0, g.y, g.x) * sideM + float3(g.x, g.y, 0.0) * endM;
        float3 gw = mul((float3x3)unity_ObjectToWorld, gb);
        float3 nS = normalize(Nw - gw);
        float3 key = normalize(lightDir * sunK + float3(0.0, 1.0, 0.0));
        relief = clamp(1.0 + 0.60 * (dot(nS, key) - dot(Nw, key)), 0.72, 1.16);
    }
}
#endif
