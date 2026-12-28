// THE LAST SIGNAL - grass, weeds, ferns, shrubs and ivy. Two-sided leaves, light through leaves, wind, world-space colour patches, LOD cross-fade.
// Silent Hospital v1.3: the plants of delivery D3/D6 under the stored daylight of the rooms (own copy of the forward pass; mesh, textures and TLSVegetation.hlsl come from D3 unchanged).
Shader "TLS/InteriorVegetation"
{
    Properties
    {
        [MainTexture] _BaseMap("Colour (RGB), alpha (A)", 2D) = "white" {}
        [MainColor] _BaseColor("Tint A", Color) = (1, 1, 1, 1)
        _TintB("Tint B (world patches)", Color) = (1, 1, 1, 1)
        _DryColor("Dry tint", Color) = (1.5, 1.15, 0.7, 1)
        _DryAmount("Share of dry blades", Range(0, 1)) = 0.12
        _PatchSize("Patch size (m)", Float) = 6
        [Toggle(_NORMALMAP)] _UseNormal("Use normal map", Float) = 0
        [NoScaleOffset][Normal] _BumpMap("Normal", 2D) = "bump" {}
        _BumpScale("Normal strength", Range(0, 2)) = 1
        _Cutoff("Alpha cutoff", Range(0, 1)) = 0.4
        _Smoothness("Leaf sheen", Range(0, 1)) = 0.25
        _Translucency("Light through leaves", Range(0, 2)) = 0.8
        _NormalUp("Lit as volume", Range(0, 1)) = 0.6
        _RootDark("Root darkening", Range(0, 1)) = 0.8
        _WindStrength("Wind bend at the tip (m)", Float) = 0.06
        _WindSpeed("Wind speed", Float) = 1
        _WindScale("Wind wave density", Float) = 0.35
        _Flutter("Leaf flutter (m)", Float) = 0.006
        _ShrinkStart("Shrink start (m, 0 = off)", Float) = 0
        _ShrinkEnd("Shrink end (m)", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 0
        _EdgeFade("Hide cards seen from the side", Range(0, 1)) = 0
        _CamFade("Dissolve in front of the camera (m)", Float) = 0.9
        _AlphaSoft("Fine grain for needles far away", Range(0, 1)) = 0
        _Grain("Brightness grain far away", Range(0, 0.6)) = 0
        _Sway("Tree wind (stem, limbs and leaves together)", Range(0, 3)) = 0
        _ObjVar("Own shade per tree", Range(0, 1)) = 0
        [NoScaleOffset] _ShLight("Hospital light volume", 3D) = "black" {}
        [NoScaleOffset] _ShDir("Hospital light direction volume", 3D) = "grey" {}
    }
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" "IgnoreProjector" = "True" }
        LOD 300
        Cull [_Cull]

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma shader_feature_local _NORMALMAP
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            // blades and leaves break every shadow edge up: the 4-sample filter looks the same as the 16-sample filter here and costs a quarter
            #if defined(_SHADOWS_SOFT) || defined(_SHADOWS_SOFT_MEDIUM) || defined(_SHADOWS_SOFT_HIGH)
                #undef _SHADOWS_SOFT
                #undef _SHADOWS_SOFT_MEDIUM
                #undef _SHADOWS_SOFT_HIGH
                #define _SHADOWS_SOFT_LOW 1
            #endif
            #include "../../Shaders/TLSVegetation.hlsl"
            #include "TLSInterior.hlsl"

            Varyings Vert(Attributes v) { return TLSVertexCommon(v); }

            half3 Leaf(Light l, half3 N, half3 V, half3 albedo, half occ)
            {
                half att = l.shadowAttenuation * l.distanceAttenuation;
                half nl = dot(N, l.direction);
                half wrap = saturate((nl + 0.35) / 1.35);
                half thru = saturate(0.5 - nl * 0.5) * _Translucency * 0.4;
                half back = pow(saturate(dot(V, -normalize(l.direction + N * 0.3))), 4.0) * _Translucency * 1.3;
                half3 H = SafeNormalize(l.direction + V);
                half spec = pow(saturate(dot(N, H)), exp2(2.0 + 6.0 * _Smoothness)) * _Smoothness * 0.3 * saturate(nl * 3.0);
                return l.color * (att * occ) * (albedo * (wrap + thru) + albedo * half3(1.08, 1.12, 0.42) * back + spec);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half4 tex = TLSSampleView(i);
            #if defined(LOD_FADE_CROSSFADE)
                LODFadeCrossFade(i.positionCS);
            #endif
                half3 V = GetWorldSpaceNormalizeViewDir(i.positionWS);
                half3 N = TLSNormal(i, V);
                half3 albedo = tex.rgb * i.tint.rgb;
                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.normalWS = N;
                inputData.viewDirectionWS = V;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);
                half directOcc = lerp(0.35, 1.0, i.tint.a), indirectOcc = i.tint.a;
            #if defined(_SCREEN_SPACE_OCCLUSION)
                AmbientOcclusionFactor ssao = GetScreenSpaceAmbientOcclusion(inputData.normalizedScreenSpaceUV);
                directOcc *= ssao.directAmbientOcclusion; indirectOcc *= ssao.indirectAmbientOcclusion;
            #endif
                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light mainLight = GetMainLight(shadowCoord, i.positionWS, inputData.shadowMask);
                half3 gi = 0; half ro = 1; TLSRoomLight(i.positionWS, N, half3(0, 0, 0), gi, ro); half3 sky = gi * ro * 1.05;
                half3 col = albedo * sky * indirectOcc;
                col += Leaf(mainLight, N, V, albedo, directOcc);
            #if defined(_ADDITIONAL_LIGHTS)
                uint pixelLightCount = GetAdditionalLightsCount();
                #if USE_CLUSTER_LIGHT_LOOP
                [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
                {
                    CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
                    Light light = GetAdditionalLight(lightIndex, i.positionWS, inputData.shadowMask);
                    col += Leaf(light, N, V, albedo, directOcc);
                }
                #endif
                LIGHT_LOOP_BEGIN(pixelLightCount)
                    Light light = GetAdditionalLight(lightIndex, i.positionWS, inputData.shadowMask);
                    col += Leaf(light, N, V, albedo, directOcc);
                LIGHT_LOOP_END
            #endif
                col = MixFog(col, InitializeInputDataFog(float4(i.positionWS, 1.0), i.fogFactor));
                return half4(col, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #define TLS_POSITION_ONLY
            #include "../../Shaders/TLSVegetation.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;
            Varyings Vert(Attributes v)
            {
                Varyings o = TLSVertexCommon(v);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 L = normalize(_LightPosition - o.positionWS);
            #else
                float3 L = _LightDirection;
            #endif
                o.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(o.positionWS, L, L)));   // leaves have no single facing: bias along the light only
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                TLSSample(i.uv);
            #if defined(LOD_FADE_CROSSFADE)
                LODFadeCrossFade(i.positionCS);
            #endif
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #define TLS_POSITION_ONLY
            #include "../../Shaders/TLSVegetation.hlsl"
            Varyings Vert(Attributes v) { return TLSVertexCommon(v); }
            half Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                TLSSampleView(i);
            #if defined(LOD_FADE_CROSSFADE)
                LODFadeCrossFade(i.positionCS);
            #endif
                return i.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma shader_feature_local _NORMALMAP
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #define TLS_NO_TINT
            #include "../../Shaders/TLSVegetation.hlsl"
            Varyings Vert(Attributes v) { return TLSVertexCommon(v); }
            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                TLSSampleView(i);
            #if defined(LOD_FADE_CROSSFADE)
                LODFadeCrossFade(i.positionCS);
            #endif
                return half4(TLSNormal(i, GetWorldSpaceNormalizeViewDir(i.positionWS)), 0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
