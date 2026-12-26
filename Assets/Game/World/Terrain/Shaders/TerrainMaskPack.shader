Shader "Hidden/KAVS/TerrainMaskPack"
{
    Properties
    {
        _MetallicSmoothnessTex ("Metallic (R) / Smoothness (A)", 2D) = "black" {}
        _OcclusionTex ("Ambient Occlusion (G)", 2D) = "white" {}
        _HeightTex ("Height (B)", 2D) = "black" {}
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "PackTerrainMask"
            ZTest Always
            ZWrite Off
            Cull Off

            CGPROGRAM
            #pragma target 2.0
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MetallicSmoothnessTex;
            sampler2D _OcclusionTex;
            sampler2D _HeightTex;

            float _HasMetallicSmoothness;
            float _HasOcclusion;
            float _HasHeight;
            float _Metallic;
            float _Smoothness;
            float _OcclusionStrength;

            fixed4 frag(v2f_img input) : SV_Target
            {
                float4 metallicSmoothness = tex2D(_MetallicSmoothnessTex, input.uv);
                float4 occlusionSample = tex2D(_OcclusionTex, input.uv);
                float heightSample = tex2D(_HeightTex, input.uv).r;

                // If this layer has AO/height but no packed metallic-smoothness map,
                // preserve the material's scalar metallic/smoothness instead of writing zero.
                float metallic = lerp(_Metallic, metallicSmoothness.r * _Metallic, _HasMetallicSmoothness);
                float smoothness = lerp(_Smoothness, metallicSmoothness.a * _Smoothness, _HasMetallicSmoothness);
                float ao = lerp(1.0, occlusionSample.g, _HasOcclusion);
                ao = lerp(1.0, ao, saturate(_OcclusionStrength));
                float height = lerp(0.5, heightSample, _HasHeight);

                return fixed4(saturate(metallic), saturate(ao), saturate(height), saturate(smoothness));
            }
            ENDCG
        }
    }

    Fallback Off
}
