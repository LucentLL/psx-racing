// THE ROLLING RIM (RimBlur.cs; the owner 12-22: "the wheels/tires don't seem to rotate at the accurate speeds, matching
// their cars"). Between two frames at 30 mph a five-spoke wheel turns most of the way to its next spoke, and the eye
// sees it slow down, stand still and run backwards. A rolling rim is drawn as its own face averaged over the turn: the
// three lines RimBlur baked for it (colour x cover | material classes | shade, roughness, tilt), read by the radius.
//   _PSXRim   x the rim's first line, y how far blurred 0..1, z 1 / the drawn radius (1 / m), w 0 sharp,
//             1 a closed painted face (the picture goes on the face itself), 2 an open rim (its spokes give way to
//             the disc), 3 the disc in front of an open rim (alpha blended: what stands behind shows between spokes)
//   _PSXRimO  x where the openings end (share of the drawn radius)
#ifndef PSX_RIMBLUR_INCLUDED
#define PSX_RIMBLUR_INCLUDED

sampler2D _PSXRimTex;
float4 _PSXRimTex_TexelSize;
float4 _PSXRim, _PSXRimO;

#define RIM_EDGE   0.93    // the picture fades into the tyre from here to the drawn radius
#define RIM_PULL_M 0.006   // the disc's depth is pulled this far toward the lens...
#define RIM_PULL_K 0.0015  // ...plus this share of the distance: never fighting the rim behind it

struct PSXRimPix
{
    float t, cover, shade, ru;
    float3 col; float4 cls; float4 srf;
    float3 nrm;     // object space
};

float4 PSXRimLine(float u, float k)
{
    return tex2Dlod(_PSXRimTex, float4(u, (_PSXRim.x + k + 0.5) * _PSXRimTex_TexelSize.y, 0.0, 0.0));
}

// The rim's picture at an object-space point (metres); false where there is none.
bool PSXRimAt(float3 bpos, float3 bnrm, out PSXRimPix p)
{
    p = (PSXRimPix)0;
    p.shade = 1.0;
    if (_PSXRim.w < 0.5) return false;
    p.ru = length(bpos.yz) * _PSXRim.z;
    if (p.ru >= 1.0 || bnrm.x < -0.3) return false;
    // the barrel behind an open rim's spokes (it faces the axle) is round already: it stays as it is. Cut by the radius
    // its flats went and its corners stayed: a ragged line behind the disc (seen on the first pictures).
    if (_PSXRim.w > 1.5 && _PSXRim.w < 2.5 && dot(bnrm.yz, bpos.yz) < -0.5 * length(bpos.yz)) return false;
    p.t = _PSXRim.y * (1.0 - smoothstep(RIM_EDGE, 1.0, p.ru));
    float4 a = PSXRimLine(p.ru, 0.0);
    float k = 1.0 / max(a.a, 0.004);
    p.cover = saturate(a.a);
    p.col = a.rgb * k;
    p.cls = saturate(PSXRimLine(p.ru, 1.0) * k);
    p.srf = PSXRimLine(p.ru, 2.0) * k;
    float2 out2 = bpos.yz / max(length(bpos.yz), 1e-4);
    p.nrm = normalize(float3(max(p.srf.w * 2.0 - 1.0, 0.05), out2 * (p.srf.z * 2.0 - 1.0)));
    return true;
}
#endif
