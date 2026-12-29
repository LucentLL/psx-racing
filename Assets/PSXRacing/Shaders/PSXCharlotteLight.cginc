// THE NIGHT AIR OVER CHARLOTTE (look by Codex, Charlotte_PC146_Uptown_R4; the switch ours, uptown4 12-29). LAB "UPTOWN LOOK"
// (CharlotteAir.cs) sets x = night, y = dusk, z = sun band; x and y fade together with the eye's distance from Uptown (whole to 6 km,
// nothing past 9 km), so every use must be a blend by them, never a threshold. ONLY COMPILED IN under a keyword: PSX_CLT_NIGHT (sky,
// halos, the grade), PSX_CLT_AIR (PSX/Lit) or the Uptown walls' own. By day, in fog, outside Charlotte and with the row off no
// keyword is set and not a line of this runs (12-25: a look behind a number still cost 3 ms with the number at 0).
#ifndef PSX_CHARLOTTE_LIGHT_INCLUDED
#define PSX_CHARLOTTE_LIGHT_INCLUDED
float4 _PSXCharlotteAir;
float CltLightWeight() { return _PSXCharlotteAir.x + _PSXCharlotteAir.y; }

// Linear emission for tungsten and old phosphor office tubes. Keep a
// chromatic core under exposure. Never mix the blue sky into the emitter.
#define CLT_TUNGSTEN float3(1.00,0.525,0.088)
#define CLT_PHOSPHOR float3(0.840,0.895,0.348)

// The background and both water passes use the same altitude and solar bearing.
// The road lookup keeps its own horizon occlusion, LOD and reflected direction.
float3 CltAirColour(float3 col, float3 dir, float2 sunXZ)
{
    float y = dir.y;
    float alt = max(y,0.0);
    float dusk = _PSXCharlotteAir.y / max(CltLightWeight(), 0.0001);   // (which hour it is, however thin the air has got)
    float3 deep = lerp(float3(0.0011,0.0020,0.006), float3(0.002,0.016,0.050), dusk);
    float3 low = lerp(float3(0.011,0.018,0.042), float3(0.026,0.095,0.159), dusk);
    float3 air = lerp(deep,low,exp2(-alt*lerp(9.2,4.1,dusk)));
    float2 az = sunXZ;
    float towardSun = saturate(dot(dir.xz,az)*rsqrt(max(0.001,dot(az,az))));
    float glow = exp2(-abs(alt-0.029)*54.0)*pow(towardSun,5.0);
    air += float3(0.51,0.155,0.047) * (glow*dusk*_PSXCharlotteAir.z);
    float luma = dot(max(col,0.0), float3(0.2126,0.7152,0.0722));
    float density = luma/(luma+lerp(0.012,0.068,dusk));
    float3 weatherCol = air*(0.64+0.82*density);
    // Retain thin, bright stars. Keep the lower half dark behind the skyline.
    float source = lerp(0.017,0.088,dusk)+0.75*smoothstep(0.28,0.85,luma);
    col = (weatherCol + max(0.0,col)*source) * lerp(0.26,1.0,smoothstep(-0.16,0.0,y));
    // The glow of Uptown has a bearing, and it gets narrower as the
    // driver pulls away. The same low band appears in wet asphalt.
    float2 toCity=float2(-2310.77,4727.54)-_WorldSpaceCameraPos.xz;
    float rangeM=max(20.0,length(toCity));
    float toward=dot(dir.xz,toCity/rangeM);
    float radial=saturate(1.0-0.00036*rangeM);
    float width=0.17+0.83*radial;
    float dome=exp2(-max(0.0,1.0-toward)*3.6/width);
    float layer=exp2(-abs(y-0.036)*16.0)*lerp(0.22,1.0,dome);
    float3 veil=float3(0.014,0.017,0.036)*layer;
    col=lerp(col,col*float3(0.45,0.56,0.72)+veil,1.0-dusk);
    return col;
}

// Keep the two lamp families already placed on the street plan. Slightly
// broaden sodium's spectrum and give mercury a cooler glass. The multipliers
// are tuned in linear space for nearly constant photopic luminance.
float3 CltLampSpectrum(float3 rgb, float street)
{
    float mercury = step(rgb.r * 1.06, rgb.g);
    float bulb = step(rgb.g * 0.8, rgb.r) * step(rgb.r * 0.54, rgb.g) * step(rgb.g * 0.18, rgb.b);
    float3 shift = lerp(float3(0.922,1.010,1.555),float3(0.760,1.037,1.365),mercury);
    return rgb * lerp(1.0,shift,CltLightWeight()*street*bulb);
}
#endif
