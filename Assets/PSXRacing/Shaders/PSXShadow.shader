// Simple multiplicative blob shadow quad (the classic PSX car shadow).
Shader "PSX/Shadow"
{
    Properties
    {
        _MainTex ("Shadow Mask", 2D) = "white" {}
        _Strength ("Strength", Range(0,1)) = 0.55
        // 1 = never the road's contact shade below (the car viewer's own floor shadows)
        [HideInInspector] _ContactOff ("Not the contact shade", Float) = 0
        // 1 = the cloth under the cars (CarContactShade.cs): it lies on the ground, its strength in the vertices' alpha
        [HideInInspector] _Ground ("Lies on the ground", Float) = 0
    }
    // ==== THE MATERIAL'S OWN BUFFER (SRP batcher; tools/srpbatch.py checks and writes it) ====
    // Every number of the Properties list the code reads, here and nowhere else, one block for every pass: then
    // Unity keeps it on the GPU and a draw with another material costs next to nothing. A new property goes HERE,
    // never beside the code that reads it (py tools/srpbatch.py finds a stray one; --fix moves it). No #if round it.
    CGINCLUDE
    CBUFFER_START(UnityPerMaterial)
        float _Strength;
        float _ContactOff;
        float _Ground;
    CBUFFER_END
    ENDCG
    // ==== END OF THE MATERIAL'S OWN BUFFER ====
    SubShader
    {
        Tags { "Queue"="Transparent-100" "RenderType"="Transparent" }
        Pass
        {
            // Darkens the colour; the framebuffer's ALPHA is kept (Zero One):
            // it is the emitter mask (PSXTone.cginc), and a blend like the
            // colour's would have written the shadow's own a*a into it.
            Blend SrcAlpha OneMinusSrcAlpha, Zero One
            ZWrite Off
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            // How much of the blob goes in full sun (SunShadows.Cars.cs): the
            // car's own shadow is the shadow then, and what is left is the
            // contact darkening under the body. 0 - never set, every scene
            // with no hour, dusk, night - is the blob as it always was.
            float _PSXBlobFade;

            // THE CAR STANDS ON THE ROAD WITHOUT A SUN TOO (eyes 12-21; SunShadows.ContactShade, LAB "carcontact"). In a tower's
            // shade, at dusk, in rain and at night no sun map draws under a car, and this quad is a ROUND mask that is nearly gone
            // by the bumpers: from the chase camera the first ground seen under the rear bumper lies 0.9 m in, at 0.63 of the
            // mask's radius, 8 to 17 % darker than the road beside it - the car hangs in the air over lit asphalt, in every
            // frame without direct sun. Real under-body shade is the body's own footprint, nearly black, with a soft edge a
            // hand or two wide. x: how dark (0 = the round mask), y: the quad's size in footprints, z: how much of it goes in
            // full sun (the sun's own shadow is there then).
            float4 _PSXCarContact;

            // (carshade-1223, his PC138B) On a slope, a kerb or with a wheel in the air a flat quad screwed to the car is cut
            // off by the ground in a saw edge and hangs in the air behind: CarContactShade.cs lets a cloth down on the ground
            // instead (_Ground). Between its points the road may bulge a little: it is drawn as if GROUND_PULL_M higher, by
            // its depth alone, along the eye's own ray, so it stays where it lies.
            #define GROUND_PULL_M 0.04

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float s : TEXCOORD1; };

            v2f vert (appdata v)
            {
                v2f o;
                o.uv = v.uv;
                o.s = 1.0;
                if (_Ground > 0.5)
                {
                    float3 w = mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1.0)).xyz;
                    float3 e = _WorldSpaceCameraPos - w;
                    float away = max(length(e), 0.01);
                    w += e * (min(GROUND_PULL_M / max(e.y / away, 0.12), 0.3 * away) / away);
                    o.pos = mul(UNITY_MATRIX_VP, float4(w, 1.0));
                    o.s = v.color.a;
                    return o;
                }
                if (_PSXCarContact.x > 0.0 && _ContactOff < 0.5) v.vertex.xy *= _PSXCarContact.y;
                o.pos = UnityObjectToClipPos(v.vertex);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                if (_PSXCarContact.x > 0.0 && _ContactOff < 0.5)
                {
                    // 1 at the body's own edge (the quad is the shell's length and width: a little is taken off for its corners)
                    float2 q = abs(i.uv * 2.0 - 1.0) * _PSXCarContact.y;
                    // (on the ground, in full sun: inside the body's own edge, which is at 0.82 and 0.93 here. Past it the sun
                    // lights the road on one side, and its own shadow lies on the other)
                    float sun = _Ground * saturate(_PSXBlobFade * 1.82);
                    float2 from = lerp(float2(0.72, 0.84), float2(0.55, 0.72), sun), to = lerp(_PSXCarContact.yy, float2(0.88, 0.97), sun);
                    float2 e = max(q - from, 0.0) / max(to - from, 0.05);
                    float d = saturate(1.0 - length(e));
                    return fixed4(0, 0, 0, i.s * d * d * (3.0 - 2.0 * d) * _PSXCarContact.x * (1.0 - _PSXCarContact.z * saturate(_PSXBlobFade)));
                }
                fixed a = tex2D(_MainTex, i.uv).a * _Strength * (1.0 - saturate(_PSXBlobFade));
                return fixed4(0, 0, 0, a);
            }
            ENDCG
        }
    }
}
