// THE LAST SIGNAL - Awakening technical basement: lettering. Faces of the old steel plates and paint that was sprayed through a stencil straight on the wall.
// Lit by the same lamps, walls and fog as TLS/Plant (nothing glows). Alpha of the sheet = paint; drawn on top of the wall without writing depth.
Shader "TLS/PlantSign"
{
    Properties
    {
        [NoScaleOffset] _BaseH("Sheet: colour + paint (A)", 2D) = "white" {}
        [NoScaleOffset] _BaseN("Normal XY, smoothness, AO", 2D) = "grey" {}
        _BaseTint("Tint", Color) = (1,1,1,1)
        _BaseNormal("Normal", Range(0,2)) = 1
        _AmbientScale("Ambient scale (rooms without baked probes)", Range(0,1)) = 0.3
        _Bounce("Bounced lamp light", Range(0,0.5)) = 0.12
        _Haze("Share of the scene fog", Range(0,1)) = 0.25
        _Cutoff("Old reflective paint: readable in the dark, no effect in lit places", Range(0,0.2)) = 0.04
        [NoScaleOffset] _PlanMap("Plan of the basement (walls, machines, height)", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-100" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" "IgnoreProjector" = "True" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha, Zero One
            ZWrite Off ZTest LEqual Cull Back Offset -1, -1
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex SurfVertex
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "TLSPlantSurface.hlsl"
            #if defined(LOD_FADE_CROSSFADE)
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            #endif
            #include "TLSPlant.hlsl"
            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
            #if defined(LOD_FADE_CROSSFADE)
                LODFadeCrossFade(i.positionCS);
            #endif
                half4 c = SAMPLE_TEXTURE2D(_BaseH, sampler_BaseH, i.uv.xy), q = SAMPLE_TEXTURE2D(_BaseN, sampler_BaseH, i.uv.xy);
                clip(c.a - 0.01);
                half3 g = normalize(i.normalWS), t = normalize(i.tangentWS.xyz), b = cross(g, t) * i.tangentWS.w; half2 k = (q.xy * 2.0 - 1.0) * _BaseNormal;
                SurfaceData s = (SurfaceData)0; s.albedo = c.rgb * _BaseTint.rgb; s.smoothness = q.b; s.occlusion = q.a; s.alpha = 1; s.normalTS = half3(0, 0, 1);
                InputData d = (InputData)0;
                d.positionWS = i.positionWS; d.normalWS = normalize(t * k.x + b * k.y + g);
                d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                d.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                d.fogCoord = InitializeInputDataFog(float4(i.positionWS, 1.0), i.fogFactor);
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                d.shadowMask = half4(1, 1, 1, 1);
                half3 col = min(PlantLighting(d, s, g).rgb, 12.0);
                half3 al = max(s.albedo, 0.01); col += s.albedo * _Cutoff * saturate(1.0 - dot(col / al, half3(0.3, 0.6, 0.1)) / (4.0 * _Cutoff + 1e-4));      // only where hardly any lamp reaches
                col = lerp(col, MixFog(col, d.fogCoord), _Haze);
                return half4(col, c.a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
