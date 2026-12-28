// THE LAST SIGNAL - Awakening technical basement: surface of the Silent Hospital with lamps that stop at walls (plan map), bounce, standing water and oil.
Shader "TLS/Plant"
{
    Properties
    {
        [NoScaleOffset] _BaseH("Base colour + height (A)", 2D) = "grey" {}
        [NoScaleOffset] _BaseN("Base normal XY, smoothness, AO (or paint mask)", 2D) = "grey" {}
        _BaseTint("Colour A", Color) = (1,1,1,1)
        _TintB("Colour B (by vertex random)", Color) = (1,1,1,1)
        _TintVar("Colour variation", Range(0,1)) = 0
        [Toggle] _TintMask("Normal map alpha is a paint mask", Float) = 0
        _ChipArea("Worn paint area (painted steel)", Range(0,1)) = 0.5
        _BaseTile("Base tile (m)", Float) = 2
        _BaseNormal("Base normal", Range(0,2)) = 1
        _BaseSmooth("Base smoothness", Range(0,2)) = 1
        _Metallic("Metallic", Range(0,1)) = 0
        [Toggle] _RandomOffset("Random tile offset per part", Float) = 0
        [Toggle(_UNDERLAYER)] _UseUnder("Peeling: show a second layer", Float) = 0
        [NoScaleOffset] _UnderH("Under colour + height", 2D) = "grey" {}
        [NoScaleOffset] _UnderN("Under normal, smoothness, AO", 2D) = "grey" {}
        _UnderTint("Under tint", Color) = (1,1,1,1)
        _UnderTile("Under tile (m)", Float) = 2
        _UnderMetal("Under metallic", Range(0,1)) = 0
        _Peel("Peeled amount", Range(0,1)) = 0.35
        _PeelScale("Peel patch size (m)", Float) = 5
        _PeelSharp("Peel edge sharpness", Range(1,40)) = 16
        _PeelAxis("Peel stretch XY, board height (m), use part UV", Vector) = (1,1,0,0)
        _Dirt("Rising dirt", Range(0,1)) = 0.6
        _DirtHeight("Dirt height (m)", Float) = 0.9
        _DirtColor("Dirt colour", Color) = (0.20,0.17,0.13,1)
        _Streak("Vertical streaks", Range(0,1)) = 0.5
        _Dust("Dust on top faces", Range(0,1)) = 0.2
        _DustColor("Dust colour", Color) = (0.42,0.38,0.31,1)
        _Rust("Rust", Range(0,1)) = 0
        _RustColor("Rust colour", Color) = (0.32,0.14,0.06,1)
        _Macro("Large light / dark areas", Range(0,1)) = 0.5
        [Toggle(_MOSSLAYER)] _UseMoss("Moss", Float) = 1
        [NoScaleOffset] _MossH("Moss colour + height", 2D) = "grey" {}
        [NoScaleOffset] _MossN("Moss normal, smoothness, AO", 2D) = "grey" {}
        _MossTint("Moss tint", Color) = (1,1,1,1)
        _MossTile("Moss tile (m)", Float) = 1.6
        _Moss("Moss amount", Range(0,1)) = 0.5
        _MossTop("Moss on top faces", Range(0,1)) = 0.9
        _MossSharp("Moss edge", Range(1,12)) = 4
        _MossVar("Moss dry / brown areas", Range(0,1)) = 0.6
        _GroundY("Ground offset below the pivot (m)", Float) = 0
        _AmbientScale("Ambient scale (rooms without baked probes)", Range(0,1)) = 1
        [NoScaleOffset] _Noise("Noise (4 channels, tileable)", 2D) = "grey" {}
        [NoScaleOffset] _PlanMap("Plan of the basement (walls, machines, height)", 2D) = "white" {}
        _Wet("Standing water", Range(0,1)) = 0
        _Oil("Oil", Range(0,1)) = 0
        _Haze("Share of the scene fog", Range(0,1)) = 0.3
        _Bounce("Bounced lamp light", Range(0,0.5)) = 0.11
        [NoScaleOffset] _AgeMap("Age map (flaking, damp, runs, hand dirt)", 2D) = "white" {}
        _AgeTile("Age map tile (m)", Float) = 3
        _Age("Flaking everywhere", Range(0,0.5)) = 0
        _AgeDamage("Flaking where the vertex mask says", Range(0,1.5)) = 0
        _Old("Older coat visible", Range(0,1)) = 0
        _OldTint("Older coat colour", Color) = (1,1,1,1)
        _Stain("Tide lines", Range(0,1)) = 0
        _StainColor("Tide colour", Color) = (0.62,0.50,0.34,1)
        _Run("Runs", Range(0,1)) = 0
        _Scuff("Trolley scuffs", Range(0,1)) = 0
        _Hand("Hand dirt", Range(0,1)) = 0
        _Edge("Worn edges (vertex G)", Range(0,1)) = 0
        _EdgeTint("Colour below a worn edge", Color) = (0.5,0.4,0.3,1)
        [HideInInspector] _TriPlanar("", Float) = 0
        _Sway("Tree wind (bark only)", Range(0, 3)) = 0
        [ToggleUI] _WallUV("Continuous mapping along walls", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 2
        [HideInInspector] _BaseMap("", 2D) = "white" {}
        [HideInInspector] _BaseColor("", Color) = (1,1,1,1)
        [HideInInspector] _Cutoff("", Float) = 0.5
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" }
        LOD 300
        Cull [_Cull]
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex SurfVertex
            #pragma fragment Frag
            #pragma shader_feature_local_fragment _UNDERLAYER
            #pragma shader_feature_local_fragment _MOSSLAYER
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "TLSPlantSurface.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DBuffer.hlsl"
            #if defined(LOD_FADE_CROSSFADE)
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            #endif
            #include "TLSPlant.hlsl"
            half4 Frag(Varyings i, bool face : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
            #if defined(LOD_FADE_CROSSFADE)
                LODFadeCrossFade(i.positionCS);
            #endif
                i.normalWS = face ? i.normalWS : -i.normalWS;
                SurfaceData s = (SurfaceData)0; half3 n;
                SurfSurface(i, s.albedo, n, s.smoothness, s.occlusion, s.metallic);
                s.alpha = 1; s.normalTS = half3(0, 0, 1);
                InputData d = (InputData)0;
                d.positionWS = i.positionWS; d.normalWS = n;
                d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                d.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                d.fogCoord = InitializeInputDataFog(float4(i.positionWS, 1.0), i.fogFactor);
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                d.shadowMask = half4(1, 1, 1, 1);
            #if defined(_DBUFFER)
                ApplyDecalToSurfaceData(i.positionCS, s, d);
            #endif
                if (_Wet + _Oil > 0.001) PlantWet(d.positionWS, i.color, saturate(i.normalWS.y * 4.0 - 3.0), s.albedo, d.normalWS, s.smoothness, s.occlusion, s.metallic);
                half4 col = PlantLighting(d, s, normalize(i.normalWS));
                col.rgb = min(col.rgb, 12.0);      // sun glints stay glints: no value that a bloom filter blows up
                col.rgb = lerp(col.rgb, MixFog(col.rgb, d.fogCoord), _Haze);
                return half4(col.rgb, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0 Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "TLSPlantSurface.hlsl"
            #if defined(LOD_FADE_CROSSFADE)
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            #endif
            float3 _LightDirection; float3 _LightPosition;
            Varyings Vert(Attributes v)
            {
                Varyings o = SurfVertex(v);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 L = normalize(_LightPosition - o.positionWS);
            #else
                float3 L = _LightDirection;
            #endif
                // thin sheets: faces turned away from the light keep their place (depth bias only) and close the seams
                // that the normal bias opens between the hard-edged ribs of the lit side
                float3 N = dot(o.normalWS, L) > 0 ? o.normalWS : float3(0, 0, 0);
                o.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(o.positionWS, N, L)));
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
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
            #pragma target 4.5
            #pragma vertex SurfVertex
            #pragma fragment Frag
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "TLSPlantSurface.hlsl"
            #if defined(LOD_FADE_CROSSFADE)
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            #endif
            half Frag(Varyings i) : SV_Target
            {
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
            #pragma target 4.5
            #pragma vertex SurfVertex
            #pragma fragment Frag
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "TLSPlantSurface.hlsl"
            #if defined(LOD_FADE_CROSSFADE)
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            #endif
            half4 Frag(Varyings i, bool face : SV_IsFrontFace) : SV_Target
            {
            #if defined(LOD_FADE_CROSSFADE)
                LODFadeCrossFade(i.positionCS);
            #endif
                return half4(normalize(i.normalWS) * (face ? 1 : -1), 0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
