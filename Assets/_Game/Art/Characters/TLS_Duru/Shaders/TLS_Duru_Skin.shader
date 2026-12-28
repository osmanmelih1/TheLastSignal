// THE LAST SIGNAL - Morgan (TLS_Duru). Yalniz bu karakterin materyalleri kullanir; URP/Lit ile ayni ozellik adlari (geri donus: materyalde shader = Universal Render Pipeline/Lit).
Shader "TLS/Duru/Skin"
{
    Properties
    {
        // Specular vs Metallic workflow
        _WorkflowMode("WorkflowMode", Float) = 1.0

        [MainTexture] _BaseMap("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Color", Color) = (1,1,1,1)

        _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5

        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.5
        _SmoothnessTextureChannel("Smoothness texture channel", Float) = 0

        _Metallic("Metallic", Range(0.0, 1.0)) = 0.0
        _MetallicGlossMap("Metallic", 2D) = "white" {}

        _SpecColor("Specular", Color) = (0.2, 0.2, 0.2)
        _SpecGlossMap("Specular", 2D) = "white" {}

        [ToggleOff] _SpecularHighlights("Specular Highlights", Float) = 1.0
        [ToggleOff] _EnvironmentReflections("Environment Reflections", Float) = 1.0

        _BumpScale("Scale", Float) = 1.0
        _BumpMap("Normal Map", 2D) = "bump" {}

        _Parallax("Scale", Range(0.005, 0.08)) = 0.005
        _ParallaxMap("Height Map", 2D) = "black" {}

        _OcclusionStrength("Strength", Range(0.0, 1.0)) = 1.0
        _OcclusionMap("Occlusion", 2D) = "white" {}

        [HDR] _EmissionColor("Color", Color) = (0,0,0)
        _EmissionMap("Emission", 2D) = "white" {}

        _DetailMask("Detail Mask", 2D) = "white" {}
        _DetailAlbedoMapScale("Scale", Range(0.0, 2.0)) = 1.0
        _DetailAlbedoMap("Detail Albedo x2", 2D) = "linearGrey" {}
        _DetailNormalMapScale("Scale", Range(0.0, 2.0)) = 1.0
        [Normal] _DetailNormalMap("Normal Map", 2D) = "bump" {}

        // SRP batching compatibility for Clear Coat (Not used in Lit)
        [HideInInspector] _ClearCoatMask("_ClearCoatMask", Float) = 0.0
        [HideInInspector] _ClearCoatSmoothness("_ClearCoatSmoothness", Float) = 0.0

        // Blending state
        _Surface("__surface", Float) = 0.0
        _Blend("__blend", Float) = 0.0
        _Cull("__cull", Float) = 2.0
        [ToggleUI] _AlphaClip("__clip", Float) = 0.0
        [HideInInspector] _SrcBlend("__src", Float) = 1.0
        [HideInInspector] _DstBlend("__dst", Float) = 0.0
        [HideInInspector] _SrcBlendAlpha("__srcA", Float) = 1.0
        [HideInInspector] _DstBlendAlpha("__dstA", Float) = 0.0
        [HideInInspector] _ZWrite("__zw", Float) = 1.0
        [HideInInspector] _BlendModePreserveSpecular("_BlendModePreserveSpecular", Float) = 1.0
        [HideInInspector] _AlphaToMask("__alphaToMask", Float) = 0.0
        [HideInInspector] _AddPrecomputedVelocity("_AddPrecomputedVelocity", Float) = 0.0
        [HideInInspector] _XRMotionVectorsPass("_XRMotionVectorsPass", Float) = 1.0

        [ToggleUI] _ReceiveShadows("Receive Shadows", Float) = 1.0
        // Editmode props
        _QueueOffset("Queue offset", Float) = 0.0

        // ObsoleteProperties
        [HideInInspector] _MainTex("BaseMap", 2D) = "white" {}
        [HideInInspector] _Color("Base Color", Color) = (1, 1, 1, 1)
        [HideInInspector] _GlossMapScale("Smoothness", Float) = 0.0
        [HideInInspector] _Glossiness("Smoothness", Float) = 0.0
        [HideInInspector] _GlossyReflections("EnvironmentReflections", Float) = 0.0

        [HideInInspector][NoScaleOffset]unity_Lightmaps("unity_Lightmaps", 2DArray) = "" {}
        [HideInInspector][NoScaleOffset]unity_LightmapsInd("unity_LightmapsInd", 2DArray) = "" {}
        [HideInInspector][NoScaleOffset]unity_ShadowMasks("unity_ShadowMasks", 2DArray) = "" {}
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "UniversalMaterialType"="Lit" "IgnoreProjector"="True" }
        LOD 300
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Back
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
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
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile_instancing
            #include "TLS_Duru_Ortak.hlsl"
            half3 Isik(Light l, Yuzey s, BRDFData b)
            {
                half3 L = l.direction; half3 w = half3(.145, .10, .078);
                half3 d = half3(dot(normalize(lerp(s.N, s.Ng, .75)), L), dot(normalize(lerp(s.N, s.Ng, .40)), L), dot(normalize(lerp(s.N, s.Ng, .20)), L));
                d = saturate((d + w) / (1 + w)); d = d * (1 + w * d) / (1 + w);
                half g = saturate(l.shadowAttenuation); half3 gs = half3(pow(g + 1e-4, .96), g, g); half3 att = l.color * l.distanceAttenuation;
                half3 r = b.diffuse * d * gs;
                half gec = pow(saturate(dot(s.V, -normalize(L + s.Ng * .40))), 3) + .25 * saturate(-dot(s.Ng, L)); r += gec * s.ince * half3(.13, .050, .030) * lerp(g, 1, .35);
                half ndl = saturate(dot(s.N, L)); BRDFData k = b; k.perceptualRoughness = min(1, b.perceptualRoughness * 1.45); k.roughness = max(PerceptualRoughnessToRoughness(k.perceptualRoughness), HALF_MIN_SQRT); k.roughness2 = max(k.roughness * k.roughness, HALF_MIN); k.roughness2MinusOne = k.roughness2 - 1; k.normalizationTerm = k.roughness * 4 + 2;
                half sp = lerp(DirectBRDFSpecular(b, s.N, L, s.V), DirectBRDFSpecular(k, normalize(lerp(s.N, s.Ng, .5)), L, s.V), .45); r += b.specular * sp * ndl * g * lerp(.45, 1, s.occ);
                half tuy = pow(1 - saturate(dot(s.Ng, s.V)), 4); r += tuy * .10 * b.diffuse * saturate(dot(s.Ng, L) + .4) * g;
                return r * att;
            }
            half4 Frag(V2F i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i); UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                #if defined(LOD_FADE_CROSSFADE)
                LODFadeCrossFade(i.pos);
                #endif
                half4 a = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor; half4 mk = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, i.uv); half3 nt = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv), _BumpScale);
                Yuzey s = (Yuzey)0; s.alb = a.rgb; s.Ng = normalize(i.n); half3 bt = i.t.w * cross(i.n, i.t.xyz); s.N = normalize(nt.x * i.t.xyz + nt.y * bt + nt.z * i.n); s.V = GetWorldSpaceNormalizeViewDir(i.ws); s.occ = lerp(1, mk.g, _OcclusionStrength); s.ince = mk.b; s.sm = saturate(mk.a * _Smoothness);
                BRDFData b; half al = 1; InitializeBRDFData(s.alb, 0, half3(0, 0, 0), s.sm, al, b); b.specular = half3(.030, .029, .028); b.grazingTerm = saturate(s.sm * .55 + .03);
                half3 c = Topla(i, s, b, normalize(lerp(s.N, s.Ng, .5)), .85); return half4(MixFog(c, i.fog), 1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/SHADOWCASTER"
        UsePass "Universal Render Pipeline/Lit/DEPTHONLY"
        UsePass "Universal Render Pipeline/Lit/DEPTHNORMALS"
        UsePass "Universal Render Pipeline/Lit/MOTIONVECTORS"
    }
    FallBack "Universal Render Pipeline/Lit"
}
