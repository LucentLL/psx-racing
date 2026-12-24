// The panorama of a room (EnvRoom.cs): what the car's spot sees by day light alone and by the lamps alone, mixed for the hour.
// Both pictures are sqrt(light / range), read as plain numbers (imported without sRGB). Read with a small tent: a flat window pane
// blows a few texels up to half its size, and a tube came out as a staircase.
//
// _Hold, FOR THE PAINT: x the share of the room a lacquer mirrors (a lamp or a window keeps its glare: from y to z the share rises to
// one), w the share of the floor under the horizon on top of that. A pale floor mirrored whole made every car two-tone; the floor by a
// car also lies in the car's own shade, which this picture, taken with no car there, does not know.
Shader "Hidden/PSX/RoomPano"
{
    Properties { _Day ("Day", 2D) = "black" {} _Lamp ("Lamps", 2D) = "black" {} _WDay ("Weight of the day", Vector) = (1,1,1,1) _WLamp ("Weight of the lamps", Vector) = (1,1,1,1) _Hold ("Held back for the paint", Vector) = (1,1,2,1) }
    SubShader
    {
        ZTest Always Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _Day, _Lamp;
            float4 _WDay, _WLamp, _Hold, _Day_TexelSize;
            float3 At(float2 uv)
            {
                float3 d = tex2D(_Day, uv).rgb, l = tex2D(_Lamp, uv).rgb;
                return d * d * _WDay.rgb + l * l * _WLamp.rgb;
            }
            float4 frag (v2f_img i) : SV_Target
            {
                float2 t = _Day_TexelSize.xy * 0.75;
                float3 c = 0.25 * (At(i.uv + t) + At(i.uv - t) + At(i.uv + float2(t.x, -t.y)) + At(i.uv + float2(-t.x, t.y)));
                float m = max(c.r, max(c.g, c.b));
                c *= lerp(_Hold.x, 1.0, smoothstep(_Hold.y, _Hold.z, m));
                c *= lerp(_Hold.w, 1.0, smoothstep(0.455, 0.495, i.uv.y));
                // a window by day is several times as bright as the walls: rolled off, or half the bonnet is a white hole
                m = max(c.r, max(c.g, c.b));
                c /= 1.0 + 0.7 * max(m - 0.9, 0.0);
                return float4(min(c, 6.0), 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}
