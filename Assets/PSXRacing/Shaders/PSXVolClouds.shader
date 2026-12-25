// THE VOLUMETRIC CLOUDS' DOME MAP (PSXVolClouds.cginc; VolumetricClouds.cs
// drives it, one Blit pair a frame from DynamicSky's driver).
//
//   pass 0 MARCH   - into the compact target (map / 4 each way): each texel
//                    marches the one map texel of its 4 x 4 block whose turn
//                    it is this frame (_PSXVolPhase.xy). With _PSXVolPhase.z
//                    = 1 it marches every texel of a full-size target instead
//                    (a tool's still frame).
//   pass 1 RESOLVE - the full map: every texel is last frame's, reprojected
//                    by how the clouds moved against the eye (_PSXVolMove);
//                    the texels marched this frame blend in their fresh value
//                    (_PSXVolPhase.w of it). _PSXVolMove.w = 1 fills the whole
//                    map from the compact march instead (a reset: blurry for
//                    the 16 frames it takes the march to sharpen it).
//   pass 2 RANGE   - CLOUDS THAT STAND only (PSXVolClouds.cginc VOL_CALM): once a turn of sixteen frames, how far the
//                    cloud in each direction is, on a small map; the resolve then carries the history over the way of a
//                    whole turn at once, and the frames between copy it as it stands.
Shader "Hidden/PSX/VolClouds"
{
    Properties
    {
        _MainTex ("History", 2D) = "black" {}
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.5
            #include "UnityCG.cginc"
            #define PSX_VOLCLOUDS_MARCH
            #include "PSXAtmosphere.cginc"

            float4 _PSXVolPhase;   // xy this frame's texel in each 4x4 block, z 1 = march every texel, w blend
            float4 _PSXVolSize;    // xy the full map's size

            float4 frag (v2f_img i) : SV_Target
            {
                float2 uv;
                float2 px;
                if (_PSXVolPhase.z > 0.5)
                {
                    uv = i.uv;
                    px = floor(i.uv * _PSXVolSize.xy);
                }
                else
                {
                    float2 block = floor(i.uv * (_PSXVolSize.xy * 0.25));
                    px = block * 4.0 + _PSXVolPhase.xy;
                    uv = (px + 0.5) / _PSXVolSize.xy;
                }
                // A new start offset each frame: the march's slices become
                // grain, and the grain averages away (white noise - the
                // interleaved gradient's diagonals showed through the 4 x 4
                // stride as hatching on the cloud edges).
                #ifdef VOL_CALM
                // (a texel's starts over its turns: 0.618 of a step on each time, from a place of its own)
                [branch] if (_PSXVolCalm.x > 0.5)
                {
                    float start = _PSXVolSteps.w > 0.5 ? frac(AtmoHash(px) + _PSXVolWind.w * 0.61803399) : 0.5;
                    [branch] if (_PSXVolLook.x > 0.0) return VolMarchSoft(VolDir(uv), start);
                    return VolMarchCalm(VolDir(uv), start);
                }
                #endif
                float jitter = _PSXVolSteps.w > 0.5 ? AtmoHash(px + _PSXVolWind.w * float2(17.13, 7.71)) : 0.5;
                return VolMarch(VolDir(uv), jitter);
            }
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.5
            #include "UnityCG.cginc"
            #include "PSXAtmosphere.cginc"

            sampler2D _MainTex;
            sampler2D _PSXVolFresh;
            float4 _PSXVolPhase;
            float4 _PSXVolSize;
            float4 _PSXVolMove;    // xyz how far the clouds moved AGAINST the eye since last frame (m), w 1 = reset

            // The history between its texels (Catmull-Rom): carried on by the plain bilinear fetch it blurred at speed and
            // came sharp again at rest.
            float4 HistSharp(float2 uv)
            {
                float2 p = uv * _PSXVolSize.xy, c = floor(p - 0.5) + 0.5, f = p - c;
                float2 w0 = f * (-0.5 + f * (1.0 - 0.5 * f)), w1 = 1.0 + f * f * (-2.5 + 1.5 * f), w2 = f * (0.5 + f * (2.0 - 1.5 * f)), w3 = f * f * (-0.5 + 0.5 * f);
                float2 w12 = w1 + w2, t0 = (c - 1.0) * _PSXVolSize.zw, t12 = (c + w2 / w12) * _PSXVolSize.zw, t3 = (c + 2.0) * _PSXVolSize.zw;
                #define H(x, y) tex2Dlod(_MainTex, float4(x, y, 0, 0))
                float4 s = H(t12.x, t12.y) * (w12.x * w12.y) + H(t0.x, t12.y) * (w0.x * w12.y) + H(t3.x, t12.y) * (w3.x * w12.y)
                         + H(t12.x, t0.y) * (w12.x * w0.y) + H(t12.x, t3.y) * (w12.x * w3.y);
                float4 m = s / (w12.x * w12.y + (w0.x + w3.x) * w12.y + w12.x * (w0.y + w3.y));
                return float4(max(m.rgb, 0.0), saturate(m.a));
            }

            float4 frag (v2f_img i) : SV_Target
            {
                float2 px = floor(i.uv * _PSXVolSize.xy);
                float2 cuv = (floor(px * 0.25) + 0.5) / (_PSXVolSize.xy * 0.25);
                if (_PSXVolMove.w > 0.5) return tex2Dlod(_PSXVolFresh, float4(i.uv, 0, 0));
                #ifdef VOL_CALM
                [branch] if (_PSXVolCalm.x > 0.5)
                {
                    float2 at = px - floor(px * 0.25) * 4.0;
                    float4 h;
                    [branch] if (dot(_PSXVolMove.xyz, _PSXVolMove.xyz) > 1e-8)
                    {
                        float3 d = VolDir(i.uv);
                        h = HistSharp(VolUV(normalize(d * VolSeenRange(d) + _PSXVolMove.xyz)));
                    }
                    else h = tex2Dlod(_MainTex, float4(i.uv, 0, 0));
                    return abs(at.x - _PSXVolPhase.x) < 0.5 && abs(at.y - _PSXVolPhase.y) < 0.5
                         ? lerp(h, tex2Dlod(_PSXVolFresh, float4(cuv, 0, 0)), _PSXVolPhase.w) : h;
                }
                #endif
                float3 dir = VolDir(i.uv);
                // Where this texel's cloud was a frame ago, seen from where
                // the eye was then.
                float3 was = normalize(dir * VolCloudRange(dir) + _PSXVolMove.xyz);
                float4 hist = tex2Dlod(_MainTex, float4(VolUV(was), 0, 0));
                float2 sub = px - floor(px * 0.25) * 4.0;
                if (abs(sub.x - _PSXVolPhase.x) < 0.5 && abs(sub.y - _PSXVolPhase.y) < 0.5)
                    return lerp(hist, tex2Dlod(_PSXVolFresh, float4(cuv, 0, 0)), _PSXVolPhase.w);
                return hist;
            }
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.5
            #include "UnityCG.cginc"
            #define PSX_VOLCLOUDS_MARCH
            #include "PSXAtmosphere.cginc"
            float4 frag (v2f_img i) : SV_Target
            {
                #ifdef VOL_CALM
                return float4(VolMarchRange(VolDir(i.uv)), 0, 1);
                #else
                return 0;
                #endif
            }
            ENDCG
        }
    }
}
