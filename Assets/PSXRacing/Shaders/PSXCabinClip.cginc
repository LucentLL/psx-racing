#ifndef PSX_CABIN_CLIP_INCLUDED
#define PSX_CABIN_CLIP_INCLUDED

// THE PLAYER'S OWN SHELL, CUT AT ITS WINDSCREEN (CabinClip.cs, 2026-10-16).
// While a camera sits inside the player's car (the cockpit, and the mirror
// looking back from it) the shell is drawn only AHEAD of the windscreen's
// base: the bonnet and the wings show through the cabin's glass, as a
// driver sees them, and nothing of the body lands inside the cabin.
//
// _PSXCabinOwn is per RENDERER (a property block on the player's shell
// only), so a rival alongside is never cut, however close it rubs.
// _PSXCabinOn is the global gate, open only for the camera inside.
// _PSXCabinW2L takes a world point into the car's frame; _PSXCabinBox is
// (cut z, half width, top, tail z) in that frame. The cockpit's box is
// its own room (2026-10-19), so the door mirrors and the panels beside
// it show through its glass; _PSXCabinKeep* are two boxes (each door
// mirror, padded) never cut, empty (min > max) when unused.
#ifndef PSX_BLOCK_CABINOWN   // (in the material block of a shader that has one: tools/srpbatch.py)
float _PSXCabinOwn;
#endif
float _PSXCabinOn;
float4x4 _PSXCabinW2L;
float4 _PSXCabinBox;
float4 _PSXCabinKeepMin0, _PSXCabinKeepMax0, _PSXCabinKeepMin1, _PSXCabinKeepMax1;

inline void PSXCabinClip(float3 wpos)
{
    if (_PSXCabinOn * _PSXCabinOwn > 0.5)
    {
        float3 p = mul(_PSXCabinW2L, float4(wpos, 1.0)).xyz;
        if (p.z < _PSXCabinBox.x && p.z > _PSXCabinBox.w && abs(p.x) < _PSXCabinBox.y && p.y < _PSXCabinBox.z)
        {
            bool keep = all(p >= _PSXCabinKeepMin0.xyz) && all(p <= _PSXCabinKeepMax0.xyz);
            keep = keep || (all(p >= _PSXCabinKeepMin1.xyz) && all(p <= _PSXCabinKeepMax1.xyz));
            if (!keep) discard;
        }
    }
}

// THE SHELL'S OWN MIRROR GLASS, NOT DRAWN UNDER A LIVE PICTURE (12-22, DoorMirrorRig.OwnGlass). The picture stands 2 mm
// off the shell's glass; ten kilometres from the map's middle a world position rounds to a millimetre: a precaution (at
// 12 km no glass was measured showing through, 12-23). Asked in the MESH's own frame, before dents (`op`: exact wherever the car is): inside the picture's outline, from
// just under the picture to just under the glass, there is no skin. _PSXMirGlass: the outline of each mirror, its
// picture's height off the frame in metres, -1 outside; _PSXMirA / U / N: a point to across, up (-1..1) and height;
// _PSXMirBand: how many mirrors (0 = off), and the band's two heights under the table's triangles.
float4 _PSXMirBand;
float4 _PSXMirA[2], _PSXMirU[2], _PSXMirN[2];
#if !defined(HLSL_SUPPORT_INCLUDED) && !defined(sampler2D_float)
#define sampler2D_float sampler2D   // (PSX/SpeedBlur's car mask is a URP pass and does not know the word: it did not compile, 12-23)
#endif
sampler2D_float _PSXMirGlass;

inline void PSXMirrorGlassClip(float3 op)
{
    if (_PSXCabinOn * _PSXCabinOwn * _PSXMirBand.x > 0.5)
    {
        float4 p = float4(op, 1.0);
        [unroll] for (int k = 0; k < 2; k++)
        {
            float3 q = float3(dot(p, _PSXMirA[k]), dot(p, _PSXMirU[k]), dot(p, _PSXMirN[k]));
            if (abs(q.x) < 1.0 && abs(q.y) < 1.0 && abs(q.z) < 0.05)
            {
                float h = tex2Dlod(_PSXMirGlass, float4((q.x * 0.5 + 0.5 + k) * 0.5, q.y * 0.5 + 0.5, 0.0, 0.0)).r;
                if (q.z > h + _PSXMirBand.y && q.z < h + _PSXMirBand.z) discard;
            }
        }
    }
}

#endif
