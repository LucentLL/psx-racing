// REAL GRASS BLADES ON THE LAWN BESIDE THE ROAD (Scripts/LawnBlades.cs says why). Drawn after the opaques: every blade is
// five vertices, 4 to 8 cm tall and 3 to 5 mm wide, rooted in the lawn the field knows (PSX/LawnField), in the colour the
// ground under it has ON THE SCREEN - its texture, its light, the shadow it lies in, the lamps, the fog - from the frame's
// copy, a little darker at the root and lighter at the tip. So a blade needs no light of its own and cannot stand out by day,
// at dusk or at night. Toward the end of the range a blade shrinks into the ground, each at its own distance.
Shader "PSX/LawnBlades"
{
    // (srpbatch 12-23) One number named here and read outside any material block: without one Unity takes the shader for
    // batcher-compatible, and what the script sets on the material may never arrive (measured: 3 of 4 materials wrong).
    Properties { [HideInInspector] _LawnTone ("Tone (LawnBlades.Draw.cs)", Vector) = (0,0,0,0) }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Transparent-490" }
        Pass
        {
            Cull Off ZWrite On ZTest LEqual
            CGPROGRAM
            #pragma target 4.5
            #pragma only_renderers d3d11 vulkan metal
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            StructuredBuffer<int2> _LawnCells;   // an instance is 128 blades of a cell: x its number along x + 65536, from bit 20 on which 128; y along z
            Texture2D<float2> _LawnTex;          // the field: height, lawn
            sampler2D _CameraOpaqueTexture;      // the frame so far
            sampler2D_float _PSXWaterDepth;      // and its depth (SpeedBlurFeature.WaterDepthPass)
            float4 _LawnField;   // xy the field's low corner, z texels a metre, w texels a side
            float4 _LawnBase;    // y the height it counts from
            float4 _LawnGrid;    // x a cell's side (m), y blades a cell, z full density to here (m), w no blade past here (m)
            float4 _LawnSize;    // x shortest, y tallest (m), z width (m), w the least width on the screen (pixels)
            float4 _LawnTone;    // x root, y tip (times the ground's colour), z how much of both is left on a blade far thinner than a pixel, w blade to blade
            float4 _LawnWind;    // xy its way, z how far a tip goes (share of the height), w the clock

            struct v2f { float4 pos : SV_POSITION; half3 col : TEXCOORD0; };

            uint Pcg(uint v)
            {
                uint s = v * 747796405u + 2891336453u;
                uint w = ((s >> ((s >> 28u) + 4u)) ^ s) * 277803737u;
                return (w >> 22u) ^ w;
            }
            float2 R2(uint h) { return float2(h & 0xffffu, h >> 16u) * (1.0 / 65536.0); }

            // the field at a point (texels): x the height over the lawn's own texels, y how much of the point is lawn
            float2 Field(float2 t)
            {
                float2 q = t - 0.5, i0 = floor(q), f = q - i0;
                int2 p = int2(i0);
                float2 a = _LawnTex.Load(int3(p, 0)), b = _LawnTex.Load(int3(p + int2(1, 0), 0));
                float2 c = _LawnTex.Load(int3(p + int2(0, 1), 0)), d = _LawnTex.Load(int3(p + int2(1, 1), 0));
                float4 w = float4((1.0 - f.x) * (1.0 - f.y), f.x * (1.0 - f.y), (1.0 - f.x) * f.y, f.x * f.y) * float4(a.y, b.y, c.y, d.y);
                float s = w.x + w.y + w.z + w.w;
                return float2(dot(w, float4(a.x, b.x, c.x, d.x)) / max(s, 1e-4), s);
            }
            float4 Clip(float3 rel) { return mul(UNITY_MATRIX_P, float4(mul((float3x3)UNITY_MATRIX_V, rel), 1.0)); }   // (rel: from the eye: no large numbers)
            float2 ScreenUV(float4 c) { float2 n = c.xy / c.w; return float2(n.x, n.y * _ProjectionParams.x) * 0.5 + 0.5; }
            float SceneZ(float2 uv) { return LinearEyeDepth(tex2Dlod(_PSXWaterDepth, float4(uv, 0.0, 0.0)).r); }

            v2f vert(uint vid : SV_VertexID, uint iid : SV_InstanceID)
            {
                v2f o; o.pos = float4(-3.0, -3.0, -3.0, 1.0); o.col = 0.0;
                int2 cell = _LawnCells[iid];
                uint blade = vid / 5u + ((uint)cell.x >> 20u) * 128u, k = vid % 5u;
                cell.x = (cell.x & 0xfffff) - 65536;
                uint h = Pcg(blade + Pcg((uint)(cell.x + 40000) + Pcg((uint)(cell.y + 40000))));
                float2 r0 = R2(h); h = Pcg(h);
                float2 r1 = R2(h); h = Pcg(h);
                float2 r2 = R2(h); h = Pcg(h);
                float2 r3 = R2(h);
                float C = _LawnGrid.x;
                float2 org = float2(cell) * C, local = r0 * C;
                float2 rel = (org - _WorldSpaceCameraPos.xz) + local;
                float dist = length(rel);

                // HOW MANY: a blade's number in its cell is how far it is drawn (full density to z, then as the square of the distance)
                float u = (blade + 0.5) / _LawnGrid.y;
                float lim = min(_LawnGrid.z / sqrt(u), _LawnGrid.w * (0.55 + 0.45 * r1.x));
                float grow = saturate((lim - dist) / (0.22 * lim));
                if (grow <= 0.0) return o;

                float2 ft = ((org - _LawnField.xy) + local) * _LawnField.z;
                if (any(ft < 2.0) || any(ft > _LawnField.w - 2.0)) return o;
                float2 fd = Field(ft);
                if (fd.y < 0.66) return o;   // (2 cm inside the edge: never on the kerb)
                // THE EDGE: in the last 6 to 12 cm before a kerb, a walk or a drive (out1 points over it)
                float2 out1 = 0.0;
                {
                    int2 ep = int2(ft);
                    float2 g = float2(_LawnTex.Load(int3(ep - int2(1, 0), 0)).y - _LawnTex.Load(int3(ep + int2(1, 0), 0)).y,
                                      _LawnTex.Load(int3(ep - int2(0, 1), 0)).y - _LawnTex.Load(int3(ep + int2(0, 1), 0)).y);
                    float gl = dot(g, g);
                    if (gl > 0.5) out1 = g / sqrt(gl);
                }
                float3 root = float3(rel.x, fd.x + (_LawnBase.y - _WorldSpaceCameraPos.y), rel.y);

                float4 rc = Clip(root);
                float ez = rc.w;
                if (ez < 0.05) return o;
                float2 ruv = ScreenUV(rc);
                // the ground's colour at the root and round it (the average takes the photograph's own dark strokes out of the
                // blades); only where the eye sees that same lawn: not the car in front of it, not the kerb beside it
                float3 sum = 0.0; float sw = 0.0;
                {
                    float3 view = normalize(root);
                    float open = 0.0;
                    for (int q = 0; q < 4; q++)
                    {
                        float2 off = 0.0;
                        if (q > 0) { float an = (q - 1) * 2.0943951 + r1.y * 6.2831853; off = float2(cos(an), sin(an)) * (0.04 + 0.04 * q); }
                        if (q > 0) off -= out1 * 0.13;   // (at an edge the lawn behind it is asked, not the concrete)
                        float2 qt = ft + off * _LawnField.z;
                        float2 g = _LawnTex.Load(int3(int2(qt), 0));
                        float3 qp = root + float3(off.x, g.y > 0.5 ? g.x - fd.x : 0.0, off.y);
                        float4 qc = Clip(qp);
                        if (qc.w < 0.05) continue;
                        float2 quv = ScreenUV(qc);
                        float2 cuv = clamp(quv, 0.002, 0.998);
                        float sz = SceneZ(cuv);
                        float seen = (q > 0 && any(quv != cuv)) ? 0.0 : (sz > qc.w - (0.30 + 0.03 * qc.w) ? 1.0 : 0.0);
                        if (q == 0) { open = seen; }
                        float w = seen * (g.y > 0.5 ? 1.0 : 0.02) * (q == 0 ? 0.02 + 1.98 * step(0.999, fd.y) : 1.0);
                        sum += tex2Dlod(_CameraOpaqueTexture, float4(cuv, 0.0, 0.0)).rgb * w; sw += w;
                    }
                    if (open < 0.5 || sw <= 0.0) return o;
                }
                float3 ground = sum / sw;

                // THE BLADE: up, leaning its own way and bending over, its flat side half to the eye
                float H = lerp(_LawnSize.x, _LawnSize.y, r2.x * sqrt(r2.x)) * grow;
                float t = k < 2u ? 0.0 : k < 4u ? 0.55 : 1.0;
                float an = r2.y * 6.2831853;
                float2 way = float2(cos(an), sin(an));
                float bend = lerp(0.20, 0.95, r3.x);
                float gust = sin(_LawnWind.w * 2.1 + dot(org + local, _LawnWind.xy) * 0.9) + 0.5 * sin(_LawnWind.w * 5.3 + r3.y * 6.28);
                float2 lean = way * bend + _LawnWind.xy * (_LawnWind.z * gust);
                float3 p = root;
                p.xz += lean * (H * t * t);
                p.y += H * t * (1.0 - 0.30 * bend * t);
                // most blades of an edge nobody trims arch over it and lie on the kerb: seen from a car, one that only leans still
                // stands behind the line, and the line stays a ruler's
                bool arch = any(out1 != 0.0) && r1.y > 0.18;
                [branch] if (arch)
                {
                    float over = clamp(_LawnTex.Load(int3(int2(ft + out1 * 1.6), 0)).x - fd.x, -0.05, 0.05);   // the kerb's top against the lawn's
                    float L = H * lerp(1.0, 1.5, r1.x);
                    p.xz = root.xz + (out1 * lerp(0.75, 1.2, r3.x) + way * 0.35) * (L * t);
                    p.y = root.y + (t > 0.99 ? over + 0.006 : t > 0.0 ? max(over, 0.0) * 0.6 + 0.40 * L : 0.0);
                }
                float2 eye = normalize(rel);
                float2 face = float2(-eye.y, eye.x), flat2 = float2(-way.y, way.x);
                float2 side = normalize(lerp(face, dot(flat2, face) < 0.0 ? -flat2 : flat2, 0.45));
                if (arch) side = float2(-out1.y, out1.x);   // (it lies on its flat side)
                float px = 2.0 * ez / (abs(UNITY_MATRIX_P[1][1]) * _ScreenParams.y);
                float W = max(_LawnSize.z * lerp(0.8, 1.25, r3.y), px * _LawnSize.w) * (k < 2u ? 1.0 : 0.72) * (arch ? 0.65 : 0.5) * smoothstep(0.0, 0.3, grow);
                if (k < 4u) p.xz += side * ((k & 1u) == 0u ? -W : W);
                o.pos = Clip(p);

                // (where a blade is thinner than a pixel its own light and dark would only sparkle: down to the ground's tone)
                float keep = lerp(_LawnTone.z, 1.0, saturate(1.15 * _LawnSize.z / px)) * (1.0 - 0.3 * dist / _LawnGrid.w);
                float tone = 1.0 + (lerp(_LawnTone.x, _LawnTone.y, t) - 1.0 + (r1.x - 0.5) * _LawnTone.w) * keep;
                // (one blade in twenty is a dry one)
                float3 hue = r3.y > 0.95 ? float3(1.42, 1.20, 0.95) : lerp(float3(0.94, 1.02, 0.88), float3(1.08, 1.01, 0.96), r3.y);
                o.col = ground * tone * lerp(1.0, hue, keep);
                return o;
            }
            half4 frag(v2f i) : SV_Target { return half4(i.col, 1.0); }
            ENDCG
        }
    }
}
