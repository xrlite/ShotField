Shader "ShotField/Previs/WindowTint"
{
    Properties { _BaseColor ("Tint",Color) = (0.35,0.50,0.56,0.08) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            CBUFFER_END
            struct In { float4 pos : POSITION; float2 uv : TEXCOORD0; };
            struct Out { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            Out Vert(In input)
            {
                Out output;
                output.pos = TransformObjectToHClip(input.pos.xyz);
                output.uv = input.uv;
                return output;
            }
            half4 Frag(Out input) : SV_Target
            {
                float u = input.uv.x;
                float v = input.uv.y;
                float clearBand = (1-smoothstep(.058,.103,abs(v-.478+(u-.17)*.025))) *
                    smoothstep(.045,.16,u) * (1-smoothstep(.57,.67,u));
                float edgeMist = smoothstep(.25,.50,abs(v-.48));
                half alpha = (_BaseColor.a + edgeMist * .055) * (1-clearBand*.91);
                return half4(_BaseColor.rgb,alpha);
            }
            ENDHLSL
        }
    }
}
