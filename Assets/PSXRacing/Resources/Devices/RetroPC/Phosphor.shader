Shader "PSXRacing/Props/Retro PC Display"
{
 Properties {
  [NoScaleOffset] _Desktop ("Desktop", 2D) = "black" {}
  _Aperture ("Active area", Vector) = (0.952381,0.827586,0,0)
  _Brightness ("Brightness", Range(.3,2)) = 1.04
  _Lines ("Scanlines", Range(0,.25)) = .065
 }
 SubShader
 {
  Tags {"RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline"}
  Pass
  {
   Tags {"LightMode"="SRPDefaultUnlit"}
   Cull Back ZWrite On
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   TEXTURE2D(_Desktop); SAMPLER(sampler_Desktop);
   CBUFFER_START(UnityPerMaterial)
   float4 _Aperture; float _Brightness; float _Lines;
   CBUFFER_END
   struct Input {float4 p:POSITION; float2 uv:TEXCOORD0;};
   struct Varyings {float4 p:SV_POSITION; float2 uv:TEXCOORD0;};
   Varyings vert(Input i) {
     Varyings o; o.p=TransformObjectToHClip(i.p.xyz); o.uv=(i.uv-.5)/_Aperture.xy+.5; return o;
   }
   half4 frag(Varyings i):SV_Target {
     float2 uv=i.uv;
     float2 edge=min(uv,1-uv);
     float valid=step(0,min(edge.x,edge.y));
     float2 p=uv-.5;
     float lines=1-_Lines*(.5+.5*cos(uv.y*1507.96447))*saturate(1.3-fwidth(uv.y)*480);
     float3 rgb=SAMPLE_TEXTURE2D(_Desktop,sampler_Desktop,saturate(uv)).rgb;
     rgb=rgb*_Brightness*lines*(1-.23*dot(p,p))+float3(.004,.007,.009);
     float3 border=float3(.011,.019,.024)*(1.15-dot(p,p));
     return half4(lerp(border,rgb,valid),1);
   }
   ENDHLSL
  }
 }
}
