Shader "ShotField/SoftShadow"
{
    Properties
    {
        _Color ("Shadow Color", Color) = (0.02, 0.015, 0.012, 1)
        _Intensity ("Intensity", Float) = 0.85
        _Power ("Falloff Power", Float) = 1.8
        _Aspect ("Aspect (x/z)", Float) = 1.0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        ZTest LEqual
        Cull Off

        Pass
        {
            Name "SoftShadow"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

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

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Intensity;
                float _Power;
                float _Aspect;
            CBUFFER_END

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = (i.uv * 2.0 - 1.0);
                uv.x /= max(_Aspect, 0.001);
                float d = saturate(1.0 - length(uv));
                float a = pow(d, _Power) * _Intensity;
                return half4(_Color.rgb, a);
            }
            ENDHLSL
        }
    }
}
