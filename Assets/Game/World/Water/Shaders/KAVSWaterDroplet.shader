Shader "KAVS/Water/Droplet"
{
    Properties
    {
        _BaseColor("Water Tint", Color) = (0.72, 0.9, 1, 0.82)
        _FresnelPower("Fresnel Power", Range(1, 8)) = 3.2
        _SpecularIntensity("Specular Intensity", Range(0, 2)) = 1.1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Name "DropletForward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _FresnelPower;
                half _SpecularIntensity;
            CBUFFER_END
            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionWS = positionWS;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.color = input.color;
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half3 normalWS = normalize(input.normalWS);
                half3 viewDir = normalize(_WorldSpaceCameraPos.xyz - input.positionWS);
                Light mainLight = GetMainLight();
                half3 lightDir = normalize(mainLight.direction);
                half3 halfDir = normalize(lightDir + viewDir);
                half diffuse = saturate(dot(normalWS, lightDir));
                half fresnel = pow(1.0h - saturate(dot(normalWS, viewDir)), _FresnelPower);
                half specular = pow(saturate(dot(normalWS, halfDir)), 72.0h) * _SpecularIntensity;
                half3 litTint = _BaseColor.rgb * (0.18h + diffuse * 0.48h);
                litTint += mainLight.color * (fresnel * 0.24h + specular);
                half alpha = saturate(_BaseColor.a * input.color.a *
                    (0.24h + fresnel * 0.62h + specular * 0.22h));
                return half4(litTint * input.color.rgb, alpha);
            }
            ENDHLSL
        }
    }
}
