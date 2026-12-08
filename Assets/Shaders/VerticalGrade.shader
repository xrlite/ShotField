Shader "ShotField/VerticalGrade"
{
    Properties
    {
        _TopColor("Top Color", Color) = (0.24, 0.21, 0.18, 1)
        _BottomColor("Bottom Color", Color) = (0.12, 0.10, 0.09, 1)
        _TopPower("Top Power", Range(0.25, 4)) = 1.4
        _TopBoost("Top Boost", Range(0, 1)) = 0.0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _TopColor;
                half4 _BottomColor;
                half _TopPower;
                half _TopBoost;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float h = saturate(input.uv.y);
                float w = pow(h, _TopPower);
                half3 c = lerp(_BottomColor.rgb, _TopColor.rgb, w);
                c += _TopColor.rgb * _TopBoost * smoothstep(0.86, 1.0, h);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
