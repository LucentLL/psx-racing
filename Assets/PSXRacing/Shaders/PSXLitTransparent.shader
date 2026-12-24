// PSX/Lit, alpha-blended. The one surface in this game that has to be SEEN
// THROUGH: shop windows.
//
// A sibling rather than a keyword variant of PSX/Lit, for the reason every
// other shader in this folder is one: PSX/Lit is Blend-off with ZWrite on and
// a clip(), and blending is a per-PASS state that cannot be branched at
// runtime. The vertex snap, the affine premultiply, the guarded per-vertex
// lambert and the manual fog are therefore copied here byte for byte — which
// is the house style in this folder (PSX/Decal keeps its own copy of the snap
// and the fog), not new debt.
//
// Three differences from PSX/Lit and no others (plus the two night-pass
// features it leaves out, below):
//   * Blend SrcAlpha OneMinusSrcAlpha, ZWrite Off, Queue Transparent.
//   * no clip() — a blended pass has nothing to cut out, and _Cutoff at 0
//     would cut nothing anyway. The property stays declared so the material
//     factory's unconditional SetFloat("_Cutoff", ...) is not a warning.
//   * Cull Back is KEPT. The pack's panes are single quads; double-siding
//     them doubles the tint wherever the far pane shows through the near one.
//
// THE NIGHT PASS (2026-09-21, see PSX/Lit's header) made the copy partial on
// purpose. The street lamps come across - a shop window under a sodium lamp
// takes the lamp like the wall beside it (PSXLamps.cginc, added to the light
// exactly as the headlights are). The wet road and the lit windows do NOT:
// wetness takes only faces that look UP, and a pane is vertical, so the wet
// model would multiply to zero on every pixel this shader draws; and the lit
// windows are painted on the OPAQUE city facades from their masks, not on the
// models' glass. Neither _Wet nor _NightMask is declared here, so the builders'
// "HasProperty" checks leave this shader's materials alone, and nothing here
// reads the sky, so PSXSkyReflect.cginc is not included either.
//
// The opacity knob is _Color.a and needs no new property: PSX/Lit already
// multiplies _Color into the sample and already returns tex.a, so the alpha
// was there all along with nothing reading it.
//
// Fog is applied BEFORE the alpha, deliberately — fogged glass has to become
// fog colour like every other surface, or a distant window reads as a hole
// punched through the haze.
Shader "PSX/LitTransparent"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        [HideInInspector] _MainTexRaw ("16-bit texel decode (set at runtime by PSXTexDecode.cs)", Float) = 0
        _Color ("Tint", Color) = (1,1,1,1)
        _Cutoff ("Alpha Cutoff", Range(0,1)) = 0
        _Emission ("Emission", Range(0,1)) = 0
        _Affine ("Affine Warping", Range(0,1)) = 0
    }
    // ==== THE MATERIAL'S OWN BUFFER (SRP batcher; tools/srpbatch.py checks and writes it) ====
    // Every number of the Properties list the code reads, here and nowhere else, one block for every pass: then
    // Unity keeps it on the GPU and a draw with another material costs next to nothing. A new property goes HERE,
    // never beside the code that reads it (py tools/srpbatch.py finds a stray one; --fix moves it). No #if round it.
    CGINCLUDE
    #define PSX_BLOCK_MAINTEXRAW 1   // PSXTexDecode.cginc declares it for a shader with no block
    CBUFFER_START(UnityPerMaterial)
        float4 _MainTex_ST;
        fixed4 _Color;
        float _Cutoff;
        float _Emission;
        float _Affine;
        float _MainTexRaw;
    CBUFFER_END
    ENDCG
    // ==== END OF THE MATERIAL'S OWN BUFFER ====
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Back
            ZWrite Off
            // Colour blends by the pane's alpha; the framebuffer's ALPHA is
            // kept as it was (Zero One): it is the emitter mask the opaque
            // pass under the glass wrote (PSXTone.cginc), and a pane is no
            // light source. (Blended like the colour, a shop window wrote
            // a*a + dst*(1-a) into it.)
            Blend SrcAlpha OneMinusSrcAlpha, Zero One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            // Colour texels of the 16-bit set arrive undecoded: PSXMainTex decodes them.
            #include "PSXTexDecode.cginc"
            // The per-pixel lights: the cars' headlights - a shop window at
            // night takes the beam like the wall beside it - and the street
            // lamps and tail lamps. Each declares its own table; both guarded.
            #include "PSXHeadlights.cginc"
            #include "PSXLamps.cginc"
            // The hour's exposure and the one tone curve (PSXTone.cginc).
            #include "PSXTone.cginc"

            sampler2D _MainTex;

            float4 _PSXLightDir;    // xyz = direction TO light (world)
            fixed4 _PSXLightColor;
            fixed4 _PSXAmbient;
            // The ambient for faces that look UP: the hour's own sky colour
            // at the ambient's brightness (PSXGlobals.skyAmbient). Equal to
            // _PSXAmbient in any scene that never applied an hour.
            fixed4 _PSXSkyAmbient;
            fixed4 _PSXFogColor;
            float _PSXFogNear;
            float _PSXFogFar;
            // Bends the band so it closes late instead of evenly;
            // see PSXGlobals.fogCurve. Floored at 1 in the maths
            // below, so an unset global (0) is the old straight ramp.
            float _PSXFogCurve;
            float _PSXSnap;         // 1 = vertex snapping on
            // For PSXFogTowardSun only: glass takes the haze the walls take.
            #include "PSXSunShadow.cginc"
            // The horizon ring, turned with the sky (see PSXFogRing.cginc).
            float _PSXSkyRotation;
            #include "PSXFogRing.cginc"
            #define PSX_FARHAZE_FOG
            #include "PSXFarHaze.cginc"   // no fog brighter than the sky behind it

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 uvw : TEXCOORD0;
                // A TEXCOORD, not COLOR0: with the colour pass's tone on the
                // light is handed on unclamped (noon is 1.9), and a colour
                // interpolator may be clamped to 0..1 by the hardware.
                half3 light : TEXCOORD4;
                fixed fog : TEXCOORD1;
                float3 wpos : TEXCOORD2;
                float3 wnrm : TEXCOORD3;
            };

            v2f vert (appdata v)
            {
                v2f o;
                float4 clipPos = UnityObjectToClipPos(v.vertex);

                if (_PSXSnap > 0.5 && clipPos.w > 0.0)
                {
                    float2 grid = _ScreenParams.xy * 0.5;
                    float2 ndc = clipPos.xy / clipPos.w;
                    ndc = floor(ndc * grid + 0.5) / grid;
                    clipPos.xy = ndc * clipPos.w;
                }
                o.pos = clipPos;
                float k = lerp(1.0, max(clipPos.w, 1e-4), _Affine);
                o.uvw = float3(TRANSFORM_TEX(v.uv, _MainTex) * k, k);

                float3 rawN = UnityObjectToWorldNormal(v.normal);
                float nl2 = dot(rawN, rawN);
                float3 n = nl2 > 1e-8 ? rawN * rsqrt(nl2) : float3(0, 1, 0);
                float ndl = saturate(dot(n, normalize(_PSXLightDir.xyz)));
                // Hemispheric: the sky's colour from above, the plain ambient
                // from the side and below. A cheap per-vertex lerp, and the
                // one thing that makes a roof under a blue sky read as being
                // under a blue sky.
                fixed3 amb = lerp(_PSXAmbient.rgb, _PSXSkyAmbient.rgb, saturate(n.y));
                fixed3 lighting = amb + _PSXLightColor.rgb * ndl;
                // The old clamp, unless the one curve is on: then the light
                // goes on whole and the curve rolls the radiance off.
                o.light = _PSXToneOn > 0.5 ? lighting : saturate(lighting);
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.wnrm = n;

                float dist = length(mul(UNITY_MATRIX_MV, v.vertex).xyz);
                float fogT = saturate((dist - _PSXFogNear) / max(_PSXFogFar - _PSXFogNear, 1.0));
                o.fog = pow(fogT, max(_PSXFogCurve, 1.0));
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                fixed4 tex = PSXMainTex(_MainTex, i.uvw.xy / i.uvw.z) * _Color;
                // Guarded like the vertex normal (normalize(0) is a NaN GLSL
                // ES leaves undefined). Both tables add to the vertex light,
                // not to the result: a lamp on a pane lights the pane.
                float nl2 = dot(i.wnrm, i.wnrm);
                float3 N = nl2 > 1e-8 ? i.wnrm * rsqrt(nl2) : float3(0, 1, 0);
                float3 light = (i.light + PSXHeadlights(i.wpos, N) + PSXLamps(i.wpos, N)) * PSXExposureGain();
                fixed3 lit = tex.rgb * lerp(light, float3(1,1,1), _Emission);
                // The same haze the wall beside it fades into: brighter
                // toward the sun (the DAY PASS, PSXSunShadow.cginc).
                float3 V = normalize(_WorldSpaceCameraPos - i.wpos);
                // The one curve on the lit pane; the haze is the sky's colour -
                // adapted, neither exposed nor curved (C3).
                fixed3 col = lerp(PSXTone(lit), PSXFogTone(PSXFogTowardSun(_PSXFogColor.rgb * PSXFarHazeRing(PSXFogRing(-V, _PSXSkyRotation), -V, i.fog, 0), V)), i.fog);
                // Fog also closes the glass: at full fog a window is as opaque
                // as the wall beside it, because both are simply haze by then.
                return fixed4(col, lerp(tex.a, 1.0, i.fog));
            }
            ENDCG
        }
    }
}
