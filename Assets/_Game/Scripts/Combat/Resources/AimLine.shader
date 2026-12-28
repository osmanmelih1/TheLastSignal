// The dotted flight path and the impact ring of the bottle aim. Unlit, so it reads in the dark; hidden by walls.
Shader "TheLastSignal/AimLine"
{
    Properties
    {
        _Dash ("Dash length in metres, 0 = solid", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Dash;
            CBUFFER_END

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            Varyings Vert(float3 position : POSITION, float2 uv : TEXCOORD0, half4 color : COLOR)
            {
                Varyings o;
                o.position = TransformObjectToHClip(position);
                o.uv = uv;
                o.color = color;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half edge = 1 - abs(i.uv.y * 2 - 1);
                half alpha = saturate(edge / max(fwidth(i.uv.y) * 2, 0.15));
                if (_Dash > 0)
                {
                    float along = abs(frac(i.uv.x / (_Dash * 1.8)) * 1.8 - 0.9);
                    alpha *= 1 - smoothstep(0.45, 0.55, along);
                }
                return half4(i.color.rgb, i.color.a * alpha);
            }
            ENDHLSL
        }
    }
}
