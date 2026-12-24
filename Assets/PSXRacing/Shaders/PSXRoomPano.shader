// The panorama of a room (EnvRoom.cs): what the car's spot sees by day light alone and by the lamps alone, mixed for the hour.
// Both pictures are sqrt(light / range), read as plain numbers (imported without sRGB).
Shader "Hidden/PSX/RoomPano"
{
    Properties { _Day ("Day", 2D) = "black" {} _Lamp ("Lamps", 2D) = "black" {} _WDay ("Weight of the day", Vector) = (1,1,1,1) _WLamp ("Weight of the lamps", Vector) = (1,1,1,1) }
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
            float4 _WDay, _WLamp;
            float4 frag (v2f_img i) : SV_Target
            {
                float3 d = tex2D(_Day, i.uv).rgb, l = tex2D(_Lamp, i.uv).rgb;
                return float4(min(d * d * _WDay.rgb + l * l * _WLamp.rgb, 6.0), 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}
