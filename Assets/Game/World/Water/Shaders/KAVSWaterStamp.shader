// Draws one ring-wave / foam "stamp" (a splash, a wake dot, an idle ripple) into the ShoreLine Surface Effects buffer.
// A WaterEffectSource shader: see HAW_SurfaceEffectsSource.hlsl for the contract. Per-draw values come from a
// MaterialPropertyBlock set by KAVSWaterFx.
Shader "KAVS/Water/Stamp"
{
    Properties { }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "Stamp"
            Cull Off
            ZWrite Off
            ZTest Always
            Blend One One
            BlendOp Add, Max

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Assets/HardArtcore/ShoreLine/Shaders/Includes/HAW_SurfaceEffectsSource.hlsl"

            float4 _Stamp;  // (centre X, centre Z, quad half size m, age s)
            float4 _StampA; // (ring height m, foam 0..1, ring speed m/s, wavelength m)
            float4 _StampB; // (life s, foam disc radius m, 0, 0)

            struct Attributes
            {
                float3 positionOS : POSITION; // unit quad, xy in -1..1
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 local : TEXCOORD0; // metres from the stamp centre
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float2 offset = input.positionOS.xy * _Stamp.z;
                output.positionCS = HAW_WorldToEffectsClip(float3(_Stamp.x + offset.x, 0.0, _Stamp.y + offset.y));
                output.local = offset;
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float radius = _Stamp.z;
                float age = _Stamp.w;
                float life = max(_StampB.x, 1e-3);
                float a = saturate(age / life);

                float r = length(input.local);
                float2 outward = input.local / max(r, 1e-4);

                // Keep everything inside the quad: no hard edge where the quad ends.
                float edge = 1.0 - smoothstep(0.6 * radius, 0.95 * radius, r);

                // Ring wave: one wave packet whose crest travels outward and thins out with distance and age.
                float wavelength = max(_StampA.w, 0.05);
                float k = 6.2831853 / wavelength;
                float front = min(_StampA.z * age, 0.9 * radius);
                float d = r - front;
                float width = wavelength * 1.3;
                float envelope = exp(-(d * d) / (width * width));
                float spread = sqrt(0.2 / max(front, 0.2));
                float fade = pow(1.0 - a, 1.25) * smoothstep(0.0, 0.12, age);
                float amplitude = _StampA.x * fade * spread * envelope * edge;
                float phase = k * d;
                float height = amplitude * cos(phase);
                // d(height)/dr of the packet, then spread over x and z.
                float slopeR = _StampA.x * fade * spread * edge * envelope *
                    (-2.0 * d / (width * width) * cos(phase) - k * sin(phase));
                float2 tilt = -slopeR * outward;

                // Foam: a disc at the centre that grows a little and fades, plus a faint rim on the leading crest.
                float foamRadius = max(_StampB.y, 1e-3) * (1.0 + 0.8 * a);
                float disc = (1.0 - smoothstep(0.5 * foamRadius, foamRadius, r)) * pow(1.0 - a, 1.5);
                float rim = envelope * envelope * pow(1.0 - a, 2.0) * 0.35;
                float foam = saturate(max(disc, rim) * _StampA.y) * edge;

                return float4(height, tilt.x, tilt.y, foam);
            }
            ENDHLSL
        }
    }
}
