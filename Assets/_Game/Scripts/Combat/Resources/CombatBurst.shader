Shader "TheLastSignal/CombatBurst"
{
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
                o.uv = uv * 2 - 1;
                o.color = color;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half hot = smoothstep(0.75h, 0.99h, i.color.r);
                // Taper hot streaks towards the tip. Smoke and dust keep a soft round profile.
                half2 uv = i.uv;
                uv.x *= lerp(1, 2.3h + uv.y * 1.1h, hot);
                half radius = saturate(1 - dot(uv, uv));
                return half4(i.color.rgb * (1 + hot * radius * 3), i.color.a * radius * radius);
            }
            ENDHLSL
        }
    }
}
