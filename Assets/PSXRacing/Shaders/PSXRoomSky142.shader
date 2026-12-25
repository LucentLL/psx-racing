// (PC143 FALLBACK: this is PC142's file, unchanged but for its name, for the two shops of PC142's kit; the new one stands beside it)
// WHAT STANDS OUTSIDE A ROOM'S WINDOWS (envpacks-1224): the hour's own sky photograph (Resources/Sky, the one the road has) and in front
// of it a street of our own Charlotte, taken from the kerb at that hour (Editor/CityRefSpots.RoomView1224.cs), its sky cut out. Without
// that picture a far tree line stands there. Looked up by direction from the room's middle, so the box it is drawn on is never seen.
// The photographs have hills on their horizon, which Charlotte has not: the sky is let down by _SkyDrop behind the street.
Shader "PSX/RoomSky142"
{
    Properties
    {
        _SkyTex ("Sky photograph (equirect)", 2D) = "white" {}
        _SkyOn ("Photograph present", Float) = 0
        _SkyTurn ("Turn, share of a circle", Float) = 0
        _SkyMul ("Brightness", Vector) = (1,1,1,1)
        _SkyTop ("Top", Color) = (0.4,0.5,0.7,1)
        _SkyHor ("Horizon", Color) = (0.7,0.75,0.8,1)
        _Trees ("Tree line", Color) = (0.05,0.07,0.04,1)
        _Lights ("Street lamps in it", Float) = 0
        _SkyDrop ("The photograph let down, share of a half circle", Float) = 0.055
        _StreetTex ("The street, its sky cut out", 2D) = "black" {}
        _StreetAt ("Street: middle, turns; 1 / width, turns; foot and 1 / height, half circles", Vector) = (0,2.4,-0.0722,6)
        _StreetMul ("Street: brightness", Vector) = (0,0,0,0)
    }
    CGINCLUDE
    CBUFFER_START(UnityPerMaterial)
        float4 _SkyMul;
        float4 _SkyTop;
        float4 _SkyHor;
        float4 _Trees;
        float4 _StreetAt;
        float4 _StreetMul;
        float _SkyDrop;
        float _SkyOn;
        float _SkyTurn;
        float _Lights;
    CBUFFER_END
    ENDCG
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+400" }
        Pass
        {
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "PSXRoomOut142.cginc"
            sampler2D _SkyTex, _StreetTex;
            float4 _RoomEye;
            struct v2f { float4 pos : SV_POSITION; float3 w : TEXCOORD0; };
            v2f vert (float4 v : POSITION)
            {
                v2f o;
                o.w = mul(unity_ObjectToWorld, float4(v.xyz, 1)).xyz;
                o.pos = mul(UNITY_MATRIX_VP, float4(o.w, 1));
                return o;
            }
            float H(float n) { return frac(sin(n * 127.1) * 43758.5453); }
            float N1(float x, float wrap) { float i = floor(x), f = frac(x); f = f * f * (3 - 2 * f); return lerp(H(fmod(i, wrap)), H(fmod(i + 1, wrap)), f); }
            float4 frag (v2f i) : SV_Target
            {
                float3 d = normalize(i.w - _RoomEye.xyz);
                float az = atan2(d.x, d.z) / (2 * UNITY_PI) + 0.5, el = asin(clamp(d.y, -1, 1)) / UNITY_PI;   // el: 0.5 = straight up
                float2 uv = float2(az + _SkyTurn, 0.5 + max(el, 0.0) * (0.5 - _SkyDrop) * 2.0 + _SkyDrop);
                float3 c = _SkyOn > 0.5 ? tex2Dlod(_SkyTex, float4(uv, 0, 0)).rgb : lerp(_SkyHor.rgb, _SkyTop.rgb, saturate(el * 5));
                c *= _SkyMul.rgb;
                if (_StreetMul.w > 0.5)
                {
                    float2 q = float2(frac(az - _StreetAt.x + 0.5) - 0.5, el);
                    q = float2(q.x * _StreetAt.y + 0.5, (q.y - _StreetAt.z) * _StreetAt.w);
                    q.x = 1.0 - abs(1.0 - 2.0 * frac(q.x * 0.5));   // past its ends the street comes back mirrored
                    float4 s = tex2Dlod(_StreetTex, float4(saturate(q), 0, 0));
                    c = lerp(c, s.rgb * _StreetMul.rgb, s.a * step(q.y, 1.0));
                    // the ground between the lot and the street, under the lamps outside: where this line of sight meets it
                    float3 V = i.w - _WorldSpaceCameraPos;
                    float down = _WorldSpaceCameraPos.y - _RoomOutGround.w;
                    if (_RoomOutCol.w > 0.5 && V.y < 0.0 && down > 0.0)
                        c += RoomOutside(_WorldSpaceCameraPos - V * (down / V.y)) * _RoomOutGround.rgb;
                    return float4(c, 1);
                }
                // the tree line, a hundred metres off: two rows, the farther one paler
                float e = el * 180.0;
                float far = 2.6 + 2.2 * N1(az * 160, 160) + 0.7 * N1(az * 900, 900);
                float near = 1.2 + 3.4 * N1(az * 70 + 9, 70) * N1(az * 300, 300) + 0.8 * N1(az * 1500, 1500);
                float3 haze = lerp(_Trees.rgb, c, 0.35);
                c = lerp(c, haze, 1 - smoothstep(far - 0.15, far + 0.15, e));
                c = lerp(c, _Trees.rgb, 1 - smoothstep(near - 0.12, near + 0.12, e));
                if (_Lights > 0.5)
                {
                    float cell = floor(az * 90), a = (frac(az * 90) - 0.5 - 0.5 * (H(cell) - 0.5)) * 4.0;
                    float r = length(float2(a, e - (1.3 + 1.6 * H(cell + 40))));
                    float on = step(0.45, H(cell + 7));
                    float3 col = lerp(float3(1.0, 0.62, 0.28), float3(0.85, 1.0, 0.92), step(0.75, H(cell + 3)));
                    c += col * on * (smoothstep(0.13, 0.05, r) * 1.2 + 0.05 * exp(-r * 3.0));
                }
                return float4(c, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
