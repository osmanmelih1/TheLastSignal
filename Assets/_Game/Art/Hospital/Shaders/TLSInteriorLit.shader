// THE LAST SIGNAL - Silent Hospital: plain lit objects (signs, screens, set pieces with one texture set) under the same stored daylight as TLS/Interior.
Shader "TLS/InteriorLit"
{
    Properties
    {
        [NoScaleOffset] _BaseMap("Base colour (A = cutout)", 2D) = "white" {}
        _BaseColor("Tint", Color) = (1,1,1,1)
        [NoScaleOffset] _BumpMap("Normal", 2D) = "bump" {}
        [NoScaleOffset] _MetallicGlossMap("Metallic (R), AO (G), smoothness (A)", 2D) = "white" {}
        _Metallic("Metallic scale", Range(0,1)) = 0
        _Smoothness("Smoothness scale", Range(0,1)) = 0.5
        _MaskAO("Occlusion from the mask", Range(0,1)) = 0
        _Cutoff("Cutout", Range(0,1)) = 0
        [NoScaleOffset] _AgeMap("Age map", 2D) = "black" {}
        _Dust("Dust on top faces", Range(0,1)) = 0
        _Grime("Uneven dirt", Range(0,1)) = 0
        [HDR] _EmissionColor("Emission", Color) = (0,0,0,1)
        [NoScaleOffset] _ShLight("Hospital light volume", 3D) = "black" {}
        [NoScaleOffset] _ShDir("Hospital light direction volume", 3D) = "grey" {}
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 2
        _SrcBlend("Source blend", Float) = 1
        _DstBlend("Target blend", Float) = 0
        _ZWrite("Depth write", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" }
        Cull [_Cull]
        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        CBUFFER_START(UnityPerMaterial)
        half4 _BaseColor, _EmissionColor; half _Metallic, _Smoothness, _MaskAO, _Cutoff, _ZWrite, _Dust, _Grime;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap); TEXTURE2D(_BumpMap); TEXTURE2D(_MetallicGlossMap); TEXTURE2D(_AgeMap);
        struct A { float4 p : POSITION; float3 n : NORMAL; float4 t : TANGENT; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
        struct V { float4 positionCS : SV_POSITION; float3 ws : TEXCOORD0; half3 n : TEXCOORD1; half4 t : TEXCOORD2; float2 uv : TEXCOORD3; half fog : TEXCOORD4; UNITY_VERTEX_INPUT_INSTANCE_ID };
        V Vert(A v) { V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_TRANSFER_INSTANCE_ID(v, o); o.ws = TransformObjectToWorld(v.p.xyz); o.positionCS = TransformWorldToHClip(o.ws); o.n = TransformObjectToWorldNormal(v.n); o.t = half4(TransformObjectToWorldDir(v.t.xyz), v.t.w * GetOddNegativeScale()); o.uv = v.uv; o.fog = ComputeFogFactor(o.positionCS.z); return o; }
        half4 Base(float2 uv) { half4 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv) * _BaseColor; if (_Cutoff > 0.001) clip(c.a - _Cutoff); return c; }
        ENDHLSL
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend], One OneMinusSrcAlpha
            ZWrite [_ZWrite]
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile_instancing
            #if defined(LOD_FADE_CROSSFADE)
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            #endif
            #include "TLSInterior.hlsl"
            half4 Frag(V i, bool face : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
            #if defined(LOD_FADE_CROSSFADE)
                LODFadeCrossFade(i.positionCS);
            #endif
                half4 c = Base(i.uv), m = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_BaseMap, i.uv); half3 N = normalize(i.n) * (face ? 1 : -1), T = normalize(i.t.xyz), nt = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap, sampler_BaseMap, i.uv));
                SurfaceData s = (SurfaceData)0; s.albedo = c.rgb; s.metallic = m.r * _Metallic; s.smoothness = m.a * _Smoothness; s.occlusion = lerp(1, m.g, _MaskAO); s.emission = _EmissionColor.rgb; s.alpha = 1; s.normalTS = half3(0, 0, 1);
                if (_Dust + _Grime > 0.001) { float3 q = i.ws; half3 an = abs(N); half4 g = SAMPLE_TEXTURE2D(_AgeMap, sampler_BaseMap, (an.y > .6 ? q.xz : an.x > an.z ? q.zy : q.xy) / 1.7); half dt = saturate(g.a * .9 + g.g * .35 + g.b * .8 * (1 - an.y) - .12) * _Grime; s.albedo *= lerp(1, half3(.52, .45, .36), dt); s.smoothness *= 1 - .5 * dt; half du = saturate(N.y * 1.6 - .5) * _Dust * (.55 + .6 * g.g); s.albedo = lerp(s.albedo, half3(.36, .33, .28), du * .8); s.smoothness *= 1 - .8 * du; s.metallic *= 1 - du; }
                InputData d = (InputData)0; d.positionWS = i.ws; d.normalWS = normalize(nt.x * T + nt.y * cross(N, T) * i.t.w + nt.z * N); d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.ws); d.shadowCoord = TransformWorldToShadowCoord(i.ws); d.fogCoord = InitializeInputDataFog(float4(i.ws, 1), i.fog); d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS); d.shadowMask = half4(1, 1, 1, 1);
                TLSRoomLight(i.ws, d.normalWS, N, d.bakedGI, s.occlusion); half4 o = UniversalFragmentPBR(d, s); o.rgb = MixFog(min(o.rgb, 12), d.fogCoord); return half4(o.rgb, _ZWrite > 0.5 ? 1 : saturate(c.a));
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex VertS
            #pragma fragment Frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection, _LightPosition;
            V VertS(A v) { V o = Vert(v);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 L = normalize(_LightPosition - o.ws);
            #else
                float3 L = _LightDirection;
            #endif
                o.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(o.ws, o.n, L))); return o; }
            half4 Frag(V i) : SV_Target { Base(i.uv); return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #if defined(LOD_FADE_CROSSFADE)
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            #endif
            half Frag(V i) : SV_Target
            {
            #if defined(LOD_FADE_CROSSFADE)
                LODFadeCrossFade(i.positionCS);
            #endif
                Base(i.uv); return i.positionCS.z;
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #if defined(LOD_FADE_CROSSFADE)
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            #endif
            half4 Frag(V i, bool face : SV_IsFrontFace) : SV_Target
            {
            #if defined(LOD_FADE_CROSSFADE)
                LODFadeCrossFade(i.positionCS);
            #endif
                Base(i.uv); return half4(normalize(i.n) * (face ? 1 : -1), 0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
